using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

/// <summary>
/// Crisp 24x24 Lucide-style vector iconography rendered inside a fixed 24x24 Canvas + Viewbox
/// so stroke thickness (1.85px) remains optically uniform across every icon in the UI.
/// </summary>
public static class VectorIcons
{
    private static readonly System.Collections.Generic.Dictionary<string, Geometry> _geomCache =
        new System.Collections.Generic.Dictionary<string, Geometry>(StringComparer.OrdinalIgnoreCase);

    private static readonly Geometry LogoG1 = ParseFrozen("M16.5,1 C20.5,8.5 28.5,11.5 25.5,22 C23,30.5 9,31 6,21.5 C4,15 10.5,10.5 10.5,6.5 L13.2,13.5 Q17.8,9 16.5,1 Z");
    private static readonly Geometry LogoG2 = ParseFrozen("M15.8,11.5 C19.5,16 22.5,20 19.5,25.5 C17.5,28.5 12,28.5 10.8,24.5 C9.8,21 13,18.5 15.8,11.5 Z");
    private static readonly Geometry LogoG3 = ParseFrozen("M16,17.5 C17.8,20.5 18.8,22.8 17,25.5 C15.8,27 13.5,26.8 13,24.8 C12.5,22.8 14.5,20.5 16,17.5 Z");
    private static readonly Brush LogoB1 = ThemePalette.Grad("#FF3B5C", "#9333EA", 90);
    private static readonly Brush LogoB2 = ThemePalette.Grad("#FF8FA3", "#C084FC", 90);

    private static Geometry ParseFrozen(string data)
    {
        var g = Geometry.Parse(data);
        if (g.CanFreeze) g.Freeze();
        return g;
    }

    private static Geometry GetCachedGeometry(string name)
    {
        string key = name ?? "";
        if (!_geomCache.TryGetValue(key, out var g))
        {
            g = ParseFrozen(GetLucidePath(key));
            _geomCache[key] = g;
        }
        return g;
    }

    public static UIElement CreateLogo(double size = 28)
    {
        var canvas = new Canvas { Width = 32, Height = 32 };
        canvas.Children.Add(new Path { Data = LogoG1, Fill = LogoB1 });
        canvas.Children.Add(new Path { Data = LogoG2, Fill = LogoB2, Opacity = 0.88 });
        canvas.Children.Add(new Path { Data = LogoG3, Fill = Brushes.White, Opacity = 0.94 });

        return new Viewbox
        {
            Width = size,
            Height = size,
            Stretch = Stretch.Uniform,
            Child = canvas
        };
    }

    public static UIElement Create(string name, Brush strokeOrFill, double size = 16, bool filled = false)
    {
        var canvas = new Canvas { Width = 24, Height = 24 };
        var path = new Path
        {
            Data = GetCachedGeometry(name)
        };

        if (filled)
        {
            path.Fill = strokeOrFill;
        }
        else
        {
            path.Stroke = strokeOrFill;
            path.StrokeThickness = 1.9;
            path.StrokeStartLineCap = PenLineCap.Round;
            path.StrokeEndLineCap = PenLineCap.Round;
            path.StrokeLineJoin = PenLineJoin.Round;
        }
        canvas.Children.Add(path);

        return new Viewbox
        {
            Width = size,
            Height = size,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = canvas
        };
    }

