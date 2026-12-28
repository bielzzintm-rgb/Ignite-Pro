using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

public static class VectorIcons
{
    // Official Ignite Pro multi-layered flame + spark logo (crisp vector matching originais/Claro, Escuro, Gamer!)
    public static UIElement CreateLogo(double size = 28)
    {
        var canvas = new Canvas { Width = size, Height = size };
        double scale = size / 32.0;

        var outerFlame = new Path
        {
            Data = Geometry.Parse("M16.5,1 C20.5,8.5 28.5,11.5 25.5,22 C23,30.5 9,31 6,21.5 C4,15 10.5,10.5 10.5,6.5 L13.2,13.5 Q17.8,9 16.5,1 Z"),
            Fill = ThemePalette.Grad("#FF3B5C", "#9333EA", 90),
            RenderTransform = new ScaleTransform(scale, scale)
        };
        var innerGlow = new Path
        {
            Data = Geometry.Parse("M15.8,11.5 C19.5,16 22.5,20 19.5,25.5 C17.5,28.5 12,28.5 10.8,24.5 C9.8,21 13,18.5 15.8,11.5 Z"),
            Fill = ThemePalette.Grad("#FF8FA3", "#C084FC", 90),
            Opacity = 0.85,
            RenderTransform = new ScaleTransform(scale, scale)
        };
        var coreSpark = new Path
        {
            Data = Geometry.Parse("M16,17.5 C17.8,20.5 18.8,22.8 17,25.5 C15.8,27 13.5,26.8 13,24.8 C12.5,22.8 14.5,20.5 16,17.5 Z"),
            Fill = Brushes.White,
            Opacity = 0.92,
            RenderTransform = new ScaleTransform(scale, scale)
        };

        canvas.Children.Add(outerFlame);
        canvas.Children.Add(innerGlow);
        canvas.Children.Add(coreSpark);
        return canvas;
    }

