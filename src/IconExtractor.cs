using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Xml.Linq;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LinearGradientBrush = System.Drawing.Drawing2D.LinearGradientBrush;

namespace SequoiaDock
{
    internal static class IconExtractor
    {
        private static readonly Dictionary<string, ImageSource> _cache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        private static readonly Queue<string> _thumbKeys = new Queue<string>();
        private const int MaxThumbCacheEntries = 96;

        public static void ClearCache()
        {
            _cache.Clear();
            _thumbKeys.Clear();
        }

        public static ImageSource GetAppIcon(string pathOrKey, IntPtr fallbackHwnd, bool forceSquircleFrame)
        {
            string cacheKey = (pathOrKey ?? "") + "|" + (forceSquircleFrame ? "sq" : "raw");
            ImageSource cached;
            if (!string.IsNullOrEmpty(pathOrKey) && _cache.TryGetValue(cacheKey, out cached))
                return cached;

            Bitmap rawBmp = null;
            bool wasLowRes = false;

            if (!string.IsNullOrEmpty(pathOrKey) &&
                pathOrKey.IndexOf("SystemSettings", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                bool dummySmall;
                rawBmp = TryExtractViaShellItemFactory(
                    @"shell:AppsFolder\windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel",
                    out dummySmall);
                if (rawBmp == null)
                {
                    ImageSource settingsFallback = CreateSystemSettingsIcon();
                    _cache[cacheKey] = settingsFallback;
                    return settingsFallback;
                }
            }

            if (!string.IsNullOrEmpty(pathOrKey))
            {
                rawBmp = TryLoadMsixPackagePngLogo(pathOrKey);
            }

            if (rawBmp == null && !string.IsNullOrEmpty(pathOrKey) && (File.Exists(pathOrKey) || Directory.Exists(pathOrKey) || pathOrKey.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)))
            {
                rawBmp = TryExtractViaShellItemFactory(pathOrKey, out wasLowRes);
                if (rawBmp == null)
                    rawBmp = TryExtractViaJumboImageList(pathOrKey, out wasLowRes);
            }

            if (rawBmp == null && fallbackHwnd != IntPtr.Zero)
            {
                rawBmp = TryExtractWindowIcon(fallbackHwnd);
                wasLowRes = true;
            }

            if (rawBmp == null && !string.IsNullOrEmpty(pathOrKey) && File.Exists(pathOrKey))
            {
                try
                {
                    using (Icon assoc = Icon.ExtractAssociatedIcon(pathOrKey))
                    {
                        if (assoc != null)
                        {
                            rawBmp = assoc.ToBitmap();
                            wasLowRes = true;
                        }
                    }
                }
                catch { }
            }

            ImageSource finalImg;
            if (rawBmp != null)
            {
                using (rawBmp)
                {
                    finalImg = NormalizeAndComposeIcon(rawBmp, forceSquircleFrame);
                }
            }
            else
            {
                finalImg = CreateGenericAppIcon(pathOrKey);
            }

            if (!string.IsNullOrEmpty(pathOrKey))
                _cache[cacheKey] = finalImg;

            return finalImg;
        }

