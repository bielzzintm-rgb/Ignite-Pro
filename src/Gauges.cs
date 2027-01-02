using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

public static class Gauges
{
    private static PointCollection BuildArcPoints(double cx, double cy, double r, double startDeg, double sweepDeg, int steps = 64)
    {
        var pts = new PointCollection();
        if (Math.Abs(sweepDeg) < 0.5) return pts;
        for (int i = 0; i <= steps; i++)
        {
            double rad = (startDeg + sweepDeg * i / steps) * Math.PI / 180.0;
            pts.Add(new Point(cx + r * Math.Cos(rad), cy + r * Math.Sin(rad)));
        }
        return pts;
    }

    // 1. Claro 2x2 Semicircular Arc Gauge (exact match to originais/Claro.webp!)
    public static (UIElement root, Action<double, string> update) CreateSemiArc(ThemePalette pal, Brush fillBrush, double width = 76, double height = 46, bool ticks = false)
    {
        var canvas = new Canvas { Width = width, Height = height, VerticalAlignment = VerticalAlignment.Center };
        double r = (width - 14) / 2.0;
        double cx = width / 2.0;
        double cy = height - 6;

        if (ticks)
        {
            for (int i = 0; i <= 10; i++)
            {
                double rad = (180 + 180.0 * i / 10) * Math.PI / 180.0;
                canvas.Children.Add(new Line
                {
                    X1 = cx + (r - 4) * Math.Cos(rad),
                    Y1 = cy + (r - 4) * Math.Sin(rad),
                    X2 = cx + (r + 1) * Math.Cos(rad),
                    Y2 = cy + (r + 1) * Math.Sin(rad),
                    Stroke = pal.TrackBg,
                    StrokeThickness = 1.5
                });
            }
        }

        var bgArc = new Polyline
        {
            Stroke = pal.TrackBg,
            StrokeThickness = 6.5,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Points = BuildArcPoints(cx, cy, r, 180, 180)
        };
        var fgArc = new Polyline
        {
            Stroke = fillBrush,
            StrokeThickness = 6.5,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        };
        var txt = new TextBlock
        {
            Text = "—",
            Foreground = ticks ? pal.TextPrimary : fillBrush,
            FontSize = ticks ? 14 : 15,
            FontWeight = FontWeights.Bold,
            Width = width,
            TextAlignment = TextAlignment.Center
        };
        Canvas.SetTop(txt, cy - 18);

        canvas.Children.Add(bgArc);
        canvas.Children.Add(fgArc);
        canvas.Children.Add(txt);

        Action<double, string> upd = (pct, label) =>
        {
            txt.Text = label;
            if (double.IsNaN(pct)) { fgArc.Points = new PointCollection(); return; }
            double clamped = Math.Max(0, Math.Min(100, pct));
            fgArc.Points = BuildArcPoints(cx, cy, r, 180, 180.0 * clamped / 100.0);
        };
        return (canvas, upd);
    }

    // 2. Escuro 4x1 Tall Horseshoe Glowing Arc Gauge (exact match to originais/Escuro.webp!)
    public static (UIElement root, Action<double, string, string> update) CreateHorseshoe(ThemePalette pal, Brush fillBrush, Color glowColor)
    {
        double w = 136, h = 92;
        var canvas = new Canvas { Width = w, Height = h, HorizontalAlignment = HorizontalAlignment.Center };
        double cx = w / 2.0, cy = 66, r = 50;

        var bgArc = new Polyline
        {
            Stroke = pal.TrackBg,
            StrokeThickness = 10,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Points = BuildArcPoints(cx, cy, r, 168, 204)
        };
        var fgArc = new Polyline
        {
            Stroke = fillBrush,
            StrokeThickness = 10,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Effect = new DropShadowEffect { BlurRadius = 12, ShadowDepth = 0, Color = glowColor, Opacity = 0.5 }
        };
        var valTxt = new TextBlock
        {
            Text = "—",
            Foreground = fillBrush,
            FontSize = 26,
            FontWeight = FontWeights.Bold,
            Width = w,
            TextAlignment = TextAlignment.Center
        };
        Canvas.SetTop(valTxt, 38);

        var subTxt = new TextBlock
        {
            Text = "",
            Foreground = pal.TextMuted,
            FontSize = 11.5,
            Width = w,
            TextAlignment = TextAlignment.Center
        };
        Canvas.SetTop(subTxt, 72);

        canvas.Children.Add(bgArc);
        canvas.Children.Add(fgArc);
        canvas.Children.Add(valTxt);
        canvas.Children.Add(subTxt);

        Action<double, string, string> upd = (pct, mainLabel, subLabel) =>
        {
            valTxt.Text = mainLabel;
            subTxt.Text = subLabel;
            if (double.IsNaN(pct)) { fgArc.Points = new PointCollection(); return; }
            double clamped = Math.Max(0, Math.Min(100, pct));
            fgArc.Points = BuildArcPoints(cx, cy, r, 168, 204.0 * clamped / 100.0);
        };
        return (canvas, upd);
    }

