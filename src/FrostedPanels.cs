using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace SequoiaDock
{
    public class MacMenuItemSpec
    {
        public string Title { get; set; }
        public string RightHint { get; set; }
        public bool IsSeparator { get; set; }
        public bool IsHeader { get; set; }
        public bool IsChecked { get; set; }
        public bool IsDestructive { get; set; }
        public Action OnClick { get; set; }
    }

    // =========================================================================
    // 1. Liquid Glass Context Menu Window
    // =========================================================================
    public class MacContextMenuWindow : Window
    {
        public MacContextMenuWindow(List<MacMenuItemSpec> items, bool lightTheme, Point anchorBottomCenterDip)
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;

            Color bgTop = lightTheme ? Color.FromArgb(236, 250, 252, 255) : Color.FromArgb(228, 32, 36, 48);
            Color bgBot = lightTheme ? Color.FromArgb(244, 236, 240, 248) : Color.FromArgb(240, 20, 23, 32);
            Color fgMain = lightTheme ? Color.FromArgb(255, 22, 24, 30) : Color.FromArgb(255, 246, 248, 252);
            Color fgMuted = lightTheme ? Color.FromArgb(150, 40, 44, 56) : Color.FromArgb(155, 205, 214, 232);
            Color sepCol = lightTheme ? Color.FromArgb(28, 0, 0, 0) : Color.FromArgb(38, 255, 255, 255);

            LinearGradientBrush rimBrush = new LinearGradientBrush(
                lightTheme ? Color.FromArgb(210, 255, 255, 255) : Color.FromArgb(135, 255, 255, 255),
                lightTheme ? Color.FromArgb(65, 0, 0, 0) : Color.FromArgb(52, 130, 200, 255),
                45.0);

            Border outerCard = new Border
            {
                Margin = new Thickness(14),
                MinWidth = 236,
                MaxWidth = 350,
                CornerRadius = new CornerRadius(16),
                Background = new LinearGradientBrush(bgTop, bgBot, 90.0),
                BorderBrush = rimBrush,
                BorderThickness = new Thickness(1.2),
                Padding = new Thickness(6, 7, 6, 7),
                Effect = new DropShadowEffect
                {
                    BlurRadius = 26,
                    ShadowDepth = 8,
                    Opacity = lightTheme ? 0.22 : 0.50,
                    Color = Colors.Black
                }
            };

            StackPanel stack = new StackPanel();

            foreach (MacMenuItemSpec spec in items)
            {
                if (spec.IsSeparator)
                {
                    stack.Children.Add(new Border
                    {
                        Height = 1,
                        Margin = new Thickness(10, 5, 10, 5),
                        Background = new SolidColorBrush(sepCol)
                    });
                    continue;
                }

                if (spec.IsHeader)
                {
                    stack.Children.Add(new TextBlock
                    {
                        Text = spec.Title,
                        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                        FontSize = 11,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = new SolidColorBrush(fgMuted),
                        Margin = new Thickness(11, 3, 11, 4),
                        TextTrimming = TextTrimming.CharacterEllipsis
                    });
                    continue;
                }

                Border row = new Border
                {
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(10, 6.5, 10, 6.5),
                    Background = Brushes.Transparent,
                    Cursor = Cursors.Hand
                };

                Grid rowGrid = new Grid();
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                TextBlock checkMark = new TextBlock
                {
                    Text = spec.IsChecked ? "•" : "",
                    FontSize = 14,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(56, 182, 255)),
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(checkMark, 0);

                Color itemFg = spec.IsDestructive ? Color.FromRgb(255, 82, 72) : fgMain;

                TextBlock label = new TextBlock
                {
                    Text = spec.Title,
                    FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                    FontSize = 12.8,
                    Foreground = new SolidColorBrush(itemFg),
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                Grid.SetColumn(label, 1);

                TextBlock hint = new TextBlock
                {
                    Text = spec.RightHint ?? "",
                    FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                    FontSize = 11.2,
                    Foreground = new SolidColorBrush(fgMuted),
                    Margin = new Thickness(12, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(hint, 2);

                rowGrid.Children.Add(checkMark);
                rowGrid.Children.Add(label);
                if (!string.IsNullOrEmpty(spec.RightHint))
                    rowGrid.Children.Add(hint);

                row.Child = rowGrid;

                MacMenuItemSpec captured = spec;
                row.MouseEnter += (s, e) =>
                {
                    row.Background = new LinearGradientBrush(
                        captured.IsDestructive ? Color.FromArgb(225, 240, 68, 58) : Color.FromArgb(220, 24, 148, 255),
                        captured.IsDestructive ? Color.FromArgb(225, 205, 48, 40) : Color.FromArgb(220, 0, 114, 226),
                        0.0);
                    label.Foreground = Brushes.White;
                    checkMark.Foreground = Brushes.White;
                    hint.Foreground = new SolidColorBrush(Color.FromArgb(215, 255, 255, 255));
                };

                row.MouseLeave += (s, e) =>
                {
                    row.Background = Brushes.Transparent;
                    label.Foreground = new SolidColorBrush(itemFg);
                    checkMark.Foreground = new SolidColorBrush(Color.FromRgb(56, 182, 255));
                    hint.Foreground = new SolidColorBrush(fgMuted);
                };

                row.MouseLeftButtonUp += (s, e) =>
                {
                    e.Handled = true;
                    Close();
                    if (captured.OnClick != null)
                        Dispatcher.BeginInvoke(DispatcherPriority.Background, captured.OnClick);
                };

                stack.Children.Add(row);
            }

            outerCard.Child = stack;
            Content = outerCard;

            Loaded += (s, e) =>
            {
                double w = ActualWidth;
                double h = ActualHeight;
                double screenW = SystemParameters.PrimaryScreenWidth;
                double left = Math.Max(6, Math.Min(screenW - w - 6, anchorBottomCenterDip.X - w * 0.5));
                double top = Math.Max(6, anchorBottomCenterDip.Y - h + 6);
                Left = left;
                Top = top;
                Activate();
            };

            Deactivated += (s, e) => { try { Close(); } catch { } };
            KeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
        }
    }

    // =========================================================================
    // 2. Liquid Glass Dock Preferences Window (Live Real-Time Customization)
    // =========================================================================
    public class DockSettingsWindow : Window
    {
        public DockSettingsWindow(DockConfig config, Action<bool> onConfigChanged, Action onAddAppClicked, Action onResetPinned)
        {
            Title = "Réglages du Dock — SequoiaDock";
            Width = 472;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;

            Color winTop = Color.FromArgb(238, 28, 33, 46);
            Color winBot = Color.FromArgb(246, 18, 21, 30);
            Color secBg = Color.FromArgb(145, 44, 50, 68);
            Color fgMain = Color.FromRgb(246, 248, 252);
            Color fgMuted = Color.FromArgb(168, 200, 210, 230);

            Border frame = new Border
            {
                Margin = new Thickness(18),
                CornerRadius = new CornerRadius(22),
                Background = new LinearGradientBrush(winTop, winBot, 90.0),
                BorderBrush = new LinearGradientBrush(
                    Color.FromArgb(145, 255, 255, 255),
                    Color.FromArgb(65, 110, 195, 255),
                    45.0),
                BorderThickness = new Thickness(1.3),
                Padding = new Thickness(20, 16, 20, 20),
                Effect = new DropShadowEffect
                {
                    BlurRadius = 30,
                    ShadowDepth = 9,
                    Opacity = 0.56,
                    Color = Colors.Black
                }
            };

            StackPanel main = new StackPanel();

            // Header Bar with reliable Close buttons on BOTH sides + middle Drag zone
            Grid titleBar = new Grid { Margin = new Thickness(0, 0, 0, 14), Background = Brushes.Transparent };
            titleBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            titleBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            titleBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel traffic = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            Border closeHit = new Border
            {
                Width = 22,
                Height = 22,
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                ToolTip = "Fermer (Échap)",
                Child = new Border
                {
                    Width = 14,
                    Height = 14,
                    CornerRadius = new CornerRadius(7),
                    Background = new SolidColorBrush(Color.FromRgb(255, 95, 87)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = "×",
                        FontSize = 11,
                        FontWeight = FontWeights.Bold,
                        Foreground = new SolidColorBrush(Color.FromArgb(200, 60, 10, 10)),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(0, -1.5, 0, 0)
                    }
                }
            };
            closeHit.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
            closeHit.MouseLeftButtonUp += (s, e) => { e.Handled = true; Close(); };

            Border minDot = new Border
            {
                Width = 13,
                Height = 13,
                CornerRadius = new CornerRadius(6.5),
                Background = new SolidColorBrush(Color.FromRgb(254, 188, 46)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(5, 0, 8, 0),
                Cursor = Cursors.Hand,
                ToolTip = "Réduire"
            };
            minDot.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
            minDot.MouseLeftButtonUp += (s, e) => { e.Handled = true; WindowState = WindowState.Minimized; };

            Border maxDot = new Border
            {
                Width = 13,
                Height = 13,
                CornerRadius = new CornerRadius(6.5),
                Background = new SolidColorBrush(Color.FromRgb(40, 200, 64)),
                VerticalAlignment = VerticalAlignment.Center
            };
            traffic.Children.Add(closeHit);
            traffic.Children.Add(minDot);
            traffic.Children.Add(maxDot);
            Grid.SetColumn(traffic, 0);

            Border dragZone = new Border { Background = Brushes.Transparent, Cursor = Cursors.SizeAll };
            dragZone.Child = new TextBlock
            {
                Text = "Réglages du Dock · Liquid Glass",
                FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"),
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(fgMain),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            dragZone.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ButtonState == MouseButtonState.Pressed) DragMove();
            };
            Grid.SetColumn(dragZone, 1);

            Border rightCloseBtn = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Color.FromArgb(45, 255, 255, 255)),
                Padding = new Thickness(9, 3, 9, 3),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "Fermer (Échap)",
                Child = new TextBlock
                {
                    Text = "✕",
                    FontSize = 12,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(fgMain)
                }
            };
            rightCloseBtn.MouseEnter += (s, e) => rightCloseBtn.Background = new SolidColorBrush(Color.FromRgb(235, 68, 58));
            rightCloseBtn.MouseLeave += (s, e) => rightCloseBtn.Background = new SolidColorBrush(Color.FromArgb(45, 255, 255, 255));
            rightCloseBtn.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
            rightCloseBtn.MouseLeftButtonUp += (s, e) => { e.Handled = true; Close(); };
            Grid.SetColumn(rightCloseBtn, 2);

            titleBar.Children.Add(traffic);
            titleBar.Children.Add(dragZone);
            titleBar.Children.Add(rightCloseBtn);
            main.Children.Add(titleBar);

            KeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };

            // Section 1: Size & Magnification Sliders
            Border secSliders = CreateSectionCard(secBg);
            StackPanel spSliders = new StackPanel();

            TextBlock sizeValLbl = new TextBlock { Foreground = new SolidColorBrush(fgMuted), FontSize = 12, Text = config.IconSize + " px" };
            spSliders.Children.Add(CreateHeaderValueRow("Taille du Dock (icônes)", sizeValLbl, fgMain));
            Slider sizeSlider = new Slider { Minimum = 22, Maximum = 66, Value = config.IconSize, Margin = new Thickness(0, 4, 0, 12) };
            sizeSlider.ValueChanged += (s, e) =>
            {
                config.IconSize = (int)Math.Round(sizeSlider.Value);
                sizeValLbl.Text = config.IconSize + " px";
                config.Save();
                onConfigChanged(false);
            };
            spSliders.Children.Add(sizeSlider);

            TextBlock magValLbl = new TextBlock
            {
                Foreground = new SolidColorBrush(fgMuted),
                FontSize = 12,
                Text = config.EnableMagnification ? config.MagnificationPeak.ToString("0.00") + "×" : "Désactivé"
            };
            spSliders.Children.Add(CreateHeaderValueRow("Agrandissement au survol", magValLbl, fgMain));
            Slider magSlider = new Slider
            {
                Minimum = 1.0,
                Maximum = 2.0,
                Value = config.EnableMagnification ? config.MagnificationPeak : 1.0,
                Margin = new Thickness(0, 4, 0, 2)
            };
            magSlider.ValueChanged += (s, e) =>
            {
                double v = Math.Round(magSlider.Value, 2);
                if (v <= 1.03)
                {
                    config.EnableMagnification = false;
                    magValLbl.Text = "Désactivé";
                }
                else
                {
                    config.EnableMagnification = true;
                    config.MagnificationPeak = v;
                    magValLbl.Text = v.ToString("0.00") + "×";
                }
                config.Save();
                onConfigChanged(false);
            };
            spSliders.Children.Add(magSlider);
            secSliders.Child = spSliders;
            main.Children.Add(secSliders);

            // Section 2: Appearance & Material
            Border secTheme = CreateSectionCard(secBg);
            StackPanel spTheme = new StackPanel();

            int currentThemeChoice = 0;
            if (config.Theme == DockThemeMode.AppleLiquidGlass) currentThemeChoice = 0;
            else if (config.Theme == DockThemeMode.SequoiaDark) currentThemeChoice = 1;
            else if (config.Theme == DockThemeMode.SonomaLight) currentThemeChoice = 2;
            else if (config.Theme == DockThemeMode.CrystalFrost) currentThemeChoice = 3;

            spTheme.Children.Add(CreateComboRow("Matériau optique", new[]
            {
                "Apple Liquid Glass (Réfractif)",
                "Sequoia Sombre (Givré)",
                "Sonoma Clair",
                "Cristal Minimaliste"
            }, currentThemeChoice, fgMain, idx =>
            {
                if (idx == 0) config.Theme = DockThemeMode.AppleLiquidGlass;
                else if (idx == 1) config.Theme = DockThemeMode.SequoiaDark;
                else if (idx == 2) config.Theme = DockThemeMode.SonomaLight;
                else config.Theme = DockThemeMode.CrystalFrost;
                config.Save();
                onConfigChanged(true);
            }));

            spTheme.Children.Add(CreateCheckRow("Flou DWM Acrylic Windows 11 supplémentaire", config.UseNativeDwmAcrylic, fgMain, val =>
            {
                config.UseNativeDwmAcrylic = val;
                config.Save();
                onConfigChanged(true);
            }));

            spTheme.Children.Add(CreateCheckRow("Prévisualiser les fenêtres actives au survol", config.EnableWindowPreviews, fgMain, val =>
            {
                config.EnableWindowPreviews = val;
                config.Save();
            }));

            spTheme.Children.Add(CreateCheckRow("Animer l'ouverture des applications (rebond)", config.EnableLaunchBounce, fgMain, val =>
            {
                config.EnableLaunchBounce = val;
                config.Save();
            }));

            secTheme.Child = spTheme;
            main.Children.Add(secTheme);

            // Section 3: Windows 11 Integration
            Border secSys = CreateSectionCard(secBg);
            StackPanel spSys = new StackPanel();

            spSys.Children.Add(CreateComboRow("Barre Windows 11", new[]
            {
                "Remplacer totalement (recommandé)",
                "Masquage automatique Windows",
                "Conserver les deux visibles"
            }, (int)config.TaskbarMode, fgMain, idx =>
            {
                config.TaskbarMode = (TaskbarIntegrationMode)idx;
                config.Save();
                TaskbarController.ApplyTaskbarMode(config.TaskbarMode);
            }));

            spSys.Children.Add(CreateComboRow("Visibilité du Dock", new[]
            {
                "Toujours visible (sauf plein écran)",
                "Masquer sur fenêtres maximisées",
                "Masquage automatique (Win+Alt+D)"
            }, (int)config.VisibilityMode, fgMain, idx =>
            {
                config.VisibilityMode = (DockVisibilityMode)idx;
                config.Save();
                onConfigChanged(false);
            }));

            TextBlock delayValLbl = new TextBlock
            {
                Foreground = new SolidColorBrush(fgMuted),
                FontSize = 12,
                Text = config.AutoHideRevealDelayMs == 0 ? "Instantané" : (config.AutoHideRevealDelayMs + " ms")
            };
            Grid delayHeader = CreateHeaderValueRow("Délai d'apparition (masquage auto)", delayValLbl, fgMain);
            delayHeader.Margin = new Thickness(0, 6, 0, 0);
            spSys.Children.Add(delayHeader);

            Slider delaySlider = new Slider
            {
                Minimum = 0,
                Maximum = 450,
                TickFrequency = 25,
                IsSnapToTickEnabled = true,
                Value = config.AutoHideRevealDelayMs,
                Margin = new Thickness(0, 4, 0, 2)
            };
            delaySlider.ValueChanged += (s, e) =>
            {
                config.AutoHideRevealDelayMs = (int)Math.Round(delaySlider.Value);
                delayValLbl.Text = config.AutoHideRevealDelayMs == 0 ? "Instantané" : (config.AutoHideRevealDelayMs + " ms");
                config.Save();
            };
            spSys.Children.Add(delaySlider);

            secSys.Child = spSys;
            main.Children.Add(secSys);

            // Action Buttons Footer
            Grid footer = new Grid { Margin = new Thickness(0, 4, 0, 0) };
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Button btnAdd = new Button
            {
                Content = "+ Épingler app...",
                Margin = new Thickness(0, 0, 6, 0),
                Padding = new Thickness(10, 8, 10, 8),
                Background = new SolidColorBrush(Color.FromRgb(10, 132, 255)),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand
            };
            btnAdd.Click += (s, e) => { if (onAddAppClicked != null) onAddAppClicked(); };
            Grid.SetColumn(btnAdd, 0);

            Button btnReset = new Button
            {
                Content = "Réinitialiser",
                Margin = new Thickness(0, 0, 6, 0),
                Padding = new Thickness(10, 8, 10, 8),
                Background = new SolidColorBrush(secBg),
                Foreground = new SolidColorBrush(fgMain),
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            btnReset.Click += (s, e) => { if (onResetPinned != null) onResetPinned(); };
            Grid.SetColumn(btnReset, 1);

            Button btnCloseFooter = new Button
            {
                Content = "Fermer",
                Padding = new Thickness(18, 8, 18, 8),
                Background = new SolidColorBrush(Color.FromArgb(200, 72, 78, 98)),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand
            };
            btnCloseFooter.Click += (s, e) => Close();
            Grid.SetColumn(btnCloseFooter, 2);

            footer.Children.Add(btnAdd);
            footer.Children.Add(btnReset);
            footer.Children.Add(btnCloseFooter);
            main.Children.Add(footer);

            main.Children.Add(new TextBlock
            {
                Text = "Glissez un fichier sur une app pour l'ouvrir · Glissez les icônes pour réorganiser · Molette sur Centre de contrôle = Volume",
                FontSize = 10.2,
                Foreground = new SolidColorBrush(fgMuted),
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 10, 0, 0)
            });

            frame.Child = main;
            Content = frame;
        }

        private Border CreateSectionCard(Color bg)
        {
            return new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = new SolidColorBrush(bg),
                BorderBrush = new SolidColorBrush(Color.FromArgb(35, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14, 11, 14, 11),
                Margin = new Thickness(0, 0, 0, 10)
            };
        }

        private Grid CreateHeaderValueRow(string label, TextBlock rightValue, Color fg)
        {
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock t = new TextBlock { Text = label, FontSize = 12.5, FontWeight = FontWeights.Medium, Foreground = new SolidColorBrush(fg) };
            Grid.SetColumn(t, 0);
            Grid.SetColumn(rightValue, 1);
            g.Children.Add(t);
            g.Children.Add(rightValue);
            return g;
        }

        private Grid CreateComboRow(string label, string[] choices, int selectedIndex, Color fg, Action<int> onChanged)
        {
            Grid g = new Grid { Margin = new Thickness(0, 3, 0, 7) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(145) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            TextBlock t = new TextBlock { Text = label, FontSize = 12.5, Foreground = new SolidColorBrush(fg), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(t, 0);
            ComboBox cb = new ComboBox { FontSize = 12, Padding = new Thickness(6, 4, 6, 4) };
            foreach (string c in choices) cb.Items.Add(c);
            cb.SelectedIndex = Math.Max(0, Math.Min(choices.Length - 1, selectedIndex));
            cb.SelectionChanged += (s, e) => { if (cb.SelectedIndex >= 0) onChanged(cb.SelectedIndex); };
            Grid.SetColumn(cb, 1);
            g.Children.Add(t);
            g.Children.Add(cb);
            return g;
        }

        private CheckBox CreateCheckRow(string label, bool initial, Color fg, Action<bool> onChanged)
        {
            CheckBox chk = new CheckBox
            {
                Content = new TextBlock { Text = label, FontSize = 12.5, Foreground = new SolidColorBrush(fg) },
                IsChecked = initial,
                Margin = new Thickness(0, 4, 0, 4),
                Cursor = Cursors.Hand
            };
            chk.Checked += (s, e) => onChanged(true);
            chk.Unchecked += (s, e) => onChanged(false);
            return chk;
        }
    }
}
