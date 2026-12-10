using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;

namespace SequoiaDock
{
    public class WindowPreviewPopup : Window
    {
        private class RegisteredCard
        {
            public IntPtr SourceWindow;
            public IntPtr ThumbnailId;
            public Border HostSlot;
        }

        private IntPtr _hwnd = IntPtr.Zero;
        private double _dpiX = 1.0;
        private double _dpiY = 1.0;

        private readonly Border _outerBorder;
        private readonly StackPanel _cardsRow;
        private readonly List<RegisteredCard> _activeThumbnails = new List<RegisteredCard>();

        private DockItem _currentItem;
        private bool _lastLightTheme = false;
        private double _lastAnchorX = double.NaN;
        private double _lastAnchorY = double.NaN;
        private Action _onWindowActionCompleted;

        public DockItem CurrentItem { get { return _currentItem; } }

        public WindowPreviewPopup(Action onWindowActionCompleted)
        {
            _onWindowActionCompleted = onWindowActionCompleted;

            Title = "SequoiaDockPreview";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = false; // Non-layered DWM HWND required for hardware 60fps DwmRegisterThumbnail!
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            SizeToContent = SizeToContent.Manual;
            Background = Brushes.Transparent;

            WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                CaptionHeight = 0,
                ResizeBorderThickness = new Thickness(0),
                GlassFrameThickness = new Thickness(-1),
                CornerRadius = new CornerRadius(0),
                UseAeroCaptionButtons = false
            });

            _cardsRow = new StackPanel
            {
                Orientation = Orientation.Horizontal
            };