    // 3. Escuro Network Speedometer Dial with Ticks & Glowing Needle (exact match to originais/Escuro.webp!)
    public static (UIElement root, Action<double, string> update) CreateSpeedometer(ThemePalette pal)
    {
        double w = 136, h = 92;
        var canvas = new Canvas { Width = w, Height = h, HorizontalAlignment = HorizontalAlignment.Center };
        double cx = w / 2.0, cy = 68, r = 48;

        var outerArc = new Polyline
        {
            Stroke = pal.TrackBg,
            StrokeThickness = 4,
            Points = BuildArcPoints(cx, cy, r, 180, 180)
        };
        canvas.Children.Add(outerArc);

        for (int i = 0; i <= 14; i++)
        {
            double rad = (180 + 180.0 * i / 14) * Math.PI / 180.0;
            bool major = i % 2 == 0;
            canvas.Children.Add(new Line
            {
                X1 = cx + (r - (major ? 10 : 6)) * Math.Cos(rad),
                Y1 = cy + (r - (major ? 10 : 6)) * Math.Sin(rad),
                X2 = cx + (r - 2) * Math.Cos(rad),
                Y2 = cy + (r - 2) * Math.Sin(rad),
                Stroke = major ? pal.TextMuted : pal.TrackBg,
                StrokeThickness = major ? 1.6 : 1.0
            });
        }

        var needleColor = pal.Kind == AppTheme.Gamer ? ThemePalette.B("#FF4D6A") : ThemePalette.B("#60A5FA");
        var glowCol = pal.Kind == AppTheme.Gamer ? ThemePalette.C("#FF2A4B") : ThemePalette.C("#3B82F6");
        var hubColor = pal.Kind == AppTheme.Gamer ? ThemePalette.B("#FF758F") : ThemePalette.B("#93C5FD");

        var needle = new Line
        {
            X1 = cx,
            Y1 = cy,
            X2 = cx + 28,
            Y2 = cy - 22,
            Stroke = needleColor,
            StrokeThickness = 3,
            StrokeEndLineCap = PenLineCap.Round,
            Effect = new DropShadowEffect { BlurRadius = 8, ShadowDepth = 0, Color = glowCol, Opacity = 0.7 }
        };
        var hub = new Ellipse { Width = 9, Height = 9, Fill = hubColor };
        Canvas.SetLeft(hub, cx - 4.5);
        Canvas.SetTop(hub, cy - 4.5);

        var subTxt = new TextBlock
        {
            Text = "Latência: —",
            Foreground = pal.TextSecondary,
            FontSize = 11.5,
            Width = w + 36,
            TextAlignment = TextAlignment.Center
        };
        Canvas.SetLeft(subTxt, -18);
        Canvas.SetTop(subTxt, 74);

        canvas.Children.Add(needle);
        canvas.Children.Add(hub);
        canvas.Children.Add(subTxt);

        Action<double, string> upd = (pct, label) =>
        {
            subTxt.Text = label;
            double clamped = double.IsNaN(pct) ? 15 : Math.Max(0, Math.Min(100, pct));
            double rad = (180 + 180.0 * clamped / 100.0) * Math.PI / 180.0;
            needle.X2 = cx + (r - 12) * Math.Cos(rad);
            needle.Y2 = cy + (r - 12) * Math.Sin(rad);
        };
        return (canvas, upd);
    }

