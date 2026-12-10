using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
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
    internal class CcAccentPalette
    {
        public string Name;
        public Color Start;
        public Color End;
        public Color OnAccentForeground;
    }

    internal class CcTileDefinition
    {
        public string Id;
        public string Title;
        public string Subtitle;
        public ControlGlyph Glyph;
        public Func<bool> IsActiveFunc;
        public Action<ControlCenterWindow> ExecuteAction;
    }

    internal class EmbeddedSliderHandle
    {
        public Border Track;
        public Border FillBar;
        public TextBlock NameLabel;
        public TextBlock PctLabel;
        public ContentControl IconHost;
        public double TrackWidth;
    }

    public class ControlCenterWindow : Window
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct SYSTEM_POWER_STATUS
        {
            public byte ACLineStatus;
            public byte BatteryFlag;
            public byte BatteryLifePercent;
            public byte SystemStatusFlag;
            public int BatteryLifeTime;
            public int BatteryFullLifeTime;
        }

        [DllImport("kernel32.dll")]
        private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS lpSystemPowerStatus);

        private static readonly CcAccentPalette[] AccentPalettes = new[]
        {
            new CcAccentPalette { Name = "Azur Liquid", Start = Color.FromRgb(42, 168, 255), End = Color.FromRgb(10, 122, 245), OnAccentForeground = Colors.White },
            new CcAccentPalette { Name = "Améthyste", Start = Color.FromRgb(178, 108, 255), End = Color.FromRgb(118, 66, 236), OnAccentForeground = Colors.White },
            new CcAccentPalette { Name = "Émeraude", Start = Color.FromRgb(56, 214, 146), End = Color.FromRgb(18, 164, 108), OnAccentForeground = Colors.White },
            new CcAccentPalette { Name = "Ambre Solaire", Start = Color.FromRgb(255, 178, 56), End = Color.FromRgb(242, 118, 34), OnAccentForeground = Colors.White },
            new CcAccentPalette { Name = "Corail", Start = Color.FromRgb(255, 98, 134), End = Color.FromRgb(226, 48, 92), OnAccentForeground = Colors.White },
            new CcAccentPalette { Name = "Verre Blanc", Start = Color.FromRgb(246, 248, 254), End = Color.FromRgb(210, 218, 232), OnAccentForeground = Color.FromRgb(22, 26, 36) }
        };

        private readonly DockConfig _config;
        private readonly Point _anchorBottomCenterDip;
        private readonly Action _onOpenSettings;
        private readonly Action _onToggleWindowsTaskbar;
        private readonly IntPtr _dockHwnd;
        private readonly DispatcherTimer _liveTimer;
        private readonly List<CcTileDefinition> _allTiles;

        private bool _isCustomizeMode = false;
        private bool _suppressAutoClose = false;
        private double _dpiScaleX = 1.0;
        private double _dpiScaleY = 1.0;

        // Multi-layer Optical Liquid Glass Frame
        private Border _shellContainer;
        private Border _vibrancyLayer;
        private Border _tintLayer;
        private Border _meniscusLayer;
        private Border _specularRim;
        private ImageBrush _desktopRefractBrush;
        private StackPanel _contentHost;

        // Live Header & Widget Refs
        private TextBlock _timeBlock;
        private TextBlock _dateBlock;
        private TextBlock _batteryText;
        private Border _batteryFillBar;
        private TextBlock _mediaTitleBlock;
        private TextBlock _cpuValText;
        private Border _cpuFillBar;
        private TextBlock _ramValText;
        private Border _ramFillBar;
        private double _cpuBarMaxW = 140.0;
        private double _ramBarMaxW = 140.0;

        // Independent Slider Handles (fixes shared track width bug!)
        private EmbeddedSliderHandle _brightnessSlider;
        private EmbeddedSliderHandle _volumeSlider;

        public ControlCenterWindow(
            DockConfig config,
            Point anchorBottomCenterDip,
            Action onOpenSettings,
            Action onToggleWindowsTaskbar,
            IntPtr dockHwnd,
            bool startInCustomizeMode)
        {
            _config = config;
            _anchorBottomCenterDip = anchorBottomCenterDip;
            _onOpenSettings = onOpenSettings;
            _onToggleWindowsTaskbar = onToggleWindowsTaskbar;
            _dockHwnd = dockHwnd;
            _isCustomizeMode = startInCustomizeMode;
            _allTiles = BuildTileCatalog();

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            UseLayoutRounding = true;

            BuildLiquidGlassShell();
            RebuildActiveView();

            _liveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1250) };
            _liveTimer.Tick += (s, e) => RefreshLiveTelemetry();

            SourceInitialized += (s, e) =>
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                HwndSource src = HwndSource.FromHwnd(hwnd);
                if (src != null && src.CompositionTarget != null)
                {
                    _dpiScaleX = src.CompositionTarget.TransformToDevice.M11;
                    _dpiScaleY = src.CompositionTarget.TransformToDevice.M22;
                }
                PrepareDesktopRefraction();
            };

            Loaded += (s, e) =>
            {
                RepositionAboveAnchor();
                RefreshLiveTelemetry();
                _liveTimer.Start();
                Activate();
            };

            Deactivated += (s, e) =>
            {
                if (_suppressAutoClose) return;
                _liveTimer.Stop();
                try { Close(); } catch { }
            };

            Closed += (s, e) =>
            {
                _liveTimer.Stop();
            };

            KeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    if (_isCustomizeMode)
                    {
                        _isCustomizeMode = false;
                        RebuildActiveView();
                        RepositionAboveAnchor();
                    }
                    else
                    {
                        Close();
                    }
                }
            };
        }

        private CcAccentPalette GetActiveAccent()
        {
            int idx = _config.CcAccentIndex;
            if (idx < 0 || idx >= AccentPalettes.Length) idx = 0;
            return AccentPalettes[idx];
        }

        private bool IsLightGlass()
        {
            if (_config.CcGlassDensity == 2) return true;
            if (_config.CcGlassDensity == 1) return false;
            return (_config.Theme == DockThemeMode.SonomaLight);
        }

        // =====================================================================
        // Multi-Layer Apple Liquid Glass Optical Shell
        // =====================================================================
        private void BuildLiquidGlassShell()
        {
            _shellContainer = new Border
            {
                Margin = new Thickness(18),
                Width = 396,
                CornerRadius = new CornerRadius(28),
                Effect = new DropShadowEffect
                {
                    BlurRadius = 38,
                    ShadowDepth = 12,
                    Direction = 270,
                    Opacity = 0.56,
                    Color = Colors.Black
                }
            };

            Grid layers = new Grid();

            // Layer 1: World-locked desktop wallpaper refraction (normalized RelativeToBoundingBox!)
            _vibrancyLayer = new Border
            {
                CornerRadius = new CornerRadius(28),
                IsHitTestVisible = false
            };

            // Layer 2: Translucent Liquid Glass base tint
            _tintLayer = new Border
            {
                CornerRadius = new CornerRadius(28),
                IsHitTestVisible = false
            };

            // Layer 3: Convex top & bottom optical meniscus glow
            _meniscusLayer = new Border
            {
                CornerRadius = new CornerRadius(28),
                Margin = new Thickness(1),
                IsHitTestVisible = false
            };

            // Layer 4: Chromatic liquid glass bevel highlight border
            _specularRim = new Border
            {
                CornerRadius = new CornerRadius(28),
                BorderThickness = new Thickness(1.35),
                IsHitTestVisible = false
            };

            // Layer 5: Foreground Interactive Bento UI
            _contentHost = new StackPanel
            {
                Margin = new Thickness(15, 14, 15, 15)
            };

            layers.Children.Add(_vibrancyLayer);
            layers.Children.Add(_tintLayer);
            layers.Children.Add(_meniscusLayer);
            layers.Children.Add(_specularRim);
            layers.Children.Add(_contentHost);

            _shellContainer.Child = layers;
            Content = _shellContainer;
        }

        private void PrepareDesktopRefraction()
        {
            try
            {
                bool light = IsLightGlass();
                DockThemeMode refractTheme = light
                    ? DockThemeMode.SonomaLight
                    : (_config.CcGlassDensity == 1 ? DockThemeMode.SequoiaDark : DockThemeMode.AppleLiquidGlass);

                int physW = (int)Math.Round(SystemParameters.PrimaryScreenWidth * _dpiScaleX);
                int physH = (int)Math.Round(SystemParameters.PrimaryScreenHeight * _dpiScaleY);

                var bmp = WallpaperGlassEngine.BuildBlurredDesktopVibrancyBrush(physW, physH, refractTheme);
                if (bmp != null)
                {
                    // RelativeToBoundingBox [0..1] matches exact desktop coordinates at every DPI scale!
                    _desktopRefractBrush = new ImageBrush(bmp)
                    {
                        ViewboxUnits = BrushMappingMode.RelativeToBoundingBox,
                        Stretch = Stretch.Fill,
                        Opacity = _config.CcGlassDensity == 0 ? 0.78 : (_config.CcGlassDensity == 1 ? 0.42 : 0.62)
                    };
                    _vibrancyLayer.Background = _desktopRefractBrush;
                }
                else
                {
                    _desktopRefractBrush = null;
                    _vibrancyLayer.Background = Brushes.Transparent;
                }
            }
            catch
            {
                _desktopRefractBrush = null;
            }
        }

        private void RepositionAboveAnchor()
        {
            UpdateLayout();
            double w = ActualWidth > 10 ? ActualWidth : 432;
            double h = ActualHeight > 10 ? ActualHeight : 470;
            double screenW = SystemParameters.PrimaryScreenWidth;
            double screenH = SystemParameters.PrimaryScreenHeight;

            Left = Math.Max(8, Math.Min(screenW - w - 8, _anchorBottomCenterDip.X - w * 0.5));
            Top = Math.Max(8, Math.Min(screenH - h - 8, _anchorBottomCenterDip.Y - h + 6));

            if (_desktopRefractBrush != null && screenW > 10 && screenH > 10)
            {
                // Subtract outer shadow margin (18px) for pixel-true refraction behind the glass body
                double glassLeft = Left + 18.0;
                double glassTop = Top + 18.0;
                double glassW = Math.Max(40.0, w - 36.0);
                double glassH = Math.Max(40.0, h - 36.0);

                double insetX = glassW * 0.04;
                double insetY = glassH * 0.04;
                double vx = Math.Max(0.0, Math.Min(0.98, (glassLeft + insetX) / screenW));
                double vy = Math.Max(0.0, Math.Min(0.98, (glassTop + insetY) / screenH));
                double vw = Math.Max(0.01, Math.Min(1.0 - vx, (glassW - insetX * 2.0) / screenW));
                double vh = Math.Max(0.01, Math.Min(1.0 - vy, (glassH - insetY * 2.0) / screenH));
                _desktopRefractBrush.Viewbox = new Rect(vx, vy, vw, vh);
            }
        }

        private void ApplyShellMaterial(CcAccentPalette acc)
        {
            bool light = IsLightGlass();
            bool deepSmoke = (_config.CcGlassDensity == 1);

            if (light)
            {
                _tintLayer.Background = new LinearGradientBrush(
                    Color.FromArgb(196, 248, 250, 255),
                    Color.FromArgb(218, 232, 238, 248),
                    90.0);

                LinearGradientBrush men = new LinearGradientBrush { StartPoint = new Point(0.5, 0), EndPoint = new Point(0.5, 1) };
                men.GradientStops.Add(new GradientStop(Color.FromArgb(145, 255, 255, 255), 0.0));
                men.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.35));
                men.GradientStops.Add(new GradientStop(Color.FromArgb(40, acc.Start.R, acc.Start.G, acc.Start.B), 1.0));
                _meniscusLayer.Background = men;

                _specularRim.BorderBrush = new LinearGradientBrush(
                    Color.FromArgb(245, 255, 255, 255),
                    Color.FromArgb(95, acc.End.R, acc.End.G, acc.End.B),
                    42.0);
            }
            else if (deepSmoke)
            {
                _tintLayer.Background = new LinearGradientBrush(
                    Color.FromArgb(224, 22, 26, 36),
                    Color.FromArgb(242, 13, 16, 24),
                    90.0);

                LinearGradientBrush men = new LinearGradientBrush { StartPoint = new Point(0.5, 0), EndPoint = new Point(0.5, 1) };
                men.GradientStops.Add(new GradientStop(Color.FromArgb(52, 255, 255, 255), 0.0));
                men.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.25));
                men.GradientStops.Add(new GradientStop(Color.FromArgb(24, acc.Start.R, acc.Start.G, acc.Start.B), 1.0));
                _meniscusLayer.Background = men;

                _specularRim.BorderBrush = new LinearGradientBrush(
                    Color.FromArgb(135, 255, 255, 255),
                    Color.FromArgb(72, acc.Start.R, acc.Start.G, acc.Start.B),
                    42.0);
            }
            else
            {
                // Authentic Apple Liquid Crystal Glass
                _tintLayer.Background = new LinearGradientBrush(
                    Color.FromArgb(144, 24, 30, 44),
                    Color.FromArgb(178, 14, 18, 28),
                    90.0);

                LinearGradientBrush men = new LinearGradientBrush { StartPoint = new Point(0.5, 0), EndPoint = new Point(0.5, 1) };
                men.GradientStops.Add(new GradientStop(Color.FromArgb(92, 255, 255, 255), 0.0));
                men.GradientStops.Add(new GradientStop(Color.FromArgb(16, 255, 255, 255), 0.28));
                men.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.72));
                men.GradientStops.Add(new GradientStop(Color.FromArgb(46, acc.Start.R, acc.Start.G, acc.Start.B), 1.0));
                _meniscusLayer.Background = men;

                LinearGradientBrush rim = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
                rim.GradientStops.Add(new GradientStop(Color.FromArgb(220, 255, 255, 255), 0.0));
                rim.GradientStops.Add(new GradientStop(Color.FromArgb(108, acc.Start.R, acc.Start.G, acc.Start.B), 0.5));
                rim.GradientStops.Add(new GradientStop(Color.FromArgb(165, 255, 255, 255), 1.0));
                _specularRim.BorderBrush = rim;
            }
        }

        // =====================================================================
        // View Builder: Structured 4-Tier Control Center vs. Customize Studio
        // =====================================================================
        private void RebuildActiveView()
        {
            CcAccentPalette acc = GetActiveAccent();
            bool light = IsLightGlass();
            ApplyShellMaterial(acc);

            Color modBg = light ? Color.FromArgb(168, 255, 255, 255) : Color.FromArgb(104, 38, 46, 66);
            Color modHover = light ? Color.FromArgb(225, 232, 240, 252) : Color.FromArgb(158, 56, 68, 96);
            Color modRim = light ? Color.FromArgb(95, 255, 255, 255) : Color.FromArgb(62, 255, 255, 255);
            Color fgMain = light ? Color.FromRgb(18, 22, 30) : Color.FromRgb(248, 250, 254);
            Color fgSub = light ? Color.FromArgb(162, 46, 54, 70) : Color.FromArgb(172, 198, 210, 232);

            _contentHost.Children.Clear();
            _brightnessSlider = null;
            _volumeSlider = null;
            _mediaTitleBlock = null;
            _cpuValText = null;
            _ramValText = null;
            _cpuFillBar = null;
            _ramFillBar = null;

            // Header Bar (Clock + Date | Battery | Éditer | Close)
            _contentHost.Children.Add(BuildHeaderBar(acc, light, fgMain, fgSub, modHover));

            if (_isCustomizeMode)
            {
                BuildCustomizeStudioView(acc, modBg, modHover, modRim, fgMain, fgSub);
            }
            else
            {
                BuildStructuredControlView(acc, light, modBg, modHover, modRim, fgMain, fgSub);
            }

            RefreshLiveTelemetry();
        }

        private Grid BuildHeaderBar(CcAccentPalette acc, bool light, Color fgMain, Color fgSub, Color hoverCol)
        {
            Grid hdr = new Grid { Margin = new Thickness(3, 0, 2, 12) };
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            if (_isCustomizeMode)
            {
                StackPanel titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                titleStack.Children.Add(new TextBlock
                {
                    Text = "Personnaliser le Centre",
                    FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"),
                    FontSize = 15.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(fgMain)
                });
                titleStack.Children.Add(new TextBlock
                {
                    Text = "Style Liquid Glass, modules et raccourcis",
                    FontSize = 11,
                    Foreground = new SolidColorBrush(fgSub)
                });
                Grid.SetColumn(titleStack, 0);
                hdr.Children.Add(titleStack);
            }
            else
            {
                StackPanel clockStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                _timeBlock = new TextBlock
                {
                    FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"),
                    FontSize = 19,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(fgMain)
                };
                _dateBlock = new TextBlock
                {
                    FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                    FontSize = 11.2,
                    Foreground = new SolidColorBrush(fgSub),
                    Margin = new Thickness(0, -2, 0, 0)
                };
                clockStack.Children.Add(_timeBlock);
                clockStack.Children.Add(_dateBlock);
                Grid.SetColumn(clockStack, 0);
                hdr.Children.Add(clockStack);
            }

            StackPanel rightControls = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            if (!_isCustomizeMode)
            {
                // Graphical Battery Capsule
                Border battPill = new Border
                {
                    CornerRadius = new CornerRadius(12),
                    Background = new SolidColorBrush(light ? Color.FromArgb(145, 255, 255, 255) : Color.FromArgb(88, 42, 50, 70)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(52, 255, 255, 255)),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(8, 4, 8, 4),
                    Margin = new Thickness(0, 0, 6, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    ToolTip = "Batterie et alimentation"
                };
                StackPanel battRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

                Border battShell = new Border
                {
                    Width = 22,
                    Height = 11,
                    CornerRadius = new CornerRadius(3),
                    BorderBrush = new SolidColorBrush(fgMain),
                    BorderThickness = new Thickness(1.2),
                    Padding = new Thickness(1.2),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 5, 0)
                };
                _batteryFillBar = new Border
                {
                    HorizontalAlignment = HorizontalAlignment.Left,
                    CornerRadius = new CornerRadius(1.5),
                    Background = new SolidColorBrush(Color.FromRgb(52, 211, 153)),
                    Width = 14
                };
                battShell.Child = _batteryFillBar;

                _batteryText = new TextBlock
                {
                    Text = "100%",
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(fgMain),
                    VerticalAlignment = VerticalAlignment.Center
                };
                battRow.Children.Add(battShell);
                battRow.Children.Add(_batteryText);
                battPill.Child = battRow;
                rightControls.Children.Add(battPill);
            }

            // Customize / Done Pill Button
            Border custBtn = new Border
            {
                CornerRadius = new CornerRadius(13),
                Background = _isCustomizeMode
                    ? (Brush)new LinearGradientBrush(acc.Start, acc.End, 45.0)
                    : new SolidColorBrush(light ? Color.FromArgb(145, 255, 255, 255) : Color.FromArgb(88, 42, 50, 70)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(65, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 4.5, 9, 4.5),
                Margin = new Thickness(0, 0, 6, 0),
                Cursor = Cursors.Hand,
                ToolTip = _isCustomizeMode ? "Retour au Centre de contrôle" : "Personnaliser l'apparence et les raccourcis"
            };
            StackPanel custInner = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Brush custFg = _isCustomizeMode ? new SolidColorBrush(acc.OnAccentForeground) : new SolidColorBrush(fgMain);
            custInner.Children.Add(VectorGlyphs.Create(_isCustomizeMode ? ControlGlyph.Check : ControlGlyph.Customize, 12.5, custFg));
            custInner.Children.Add(new TextBlock
            {
                Text = _isCustomizeMode ? "Terminé" : "Éditer",
                FontSize = 11.2,
                FontWeight = FontWeights.SemiBold,
                Foreground = custFg,
                Margin = new Thickness(5, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            custBtn.Child = custInner;
            custBtn.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
            custBtn.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                _isCustomizeMode = !_isCustomizeMode;
                RebuildActiveView();
                RepositionAboveAnchor();
            };
            rightControls.Children.Add(custBtn);

            // Clean Close (✕) Circle
            Border closeBtn = CreateRoundGlyphButton(ControlGlyph.Close, "Fermer (Échap)", Color.FromRgb(232, 68, 58), fgMain, () => Close());
            rightControls.Children.Add(closeBtn);

            Grid.SetColumn(rightControls, 1);
            hdr.Children.Add(rightControls);
            return hdr;
        }

        // =====================================================================
        // 1. STRUCTURED 4-TIER BENTO CONTROL CENTER (Zero Redundancy!)
        // =====================================================================
        private void BuildStructuredControlView(CcAccentPalette acc, bool light, Color modBg, Color modHover, Color modRim, Color fgMain, Color fgSub)
        {
            // TIER 1: Symmetric 2-Column Bento [RÉSEAU | MÉDIA]
            if (_config.CcShowConnectivity || _config.CcShowMedia)
            {
                Grid tier1 = new Grid { Margin = new Thickness(0, 0, 0, 10) };
                if (_config.CcShowConnectivity && _config.CcShowMedia)
                {
                    tier1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    tier1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
                    tier1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                    Border connCard = BuildConnectivityCard(acc, modBg, modHover, modRim, fgMain, fgSub);
                    Grid.SetColumn(connCard, 0);
                    tier1.Children.Add(connCard);

                    Border mediaCard = BuildMediaCard(acc, modBg, modHover, modRim, fgMain, fgSub);
                    Grid.SetColumn(mediaCard, 2);
                    tier1.Children.Add(mediaCard);
                }
                else if (_config.CcShowConnectivity)
                {
                    tier1.Children.Add(BuildConnectivityCard(acc, modBg, modHover, modRim, fgMain, fgSub));
                }
                else
                {
                    tier1.Children.Add(BuildMediaCard(acc, modBg, modHover, modRim, fgMain, fgSub));
                }
                _contentHost.Children.Add(tier1);
            }

            // TIER 2: Hardware Sliders Card [AFFICHAGE & AUDIO]
            if (_config.CcShowSliders)
            {
                Border slidersCard = CreateGlassModule(modBg, modRim, new Thickness(12, 10, 12, 11), new Thickness(0, 0, 0, 10));
                StackPanel spSliders = new StackPanel();
                spSliders.Children.Add(CreateSectionMicroLabel("AFFICHAGE & AUDIO", fgSub, new Thickness(2, 0, 0, 7)));

                bool brightSupported;
                int initBright = SystemHardwareController.GetScreenBrightnessPercent(out brightSupported);
                _brightnessSlider = CreateEmbeddedAppleSlider(
                    ControlGlyph.Sun,
                    "Luminosité",
                    initBright,
                    acc,
                    fgMain,
                    null,
                    val => SystemHardwareController.SetScreenBrightnessPercent(val));
                _brightnessSlider.Track.Margin = new Thickness(0, 0, 0, 8);
                spSliders.Children.Add(_brightnessSlider.Track);

                bool isMuted;
                int initVol = SystemHardwareController.GetMasterVolumePercent(out isMuted);
                ControlGlyph initVolGlyph = (isMuted || initVol == 0)
                    ? ControlGlyph.VolumeMute
                    : (initVol < 40 ? ControlGlyph.VolumeLow : ControlGlyph.VolumeHigh);

                _volumeSlider = CreateEmbeddedAppleSlider(
                    initVolGlyph,
                    "Son",
                    isMuted ? 0 : initVol,
                    acc,
                    fgMain,
                    () =>
                    {
                        bool nowMuted = SystemHardwareController.ToggleMasterMute();
                        bool dummy;
                        int cur = SystemHardwareController.GetMasterVolumePercent(out dummy);
                        SyncVolumeSliderVisuals(nowMuted ? 0 : cur, nowMuted, acc, fgMain);
                    },
                    val =>
                    {
                        SystemHardwareController.SetMasterVolumePercent(val);
                        SyncVolumeSliderVisuals(val, val == 0, acc, fgMain);
                    });
                if (isMuted && _volumeSlider.PctLabel != null)
                    _volumeSlider.PctLabel.Text = "Muet";
                spSliders.Children.Add(_volumeSlider.Track);

                slidersCard.Child = spSliders;
                _contentHost.Children.Add(slidersCard);
            }

            // TIER 3: Curated System Actions Grid (4-Column Balanced Bento, ZERO overlap!)
            if (_config.CcShowQuickActions && _config.CcQuickActionIds != null && _config.CcQuickActionIds.Count > 0)
            {
                List<CcTileDefinition> activeTiles = new List<CcTileDefinition>();
                foreach (string id in _config.CcQuickActionIds)
                {
                    CcTileDefinition def = _allTiles.Find(t => t.Id == id);
                    if (def != null) activeTiles.Add(def);
                }

                if (activeTiles.Count > 0)
                {
                    Border actionsWrap = CreateGlassModule(modBg, modRim, new Thickness(10, 9, 10, 10), new Thickness(0, 0, 0, 10));
                    StackPanel spActions = new StackPanel();
                    spActions.Children.Add(CreateSectionMicroLabel("RACCOURCIS SYSTÈME", fgSub, new Thickness(4, 0, 0, 6)));

                    int cols = activeTiles.Count <= 3 ? activeTiles.Count : 4;
                    UniformGrid tileGrid = new UniformGrid { Columns = cols };
                    Color tileSurface = light ? Color.FromArgb(148, 255, 255, 255) : Color.FromArgb(84, 52, 62, 86);
                    foreach (CcTileDefinition tile in activeTiles)
                    {
                        tileGrid.Children.Add(BuildQuickActionTile(tile, acc, tileSurface, modHover, modRim, fgMain));
                    }
                    spActions.Children.Add(tileGrid);
                    actionsWrap.Child = spActions;
                    _contentHost.Children.Add(actionsWrap);
                }
            }

            // TIER 4: Compact Live Telemetry Strip [CPU & RAM]
            if (_config.CcShowSystemMonitor)
            {
                _contentHost.Children.Add(BuildTelemetryModule(acc, modBg, modRim, fgMain, fgSub));
            }

            // FOOTER: Clean 2-Button Dock & Taskbar Controls (Zero overlap with Quick Actions!)
            Grid footer = new Grid();
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border btnDockSettings = BuildFooterPill(ControlGlyph.Settings, "Réglages du Dock", modBg, modHover, modRim, fgMain, () =>
            {
                Close();
                if (_onOpenSettings != null) _onOpenSettings();
            });
            Grid.SetColumn(btnDockSettings, 0);

            string taskbarLabel = (_config.TaskbarMode == TaskbarIntegrationMode.KeepWindowsTaskbar)
                ? "Masquer barre Win"
                : "Afficher barre Win";
            Border btnWinBar = BuildFooterPill(ControlGlyph.WindowsLogo, taskbarLabel, modBg, modHover, modRim, fgMain, () =>
            {
                Close();
                if (_onToggleWindowsTaskbar != null) _onToggleWindowsTaskbar();
            });
            Grid.SetColumn(btnWinBar, 2);

            footer.Children.Add(btnDockSettings);
            footer.Children.Add(btnWinBar);
            _contentHost.Children.Add(footer);
        }

        private Border BuildConnectivityCard(CcAccentPalette acc, Color modBg, Color modHover, Color modRim, Color fgMain, Color fgSub)
        {
            Border card = CreateGlassModule(modBg, modRim, new Thickness(10, 9, 10, 9), new Thickness(0));
            StackPanel stack = new StackPanel();
            stack.Children.Add(CreateSectionMicroLabel("RÉSEAU", fgSub, new Thickness(4, 0, 0, 5)));

            bool netConnected;
            string netSummary = SystemHardwareController.GetActiveNetworkSummary(out netConnected);
            bool airplaneOn = SystemHardwareController.IsAirplaneModeEnabled();

            stack.Children.Add(BuildConnectivityRow(ControlGlyph.Wifi, "Wi-Fi", netSummary, netConnected, acc, modHover, fgMain, fgSub, () =>
            {
                Close();
                TaskbarController.OpenQuickSettings();
            }));

            stack.Children.Add(BuildConnectivityRow(ControlGlyph.Bluetooth, "Bluetooth", "Appareils", true, acc, modHover, fgMain, fgSub, () =>
            {
                Close();
                OpenUriSafe("ms-settings:bluetooth");
            }));

            // Bottom Compact Radio Pair: Avion + Partage (strictly connectivity domain!)
            Grid bottomPair = new Grid { Margin = new Thickness(0, 5, 0, 0) };
            bottomPair.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bottomPair.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            bottomPair.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border airBtn = BuildMiniConnectivityPill(ControlGlyph.Airplane, "Avion", airplaneOn, acc, modHover, fgMain, () =>
            {
                Close();
                OpenUriSafe("ms-settings:network-airplanemode");
            });
            Grid.SetColumn(airBtn, 0);

            Border hotBtn = BuildMiniConnectivityPill(ControlGlyph.Hotspot, "Partage", false, acc, modHover, fgMain, () =>
            {
                Close();
                OpenUriSafe("ms-settings:network-mobilehotspot");
            });
            Grid.SetColumn(hotBtn, 2);

            bottomPair.Children.Add(airBtn);
            bottomPair.Children.Add(hotBtn);
            stack.Children.Add(bottomPair);

            card.Child = stack;
            return card;
        }

        private Border BuildConnectivityRow(ControlGlyph glyph, string title, string sub, bool active, CcAccentPalette acc, Color hoverBg, Color fgMain, Color fgSub, Action onClick)
        {
            Border row = new Border
            {
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(5, 5, 6, 5),
                Margin = new Thickness(0, 1, 0, 1),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand
            };

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border circle = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(14),
                Background = active
                    ? (Brush)new LinearGradientBrush(acc.Start, acc.End, 45.0)
                    : new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)),
                Margin = new Thickness(0, 0, 8, 0),
                Child = CenterElement(VectorGlyphs.Create(glyph, 14, active ? new SolidColorBrush(acc.OnAccentForeground) : new SolidColorBrush(fgMain)))
            };
            Grid.SetColumn(circle, 0);

            StackPanel txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            txt.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 11.8,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(fgMain)
            });
            txt.Children.Add(new TextBlock
            {
                Text = sub,
                FontSize = 10,
                Foreground = new SolidColorBrush(fgSub),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            Grid.SetColumn(txt, 1);

            g.Children.Add(circle);
            g.Children.Add(txt);
            row.Child = g;

            row.MouseEnter += (s, e) => row.Background = new SolidColorBrush(hoverBg);
            row.MouseLeave += (s, e) => row.Background = Brushes.Transparent;
            row.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
            row.MouseLeftButtonUp += (s, e) => { e.Handled = true; onClick(); };
            return row;
        }

        private Border BuildMiniConnectivityPill(ControlGlyph glyph, string title, bool active, CcAccentPalette acc, Color hoverBg, Color fgMain, Action onClick)
        {
            Brush normalBg = active
                ? (Brush)new LinearGradientBrush(acc.Start, acc.End, 45.0)
                : new SolidColorBrush(Color.FromArgb(32, 255, 255, 255));
            Brush fg = active ? new SolidColorBrush(acc.OnAccentForeground) : new SolidColorBrush(fgMain);

            Border pill = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = normalBg,
                Padding = new Thickness(6, 5.5, 6, 5.5),
                Cursor = Cursors.Hand
            };

            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            sp.Children.Add(VectorGlyphs.Create(glyph, 12, fg));
            sp.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 10.2,
                FontWeight = FontWeights.SemiBold,
                Foreground = fg,
                Margin = new Thickness(4, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            pill.Child = sp;

            pill.MouseEnter += (s, e) => { if (!active) pill.Background = new SolidColorBrush(hoverBg); else pill.Opacity = 0.88; };
            pill.MouseLeave += (s, e) => { if (!active) pill.Background = normalBg; else pill.Opacity = 1.0; };
            pill.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
            pill.MouseLeftButtonUp += (s, e) => { e.Handled = true; onClick(); };
            return pill;
        }

        private Border BuildMediaCard(CcAccentPalette acc, Color modBg, Color modHover, Color modRim, Color fgMain, Color fgSub)
        {
            Border card = CreateGlassModule(modBg, modRim, new Thickness(11, 9, 11, 9), new Thickness(0));
            Grid layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            StackPanel badgeRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            Border musicBadge = new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(7),
                Background = new LinearGradientBrush(acc.Start, acc.End, 45.0),
                Margin = new Thickness(0, 0, 7, 0),
                Child = CenterElement(VectorGlyphs.Create(ControlGlyph.MusicNote, 12, new SolidColorBrush(acc.OnAccentForeground)))
            };
            badgeRow.Children.Add(musicBadge);
            badgeRow.Children.Add(new TextBlock
            {
                Text = "EN LECTURE",
                FontSize = 9.8,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(fgSub),
                VerticalAlignment = VerticalAlignment.Center
            });
            Grid.SetRow(badgeRow, 0);

            _mediaTitleBlock = new TextBlock
            {
                Text = SystemHardwareController.DetectNowPlayingTitle(),
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(fgMain),
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxHeight = 36,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 8)
            };
            Grid.SetRow(_mediaTitleBlock, 1);

            UniformGrid transport = new UniformGrid { Columns = 3, Rows = 1 };
            transport.Children.Add(BuildMediaBtn(ControlGlyph.PrevTrack, false, acc, modHover, fgMain, () => SystemHardwareController.SendMediaKey(NativeMethods.VK_MEDIA_PREV_TRACK)));
            transport.Children.Add(BuildMediaBtn(ControlGlyph.PlayPause, true, acc, modHover, fgMain, () => SystemHardwareController.SendMediaKey(NativeMethods.VK_MEDIA_PLAY_PAUSE)));
            transport.Children.Add(BuildMediaBtn(ControlGlyph.NextTrack, false, acc, modHover, fgMain, () => SystemHardwareController.SendMediaKey(NativeMethods.VK_MEDIA_NEXT_TRACK)));
            Grid.SetRow(transport, 2);

            layout.Children.Add(badgeRow);
            layout.Children.Add(_mediaTitleBlock);
            layout.Children.Add(transport);
            card.Child = layout;
            return card;
        }

        private Border BuildMediaBtn(ControlGlyph glyph, bool primary, CcAccentPalette acc, Color hoverBg, Color fgMain, Action onClick)
        {
            Brush normalBg = primary
                ? (Brush)new LinearGradientBrush(acc.Start, acc.End, 45.0)
                : new SolidColorBrush(Color.FromArgb(34, 255, 255, 255));
            Brush iconFg = primary ? new SolidColorBrush(acc.OnAccentForeground) : new SolidColorBrush(fgMain);

            Border b = new Border
            {
                Height = 32,
                Margin = new Thickness(2, 0, 2, 0),
                CornerRadius = new CornerRadius(11),
                Background = normalBg,
                Cursor = Cursors.Hand,
                Child = CenterElement(VectorGlyphs.Create(glyph, 13.5, iconFg))
            };
            b.MouseEnter += (s, e) => { if (!primary) b.Background = new SolidColorBrush(hoverBg); else b.Opacity = 0.88; };
            b.MouseLeave += (s, e) => { if (!primary) b.Background = normalBg; else b.Opacity = 1.0; };
            b.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; onClick(); };
            return b;
        }

        // Authentic Apple Embedded Full-Bleed Liquid Glass Capsule Slider (independent state + dynamic contrast!)
        private EmbeddedSliderHandle CreateEmbeddedAppleSlider(
            ControlGlyph glyph,
            string ariaName,
            int initialPct,
            CcAccentPalette acc,
            Color fgMain,
            Action onLeftIconClick,
            Action<int> onValueChanged)
        {
            EmbeddedSliderHandle handle = new EmbeddedSliderHandle { TrackWidth = 330.0 };

            Border track = new Border
            {
                Height = 36,
                CornerRadius = new CornerRadius(18),
                Background = new SolidColorBrush(Color.FromArgb(72, 10, 14, 24)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(56, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                ClipToBounds = true,
                Cursor = Cursors.Hand,
                ToolTip = ariaName
            };

            Grid overlayGrid = new Grid();

            Canvas fillCanvas = new Canvas { IsHitTestVisible = false };
            LinearGradientBrush fillGrad = new LinearGradientBrush(
                Color.FromArgb(232, acc.Start.R, acc.Start.G, acc.Start.B),
                Color.FromArgb(238, acc.End.R, acc.End.G, acc.End.B),
                0.0);

            Border fill = new Border
            {
                Height = 34,
                CornerRadius = new CornerRadius(17),
                Background = fillGrad,
                Width = Math.Max(0, 330.0 * (initialPct / 100.0))
            };
            fillCanvas.Children.Add(fill);

            Grid hud = new Grid { Margin = new Thickness(12, 0, 14, 0) };
            hud.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            hud.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hud.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Brush leftContrastFg = (initialPct > 14)
                ? new SolidColorBrush(acc.OnAccentForeground)
                : new SolidColorBrush(fgMain);
            Brush rightContrastFg = (initialPct > 82)
                ? new SolidColorBrush(acc.OnAccentForeground)
                : new SolidColorBrush(fgMain);

            Border iconTouch = new Border
            {
                Width = 26,
                Height = 26,
                CornerRadius = new CornerRadius(13),
                Background = Brushes.Transparent,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(-2, 0, 7, 0)
            };
            ContentControl iconHost = new ContentControl
            {
                Content = VectorGlyphs.Create(glyph, 15.5, leftContrastFg),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            iconTouch.Child = iconHost;
            if (onLeftIconClick != null)
            {
                iconTouch.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
                iconTouch.MouseLeftButtonUp += (s, e) => { e.Handled = true; onLeftIconClick(); };
            }
            Grid.SetColumn(iconTouch, 0);

            TextBlock nameTxt = new TextBlock
            {
                Text = ariaName,
                FontSize = 11.8,
                FontWeight = FontWeights.SemiBold,
                Foreground = leftContrastFg,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            Grid.SetColumn(nameTxt, 1);

            TextBlock pctTxt = new TextBlock
            {
                Text = initialPct + "%",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = rightContrastFg,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            Grid.SetColumn(pctTxt, 2);

            hud.Children.Add(iconTouch);
            hud.Children.Add(nameTxt);
            hud.Children.Add(pctTxt);

            overlayGrid.Children.Add(fillCanvas);
            overlayGrid.Children.Add(hud);
            track.Child = overlayGrid;

            handle.Track = track;
            handle.FillBar = fill;
            handle.NameLabel = nameTxt;
            handle.PctLabel = pctTxt;
            handle.IconHost = iconHost;

            ControlGlyph currentGlyph = glyph;

            track.SizeChanged += (s, e) =>
            {
                double tw = Math.Max(60, track.ActualWidth - 2);
                handle.TrackWidth = tw;
                int curVal;
                if (int.TryParse(pctTxt.Text.TrimEnd('%'), out curVal))
                    fill.Width = tw * (curVal / 100.0);
                else if (pctTxt.Text == "Muet")
                    fill.Width = 0;
            };

            bool dragging = false;
            Action<Point> applyFromPoint = pt =>
            {
                double tw = Math.Max(60, track.ActualWidth - 2);
                handle.TrackWidth = tw;
                double ratio = Math.Max(0.0, Math.Min(1.0, pt.X / tw));
                int pct = (int)Math.Round(ratio * 100.0);
                fill.Width = tw * ratio;
                pctTxt.Text = pct + "%";

                Brush dynLeft = (pct > 14) ? new SolidColorBrush(acc.OnAccentForeground) : new SolidColorBrush(fgMain);
                Brush dynRight = (pct > 82) ? new SolidColorBrush(acc.OnAccentForeground) : new SolidColorBrush(fgMain);
                nameTxt.Foreground = dynLeft;
                pctTxt.Foreground = dynRight;
                if (onLeftIconClick == null)
                    iconHost.Content = VectorGlyphs.Create(currentGlyph, 15.5, dynLeft);

                onValueChanged(pct);
            };

            track.MouseLeftButtonDown += (s, e) =>
            {
                e.Handled = true;
                dragging = true;
                track.CaptureMouse();
                applyFromPoint(e.GetPosition(track));
            };
            track.MouseMove += (s, e) =>
            {
                if (dragging && e.LeftButton == MouseButtonState.Pressed)
                    applyFromPoint(e.GetPosition(track));
            };
            track.MouseLeftButtonUp += (s, e) =>
            {
                if (dragging)
                {
                    dragging = false;
                    track.ReleaseMouseCapture();
                }
            };

            return handle;
        }

        private void SyncVolumeSliderVisuals(int pct, bool muted, CcAccentPalette acc, Color fgMain)
        {
            if (_volumeSlider == null) return;
            int eff = muted ? 0 : pct;
            if (_volumeSlider.PctLabel != null)
            {
                _volumeSlider.PctLabel.Text = muted ? "Muet" : (pct + "%");
                _volumeSlider.PctLabel.Foreground = (eff > 82) ? new SolidColorBrush(acc.OnAccentForeground) : new SolidColorBrush(fgMain);
            }
            if (_volumeSlider.NameLabel != null)
                _volumeSlider.NameLabel.Foreground = (eff > 14) ? new SolidColorBrush(acc.OnAccentForeground) : new SolidColorBrush(fgMain);
            if (_volumeSlider.FillBar != null)
                _volumeSlider.FillBar.Width = Math.Max(0, _volumeSlider.TrackWidth * (eff / 100.0));
            if (_volumeSlider.IconHost != null)
            {
                ControlGlyph g = (muted || pct == 0)
                    ? ControlGlyph.VolumeMute
                    : (pct < 40 ? ControlGlyph.VolumeLow : ControlGlyph.VolumeHigh);
                Brush b = (eff > 14) ? new SolidColorBrush(acc.OnAccentForeground) : new SolidColorBrush(fgMain);
                _volumeSlider.IconHost.Content = VectorGlyphs.Create(g, 15.5, b);
            }
        }

        private Border BuildTelemetryModule(CcAccentPalette acc, Color modBg, Color modRim, Color fgMain, Color fgSub)
        {
            Border card = CreateGlassModule(modBg, modRim, new Thickness(12, 8, 12, 9), new Thickness(0, 0, 0, 10));
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            int cpuPct, ramPct; double usedGb, totalGb;
            SystemHardwareController.GetCpuAndRamMetrics(out cpuPct, out ramPct, out usedGb, out totalGb);

            StackPanel cpuBox = BuildSingleTelemetryGauge(ControlGlyph.Cpu, "CPU", cpuPct + "%", cpuPct, acc, fgMain, fgSub, out _cpuValText, out _cpuFillBar, w => _cpuBarMaxW = w);
            Grid.SetColumn(cpuBox, 0);

            string ramStr = totalGb > 0.5
                ? string.Format(CultureInfo.InvariantCulture, "{0:0.0} / {1:0} Go", usedGb, totalGb)
                : (ramPct + "%");
            StackPanel ramBox = BuildSingleTelemetryGauge(ControlGlyph.Activity, "RAM", ramStr, ramPct, acc, fgMain, fgSub, out _ramValText, out _ramFillBar, w => _ramBarMaxW = w);
            Grid.SetColumn(ramBox, 2);

            g.Children.Add(cpuBox);
            g.Children.Add(ramBox);
            card.Child = g;
            return card;
        }

        private StackPanel BuildSingleTelemetryGauge(
            ControlGlyph glyph, string title, string initValue, int initPct,
            CcAccentPalette acc, Color fgMain, Color fgSub,
            out TextBlock outValTxt, out Border outFill, Action<double> onTrackWidth)
        {
            StackPanel sp = new StackPanel();
            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 4.5) };
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            FrameworkElement ico = VectorGlyphs.Create(glyph, 12, new SolidColorBrush(acc.Start));
            ico.Margin = new Thickness(0, 0, 5, 0);
            Grid.SetColumn(ico, 0);

            TextBlock t = new TextBlock
            {
                Text = title,
                FontSize = 10.8,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(fgMain),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(t, 1);

            TextBlock v = new TextBlock
            {
                Text = initValue,
                FontSize = 10.5,
                FontWeight = FontWeights.Medium,
                Foreground = new SolidColorBrush(fgSub),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(v, 2);

            hdr.Children.Add(ico);
            hdr.Children.Add(t);
            hdr.Children.Add(v);
            sp.Children.Add(hdr);

            Border track = new Border
            {
                Height = 5.5,
                CornerRadius = new CornerRadius(2.75),
                Background = new SolidColorBrush(Color.FromArgb(65, 10, 14, 24)),
                ClipToBounds = true
            };
            Canvas c = new Canvas();
            Border fill = new Border
            {
                Height = 5.5,
                CornerRadius = new CornerRadius(2.75),
                Background = new LinearGradientBrush(acc.Start, acc.End, 0.0),
                Width = Math.Max(4, 140.0 * (initPct / 100.0))
            };
            c.Children.Add(fill);
            track.Child = c;
            track.SizeChanged += (s, e) =>
            {
                double w = Math.Max(40, track.ActualWidth);
                onTrackWidth(w);
            };
            sp.Children.Add(track);

            outValTxt = v;
            outFill = fill;
            return sp;
        }

        private Border BuildQuickActionTile(CcTileDefinition tile, CcAccentPalette acc, Color tileBg, Color tileHover, Color tileRim, Color fgMain)
        {
            bool isActive = (tile.IsActiveFunc != null) && tile.IsActiveFunc();

            Brush normalBg = isActive
                ? (Brush)new LinearGradientBrush(acc.Start, acc.End, 45.0)
                : new SolidColorBrush(tileBg);
            Brush textFg = isActive ? new SolidColorBrush(acc.OnAccentForeground) : new SolidColorBrush(fgMain);

            Border b = new Border
            {
                Margin = new Thickness(3),
                CornerRadius = new CornerRadius(13),
                Background = normalBg,
                BorderBrush = new SolidColorBrush(Color.FromArgb(isActive ? (byte)115 : (byte)36, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(5, 8.5, 5, 8.5),
                Cursor = Cursors.Hand,
                ToolTip = tile.Subtitle
            };

            StackPanel sp = new StackPanel();
            sp.Children.Add(CenterElement(VectorGlyphs.Create(tile.Glyph, 16.5, textFg)));
            sp.Children.Add(new TextBlock
            {
                Text = tile.Title,
                FontSize = 10.3,
                FontWeight = FontWeights.SemiBold,
                Foreground = textFg,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 5.5, 0, 0)
            });
            b.Child = sp;

            b.MouseEnter += (s, e) =>
            {
                if (!isActive) b.Background = new SolidColorBrush(tileHover);
                else b.Opacity = 0.90;
            };
            b.MouseLeave += (s, e) =>
            {
                if (!isActive) b.Background = normalBg;
                else b.Opacity = 1.0;
            };
            b.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
            b.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                tile.ExecuteAction(this);
            };
            return b;
        }

        private Border BuildFooterPill(ControlGlyph glyph, string text, Color bg, Color hoverBg, Color rim, Color fg, Action onClick)
        {
            Border b = CreateGlassModule(bg, rim, new Thickness(10, 8, 10, 8), new Thickness(0));
            b.Cursor = Cursors.Hand;

            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            Brush fgBrush = new SolidColorBrush(fg);
            sp.Children.Add(VectorGlyphs.Create(glyph, 13.5, fgBrush));
            sp.Children.Add(new TextBlock
            {
                Text = text,
                FontSize = 11.4,
                FontWeight = FontWeights.SemiBold,
                Foreground = fgBrush,
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            b.Child = sp;

            b.MouseEnter += (s, e) => b.Background = new SolidColorBrush(hoverBg);
            b.MouseLeave += (s, e) => b.Background = new SolidColorBrush(bg);
            b.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; onClick(); };
            return b;
        }

        // =====================================================================
        // 2. IN-PLACE LIVE CUSTOMIZE STUDIO
        // =====================================================================
        private void BuildCustomizeStudioView(CcAccentPalette acc, Color modBg, Color modHover, Color modRim, Color fgMain, Color fgSub)
        {
            // Section 1: Accent Palette & Glass Finish
            Border accentCard = CreateGlassModule(modBg, modRim, new Thickness(13, 10, 13, 12), new Thickness(0, 0, 0, 10));
            StackPanel spAcc = new StackPanel();
            spAcc.Children.Add(CreateSectionMicroLabel("COULEUR D'ACCENTUATION", fgSub, new Thickness(0, 0, 0, 8)));

            UniformGrid swatchRow = new UniformGrid { Columns = AccentPalettes.Length, Rows = 1 };
            for (int i = 0; i < AccentPalettes.Length; i++)
            {
                int capturedIdx = i;
                CcAccentPalette pal = AccentPalettes[i];
                bool selected = (_config.CcAccentIndex == i);

                Border sw = new Border
                {
                    Width = 35,
                    Height = 35,
                    CornerRadius = new CornerRadius(17.5),
                    Background = new LinearGradientBrush(pal.Start, pal.End, 45.0),
                    BorderBrush = selected ? Brushes.White : new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)),
                    BorderThickness = new Thickness(selected ? 2.4 : 1.0),
                    Cursor = Cursors.Hand,
                    ToolTip = pal.Name,
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                if (selected)
                    sw.Child = CenterElement(VectorGlyphs.Create(ControlGlyph.Check, 13.5, new SolidColorBrush(pal.OnAccentForeground)));

                sw.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
                sw.MouseLeftButtonUp += (s, e) =>
                {
                    e.Handled = true;
                    _config.CcAccentIndex = capturedIdx;
                    _config.Save();
                    RebuildActiveView();
                };
                swatchRow.Children.Add(sw);
            }
            spAcc.Children.Add(swatchRow);

            spAcc.Children.Add(CreateSectionMicroLabel("FINITION DU VERRE", fgSub, new Thickness(0, 11, 0, 6)));

            string[] densities = new[] { "Cristal Liquide", "Verre Fumé", "Clair Givré" };
            UniformGrid densGrid = new UniformGrid { Columns = 3, Rows = 1 };
            for (int d = 0; d < 3; d++)
            {
                int capD = d;
                bool selD = (_config.CcGlassDensity == d);
                Border pill = new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Background = selD
                        ? (Brush)new LinearGradientBrush(acc.Start, acc.End, 45.0)
                        : new SolidColorBrush(Color.FromArgb(34, 255, 255, 255)),
                    Padding = new Thickness(6, 6, 6, 6),
                    Margin = new Thickness(d == 0 ? 0 : 4, 0, 0, 0),
                    Cursor = Cursors.Hand,
                    Child = new TextBlock
                    {
                        Text = densities[d],
                        FontSize = 11,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = selD ? new SolidColorBrush(acc.OnAccentForeground) : new SolidColorBrush(fgMain),
                        HorizontalAlignment = HorizontalAlignment.Center
                    }
                };
                pill.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
                pill.MouseLeftButtonUp += (s, e) =>
                {
                    e.Handled = true;
                    _config.CcGlassDensity = capD;
                    _config.Save();
                    PrepareDesktopRefraction();
                    RebuildActiveView();
                    RepositionAboveAnchor();
                };
                densGrid.Children.Add(pill);
            }
            spAcc.Children.Add(densGrid);
            accentCard.Child = spAcc;
            _contentHost.Children.Add(accentCard);

            // Section 2: Visible Sections
            Border modCard = CreateGlassModule(modBg, modRim, new Thickness(13, 10, 13, 8), new Thickness(0, 0, 0, 10));
            StackPanel spMods = new StackPanel();
            spMods.Children.Add(CreateSectionMicroLabel("BLOCS AFFICHÉS", fgSub, new Thickness(0, 0, 0, 7)));

            WrapPanel modPills = new WrapPanel();
            modPills.Children.Add(BuildModuleToggleChip("Réseau", _config.CcShowConnectivity, acc, fgMain, () =>
            {
                _config.CcShowConnectivity = !_config.CcShowConnectivity; _config.Save(); RebuildActiveView(); RepositionAboveAnchor();
            }));
            modPills.Children.Add(BuildModuleToggleChip("Média", _config.CcShowMedia, acc, fgMain, () =>
            {
                _config.CcShowMedia = !_config.CcShowMedia; _config.Save(); RebuildActiveView(); RepositionAboveAnchor();
            }));
            modPills.Children.Add(BuildModuleToggleChip("Affichage & Audio", _config.CcShowSliders, acc, fgMain, () =>
            {
                _config.CcShowSliders = !_config.CcShowSliders; _config.Save(); RebuildActiveView(); RepositionAboveAnchor();
            }));
            modPills.Children.Add(BuildModuleToggleChip("Raccourcis", _config.CcShowQuickActions, acc, fgMain, () =>
            {
                _config.CcShowQuickActions = !_config.CcShowQuickActions; _config.Save(); RebuildActiveView(); RepositionAboveAnchor();
            }));
            modPills.Children.Add(BuildModuleToggleChip("CPU & RAM", _config.CcShowSystemMonitor, acc, fgMain, () =>
            {
                _config.CcShowSystemMonitor = !_config.CcShowSystemMonitor; _config.Save(); RebuildActiveView(); RepositionAboveAnchor();
            }));
            spMods.Children.Add(modPills);
            modCard.Child = spMods;
            _contentHost.Children.Add(modCard);

            // Section 3: Non-Redundant Quick Actions Picker (12 distinct system actions)
            Border tilesCard = CreateGlassModule(modBg, modRim, new Thickness(12, 10, 12, 10), new Thickness(0));
            StackPanel spTiles = new StackPanel();

            Grid tilesHdr = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            tilesHdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tilesHdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock tLbl = CreateSectionMicroLabel("RACCOURCIS SYSTÈME (AJOUTER / RETIRER)", fgSub, new Thickness(0));
            tLbl.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(tLbl, 0);

            TextBlock resetLbl = new TextBlock
            {
                Text = "↺ Par défaut",
                FontSize = 10.8,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(acc.Start),
                Cursor = Cursors.Hand
            };
            resetLbl.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
            resetLbl.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                _config.CcQuickActionIds = DockConfig.GetDefaultCcQuickActions();
                _config.Save();
                RebuildActiveView();
            };
            Grid.SetColumn(resetLbl, 1);
            tilesHdr.Children.Add(tLbl);
            tilesHdr.Children.Add(resetLbl);
            spTiles.Children.Add(tilesHdr);

            UniformGrid catalogGrid = new UniformGrid { Columns = 4, Margin = new Thickness(-3, 0, -3, 0) };
            foreach (CcTileDefinition def in _allTiles)
            {
                CcTileDefinition capDef = def;
                int orderIdx = _config.CcQuickActionIds.IndexOf(capDef.Id);
                bool enabled = (orderIdx >= 0);

                Brush chipBg = enabled
                    ? (Brush)new LinearGradientBrush(acc.Start, acc.End, 45.0)
                    : new SolidColorBrush(Color.FromArgb(30, 255, 255, 255));
                Brush chipFg = enabled ? new SolidColorBrush(acc.OnAccentForeground) : new SolidColorBrush(fgMain);

                Border cell = new Border
                {
                    Margin = new Thickness(3),
                    CornerRadius = new CornerRadius(12),
                    Background = chipBg,
                    BorderBrush = new SolidColorBrush(Color.FromArgb(enabled ? (byte)130 : (byte)40, 255, 255, 255)),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(4, 7, 4, 7),
                    Opacity = enabled ? 1.0 : 0.68,
                    Cursor = Cursors.Hand,
                    ToolTip = capDef.Subtitle
                };

                Grid cellGrid = new Grid();
                if (enabled)
                {
                    TextBlock ord = new TextBlock
                    {
                        Text = (orderIdx + 1).ToString(),
                        FontSize = 9,
                        FontWeight = FontWeights.Bold,
                        Foreground = chipFg,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        VerticalAlignment = VerticalAlignment.Top,
                        Margin = new Thickness(0, -3, 3, 0),
                        Opacity = 0.85
                    };
                    cellGrid.Children.Add(ord);
                }

                StackPanel sp = new StackPanel();
                sp.Children.Add(CenterElement(VectorGlyphs.Create(capDef.Glyph, 15, chipFg)));
                sp.Children.Add(new TextBlock
                {
                    Text = capDef.Title,
                    FontSize = 10,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = chipFg,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 4, 0, 0)
                });
                cellGrid.Children.Add(sp);
                cell.Child = cellGrid;

                cell.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
                cell.MouseLeftButtonUp += (s, e) =>
                {
                    e.Handled = true;
                    if (_config.CcQuickActionIds.Contains(capDef.Id))
                        _config.CcQuickActionIds.Remove(capDef.Id);
                    else
                        _config.CcQuickActionIds.Add(capDef.Id);
                    _config.Save();
                    RebuildActiveView();
                };

                catalogGrid.Children.Add(cell);
            }

            spTiles.Children.Add(catalogGrid);
            tilesCard.Child = spTiles;
            _contentHost.Children.Add(tilesCard);
        }

        private Border BuildModuleToggleChip(string title, bool active, CcAccentPalette acc, Color fgMain, Action onToggle)
        {
            Brush bg = active
                ? (Brush)new LinearGradientBrush(acc.Start, acc.End, 45.0)
                : new SolidColorBrush(Color.FromArgb(34, 255, 255, 255));
            Brush fg = active ? new SolidColorBrush(acc.OnAccentForeground) : new SolidColorBrush(fgMain);

            Border chip = new Border
            {
                CornerRadius = new CornerRadius(11),
                Background = bg,
                Padding = new Thickness(10, 5.5, 10, 5.5),
                Margin = new Thickness(0, 0, 6, 6),
                Cursor = Cursors.Hand
            };

            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal };
            if (active)
            {
                FrameworkElement chk = VectorGlyphs.Create(ControlGlyph.Check, 11, fg);
                chk.Margin = new Thickness(0, 0, 5, 0);
                row.Children.Add(chk);
            }
            row.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = fg
            });
            chip.Child = row;
            chip.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
            chip.MouseLeftButtonUp += (s, e) => { e.Handled = true; onToggle(); };
            return chip;
        }

        // =====================================================================
        // Curated Catalog of 12 Distinct, Zero-Redundancy System Actions
        // =====================================================================
        private static List<CcTileDefinition> BuildTileCatalog()
        {
            return new List<CcTileDefinition>
            {
                // Group A: Affichage & Ambiance
                new CcTileDefinition
                {
                    Id = "win_theme",
                    Title = "Mode Sombre",
                    Subtitle = "Basculer Windows 11 entre Thème Sombre et Clair",
                    Glyph = ControlGlyph.ThemeContrast,
                    IsActiveFunc = () => !SystemHardwareController.IsWindowsLightMode(),
                    ExecuteAction = win =>
                    {
                        win._suppressAutoClose = true;
                        SystemHardwareController.ToggleWindowsDarkLightTheme();
                        win.RebuildActiveView();
                        win._suppressAutoClose = false;
                    }
                },
                new CcTileDefinition
                {
                    Id = "nightlight",
                    Title = "Nocturne",
                    Subtitle = "Éclairage nocturne (filtre lumière bleue)",
                    Glyph = ControlGlyph.Sun,
                    ExecuteAction = win => { win.Close(); OpenUriSafe("ms-settings:nightlight"); }
                },
                new CcTileDefinition
                {
                    Id = "focus",
                    Title = "Focus",
                    Subtitle = "Ne pas déranger & Concentration Windows",
                    Glyph = ControlGlyph.Moon,
                    ExecuteAction = win => { win.Close(); OpenUriSafe("ms-settings:quiethours"); }
                },
                new CcTileDefinition
                {
                    Id = "cast",
                    Title = "Diffuser",
                    Subtitle = "Projeter sur un écran ou audio sans fil (Win+K)",
                    Glyph = ControlGlyph.Cast,
                    ExecuteAction = win => { win.Close(); TaskbarController.SendWinShortcut(NativeMethods.VK_K); }
                },

                // Group B: Productivité & Session
                new CcTileDefinition
                {
                    Id = "snip",
                    Title = "Capture",
                    Subtitle = "Capture d'écran Windows (Win+Shift+S)",
                    Glyph = ControlGlyph.Snip,
                    ExecuteAction = win =>
                    {
                        win.Close();
                        win.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(SystemHardwareController.TriggerScreenSnip));
                    }
                },
                new CcTileDefinition
                {
                    Id = "desktops",
                    Title = "Bureaux",
                    Subtitle = "Mission Control & Bureaux virtuels (Win+Tab)",
                    Glyph = ControlGlyph.Desktops,
                    ExecuteAction = win => { win.Close(); TaskbarController.OpenTaskView(); }
                },
                new CcTileDefinition
                {
                    Id = "taskmgr",
                    Title = "Tâches",
                    Subtitle = "Ouvrir le Gestionnaire des tâches",
                    Glyph = ControlGlyph.Activity,
                    ExecuteAction = win => { win.Close(); OpenUriSafe("taskmgr.exe"); }
                },
                new CcTileDefinition
                {
                    Id = "lock",
                    Title = "Verrouiller",
                    Subtitle = "Verrouiller immédiatement la session Windows",
                    Glyph = ControlGlyph.Lock,
                    ExecuteAction = win => { win.Close(); NativeMethods.LockWorkStation(); }
                },

                // Group C: Optional Extras (via Éditer only — zero duplicates!)
                new CcTileDefinition
                {
                    Id = "notifications",
                    Title = "Notifs",
                    Subtitle = "Centre de notifications et calendrier (Win+N)",
                    Glyph = ControlGlyph.Bell,
                    ExecuteAction = win => { win.Close(); TaskbarController.OpenNotificationCenter(); }
                },
                new CcTileDefinition
                {
                    Id = "terminal",
                    Title = "Terminal",
                    Subtitle = "Ouvrir Windows Terminal / PowerShell",
                    Glyph = ControlGlyph.Terminal,
                    ExecuteAction = win =>
                    {
                        win.Close();
                        string wt = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\wt.exe");
                        OpenUriSafe(File.Exists(wt) ? wt : "powershell.exe");
                    }
                },
                new CcTileDefinition
                {
                    Id = "calc",
                    Title = "Calculs",
                    Subtitle = "Ouvrir la Calculatrice Windows",
                    Glyph = ControlGlyph.Calculator,
                    ExecuteAction = win => { win.Close(); OpenUriSafe("calc.exe"); }
                },
                new CcTileDefinition
                {
                    Id = "win_settings",
                    Title = "Windows",
                    Subtitle = "Ouvrir les Paramètres Windows 11",
                    Glyph = ControlGlyph.Settings,
                    ExecuteAction = win => { win.Close(); OpenUriSafe("ms-settings:"); }
                }
            };
        }

        // =====================================================================
        // Live Telemetry Updater (Clock, Battery, Media, CPU & RAM)
        // =====================================================================
        private void RefreshLiveTelemetry()
        {
            DateTime now = DateTime.Now;
            CultureInfo fr = new CultureInfo("fr-FR");
            if (_timeBlock != null)
                _timeBlock.Text = now.ToString("HH:mm", fr);

            if (_dateBlock != null)
            {
                string rawDate = now.ToString("dddd d MMMM", fr);
                if (rawDate.Length > 1)
                    rawDate = char.ToUpper(rawDate[0], fr) + rawDate.Substring(1);
                _dateBlock.Text = rawDate;
            }

            if (_mediaTitleBlock != null && !_isCustomizeMode)
            {
                _mediaTitleBlock.Text = SystemHardwareController.DetectNowPlayingTitle();
            }

            try
            {
                SYSTEM_POWER_STATUS sps;
                if (GetSystemPowerStatus(out sps) && sps.BatteryFlag != 128 && sps.BatteryLifePercent <= 100)
                {
                    int pct = Math.Max(0, Math.Min(100, (int)sps.BatteryLifePercent));
                    bool charging = (sps.ACLineStatus == 1);
                    if (_batteryText != null)
                        _batteryText.Text = (charging ? "⚡ " : "") + pct + "%";
                    if (_batteryFillBar != null)
                    {
                        _batteryFillBar.Width = Math.Max(2.0, 18.0 * (pct / 100.0));
                        _batteryFillBar.Background = new SolidColorBrush(
                            pct <= 20 && !charging
                                ? Color.FromRgb(248, 113, 113)
                                : Color.FromRgb(52, 211, 153));
                    }
                }
                else
                {
                    if (_batteryText != null) _batteryText.Text = "Secteur";
                    if (_batteryFillBar != null) _batteryFillBar.Width = 18.0;
                }
            }
            catch { }

            if (_config.CcShowSystemMonitor && !_isCustomizeMode && _cpuValText != null && _ramValText != null)
            {
                int cpuPct, ramPct; double usedGb, totalGb;
                SystemHardwareController.GetCpuAndRamMetrics(out cpuPct, out ramPct, out usedGb, out totalGb);
                _cpuValText.Text = cpuPct + "%";
                _ramValText.Text = totalGb > 0.5
                    ? string.Format(CultureInfo.InvariantCulture, "{0:0.0} / {1:0} Go", usedGb, totalGb)
                    : (ramPct + "%");

                if (_cpuFillBar != null)
                    _cpuFillBar.Width = Math.Max(4.0, _cpuBarMaxW * (cpuPct / 100.0));
                if (_ramFillBar != null)
                    _ramFillBar.Width = Math.Max(4.0, _ramBarMaxW * (ramPct / 100.0));
            }
        }

        private static TextBlock CreateSectionMicroLabel(string text, Color fgSub, Thickness margin)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 9.5,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(fgSub),
                Margin = margin
            };
        }

        private static Border CreateGlassModule(Color bg, Color rimCol, Thickness pad, Thickness margin)
        {
            return new Border
            {
                Margin = margin,
                CornerRadius = new CornerRadius(19),
                Background = new SolidColorBrush(bg),
                BorderBrush = new LinearGradientBrush(
                    Color.FromArgb(rimCol.A, rimCol.R, rimCol.G, rimCol.B),
                    Color.FromArgb((byte)(rimCol.A / 3), rimCol.R, rimCol.G, rimCol.B),
                    90.0),
                BorderThickness = new Thickness(1),
                Padding = pad
            };
        }

        private static Border CreateRoundGlyphButton(ControlGlyph glyph, string tooltip, Color hoverCol, Color fg, Action onClick)
        {
            Border b = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(14),
                Background = new SolidColorBrush(Color.FromArgb(36, 255, 255, 255)),
                Cursor = Cursors.Hand,
                ToolTip = tooltip,
                Child = CenterElement(VectorGlyphs.Create(glyph, 13.5, new SolidColorBrush(fg)))
            };
            b.MouseEnter += (s, e) => b.Background = new SolidColorBrush(hoverCol);
            b.MouseLeave += (s, e) => b.Background = new SolidColorBrush(Color.FromArgb(36, 255, 255, 255));
            b.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; onClick(); };
            return b;
        }

        private static Grid CenterElement(FrameworkElement el)
        {
            Grid g = new Grid();
            el.HorizontalAlignment = HorizontalAlignment.Center;
            el.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(el);
            return g;
        }

        private static void OpenUriSafe(string uri)
        {
            try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); } catch { }
        }
    }
}
