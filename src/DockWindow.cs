using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Polygon = System.Windows.Shapes.Polygon;
using System.Windows.Threading;
using Microsoft.Win32;

namespace SequoiaDock
{
    public class DockWindow : Window
    {
        private const double CanvasWindowHeight = 244.0;
        private const int HotkeyToggleAutoHide = 9101;
        private const int HotkeyToggleWinTaskbar = 9102;

        private readonly DockConfig _config;
        private readonly List<DockItem> _items = new List<DockItem>();

        private Canvas _rootCanvas;
        private Border _hitCatcher;
        private Border _pillShadowLayer;
        private Border _pillOuterHairline;
        private Border _pillVibrancyLayer;
        private Border _pillMaterialTint;
        private Border _pillMeniscusLayer;
        private Border _pillCursorCausticLayer;
        private RadialGradientBrush _cursorCausticBrush;
        private Border _pillInnerSpecular;
        private Canvas _itemsCanvas;

        // macOS Sequoia Floating Tooltip
        private Grid _tooltipContainer;
        private Border _tooltipBubble;
        private Polygon _tooltipCaret;
        private TextBlock _tooltipText;

        // Optional Native Win11 DWM Acrylic Companion Backdrop
        private Window _acrylicCompanion;
        private IntPtr _acrylicHwnd = IntPtr.Zero;
        private IntPtr _dockHwnd = IntPtr.Zero;

        private ImageBrush _wallpaperBrush;
        private double _screenW;
        private double _screenH;
        private double _dpiScaleX = 1.0;
        private double _dpiScaleY = 1.0;

        // Animation & physics state
        private bool _isRenderLoopActive = false;
        private readonly Stopwatch _frameTimer = new Stopwatch();
        private double _lastFrameSeconds = 0.0;

        private bool _isPointerInActiveZone = false;
        private double _pointerCanvasX = 0.0;
        private double _hoverBlend = 0.0;
        private DockItem _hoveredItem = null;
        private DockItem _pressedItem = null;

        private double _lastPillLeft = 0.0;
        private double _lastPillTop = 0.0;
        private double _lastPillWidth = 400.0;
        private double _lastPillHeight = 64.0;
        private double _totalRestingWidth = 400.0;

        private bool _shouldHideDock = false;
        private bool _isForegroundFullscreen = false;
        private double _currentHideSlideY = 0.0;
        private double _targetHideSlideY = 0.0;
        private DateTime _suppressAutoHideUntil = DateTime.MinValue;
        private DateTime _autoHideWakeStartUtc = DateTime.MinValue;

        private bool _lastRecycleBinFull = false;
        private long _lastRecycleBinCount = 0;

        private DispatcherTimer _systemPollTimer;
        private DockSettingsWindow _openSettingsWindow;
        private ControlCenterWindow _openControlCenter;
        private DateTime _lastControlCenterClosedUtc = DateTime.MinValue;
        private FolderStackWindow _openFolderStack;
        private string _openFolderStackKey = "";
        private DateTime _lastFolderStackClosedUtc = DateTime.MinValue;
        private MacContextMenuWindow _openContextMenu;
        private WindowPreviewPopup _previewPopup;
        private LiquidVolumeOsdWindow _volumeOsd;
        private DockItem _previewDwellCandidate = null;
        private double _previewDwellSeconds = 0.0;
        private double _previewGraceLeaveSeconds = 0.0;

        // Cursor caustic, drag-reorder & external file drop-on-app state
        private double _smoothedCursorX = 500.0;
        private Point _dragStartCanvasPt;
        private double _pointerCanvasY = 0.0;
        private bool _isDraggingPinnedIcon = false;
        private DockItem _draggedItem = null;
        private bool _isExternalFileDrag = false;
        private DockItem _externalDragTargetItem = null;
        private string _externalDragHintText = "";

        public DockWindow(DockConfig config)
        {
            _config = config;

            Title = "SequoiaDock";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            UseLayoutRounding = false;
            SnapsToDevicePixels = false;

            BuildVisualHierarchy();
            UpdateScreenMetrics();
            RebuildWallpaperVibrancy();
            ApplyMaterialTheme();
            BuildInitialDockItems();

            SourceInitialized += OnWindowSourceInitialized;
            Loaded += OnWindowLoaded;
            Closed += OnWindowClosed;
            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        }