        private static Bitmap TryLoadMsixPackagePngLogo(string exePath)
        {
            try
            {
                string dir = Path.GetDirectoryName(exePath);
                for (int depth = 0; depth < 3 && !string.IsNullOrEmpty(dir); depth++)
                {
                    string manifestPath = Path.Combine(dir, "AppxManifest.xml");
                    if (File.Exists(manifestPath))
                    {
                        XDocument doc = XDocument.Load(manifestPath);
                        string relLogo = null;
                        foreach (XElement el in doc.Descendants())
                        {
                            if (el.Name.LocalName == "VisualElements")
                            {
                                XAttribute sq44 = el.Attributes().FirstOrDefault(a => a.Name.LocalName == "Square44x44Logo");
                                if (sq44 != null && !string.IsNullOrWhiteSpace(sq44.Value))
                                {
                                    relLogo = sq44.Value;
                                    break;
                                }
                            }
                        }

                        if (string.IsNullOrEmpty(relLogo))
                        {
                            XElement logoEl = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "Logo");
                            if (logoEl != null) relLogo = logoEl.Value;
                        }

                        if (!string.IsNullOrEmpty(relLogo))
                        {
                            string fullCandidate = Path.Combine(dir, relLogo.Replace('/', '\\'));
                            string assetsFolder = Path.GetDirectoryName(fullCandidate);
                            string stem = Path.GetFileNameWithoutExtension(fullCandidate);

                            if (!string.IsNullOrEmpty(assetsFolder) && Directory.Exists(assetsFolder))
                            {
                                string[] matches = Directory.GetFiles(assetsFolder, stem + "*.png");
                                string bestPng = matches
                                    .Where(f => f.IndexOf("contrast-", StringComparison.OrdinalIgnoreCase) < 0)
                                    .OrderByDescending(f => f.IndexOf("altform-unplated", StringComparison.OrdinalIgnoreCase) >= 0 ? 1 : 0)
                                    .ThenByDescending(f => new FileInfo(f).Length)
                                    .FirstOrDefault();

                                if (string.IsNullOrEmpty(bestPng) && File.Exists(fullCandidate))
                                    bestPng = fullCandidate;

                                if (!string.IsNullOrEmpty(bestPng) && File.Exists(bestPng))
                                {
                                    using (FileStream fs = new FileStream(bestPng, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                                    using (Image loaded = Image.FromStream(fs))
                                    {
                                        return new Bitmap(loaded);
                                    }
                                }
                            }
                        }
                        break;
                    }
                    dir = Path.GetDirectoryName(dir);
                }
            }
            catch { }
            return null;
        }

        public static ImageSource CreateSystemSettingsIcon()
        {
            const string key = "__sys_settings_gear";
            if (_cache.ContainsKey(key)) return _cache[key];

            using (Bitmap bmp = new Bitmap(256, 256, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using (Graphics g = SetupHighQualityGraphics(bmp))
            {
                DrawAppleSquircleBase(g,
                    System.Drawing.Color.FromArgb(255, 168, 174, 186),
                    System.Drawing.Color.FromArgb(255, 108, 114, 126));

                // Precision brushed metallic macOS gear
                float cx = 128f, cy = 126f;
                using (SolidBrush darkRing = new SolidBrush(System.Drawing.Color.FromArgb(230, 52, 56, 66)))
                {
                    g.FillEllipse(darkRing, cx - 72f, cy - 72f, 144f, 144f);
                }

                using (System.Drawing.Pen toothPen = new System.Drawing.Pen(System.Drawing.Color.FromArgb(245, 232, 236, 244), 14f))
                {
                    toothPen.StartCap = LineCap.Round;
                    toothPen.EndCap = LineCap.Round;
                    for (int i = 0; i < 12; i++)
                    {
                        double ang = i * Math.PI / 6.0;
                        float x1 = cx + (float)(Math.Cos(ang) * 40.0);
                        float y1 = cy + (float)(Math.Sin(ang) * 40.0);
                        float x2 = cx + (float)(Math.Cos(ang) * 62.0);
                        float y2 = cy + (float)(Math.Sin(ang) * 62.0);
                        g.DrawLine(toothPen, x1, y1, x2, y2);
                    }
                }

                using (SolidBrush gearWheel = new SolidBrush(System.Drawing.Color.FromArgb(250, 234, 238, 246)))
                {
                    g.FillEllipse(gearWheel, cx - 50f, cy - 50f, 100f, 100f);
                }
                using (SolidBrush hub = new SolidBrush(System.Drawing.Color.FromArgb(255, 72, 77, 90)))
                {
                    g.FillEllipse(hub, cx - 22f, cy - 22f, 44f, 44f);
                }

                ImageSource src = GdiBitmapToFrozenImageSource(bmp);
                _cache[key] = src;
                return src;
            }
        }

        private static Bitmap TryExtractViaShellItemFactory(string path, out bool isSmallContent)
        {
            isSmallContent = false;
            try
            {
                Guid iid = new Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b");
                NativeMethods.IShellItemImageFactory factory;
                int hr = NativeMethods.SHCreateItemFromParsingName(path, IntPtr.Zero, iid, out factory);
                if (hr == 0 && factory != null)
                {
                    IntPtr hBitmap;
                    hr = factory.GetImage(
                        new NativeMethods.SIZE(256, 256),
                        NativeMethods.SIIGBF.SIIGBF_BIGGERSIZEOK | NativeMethods.SIIGBF.SIIGBF_ICONONLY,
                        out hBitmap);

                    if (hr != 0 || hBitmap == IntPtr.Zero)
                    {
                        hr = factory.GetImage(
                            new NativeMethods.SIZE(256, 256),
                            NativeMethods.SIIGBF.SIIGBF_RESIZETOFIT,
                            out hBitmap);
                    }

                    if (hr == 0 && hBitmap != IntPtr.Zero)
                    {
                        try
                        {
                            BitmapSource wpfSrc = Imaging.CreateBitmapSourceFromHBitmap(
                                hBitmap,
                                IntPtr.Zero,
                                Int32Rect.Empty,
                                BitmapSizeOptions.FromEmptyOptions());

                            return BitmapSourceToArgbBitmap(wpfSrc, out isSmallContent);
                        }
                        finally
                        {
                            NativeMethods.DeleteObject(hBitmap);
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        private static Bitmap TryExtractViaJumboImageList(string path, out bool isSmallContent)
        {
            isSmallContent = false;
            try
            {
                NativeMethods.SHFILEINFO shfi = new NativeMethods.SHFILEINFO();
                IntPtr res = NativeMethods.SHGetFileInfo(
                    path,
                    0,
                    ref shfi,
                    (uint)Marshal.SizeOf(shfi),
                    NativeMethods.SHGFI_SYSICONINDEX);

                if (res == IntPtr.Zero) return null;

                Guid iidImageList = new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950");
                NativeMethods.IImageList imgList;
                int hr = NativeMethods.SHGetImageList(NativeMethods.SHIL_JUMBO, ref iidImageList, out imgList);
                if (hr != 0 || imgList == null)
                    hr = NativeMethods.SHGetImageList(NativeMethods.SHIL_EXTRALARGE, ref iidImageList, out imgList);

                if (hr == 0 && imgList != null)
                {
                    IntPtr hIcon;
                    if (imgList.GetIcon(shfi.iIcon, 0x00000001, out hIcon) == 0 && hIcon != IntPtr.Zero)
                    {
                        try
                        {
                            BitmapSource wpfSrc = Imaging.CreateBitmapSourceFromHIcon(
                                hIcon,
                                Int32Rect.Empty,
                                BitmapSizeOptions.FromEmptyOptions());
                            return BitmapSourceToArgbBitmap(wpfSrc, out isSmallContent);
                        }
                        finally
                        {
                            NativeMethods.DestroyIcon(hIcon);
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        private static Bitmap TryExtractWindowIcon(IntPtr hwnd)
        {
            try
            {
                IntPtr hIcon = NativeMethods.SendMessage(hwnd, NativeMethods.WM_GETICON, new IntPtr(1), IntPtr.Zero);
                if (hIcon == IntPtr.Zero)
                    hIcon = NativeMethods.SendMessage(hwnd, NativeMethods.WM_GETICON, new IntPtr(2), IntPtr.Zero);
                if (hIcon == IntPtr.Zero)
                    hIcon = NativeMethods.GetClassIcon(hwnd, -14);
                if (hIcon == IntPtr.Zero)
                    hIcon = NativeMethods.GetClassIcon(hwnd, -34);

                if (hIcon != IntPtr.Zero)
                {
                    BitmapSource wpfSrc = Imaging.CreateBitmapSourceFromHIcon(
                        hIcon,
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromEmptyOptions());
                    bool dummy;
                    return BitmapSourceToArgbBitmap(wpfSrc, out dummy);
                }
            }
            catch { }
            return null;
        }

        private static Bitmap BitmapSourceToArgbBitmap(BitmapSource source, out bool isSmallContent)
        {
            isSmallContent = false;
            FormatConvertedBitmap converted = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            int w = converted.PixelWidth;
            int h = converted.PixelHeight;
            int stride = w * 4;
            byte[] pixels = new byte[h * stride];
            converted.CopyPixels(pixels, stride, 0);

            int minX = w, minY = h, maxX = -1, maxY = -1;
            for (int y = 0; y < h; y++)
            {
                int row = y * stride;
                for (int x = 0; x < w; x++)
                {
                    byte a = pixels[row + x * 4 + 3];
                    if (a > 10)
                    {
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
            }

            if (maxX < minX || maxY < minY)
                return null;

            int contentW = maxX - minX + 1;
            int contentH = maxY - minY + 1;

            // Detect legacy 32x32 or 48x48 icon sitting inside a 256x256 jumbo slot
            if (w >= 128 && contentW <= 64 && contentH <= 64)
                isSmallContent = true;
            else if (w <= 64 && h <= 64)
                isSmallContent = true;

            Bitmap cropped = new Bitmap(contentW, contentH, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            BitmapData bd = cropped.LockBits(new Rectangle(0, 0, contentW, contentH), ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try
            {
                for (int y = 0; y < contentH; y++)
                {
                    int srcOffset = (minY + y) * stride + minX * 4;
                    IntPtr dstRow = IntPtr.Add(bd.Scan0, y * bd.Stride);
                    Marshal.Copy(pixels, srcOffset, dstRow, contentW * 4);
                }
            }
            finally
            {
                cropped.UnlockBits(bd);
            }

            return cropped;
        }

        private static ImageSource NormalizeAndComposeIcon(Bitmap trimmedIcon, bool wrapInSquircle)
        {
            const int canvasSize = 256;
            using (Bitmap outBmp = new Bitmap(canvasSize, canvasSize, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(outBmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;

                if (wrapInSquircle)
                {
                    // Draw subtle drop shadow + porcelain Apple squircle card
                    RectangleF cardShadow = new RectangleF(24, 28, 208, 208);
                    using (GraphicsPath shadowPath = CreateSquirclePath(cardShadow, 47f))
                    using (SolidBrush sb = new SolidBrush(System.Drawing.Color.FromArgb(46, 0, 0, 0)))
                    {
                        g.FillPath(sb, shadowPath);
                    }

                    RectangleF cardRect = new RectangleF(24, 22, 208, 208);
                    using (GraphicsPath sqPath = CreateSquirclePath(cardRect, 47f))
                    {
                        using (LinearGradientBrush cardFill = new LinearGradientBrush(
                            cardRect,
                            System.Drawing.Color.FromArgb(250, 250, 252, 255),
                            System.Drawing.Color.FromArgb(245, 232, 236, 243),
                            90f))
                        {
                            g.FillPath(cardFill, sqPath);
                        }

                        using (System.Drawing.Pen rimPen = new System.Drawing.Pen(System.Drawing.Color.FromArgb(180, 255, 255, 255), 2.2f))
                        {
                            g.DrawPath(rimPen, sqPath);
                        }
                    }

                    float maxInner = 138f;
                    float scale = Math.Min(maxInner / trimmedIcon.Width, maxInner / trimmedIcon.Height);
                    float drawW = trimmedIcon.Width * scale;
                    float drawH = trimmedIcon.Height * scale;
                    float drawX = (canvasSize - drawW) * 0.5f;
                    float drawY = 22f + (208f - drawH) * 0.5f;
                    g.DrawImage(trimmedIcon, new RectangleF(drawX, drawY, drawW, drawH));
                }
                else
                {
                    // Consistent 84% optical bounds + delicate contact shadow underneath
                    float targetBox = 214f;
                    float scale = Math.Min(targetBox / trimmedIcon.Width, targetBox / trimmedIcon.Height);
                    float drawW = trimmedIcon.Width * scale;
                    float drawH = trimmedIcon.Height * scale;
                    float drawX = (canvasSize - drawW) * 0.5f;
                    float drawY = (canvasSize - drawH) * 0.5f;

                    // Soft subtle contact shadow ellipse beneath icon
                    using (GraphicsPath ellPath = new GraphicsPath())
                    {
                        ellPath.AddEllipse(drawX + drawW * 0.12f, drawY + drawH - 12f, drawW * 0.76f, 20f);
                        using (PathGradientBrush pgb = new PathGradientBrush(ellPath))
                        {
                            pgb.CenterColor = System.Drawing.Color.FromArgb(60, 0, 0, 0);
                            pgb.SurroundColors = new[] { System.Drawing.Color.FromArgb(0, 0, 0, 0) };
                            g.FillPath(pgb, ellPath);
                        }
                    }

                    g.DrawImage(trimmedIcon, new RectangleF(drawX, drawY, drawW, drawH));
                }

                return GdiBitmapToFrozenImageSource(outBmp);
            }
        }

        // =========================================================================
        // Authentic Windows 11 Native HD Logos & Stock Icons (256x256)
        // =========================================================================

        public static ImageSource GetFileOrThumbnailIcon(string fullPath)
        {
            string key = "__thumb_" + fullPath;
            ImageSource cached;
            if (_cache.TryGetValue(key, out cached))
                return cached;

            try
            {
                Guid iid = new Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b");
                NativeMethods.IShellItemImageFactory factory;
                if (NativeMethods.SHCreateItemFromParsingName(fullPath, IntPtr.Zero, iid, out factory) == 0 && factory != null)
                {
                    IntPtr hBitmap;
                    // Allow real visual thumbnails for images, PDFs & videos, falling back to crisp Win11 icon
                    int hr = factory.GetImage(
                        new NativeMethods.SIZE(128, 128),
                        NativeMethods.SIIGBF.SIIGBF_RESIZETOFIT | NativeMethods.SIIGBF.SIIGBF_BIGGERSIZEOK,
                        out hBitmap);

                    if (hr == 0 && hBitmap != IntPtr.Zero)
                    {
                        try
                        {
                            BitmapSource src = Imaging.CreateBitmapSourceFromHBitmap(
                                hBitmap,
                                IntPtr.Zero,
                                Int32Rect.Empty,
                                BitmapSizeOptions.FromEmptyOptions());
                            src.Freeze();
                            if (_thumbKeys.Count >= MaxThumbCacheEntries)
                            {
                                string oldest = _thumbKeys.Dequeue();
                                _cache.Remove(oldest);
                            }
                            _cache[key] = src;
                            _thumbKeys.Enqueue(key);
                            return src;
                        }
                        finally
                        {
                            NativeMethods.DeleteObject(hBitmap);
                        }
                    }
                }
            }
            catch { }

            return GetAppIcon(fullPath, IntPtr.Zero, false);
        }

        private static Bitmap TryExtractStockJumboIcon(int stockIconId)
        {
            try
            {
                NativeMethods.SHSTOCKICONINFO sii = new NativeMethods.SHSTOCKICONINFO();
                sii.cbSize = (uint)Marshal.SizeOf(typeof(NativeMethods.SHSTOCKICONINFO));
                if (NativeMethods.SHGetStockIconInfo(stockIconId, NativeMethods.SHGSI_SYSICONINDEX, ref sii) == 0)
                {
                    Guid iidImageList = new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950");
                    NativeMethods.IImageList imgList;
                    if (NativeMethods.SHGetImageList(NativeMethods.SHIL_JUMBO, ref iidImageList, out imgList) == 0 && imgList != null)
                    {
                        IntPtr hIcon;
                        if (imgList.GetIcon(sii.iSysImageIndex, 0x00000001, out hIcon) == 0 && hIcon != IntPtr.Zero)
                        {
                            try
                            {
                                BitmapSource wpfSrc = Imaging.CreateBitmapSourceFromHIcon(
                                    hIcon,
                                    Int32Rect.Empty,
                                    BitmapSizeOptions.FromEmptyOptions());
                                bool dummy;
                                return BitmapSourceToArgbBitmap(wpfSrc, out dummy);
                            }
                            finally
                            {
                                NativeMethods.DestroyIcon(hIcon);
                            }
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        public static ImageSource CreateLaunchpadIcon()
        {
            // Official Windows 11 4-Pane Fluent Azure Start Emblem (Crisp 256x256 Vector)
            const string key = "__sys_win11_start";
            if (_cache.ContainsKey(key)) return _cache[key];

            using (Bitmap bmp = new Bitmap(256, 256, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using (Graphics g = SetupHighQualityGraphics(bmp))
            {
                // Soft subtle ambient contact shadow underneath the 4 Windows panes
                using (GraphicsPath ellPath = new GraphicsPath())
                {
                    ellPath.AddEllipse(40f, 210f, 176f, 24f);
                    using (PathGradientBrush pgb = new PathGradientBrush(ellPath))
                    {
                        pgb.CenterColor = System.Drawing.Color.FromArgb(65, 0, 0, 0);
                        pgb.SurroundColors = new[] { System.Drawing.Color.FromArgb(0, 0, 0, 0) };
                        g.FillPath(pgb, ellPath);
                    }
                }

                // Exact Windows 11 2x2 grid proportions with rounded outer corners and crisp inner cross gap
                float total = 196f;
                float gap = 12f;
                float pane = (total - gap) * 0.5f; // 92px each
                float ox = (256f - total) * 0.5f;  // 30px
                float oy = (256f - total) * 0.5f;  // 30px
                float outerR = 20f;
                float innerR = 5f;

                RectangleF gradBounds = new RectangleF(ox, oy, total, total);
                using (LinearGradientBrush winBlue = new LinearGradientBrush(
                    gradBounds,
                    System.Drawing.Color.FromArgb(255, 86, 224, 255),  // Top-Left Fluent Cyan-Azure
                    System.Drawing.Color.FromArgb(255, 0, 108, 214),   // Bottom-Right Fluent Deep Blue
                    45f))
                {
                    ColorBlend cb = new ColorBlend(3);
                    cb.Positions = new[] { 0f, 0.52f, 1f };
                    cb.Colors = new[]
                    {
                        System.Drawing.Color.FromArgb(255, 92, 226, 255),
                        System.Drawing.Color.FromArgb(255, 24, 154, 242),
                        System.Drawing.Color.FromArgb(255, 0, 103, 198)
                    };
                    winBlue.InterpolationColors = cb;

                    // Top-Left Pane
                    using (GraphicsPath pTL = CreateAsymmetricPane(new RectangleF(ox, oy, pane, pane), outerR, innerR, innerR, innerR))
                    // Top-Right Pane
                    using (GraphicsPath pTR = CreateAsymmetricPane(new RectangleF(ox + pane + gap, oy, pane, pane), innerR, outerR, innerR, innerR))
                    // Bottom-Left Pane
                    using (GraphicsPath pBL = CreateAsymmetricPane(new RectangleF(ox, oy + pane + gap, pane, pane), innerR, innerR, innerR, outerR))
                    // Bottom-Right Pane
                    using (GraphicsPath pBR = CreateAsymmetricPane(new RectangleF(ox + pane + gap, oy + pane + gap, pane, pane), innerR, innerR, outerR, innerR))
                    {
                        g.FillPath(winBlue, pTL);
                        g.FillPath(winBlue, pTR);
                        g.FillPath(winBlue, pBL);
                        g.FillPath(winBlue, pBR);

                        using (System.Drawing.Pen spec = new System.Drawing.Pen(System.Drawing.Color.FromArgb(95, 255, 255, 255), 2f))
                        {
                            g.DrawPath(spec, pTL);
                            g.DrawPath(spec, pTR);
                            g.DrawPath(spec, pBL);
                            g.DrawPath(spec, pBR);
                        }
                    }
                }

                ImageSource src = GdiBitmapToFrozenImageSource(bmp);
                _cache[key] = src;
                return src;
            }
        }

        private static GraphicsPath CreateAsymmetricPane(RectangleF r, float rTL, float rTR, float rBR, float rBL)
        {
            GraphicsPath p = new GraphicsPath();
            p.AddArc(r.Left, r.Top, rTL * 2f, rTL * 2f, 180f, 90f);
            p.AddArc(r.Right - rTR * 2f, r.Top, rTR * 2f, rTR * 2f, 270f, 90f);
            p.AddArc(r.Right - rBR * 2f, r.Bottom - rBR * 2f, rBR * 2f, rBR * 2f, 0f, 90f);
            p.AddArc(r.Left, r.Bottom - rBL * 2f, rBL * 2f, rBL * 2f, 90f, 90f);
            p.CloseFigure();
            return p;
        }

        public static ImageSource CreateFinderExplorerIcon()
        {
            // Native Windows 11 File Explorer 256x256 Icon
            const string key = "__sys_win11_explorer";
            if (_cache.ContainsKey(key)) return _cache[key];

            string explorerExe = @"C:\Windows\explorer.exe";
            bool dummy;
            Bitmap raw = TryExtractViaShellItemFactory(explorerExe, out dummy) ?? TryExtractViaJumboImageList(explorerExe, out dummy);
            if (raw != null)
            {
                using (raw)
                {
                    ImageSource nativeExplorer = NormalizeAndComposeIcon(raw, false);
                    _cache[key] = nativeExplorer;
                    return nativeExplorer;
                }
            }

            ImageSource fallback = GetAppIcon(explorerExe, IntPtr.Zero, false);
            _cache[key] = fallback;
            return fallback;
        }

        public static ImageSource CreateControlCenterIcon()
        {
            const string key = "__sys_controlcenter_lg";
            if (_cache.ContainsKey(key)) return _cache[key];

            using (Bitmap bmp = new Bitmap(256, 256, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using (Graphics g = SetupHighQualityGraphics(bmp))
            {
                // Liquid Glass Windows 11 Quick Settings / Control Center Tile
                DrawAppleSquircleBase(g,
                    System.Drawing.Color.FromArgb(242, 48, 56, 72),
                    System.Drawing.Color.FromArgb(248, 26, 31, 42));

                // Top toggle pill (Windows 11 Fluent Cyan-Azure ON)
                DrawTogglePill(g, 66f, 76f, 124f, 42f, true);
                // Bottom toggle pill (Liquid Glass Frosted OFF)
                DrawTogglePill(g, 66f, 134f, 124f, 42f, false);

                ImageSource src = GdiBitmapToFrozenImageSource(bmp);
                _cache[key] = src;
                return src;
            }
        }

        private static void DrawTogglePill(Graphics g, float x, float y, float w, float h, bool activeRight)
        {
            using (GraphicsPath pill = CreateRoundedPillPath(x, y, w, h))
            using (LinearGradientBrush track = new LinearGradientBrush(
                new RectangleF(x, y, w, h),
                activeRight ? System.Drawing.Color.FromArgb(245, 76, 194, 255) : System.Drawing.Color.FromArgb(120, 255, 255, 255),
                activeRight ? System.Drawing.Color.FromArgb(245, 0, 120, 212) : System.Drawing.Color.FromArgb(85, 210, 220, 238),
                0f))
            {
                g.FillPath(track, pill);
            }

            float knobD = h - 8f;
            float knobX = activeRight ? (x + w - knobD - 4f) : (x + 4f);
            using (SolidBrush knobShadow = new SolidBrush(System.Drawing.Color.FromArgb(48, 0, 0, 0)))
            {
                g.FillEllipse(knobShadow, knobX, y + 6f, knobD, knobD);
            }
            using (SolidBrush knob = new SolidBrush(System.Drawing.Color.FromArgb(255, 250, 252, 255)))
            {
                g.FillEllipse(knob, knobX, y + 4f, knobD, knobD);
            }
        }

        public static ImageSource CreateDownloadsIcon()
        {
            // Native Windows 11 Downloads Folder 256x256 Fluent Icon
            const string key = "__sys_win11_downloads";
            if (_cache.ContainsKey(key)) return _cache[key];

            string dlPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            bool dummy;
            Bitmap raw = null;
            if (Directory.Exists(dlPath))
                raw = TryExtractViaShellItemFactory(dlPath, out dummy) ?? TryExtractViaJumboImageList(dlPath, out dummy);
            if (raw == null)
                raw = TryExtractViaShellItemFactory("shell:Downloads", out dummy);

            if (raw != null)
            {
                using (raw)
                {
                    ImageSource nativeDl = NormalizeAndComposeIcon(raw, false);
                    _cache[key] = nativeDl;
                    return nativeDl;
                }
            }

            Bitmap folderStock = TryExtractStockJumboIcon(NativeMethods.SIID_FOLDER);
            if (folderStock != null)
            {
                using (folderStock)
                {
                    ImageSource fb = NormalizeAndComposeIcon(folderStock, false);
                    _cache[key] = fb;
                    return fb;
                }
            }

            return CreateGenericAppIcon("Downloads");
        }

        public static ImageSource CreateTrashIcon(bool hasItems)
        {
            // Authentic macOS Sequoia/Sonoma Brushed Silver Mesh Cylinder Trash Icon (256x256)
            string key = hasItems ? "__sys_macos_trash_full" : "__sys_macos_trash_empty";
            if (_cache.ContainsKey(key)) return _cache[key];

            using (Bitmap bmp = new Bitmap(256, 256, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using (Graphics g = SetupHighQualityGraphics(bmp))
            {
                // 1. Soft realistic ground contact shadow beneath the cylinder base
                using (GraphicsPath shadowEll = new GraphicsPath())
                {
                    shadowEll.AddEllipse(52f, 206f, 152f, 30f);
                    using (PathGradientBrush pgb = new PathGradientBrush(shadowEll))
                    {
                        pgb.CenterColor = System.Drawing.Color.FromArgb(95, 0, 0, 0);
                        pgb.SurroundColors = new[] { System.Drawing.Color.FromArgb(0, 0, 0, 0) };
                        g.FillPath(pgb, shadowEll);
                    }
                }

                // Geometry of the iconic macOS tapered silver wire-mesh bin
                float topLeftX = 48f;
                float topRightX = 208f;
                float topY = 56f;
                float topEllH = 34f;
                float botLeftX = 68f;
                float botRightX = 188f;
                float botY = 210f;
                float botEllH = 26f;

                // 2. Interior back wall cavity (darker metallic inner depth visible through open top)
                RectangleF topRimRect = new RectangleF(topLeftX, topY - topEllH * 0.5f, topRightX - topLeftX, topEllH);
                using (LinearGradientBrush cavityBrush = new LinearGradientBrush(
                    new RectangleF(topLeftX, topY - 20f, topRightX - topLeftX, 46f),
                    System.Drawing.Color.FromArgb(242, 108, 114, 126),
                    System.Drawing.Color.FromArgb(245, 166, 173, 185),
                    90f))
                {
                    g.FillEllipse(cavityBrush, topRimRect);
                }

                // 3. Crumpled white macOS paper sheets tucked inside & peeking above the rim when full
                if (hasItems)
                {
                    DrawCrumpledPaper(g, 64f, 34f, 66f, 0.96f);
                    DrawCrumpledPaper(g, 118f, 28f, 70f, 1.0f);
                    DrawCrumpledPaper(g, 92f, 44f, 68f, 0.94f);
                    DrawCrumpledPaper(g, 140f, 46f, 56f, 0.90f);
                }

                // 4. Main tapered aluminum/frosted mesh cylinder silhouette
                using (GraphicsPath bodyPath = new GraphicsPath())
                {
                    bodyPath.AddArc(topLeftX, topY - topEllH * 0.5f, topRightX - topLeftX, topEllH, 0f, 180f);
                    bodyPath.AddLine(topLeftX, topY, botLeftX, botY);
                    bodyPath.AddArc(botLeftX, botY - botEllH * 0.5f, botRightX - botLeftX, botEllH, 180f, -180f);
                    bodyPath.AddLine(botRightX, botY, topRightX, topY);
                    bodyPath.CloseFigure();

                    // Metallic cylindrical shading: bright silver sheen on left-center, cool steel depth on edges
                    using (LinearGradientBrush bodyGrad = new LinearGradientBrush(
                        new RectangleF(topLeftX, topY, topRightX - topLeftX, botY - topY + 20f),
                        System.Drawing.Color.FromArgb(232, 162, 168, 178),
                        System.Drawing.Color.FromArgb(232, 148, 155, 166),
                        0f))
                    {
                        ColorBlend cb = new ColorBlend(5);
                        cb.Positions = new[] { 0.0f, 0.22f, 0.48f, 0.78f, 1.0f };
                        cb.Colors = new[]
                        {
                            System.Drawing.Color.FromArgb(228, 150, 157, 168),
                            System.Drawing.Color.FromArgb(234, 224, 229, 236),
                            System.Drawing.Color.FromArgb(236, 245, 248, 252),
                            System.Drawing.Color.FromArgb(232, 194, 200, 210),
                            System.Drawing.Color.FromArgb(232, 136, 143, 155)
                        };
                        bodyGrad.InterpolationColors = cb;
                        g.FillPath(bodyGrad, bodyPath);
                    }

                    // Subtle inner paper shadows showing softly through the translucent mesh when full
                    GraphicsState savedState = g.Save();
                    g.SetClip(bodyPath);

                    if (hasItems)
                    {
                        using (SolidBrush innerPaperGlow = new SolidBrush(System.Drawing.Color.FromArgb(128, 252, 253, 255)))
                        {
                            g.FillEllipse(innerPaperGlow, 68f, 76f, 76f, 64f);
                            g.FillEllipse(innerPaperGlow, 108f, 92f, 74f, 62f);
                            g.FillEllipse(innerPaperGlow, 82f, 126f, 88f, 54f);
                        }
                    }

                    // 5. Fine horizontal woven mesh lines curved softly with cylinder perspective
                    using (System.Drawing.Pen meshHorizDark = new System.Drawing.Pen(System.Drawing.Color.FromArgb(42, 78, 86, 100), 1.4f))
                    using (System.Drawing.Pen meshHorizLight = new System.Drawing.Pen(System.Drawing.Color.FromArgb(58, 255, 255, 255), 1.1f))
                    {
                        for (int row = 1; row <= 11; row++)
                        {
                            float t = row / 12f;
                            float ry = topY + (botY - topY) * t;
                            float lx = topLeftX + (botLeftX - topLeftX) * t;
                            float rx = topRightX + (botRightX - topRightX) * t;
                            float arcH = topEllH + (botEllH - topEllH) * t;
                            g.DrawArc(meshHorizDark, lx - 2f, ry - arcH * 0.5f, (rx - lx) + 4f, arcH, 8f, 164f);
                            g.DrawArc(meshHorizLight, lx - 2f, ry - arcH * 0.5f + 1.5f, (rx - lx) + 4f, arcH, 12f, 156f);
                        }
                    }

                    // 6. Iconic macOS vertical fluted metallic ribs (perspective-projected along front arc)
                    int ribCount = 11;
                    for (int i = 0; i < ribCount; i++)
                    {
                        double angle = Math.PI * (0.08 + 0.84 * (i / (double)(ribCount - 1)));
                        float cos = (float)Math.Cos(angle);
                        float sin = (float)Math.Sin(angle);

                        float topRx = (topRightX - topLeftX) * 0.5f;
                        float botRx = (botRightX - botLeftX) * 0.5f;
                        float cx = 128f;

                        float x1 = cx - cos * topRx;
                        float y1 = topY + sin * (topEllH * 0.5f);
                        float x2 = cx - cos * botRx;
                        float y2 = botY + sin * (botEllH * 0.5f);

                        using (System.Drawing.Pen ribShadow = new System.Drawing.Pen(System.Drawing.Color.FromArgb(72, 84, 92, 106), 2.8f))
                        using (System.Drawing.Pen ribHighlight = new System.Drawing.Pen(System.Drawing.Color.FromArgb(145, 255, 255, 255), 1.6f))
                        {
                            g.DrawLine(ribShadow, x1, y1, x2, y2);
                            g.DrawLine(ribHighlight, x1 + 1.7f, y1, x2 + 1.4f, y2);
                        }
                    }

                    // 7. Solid anodized aluminum bottom foot band
                    using (LinearGradientBrush footBrush = new LinearGradientBrush(
                        new RectangleF(botLeftX - 4f, botY - 12f, (botRightX - botLeftX) + 8f, 32f),
                        System.Drawing.Color.FromArgb(240, 178, 184, 194),
                        System.Drawing.Color.FromArgb(248, 128, 134, 146),
                        0f))
                    {
                        ColorBlend fcb = new ColorBlend(3);
                        fcb.Positions = new[] { 0f, 0.45f, 1f };
                        fcb.Colors = new[]
                        {
                            System.Drawing.Color.FromArgb(245, 146, 152, 164),
                            System.Drawing.Color.FromArgb(250, 232, 236, 242),
                            System.Drawing.Color.FromArgb(245, 132, 139, 152)
                        };
                        footBrush.InterpolationColors = fcb;
                        g.FillRectangle(footBrush, botLeftX - 6f, botY - 6f, (botRightX - botLeftX) + 12f, 36f);
                    }

                    g.Restore(savedState);

                    // Crisp outer metallic edge contour
                    using (System.Drawing.Pen outerEdge = new System.Drawing.Pen(System.Drawing.Color.FromArgb(130, 96, 103, 116), 2.2f))
                    {
                        g.DrawPath(outerEdge, bodyPath);
                    }
                }

                // 8. Polished brushed-aluminum top rim collar (3D ellipse ring)
                using (System.Drawing.Pen rimUnderShadow = new System.Drawing.Pen(System.Drawing.Color.FromArgb(95, 72, 78, 92), 6.5f))
                {
                    g.DrawEllipse(rimUnderShadow, topLeftX, topY - topEllH * 0.5f + 2f, topRightX - topLeftX, topEllH);
                }
                using (LinearGradientBrush rimGrad = new LinearGradientBrush(
                    topRimRect,
                    System.Drawing.Color.FromArgb(255, 248, 250, 254),
                    System.Drawing.Color.FromArgb(255, 168, 175, 188),
                    90f))
                using (System.Drawing.Pen rimRing = new System.Drawing.Pen(rimGrad, 5.2f))
                {
                    g.DrawEllipse(rimRing, topRimRect);
                }
                using (System.Drawing.Pen rimTopSpec = new System.Drawing.Pen(System.Drawing.Color.FromArgb(210, 255, 255, 255), 1.8f))
                {
                    g.DrawArc(rimTopSpec, topRimRect, 15f, 150f);
                }

                ImageSource src = GdiBitmapToFrozenImageSource(bmp);
                _cache[key] = src;
                return src;
            }
        }

        private static void DrawCrumpledPaper(Graphics g, float x, float y, float size, float brightness)
        {
            PointF[] poly = new[]
            {
                new PointF(x + size * 0.08f, y + size * 0.46f),
                new PointF(x + size * 0.28f, y + size * 0.10f),
                new PointF(x + size * 0.68f, y + size * 0.06f),
                new PointF(x + size * 0.94f, y + size * 0.38f),
                new PointF(x + size * 0.80f, y + size * 0.82f),
                new PointF(x + size * 0.26f, y + size * 0.84f)
            };
            int cTop = (int)Math.Min(255, 252 * brightness);
            int cBot = (int)Math.Min(255, 226 * brightness);
            using (LinearGradientBrush paperFill = new LinearGradientBrush(
                new RectangleF(x, y, size, size),
                System.Drawing.Color.FromArgb(252, cTop, cTop, Math.Min(255, cTop + 3)),
                System.Drawing.Color.FromArgb(250, cBot - 6, cBot - 2, cBot + 6),
                125f))
            using (System.Drawing.Pen crease = new System.Drawing.Pen(System.Drawing.Color.FromArgb(115, 148, 156, 170), 2.1f))
            using (System.Drawing.Pen hiCrease = new System.Drawing.Pen(System.Drawing.Color.FromArgb(180, 255, 255, 255), 1.4f))
            {
                g.FillPolygon(paperFill, poly);
                // Shaded paper facet for authentic 3D crumpled folds
                PointF[] facet = new[] { poly[1], poly[3], poly[4], new PointF(x + size * 0.48f, y + size * 0.56f) };
                using (SolidBrush facetShade = new SolidBrush(System.Drawing.Color.FromArgb(46, 130, 140, 158)))
                {
                    g.FillPolygon(facetShade, facet);
                }
                g.DrawPolygon(crease, poly);
                g.DrawLine(crease, poly[1], new PointF(x + size * 0.48f, y + size * 0.56f));
                g.DrawLine(crease, new PointF(x + size * 0.48f, y + size * 0.56f), poly[3]);
                g.DrawLine(hiCrease, poly[0], poly[2]);
            }
        }

        public static ImageSource CreateGenericAppIcon(string label)
        {
            using (Bitmap bmp = new Bitmap(256, 256, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using (Graphics g = SetupHighQualityGraphics(bmp))
            {
                DrawAppleSquircleBase(g,
                    System.Drawing.Color.FromArgb(255, 96, 106, 124),
                    System.Drawing.Color.FromArgb(255, 58, 64, 78));

                string letter = "A";
                if (!string.IsNullOrWhiteSpace(label))
                {
                    string file = Path.GetFileNameWithoutExtension(label);
                    if (!string.IsNullOrWhiteSpace(file))
                        letter = file.Substring(0, 1).ToUpperInvariant();
                }

                using (Font f = new Font("Segoe UI", 86f, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush wb = new SolidBrush(System.Drawing.Color.FromArgb(240, 255, 255, 255)))
                using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString(letter, f, wb, new RectangleF(24f, 22f, 208f, 208f), sf);
                }

                return GdiBitmapToFrozenImageSource(bmp);
            }
        }

        private static Graphics SetupHighQualityGraphics(Bitmap bmp)
        {
            Graphics g = Graphics.FromImage(bmp);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            return g;
        }

        private static RectangleF DrawAppleSquircleBase(Graphics g, System.Drawing.Color topColor, System.Drawing.Color bottomColor)
        {
            RectangleF shadowRect = new RectangleF(24f, 29f, 208f, 208f);
            using (GraphicsPath sp = CreateSquirclePath(shadowRect, 47f))
            using (SolidBrush sb = new SolidBrush(System.Drawing.Color.FromArgb(54, 0, 0, 0)))
            {
                g.FillPath(sb, sp);
            }

            RectangleF cardRect = new RectangleF(24f, 22f, 208f, 208f);
            using (GraphicsPath path = CreateSquirclePath(cardRect, 47f))
            {
                using (LinearGradientBrush br = new LinearGradientBrush(cardRect, topColor, bottomColor, 90f))
                {
                    g.FillPath(br, path);
                }
                using (System.Drawing.Pen hi = new System.Drawing.Pen(System.Drawing.Color.FromArgb(95, 255, 255, 255), 2.2f))
                {
                    g.DrawPath(hi, path);
                }
            }
            return cardRect;
        }

        private static GraphicsPath CreateSquirclePath(RectangleF r, float radius)
        {
            // Continuous-curvature Bezier superellipse approximation matching Apple iOS/macOS squircle
            GraphicsPath path = new GraphicsPath();
            float k = Math.Min(radius, Math.Min(r.Width, r.Height) * 0.46f);
            float c = k * 0.14f;

            path.StartFigure();
            // Top edge -> Top-Right corner
            path.AddLine(r.Left + k, r.Top, r.Right - k, r.Top);
            path.AddBezier(r.Right - k, r.Top, r.Right - c, r.Top, r.Right, r.Top + c, r.Right, r.Top + k);
            // Right edge -> Bottom-Right corner
            path.AddLine(r.Right, r.Top + k, r.Right, r.Bottom - k);
            path.AddBezier(r.Right, r.Bottom - k, r.Right, r.Bottom - c, r.Right - c, r.Bottom, r.Right - k, r.Bottom);
            // Bottom edge -> Bottom-Left corner
            path.AddLine(r.Right - k, r.Bottom, r.Left + k, r.Bottom);
            path.AddBezier(r.Left + k, r.Bottom, r.Left + c, r.Bottom, r.Left, r.Bottom - c, r.Left, r.Bottom - k);
            // Left edge -> Top-Left corner
            path.AddLine(r.Left, r.Bottom - k, r.Left, r.Top + k);
            path.AddBezier(r.Left, r.Top + k, r.Left, r.Top + c, r.Left + c, r.Top, r.Left + k, r.Top);
            path.CloseFigure();
            return path;
        }

        private static GraphicsPath CreateRoundedPillPath(float x, float y, float w, float h)
        {
            GraphicsPath path = new GraphicsPath();
            path.AddArc(x, y, h, h, 90f, 180f);
            path.AddArc(x + w - h, y, h, h, 270f, 180f);
            path.CloseFigure();
            return path;
        }

        private static ImageSource GdiBitmapToFrozenImageSource(Bitmap bmp)
        {
            IntPtr hBitmap = bmp.GetHbitmap();
            try
            {
                BitmapSource src = Imaging.CreateBitmapSourceFromHBitmap(
                    hBitmap,
                    IntPtr.Zero,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                src.Freeze();
                return src;
            }
            finally
            {
                NativeMethods.DeleteObject(hBitmap);
            }
        }
    }
}