    // Authentic 24x24 Lucide Icons (MIT License) geometry paths
    private static string GetLucidePath(string name)
    {
        switch (name)
        {
            // Lucide: layout-dashboard
            case "dashboard":
                return "M3,4 C3,3.45 3.45,3 4,3 H9 C9.55,3 10,3.45 10,4 V11 C10,11.55 9.55,12 9,12 H4 C3.45,12 3,11.55 3,11 Z " +
                       "M14,4 C14,3.45 14.45,3 15,3 H20 C20.55,3 21,3.45 21,4 V7 C21,7.55 20.55,8 20,8 H15 C14.45,8 14,7.55 14,7 Z " +
                       "M14,13 C14,12.45 14.45,12 15,12 H20 C20.55,12 21,12.45 21,13 V20 C21,20.55 20.55,21 20,21 H15 C14.45,21 14,20.55 14,20 Z " +
                       "M3,17 C3,16.45 3.45,16 4,16 H9 C9.55,16 10,16.45 10,17 V20 C10,20.55 9.55,21 9,21 H4 C3.45,21 3,20.55 3,20 Z";

            // Lucide: gamepad-2
            case "gamepad":
                return "M6,11 H10 M8,9 V13 M15,12 H15.01 M18,10 H18.01 " +
                       "M17.32,5 H6.68 A4,4 0 0,0 2.7,8.6 L2,16.6 A2,2 0 0,0 5.4,18.2 L8,16 H16 L18.6,18.2 A2,2 0 0,0 22,16.6 L21.3,8.6 A4,4 0 0,0 17.32,5 Z";

            // Lucide: radio (Modo Live / Stream broadcast signal waves)
            case "broadcast":
            case "live":
                return "M4.9,19.1 C1,15.2 1,8.8 4.9,4.9 M7.8,16.2 C5.5,13.9 5.5,10.1 7.8,7.8 " +
                       "M16.2,7.8 C18.5,10.1 18.5,13.9 16.2,16.2 M19.1,4.9 C23,8.8 23,15.2 19.1,19.1 " +
                       "M12,10 A2,2 0 1,0 12,14 A2,2 0 1,0 12,10 Z";

            // Lucide: zap
            case "startup":
            case "zap":
                return "M4,14 A1,1 0 0,1 3.22,12.38 L13.12,2.18 A0.5,0.5 0 0,1 13.98,2.65 L12.06,8.67 A1,1 0 0,0 13,10 H20 A1,1 0 0,1 20.78,11.62 L10.88,21.82 A0.5,0.5 0 0,1 10.02,21.35 L11.94,15.33 A1,1 0 0,0 11,14 Z";

            // Lucide: memory-stick
            case "ram":
                return "M6,19 V16 M10,19 V16 M14,19 V16 M18,19 V16 M8,11 V9 M16,11 V9 M12,11 V9 " +
                       "M2,15 H22 M2,7 A2,2 0 0,1 4,5 H20 A2,2 0 0,1 22,7 V15 A1,1 0 0,1 21,16 H3 A1,1 0 0,1 2,15 Z";

            // Lucide: hard-drive
            case "disk":
                return "M22,12 H2 M5.45,5.11 L2,12 V18 A2,2 0 0,0 4,20 H20 A2,2 0 0,0 22,18 V12 L18.55,5.11 A2,2 0 0,0 16.76,4 H7.24 A2,2 0 0,0 5.45,5.11 Z " +
                       "M6,16 H6.01 M10,16 H10.01";

            // Lucide: cpu (microchip for Drivers & CPU)
            case "cpu":
                return "M4,6 A2,2 0 0,1 6,4 H18 A2,2 0 0,1 20,6 V18 A2,2 0 0,1 18,20 H6 A2,2 0 0,1 4,18 Z " +
                       "M9,9 H15 V15 H9 Z M15,2 V4 M15,20 V22 M2,15 H4 M2,9 H4 M20,15 H22 M20,9 H22 M9,2 V4 M9,20 V22";

            // Lucide: circuit-board / microchip-driver
            case "driver":
                return "M3,5 A2,2 0 0,1 5,3 H19 A2,2 0 0,1 21,5 V19 A2,2 0 0,1 19,21 H5 A2,2 0 0,1 3,19 Z " +
                       "M11,9 H11.01 M11,9 A2,2 0 1,0 11,9.01 M15,15 A2,2 0 1,0 15,15.01 " +
                       "M11,3 V7 M3,15 H7 L11,11 M15,17 V21 M21,9 H17 L13,13";

            // Lucide: sparkles (Debloat & Clean sweep)
            case "debloat":
            case "sparkle":
                return "M9.937,15.5 A2,2 0 0,0 8.5,14.063 L2.365,12.48 A0.5,0.5 0 0,1 2.365,11.52 L8.5,9.937 A2,2 0 0,0 9.937,8.5 L11.52,2.365 A0.5,0.5 0 0,1 12.48,2.365 L14.063,8.5 A2,2 0 0,0 15.5,9.937 L21.635,11.52 A0.5,0.5 0 0,1 21.635,12.48 L15.5,14.063 A2,2 0 0,0 14.063,15.5 L12.48,21.635 A0.5,0.5 0 0,1 11.52,21.635 Z " +
                       "M20,3 V7 M22,5 H18 M4,17 V19 M5,18 H3";

            // Lucide: package (Desinstalar Apps)
            case "apps":
                return "M11,21.73 A2,2 0 0,0 13,21.73 L20,17.73 A2,2 0 0,0 21,16 V8 A2,2 0 0,0 20,6.27 L13,2.27 A2,2 0 0,0 11,2.27 L4,6.27 A2,2 0 0,0 3,8 V16 A2,2 0 0,0 4,17.73 Z " +
                       "M12,22 V12 M3.29,7 L12,12 L20.71,7 M7.5,4.27 L16.5,9.42";

            // Lucide: activity (Processos / Pulse)
            case "processes":
            case "pulse":
                return "M22,12 H18 L15,21 L9,3 L6,12 H2";

            // Lucide: sliders-horizontal (Serviços)
            case "services":
                return "M21,4 H14 M10,4 H3 M21,12 H12 M8,12 H3 M21,20 H16 M12,20 H3 M14,2 V6 M8,10 V14 M16,18 V22";

            // Lucide: rocket (Inicialização)
            case "rocket":
                return "M4.5,16.5 C3,17.76 2.5,21.5 2.5,21.5 C2.5,21.5 6.24,21 7.5,19.5 C8.21,18.66 8.2,17.37 7.41,16.59 C6.63,15.8 5.34,15.79 4.5,16.5 Z " +
                       "M12,15 L9,12 C10.4,9.2 12.6,6.8 15.5,5.1 C17.5,3.9 19.6,3.2 21.5,3 C21.3,4.9 20.6,7 19.4,9 C17.7,11.9 15.3,14.1 12,15 Z " +
                       "M9,12 H4 S4.55,8.97 6,8 C7.62,6.92 10.5,8 10.5,8 M12,15 V20 S15.03,19.45 16,18 C17.08,16.38 16,13.5 16,13.5";

            // Lucide: wrench (Reparo do Windows)
            case "wrench":
                return "M14.7,6.3 A1,1 0 0,0 14.7,7.7 L16.3,9.3 A1,1 0 0,0 17.7,9.3 L21.47,5.53 A6,6 0 0,1 13.53,13.47 L6.62,20.38 A2.12,2.12 0 0,1 3.62,17.38 L10.53,10.47 A6,6 0 0,1 18.47,2.53 Z";

            // Lucide: terminal (Scripts)
            case "terminal":
                return "M4,5 A2,2 0 0,1 6,3 H18 A2,2 0 0,1 20,5 V19 A2,2 0 0,1 18,21 H6 A2,2 0 0,1 4,19 Z M8,10 L11,13 L8,16 M13,16 H17";

            // Lucide: history
            case "history":
                return "M3,12 A9,9 0 1,0 12,3 A9.75,9.75 0 0,0 5.26,5.74 L3,8 M3,3 V8 H8 M12,7 V12 L16,14";

            // Lucide: settings (authentic precision cog!)
            case "settings":
                return "M12.22,2 H11.78 A2,2 0 0,0 9.8,3.68 L9.62,4.77 A2,2 0 0,1 8.6,6.18 L7.6,6.76 A2,2 0 0,1 5.9,6.73 L4.9,6.32 A2,2 0 0,0 2.5,7.17 L2.28,7.55 A2,2 0 0,0 2.75,10.02 L3.59,10.7 A2,2 0 0,1 3.59,13.3 L2.75,13.98 A2,2 0 0,0 2.28,16.45 L2.5,16.83 A2,2 0 0,0 4.9,17.68 L5.9,17.27 A2,2 0 0,1 7.6,17.24 L8.6,17.82 A2,2 0 0,1 9.62,19.23 L9.8,20.32 A2,2 0 0,0 11.78,22 H12.22 A2,2 0 0,0 14.2,20.32 L14.38,19.23 A2,2 0 0,1 15.4,17.82 L16.4,17.24 A2,2 0 0,1 18.1,17.27 L19.1,17.68 A2,2 0 0,0 21.5,16.83 L21.72,16.45 A2,2 0 0,0 21.25,13.98 L20.41,13.3 A2,2 0 0,1 20.41,10.7 L21.25,10.02 A2,2 0 0,0 21.72,7.55 L21.5,7.17 A2,2 0 0,0 19.1,6.32 L18.1,6.73 A2,2 0 0,1 16.4,6.76 L15.4,6.18 A2,2 0 0,1 14.38,4.77 L14.2,3.68 A2,2 0 0,0 12.22,2 Z " +
                       "M12,9 A3,3 0 1,0 12,15 A3,3 0 1,0 12,9 Z";

            // Lucide: sun
            case "sun":
                return "M12,8 A4,4 0 1,0 12,16 A4,4 0 1,0 12,8 Z M12,2 V4 M12,20 V22 M4.93,4.93 L6.34,6.34 M17.66,17.66 L19.07,19.07 M2,12 H4 M20,12 H22 M6.34,17.66 L4.93,19.07 M19.07,4.93 L17.66,6.34";

            // Lucide: moon
            case "moon":
                return "M12,3 A6,6 0 0,0 21,12 A9,9 0 1,1 12,3 Z";

            // Lucide: monitor (GPU)
            case "gpu":
                return "M2,5 A2,2 0 0,1 4,3 H20 A2,2 0 0,1 22,5 V15 A2,2 0 0,1 20,17 H4 A2,2 0 0,1 2,15 Z M8,21 H16 M12,17 V21";

            // Lucide: wifi (Network)
            case "network":
                return "M12,20 H12.01 M2,8.82 A15,15 0 0,1 22,8.82 M5,12.86 A10,10 0 0,1 19,12.86 M8.5,16.43 A5,5 0 0,1 15.5,16.43";

            // Lucide: eraser / clean broom
            case "broom":
                return "M7,21 H21 M2.9,14.5 L12.5,4.9 A2.4,2.4 0 0,1 15.9,4.9 L19.1,8.1 A2.4,2.4 0 0,1 19.1,11.5 L11.6,19 H6.8 L2.9,15.1 A0.4,0.4 0 0,1 2.9,14.5 Z M9.5,7.9 L16.1,14.5";

            // Lucide: power
            case "power":
                return "M12,2 V12 M18.4,6.6 A9,9 0 1,1 5.6,6.6";

            // Lucide: info
            case "info":
                return "M12,2 A10,10 0 1,0 12,22 A10,10 0 1,0 12,2 Z M12,16 V12 M12,8 H12.01";

            // Lucide: check-circle-2
            case "check":
                return "M12,2 A10,10 0 1,0 12,22 A10,10 0 1,0 12,2 Z M9,12 L11,14 L15,10";

            // Lucide: alert-triangle
            case "warning":
                return "M10.29,3.86 L1.82,18 A2,2 0 0,0 3.53,21 H20.47 A2,2 0 0,0 22.18,18 L13.71,3.86 A2,2 0 0,0 10.29,3.86 Z M12,9 V13 M12,17 H12.01";

            // Lucide: x-circle
            case "error":
                return "M12,2 A10,10 0 1,0 12,22 A10,10 0 1,0 12,2 Z M15,9 L9,15 M9,9 L15,15";

            // Lucide: help-circle
            case "question":
                return "M12,2 A10,10 0 1,0 12,22 A10,10 0 1,0 12,2 Z M9.09,9 A3,3 0 0,1 14.92,10 C14.92,12 12,12.5 12,14 M12,17.5 H12.01";

            // Lucide: flame
            case "flame":
                return "M8.5,14.5 A2.5,2.5 0 0,0 11,12 C11,10.62 10.5,10 10,9 C8.93,7.93 9.75,5.5 11.5,3 C14,5.5 19,8.5 19,14 A7,7 0 1,1 5,14 C5,11.8 6,10 7,9 C7,10.5 7.5,12 8.5,14.5 Z";

            // Lucide: volume-x
            case "silence":
                return "M11,5 L6,9 H2 V15 H6 L11,19 Z M22,9 L16,15 M16,9 L22,15";

            // Lucide: lock
            case "lock":
                return "M3,13 A2,2 0 0,1 5,11 H19 A2,2 0 0,1 21,13 V20 A2,2 0 0,1 19,22 H5 A2,2 0 0,1 3,20 Z M7,11 V7 A5,5 0 0,1 17,7 V11";

            // Lucide: plus
            case "plus":
                return "M5,12 H19 M12,5 V19";

            // Lucide: refresh-cw
            case "refresh":
                return "M3,12 A9,9 0 0,1 18.36,5.64 L21,8 M21,3 V8 H16 M21,12 A9,9 0 0,1 5.64,18.36 L3,16 M3,21 V16 H8";

            // Lucide: download
            case "download":
                return "M21,15 V19 A2,2 0 0,1 19,21 H5 A2,2 0 0,1 3,19 V15 M7,10 L12,15 L17,10 M12,15 V3";

            // Lucide: trash-2
            case "trash":
                return "M3,6 H21 M19,6 V20 A2,2 0 0,1 17,22 H7 A2,2 0 0,1 5,20 V6 M8,6 V4 A2,2 0 0,1 10,2 H14 A2,2 0 0,1 16,4 V6 M10,11 V17 M14,11 V17";

            // Lucide: play
            case "play":
                return "M6,4 L20,12 L6,20 Z";

            // Lucide: square
            case "stop":
                return "M5,5 H19 V19 H5 Z";

            // Lucide: folder-open
            case "folder":
                return "M4,20 H20 A2,2 0 0,0 22,18 V8 A2,2 0 0,0 20,6 H12.07 A2,2 0 0,1 10.38,5.07 L9.57,3.93 A2,2 0 0,0 7.88,3 H4 A2,2 0 0,0 2,5 V18 A2,2 0 0,0 4,20 Z";

            // Lucide: save
            case "save":
                return "M15.2,3 A2,2 0 0,1 16.6,3.6 L20.4,7.4 A2,2 0 0,1 21,8.8 V19 A2,2 0 0,1 19,21 H5 A2,2 0 0,1 3,19 V5 A2,2 0 0,1 5,3 Z M17,21 V14 A1,1 0 0,0 16,13 H8 A1,1 0 0,0 7,14 V21 M7,3 V7 A1,1 0 0,0 8,8 H15";

            // Lucide: copy
            case "copy":
                return "M8,10 A2,2 0 0,1 10,8 H19 A2,2 0 0,1 21,10 V19 A2,2 0 0,1 19,21 H10 A2,2 0 0,1 8,19 Z M4,16 C2.9,16 2,15.1 2,14 V4 C2,2.9 2.9,2 4,2 H14 C15.1,2 16,2.9 16,4";

            // Lucide: shield-check
            case "shield":
                return "M20,13 C20,18 16.5,20.5 12.34,21.95 A1,1 0 0,1 11.66,21.95 C7.5,20.5 4,18 4,13 V6 A1,1 0 0,1 5,5 C7,5 9.5,3.8 11.24,2.28 A1.17,1.17 0 0,1 12.76,2.28 C14.5,3.8 17,5 19,5 A1,1 0 0,1 20,6 Z M9,12 L11,14 L15,10";

            // Lucide: book-open
            case "book":
                return "M12,7 V21 M3,18 A1,1 0 0,1 2,17 V4 A1,1 0 0,1 3,3 H8 A4,4 0 0,1 12,7 A4,4 0 0,1 16,3 H21 A1,1 0 0,1 22,4 V17 A1,1 0 0,1 21,18 H15 A3,3 0 0,0 12,21 A3,3 0 0,0 9,18 Z";

            // Lucide: archive
            case "backup":
                return "M2,4 A1,1 0 0,1 3,3 H21 A1,1 0 0,1 22,4 V7 A1,1 0 0,1 21,8 H3 A1,1 0 0,1 2,7 Z M4,8 V19 A2,2 0 0,0 6,21 H18 A2,2 0 0,0 20,19 V8 M10,12 H14";

            // Lucide: external-link
            case "external":
                return "M15,3 H21 V9 M10,14 L21,3 M18,13 V19 A2,2 0 0,1 16,21 H5 A2,2 0 0,1 3,19 V8 A2,2 0 0,1 5,6 H11";

            // Lucide: file-text
            case "doc":
                return "M15,2 H6 A2,2 0 0,0 4,4 V20 A2,2 0 0,0 6,22 H18 A2,2 0 0,0 20,20 V7 Z M14,2 V6 A2,2 0 0,0 16,8 H20 M10,9 H8 M16,13 H8 M16,17 H8";

            // Lucide: search
            case "search":
                return "M11,3 A8,8 0 1,0 11,19 A8,8 0 1,0 11,3 Z M21,21 L16.65,16.65";

            // Lucide: clock (Relógio ao vivo na barra superior)
            case "clock":
                return "M12,2 A10,10 0 1,0 12,22 A10,10 0 1,0 12,2 Z M12,6 V12 L16,14";

            // Lucide: timer (Tempo de atividade / Uptime do computador)
            case "timer":
                return "M10,2 H14 M12,14 L15,11 M12,6 A8,8 0 1,0 12,22 A8,8 0 1,0 12,6 Z";

            default:
                return "M12,2 A10,10 0 1,0 12,22 A10,10 0 1,0 12,2 Z";
        }
    }
}