    // 4. Gamer Crimson Circular Tachometer with Rotating Needle (exact match to originais/Gamer.webp!)
    public static (UIElement root, Action<double> update) CreateGamerTachometer(ThemePalette pal, bool isSemiSpeedo = false)
    {
        double sz = 58;
        var canvas = new Canvas { Width = sz, Height = sz, VerticalAlignment = VerticalAlignment.Center };
        double cx = sz / 2.0, cy = isSemiSpeedo ? sz * 0.64 : sz / 2.0, r = isSemiSpeedo ? 23 : 22;

        double startDeg = isSemiSpeedo ? 180 : 135;
        double totalSweep = isSemiSpeedo ? 180 : 270;

        var bgArc = new Polyline
        {
            Stroke = pal.TrackBg,
            StrokeThickness = isSemiSpeedo ? 3.5 : 5.5,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Points = BuildArcPoints(cx, cy, r, startDeg, totalSweep)
        };
        var fgArc = new Polyline
        {
            Stroke = pal.CpuGaugeGrad,
            StrokeThickness = isSemiSpeedo ? 3.5 : 5.5,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Effect = new DropShadowEffect { BlurRadius = 9, ShadowDepth = 0, Color = pal.GlowColor, Opacity = 0.65 }
        };
        canvas.Children.Add(bgArc);
        canvas.Children.Add(fgArc);

        if (isSemiSpeedo)
        {
            for (int i = 0; i <= 8; i++)
            {
                double rad = (180 + 180.0 * i / 8) * Math.PI / 180.0;
                canvas.Children.Add(new Line
                {
                    X1 = cx + (r - 5) * Math.Cos(rad),
                    Y1 = cy + (r - 5) * Math.Sin(rad),
                    X2 = cx + (r - 1.5) * Math.Cos(rad),
                    Y2 = cy + (r - 1.5) * Math.Sin(rad),
                    Stroke = pal.TextMuted,
                    StrokeThickness = 1.1
                });
            }
        }

        var needle = new Line
        {
            X1 = cx,
            Y1 = cy,
            X2 = cx,
            Y2 = cy - 14,
            Stroke = ThemePalette.B("#FF5A73"),
            StrokeThickness = 2.4,
            StrokeEndLineCap = PenLineCap.Round
        };
        var hub = new Ellipse { Width = 6, Height = 6, Fill = ThemePalette.B("#FF758F") };
        Canvas.SetLeft(hub, cx - 3);
        Canvas.SetTop(hub, cy - 3);
        canvas.Children.Add(needle);
        canvas.Children.Add(hub);

        Action<double> upd = pct =>
        {
            double clamped = double.IsNaN(pct) ? 0 : Math.Max(0, Math.Min(100, pct));
            fgArc.Points = BuildArcPoints(cx, cy, r, startDeg, totalSweep * clamped / 100.0);
            double rad = (startDeg + totalSweep * clamped / 100.0) * Math.PI / 180.0;
            needle.X2 = cx + (r - 6) * Math.Cos(rad);
            needle.Y2 = cy + (r - 6) * Math.Sin(rad);
        };
        return (canvas, upd);
    }

