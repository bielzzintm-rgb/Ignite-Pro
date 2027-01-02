using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

/// <summary>
/// MSI Afterburner / RTSS-style Transparent Topmost Click-Through Floating OSD Window.
/// - Zero DLL injection (100% Riot Vanguard / EAC / BattlEye safe).
/// - Uses WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT so clicks pass straight through to games
///   and the overlay NEVER steals keyboard focus or appears in Alt+Tab.
/// - Supports Vertical (Afterburner table) and Horizontal (compact bar) layouts, 4 color palettes,
///   adjustable font size & opacity, corner presets, and free drag mode.
/// </summary>
public class OverlayOsdWindow : Window
{
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("kernel32.dll")]
    private static extern ulong GetTickCount64();

    private OverlayOsdConfig _cfg;
    private bool _dragMode;
    private readonly Border _host;

    public Action<double, double> OnPositionDragged;

    public OverlayOsdWindow(OverlayOsdConfig cfg)
    {
        _cfg = cfg ?? OverlayOsdConfig.CreateDefault();
        Title = "Ignite Pro OSD";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;

        _host = new Border { Padding = new Thickness(0) };
        Content = _host;

        MouseLeftButtonDown += (s, e) =>
        {
            if (_dragMode && e.ButtonState == MouseButtonState.Pressed)
            {
                try
                {
                    DragMove();
                    _cfg.PositionPreset = "Custom";
                    _cfg.CustomLeft = Left;
                    _cfg.CustomTop = Top;
                    OverlayOsdConfig.Save(_cfg);
                    OnPositionDragged?.Invoke(Left, Top);
                }
                catch { }
            }
        };

        SourceInitialized += (s, e) => ApplyExtendedStyles();
        Loaded += (s, e) => ApplyPosition();
    }

    public void SetDragMode(bool dragMode)
    {
        _dragMode = dragMode;
        ApplyExtendedStyles();
    }

    public void UpdateConfigAndRender(OverlayOsdConfig cfg, TelemetrySnapshot snap, FpsMetricsSnapshot fps)
    {
        _cfg = cfg ?? _cfg;
        _host.Child = BuildOsdVisual(_cfg, snap, fps, _dragMode);
        ApplyExtendedStyles();
        ApplyPosition();
    }

    private void ApplyExtendedStyles()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
            ex |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            if (_cfg.ClickThrough && !_dragMode) ex |= WS_EX_TRANSPARENT;
            else ex &= ~WS_EX_TRANSPARENT;
            SetWindowLong(hwnd, GWL_EXSTYLE, ex);
        }
        catch { }
    }

    public void ApplyPosition()
    {
        try
        {
            var wa = SystemParameters.WorkArea;
            double w = ActualWidth > 10 ? ActualWidth : 260;
            double h = ActualHeight > 10 ? ActualHeight : 140;
            const double pad = 14;

            switch ((_cfg.PositionPreset ?? "TopLeft").ToLowerInvariant())
            {
                case "topright":
                    Left = Math.Max(wa.Left, wa.Right - w - pad);
                    Top = wa.Top + pad;
                    break;
                case "bottomleft":
                    Left = wa.Left + pad;
                    Top = Math.Max(wa.Top, wa.Bottom - h - pad);
                    break;
                case "bottomright":
                    Left = Math.Max(wa.Left, wa.Right - w - pad);
                    Top = Math.Max(wa.Top, wa.Bottom - h - pad);
                    break;
                case "custom":
                    Left = Math.Max(wa.Left, Math.Min(wa.Right - 60, _cfg.CustomLeft));
                    Top = Math.Max(wa.Top, Math.Min(wa.Bottom - 40, _cfg.CustomTop));
                    break;
                default: // TopLeft
                    Left = wa.Left + pad;
                    Top = wa.Top + pad;
                    break;
            }
        }
        catch { }
    }

    private static (Brush label, Brush valMain, Brush valAccent, Brush valGood, Brush graph) ResolveColors(string preset)
    {
        switch ((preset ?? "Afterburner").ToLowerInvariant())
        {
            case "ignite":
                return (ThemePalette.B("#FF3B5C"), ThemePalette.B("#F8FAFC"), ThemePalette.B("#C084FC"), ThemePalette.B("#4ADE80"), ThemePalette.B("#FF3B5C"));
            case "neongreen":
                return (ThemePalette.B("#22C55E"), ThemePalette.B("#DCFCE7"), ThemePalette.B("#86EFAC"), ThemePalette.B("#4ADE80"), ThemePalette.B("#22C55E"));
            case "cleanwhite":
                return (ThemePalette.B("#94A3B8"), ThemePalette.B("#FFFFFF"), ThemePalette.B("#E2E8F0"), ThemePalette.B("#FFFFFF"), ThemePalette.B("#E2E8F0"));
            default: // Classic MSI Afterburner / RTSS Orange + Cyan/Yellow/Lime
                return (ThemePalette.B("#FF8C00"), ThemePalette.B("#FFE066"), ThemePalette.B("#38BDF8"), ThemePalette.B("#4ADE80"), ThemePalette.B("#FF8C00"));
        }
    }

    public static UIElement BuildOsdVisual(OverlayOsdConfig cfg, TelemetrySnapshot snap, FpsMetricsSnapshot fps, bool dragMode = false)
    {
        cfg = cfg ?? OverlayOsdConfig.CreateDefault();
        snap = snap ?? new TelemetrySnapshot();
        fps = fps ?? new FpsMetricsSnapshot();

        var (cLabel, cVal, cAccent, cGood, cGraph) = ResolveColors(cfg.ColorPreset);
        byte bgAlpha = (byte)Math.Round(Math.Max(0, Math.Min(90, cfg.BgOpacityPercent)) * 2.55);
        var bgBrush = new SolidColorBrush(Color.FromArgb(bgAlpha, 8, 11, 18));
        bgBrush.Freeze();

        var shadow = new DropShadowEffect { Color = Colors.Black, BlurRadius = 3, ShadowDepth = 1.2, Opacity = 0.92 };
        double fs = Math.Max(11, Math.Min(20, cfg.FontSize));
        var mono = new FontFamily("Consolas");

        bool Has(string id) => cfg.VisibleMetrics != null && cfg.VisibleMetrics.Contains(id);
        var lines = new List<(string tag, string text, Brush valBrush)>();

        // 1. FPS / FrameTime / 1% Low (D3D/ETW line)
        var fpsParts = new List<string>();
        if (Has("fps"))
            fpsParts.Add(fps.Fps > 0.5 ? $"{fps.Fps:0} FPS" : $"{fps.MonitorRefreshHz:0} Hz");
        if (Has("frametime") && fps.FrameTimeMs > 0.05)
            fpsParts.Add($"{fps.FrameTimeMs:0.0} ms");
        if (Has("fps_1low") && fps.OnePercentLowFps > 0.5)
            fpsParts.Add($"1%L {fps.OnePercentLowFps:0}");
        if (fpsParts.Count > 0)
        {
            string tag = fps.UsingEtw ? "D3D" : "FPS";
            lines.Add((tag, string.Join("  ", fpsParts), cGood));
        }

        // 2. GPU line
        var gpuParts = new List<string>();
        if (Has("gpu_usage"))
            gpuParts.Add(double.IsNaN(snap.GpuUsagePercent) ? "—%" : $"{snap.GpuUsagePercent:0}%");
        if (Has("gpu_temp"))
            gpuParts.Add(double.IsNaN(snap.GpuTempCelsius) ? "—°C" : $"{snap.GpuTempCelsius:0}°C");
        if (Has("gpu_vram"))
        {
            if (!double.IsNaN(snap.GpuVramUsedGb) && !double.IsNaN(snap.GpuVramTotalGb) && snap.GpuVramTotalGb > 0)
                gpuParts.Add($"{snap.GpuVramUsedGb:0.0}/{snap.GpuVramTotalGb:0.0}GB");
            else
                gpuParts.Add("VRAM —");
        }
        if (Has("gpu_power"))
        {
            string pw = double.IsNaN(snap.GpuPowerWatts) ? "" : $"{snap.GpuPowerWatts:0}W";
            string shortGpu = ShortenHardwareName(snap.GpuName, 18);
            gpuParts.Add(string.IsNullOrEmpty(pw) ? shortGpu : $"{pw} {shortGpu}");
        }
        if (gpuParts.Count > 0)
            lines.Add(("GPU", string.Join("  ", gpuParts), cVal));

        // 3. CPU line
        var cpuParts = new List<string>();
        if (Has("cpu_usage"))
            cpuParts.Add(double.IsNaN(snap.CpuUsagePercent) ? "—%" : $"{snap.CpuUsagePercent:0}%");
        if (Has("cpu_clock"))
            cpuParts.Add(double.IsNaN(snap.CpuLiveClockMhz) || snap.CpuLiveClockMhz <= 0 ? "— GHz" : $"{snap.CpuLiveClockMhz / 1000.0:0.00} GHz");
        if (Has("cpu_cores"))
            cpuParts.Add($"{Math.Max(1, snap.PhysicalCores)}C/{Math.Max(1, snap.LogicalProcessors)}T");
        if (Has("cpu_model"))
            cpuParts.Add(ShortenHardwareName(snap.CpuName, 20));
        if (cpuParts.Count > 0)
            lines.Add(("CPU", string.Join("  ", cpuParts), cAccent));

        // 4. RAM line (split detail onto MEM row so vertical OSD stays compact)
        if (Has("ram_usage"))
        {
            string ramTxt = (!double.IsNaN(snap.RamUsedGb) && !double.IsNaN(snap.RamTotalGb) && snap.RamTotalGb > 0)
                ? $"{snap.RamUsedGb:0.0}/{snap.RamTotalGb:0.0}GB ({snap.RamUsagePercent:0}%)"
                : "— GB";
            lines.Add(("RAM", ramTxt, cVal));
        }
        if (Has("ram_detail"))
        {
            string tot = double.IsNaN(snap.RamTotalGb) ? "—" : $"{snap.RamTotalGb:0}GB";
            string free = double.IsNaN(snap.RamAvailableGb) ? "—" : $"{snap.RamAvailableGb:0.0}GB";
            string sb = double.IsNaN(snap.RamStandbyGb) ? "—" : $"{snap.RamStandbyGb:0.0}GB";
            lines.Add(("MEM", $"Tot {tot} • Liv {free} • Stb {sb}", cVal));
        }

        // 5. Network line
        var netParts = new List<string>();
        if (Has("net_ping"))
        {
            string p = double.IsNaN(snap.PingMs) ? "—" : $"{snap.PingMs:0}ms";
            string j = double.IsNaN(snap.JitterMs) ? "0" : $"{snap.JitterMs:0}";
            netParts.Add($"{p} (Jit {j}ms)");
        }
        if (Has("net_speed"))
        {
            double dn = double.IsNaN(snap.NetDownloadMbps) ? 0 : snap.NetDownloadMbps;
            double up = double.IsNaN(snap.NetUploadMbps) ? 0 : snap.NetUploadMbps;
            netParts.Add($"↓{dn:0.0} ↑{up:0.0} Mbps");
        }
        if (netParts.Count > 0)
            lines.Add(("NET", string.Join("  ", netParts), cAccent));

        // 6. Disk line
        if (Has("disk_free"))
            lines.Add(("SSD", $"{snap.SystemDriveFreeGb:0}/{snap.SystemDriveTotalGb:0} GB livre", cVal));

        // 7. System Clock / Uptime & ISLC Timer
        var sysParts = new List<string>();
        if (Has("clock_uptime"))
            sysParts.Add($"{DateTime.Now:HH:mm:ss} • Up {Rules.FormatTaskManagerUptime(TimeSpan.FromMilliseconds(GetTickCount64()))}");
        if (Has("timer_islc"))
        {
            var islc = IslcTimerEngine.GetStatus();
            sysParts.Add($"Timer {islc.CurrentTimerMs:0.00}ms");
        }
        if (sysParts.Count > 0)
            lines.Add(("SYS", string.Join("  ", sysParts), cGood));

        if (lines.Count == 0 && !Has("frametime_graph"))
            lines.Add(("OSD", "Selecione métricas na tabela do Overlay", cVal));

        bool horizontal = string.Equals(cfg.LayoutMode, "Horizontal", StringComparison.OrdinalIgnoreCase);
        Panel container;

        if (horizontal)
        {
            var wp = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            for (int i = 0; i < lines.Count; i++)
            {
                var item = lines[i];
                var seg = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(i == 0 ? 0 : 12, 0, 0, 0) };
                seg.Children.Add(new TextBlock { Text = item.tag + " ", Foreground = cLabel, FontFamily = mono, FontSize = fs, FontWeight = FontWeights.Bold, Effect = shadow });
                seg.Children.Add(new TextBlock { Text = item.text, Foreground = item.valBrush, FontFamily = mono, FontSize = fs, FontWeight = FontWeights.Bold, Effect = shadow });
                wp.Children.Add(seg);
            }
            container = wp;
        }
        else
        {
            var sp = new StackPanel();
            if (dragMode)
            {
                sp.Children.Add(new TextBlock
                {
                    Text = "✥ ARRASTE PARA POSICIONAR • ALT+F10",
                    Foreground = cLabel,
                    FontFamily = mono,
                    FontSize = Math.Max(9.5, fs - 3),
                    FontWeight = FontWeights.Bold,
                    Margin = new Thickness(0, 0, 0, 4)
                });
            }

            foreach (var item in lines)
            {
                var row = new Grid { Margin = new Thickness(0, 1, 0, 1) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Round(fs * 3.1)) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var lbl = new TextBlock { Text = item.tag, Foreground = cLabel, FontFamily = mono, FontSize = fs, FontWeight = FontWeights.Bold, Effect = shadow };
                var val = new TextBlock { Text = item.text, Foreground = item.valBrush, FontFamily = mono, FontSize = fs, FontWeight = FontWeights.Bold, Effect = shadow };
                Grid.SetColumn(val, 1);
                row.Children.Add(lbl);
                row.Children.Add(val);
                sp.Children.Add(row);
            }

            if (Has("frametime_graph"))
            {
                sp.Children.Add(BuildMiniFrametimeGraph(fps.RecentFrameTimesMs, cGraph, Math.Max(180, fs * 16)));
            }
            container = sp;
        }

        return new Border
        {
            Background = bgBrush,
            BorderBrush = dragMode ? cLabel : (bgAlpha > 15 ? new SolidColorBrush(Color.FromArgb(75, 255, 255, 255)) : Brushes.Transparent),
            BorderThickness = new Thickness(dragMode ? 1.5 : (bgAlpha > 15 ? 1 : 0)),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(10, 7, 11, 7),
            Cursor = dragMode ? Cursors.SizeAll : Cursors.Arrow,
            Child = container
        };
    }

    private static UIElement BuildMiniFrametimeGraph(IList<double> samples, Brush stroke, double width)
    {
        double h = 24;
        var canvas = new Canvas { Width = width, Height = h, Margin = new Thickness(0, 4, 0, 1), ClipToBounds = true };
        var pts = new PointCollection();
        var data = (samples != null && samples.Count >= 2) ? samples : new List<double> { 5.5, 5.6, 5.5, 5.8, 5.5, 5.6, 5.5, 5.5, 5.7, 5.5 };
        double maxMs = Math.Max(20.0, data.Max() * 1.25);
        int n = data.Count;
        for (int i = 0; i < n; i++)
        {
            double x = (double)i / (n - 1) * width;
            double norm = Math.Max(0.05, Math.Min(1.0, data[i] / maxMs));
            double y = h - (norm * (h - 3)) - 1.5;
            pts.Add(new Point(x, y));
        }

        canvas.Children.Add(new Line { X1 = 0, Y1 = h - 1, X2 = width, Y2 = h - 1, Stroke = new SolidColorBrush(Color.FromArgb(45, 255, 255, 255)), StrokeThickness = 1 });
        canvas.Children.Add(new Polyline { Points = pts, Stroke = stroke, StrokeThickness = 1.6, StrokeLineJoin = PenLineJoin.Round });
        return canvas;
    }

    private static string ShortenHardwareName(string raw, int maxLen)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "—";
        string s = raw.Replace("AMD ", "").Replace("Radeon ", "RX ").Replace("RX RX ", "RX ")
                      .Replace("NVIDIA GeForce ", "").Replace("Intel(R) Core(TM) ", "")
                      .Replace("Six-Core Processor", "").Replace("Eight-Core Processor", "")
                      .Replace("Processor", "").Trim();
        return s.Length > maxLen ? s.Substring(0, maxLen).Trim() : s;
    }
}