            _outerBorder = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8)
            };
            _outerBorder.Child = _cardsRow;

            Content = _outerBorder;

            SourceInitialized += OnPopupSourceInitialized;
            Closed += (s, e) => UnregisterAllThumbnails();
        }

        private void OnPopupSourceInitialized(object sender, EventArgs e)
        {
            _hwnd = new WindowInteropHelper(this).Handle;

            long ex = NativeMethods.GetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE);
            ex |= NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE;
            ex &= ~NativeMethods.WS_EX_APPWINDOW;
            NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE, ex);

            HwndSource src = HwndSource.FromHwnd(_hwnd);
            if (src != null && src.CompositionTarget != null)
            {
                src.CompositionTarget.BackgroundColor = Colors.Transparent;
                _dpiX = src.CompositionTarget.TransformToDevice.M11;
                _dpiY = src.CompositionTarget.TransformToDevice.M22;
            }

            TaskbarController.EnableAcrylicBlurOnWindow(_hwnd, 0xCC24201Eu);
        }

        public void ShowOrUpdateForItem(DockItem item, double anchorCenterX, double anchorTopOfDockY, DockThemeMode theme, double dpiX, double dpiY)
        {
            if (item == null || item.Windows == null || item.Windows.Count == 0)
            {
                HidePreview();
                return;
            }

            if (dpiX > 0.5) _dpiX = dpiX;
            if (dpiY > 0.5) _dpiY = dpiY;

            bool light = (theme == DockThemeMode.SonomaLight);
            bool sameItemAndWindows = (_currentItem == item) &&
                                      IsVisible &&
                                      (_lastLightTheme == light) &&
                                      HasSameWindowHandles(item.Windows);

            // Fast-path: avoid calling SetWindowPos / UpdateLayout / DWM thumbnail updates 60-144x/sec when unchanged!
            if (sameItemAndWindows &&
                !double.IsNaN(_lastAnchorX) &&
                Math.Abs(anchorCenterX - _lastAnchorX) < 1.5 &&
                Math.Abs(anchorTopOfDockY - _lastAnchorY) < 1.5)
            {
                return;
            }

            bool needsRebuild = !sameItemAndWindows;
            if (needsRebuild)
            {
                _currentItem = item;
                _lastLightTheme = light;
                RebuildCardsUI(item, light);
            }

            // Measure exact size of card strip
            _outerBorder.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Size desired = _outerBorder.DesiredSize;
            double winW = Math.Max(220.0, Math.Ceiling(desired.Width));
            double winH = Math.Max(164.0, Math.Ceiling(desired.Height));

            double screenW = SystemParameters.PrimaryScreenWidth;
            double targetLeft = Math.Round(anchorCenterX - winW * 0.5);
            if (targetLeft < 8.0) targetLeft = 8.0;
            if (targetLeft + winW > screenW - 8.0) targetLeft = screenW - winW - 8.0;

            double targetTop = Math.Max(8.0, Math.Round(anchorTopOfDockY - winH - 12.0));

            _lastAnchorX = anchorCenterX;
            _lastAnchorY = anchorTopOfDockY;

            Width = winW;
            Height = winH;
            Left = targetLeft;
            Top = targetTop;

            bool justShown = false;
            if (!IsVisible)
            {
                Show();
                justShown = true;
                if (_hwnd != IntPtr.Zero)
                {
                    uint tint = light ? 0xCCF5F2F0u : 0xCC26211Eu;
                    TaskbarController.EnableAcrylicBlurOnWindow(_hwnd, tint);
                }
            }

            // Ensure topmost & accurate high-DPI pixel bounds without stealing focus
            if (_hwnd != IntPtr.Zero)
            {
                NativeMethods.SetWindowPos(
                    _hwnd,
                    NativeMethods.HWND_TOPMOST,
                    (int)Math.Round(targetLeft * _dpiX),
                    (int)Math.Round(targetTop * _dpiY),
                    (int)Math.Round(winW * _dpiX),
                    (int)Math.Round(winH * _dpiY),
                    NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
            }

            if (needsRebuild || justShown)
            {
                UpdateLayout();
                RefreshDwmThumbnailRects();
            }
        }

        public void HidePreview()
        {
            UnregisterAllThumbnails();
            _currentItem = null;
            _lastAnchorX = double.NaN;
            _lastAnchorY = double.NaN;
            if (IsVisible)
            {
                Hide();
            }
        }

        public bool IsCursorOverOrInBridge()
        {
            if (!IsVisible) return false;

            NativeMethods.POINT pt;
            if (!NativeMethods.GetCursorPos(out pt)) return false;

            double dipX = pt.X / _dpiX;
            double dipY = pt.Y / _dpiY;

            // Generous 32px downward bridge connecting the popup bottom right down to the magnified Dock icon
            return dipX >= Left - 12.0 &&
                   dipX <= Left + Width + 12.0 &&
                   dipY >= Top - 8.0 &&
                   dipY <= Top + Height + 34.0;
        }

        private bool HasSameWindowHandles(List<RunningWindowInfo> wins)
        {
            var subset = wins.Take(4).ToList();
            if (subset.Count != _activeThumbnails.Count) return false;
            for (int i = 0; i < subset.Count; i++)
            {
                if (_activeThumbnails[i].SourceWindow != subset[i].Handle)
                    return false;
            }
            return true;
        }

        private void RebuildCardsUI(DockItem item, bool light)
        {
            UnregisterAllThumbnails();
            _cardsRow.Children.Clear();

            Color frameBg = light ? Color.FromArgb(225, 244, 246, 250) : Color.FromArgb(225, 28, 30, 38);
            Color frameBorder = light ? Color.FromArgb(52, 0, 0, 0) : Color.FromArgb(62, 255, 255, 255);
            Color cardBg = light ? Color.FromArgb(145, 255, 255, 255) : Color.FromArgb(135, 48, 52, 64);
            Color cardHoverBg = light ? Color.FromArgb(225, 224, 234, 250) : Color.FromArgb(195, 62, 72, 94);
            Color cardBorder = light ? Color.FromArgb(30, 0, 0, 0) : Color.FromArgb(40, 255, 255, 255);
            Color fgMain = light ? Color.FromRgb(22, 24, 28) : Color.FromRgb(244, 246, 250);
            Color fgSub = light ? Color.FromArgb(150, 50, 54, 66) : Color.FromArgb(165, 195, 202, 218);

            _outerBorder.Background = new SolidColorBrush(frameBg);
            _outerBorder.BorderBrush = new SolidColorBrush(frameBorder);

            List<RunningWindowInfo> wins = item.Windows.Take(4).ToList();

            for (int idx = 0; idx < wins.Count; idx++)
            {
                RunningWindowInfo winInfo = wins[idx];

                Border card = new Border
                {
                    Width = 226,
                    CornerRadius = new CornerRadius(10),
                    Background = new SolidColorBrush(cardBg),
                    BorderBrush = winInfo.IsForeground
                        ? new SolidColorBrush(Color.FromArgb(190, 10, 132, 255))
                        : new SolidColorBrush(cardBorder),
                    BorderThickness = new Thickness(winInfo.IsForeground ? 1.5 : 1.0),
                    Padding = new Thickness(9, 7, 9, 9),
                    Margin = new Thickness(idx == 0 ? 0 : 8, 0, 0, 0),
                    Cursor = Cursors.Hand
                };

                StackPanel cardStack = new StackPanel();

                // Header: Mini Icon + Window Title + Close (✕) Button
                Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 7) };
                hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                Image miniIcon = new Image
                {
                    Source = item.IconSource,
                    Width = 16,
                    Height = 16,
                    Margin = new Thickness(0, 0, 7, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                RenderOptions.SetBitmapScalingMode(miniIcon, BitmapScalingMode.HighQuality);
                Grid.SetColumn(miniIcon, 0);

                string displayTitle = string.IsNullOrWhiteSpace(winInfo.Title) ? item.DisplayName : winInfo.Title;
                if (winInfo.IsMinimized) displayTitle = "⎯ " + displayTitle;

                TextBlock titleTxt = new TextBlock
                {
                    Text = displayTitle,
                    FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                    FontSize = 11.5,
                    FontWeight = FontWeights.Medium,
                    Foreground = new SolidColorBrush(winInfo.IsMinimized ? fgSub : fgMain),
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                Grid.SetColumn(titleTxt, 1);

                Border closeWinBtn = new Border
                {
                    Width = 20,
                    Height = 20,
                    CornerRadius = new CornerRadius(10),
                    Background = Brushes.Transparent,
                    Margin = new Thickness(6, 0, 0, 0),
                    Cursor = Cursors.Hand,
                    ToolTip = "Fermer cette fenêtre",
                    Child = new TextBlock
                    {
                        Text = "✕",
                        FontSize = 10,
                        FontWeight = FontWeights.Bold,
                        Foreground = new SolidColorBrush(fgSub),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };
                closeWinBtn.MouseEnter += (s, e) =>
                {
                    closeWinBtn.Background = new SolidColorBrush(Color.FromRgb(255, 69, 58));
                    ((TextBlock)closeWinBtn.Child).Foreground = Brushes.White;
                };
                closeWinBtn.MouseLeave += (s, e) =>
                {
                    closeWinBtn.Background = Brushes.Transparent;
                    ((TextBlock)closeWinBtn.Child).Foreground = new SolidColorBrush(fgSub);
                };

                IntPtr targetHwnd = winInfo.Handle;
                closeWinBtn.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
                closeWinBtn.MouseLeftButtonUp += (s, e) =>
                {
                    e.Handled = true;
                    NativeMethods.PostMessage(targetHwnd, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                    HidePreview();
                    if (_onWindowActionCompleted != null)
                        Dispatcher.BeginInvoke(DispatcherPriority.Background, _onWindowActionCompleted);
                };
                Grid.SetColumn(closeWinBtn, 2);

                hdr.Children.Add(miniIcon);
                hdr.Children.Add(titleTxt);
                hdr.Children.Add(closeWinBtn);
                cardStack.Children.Add(hdr);

                // Live DWM Thumbnail Viewport Slot
                Border thumbHost = new Border
                {
                    Width = 206,
                    Height = 124,
                    CornerRadius = new CornerRadius(6),
                    Background = new SolidColorBrush(Color.FromArgb(72, 10, 12, 16)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)),
                    BorderThickness = new Thickness(1)
                };
                cardStack.Children.Add(thumbHost);

                card.Child = cardStack;

                bool isFg = winInfo.IsForeground;
                card.MouseEnter += (s, e) =>
                {
                    card.Background = new SolidColorBrush(cardHoverBg);
                    card.BorderBrush = new SolidColorBrush(Color.FromRgb(10, 132, 255));
                };
                card.MouseLeave += (s, e) =>
                {
                    card.Background = new SolidColorBrush(cardBg);
                    card.BorderBrush = isFg
                        ? new SolidColorBrush(Color.FromArgb(190, 10, 132, 255))
                        : new SolidColorBrush(cardBorder);
                };

                card.MouseLeftButtonUp += (s, e) =>
                {
                    e.Handled = true;
                    WindowTracker.ActivateOrRestoreWindow(targetHwnd);
                    HidePreview();
                    if (_onWindowActionCompleted != null)
                        Dispatcher.BeginInvoke(DispatcherPriority.Background, _onWindowActionCompleted);
                };

                card.MouseDown += (s, e) =>
                {
                    if (e.ChangedButton == MouseButton.Middle)
                    {
                        e.Handled = true;
                        NativeMethods.PostMessage(targetHwnd, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                        HidePreview();
                        if (_onWindowActionCompleted != null)
                            Dispatcher.BeginInvoke(DispatcherPriority.Background, _onWindowActionCompleted);
                    }
                };

                _cardsRow.Children.Add(card);
                _activeThumbnails.Add(new RegisteredCard
                {
                    SourceWindow = targetHwnd,
                    ThumbnailId = IntPtr.Zero,
                    HostSlot = thumbHost
                });
            }
        }

        private void RefreshDwmThumbnailRects()
        {
            if (_hwnd == IntPtr.Zero)
            {
                _hwnd = new WindowInteropHelper(this).Handle;
                if (_hwnd == IntPtr.Zero) return;
            }

            HwndSource src = HwndSource.FromHwnd(_hwnd);
            if (src != null && src.CompositionTarget != null)
            {
                _dpiX = src.CompositionTarget.TransformToDevice.M11;
                _dpiY = src.CompositionTarget.TransformToDevice.M22;
            }

            foreach (RegisteredCard reg in _activeThumbnails)
            {
                if (!NativeMethods.IsWindow(reg.SourceWindow))
                    continue;

                if (reg.ThumbnailId == IntPtr.Zero)
                {
                    IntPtr thumb;
                    if (NativeMethods.DwmRegisterThumbnail(_hwnd, reg.SourceWindow, out thumb) == 0)
                    {
                        reg.ThumbnailId = thumb;
                    }
                }

                if (reg.ThumbnailId == IntPtr.Zero)
                    continue;

                try
                {
                    Point topLeftDip = reg.HostSlot.TranslatePoint(new Point(3, 3), this);
                    double availW = Math.Max(10.0, (reg.HostSlot.ActualWidth - 6.0) * _dpiX);
                    double availH = Math.Max(10.0, (reg.HostSlot.ActualHeight - 6.0) * _dpiY);
                    double boxLeft = topLeftDip.X * _dpiX;
                    double boxTop = topLeftDip.Y * _dpiY;

                    // Preserve exact window aspect ratio inside thumbnail slot
                    NativeMethods.SIZE srcSize;
                    double drawW = availW;
                    double drawH = availH;
                    if (NativeMethods.DwmQueryThumbnailSourceSize(reg.ThumbnailId, out srcSize) == 0 &&
                        srcSize.cx > 0 && srcSize.cy > 0)
                    {
                        double scale = Math.Min(availW / srcSize.cx, availH / srcSize.cy);
                        drawW = srcSize.cx * scale;
                        drawH = srcSize.cy * scale;
                    }

                    int destL = (int)Math.Round(boxLeft + (availW - drawW) * 0.5);
                    int destT = (int)Math.Round(boxTop + (availH - drawH) * 0.5);
                    int destR = (int)Math.Round(destL + drawW);
                    int destB = (int)Math.Round(destT + drawH);

                    NativeMethods.DWM_THUMBNAIL_PROPERTIES props = new NativeMethods.DWM_THUMBNAIL_PROPERTIES
                    {
                        dwFlags = NativeMethods.DWM_TNP_VISIBLE | NativeMethods.DWM_TNP_RECTDESTINATION | NativeMethods.DWM_TNP_OPACITY,
                        fVisible = true,
                        opacity = 255,
                        rcDestination = new NativeMethods.RECT
                        {
                            Left = destL,
                            Top = destT,
                            Right = destR,
                            Bottom = destB
                        }
                    };
                    NativeMethods.DwmUpdateThumbnailProperties(reg.ThumbnailId, ref props);
                }
                catch { }
            }
        }

        private void UnregisterAllThumbnails()
        {
            foreach (RegisteredCard reg in _activeThumbnails)
            {
                if (reg.ThumbnailId != IntPtr.Zero)
                {
                    try { NativeMethods.DwmUnregisterThumbnail(reg.ThumbnailId); } catch { }
                    reg.ThumbnailId = IntPtr.Zero;
                }
            }
            _activeThumbnails.Clear();
        }
    }
}
