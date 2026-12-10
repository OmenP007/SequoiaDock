using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WpfPath = System.Windows.Shapes.Path;

namespace SequoiaDock
{
    public enum ControlGlyph
    {
        Wifi,
        Bluetooth,
        Airplane,
        Hotspot,
        Moon,
        Sun,
        ThemeContrast,
        VolumeHigh,
        VolumeLow,
        VolumeMute,
        PlayPause,
        PrevTrack,
        NextTrack,
        MusicNote,
        Snip,
        Search,
        Cast,
        Cpu,
        Activity,
        Terminal,
        Calculator,
        Settings,
        Lock,
        Power,
        Bell,
        Customize,
        Check,
        Close,
        WindowsLogo,
        Desktops
    }

    internal static class VectorGlyphs
    {
        public static FrameworkElement Create(ControlGlyph glyph, double size, Brush brush, double strokeThickness = 1.85)
        {
            Canvas canvas = new Canvas
            {
                Width = 24,
                Height = 24,
                IsHitTestVisible = false
            };

            switch (glyph)
            {
                case ControlGlyph.Wifi:
                    AddStroke(canvas, "M 2.5,9.2 C 7.8,4.3 16.2,4.3 21.5,9.2", brush, strokeThickness);
                    AddStroke(canvas, "M 5.8,12.8 C 9.3,9.5 14.7,9.5 18.2,12.8", brush, strokeThickness);
                    AddStroke(canvas, "M 9.2,16.3 C 10.8,14.8 13.2,14.8 14.8,16.3", brush, strokeThickness);
                    AddFill(canvas, "M 12,18.4 A 1.4,1.4 0 1 1 11.99,18.4 Z", brush);
                    break;

                case ControlGlyph.Bluetooth:
                    AddStroke(canvas, "M 7,7 L 17,17 L 12,21.5 L 12,2.5 L 17,7 L 7,17", brush, strokeThickness);
                    break;

                case ControlGlyph.Airplane:
                    AddFill(canvas, "M 21,15.5 L 21,13.5 L 13.5,9 L 13.5,3.8 C 13.5,2.9 12.8,2.2 12,2.2 C 11.2,2.2 10.5,2.9 10.5,3.8 L 10.5,9 L 3,13.5 L 3,15.5 L 10.5,13.2 L 10.5,18.5 L 8.2,20.2 L 8.2,21.6 L 12,20.5 L 15.8,21.6 L 15.8,20.2 L 13.5,18.5 L 13.5,13.2 Z", brush);
                    break;

                case ControlGlyph.Hotspot:
                    AddStroke(canvas, "M 8.5,12 A 5.5,5.5 0 1 1 15.5,17.2", brush, strokeThickness);
                    AddStroke(canvas, "M 15.5,12 A 5.5,5.5 0 1 1 8.5,6.8", brush, strokeThickness);
                    break;

                case ControlGlyph.Moon:
                    AddFill(canvas, "M 19.5,14.8 A 7.8,7.8 0 0 1 9.2,4.5 A 8.2,8.2 0 1 0 19.5,14.8 Z", brush);
                    break;

                case ControlGlyph.Sun:
                    AddStroke(canvas, "M 12,7.5 A 4.5,4.5 0 1 1 11.99,7.5 Z", brush, strokeThickness);
                    AddStroke(canvas, "M 12,2.5 L 12,4.6 M 12,19.4 L 12,21.5 M 2.5,12 L 4.6,12 M 19.4,12 L 21.5,12 M 5.3,5.3 L 6.8,6.8 M 17.2,17.2 L 18.7,18.7 M 18.7,5.3 L 17.2,6.8 M 6.8,17.2 L 5.3,18.7", brush, strokeThickness);
                    break;

                case ControlGlyph.ThemeContrast:
                    AddStroke(canvas, "M 12,3.2 A 8.8,8.8 0 1 1 11.99,3.2 Z", brush, strokeThickness);
                    AddFill(canvas, "M 12,3.5 A 8.5,8.5 0 0 1 12,20.5 Z", brush);
                    break;

                case ControlGlyph.VolumeHigh:
                    AddFill(canvas, "M 3.5,9.5 L 7.5,9.5 L 12.5,5 L 12.5,19 L 7.5,14.5 L 3.5,14.5 Z", brush);
                    AddStroke(canvas, "M 15.6,8.8 C 17.2,10.5 17.2,13.5 15.6,15.2", brush, strokeThickness);
                    AddStroke(canvas, "M 18.4,6.2 C 21.3,9.4 21.3,14.6 18.4,17.8", brush, strokeThickness);
                    break;

                case ControlGlyph.VolumeLow:
                    AddFill(canvas, "M 4.5,9.5 L 8.5,9.5 L 13.5,5 L 13.5,19 L 8.5,14.5 L 4.5,14.5 Z", brush);
                    AddStroke(canvas, "M 16.6,8.8 C 18.2,10.5 18.2,13.5 16.6,15.2", brush, strokeThickness);
                    break;

                case ControlGlyph.VolumeMute:
                    AddFill(canvas, "M 3.5,9.5 L 7.5,9.5 L 12.5,5 L 12.5,19 L 7.5,14.5 L 3.5,14.5 Z", brush);
                    AddStroke(canvas, "M 16,9.5 L 21,14.5 M 21,9.5 L 16,14.5", brush, strokeThickness);
                    break;

                case ControlGlyph.PlayPause:
                    AddFill(canvas, "M 4.5,6 L 13,12 L 4.5,18 Z M 15.2,6 L 17.6,6 L 17.6,18 L 15.2,18 Z M 19.2,6 L 21.6,6 L 21.6,18 L 19.2,18 Z", brush);
                    break;

                case ControlGlyph.PrevTrack:
                    AddFill(canvas, "M 5.5,6 L 7.8,6 L 7.8,18 L 5.5,18 Z M 18.5,6 L 9.5,12 L 18.5,18 Z", brush);
                    break;

                case ControlGlyph.NextTrack:
                    AddFill(canvas, "M 16.2,6 L 18.5,6 L 18.5,18 L 16.2,18 Z M 5.5,6 L 14.5,12 L 5.5,18 Z", brush);
                    break;

                case ControlGlyph.MusicNote:
                    AddStroke(canvas, "M 9,17.5 L 9,6.5 L 19,4.5 L 19,15.5", brush, strokeThickness);
                    AddFill(canvas, "M 6.8,17.5 A 2.3,2.0 0 1 1 6.79,17.5 Z M 16.8,15.5 A 2.3,2.0 0 1 1 16.79,15.5 Z", brush);
                    break;

                case ControlGlyph.Snip:
                    AddStroke(canvas, "M 4,8 L 4,4 L 8,4 M 16,4 L 20,4 L 20,8 M 20,16 L 20,20 L 16,20 M 8,20 L 4,20 L 4,16", brush, strokeThickness);
                    AddStroke(canvas, "M 9,12 L 15,12 M 12,9 L 12,15", brush, 1.6);
                    break;

                case ControlGlyph.Search:
                    AddStroke(canvas, "M 10.8,4.2 A 6.6,6.6 0 1 1 10.79,4.2 Z", brush, strokeThickness);
                    AddStroke(canvas, "M 15.8,15.8 L 20.4,20.4", brush, strokeThickness + 0.3);
                    break;

                case ControlGlyph.Cast:
                    AddStroke(canvas, "M 3.5,8.5 L 3.5,5.5 L 20.5,5.5 L 20.5,18.5 L 13.5,18.5", brush, strokeThickness);
                    AddStroke(canvas, "M 3.5,15.2 A 3.5,3.5 0 0 1 7,18.7 M 3.5,11.8 A 7,7 0 0 1 10.5,18.7", brush, strokeThickness);
                    AddFill(canvas, "M 3.8,18.4 A 1,1 0 1 1 3.79,18.4 Z", brush);
                    break;

                case ControlGlyph.Cpu:
                    AddStroke(canvas, "M 6.5,6.5 L 17.5,6.5 L 17.5,17.5 L 6.5,17.5 Z", brush, strokeThickness);
                    AddFill(canvas, "M 9.5,9.5 L 14.5,9.5 L 14.5,14.5 L 9.5,14.5 Z", brush);
                    AddStroke(canvas, "M 9,3.5 L 9,6.5 M 15,3.5 L 15,6.5 M 9,17.5 L 9,20.5 M 15,17.5 L 15,20.5 M 3.5,9 L 6.5,9 M 3.5,15 L 6.5,15 M 17.5,9 L 20.5,9 M 17.5,15 L 20.5,15", brush, 1.6);
                    break;

                case ControlGlyph.Activity:
                    AddStroke(canvas, "M 2.5,12.5 L 6.8,12.5 L 9.6,5.2 L 13.8,18.8 L 16.8,12.5 L 21.5,12.5", brush, strokeThickness);
                    break;

                case ControlGlyph.Terminal:
                    AddStroke(canvas, "M 3.5,5 L 20.5,5 L 20.5,19 L 3.5,19 Z", brush, strokeThickness);
                    AddStroke(canvas, "M 7,9.2 L 10.8,12 L 7,14.8 M 12.5,15 L 16.8,15", brush, strokeThickness);
                    break;

                case ControlGlyph.Calculator:
                    AddStroke(canvas, "M 5.5,3.5 L 18.5,3.5 L 18.5,20.5 L 5.5,20.5 Z M 8.5,7.2 L 15.5,7.2", brush, strokeThickness);
                    AddFill(canvas, "M 9,11.5 A 1.1,1.1 0 1 1 8.99,11.5 Z M 15,11.5 A 1.1,1.1 0 1 1 14.99,11.5 Z M 9,16 A 1.1,1.1 0 1 1 8.99,16 Z M 15,16 A 1.1,1.1 0 1 1 14.99,16 Z", brush);
                    break;

                case ControlGlyph.Settings:
                    AddStroke(canvas, "M 12,8.6 A 3.4,3.4 0 1 1 11.99,8.6 Z", brush, strokeThickness);
                    AddStroke(canvas, "M 12,3 L 12,5.2 M 12,18.8 L 12,21 M 3,12 L 5.2,12 M 18.8,12 L 21,12 M 5.6,5.6 L 7.2,7.2 M 16.8,16.8 L 18.4,18.4 M 18.4,5.6 L 16.8,7.2 M 7.2,16.8 L 5.6,18.4", brush, strokeThickness + 0.2);
                    break;

                case ControlGlyph.Lock:
                    AddStroke(canvas, "M 5.5,11 L 18.5,11 L 18.5,20 L 5.5,20 Z", brush, strokeThickness);
                    AddStroke(canvas, "M 8,11 L 8,7.6 A 4,4 0 0 1 16,7.6 L 16,11", brush, strokeThickness);
                    break;

                case ControlGlyph.Power:
                    AddStroke(canvas, "M 12,3.2 L 12,11.5", brush, strokeThickness + 0.2);
                    AddStroke(canvas, "M 7.2,6.2 A 7.6,7.6 0 1 0 16.8,6.2", brush, strokeThickness);
                    break;

                case ControlGlyph.Bell:
                    AddStroke(canvas, "M 18,15.5 L 6,15.5 C 6,15.5 7.2,13.8 7.2,9.8 A 4.8,4.8 0 0 1 16.8,9.8 C 16.8,13.8 18,15.5 18,15.5 Z", brush, strokeThickness);
                    AddStroke(canvas, "M 10.2,18.5 A 2.2,2.2 0 0 0 13.8,18.5", brush, strokeThickness);
                    break;

                case ControlGlyph.Customize:
                    AddStroke(canvas, "M 4,7.5 L 20,7.5 M 4,16.5 L 20,16.5", brush, strokeThickness);
                    AddFill(canvas, "M 9.5,7.5 A 2.4,2.4 0 1 1 9.49,7.5 Z M 15.5,16.5 A 2.4,2.4 0 1 1 15.49,16.5 Z", brush);
                    break;

                case ControlGlyph.Check:
                    AddStroke(canvas, "M 5,12.5 L 9.8,17.2 L 19.2,7.2", brush, strokeThickness + 0.35);
                    break;

                case ControlGlyph.Close:
                    AddStroke(canvas, "M 6.5,6.5 L 17.5,17.5 M 17.5,6.5 L 6.5,17.5", brush, strokeThickness + 0.2);
                    break;

                case ControlGlyph.WindowsLogo:
                    AddFill(canvas, "M 3.5,3.5 L 11.2,3.5 L 11.2,11.2 L 3.5,11.2 Z M 12.8,3.5 L 20.5,3.5 L 20.5,11.2 L 12.8,11.2 Z M 3.5,12.8 L 11.2,12.8 L 11.2,20.5 L 3.5,20.5 Z M 12.8,12.8 L 20.5,12.8 L 20.5,20.5 L 12.8,20.5 Z", brush);
                    break;

                case ControlGlyph.Desktops:
                    AddStroke(canvas, "M 3.5,6.5 L 15.5,6.5 L 15.5,17.5 L 3.5,17.5 Z M 8.5,6.5 L 8.5,4 L 20.5,4 L 20.5,15 L 15.5,15", brush, strokeThickness);
                    break;
            }

            Viewbox vb = new Viewbox
            {
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform,
                Child = canvas,
                IsHitTestVisible = false
            };
            return vb;
        }

        private static void AddStroke(Canvas c, string pathData, Brush stroke, double thickness)
        {
            WpfPath p = new WpfPath
            {
                Data = Geometry.Parse(pathData),
                Stroke = stroke,
                StrokeThickness = thickness,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round
            };
            c.Children.Add(p);
        }

        private static void AddFill(Canvas c, string pathData, Brush fill)
        {
            WpfPath p = new WpfPath
            {
                Data = Geometry.Parse(pathData),
                Fill = fill
            };
            c.Children.Add(p);
        }
    }
}