        private void BuildVisualHierarchy()
        {
            _rootCanvas = new Canvas
            {
                Background = null,
                ClipToBounds = false
            };

            // 1. Soft Ambient & Contact Shadow behind Dock Pill
            _pillShadowLayer = new Border
            {
                IsHitTestVisible = false,
                Background = new SolidColorBrush(Color.FromArgb(255, 18, 18, 22)),
                Opacity = 0.42,
                Effect = new DropShadowEffect
                {
                    BlurRadius = 30,
                    ShadowDepth = 9,
                    Direction = 270,
                    Opacity = 0.88,
                    Color = Colors.Black
                }
            };

            // 2. Crisp 1px Outer Definition Ring
            _pillOuterHairline = new Border
            {
                IsHitTestVisible = false,
                BorderThickness = new Thickness(1)
            };

            // 3. Refracted Desktop Wallpaper Vibrancy Layer
            _pillVibrancyLayer = new Border
            {
                IsHitTestVisible = false
            };

            // 4. Translucent Frosted / Liquid Glass Tint
            _pillMaterialTint = new Border
            {
                IsHitTestVisible = false
            };

            // 4b. Apple Liquid Glass Convex Meniscus & Bottom Internal Bounce Layer
            _pillMeniscusLayer = new Border
            {
                IsHitTestVisible = false
            };

            // 4c. Dynamic Cursor Specular Caustic Spotlight Layer
            _cursorCausticBrush = new RadialGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute,
                RadiusX = 135,
                RadiusY = 75,
                GradientStops = new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb(66, 255, 255, 255), 0.0),
                    new GradientStop(Color.FromArgb(24, 165, 224, 255), 0.48),
                    new GradientStop(Color.FromArgb(0, 255, 255, 255), 1.0)
                }
            };
            _pillCursorCausticLayer = new Border
            {
                IsHitTestVisible = false,
                Background = _cursorCausticBrush,
                Opacity = 0.0
            };

            // 5. Delicate Apple Top-Lit Inner Specular Highlight Border
            _pillInnerSpecular = new Border
            {
                IsHitTestVisible = false,
                BorderThickness = new Thickness(1)
            };

            // 6. Interactive Hit-Test & Drag-Drop Catcher (0.4% alpha = OS hit-testable, 100% invisible!)
            _hitCatcher = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)),
                AllowDrop = true
            };
            _hitCatcher.MouseMove += OnDockMouseMove;
            _hitCatcher.MouseEnter += OnDockMouseEnter;
            _hitCatcher.MouseLeave += OnDockMouseLeave;
            _hitCatcher.MouseLeftButtonDown += OnDockMouseLeftDown;
            _hitCatcher.MouseLeftButtonUp += OnDockMouseLeftUp;
            _hitCatcher.MouseRightButtonUp += OnDockMouseRightUp;
            _hitCatcher.MouseDown += OnDockMouseDown;
            _hitCatcher.MouseWheel += OnDockMouseWheel;
            _hitCatcher.DragEnter += OnDockDragEnter;
            _hitCatcher.DragOver += OnDockDragOver;
            _hitCatcher.DragLeave += OnDockDragLeave;
            _hitCatcher.Drop += OnDockDrop;

            // 7. Dynamic Icons & Indicators Canvas
            _itemsCanvas = new Canvas
            {
                IsHitTestVisible = false,
                ClipToBounds = false
            };

            // 8. Floating macOS Sequoia Tooltip
            _tooltipContainer = new Grid
            {
                IsHitTestVisible = false,
                Opacity = 0.0
            };
            _tooltipContainer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _tooltipContainer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            _tooltipBubble = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(11, 5, 11, 5),
                Effect = new DropShadowEffect
                {
                    BlurRadius = 14,
                    ShadowDepth = 4,
                    Opacity = 0.36,
                    Color = Colors.Black
                }
            };
            _tooltipText = new TextBlock
            {
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = 12.5,
                FontWeight = FontWeights.Medium
            };
            _tooltipBubble.Child = _tooltipText;
            Grid.SetRow(_tooltipBubble, 0);

            _tooltipCaret = new Polygon
            {
                Points = new PointCollection { new Point(0, 0), new Point(10, 0), new Point(5, 5) },
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, -1, 0, 0)
            };
            Grid.SetRow(_tooltipCaret, 1);

            _tooltipContainer.Children.Add(_tooltipBubble);
            _tooltipContainer.Children.Add(_tooltipCaret);

            _rootCanvas.Children.Add(_pillShadowLayer);
            _rootCanvas.Children.Add(_pillOuterHairline);
            _rootCanvas.Children.Add(_pillVibrancyLayer);
            _rootCanvas.Children.Add(_pillMaterialTint);
            _rootCanvas.Children.Add(_pillMeniscusLayer);
            _rootCanvas.Children.Add(_pillCursorCausticLayer);
            _rootCanvas.Children.Add(_pillInnerSpecular);
            _rootCanvas.Children.Add(_itemsCanvas);
            _rootCanvas.Children.Add(_tooltipContainer);
            _rootCanvas.Children.Add(_hitCatcher);

            Content = _rootCanvas;
        }

        private void OnWindowSourceInitialized(object sender, EventArgs e)
        {
            _dockHwnd = new WindowInteropHelper(this).Handle;

            // Prevent appearing in Alt+Tab & prevent stealing active focus from foreground windows
            long exStyle = NativeMethods.GetWindowLongPtr(_dockHwnd, NativeMethods.GWL_EXSTYLE);
            exStyle |= NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE;
            exStyle &= ~NativeMethods.WS_EX_APPWINDOW;
            NativeMethods.SetWindowLongPtr(_dockHwnd, NativeMethods.GWL_EXSTYLE, exStyle);

            HwndSource src = HwndSource.FromHwnd(_dockHwnd);
            if (src != null)
            {
                src.AddHook(WndProc);
                if (src.CompositionTarget != null)
                {
                    _dpiScaleX = src.CompositionTarget.TransformToDevice.M11;
                    _dpiScaleY = src.CompositionTarget.TransformToDevice.M22;
                }
            }

            // Register global convenience hotkeys: Win+Alt+D (Auto-hide) & Win+Alt+T (Windows Taskbar panic toggle)
            NativeMethods.RegisterHotKey(_dockHwnd, HotkeyToggleAutoHide, NativeMethods.MOD_WIN | NativeMethods.MOD_ALT, 0x44 /* D */);
            NativeMethods.RegisterHotKey(_dockHwnd, HotkeyToggleWinTaskbar, NativeMethods.MOD_WIN | NativeMethods.MOD_ALT, 0x54 /* T */);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_HOTKEY)
            {
                int id = wParam.ToInt32();
                if (id == HotkeyToggleAutoHide)
                {
                    _config.VisibilityMode = (_config.VisibilityMode == DockVisibilityMode.AlwaysAutoHide)
                        ? DockVisibilityMode.AlwaysVisibleExceptFullscreen
                        : DockVisibilityMode.AlwaysAutoHide;
                    _config.Save();
                    EnsureRenderLoopRunning();
                    handled = true;
                }
                else if (id == HotkeyToggleWinTaskbar)
                {
                    ToggleNativeWindowsTaskbarQuick();
                    handled = true;
                }
            }
            return IntPtr.Zero;
        }

        private void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            UpdateScreenMetrics();
            _previewPopup = new WindowPreviewPopup(PollSystemWindows);
            SyncAcrylicCompanionState();
            TaskbarController.ApplyTaskbarMode(_config.TaskbarMode);

            // Initial system scan & layout pass
            PollSystemWindows();
            LayoutDockFrame(0.0);

            // Entrance slide-up animation from bottom edge
            _currentHideSlideY = 90.0;
            _targetHideSlideY = 0.0;
            EnsureRenderLoopRunning();

            _systemPollTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(850)
            };
            _systemPollTimer.Tick += (s, ev) => PollSystemWindows();
            _systemPollTimer.Start();
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            if (_systemPollTimer != null) _systemPollTimer.Stop();
            StopRenderLoop();

            if (_dockHwnd != IntPtr.Zero)
            {
                NativeMethods.UnregisterHotKey(_dockHwnd, HotkeyToggleAutoHide);
                NativeMethods.UnregisterHotKey(_dockHwnd, HotkeyToggleWinTaskbar);
            }

            CloseTransientPopups();

            if (_openSettingsWindow != null)
            {
                try { _openSettingsWindow.Close(); } catch { }
                _openSettingsWindow = null;
            }

            if (_previewPopup != null)
            {
                try { _previewPopup.Close(); } catch { }
                _previewPopup = null;
            }

            if (_volumeOsd != null)
            {
                try { _volumeOsd.Close(); } catch { }
                _volumeOsd = null;
            }

            if (_acrylicCompanion != null)
            {
                try { _acrylicCompanion.Close(); } catch { }
                _acrylicCompanion = null;
            }

            TaskbarController.RestoreWindowsTaskbar();
        }

        private void CloseTransientPopups()
        {
            if (_openControlCenter != null)
            {
                try { _openControlCenter.Close(); } catch { }
                _openControlCenter = null;
            }
            if (_openFolderStack != null)
            {
                try { _openFolderStack.Close(); } catch { }
                _openFolderStack = null;
            }
            if (_openContextMenu != null)
            {
                try { _openContextMenu.Close(); } catch { }
                _openContextMenu = null;
            }
        }

        private void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            UpdateScreenMetrics();
            RebuildWallpaperVibrancy();
            EnsureRenderLoopRunning();
        }

        private void UpdateScreenMetrics()
        {
            if (_dockHwnd != IntPtr.Zero)
            {
                HwndSource src = HwndSource.FromHwnd(_dockHwnd);
                if (src != null && src.CompositionTarget != null)
                {
                    _dpiScaleX = src.CompositionTarget.TransformToDevice.M11;
                    _dpiScaleY = src.CompositionTarget.TransformToDevice.M22;
                }
            }

            _screenW = SystemParameters.PrimaryScreenWidth;
            _screenH = SystemParameters.PrimaryScreenHeight;

            Width = _screenW;
            Height = CanvasWindowHeight;
            Left = 0;
            Top = _screenH - CanvasWindowHeight;
        }

        private void RebuildWallpaperVibrancy()
        {
            bool light = (_config.Theme == DockThemeMode.SonomaLight);
            bool liquid = (_config.Theme == DockThemeMode.AppleLiquidGlass);
            var bmp = WallpaperGlassEngine.BuildBlurredDesktopVibrancyBrush(
                (int)Math.Round(_screenW * _dpiScaleX),
                (int)Math.Round(_screenH * _dpiScaleY),
                _config.Theme);

            if (bmp != null && _config.Theme != DockThemeMode.CrystalFrost)
            {
                // RelativeToBoundingBox [0..1] guarantees 100% accurate wallpaper alignment across all DPI & downscale ratios!
                _wallpaperBrush = new ImageBrush(bmp)
                {
                    ViewboxUnits = BrushMappingMode.RelativeToBoundingBox,
                    Stretch = Stretch.Fill,
                    Opacity = liquid ? 0.80 : (light ? 0.56 : 0.62)
                };
                _pillVibrancyLayer.Background = _wallpaperBrush;
            }
            else
            {
                _wallpaperBrush = null;
                _pillVibrancyLayer.Background = Brushes.Transparent;
            }
        }

        private void ApplyMaterialTheme()
        {
            bool light = (_config.Theme == DockThemeMode.SonomaLight);
            bool crystal = (_config.Theme == DockThemeMode.CrystalFrost);
            bool liquid = (_config.Theme == DockThemeMode.AppleLiquidGlass);

            if (liquid)
            {
                // True Apple Liquid Glass: Crystal optical sheer wash + convex top & bottom meniscus bounce + chromatic rim!
                _pillMaterialTint.Background = new LinearGradientBrush(
                    Color.FromArgb(88, 30, 38, 54),
                    Color.FromArgb(118, 18, 23, 34),
                    90.0);

                LinearGradientBrush meniscus = new LinearGradientBrush
                {
                    StartPoint = new Point(0.5, 0.0),
                    EndPoint = new Point(0.5, 1.0)
                };
                meniscus.GradientStops.Add(new GradientStop(Color.FromArgb(88, 255, 255, 255), 0.0));
                meniscus.GradientStops.Add(new GradientStop(Color.FromArgb(18, 255, 255, 255), 0.28));
                meniscus.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.72));
                meniscus.GradientStops.Add(new GradientStop(Color.FromArgb(46, 165, 224, 255), 1.0));
                _pillMeniscusLayer.Background = meniscus;

                _pillOuterHairline.BorderBrush = new SolidColorBrush(Color.FromArgb(68, 0, 0, 0));

                LinearGradientBrush diagCrystalRim = new LinearGradientBrush
                {
                    StartPoint = new Point(0.0, 0.0),
                    EndPoint = new Point(1.0, 1.0)
                };
                diagCrystalRim.GradientStops.Add(new GradientStop(Color.FromArgb(215, 255, 255, 255), 0.0));
                diagCrystalRim.GradientStops.Add(new GradientStop(Color.FromArgb(88, 140, 212, 255), 0.5));
                diagCrystalRim.GradientStops.Add(new GradientStop(Color.FromArgb(158, 255, 255, 255), 1.0));
                _pillInnerSpecular.BorderBrush = diagCrystalRim;
                _pillInnerSpecular.BorderThickness = new Thickness(1.4);
                _pillShadowLayer.Opacity = 0.36;

                _tooltipBubble.Background = new LinearGradientBrush(
                    Color.FromArgb(226, 30, 36, 50),
                    Color.FromArgb(238, 18, 22, 32),
                    90.0);
                _tooltipBubble.BorderBrush = new SolidColorBrush(Color.FromArgb(115, 255, 255, 255));
                _tooltipText.Foreground = new SolidColorBrush(Color.FromRgb(246, 248, 252));
                _tooltipCaret.Fill = new SolidColorBrush(Color.FromArgb(238, 18, 22, 32));
            }
            else if (light)
            {
                _pillMeniscusLayer.Background = Brushes.Transparent;
                _pillInnerSpecular.BorderThickness = new Thickness(1.0);
                _pillMaterialTint.Background = new LinearGradientBrush(
                    Color.FromArgb(182, 250, 251, 255),
                    Color.FromArgb(202, 236, 239, 247),
                    90.0);
                _pillOuterHairline.BorderBrush = new SolidColorBrush(Color.FromArgb(46, 0, 0, 0));
                _pillInnerSpecular.BorderBrush = new LinearGradientBrush(
                    Color.FromArgb(175, 255, 255, 255),
                    Color.FromArgb(65, 255, 255, 255),
                    90.0);
                _pillShadowLayer.Opacity = 0.22;

                _tooltipBubble.Background = new SolidColorBrush(Color.FromArgb(238, 248, 249, 252));
                _tooltipBubble.BorderBrush = new SolidColorBrush(Color.FromArgb(42, 0, 0, 0));
                _tooltipText.Foreground = new SolidColorBrush(Color.FromRgb(26, 26, 30));
                _tooltipCaret.Fill = new SolidColorBrush(Color.FromArgb(238, 248, 249, 252));
            }
            else if (crystal)
            {
                _pillMeniscusLayer.Background = Brushes.Transparent;
                _pillInnerSpecular.BorderThickness = new Thickness(1.0);
                _pillMaterialTint.Background = new LinearGradientBrush(
                    Color.FromArgb(108, 34, 37, 46),
                    Color.FromArgb(132, 22, 24, 31),
                    90.0);
                _pillOuterHairline.BorderBrush = new SolidColorBrush(Color.FromArgb(68, 0, 0, 0));
                _pillInnerSpecular.BorderBrush = new LinearGradientBrush(
                    Color.FromArgb(105, 255, 255, 255),
                    Color.FromArgb(28, 255, 255, 255),
                    90.0);
                _pillShadowLayer.Opacity = 0.34;

                _tooltipBubble.Background = new SolidColorBrush(Color.FromArgb(232, 34, 36, 44));
                _tooltipBubble.BorderBrush = new SolidColorBrush(Color.FromArgb(58, 255, 255, 255));
                _tooltipText.Foreground = new SolidColorBrush(Color.FromRgb(245, 246, 250));
                _tooltipCaret.Fill = new SolidColorBrush(Color.FromArgb(232, 34, 36, 44));
            }
            else
            {
                // Authentic macOS Sequoia Dark Frosted Glass
                _pillMeniscusLayer.Background = Brushes.Transparent;
                _pillInnerSpecular.BorderThickness = new Thickness(1.0);
                _pillMaterialTint.Background = new LinearGradientBrush(
                    Color.FromArgb(164, 34, 36, 44),
                    Color.FromArgb(192, 22, 23, 29),
                    90.0);
                _pillOuterHairline.BorderBrush = new SolidColorBrush(Color.FromArgb(95, 0, 0, 0));
                _pillInnerSpecular.BorderBrush = new LinearGradientBrush(
                    Color.FromArgb(88, 255, 255, 255),
                    Color.FromArgb(26, 255, 255, 255),
                    90.0);
                _pillShadowLayer.Opacity = 0.42;

                _tooltipBubble.Background = new SolidColorBrush(Color.FromArgb(236, 34, 36, 43));
                _tooltipBubble.BorderBrush = new SolidColorBrush(Color.FromArgb(58, 255, 255, 255));
                _tooltipText.Foreground = new SolidColorBrush(Color.FromRgb(245, 246, 250));
                _tooltipCaret.Fill = new SolidColorBrush(Color.FromArgb(236, 34, 36, 43));
            }

            // Refresh separator & running dot colors
            Brush sepBrush = new SolidColorBrush(light
                ? Color.FromArgb(48, 20, 20, 28)
                : Color.FromArgb(56, 255, 255, 255));
            Brush dotBrush = new SolidColorBrush(light
                ? Color.FromArgb(215, 28, 28, 34)
                : Color.FromArgb(235, 245, 247, 255));

            foreach (DockItem item in _items)
            {
                if (item.SeparatorLine != null)
                    item.SeparatorLine.Background = sepBrush;
                if (item.RunningDot != null)
                    item.RunningDot.Background = dotBrush;
            }
        }

        private void SyncAcrylicCompanionState()
        {
            if (_config.UseNativeDwmAcrylic)
            {
                if (_acrylicCompanion == null)
                {
                    _acrylicCompanion = new Window
                    {
                        Title = "SequoiaDockAcrylic",
                        WindowStyle = WindowStyle.None,
                        ResizeMode = ResizeMode.NoResize,
                        ShowInTaskbar = false,
                        ShowActivated = false,
                        Background = Brushes.Transparent,
                        Width = 300,
                        Height = 64,
                        Left = _screenW * 0.5 - 150,
                        Top = _screenH - 76
                    };

                    _acrylicCompanion.SourceInitialized += (s, e) =>
                    {
                        _acrylicHwnd = new WindowInteropHelper(_acrylicCompanion).Handle;
                        long ex = NativeMethods.GetWindowLongPtr(_acrylicHwnd, NativeMethods.GWL_EXSTYLE);
                        ex |= NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TRANSPARENT;
                        ex &= ~NativeMethods.WS_EX_APPWINDOW;
                        NativeMethods.SetWindowLongPtr(_acrylicHwnd, NativeMethods.GWL_EXSTYLE, ex);

                        uint tint = (_config.Theme == DockThemeMode.SonomaLight)
                            ? 0x66F4F4F8u
                            : 0x66222020u;
                        TaskbarController.EnableAcrylicBlurOnWindow(_acrylicHwnd, tint);
                    };

                    _acrylicCompanion.Show();
                }
            }
            else if (_acrylicCompanion != null)
            {
                try { _acrylicCompanion.Close(); } catch { }
                _acrylicCompanion = null;
                _acrylicHwnd = IntPtr.Zero;
            }
        }

        // =========================================================================
        // Dock Item Construction & Live Windows 11 Sync
        // =========================================================================

        private void BuildInitialDockItems()
        {
            _items.Clear();
            _itemsCanvas.Children.Clear();

            // Left System Anchors: Launchpad (Start) + Finder (Explorer)
            AddDockItemInternal(new DockItem
            {
                Id = "sys_launchpad",
                Kind = DockItemKind.LaunchpadStart,
                DisplayName = "Menu Démarrer",
                IsPinned = true,
                IconSource = IconExtractor.CreateLaunchpadIcon()
            });

            AddDockItemInternal(new DockItem
            {
                Id = "sys_finder",
                Kind = DockItemKind.FinderExplorer,
                DisplayName = "Explorateur",
                ExecutableKey = "explorer",
                IsPinned = true,
                IconSource = IconExtractor.CreateFinderExplorerIcon()
            });

            // User Pinned Applications
            foreach (PinnedEntry pin in _config.PinnedApps)
            {
                string iconTarget = pin.LaunchPath;
                if (!File.Exists(iconTarget))
                {
                    string resolved = ShortcutResolver.ResolveTargetExecutable(pin.LaunchPath);
                    if (!string.IsNullOrEmpty(resolved)) iconTarget = resolved;
                }

                AddDockItemInternal(new DockItem
                {
                    Id = "pin_" + Guid.NewGuid().ToString("N"),
                    Kind = DockItemKind.AppItem,
                    DisplayName = pin.Name,
                    LaunchPath = pin.LaunchPath,
                    Arguments = pin.Arguments,
                    ExecutableKey = pin.ExecutableMatch,
                    IsPinned = true,
                    IconSource = IconExtractor.GetAppIcon(iconTarget, IntPtr.Zero, _config.HarmonizeIconsInSquircle)
                });
            }

            // Divider before dynamic running apps (hidden dynamically if 0 unpinned running apps)
            AddDockItemInternal(new DockItem
            {
                Id = "sep_running",
                Kind = DockItemKind.Separator,
                OpenProgress = 0.0
            });

            // Divider before right-side macOS Utility Zone
            AddDockItemInternal(new DockItem
            {
                Id = "sep_utilities",
                Kind = DockItemKind.Separator,
                OpenProgress = 1.0
            });

            if (_config.ShowControlCenterIcon)
            {
                AddDockItemInternal(new DockItem
                {
                    Id = "sys_control",
                    Kind = DockItemKind.ControlCenter,
                    DisplayName = "Centre de contrôle",
                    IsPinned = true,
                    IconSource = IconExtractor.CreateControlCenterIcon()
                });
            }

            if (_config.ShowDownloadsFolder)
            {
                AddDockItemInternal(new DockItem
                {
                    Id = "sys_downloads",
                    Kind = DockItemKind.DownloadsFolder,
                    DisplayName = "Téléchargements",
                    IsPinned = true,
                    IconSource = IconExtractor.CreateDownloadsIcon()
                });
            }

            if (_config.ShowRecycleBin)
            {
                AddDockItemInternal(new DockItem
                {
                    Id = "sys_trash",
                    Kind = DockItemKind.TrashBin,
                    DisplayName = "Corbeille",
                    IsPinned = true,
                    IconSource = IconExtractor.CreateTrashIcon(false)
                });
            }

            ApplyMaterialTheme();
        }

        private void AddDockItemInternal(DockItem item, int insertIndex = -1)
        {
            CreateVisualSlotForItem(item);
            if (insertIndex >= 0 && insertIndex <= _items.Count)
                _items.Insert(insertIndex, item);
            else
                _items.Add(item);

            _itemsCanvas.Children.Add(item.SlotVisual);
        }

        private void CreateVisualSlotForItem(DockItem item)
        {
            Canvas slot = new Canvas { IsHitTestVisible = false };
            item.SlotVisual = slot;

            if (item.Kind == DockItemKind.Separator)
            {
                Border line = new Border
                {
                    Width = 1.0,
                    CornerRadius = new CornerRadius(0.5),
                    Background = new SolidColorBrush(Color.FromArgb(56, 255, 255, 255))
                };
                item.SeparatorLine = line;
                slot.Children.Add(line);
                return;
            }

            Image img = new Image
            {
                Source = item.IconSource,
                Stretch = Stretch.Uniform
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            item.IconImage = img;

            Border dot = new Border
            {
                Width = 4.5,
                Height = 4.5,
                CornerRadius = new CornerRadius(2.25),
                Background = new SolidColorBrush(Color.FromArgb(235, 245, 247, 255)),
                Opacity = 0.0
            };
            item.RunningDot = dot;

            slot.Children.Add(img);
            slot.Children.Add(dot);
        }

        private void PollSystemWindows()
        {
            TaskbarController.EnforceHiddenIfReplacing(_config.TaskbarMode);

            WindowScanSnapshot snap = WindowTracker.ScanSystemState();
            _isForegroundFullscreen = snap.IsForegroundFullscreen;
            bool anyChange = false;

            // Keep Dock topmost above regular & maximized windows (including its 5px bottom wakeup edge!) except in true fullscreen
            if (_dockHwnd != IntPtr.Zero && !_isForegroundFullscreen)
            {
                NativeMethods.SetWindowPos(
                    _dockHwnd,
                    NativeMethods.HWND_TOPMOST,
                    0, 0, 0, 0,
                    NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
            }

            // Check cursor wakeup from bottom edge even when render loop is idle
            if (_shouldHideDock && !_isForegroundFullscreen)
            {
                NativeMethods.POINT cur;
                if (NativeMethods.GetCursorPos(out cur))
                {
                    double curDipX = cur.X / _dpiScaleX;
                    double curDipY = cur.Y / _dpiScaleY;
                    if (curDipY >= _screenH - 5.0 &&
                        curDipX >= _lastPillLeft - 48.0 &&
                        curDipX <= _lastPillLeft + _lastPillWidth + 48.0)
                    {
                        EnsureRenderLoopRunning();
                    }
                }
            }

            // Update auto-hide / fullscreen dodge target
            bool wantHide = snap.IsForegroundFullscreen;
            if (!wantHide && _config.VisibilityMode == DockVisibilityMode.DodgeMaximizedWindows && snap.IsForegroundMaximized)
                wantHide = true;
            if (!wantHide && _config.VisibilityMode == DockVisibilityMode.AlwaysAutoHide)
                wantHide = true;

            if (DateTime.UtcNow < _suppressAutoHideUntil || _isPointerInActiveZone || _isExternalFileDrag)
                wantHide = false;

            if (wantHide != _shouldHideDock)
            {
                _shouldHideDock = wantHide;
                _targetHideSlideY = _shouldHideDock ? (_config.IconSize + 44.0) : 0.0;
                anyChange = true;
            }

            // Update Recycle Bin empty/full state
            _lastRecycleBinCount = snap.RecycleBinItemCount;
            if (snap.RecycleBinHasItems != _lastRecycleBinFull)
            {
                _lastRecycleBinFull = snap.RecycleBinHasItems;
                DockItem trash = _items.FirstOrDefault(x => x.Kind == DockItemKind.TrashBin);
                if (trash != null && trash.IconImage != null)
                {
                    trash.IconSource = IconExtractor.CreateTrashIcon(_lastRecycleBinFull);
                    trash.IconImage.Source = trash.IconSource;
                }
            }

            // Match running groups against Finder + Pinned items
            HashSet<string> matchedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (DockItem item in _items)
            {
                if (item.Kind != DockItemKind.FinderExplorer && !(item.Kind == DockItemKind.AppItem && item.IsPinned))
                    continue;

                if (string.IsNullOrEmpty(item.ExecutableKey))
                    continue;

                DiscoveredAppGroup grp;
                if (snap.GroupsByKey.TryGetValue(item.ExecutableKey, out grp))
                {
                    matchedKeys.Add(grp.ExecutableKey);
                    if (!item.IsRunning || item.IsForegroundApp != grp.HasForegroundWindow)
                        anyChange = true;

                    item.IsRunning = true;
                    item.IsForegroundApp = grp.HasForegroundWindow;
                    item.Windows = grp.Windows;
                }
                else
                {
                    if (item.IsRunning) anyChange = true;
                    item.IsRunning = false;
                    item.IsForegroundApp = false;
                    item.Windows.Clear();
                }
            }

            // Synchronize dynamic unpinned running apps (between sep_running and sep_utilities)
            List<DockItem> existingUnpinned = _items
                .Where(x => x.Kind == DockItemKind.AppItem && !x.IsPinned)
                .ToList();

            foreach (DockItem unpinned in existingUnpinned)
            {
                DiscoveredAppGroup grp;
                if (!string.IsNullOrEmpty(unpinned.ExecutableKey) &&
                    !matchedKeys.Contains(unpinned.ExecutableKey) &&
                    snap.GroupsByKey.TryGetValue(unpinned.ExecutableKey, out grp))
                {
                    matchedKeys.Add(grp.ExecutableKey);
                    unpinned.IsClosing = false;
                    unpinned.IsRunning = true;
                    unpinned.IsForegroundApp = grp.HasForegroundWindow;
                    unpinned.Windows = grp.Windows;
                }
                else
                {
                    if (!unpinned.IsClosing)
                    {
                        unpinned.IsClosing = true;
                        unpinned.IsRunning = false;
                        anyChange = true;
                    }
                }
            }

            // Insert newly launched unpinned applications right before sep_utilities
            int insertIdx = _items.FindIndex(x => x.Id == "sep_utilities");
            if (insertIdx < 0) insertIdx = _items.Count;

            foreach (DiscoveredAppGroup grp in snap.OrderedGroups)
            {
                if (matchedKeys.Contains(grp.ExecutableKey))
                    continue;

                matchedKeys.Add(grp.ExecutableKey);
                DockItem dynItem = new DockItem
                {
                    Id = "run_" + grp.ExecutableKey,
                    Kind = DockItemKind.AppItem,
                    DisplayName = grp.DisplayName,
                    LaunchPath = grp.ExecutablePath,
                    ExecutableKey = grp.ExecutableKey,
                    IsPinned = false,
                    IsRunning = true,
                    IsForegroundApp = grp.HasForegroundWindow,
                    Windows = grp.Windows,
                    OpenProgress = 0.01,
                    DotProgress = 0.0,
                    IconSource = IconExtractor.GetAppIcon(grp.ExecutablePath, grp.RepresentativeHwnd, _config.HarmonizeIconsInSquircle)
                };

                AddDockItemInternal(dynItem, insertIdx);
                insertIdx++;
                anyChange = true;
            }

            // Show/hide the sep_running divider depending on whether any unpinned app exists
            DockItem sepRun = _items.FirstOrDefault(x => x.Id == "sep_running");
            if (sepRun != null)
            {
                bool hasUnpinned = _items.Any(x => x.Kind == DockItemKind.AppItem && !x.IsPinned && !x.IsClosing);
                sepRun.IsClosing = !hasUnpinned;
            }

            if (anyChange)
                EnsureRenderLoopRunning();
        }

        // =========================================================================
        // 60-144Hz Zero-Jitter macOS Magnification & Bounce Physics Engine
        // =========================================================================

        private void EnsureRenderLoopRunning()
        {
            if (_isRenderLoopActive) return;
            _isRenderLoopActive = true;
            _frameTimer.Restart();
            _lastFrameSeconds = 0.0;
            CompositionTarget.Rendering += OnRenderFrame;
        }

        private void StopRenderLoop()
        {
            if (!_isRenderLoopActive) return;
            _isRenderLoopActive = false;
            CompositionTarget.Rendering -= OnRenderFrame;
            _frameTimer.Stop();
        }

        private void OnRenderFrame(object sender, EventArgs e)
        {
            double nowSec = _frameTimer.Elapsed.TotalSeconds;
            double dt = nowSec - _lastFrameSeconds;
            _lastFrameSeconds = nowSec;
            if (dt <= 0.0 || dt > 0.08) dt = 0.016;

            // Poll cursor directly so fast mouse flicks out of the Dock NEVER leave stuck magnified icons
            VerifyLiveCursorPosition();

            bool stillAnimating = LayoutDockFrame(dt);
            if (!stillAnimating && !_isPointerInActiveZone)
            {
                StopRenderLoop();
            }
        }

        private void VerifyLiveCursorPosition()
        {
            NativeMethods.POINT pt;
            if (!NativeMethods.GetCursorPos(out pt)) return;

            double dipX = pt.X / _dpiScaleX;
            double dipY = pt.Y / _dpiScaleY;
            double canvasY = dipY - Top;

            // Wake auto-hidden Dock if cursor dwells at bottom 5px of screen (respecting AutoHideRevealDelayMs)
            if (_shouldHideDock)
            {
                if (dipY >= _screenH - 5.0 &&
                    dipX >= _lastPillLeft - 48 && dipX <= _lastPillLeft + _lastPillWidth + 48)
                {
                    if (_autoHideWakeStartUtc == DateTime.MinValue)
                        _autoHideWakeStartUtc = DateTime.UtcNow;

                    double elapsedMs = (DateTime.UtcNow - _autoHideWakeStartUtc).TotalMilliseconds;
                    if (elapsedMs >= _config.AutoHideRevealDelayMs)
                    {
                        _shouldHideDock = false;
                        _targetHideSlideY = 0.0;
                        _suppressAutoHideUntil = DateTime.UtcNow.AddSeconds(1.8);
                        _autoHideWakeStartUtc = DateTime.MinValue;
                    }
                }
                else
                {
                    _autoHideWakeStartUtc = DateTime.MinValue;
                }
            }
            else
            {
                _autoHideWakeStartUtc = DateTime.MinValue;
            }

            if (_isPointerInActiveZone && !_isDraggingPinnedIcon && !_isExternalFileDrag)
            {
                double activeTop = _lastPillTop - (_config.IconSize * (_config.MagnificationPeak - 1.0) + 28.0);
                if (dipX < _lastPillLeft - 22 ||
                    dipX > _lastPillLeft + _lastPillWidth + 22 ||
                    canvasY < activeTop ||
                    dipY > _screenH + 2)
                {
                    _isPointerInActiveZone = false;
                    _hoveredItem = null;
                    _pressedItem = null;
                }
                else
                {
                    _pointerCanvasX = dipX;
                    _pointerCanvasY = canvasY;
                }
            }
        }

        private bool LayoutDockFrame(double dt)
        {
            bool keepAlive = false;

            bool isLiquidGlass = (_config.Theme == DockThemeMode.AppleLiquidGlass);
            bool isLight = (_config.Theme == DockThemeMode.SonomaLight);
            double baseIcon = _config.IconSize;
            // Proportionally scale gaps, padding, separator and dots so compact 22-34px Docks look razor-sharp!
            double baseGap = Math.Max(4.0, Math.Round(baseIcon * 0.16));
            double pillPadX = Math.Max(7.0, Math.Round(baseIcon * (isLiquidGlass ? 0.27 : 0.21)));
            double pillPadTop = Math.Max(4.0, Math.Round(4.0 + baseIcon * 0.085));
            double pillPadBot = Math.Max(7.0, Math.Round(5.0 + baseIcon * 0.145));
            double pillHeight = baseIcon + pillPadTop + pillPadBot;
            double pillCornerRadius = isLiquidGlass
                ? Math.Round(pillHeight * 0.44)
                : Math.Round(baseIcon * 0.23 + 6.0);
            double separatorSlotWidth = Math.Max(9.0, Math.Round(baseIcon * 0.30));

            // Keep render loop alive while waiting for auto-hide reveal delay
            if (_autoHideWakeStartUtc != DateTime.MinValue)
                keepAlive = true;

            // 1. Animate hover entry/exit blend smoothly
            double targetHoverBlend = (_isPointerInActiveZone && !_shouldHideDock && _config.EnableMagnification) ? 1.0 : 0.0;
            double blendRate = targetHoverBlend > _hoverBlend ? 18.0 : 14.0;
            _hoverBlend = StepLerp(_hoverBlend, targetHoverBlend, blendRate, dt, 0.002, ref keepAlive);

            // 2. Animate Dock vertical slide (fullscreen / auto-hide)
            _currentHideSlideY = StepLerp(_currentHideSlideY, _targetHideSlideY, 16.0, dt, 0.15, ref keepAlive);

            // 3. Advance slot open/close animations & prune finished closed items
            for (int i = _items.Count - 1; i >= 0; i--)
            {
                DockItem item = _items[i];
                double targetOpen = item.IsClosing ? 0.0 : 1.0;
                item.OpenProgress = StepLerp(item.OpenProgress, targetOpen, 14.0, dt, 0.004, ref keepAlive);

                if (item.IsClosing && item.OpenProgress <= 0.01 && item.Kind == DockItemKind.AppItem && !item.IsPinned)
                {
                    _itemsCanvas.Children.Remove(item.SlotVisual);
                    _items.RemoveAt(i);
                    keepAlive = true;
                }
            }

            // 4. Compute monotonic resting coordinates (prevents feedback oscillation during magnification!)
            double restAccum = pillPadX;
            foreach (DockItem item in _items)
            {
                double w = (item.Kind == DockItemKind.Separator)
                    ? separatorSlotWidth * item.OpenProgress
                    : (baseIcon + baseGap) * item.OpenProgress;

                item.RestOffsetFromCenter = restAccum + w * 0.5;
                restAccum += w;
            }
            _totalRestingWidth = Math.Max(80.0, restAccum + pillPadX - baseGap);
            double restCenterMid = _totalRestingWidth * 0.5;
            foreach (DockItem item in _items)
            {
                item.RestOffsetFromCenter -= restCenterMid;
            }

            // Map screen pointer X cleanly into resting Dock coordinate space
            double screenMidX = _screenW * 0.5;
            double expansionRatio = (_lastPillWidth > 40.0) ? (_totalRestingWidth / _lastPillWidth) : 1.0;
            double mappedMouseRestX = (_pointerCanvasX - screenMidX) * expansionRatio;
            double influenceRadius = (baseIcon + baseGap) * 2.75;
            double peakMag = _config.MagnificationPeak;

            // 5. Update per-item scale, running dot, and launch bounce
            DockItem bestHovered = null;
            double bestDist = double.MaxValue;

            foreach (DockItem item in _items)
            {
                if (item.Kind == DockItemKind.Separator)
                {
                    item.CurrentScale = 1.0;
                    continue;
                }

                double dist = Math.Abs(mappedMouseRestX - item.RestOffsetFromCenter);
                if (_isPointerInActiveZone && item.OpenProgress > 0.5 && dist < (baseIcon + baseGap) * 0.62 && dist < bestDist)
                {
                    bestDist = dist;
                    bestHovered = item;
                }

                double wave = 0.0;
                if (_hoverBlend > 0.001 && dist < influenceRadius)
                {
                    wave = 0.5 * (1.0 + Math.Cos(Math.PI * dist / influenceRadius));
                }

                item.TargetScale = 1.0 + (peakMag - 1.0) * wave * _hoverBlend;
                item.CurrentScale = StepLerp(item.CurrentScale, item.TargetScale, 24.0, dt, 0.0015, ref keepAlive);

                double targetDot = item.IsRunning ? 1.0 : 0.0;
                item.DotProgress = StepLerp(item.DotProgress, targetDot, 14.0, dt, 0.005, ref keepAlive);

                double targetGlow = item.IsForegroundApp ? 1.0 : 0.0;
                item.ActiveGlowProgress = StepLerp(item.ActiveGlowProgress, targetGlow, 12.0, dt, 0.01, ref keepAlive);

                // Authentic macOS damped double-arc parabolic launch bounce
                if (item.IsBouncing)
                {
                    keepAlive = true;
                    item.BounceTime += dt;
                    if (item.BounceTime < 0.62)
                    {
                        double u = item.BounceTime / 0.62;
                        item.CurrentBounceOffsetY = 4.0 * 28.0 * u * (1.0 - u);
                    }
                    else if (item.BounceTime < 1.06)
                    {
                        double u = (item.BounceTime - 0.62) / 0.44;
                        item.CurrentBounceOffsetY = 4.0 * 13.0 * u * (1.0 - u);
                    }
                    else
                    {
                        item.IsBouncing = false;
                        item.CurrentBounceOffsetY = 0.0;
                    }
                }
                else
                {
                    item.CurrentBounceOffsetY = 0.0;
                }
            }

            _hoveredItem = bestHovered;

            // 6. Accumulate actual magnified slot widths and position pill centered horizontally
            double magAccum = pillPadX;
            foreach (DockItem item in _items)
            {
                double slotW;
                if (item.Kind == DockItemKind.Separator)
                {
                    slotW = separatorSlotWidth * item.OpenProgress;
                }
                else
                {
                    double scaledIcon = baseIcon * item.CurrentScale;
                    double scaledGap = baseGap * (0.65 + 0.35 * item.CurrentScale);
                    slotW = (scaledIcon + scaledGap) * item.OpenProgress;
                }

                item.FrameCenterX = magAccum + slotW * 0.5;
                magAccum += slotW;
            }

            double totalPillWidth = Math.Max(80.0, magAccum + pillPadX - baseGap * 0.85);
            double pillLeft = (_screenW - totalPillWidth) * 0.5;
            double pillBottomY = CanvasWindowHeight - _config.BottomFloatingMargin + _currentHideSlideY;
            double pillTopY = pillBottomY - pillHeight;

            _lastPillLeft = pillLeft;
            _lastPillTop = pillTopY;
            _lastPillWidth = totalPillWidth;
            _lastPillHeight = pillHeight;

            // 7. Apply geometry to Pill layers (zero object allocations where possible)
            CornerRadius cr = new CornerRadius(pillCornerRadius);
            CornerRadius crOuter = new CornerRadius(pillCornerRadius + 1.0);

            PositionBorder(_pillShadowLayer, pillLeft + 2, pillTopY + 3, Math.Max(10, totalPillWidth - 4), Math.Max(10, pillHeight - 4), cr);
            PositionBorder(_pillOuterHairline, pillLeft - 1, pillTopY - 1, totalPillWidth + 2, pillHeight + 2, crOuter);
            PositionBorder(_pillVibrancyLayer, pillLeft, pillTopY, totalPillWidth, pillHeight, cr);
            PositionBorder(_pillMaterialTint, pillLeft, pillTopY, totalPillWidth, pillHeight, cr);
            PositionBorder(_pillMeniscusLayer, pillLeft + 1, pillTopY + 1, Math.Max(6, totalPillWidth - 2), Math.Max(6, pillHeight - 2), cr);
            PositionBorder(_pillCursorCausticLayer, pillLeft, pillTopY, totalPillWidth, pillHeight, cr);
            PositionBorder(_pillInnerSpecular, pillLeft, pillTopY, totalPillWidth, pillHeight, cr);

            // Smoothly update dynamic cursor specular spotlight across the Liquid Glass surface
            _smoothedCursorX = StepLerp(_smoothedCursorX, _pointerCanvasX, 22.0, dt, 0.4, ref keepAlive);
            double targetCausticOpacity = (_isPointerInActiveZone && !_shouldHideDock) ? (isLiquidGlass ? 1.0 : 0.45) : 0.0;
            _pillCursorCausticLayer.Opacity = StepLerp(_pillCursorCausticLayer.Opacity, targetCausticOpacity, 14.0, dt, 0.01, ref keepAlive);
            if (_pillCursorCausticLayer.Opacity > 0.01)
            {
                Point localSpotlight = new Point(_smoothedCursorX - pillLeft, 6.0);
                _cursorCausticBrush.Center = localSpotlight;
                _cursorCausticBrush.GradientOrigin = localSpotlight;
            }

            // World-lock (or convex-lens refract for Liquid Glass) the blurred desktop wallpaper behind the pill
            if (_wallpaperBrush != null && _screenW > 10 && _screenH > 10)
            {
                double screenPillTop = Top + pillTopY;
                double vx, vy, vw, vh;
                if (isLiquidGlass)
                {
                    // Subtle optical convex lens zoom (0.86x inset) simulating curved liquid glass refraction!
                    double lensInsetX = totalPillWidth * 0.07;
                    double lensInsetY = pillHeight * 0.08;
                    vx = (pillLeft + lensInsetX) / _screenW;
                    vy = (screenPillTop + lensInsetY) / _screenH;
                    vw = (totalPillWidth - lensInsetX * 2.0) / _screenW;
                    vh = (pillHeight - lensInsetY * 2.0) / _screenH;
                }
                else
                {
                    vx = pillLeft / _screenW;
                    vy = screenPillTop / _screenH;
                    vw = totalPillWidth / _screenW;
                    vh = pillHeight / _screenH;
                }
                vx = Math.Max(0.0, Math.Min(0.98, vx));
                vy = Math.Max(0.0, Math.Min(0.98, vy));
                vw = Math.Max(0.01, Math.Min(1.0 - vx, vw));
                vh = Math.Max(0.01, Math.Min(1.0 - vy, vh));
                _wallpaperBrush.Viewbox = new Rect(vx, vy, vw, vh);
            }

            // Sync optional native Win11 DWM Acrylic window if enabled
            if (_acrylicHwnd != IntPtr.Zero)
            {
                int pxL = (int)Math.Round(pillLeft * _dpiScaleX);
                int pxT = (int)Math.Round((Top + pillTopY) * _dpiScaleY);
                int pxW = (int)Math.Round(totalPillWidth * _dpiScaleX);
                int pxH = (int)Math.Round(pillHeight * _dpiScaleY);
                NativeMethods.SetWindowPos(
                    _acrylicHwnd,
                    _dockHwnd,
                    pxL, pxT, pxW, pxH,
                    NativeMethods.SWP_NOACTIVATE);
            }

            // 8. Position every icon, separator, and running indicator dot
            double shelfBaselineY = pillBottomY - pillPadBot;

            foreach (DockItem item in _items)
            {
                double cx = pillLeft + item.FrameCenterX;

                if (item.Kind == DockItemKind.Separator)
                {
                    if (item.SeparatorLine != null)
                    {
                        double sepH = baseIcon * 0.68;
                        item.SeparatorLine.Height = sepH;
                        item.SeparatorLine.Opacity = item.OpenProgress;
                        Canvas.SetLeft(item.SlotVisual, cx - 0.5);
                        Canvas.SetTop(item.SlotVisual, shelfBaselineY - baseIcon * 0.5 - sepH * 0.5);
                    }
                    continue;
                }

                double iconSz = baseIcon * item.CurrentScale * (0.45 + 0.55 * item.OpenProgress);
                // Bottom-anchored magnification lift + parabolic launch bounce
                double iconTop = shelfBaselineY - iconSz - item.CurrentBounceOffsetY;

                item.FrameCenterX = cx;
                item.FrameIconTopY = iconTop;
                item.FrameIconSize = iconSz;

                Canvas.SetLeft(item.SlotVisual, 0);
                Canvas.SetTop(item.SlotVisual, 0);

                if (item.IconImage != null)
                {
                    item.IconImage.Width = iconSz;
                    item.IconImage.Height = iconSz;
                    if (_isDraggingPinnedIcon && item == _draggedItem)
                    {
                        double dragX = _pointerCanvasX;
                        double dragLift = (_pointerCanvasY < _lastPillTop - 80.0) ? (_lastPillTop - _pointerCanvasY) : 12.0;
                        item.IconImage.Opacity = (_pointerCanvasY < _lastPillTop - 80.0) ? 0.52 : 0.92;
                        Canvas.SetLeft(item.IconImage, dragX - iconSz * 0.5);
                        Canvas.SetTop(item.IconImage, shelfBaselineY - iconSz - Math.Min(95.0, dragLift));
                    }
                    else
                    {
                        item.IconImage.Opacity = (item == _pressedItem) ? 0.76 * item.OpenProgress : item.OpenProgress;
                        Canvas.SetLeft(item.IconImage, cx - iconSz * 0.5);
                        Canvas.SetTop(item.IconImage, iconTop);
                    }
                }

                if (item.RunningDot != null)
                {
                    bool allMinimized = item.IsRunning &&
                                        item.Windows != null &&
                                        item.Windows.Count > 0 &&
                                        item.Windows.All(w => w.IsMinimized);

                    double dotBase = Math.Max(3.0, Math.Min(4.4, baseIcon * 0.092));
                    double dotW = allMinimized ? dotBase : (dotBase + 1.8 * item.ActiveGlowProgress);
                    double dotH = dotBase;
                    item.RunningDot.Width = dotW;
                    item.RunningDot.Height = dotH;
                    item.RunningDot.CornerRadius = new CornerRadius(dotH * 0.5);

                    Color targetDotCol;
                    if (allMinimized)
                        targetDotCol = isLight ? Color.FromArgb(220, 204, 128, 18) : Color.FromArgb(225, 255, 198, 88);
                    else
                        targetDotCol = isLight ? Color.FromArgb(215, 28, 28, 34) : Color.FromArgb(235, 245, 247, 255);

                    SolidColorBrush curDotBrush = item.RunningDot.Background as SolidColorBrush;
                    if (curDotBrush == null || curDotBrush.Color != targetDotCol)
                        item.RunningDot.Background = new SolidColorBrush(targetDotCol);

                    double dotBottomOffset = Math.Max(4.2, pillPadBot * 0.56);
                    item.RunningDot.Opacity = item.DotProgress * (0.62 + 0.38 * item.ActiveGlowProgress) * item.OpenProgress;
                    Canvas.SetLeft(item.RunningDot, cx - dotW * 0.5);
                    Canvas.SetTop(item.RunningDot, pillBottomY - dotBottomOffset);
                }
            }

            // 9. Update Live DWM Window Preview Strip & Floating macOS Tooltip
            bool canPreviewHovered = _config.EnableWindowPreviews &&
                                     _hoveredItem != null &&
                                     _isPointerInActiveZone &&
                                     !_shouldHideDock &&
                                     _hoveredItem.IsRunning &&
                                     _hoveredItem.Windows != null &&
                                     _hoveredItem.Windows.Count > 0;

            if (canPreviewHovered && _previewPopup != null)
            {
                _previewGraceLeaveSeconds = 0.0;
                if (_previewDwellCandidate != _hoveredItem)
                {
                    _previewDwellCandidate = _hoveredItem;
                    _previewDwellSeconds = _previewPopup.IsVisible ? 0.25 : 0.0;
                }
                else
                {
                    _previewDwellSeconds += dt;
                }

                if (_previewDwellSeconds >= 0.18)
                {
                    double steadyAnchorY = Top + pillTopY - (_config.EnableMagnification ? baseIcon * (_config.MagnificationPeak - 1.0) : 0.0);
                    _previewPopup.ShowOrUpdateForItem(_hoveredItem, _hoveredItem.FrameCenterX, steadyAnchorY, _config.Theme, _dpiScaleX, _dpiScaleY);
                }
                else
                {
                    keepAlive = true;
                }
            }
            else
            {
                _previewDwellCandidate = null;
                _previewDwellSeconds = 0.0;

                if (_previewPopup != null && _previewPopup.IsVisible)
                {
                    if (_hoveredItem != null)
                    {
                        // Switched directly onto a non-running Dock icon
                        _previewPopup.HidePreview();
                        _previewGraceLeaveSeconds = 0.0;
                    }
                    else if (_previewPopup.IsCursorOverOrInBridge())
                    {
                        _previewGraceLeaveSeconds = 0.0;
                        _suppressAutoHideUntil = DateTime.UtcNow.AddSeconds(1.2);
                        keepAlive = true;
                    }
                    else
                    {
                        _previewGraceLeaveSeconds += dt;
                        keepAlive = true;
                        if (_previewGraceLeaveSeconds >= 0.14)
                        {
                            _previewPopup.HidePreview();
                            _previewGraceLeaveSeconds = 0.0;
                        }
                    }
                }
            }

            bool showSmallTooltip = _hoveredItem != null &&
                                    _isPointerInActiveZone &&
                                    !_shouldHideDock &&
                                    !_isDraggingPinnedIcon &&
                                    (_previewPopup == null || !_previewPopup.IsVisible);

            if (_isExternalFileDrag && !string.IsNullOrEmpty(_externalDragHintText))
            {
                if (_tooltipText.Text != _externalDragHintText)
                {
                    _tooltipText.Text = _externalDragHintText;
                    _tooltipContainer.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                }
                double tipW = _tooltipContainer.DesiredSize.Width;
                double tipH = _tooltipContainer.DesiredSize.Height;
                double anchorX = (_externalDragTargetItem != null) ? _externalDragTargetItem.FrameCenterX : _pointerCanvasX;
                double anchorTop = (_externalDragTargetItem != null) ? _externalDragTargetItem.FrameIconTopY : pillTopY;
                double clampedTipX = Math.Max(8.0, Math.Min(_screenW - tipW - 8.0, anchorX - tipW * 0.5));
                Canvas.SetLeft(_tooltipContainer, clampedTipX);
                Canvas.SetTop(_tooltipContainer, Math.Max(4.0, anchorTop - tipH - 10.0));
                _tooltipContainer.Opacity = 1.0;
            }
            else if (_isDraggingPinnedIcon && _draggedItem != null && _pointerCanvasY < _lastPillTop - 80.0)
            {
                _tooltipText.Text = "Relâcher pour retirer du Dock";
                _tooltipContainer.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                double tipW = _tooltipContainer.DesiredSize.Width;
                double tipH = _tooltipContainer.DesiredSize.Height;
                double clampedTipX = Math.Max(8.0, Math.Min(_screenW - tipW - 8.0, _pointerCanvasX - tipW * 0.5));
                Canvas.SetLeft(_tooltipContainer, clampedTipX);
                Canvas.SetTop(_tooltipContainer, Math.Max(4.0, _pointerCanvasY - tipH - 36.0));
                _tooltipContainer.Opacity = 1.0;
            }
            else if (showSmallTooltip)
            {
                string tipLabel = _hoveredItem.DisplayName;
                if (_hoveredItem.IsRunning && _hoveredItem.Windows != null && _hoveredItem.Windows.Count > 0)
                {
                    if (_hoveredItem.Windows.Count > 1)
                        tipLabel = _hoveredItem.DisplayName + " · " + _hoveredItem.Windows.Count + " fenêtres";
                    else if (_hoveredItem.Windows[0].IsMinimized)
                        tipLabel = _hoveredItem.DisplayName + " · Réduite";
                }
                else if (_hoveredItem.Kind == DockItemKind.TrashBin && _lastRecycleBinCount > 0)
                {
                    tipLabel = "Corbeille · " + _lastRecycleBinCount + (_lastRecycleBinCount == 1 ? " élément" : " éléments");
                }

                if (_tooltipText.Text != tipLabel)
                {
                    _tooltipText.Text = tipLabel;
                    _tooltipContainer.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                }

                double tipW = _tooltipContainer.DesiredSize.Width;
                double tipH = _tooltipContainer.DesiredSize.Height;
                if (tipW <= 1)
                {
                    _tooltipContainer.Measure(new Size(400, 100));
                    tipW = _tooltipContainer.DesiredSize.Width;
                    tipH = _tooltipContainer.DesiredSize.Height;
                }

                double clampedTipX = Math.Max(8.0, Math.Min(_screenW - tipW - 8.0, _hoveredItem.FrameCenterX - tipW * 0.5));
                Canvas.SetLeft(_tooltipContainer, clampedTipX);
                Canvas.SetTop(_tooltipContainer, Math.Max(4.0, _hoveredItem.FrameIconTopY - tipH - 8.0));
                _tooltipContainer.Opacity = StepLerp(_tooltipContainer.Opacity, 1.0, 20.0, dt, 0.01, ref keepAlive);
            }
            else
            {
                _tooltipContainer.Opacity = StepLerp(_tooltipContainer.Opacity, 0.0, 22.0, dt, 0.01, ref keepAlive);
            }

            // 10. Tightly wrap _hitCatcher so empty desktop space around the Dock is 100% click-through!
            if (_shouldHideDock && _currentHideSlideY > pillHeight * 0.7)
            {
                // Keep only a thin 5px bottom wakeup sensor strip centered at bottom of screen
                Canvas.SetLeft(_hitCatcher, pillLeft - 24);
                Canvas.SetTop(_hitCatcher, CanvasWindowHeight - 5);
                _hitCatcher.Width = totalPillWidth + 48;
                _hitCatcher.Height = 5;
            }
            else if (_isPointerInActiveZone)
            {
                double extraHeadroom = baseIcon * (_config.MagnificationPeak - 1.0) + 24.0;
                Canvas.SetLeft(_hitCatcher, Math.Max(0, pillLeft - 16));
                Canvas.SetTop(_hitCatcher, Math.Max(0, pillTopY - extraHeadroom));
                _hitCatcher.Width = totalPillWidth + 32;
                _hitCatcher.Height = pillHeight + extraHeadroom + _config.BottomFloatingMargin;
            }
            else
            {
                Canvas.SetLeft(_hitCatcher, pillLeft);
                Canvas.SetTop(_hitCatcher, pillTopY);
                _hitCatcher.Width = totalPillWidth;
                _hitCatcher.Height = pillHeight + _config.BottomFloatingMargin;
            }

            return keepAlive;
        }

        private static void PositionBorder(Border b, double x, double y, double w, double h, CornerRadius cr)
        {
            Canvas.SetLeft(b, x);
            Canvas.SetTop(b, y);
            b.Width = w;
            b.Height = h;
            b.CornerRadius = cr;
        }

        private static double StepLerp(double current, double target, double speed, double dt, double epsilon, ref bool activeFlag)
        {
            double diff = target - current;
            if (Math.Abs(diff) <= epsilon)
                return target;

            activeFlag = true;
            double factor = 1.0 - Math.Exp(-speed * dt);
            return current + diff * factor;
        }

        // =========================================================================
        // Mouse, Context Menu, Launch & Drag-Drop Interactions
        // =========================================================================

        private void OnDockMouseEnter(object sender, MouseEventArgs e)
        {
            Point p = e.GetPosition(_rootCanvas);
            _pointerCanvasX = p.X;
            _pointerCanvasY = p.Y;
            if (_shouldHideDock)
            {
                if (_config.AutoHideRevealDelayMs <= 0)
                {
                    _shouldHideDock = false;
                    _targetHideSlideY = 0.0;
                    _isPointerInActiveZone = true;
                }
                else if (_autoHideWakeStartUtc == DateTime.MinValue)
                {
                    _autoHideWakeStartUtc = DateTime.UtcNow;
                }
            }
            else
            {
                _isPointerInActiveZone = true;
            }
            EnsureRenderLoopRunning();
        }

        private void OnDockMouseMove(object sender, MouseEventArgs e)
        {
            Point p = e.GetPosition(_rootCanvas);
            _pointerCanvasX = p.X;
            _pointerCanvasY = p.Y;
            if (!_isPointerInActiveZone && !_shouldHideDock)
                _isPointerInActiveZone = true;

            // Live Drag-and-Drop Reordering for Pinned App Icons
            if (_pressedItem != null &&
                !_isDraggingPinnedIcon &&
                e.LeftButton == MouseButtonState.Pressed &&
                _pressedItem.Kind == DockItemKind.AppItem &&
                _pressedItem.IsPinned)
            {
                if (Math.Abs(p.X - _dragStartCanvasPt.X) > 12.0 || Math.Abs(p.Y - _dragStartCanvasPt.Y) > 16.0)
                {
                    _isDraggingPinnedIcon = true;
                    _draggedItem = _pressedItem;
                    _hitCatcher.CaptureMouse();
                    if (_previewPopup != null && _previewPopup.IsVisible)
                        _previewPopup.HidePreview();
                }
            }

            if (_isDraggingPinnedIcon && _draggedItem != null)
            {
                TrySwapDraggedPinnedIcon(p.X);
            }

            EnsureRenderLoopRunning();
        }

        private void TrySwapDraggedPinnedIcon(double cursorX)
        {
            int curIdx = _items.IndexOf(_draggedItem);
            int minPinnedIdx = _items.FindIndex(x => x.Kind == DockItemKind.FinderExplorer) + 1;
            int maxPinnedIdx = _items.FindIndex(x => x.Id == "sep_running") - 1;
            if (curIdx < minPinnedIdx || maxPinnedIdx < minPinnedIdx)
                return;

            for (int i = minPinnedIdx; i <= maxPinnedIdx; i++)
            {
                if (i == curIdx) continue;
                DockItem neighbor = _items[i];
                if (neighbor.Kind != DockItemKind.AppItem || !neighbor.IsPinned) continue;

                if ((i < curIdx && cursorX < neighbor.FrameCenterX) ||
                    (i > curIdx && cursorX > neighbor.FrameCenterX))
                {
                    _items.RemoveAt(curIdx);
                    _items.Insert(i, _draggedItem);
                    SyncPinnedOrderToConfig();
                    break;
                }
            }
        }

        private void SyncPinnedOrderToConfig()
        {
            List<PinnedEntry> reordered = new List<PinnedEntry>();
            foreach (DockItem it in _items)
            {
                if (it.Kind == DockItemKind.AppItem && it.IsPinned)
                {
                    reordered.Add(new PinnedEntry
                    {
                        Name = it.DisplayName,
                        LaunchPath = it.LaunchPath,
                        Arguments = it.Arguments ?? "",
                        ExecutableMatch = it.ExecutableKey
                    });
                }
            }
            _config.PinnedApps = reordered;
            _config.Save();
        }

        private void OnDockMouseLeave(object sender, MouseEventArgs e)
        {
            if (_isDraggingPinnedIcon) return;
            _isPointerInActiveZone = false;
            _hoveredItem = null;
            _pressedItem = null;
            EnsureRenderLoopRunning();
        }

        private void OnDockMouseLeftDown(object sender, MouseButtonEventArgs e)
        {
            if (_previewPopup != null && _previewPopup.IsVisible)
                _previewPopup.HidePreview();
            _dragStartCanvasPt = e.GetPosition(_rootCanvas);
            _pressedItem = FindItemAtX(_dragStartCanvasPt.X);
            EnsureRenderLoopRunning();
        }

        private void OnDockMouseLeftUp(object sender, MouseButtonEventArgs e)
        {
            Point upPt = e.GetPosition(_rootCanvas);
            if (_isDraggingPinnedIcon)
            {
                DockItem finishedDrag = _draggedItem;
                _isDraggingPinnedIcon = false;
                _draggedItem = null;
                _pressedItem = null;
                _hitCatcher.ReleaseMouseCapture();

                // Dragged far upward out of Dock -> Unpin cleanly!
                if (finishedDrag != null && upPt.Y < _lastPillTop - 80.0)
                {
                    UnpinApplication(finishedDrag);
                }
                EnsureRenderLoopRunning();
                return;
            }

            DockItem target = FindItemAtX(upPt.X);
            DockItem wasPressed = _pressedItem;
            _pressedItem = null;
            EnsureRenderLoopRunning();

            if (target != null && (wasPressed == null || wasPressed == target))
            {
                ExecutePrimaryAction(target);
            }
        }

        private void OnDockMouseDown(object sender, MouseButtonEventArgs e)
        {
            // Middle-Click on any application launches a fresh window/instance immediately!
            if (e.ChangedButton == MouseButton.Middle)
            {
                e.Handled = true;
                DockItem target = FindItemAtX(e.GetPosition(_rootCanvas).X);
                if (target != null)
                {
                    if (target.Kind == DockItemKind.FinderExplorer)
                    {
                        if (_config.EnableLaunchBounce) target.TriggerLaunchBounce();
                        EnsureRenderLoopRunning();
                        LaunchProcessSafe("explorer.exe", "");
                    }
                    else if (target.Kind == DockItemKind.AppItem && !string.IsNullOrEmpty(target.LaunchPath))
                    {
                        if (_config.EnableLaunchBounce) target.TriggerLaunchBounce();
                        EnsureRenderLoopRunning();
                        LaunchProcessSafe(target.LaunchPath, target.Arguments);
                    }
                    else if (target.Kind == DockItemKind.ControlCenter)
                    {
                        bool muted = SystemHardwareController.ToggleMasterMute();
                        bool dummy;
                        int v = SystemHardwareController.GetMasterVolumePercent(out dummy);
                        ShowVolumeOsdToast(v, muted, target.FrameCenterX);
                    }
                }
            }
        }

        private void OnDockMouseWheel(object sender, MouseWheelEventArgs e)
        {
            // Mouse Wheel on Control Center (or utility side) adjusts Windows 11 Master Volume + shows Liquid Glass OSD!
            Point p = e.GetPosition(_rootCanvas);
            DockItem item = FindItemAtX(p.X);
            if (item != null && (item.Kind == DockItemKind.ControlCenter || item.Kind == DockItemKind.DownloadsFolder || item.Kind == DockItemKind.TrashBin))
            {
                e.Handled = true;
                bool muted;
                int currentVol = SystemHardwareController.GetMasterVolumePercent(out muted);
                int step = (e.Delta > 0) ? 4 : -4;
                int nextVol = Math.Max(0, Math.Min(100, currentVol + step));
                SystemHardwareController.SetMasterVolumePercent(nextVol);
                ShowVolumeOsdToast(nextVol, nextVol == 0, _screenW * 0.5);
            }
        }

        private void ShowVolumeOsdToast(int volPct, bool muted, double centerScreenX)
        {
            if (_volumeOsd == null)
                _volumeOsd = new LiquidVolumeOsdWindow();
            double anchorY = Top + _lastPillTop - (_config.EnableMagnification ? _config.IconSize * (_config.MagnificationPeak - 1.0) : 0.0);
            _volumeOsd.ShowVolumeToast(volPct, muted, centerScreenX, anchorY);
        }

        private void OnDockMouseRightUp(object sender, MouseButtonEventArgs e)
        {
            if (_previewPopup != null && _previewPopup.IsVisible)
                _previewPopup.HidePreview();
            _pressedItem = null;
            Point canvasPt = e.GetPosition(_rootCanvas);
            DockItem target = FindItemAtX(canvasPt.X);

            double anchorX = target != null ? target.FrameCenterX : canvasPt.X;
            double anchorScreenY = Top + _lastPillTop - 6.0;
            Point anchor = new Point(anchorX, anchorScreenY);

            if (target != null && target.Kind != DockItemKind.Separator)
                OpenItemContextMenu(target, anchor);
            else
                OpenDockSurfaceMenu(anchor);
        }

        private DockItem FindItemAtX(double x)
        {
            DockItem best = null;
            double bestDist = double.MaxValue;
            double minHalf = Math.Max(11.0, _config.IconSize * 0.48);
            foreach (DockItem item in _items)
            {
                if (item.Kind == DockItemKind.Separator || item.OpenProgress < 0.4)
                    continue;
                double half = Math.Max(minHalf, item.FrameIconSize * 0.54);
                double d = Math.Abs(x - item.FrameCenterX);
                if (d <= half && d < bestDist)
                {
                    bestDist = d;
                    best = item;
                }
            }
            return best;
        }

        private void ExecutePrimaryAction(DockItem item)
        {
            switch (item.Kind)
            {
                case DockItemKind.LaunchpadStart:
                    if (_config.EnableLaunchBounce) item.TriggerLaunchBounce();
                    EnsureRenderLoopRunning();
                    TaskbarController.OpenStartMenu();
                    break;

                case DockItemKind.FinderExplorer:
                    if (item.IsRunning && item.Windows.Count > 0)
                    {
                        CycleOrToggleAppWindows(item);
                    }
                    else
                    {
                        if (_config.EnableLaunchBounce) item.TriggerLaunchBounce();
                        EnsureRenderLoopRunning();
                        LaunchProcessSafe("explorer.exe", "");
                    }
                    break;

                case DockItemKind.ControlCenter:
                    {
                        // Toggle-close cleanly if Control Center is already open or just dismissed by clicking this icon
                        if (_openControlCenter != null && _openControlCenter.IsVisible)
                        {
                            try { _openControlCenter.Close(); } catch { }
                            return;
                        }
                        if ((DateTime.UtcNow - _lastControlCenterClosedUtc).TotalMilliseconds < 280)
                            return;

                        Point anchor = new Point(item.FrameCenterX, Top + _lastPillTop - 6.0);
                        OpenControlCenter(false, anchor);
                    }
                    break;

                case DockItemKind.DownloadsFolder:
                    {
                        string dlFolder = System.IO.Path.Combine(
                            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                            "Downloads");
                        if (Directory.Exists(dlFolder))
                        {
                            Point anchor = new Point(item.FrameCenterX, Top + _lastPillTop - 6.0);
                            OpenFolderStack(dlFolder, "Téléchargements", anchor);
                        }
                        else
                        {
                            LaunchProcessSafe("shell:Downloads", "");
                        }
                    }
                    break;

                case DockItemKind.TrashBin:
                    LaunchProcessSafe("shell:RecycleBinFolder", "");
                    break;

                case DockItemKind.AppItem:
                    if (!string.IsNullOrEmpty(item.LaunchPath) && Directory.Exists(item.LaunchPath))
                    {
                        // Pinned Folder -> Open interactive Liquid Glass Folder Grid/List Stack!
                        Point anchor = new Point(item.FrameCenterX, Top + _lastPillTop - 6.0);
                        OpenFolderStack(item.LaunchPath, item.DisplayName, anchor);
                    }
                    else if (item.IsRunning && item.Windows.Count > 0)
                    {
                        CycleOrToggleAppWindows(item);
                    }
                    else
                    {
                        if (_config.EnableLaunchBounce) item.TriggerLaunchBounce();
                        EnsureRenderLoopRunning();
                        LaunchProcessSafe(item.LaunchPath, item.Arguments);
                    }
                    break;
            }
        }

        private void OpenFolderStack(string folderPath, string displayTitle, Point anchor)
        {
            if (_openFolderStack != null && _openFolderStack.IsVisible)
            {
                bool same = string.Equals(_openFolderStackKey, folderPath, StringComparison.OrdinalIgnoreCase);
                try { _openFolderStack.Close(); } catch { }
                if (same) return;
            }
            if (string.Equals(_openFolderStackKey, folderPath, StringComparison.OrdinalIgnoreCase) &&
                (DateTime.UtcNow - _lastFolderStackClosedUtc).TotalMilliseconds < 280)
            {
                return;
            }

            CloseTransientPopups();
            _suppressAutoHideUntil = DateTime.UtcNow.AddSeconds(4);
            bool light = (_config.Theme == DockThemeMode.SonomaLight);
            _openFolderStackKey = folderPath;
            _openFolderStack = new FolderStackWindow(folderPath, displayTitle, light, anchor, _config);
            _openFolderStack.Closed += (s, e) =>
            {
                _openFolderStack = null;
                _lastFolderStackClosedUtc = DateTime.UtcNow;
            };
            _openFolderStack.Show();
        }

        private void CycleOrToggleAppWindows(DockItem item)
        {
            if (item.Windows == null || item.Windows.Count == 0) return;

            if (item.Windows.Count == 1)
            {
                RunningWindowInfo win = item.Windows[0];
                if (win.IsForeground && !win.IsMinimized)
                {
                    NativeMethods.ShowWindow(win.Handle, NativeMethods.SW_MINIMIZE);
                }
                else
                {
                    WindowTracker.ActivateOrRestoreWindow(win.Handle);
                }
            }
            else
            {
                // Smart multi-window cycle: advance directly from the currently foreground window
                int fgIdx = item.Windows.FindIndex(w => w.IsForeground);
                if (fgIdx < 0)
                {
                    RunningWindowInfo target = item.Windows.FirstOrDefault(w => !w.IsMinimized) ?? item.Windows[0];
                    WindowTracker.ActivateOrRestoreWindow(target.Handle);
                }
                else
                {
                    int nextIdx = (fgIdx + 1) % item.Windows.Count;
                    item.LastCycledWindowIndex = nextIdx;
                    WindowTracker.ActivateOrRestoreWindow(item.Windows[nextIdx].Handle);
                }
            }

            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(PollSystemWindows));
        }

        private void ShowContextMenu(List<MacMenuItemSpec> menu, bool light, Point anchor)
        {
            CloseTransientPopups();
            _openContextMenu = new MacContextMenuWindow(menu, light, anchor);
            _openContextMenu.Closed += (s, e) => { _openContextMenu = null; };
            _openContextMenu.Show();
        }

        private void OpenItemContextMenu(DockItem item, Point anchor)
        {
            _suppressAutoHideUntil = DateTime.UtcNow.AddSeconds(4);
            bool light = (_config.Theme == DockThemeMode.SonomaLight);
            List<MacMenuItemSpec> menu = new List<MacMenuItemSpec>();

            menu.Add(new MacMenuItemSpec { Title = item.DisplayName, IsHeader = true });

            if (item.Kind == DockItemKind.TrashBin)
            {
                string countHint = _lastRecycleBinCount > 0 ? (_lastRecycleBinCount + " élém.") : "Vide";
                menu.Add(new MacMenuItemSpec
                {
                    Title = "Ouvrir la Corbeille",
                    RightHint = countHint,
                    OnClick = () => LaunchProcessSafe("shell:RecycleBinFolder", "")
                });
                if (_lastRecycleBinCount > 0)
                {
                    menu.Add(new MacMenuItemSpec
                    {
                        Title = "Vider la Corbeille",
                        IsDestructive = true,
                        OnClick = () =>
                        {
                            try
                            {
                                NativeMethods.SHEmptyRecycleBin(_dockHwnd, null, 0);
                                PollSystemWindows();
                            }
                            catch { }
                        }
                    });
                }
                ShowContextMenu(menu, light, anchor);
                return;
            }

            if (item.Kind == DockItemKind.DownloadsFolder)
            {
                try
                {
                    string dlDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                    if (Directory.Exists(dlDir))
                    {
                        var recentFiles = new DirectoryInfo(dlDir)
                            .GetFileSystemInfos()
                            .OrderByDescending(f => f.LastWriteTimeUtc)
                            .Take(6)
                            .ToList();

                        foreach (var f in recentFiles)
                        {
                            string full = f.FullName;
                            menu.Add(new MacMenuItemSpec
                            {
                                Title = f.Name,
                                OnClick = () => LaunchProcessSafe(full, "")
                            });
                        }
                        if (recentFiles.Count > 0)
                            menu.Add(new MacMenuItemSpec { IsSeparator = true });
                    }
                }
                catch { }

                menu.Add(new MacMenuItemSpec
                {
                    Title = "Ouvrir dans l'Explorateur",
                    OnClick = () => LaunchProcessSafe("shell:Downloads", "")
                });
                ShowContextMenu(menu, light, anchor);
                return;
            }

            if (item.Kind == DockItemKind.ControlCenter)
            {
                menu.Add(new MacMenuItemSpec
                {
                    Title = "Ouvrir le Centre de contrôle",
                    OnClick = () => OpenControlCenter(false, anchor)
                });
                menu.Add(new MacMenuItemSpec
                {
                    Title = "Personnaliser le Centre de contrôle...",
                    OnClick = () => OpenControlCenter(true, anchor)
                });
                menu.Add(new MacMenuItemSpec { IsSeparator = true });
                menu.Add(new MacMenuItemSpec { Title = "Réglages rapides Windows (Win+A)", OnClick = TaskbarController.OpenQuickSettings });
                menu.Add(new MacMenuItemSpec { Title = "Notifications & Calendrier (Win+N)", OnClick = TaskbarController.OpenNotificationCenter });
                ShowContextMenu(menu, light, anchor);
                return;
            }

            if (item.Kind == DockItemKind.LaunchpadStart)
            {
                menu.Add(new MacMenuItemSpec { Title = "Menu Démarrer Windows", OnClick = TaskbarController.OpenStartMenu });
                menu.Add(new MacMenuItemSpec { Title = "Recherche Spotlight (Win+S)", OnClick = TaskbarController.OpenWindowsSearch });
                menu.Add(new MacMenuItemSpec { Title = "Vue des tâches (Win+Tab)", OnClick = TaskbarController.OpenTaskView });
                menu.Add(new MacMenuItemSpec { IsSeparator = true });
                menu.Add(new MacMenuItemSpec { Title = "Réglages du Dock...", OnClick = OpenSettingsWindow });
                ShowContextMenu(menu, light, anchor);
                return;
            }

            // List open windows for running apps (exact macOS Dock window switcher!)
            if (item.Windows != null && item.Windows.Count > 0)
            {
                foreach (RunningWindowInfo w in item.Windows.Take(8))
                {
                    IntPtr h = w.Handle;
                    menu.Add(new MacMenuItemSpec
                    {
                        Title = w.Title,
                        IsChecked = w.IsForeground,
                        RightHint = w.IsMinimized ? "Réduite" : "",
                        OnClick = () => WindowTracker.ActivateOrRestoreWindow(h)
                    });
                }
                menu.Add(new MacMenuItemSpec { IsSeparator = true });
            }

            if (!string.IsNullOrEmpty(item.LaunchPath) || item.Kind == DockItemKind.FinderExplorer)
            {
                menu.Add(new MacMenuItemSpec
                {
                    Title = "Nouvelle fenêtre",
                    OnClick = () =>
                    {
                        string p = item.Kind == DockItemKind.FinderExplorer ? "explorer.exe" : item.LaunchPath;
                        LaunchProcessSafe(p, item.Arguments);
                    }
                });
            }

            if (item.Kind == DockItemKind.AppItem)
            {
                if (item.IsPinned)
                {
                    menu.Add(new MacMenuItemSpec
                    {
                        Title = "Retirer du Dock",
                        OnClick = () => UnpinApplication(item)
                    });
                }
                else if (!string.IsNullOrEmpty(item.LaunchPath))
                {
                    menu.Add(new MacMenuItemSpec
                    {
                        Title = "Garder dans le Dock",
                        OnClick = () => PinRunningApplication(item)
                    });
                }

                if (!string.IsNullOrEmpty(item.LaunchPath) && File.Exists(item.LaunchPath))
                {
                    menu.Add(new MacMenuItemSpec
                    {
                        Title = "Afficher dans l'Explorateur",
                        OnClick = () => LaunchProcessSafe("explorer.exe", "/select,\"" + item.LaunchPath + "\"")
                    });
                }
            }

            if (item.IsRunning && item.Windows.Count > 0)
            {
                menu.Add(new MacMenuItemSpec { IsSeparator = true });
                menu.Add(new MacMenuItemSpec
                {
                    Title = "Afficher toutes les fenêtres",
                    OnClick = () =>
                    {
                        foreach (var w in item.Windows)
                            WindowTracker.ActivateOrRestoreWindow(w.Handle);
                        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(PollSystemWindows));
                    }
                });
                menu.Add(new MacMenuItemSpec
                {
                    Title = "Tout réduire",
                    OnClick = () =>
                    {
                        foreach (var w in item.Windows)
                            NativeMethods.ShowWindow(w.Handle, NativeMethods.SW_MINIMIZE);
                        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(PollSystemWindows));
                    }
                });
                menu.Add(new MacMenuItemSpec
                {
                    Title = "Quitter " + item.DisplayName,
                    IsDestructive = true,
                    OnClick = () =>
                    {
                        foreach (var w in item.Windows)
                            NativeMethods.PostMessage(w.Handle, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                    }
                });
            }

            ShowContextMenu(menu, light, anchor);
        }

        private void OpenDockSurfaceMenu(Point anchor)
        {
            _suppressAutoHideUntil = DateTime.UtcNow.AddSeconds(4);
            bool light = (_config.Theme == DockThemeMode.SonomaLight);
            List<MacMenuItemSpec> menu = new List<MacMenuItemSpec>
            {
                new MacMenuItemSpec { Title = "SequoiaDock · Liquid Glass", IsHeader = true },
                new MacMenuItemSpec { Title = "Réglages du Dock...", OnClick = OpenSettingsWindow },
                new MacMenuItemSpec { Title = "Personnaliser le Centre de contrôle...", OnClick = () => OpenControlCenter(true, anchor) },
                new MacMenuItemSpec { Title = "Épingler une application...", OnClick = PromptAddApplicationToDock },
                new MacMenuItemSpec
                {
                    Title = _config.EnableMagnification ? "Désactiver l'agrandissement" : "Activer l'agrandissement",
                    OnClick = () =>
                    {
                        _config.EnableMagnification = !_config.EnableMagnification;
                        if (_config.EnableMagnification && _config.MagnificationPeak < 1.15)
                            _config.MagnificationPeak = 1.56;
                        _config.Save();
                    }
                },
                new MacMenuItemSpec
                {
                    Title = _config.VisibilityMode == DockVisibilityMode.AlwaysAutoHide
                        ? "Désactiver le masquage auto"
                        : "Activer le masquage auto",
                    RightHint = "Win+Alt+D",
                    OnClick = () =>
                    {
                        _config.VisibilityMode = (_config.VisibilityMode == DockVisibilityMode.AlwaysAutoHide)
                            ? DockVisibilityMode.AlwaysVisibleExceptFullscreen
                            : DockVisibilityMode.AlwaysAutoHide;
                        _config.Save();
                        EnsureRenderLoopRunning();
                    }
                },
                new MacMenuItemSpec { IsSeparator = true },
                new MacMenuItemSpec
                {
                    Title = _config.TaskbarMode == TaskbarIntegrationMode.KeepWindowsTaskbar
                        ? "Masquer la barre Windows native"
                        : "Afficher la barre Windows native",
                    RightHint = "Win+Alt+T",
                    OnClick = ToggleNativeWindowsTaskbarQuick
                },
                new MacMenuItemSpec { Title = "Centre de notifications (Win+N)", OnClick = TaskbarController.OpenNotificationCenter },
                new MacMenuItemSpec
                {
                    Title = "Ouvrir au démarrage de Windows",
                    IsChecked = SystemHardwareController.IsSequoiaStartupEnabled(),
                    OnClick = () =>
                    {
                        bool currently = SystemHardwareController.IsSequoiaStartupEnabled();
                        SystemHardwareController.SetSequoiaStartupEnabled(!currently);
                    }
                },
                new MacMenuItemSpec { IsSeparator = true },
                new MacMenuItemSpec
                {
                    Title = "Quitter SequoiaDock (Restaurer Windows)",
                    IsDestructive = true,
                    OnClick = () => Application.Current.Shutdown()
                }
            };

            ShowContextMenu(menu, light, anchor);
        }

        private void PinRunningApplication(DockItem item)
        {
            if (string.IsNullOrEmpty(item.LaunchPath)) return;

            item.IsPinned = true;
            _config.PinnedApps.Add(new PinnedEntry
            {
                Name = item.DisplayName,
                LaunchPath = item.LaunchPath,
                Arguments = item.Arguments ?? "",
                ExecutableMatch = item.ExecutableKey
            });
            _config.Save();

            // Move item before sep_running so pinned apps stay cleanly separated on the left!
            int sepIdx = _items.FindIndex(x => x.Id == "sep_running");
            if (sepIdx >= 0 && _items.IndexOf(item) > sepIdx)
            {
                _items.Remove(item);
                _items.Insert(sepIdx, item);
            }

            PollSystemWindows();
            EnsureRenderLoopRunning();
        }

        private void UnpinApplication(DockItem item)
        {
            int removed = _config.PinnedApps.RemoveAll(p =>
                !string.IsNullOrEmpty(item.LaunchPath) &&
                string.Equals(p.LaunchPath, item.LaunchPath, StringComparison.OrdinalIgnoreCase));

            if (removed == 0 && !string.IsNullOrEmpty(item.ExecutableKey))
            {
                _config.PinnedApps.RemoveAll(p =>
                    !string.IsNullOrEmpty(p.ExecutableMatch) &&
                    string.Equals(p.ExecutableMatch, item.ExecutableKey, StringComparison.OrdinalIgnoreCase));
            }
            _config.Save();

            if (item.IsRunning)
            {
                item.IsPinned = false;
                int sepUtil = _items.FindIndex(x => x.Id == "sep_utilities");
                if (sepUtil >= 0)
                {
                    _items.Remove(item);
                    int targetIdx = _items.FindIndex(x => x.Id == "sep_utilities");
                    _items.Insert(Math.Max(0, targetIdx), item);
                }
            }
            else
            {
                item.IsClosing = true;
                item.IsPinned = false;
            }

            PollSystemWindows();
            EnsureRenderLoopRunning();
        }

        private void OnDockDragEnter(object sender, DragEventArgs e)
        {
            UpdateExternalDragState(e);
        }

        private void OnDockDragOver(object sender, DragEventArgs e)
        {
            UpdateExternalDragState(e);
        }

        private void OnDockDragLeave(object sender, DragEventArgs e)
        {
            _isExternalFileDrag = false;
            _externalDragTargetItem = null;
            _externalDragHintText = "";
            EnsureRenderLoopRunning();
        }

        private void UpdateExternalDragState(DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.None;
                e.Handled = true;
                return;
            }

            Point pt = e.GetPosition(_rootCanvas);
            _pointerCanvasX = pt.X;
            _pointerCanvasY = pt.Y;
            _isPointerInActiveZone = true;
            _isExternalFileDrag = true;

            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            DockItem target = FindItemAtX(pt.X);
            _externalDragTargetItem = target;

            if (target != null && target.Kind == DockItemKind.TrashBin)
            {
                e.Effects = DragDropEffects.Move;
                _externalDragHintText = "Déplacer vers la Corbeille";
            }
            else if (CanOpenFilesWithTargetItem(target, files))
            {
                e.Effects = DragDropEffects.Copy;
                _externalDragHintText = "Ouvrir avec " + target.DisplayName;
            }
            else
            {
                e.Effects = DragDropEffects.Link;
                _externalDragHintText = "Épingler au Dock";
            }

            e.Handled = true;
            EnsureRenderLoopRunning();
        }

        private static bool CanOpenFilesWithTargetItem(DockItem target, string[] files)
        {
            if (target == null || target.Kind != DockItemKind.AppItem) return false;
            if (string.IsNullOrEmpty(target.LaunchPath) || Directory.Exists(target.LaunchPath)) return false;
            if (files == null || files.Length == 0) return false;

            // Dropping .exe or .lnk onto the Dock pins them rather than launching them as arguments
            foreach (string f in files)
            {
                if (f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                    f.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }
            return true;
        }

        private void OnDockDrop(object sender, DragEventArgs e)
        {
            _isExternalFileDrag = false;
            _externalDragTargetItem = null;
            _externalDragHintText = "";

            try
            {
                if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files == null || files.Length == 0) return;

                Point pt = e.GetPosition(_rootCanvas);
                DockItem target = FindItemAtX(pt.X);

                // 1. Drop onto macOS Trash Bin -> Safe, undoable Recycle Bin move via Windows Shell
                if (target != null && target.Kind == DockItemKind.TrashBin)
                {
                    MoveFilesToRecycleBinSafe(files);
                    Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(PollSystemWindows));
                    return;
                }

                // 2. Drop document/folder onto an Application icon -> Open with that app!
                if (CanOpenFilesWithTargetItem(target, files))
                {
                    string quotedArgs = string.Join(" ", files.Select(f => "\"" + f + "\""));
                    string combinedArgs = string.IsNullOrWhiteSpace(target.Arguments)
                        ? quotedArgs
                        : (target.Arguments + " " + quotedArgs);
                    if (_config.EnableLaunchBounce) target.TriggerLaunchBounce();
                    EnsureRenderLoopRunning();
                    LaunchProcessSafe(target.LaunchPath, combinedArgs);
                    return;
                }

                // 3. Otherwise pin dropped app/shortcut/folder onto the Dock
                foreach (string file in files)
                {
                    AddFileOrAppToPinned(file);
                }
            }
            catch { }
            finally
            {
                EnsureRenderLoopRunning();
            }
        }

        private void MoveFilesToRecycleBinSafe(string[] files)
        {
            try
            {
                string doubleNullPaths = string.Join("\0", files) + "\0\0";
                NativeMethods.SHFILEOPSTRUCT op = new NativeMethods.SHFILEOPSTRUCT
                {
                    hwnd = _dockHwnd,
                    wFunc = NativeMethods.FO_DELETE,
                    pFrom = doubleNullPaths,
                    fFlags = NativeMethods.FOF_ALLOWUNDO
                };
                NativeMethods.SHFileOperation(ref op);
            }
            catch { }
        }

        private void PromptAddApplicationToDock()
        {
            OpenFileDialog ofd = new OpenFileDialog
            {
                Title = "Sélectionner une application ou un raccourci à épingler au Dock",
                Filter = "Applications et raccourcis (*.exe;*.lnk)|*.exe;*.lnk|Tous les fichiers (*.*)|*.*",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu)
            };
            if (ofd.ShowDialog() == true && !string.IsNullOrEmpty(ofd.FileName))
            {
                AddFileOrAppToPinned(ofd.FileName);
            }
        }

        private void AddFileOrAppToPinned(string path)
        {
            if (string.IsNullOrEmpty(path) || (!File.Exists(path) && !Directory.Exists(path)))
                return;

            bool isDir = Directory.Exists(path);
            string resolved = (!isDir && path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                ? (ShortcutResolver.ResolveTargetExecutable(path) ?? path)
                : path;

            // Folders are NOT executables; keep ExecutableMatch empty so a folder named "Code" never matches VS Code!
            string matchKey = isDir ? "" : Path.GetFileNameWithoutExtension(resolved);
            string displayName = isDir
                ? Path.GetFileName(path.TrimEnd('\\', '/'))
                : Path.GetFileNameWithoutExtension(path);
            if (string.IsNullOrWhiteSpace(displayName))
                displayName = path;

            if (_config.PinnedApps.Any(p => string.Equals(p.LaunchPath, path, StringComparison.OrdinalIgnoreCase)))
                return;

            PinnedEntry entry = new PinnedEntry
            {
                Name = displayName,
                LaunchPath = path,
                Arguments = "",
                ExecutableMatch = matchKey
            };
            _config.PinnedApps.Add(entry);
            _config.Save();

            int sepRunIdx = _items.FindIndex(x => x.Id == "sep_running");
            if (sepRunIdx < 0) sepRunIdx = _items.Count;

            DockItem newItem = new DockItem
            {
                Id = "pin_" + Guid.NewGuid().ToString("N"),
                Kind = DockItemKind.AppItem,
                DisplayName = displayName,
                LaunchPath = path,
                ExecutableKey = matchKey,
                IsPinned = true,
                OpenProgress = 0.05,
                IconSource = IconExtractor.GetAppIcon(resolved, IntPtr.Zero, _config.HarmonizeIconsInSquircle)
            };

            AddDockItemInternal(newItem, sepRunIdx);
            PollSystemWindows();
            EnsureRenderLoopRunning();
        }

        private void OpenControlCenter(bool customizeMode, Point anchor)
        {
            CloseTransientPopups();
            _suppressAutoHideUntil = DateTime.UtcNow.AddSeconds(4);
            _openControlCenter = new ControlCenterWindow(
                _config,
                anchor,
                OpenSettingsWindow,
                ToggleNativeWindowsTaskbarQuick,
                _dockHwnd,
                customizeMode);
            _openControlCenter.Closed += (s, e) =>
            {
                _openControlCenter = null;
                _lastControlCenterClosedUtc = DateTime.UtcNow;
            };
            _openControlCenter.Show();
        }

        private void OpenSettingsWindow()
        {
            if (_openSettingsWindow != null && _openSettingsWindow.IsVisible)
            {
                _openSettingsWindow.Activate();
                return;
            }

            _openSettingsWindow = new DockSettingsWindow(
                _config,
                rebuildVisuals =>
                {
                    if (rebuildVisuals)
                    {
                        IconExtractor.ClearCache();
                        RebuildWallpaperVibrancy();
                        SyncAcrylicCompanionState();
                        BuildInitialDockItems();
                        PollSystemWindows();
                    }
                    ApplyMaterialTheme();
                    LayoutDockFrame(0.016);
                    EnsureRenderLoopRunning();
                },
                PromptAddApplicationToDock,
                () =>
                {
                    _config.SeedDefaultPinnedApps();
                    _config.Save();
                    IconExtractor.ClearCache();
                    BuildInitialDockItems();
                    PollSystemWindows();
                    EnsureRenderLoopRunning();
                });

            _openSettingsWindow.Closed += (s, e) => _openSettingsWindow = null;
            _openSettingsWindow.Show();
        }

        private void ToggleNativeWindowsTaskbarQuick()
        {
            _config.TaskbarMode = (_config.TaskbarMode == TaskbarIntegrationMode.KeepWindowsTaskbar)
                ? TaskbarIntegrationMode.ReplaceWindowsTaskbar
                : TaskbarIntegrationMode.KeepWindowsTaskbar;
            _config.Save();
            TaskbarController.ApplyTaskbarMode(_config.TaskbarMode);
        }

        private static void LaunchProcessSafe(string path, string args)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = path,
                    Arguments = args ?? "",
                    UseShellExecute = true
                };
                Process.Start(psi);
            }
            catch { }
        }
    }
}