    // 5. Real-Time Smooth Sparkline with Area Fill & Optional Grid (exact match to all 3 originais!)
    public static (UIElement root, Action<IList<double>, double> update) CreateSparkline(ThemePalette pal, Color strokeColor, double height = 42, bool showGrid = false)
    {
        var grid = new Grid { Height = height, ClipToBounds = true };
        var canvas = new Canvas { Height = height, ClipToBounds = true };
        grid.Children.Add(canvas);

        var gridBrush = new SolidColorBrush(pal.SparkGridColor);
        gridBrush.Freeze();

        var strokeBrush = new SolidColorBrush(strokeColor);
        strokeBrush.Freeze();

        var areaBrush = new LinearGradientBrush(
            Color.FromArgb(85, strokeColor.R, strokeColor.G, strokeColor.B),
            Color.FromArgb(4, strokeColor.R, strokeColor.G, strokeColor.B),
            90);
        areaBrush.Freeze();

        var fillPoly = new Polygon { Fill = areaBrush };
        var line = new Polyline { Stroke = strokeBrush, StrokeThickness = 1.7, StrokeLineJoin = PenLineJoin.Round };
        var idleLine = new Line { X1 = 0, Y1 = height - 4, Y2 = height - 4, Stroke = strokeBrush, StrokeThickness = 1.2, Opacity = 0.35 };
        var linePts = new PointCollection(40);
        var polyPts = new PointCollection(44);
        fillPoly.Points = polyPts;
        line.Points = linePts;

        var hGridLines = new List<Line>(3);
        var vGridLines = new List<Line>(5);
        if (showGrid)
        {
            for (int r = 1; r <= 3; r++)
            {
                double y = height * r / 4.0;
                var gl = new Line { X1 = 0, X2 = 196, Y1 = y, Y2 = y, Stroke = gridBrush, StrokeThickness = 0.8 };
                hGridLines.Add(gl);
                canvas.Children.Add(gl);
            }
            for (int c = 1; c <= 5; c++)
            {
                var gl = new Line { X1 = 196 * c / 6.0, X2 = 196 * c / 6.0, Y1 = 0, Y2 = height, Stroke = gridBrush, StrokeThickness = 0.8 };
                vGridLines.Add(gl);
                canvas.Children.Add(gl);
            }
        }
        canvas.Children.Add(idleLine);
        canvas.Children.Add(fillPoly);
        canvas.Children.Add(line);

        IList<double> lastSamples = null;
        double lastMax = 100;
        double lastWidth = -1;

        Action<IList<double>, double> upd = (samples, maxVal) =>
        {
            lastSamples = samples;
            lastMax = maxVal;
            double w = grid.ActualWidth > 10 ? grid.ActualWidth : 196;
            double h = height;

            if (Math.Abs(w - lastWidth) > 0.5)
            {
                lastWidth = w;
                for (int r = 0; r < hGridLines.Count; r++) hGridLines[r].X2 = w;
                for (int c = 0; c < vGridLines.Count; c++) { double x = w * (c + 1) / 6.0; vGridLines[c].X1 = x; vGridLines[c].X2 = x; }
                idleLine.X2 = w;
            }

            if (samples == null || samples.Count < 2)
            {
                idleLine.Visibility = Visibility.Visible;
                fillPoly.Visibility = Visibility.Collapsed;
                line.Visibility = Visibility.Collapsed;
                return;
            }

            idleLine.Visibility = Visibility.Collapsed;
            fillPoly.Visibility = Visibility.Visible;
            line.Visibility = Visibility.Visible;

            double cap = Math.Max(1.0, maxVal);
            linePts.Clear();
            polyPts.Clear();
            int n = samples.Count;
            double denom = Math.Max(1, n - 1);

            for (int i = 0; i < n; i++)
            {
                double x = w * i / denom;
                double v = double.IsNaN(samples[i]) ? 0 : Math.Max(0, Math.Min(cap, samples[i]));
                double y = (h - 3) - (h - 7) * (v / cap);
                linePts.Add(new Point(x, y));
                if (i == 0) polyPts.Add(new Point(x, h));
                polyPts.Add(new Point(x, y));
                if (i == n - 1) polyPts.Add(new Point(x, h));
            }
        };

        grid.SizeChanged += (s, e) => { if (lastSamples != null) upd(lastSamples, lastMax); };

        return (grid, upd);
    }

    // 6. Smooth Pill Toggle Switch (exact match to Gamer.webp & IgnitePro-Telas.pdf!)
    public static Button CreateToggleSwitch(ThemePalette pal, bool isOn, Action<bool> onToggle, string accessibleName)
    {
        bool state = isOn;
        var track = new Border
        {
            Width = 38,
            Height = 20,
            CornerRadius = new CornerRadius(10),
            Background = state ? pal.ToggleOnBg : pal.ToggleOffBg,
            Padding = new Thickness(2)
        };
        if (state)
            track.Effect = new DropShadowEffect { BlurRadius = 8, ShadowDepth = 0, Color = pal.AccentColor, Opacity = 0.55 };

        var thumb = new Border
        {
            Width = 16,
            Height = 16,
            CornerRadius = new CornerRadius(8),
            Background = Brushes.White,
            HorizontalAlignment = state ? HorizontalAlignment.Right : HorizontalAlignment.Left
        };
        track.Child = thumb;

        var btn = new Button
        {
            Content = track,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            Cursor = System.Windows.Input.Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center
        };
        System.Windows.Automation.AutomationProperties.SetName(btn, accessibleName);

        var tpl = new ControlTemplate(typeof(Button));
        tpl.VisualTree = new FrameworkElementFactory(typeof(ContentPresenter));
        btn.Template = tpl;

        btn.Click += (s, e) =>
        {
            state = !state;
            track.Background = state ? pal.ToggleOnBg : pal.ToggleOffBg;
            thumb.HorizontalAlignment = state ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            track.Effect = state ? new DropShadowEffect { BlurRadius = 8, ShadowDepth = 0, Color = pal.AccentColor, Opacity = 0.55 } : null;
            onToggle?.Invoke(state);
        };
        return btn;
    }
}