    public static UIElement Create(string name, Brush strokeOrFill, double size = 16, bool filled = false)
    {
        string d = GetPathData(name);
        var path = new Path
        {
            Data = Geometry.Parse(d),
            Width = size,
            Height = size,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        if (filled)
        {
            path.Fill = strokeOrFill;
        }
        else
        {
            path.Stroke = strokeOrFill;
            path.StrokeThickness = 1.65;
            path.StrokeStartLineCap = PenLineCap.Round;
            path.StrokeEndLineCap = PenLineCap.Round;
            path.StrokeLineJoin = PenLineJoin.Round;
        }
        return path;
    }

    private static string GetPathData(string name)
    {
        switch (name)
        {
            case "dashboard":
                return "M3,3 H10 V10 H3 Z M14,3 H21 V10 H14 Z M3,14 H10 V21 H3 Z M14,14 H21 V21 H14 Z";
            case "rocket":
                return "M12,2 C16,4 19,8 19,13 L14,18 L10,14 L15,9 M10,14 L6,15 L5,19 L9,18 L10,14 M15,7 A1.5,1.5 0 1,0 15,7.01 M4,20 L7,17";
            case "ram":
                return "M3,7 H21 V16 H3 Z M6,16 V19 M10,16 V19 M14,16 V19 M18,16 V19 M7,10 H10 V13 H7 Z M14,10 H17 V13 H14 Z";
            case "disk":
                return "M4,6 C4,4.9 4.9,4 6,4 H18 C19.1,4 20,4.9 20,6 V18 C20,19.1 19.1,20 18,20 H6 C4.9,20 4,19.1 4,18 Z M4,14 H20 M16,17 H17.5";
            case "startup":
                return "M13,2 L4,14 H11 L10,22 L20,10 H13 L13,2 Z";
            case "gamepad":
                return "M6,8 H18 C20.2,8 22,9.8 22,12 L21,17 C20.7,18.7 19.2,19.5 17.8,18.8 L15,17 H9 L6.2,18.8 C4.8,19.5 3.3,18.7 3,17 L2,12 C2,9.8 3.8,8 6,8 Z M7,12 H10 M8.5,10.5 V13.5 M16,11.5 A0.6,0.6 0 1,0 16,11.51 M18,13.5 A0.6,0.6 0 1,0 18,13.51";
            case "settings":
                return "M12,8.5 A3.5,3.5 0 1,0 12,15.5 A3.5,3.5 0 1,0 12,8.5 M12,2 V4.5 M12,19.5 V22 M4.9,4.9 L6.7,6.7 M17.3,17.3 L19.1,19.1 M2,12 H4.5 M19.5,12 H22 M4.9,19.1 L6.7,17.3 M17.3,6.7 L19.1,4.9";
            case "sun":
                return "M12,7 A5,5 0 1,0 12,17 A5,5 0 1,0 12,7 M12,2 V4 M12,20 V22 M4.9,4.9 L6.3,6.3 M17.7,17.7 L19.1,19.1 M2,12 H4 M20,12 H22 M4.9,19.1 L6.3,17.7 M17.7,6.3 L19.1,4.9";
            case "moon":
                return "M20,14.5 A8,8 0 1,1 9.5,4 A6.5,6.5 0 0,0 20,14.5 Z";
            case "cpu":
                return "M6,6 H18 V18 H6 Z M9,9 H15 V15 H9 Z M9,2 V6 M15,2 V6 M9,18 V22 M15,18 V22 M2,9 H6 M2,15 H6 M18,9 H22 M18,15 H22";
            case "gpu":
                return "M3,7 H21 V16 H3 Z M3,11 H1 M3,14 H1 M8,11.5 A2.5,2.5 0 1,0 8,11.51 M15,11.5 A2.5,2.5 0 1,0 15,11.51 M6,16 V19 M18,16 V19";
            case "network":
                return "M2,9 C7,4.5 17,4.5 22,9 M5.5,12.5 C9,9.2 15,9.2 18.5,12.5 M9,16 C10.8,14.4 13.2,14.4 15,16 M12,19.5 A0.8,0.8 0 1,0 12,19.51";
            case "pulse":
                return "M2,12 H6 L9,4 L14,20 L17,12 H22";
            case "broom":
                return "M19,3 L13,9 M11,7 L17,13 L11,20 L4,17 L8,11 Z M7,15 L10,18";
            case "power":
                return "M12,3 V12 M7.5,5.5 A7,7 0 1,0 16.5,5.5";
            case "info":
                return "M12,2 A10,10 0 1,0 12,22 A10,10 0 1,0 12,2 M12,11 V16 M12,8 A0.6,0.6 0 1,0 12,8.01";
            case "check":
                return "M12,2 A10,10 0 1,0 12,22 A10,10 0 1,0 12,2 M8,12.5 L11,15.5 L16.5,9";
            case "sparkle":
                return "M12,2 L14.4,9.6 L22,12 L14.4,14.4 L12,22 L9.6,14.4 L2,12 L9.6,9.6 Z";
            case "flame":
                return "M12,2 C15,7 19,9.5 18,15.5 C17,20 13,22 9.5,20.5 C6,19 5,14.5 7.5,10.5 C8.5,9 9.5,7.5 9.5,5.5 C10.5,7.5 11.5,8.5 12,2 Z";
            case "silence":
                return "M11,5 L6,9 H2 V15 H6 L11,19 V5 Z M22,9 L16,15 M16,9 L22,15";
            case "history":
                return "M3,12 A9,9 0 1,0 6,5.3 L3,8 M3,3 V8 H8 M12,7 V12 L15,14";
            case "processes":
                return "M4,6 H20 M4,12 H20 M4,18 H14";
            case "lock":
                return "M6,10 H18 V20 H6 Z M9,10 V7 A3,3 0 0,1 15,7 V10";
            case "plus":
                return "M12,5 V19 M5,12 H19";
            case "terminal":
                return "M4,6 H20 C21.1,6 22,6.9 22,8 V18 C22,19.1 21.1,20 20,20 H4 C2.9,20 2,19.1 2,18 V8 C2,6.9 2.9,6 4,6 Z M7,10 L10.5,13 L7,16 M12.5,16 H17";
            case "wrench":
                return "M14.7,6.3 A4.5,4.5 0 0,0 8.5,12.5 L3.2,17.8 A1.7,1.7 0 0,0 5.6,20.2 L10.9,14.9 A4.5,4.5 0 0,0 17.1,8.7 L14.4,11.4 L12,9 L14.7,6.3 Z";
            case "search":
                return "M10.5,4 A6.5,6.5 0 1,0 10.5,17 A6.5,6.5 0 1,0 10.5,4 M15.5,15.5 L20,20";
            default:
                return "M12,4 A8,8 0 1,0 12,20 A8,8 0 1,0 12,4";
        }
    }
}
