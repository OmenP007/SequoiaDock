using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace SequoiaDock
{
    internal static class TaskbarController
    {
        private static bool _hasModifiedTaskbar = false;
        private static int _initialAppBarState = NativeMethods.ABS_ALWAYSONTOP;

        public static void ApplyTaskbarMode(TaskbarIntegrationMode mode)
        {
            try
            {
                IntPtr primaryTray = NativeMethods.FindWindow("Shell_TrayWnd", null);
                IntPtr secondaryTray = NativeMethods.FindWindow("Shell_SecondaryTrayWnd", null);

                if (!_hasModifiedTaskbar && primaryTray != IntPtr.Zero)
                {
                    NativeMethods.APPBARDATA abd = new NativeMethods.APPBARDATA();
                    abd.cbSize = Marshal.SizeOf(typeof(NativeMethods.APPBARDATA));
                    abd.hWnd = primaryTray;
                    _initialAppBarState = NativeMethods.SHAppBarMessage(NativeMethods.ABM_GETSTATE, ref abd).ToInt32();
                    _hasModifiedTaskbar = true;
                }

                if (mode == TaskbarIntegrationMode.ReplaceWindowsTaskbar)
                {
                    // Set auto-hide first so Windows work-area expands cleanly to full screen without a 48px dead strip
                    SetWindowsTaskbarAutoHide(primaryTray, true);
                    if (primaryTray != IntPtr.Zero)
                        NativeMethods.ShowWindow(primaryTray, NativeMethods.SW_HIDE);
                    if (secondaryTray != IntPtr.Zero)
                        NativeMethods.ShowWindow(secondaryTray, NativeMethods.SW_HIDE);
                }
                else if (mode == TaskbarIntegrationMode.AutoHideWindowsTaskbar)
                {
                    if (primaryTray != IntPtr.Zero)
                        NativeMethods.ShowWindow(primaryTray, NativeMethods.SW_SHOW);
                    if (secondaryTray != IntPtr.Zero)
                        NativeMethods.ShowWindow(secondaryTray, NativeMethods.SW_SHOW);
                    SetWindowsTaskbarAutoHide(primaryTray, true);
                }
                else
                {
                    RestoreWindowsTaskbar();
                }
            }
            catch { }
        }

        public static void EnforceHiddenIfReplacing(TaskbarIntegrationMode mode)
        {
            if (mode != TaskbarIntegrationMode.ReplaceWindowsTaskbar) return;
            try
            {
                IntPtr primaryTray = NativeMethods.FindWindow("Shell_TrayWnd", null);
                if (primaryTray != IntPtr.Zero && NativeMethods.IsWindowVisible(primaryTray))
                {
                    NativeMethods.ShowWindow(primaryTray, NativeMethods.SW_HIDE);
                }
            }
            catch { }
        }

        public static void RestoreWindowsTaskbar()
        {
            try
            {
                IntPtr primaryTray = NativeMethods.FindWindow("Shell_TrayWnd", null);
                IntPtr secondaryTray = NativeMethods.FindWindow("Shell_SecondaryTrayWnd", null);

                if (primaryTray != IntPtr.Zero)
                {
                    NativeMethods.APPBARDATA abd = new NativeMethods.APPBARDATA();
                    abd.cbSize = Marshal.SizeOf(typeof(NativeMethods.APPBARDATA));
                    abd.hWnd = primaryTray;
                    abd.lParam = new IntPtr(_hasModifiedTaskbar ? _initialAppBarState : NativeMethods.ABS_ALWAYSONTOP);
                    NativeMethods.SHAppBarMessage(NativeMethods.ABM_SETSTATE, ref abd);
                    NativeMethods.ShowWindow(primaryTray, NativeMethods.SW_SHOW);
                }

                if (secondaryTray != IntPtr.Zero)
                {
                    NativeMethods.ShowWindow(secondaryTray, NativeMethods.SW_SHOW);
                }
            }
            catch { }
        }

        private static void SetWindowsTaskbarAutoHide(IntPtr primaryTray, bool autoHide)
        {
            if (primaryTray == IntPtr.Zero) return;
            NativeMethods.APPBARDATA abd = new NativeMethods.APPBARDATA();
            abd.cbSize = Marshal.SizeOf(typeof(NativeMethods.APPBARDATA));
            abd.hWnd = primaryTray;
            abd.lParam = new IntPtr(autoHide ? NativeMethods.ABS_AUTOHIDE : NativeMethods.ABS_ALWAYSONTOP);
            NativeMethods.SHAppBarMessage(NativeMethods.ABM_SETSTATE, ref abd);
        }

        public static void SendWinShortcut(ushort secondKey)
        {
            try
            {
                if (secondKey == 0)
                {
                    NativeMethods.INPUT[] tapWin = new NativeMethods.INPUT[2];
                    tapWin[0].type = NativeMethods.INPUT_KEYBOARD;
                    tapWin[0].U.ki.wVk = NativeMethods.VK_LWIN;
                    tapWin[1].type = NativeMethods.INPUT_KEYBOARD;
                    tapWin[1].U.ki.wVk = NativeMethods.VK_LWIN;
                    tapWin[1].U.ki.dwFlags = NativeMethods.KEYEVENTF_KEYUP;
                    NativeMethods.SendInput(2, tapWin, Marshal.SizeOf(typeof(NativeMethods.INPUT)));
                    return;
                }

                NativeMethods.INPUT[] inputs = new NativeMethods.INPUT[4];
                inputs[0].type = NativeMethods.INPUT_KEYBOARD;
                inputs[0].U.ki.wVk = NativeMethods.VK_LWIN;

                inputs[1].type = NativeMethods.INPUT_KEYBOARD;
                inputs[1].U.ki.wVk = secondKey;

                inputs[2].type = NativeMethods.INPUT_KEYBOARD;
                inputs[2].U.ki.wVk = secondKey;
                inputs[2].U.ki.dwFlags = NativeMethods.KEYEVENTF_KEYUP;

                inputs[3].type = NativeMethods.INPUT_KEYBOARD;
                inputs[3].U.ki.wVk = NativeMethods.VK_LWIN;
                inputs[3].U.ki.dwFlags = NativeMethods.KEYEVENTF_KEYUP;

                NativeMethods.SendInput(4, inputs, Marshal.SizeOf(typeof(NativeMethods.INPUT)));
            }
            catch { }
        }

        public static void OpenStartMenu() { SendWinShortcut(0); }
        public static void OpenQuickSettings() { SendWinShortcut(NativeMethods.VK_A); }
        public static void OpenNotificationCenter() { SendWinShortcut(NativeMethods.VK_N); }
        public static void OpenWindowsSearch() { SendWinShortcut(NativeMethods.VK_S); }
        public static void OpenTaskView() { SendWinShortcut(NativeMethods.VK_TAB); }

        public static void SendVolumeCommand(IntPtr sourceHwnd, int command)
        {
            try
            {
                NativeMethods.SendMessage(sourceHwnd, NativeMethods.WM_APPCOMMAND, sourceHwnd, new IntPtr(command));
            }
            catch { }
        }

        public static void EnableAcrylicBlurOnWindow(IntPtr hwnd, uint abgrTintColor)
        {
            try
            {
                int roundPref = NativeMethods.DWMWCP_ROUND;
                NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, ref roundPref, sizeof(int));

                NativeMethods.AccentPolicy accent = new NativeMethods.AccentPolicy
                {
                    AccentState = NativeMethods.AccentState.ACCENT_ENABLE_ACRYLICBLURBEHIND,
                    AccentFlags = 2,
                    GradientColor = abgrTintColor
                };

                int size = Marshal.SizeOf(accent);
                IntPtr ptr = Marshal.AllocHGlobal(size);
                try
                {
                    Marshal.StructureToPtr(accent, ptr, false);
                    NativeMethods.WindowCompositionAttributeData data = new NativeMethods.WindowCompositionAttributeData
                    {
                        Attribute = NativeMethods.WindowCompositionAttribute.WCA_ACCENT_POLICY,
                        SizeOfData = size,
                        Data = ptr
                    };
                    NativeMethods.SetWindowCompositionAttribute(hwnd, ref data);
                }
                finally
                {
                    Marshal.FreeHGlobal(ptr);
                }
            }
            catch { }
        }
    }

    internal static class WallpaperGlassEngine
    {
        public static BitmapSource BuildBlurredDesktopVibrancyBrush(int targetWidth, int targetHeight, DockThemeMode theme)
        {
            try
            {
                string wpPath = GetCurrentWallpaperPath();
                if (string.IsNullOrEmpty(wpPath) || !File.Exists(wpPath))
                    return null;

                bool isLiquid = (theme == DockThemeMode.AppleLiquidGlass);
                bool isLightMode = (theme == DockThemeMode.SonomaLight);

                // Liquid Glass preserves higher optical detail & stronger refraction saturation
                int div = isLiquid ? 4 : 6;
                int smallW = Math.Max(180, targetWidth / div);
                int smallH = Math.Max(102, targetHeight / div);

                using (FileStream fs = new FileStream(wpPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (Image rawImg = Image.FromStream(fs))
                using (Bitmap smallBmp = new Bitmap(smallW, smallH, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(smallBmp))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.DrawImage(rawImg, new Rectangle(0, 0, smallW, smallH));
                    }

                    int blurRad = isLiquid ? 4 : 5;
                    float sat = isLiquid ? 1.54f : (isLightMode ? 1.25f : 1.42f);
                    ApplyVibrancyAndBoxBlur(smallBmp, blurRad, sat, theme);

                    IntPtr hBitmap = smallBmp.GetHbitmap();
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
            catch
            {
                return null;
            }
        }

        private static string GetCurrentWallpaperPath()
        {
            try
            {
                string transcoded = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    @"Microsoft\Windows\Themes\TranscodedWallpaper");
                if (File.Exists(transcoded))
                    return transcoded;

                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop"))
                {
                    if (key != null)
                    {
                        string val = key.GetValue("WallPaper") as string;
                        if (!string.IsNullOrEmpty(val) && File.Exists(val))
                            return val;
                    }
                }
            }
            catch { }
            return null;
        }

        private static void ApplyVibrancyAndBoxBlur(Bitmap bmp, int radius, float saturationBoost, DockThemeMode theme)
        {
            int w = bmp.Width;
            int h = bmp.Height;
            Rectangle rect = new Rectangle(0, 0, w, h);
            BitmapData data = bmp.LockBits(rect, ImageLockMode.ReadWrite, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try
            {
                int stride = data.Stride;
                int bytes = Math.Abs(stride) * h;
                byte[] buf = new byte[bytes];
                byte[] tmp = new byte[bytes];
                Marshal.Copy(data.Scan0, buf, 0, bytes);

                for (int i = 0; i < bytes; i += 4)
                {
                    float b = buf[i];
                    float g = buf[i + 1];
                    float r = buf[i + 2];
                    float lum = 0.299f * r + 0.587f * g + 0.114f * b;

                    r = lum + (r - lum) * saturationBoost;
                    g = lum + (g - lum) * saturationBoost;
                    b = lum + (b - lum) * saturationBoost;

                    if (theme == DockThemeMode.AppleLiquidGlass)
                    {
                        // Crystal Liquid Glass: keep 74% vibrant desktop light + subtle optical sapphire/ice glaze
                        r = r * 0.74f + 42f * 0.26f;
                        g = g * 0.74f + 48f * 0.26f;
                        b = b * 0.74f + 62f * 0.26f;
                    }
                    else if (theme == DockThemeMode.SonomaLight)
                    {
                        r = r * 0.42f + 244f * 0.58f;
                        g = g * 0.42f + 245f * 0.58f;
                        b = b * 0.42f + 250f * 0.58f;
                    }
                    else
                    {
                        r = r * 0.38f + 28f * 0.62f;
                        g = g * 0.38f + 29f * 0.62f;
                        b = b * 0.38f + 35f * 0.62f;
                    }

                    buf[i] = ClampByte(b);
                    buf[i + 1] = ClampByte(g);
                    buf[i + 2] = ClampByte(r);
                    buf[i + 3] = 255;
                }

                // 3-pass separable horizontal + vertical blur approximates true Gaussian blur smoothly
                for (int pass = 0; pass < 3; pass++)
                {
                    HorizontalBlur(buf, tmp, w, h, stride, radius);
                    VerticalBlur(tmp, buf, w, h, stride, radius);
                }

                Marshal.Copy(buf, 0, data.Scan0, bytes);
            }
            finally
            {
                bmp.UnlockBits(data);
            }
        }

        private static void HorizontalBlur(byte[] src, byte[] dst, int w, int h, int stride, int r)
        {
            float inv = 1f / (2 * r + 1);
            for (int y = 0; y < h; y++)
            {
                int row = y * stride;
                for (int x = 0; x < w; x++)
                {
                    int sumB = 0, sumG = 0, sumR = 0;
                    for (int k = -r; k <= r; k++)
                    {
                        int sx = x + k;
                        if (sx < 0) sx = 0;
                        else if (sx >= w) sx = w - 1;
                        int idx = row + sx * 4;
                        sumB += src[idx];
                        sumG += src[idx + 1];
                        sumR += src[idx + 2];
                    }
                    int dIdx = row + x * 4;
                    dst[dIdx] = (byte)(sumB * inv);
                    dst[dIdx + 1] = (byte)(sumG * inv);
                    dst[dIdx + 2] = (byte)(sumR * inv);
                    dst[dIdx + 3] = 255;
                }
            }
        }

        private static void VerticalBlur(byte[] src, byte[] dst, int w, int h, int stride, int r)
        {
            float inv = 1f / (2 * r + 1);
            for (int x = 0; x < w; x++)
            {
                int col = x * 4;
                for (int y = 0; y < h; y++)
                {
                    int sumB = 0, sumG = 0, sumR = 0;
                    for (int k = -r; k <= r; k++)
                    {
                        int sy = y + k;
                        if (sy < 0) sy = 0;
                        else if (sy >= h) sy = h - 1;
                        int idx = sy * stride + col;
                        sumB += src[idx];
                        sumG += src[idx + 1];
                        sumR += src[idx + 2];
                    }
                    int dIdx = y * stride + col;
                    dst[dIdx] = (byte)(sumB * inv);
                    dst[dIdx + 1] = (byte)(sumG * inv);
                    dst[dIdx + 2] = (byte)(sumR * inv);
                    dst[dIdx + 3] = 255;
                }
            }
        }

        private static byte ClampByte(float val)
        {
            if (val < 0f) return 0;
            if (val > 255f) return 255;
            return (byte)val;
        }
    }
}
