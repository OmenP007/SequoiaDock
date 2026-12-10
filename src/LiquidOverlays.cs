using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace SequoiaDock
{
    // =========================================================================
    // 1. Interactive Liquid Glass Folder Stack (Grid & List Views!)
    // =========================================================================
    public class FolderStackWindow : Window
    {
        private readonly string _folderPath;
        private readonly string _displayTitle;
        private readonly bool _lightTheme;
        private readonly Point _anchorBottomCenterDip;
        private readonly DockConfig _config;
        private readonly FileSystemInfo[] _entries;

        private readonly StackPanel _contentHost;
        private readonly Border _btnGrid;
        private readonly Border _btnList;
        private readonly Color _tileHover;
        private readonly Color _fgMain;
        private readonly Color _fgMuted;
        private bool _isListMode;

        public FolderStackWindow(string folderPath, string displayTitle, bool lightTheme, Point anchorBottomCenterDip, DockConfig config)
        {
            _folderPath = folderPath;
            _displayTitle = displayTitle;
            _lightTheme = lightTheme;
            _anchorBottomCenterDip = anchorBottomCenterDip;
            _config = config;
            _isListMode = (config != null && config.FolderStackListView);

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;

            Color bgTop = lightTheme ? Color.FromArgb(236, 248, 250, 255) : Color.FromArgb(228, 26, 31, 44);
            Color bgBot = lightTheme ? Color.FromArgb(244, 234, 239, 248) : Color.FromArgb(240, 16, 19, 28);
            _tileHover = lightTheme ? Color.FromArgb(215, 220, 232, 252) : Color.FromArgb(165, 58, 70, 96);
            _fgMain = lightTheme ? Color.FromRgb(20, 22, 28) : Color.FromRgb(245, 247, 252);
            _fgMuted = lightTheme ? Color.FromArgb(150, 45, 50, 65) : Color.FromArgb(165, 195, 206, 228);

            // Load up to 24 recent visible files/folders
            _entries = new FileSystemInfo[0];
            try
            {
                if (Directory.Exists(folderPath))
                {
                    _entries = new DirectoryInfo(folderPath)
                        .GetFileSystemInfos()
                        .Where(f => (f.Attributes & FileAttributes.Hidden) == 0)
                        .OrderByDescending(f => f.LastWriteTimeUtc)
                        .Take(24)
                        .ToArray();
                }
            }
            catch { }

            Border shell = new Border
            {
                Margin = new Thickness(16),
                Width = 432,
                CornerRadius = new CornerRadius(24),
                Background = new LinearGradientBrush(bgTop, bgBot, 90.0),
                BorderBrush = new LinearGradientBrush(
                    lightTheme ? Color.FromArgb(230, 255, 255, 255) : Color.FromArgb(155, 255, 255, 255),
                    lightTheme ? Color.FromArgb(75, 110, 160, 215) : Color.FromArgb(68, 100, 190, 255),
                    42.0),
                BorderThickness = new Thickness(1.4),
                Padding = new Thickness(16, 14, 16, 15),
                Effect = new DropShadowEffect
                {
                    BlurRadius = 30,
                    ShadowDepth = 10,
                    Opacity = lightTheme ? 0.24 : 0.54,
                    Color = Colors.Black
                }
            };

            StackPanel root = new StackPanel();

            // Header Row: Title | [Grille / Liste] Segmented Toggle | Explorer Link | Close
            Grid hdr = new Grid { Margin = new Thickness(2, 0, 2, 12) };
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock titleBlk = new TextBlock
            {
                Text = _displayTitle,
                FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"),
                FontSize = 14.8,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(_fgMain),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(titleBlk, 0);

            // Segmented View Mode Switch (Grille | Liste)
            Border segBox = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(lightTheme ? Color.FromArgb(30, 0, 0, 0) : Color.FromArgb(36, 255, 255, 255)),
                Padding = new Thickness(2),
                Margin = new Thickness(6, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            StackPanel segRow = new StackPanel { Orientation = Orientation.Horizontal };
            _btnGrid = BuildSegBtn("Grille", () => SetViewMode(false));
            _btnList = BuildSegBtn("Liste", () => SetViewMode(true));
            segRow.Children.Add(_btnGrid);
            segRow.Children.Add(_btnList);
            segBox.Child = segRow;
            Grid.SetColumn(segBox, 1);

            Border openExpBtn = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.FromArgb(42, 76, 194, 255)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(80, 76, 194, 255)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 4.5, 9, 4.5),
                Margin = new Thickness(0, 0, 6, 0),
                Cursor = Cursors.Hand,
                ToolTip = "Ouvrir dans l'Explorateur Windows",
                Child = new TextBlock
                {
                    Text = "Ouvrir ↗",
                    FontSize = 11.2,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(lightTheme ? Color.FromRgb(0, 102, 204) : Color.FromRgb(110, 210, 255))
                }
            };
            openExpBtn.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
            openExpBtn.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                Close();
                try { Process.Start(new ProcessStartInfo(_folderPath) { UseShellExecute = true }); } catch { }
            };
            Grid.SetColumn(openExpBtn, 2);

            Border closeBtn = new Border
            {
                Width = 26,
                Height = 26,
                CornerRadius = new CornerRadius(13),
                Background = new SolidColorBrush(lightTheme ? Color.FromArgb(26, 0, 0, 0) : Color.FromArgb(38, 255, 255, 255)),
                Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = "✕",
                    FontSize = 11,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(_fgMain),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            closeBtn.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
            closeBtn.MouseLeftButtonUp += (s, e) => { e.Handled = true; Close(); };
            Grid.SetColumn(closeBtn, 3);

            hdr.Children.Add(titleBlk);
            hdr.Children.Add(segBox);
            hdr.Children.Add(openExpBtn);
            hdr.Children.Add(closeBtn);
            root.Children.Add(hdr);

            _contentHost = new StackPanel();
            ScrollViewer scroller = new ScrollViewer
            {
                MaxHeight = 340,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = _contentHost
            };
            root.Children.Add(scroller);

            shell.Child = root;
            Content = shell;

            RebuildEntriesView();

            Loaded += (s, e) =>
            {
                RepositionAboveAnchor();
                Activate();
            };

            Deactivated += (s, e) => { try { Close(); } catch { } };
            KeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
        }

        private Border BuildSegBtn(string text, Action onClick)
        {
            Border b = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 3, 8, 3),
                Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = text,
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(_fgMain)
                }
            };
            b.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; onClick(); };
            return b;
        }

        private void SetViewMode(bool listMode)
        {
            if (_isListMode == listMode) return;
            _isListMode = listMode;
            if (_config != null)
            {
                _config.FolderStackListView = listMode;
                _config.Save();
            }
            RebuildEntriesView();
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(RepositionAboveAnchor));
        }

        private void RepositionAboveAnchor()
        {
            UpdateLayout();
            double w = ActualWidth > 10 ? ActualWidth : 464;
            double h = ActualHeight > 10 ? ActualHeight : 320;
            double screenW = SystemParameters.PrimaryScreenWidth;
            Left = Math.Max(8, Math.Min(screenW - w - 8, _anchorBottomCenterDip.X - w * 0.5));
            Top = Math.Max(8, _anchorBottomCenterDip.Y - h + 6);
        }

        private void RebuildEntriesView()
        {
            Brush activeBg = new LinearGradientBrush(Color.FromRgb(42, 168, 255), Color.FromRgb(10, 122, 245), 45.0);
            _btnGrid.Background = _isListMode ? Brushes.Transparent : activeBg;
            _btnList.Background = _isListMode ? activeBg : Brushes.Transparent;
            ((TextBlock)_btnGrid.Child).Foreground = _isListMode ? new SolidColorBrush(_fgMuted) : Brushes.White;
            ((TextBlock)_btnList.Child).Foreground = _isListMode ? Brushes.White : new SolidColorBrush(_fgMuted);

            _contentHost.Children.Clear();

            if (_entries.Length == 0)
            {
                _contentHost.Children.Add(new TextBlock
                {
                    Text = "Ce dossier est vide.",
                    FontSize = 12.5,
                    Foreground = new SolidColorBrush(_fgMuted),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 28, 0, 28)
                });
                return;
            }

            if (_isListMode)
            {
                // Clean macOS List Stack View (icon + name + size + modified date)
                foreach (FileSystemInfo fsi in _entries)
                {
                    string itemPath = fsi.FullName;
                    Border row = new Border
                    {
                        CornerRadius = new CornerRadius(10),
                        Background = Brushes.Transparent,
                        Padding = new Thickness(8, 6, 10, 6),
                        Margin = new Thickness(0, 1, 0, 1),
                        Cursor = Cursors.Hand,
                        ToolTip = fsi.Name + "\nClic gauche : Ouvrir · Clic droit : Afficher dans le dossier"
                    };

                    Grid g = new Grid();
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    Image ico = new Image
                    {
                        Source = IconExtractor.GetFileOrThumbnailIcon(itemPath),
                        Width = 26,
                        Height = 26,
                        Stretch = Stretch.Uniform,
                        Margin = new Thickness(0, 0, 10, 0),
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    RenderOptions.SetBitmapScalingMode(ico, BitmapScalingMode.HighQuality);
                    Grid.SetColumn(ico, 0);

                    TextBlock nameBlk = new TextBlock
                    {
                        Text = fsi.Name,
                        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                        FontSize = 12.2,
                        FontWeight = FontWeights.Medium,
                        Foreground = new SolidColorBrush(_fgMain),
                        VerticalAlignment = VerticalAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    };
                    Grid.SetColumn(nameBlk, 1);

                    string meta = FormatItemMeta(fsi);
                    TextBlock metaBlk = new TextBlock
                    {
                        Text = meta,
                        FontSize = 10.8,
                        Foreground = new SolidColorBrush(_fgMuted),
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(10, 0, 0, 0)
                    };
                    Grid.SetColumn(metaBlk, 2);

                    g.Children.Add(ico);
                    g.Children.Add(nameBlk);
                    g.Children.Add(metaBlk);
                    row.Child = g;

                    WireEntryInteractions(row, itemPath);
                    _contentHost.Children.Add(row);
                }
            }
            else
            {
                // 4-Column File/Folder Thumbnail Grid
                UniformGrid grid = new UniformGrid { Columns = 4 };
                foreach (FileSystemInfo fsi in _entries.Take(16))
                {
                    string itemPath = fsi.FullName;
                    Border cell = new Border
                    {
                        CornerRadius = new CornerRadius(13),
                        Background = Brushes.Transparent,
                        Padding = new Thickness(6, 8, 6, 8),
                        Margin = new Thickness(2),
                        Cursor = Cursors.Hand,
                        ToolTip = fsi.Name + "\nClic gauche : Ouvrir · Clic droit : Afficher dans le dossier"
                    };

                    StackPanel sp = new StackPanel();
                    Image img = new Image
                    {
                        Source = IconExtractor.GetFileOrThumbnailIcon(itemPath),
                        Width = 46,
                        Height = 46,
                        Stretch = Stretch.Uniform,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Margin = new Thickness(0, 0, 0, 6)
                    };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);

                    TextBlock lbl = new TextBlock
                    {
                        Text = fsi.Name,
                        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                        FontSize = 11,
                        Foreground = new SolidColorBrush(_fgMain),
                        TextAlignment = TextAlignment.Center,
                        TextWrapping = TextWrapping.Wrap,
                        MaxHeight = 30,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    };

                    sp.Children.Add(img);
                    sp.Children.Add(lbl);
                    cell.Child = sp;

                    WireEntryInteractions(cell, itemPath);
                    grid.Children.Add(cell);
                }
                _contentHost.Children.Add(grid);
            }
        }

        private void WireEntryInteractions(Border container, string itemPath)
        {
            container.MouseEnter += (s, e) => container.Background = new SolidColorBrush(_tileHover);
            container.MouseLeave += (s, e) => container.Background = Brushes.Transparent;
            container.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
            container.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                Close();
                try { Process.Start(new ProcessStartInfo(itemPath) { UseShellExecute = true }); } catch { }
            };
            container.MouseRightButtonUp += (s, e) =>
            {
                e.Handled = true;
                Close();
                try { Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + itemPath + "\"") { UseShellExecute = true }); } catch { }
            };
        }

        private static string FormatItemMeta(FileSystemInfo fsi)
        {
            string dateStr = fsi.LastWriteTime.ToString("dd/MM HH:mm", CultureInfo.InvariantCulture);
            FileInfo fi = fsi as FileInfo;
            if (fi == null) return "Dossier · " + dateStr;

            double len = fi.Length;
            string sizeStr;
            if (len >= 1024.0 * 1024.0 * 1024.0) sizeStr = (len / (1024.0 * 1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture) + " Go";
            else if (len >= 1024.0 * 1024.0) sizeStr = (len / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture) + " Mo";
            else if (len >= 1024.0) sizeStr = Math.Round(len / 1024.0).ToString("0", CultureInfo.InvariantCulture) + " Ko";
            else sizeStr = fi.Length + " o";

            return sizeStr + " · " + dateStr;
        }
    }

    // =========================================================================
    // 2. Floating Apple Liquid Glass Volume / Action OSD Pill
    // =========================================================================
    public class LiquidVolumeOsdWindow : Window
    {
        private readonly ContentControl _iconHost;
        private readonly TextBlock _pctBlk;
        private readonly Border _fillBar;
        private readonly DispatcherTimer _hideTimer;

        public LiquidVolumeOsdWindow()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            IsHitTestVisible = false;

            Border pill = new Border
            {
                Margin = new Thickness(12),
                Width = 224,
                Height = 44,
                CornerRadius = new CornerRadius(22),
                Background = new LinearGradientBrush(
                    Color.FromArgb(228, 28, 34, 48),
                    Color.FromArgb(240, 16, 20, 30),
                    90.0),
                BorderBrush = new LinearGradientBrush(
                    Color.FromArgb(165, 255, 255, 255),
                    Color.FromArgb(75, 95, 195, 255),
                    45.0),
                BorderThickness = new Thickness(1.3),
                Padding = new Thickness(14, 0, 14, 0),
                Effect = new DropShadowEffect
                {
                    BlurRadius = 20,
                    ShadowDepth = 6,
                    Opacity = 0.48,
                    Color = Colors.Black
                }
            };

            Grid g = new Grid { VerticalAlignment = VerticalAlignment.Center };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _iconHost = new ContentControl
            {
                Content = VectorGlyphs.Create(ControlGlyph.VolumeHigh, 16, Brushes.White),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            };
            Grid.SetColumn(_iconHost, 0);

            Border track = new Border
            {
                Height = 7,
                CornerRadius = new CornerRadius(3.5),
                Background = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)),
                VerticalAlignment = VerticalAlignment.Center,
                ClipToBounds = true
            };
            Canvas c = new Canvas();
            _fillBar = new Border
            {
                Height = 7,
                CornerRadius = new CornerRadius(3.5),
                Background = new LinearGradientBrush(Color.FromRgb(92, 218, 255), Color.FromRgb(10, 132, 255), 0.0)
            };
            c.Children.Add(_fillBar);
            track.Child = c;
            Grid.SetColumn(track, 1);

            _pctBlk = new TextBlock
            {
                Text = "50%",
                Width = 38,
                TextAlignment = TextAlignment.Right,
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            };
            Grid.SetColumn(_pctBlk, 2);

            g.Children.Add(_iconHost);
            g.Children.Add(track);
            g.Children.Add(_pctBlk);
            pill.Child = g;
            Content = pill;

            SourceInitialized += (s, e) =>
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                long ex = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE);
                ex |= NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TRANSPARENT;
                NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, ex);
            };

            _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1350) };
            _hideTimer.Tick += (s, e) =>
            {
                _hideTimer.Stop();
                Hide();
            };

            Closed += (s, e) => { _hideTimer.Stop(); };
        }

        public void ShowVolumeToast(int percent, bool muted, double centerScreenX, double bottomAnchorScreenY)
        {
            ControlGlyph glyph = (muted || percent == 0)
                ? ControlGlyph.VolumeMute
                : (percent < 38 ? ControlGlyph.VolumeLow : ControlGlyph.VolumeHigh);
            _iconHost.Content = VectorGlyphs.Create(glyph, 16, Brushes.White);
            _pctBlk.Text = muted ? "Muet" : (percent + "%");
            _fillBar.Width = muted ? 0 : Math.Max(0, 122.0 * (percent / 100.0));

            if (!IsVisible) Show();
            UpdateLayout();

            double w = ActualWidth > 10 ? ActualWidth : 248;
            double h = ActualHeight > 10 ? ActualHeight : 68;
            double screenW = SystemParameters.PrimaryScreenWidth;
            Left = Math.Max(8.0, Math.Min(screenW - w - 8.0, centerScreenX - w * 0.5));
            Top = Math.Max(8.0, bottomAnchorScreenY - h - 6);

            _hideTimer.Stop();
            _hideTimer.Start();
        }
    }
}
