using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

/// <summary>
/// Ultra-Zero-Overhead MSI Afterburner / RTSS-style Floating OSD Window v3 (Ignite Pro 9.5).
/// - Retains the WPF visual tree across ticks: mutates TextBlock.Text & Polyline.Points in place
///   (ZERO visual tree rebuilds, ZERO per-TextBlock DropShadowEffect shaders, frozen static brushes/font).
/// - Smart Z-order check: walks GW_HWNDPREV specifically checking if foreground HWND climbed above us
///   (eliminates constant 500ms SetWindowPos fighting DWM/Independent Flip!).
/// - WinEventHooks are uninstalled while hidden so idle footprint is strictly 0%.
/// </summary>
public class OverlayOsdWindow : Window
{
    private const int GWL_STYLE = -16;
    private const int GWL_EXSTYLE = -20;
    private const int WS_CAPTION = 0x00C00000;
    private const int WS_THICKFRAME = 0x00040000;
    private const int WS_EX_TOPMOST = 0x00000008;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;

    private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_FRAMECHANGED = 0x0020;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const uint GW_HWNDPREV = 3;

    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint EVENT_SYSTEM_MINIMIZEEND = 0x0017;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    private const uint WINEVENT_SKIPOWNPROCESS = 0x0002;

    private delegate void WinEventDelegate(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out DisplayMonitorHelper.RECT lpRect);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc, WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

    [DllImport("kernel32.dll")]
    private static extern ulong GetTickCount64();

    // Cached frozen rendering resources (zero allocations per 500ms tick!)
    private static readonly FontFamily MonoFont = new FontFamily("Consolas");
    private static readonly SolidColorBrush SparkGuideBrush = CreateFrozenBrush(Color.FromArgb(60, 255, 255, 255));
    private static readonly DropShadowEffect TransparentModeShadow = CreateFrozenShadow();
    private static readonly Dictionary<string, (Brush label, Brush valMain, Brush valAccent, Brush valGood, Brush graph)> ColorCache =
        new Dictionary<string, (Brush, Brush, Brush, Brush, Brush)>(StringComparer.OrdinalIgnoreCase)
        {
            ["afterburner"] = (ThemePalette.B("#FF8C00"), ThemePalette.B("#FFE066"), ThemePalette.B("#38BDF8"), ThemePalette.B("#4ADE80"), ThemePalette.B("#FF8C00")),
            ["ignite"]      = (ThemePalette.B("#FF3B5C"), ThemePalette.B("#F8FAFC"), ThemePalette.B("#C084FC"), ThemePalette.B("#4ADE80"), ThemePalette.B("#FF3B5C")),
            ["neongreen"]   = (ThemePalette.B("#22C55E"), ThemePalette.B("#DCFCE7"), ThemePalette.B("#86EFAC"), ThemePalette.B("#4ADE80"), ThemePalette.B("#22C55E")),
            ["cleanwhite"]  = (ThemePalette.B("#94A3B8"), ThemePalette.B("#FFFFFF"), ThemePalette.B("#E2E8F0"), ThemePalette.B("#FFFFFF"), ThemePalette.B("#E2E8F0"))
        };
    private static readonly Dictionary<int, (Brush bg, Brush border)> OpacityBrushCache = new Dictionary<int, (Brush, Brush)>();

    private static SolidColorBrush CreateFrozenBrush(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    private static DropShadowEffect CreateFrozenShadow()
    {
        var e = new DropShadowEffect { Color = Colors.Black, BlurRadius = 2.5, ShadowDepth = 1.0, Opacity = 0.90 };
        e.Freeze();
        return e;
    }

    private static (Brush bg, Brush border) GetCachedBackdropBrushes(int opacityPct)
    {
        int clamped = Math.Max(0, Math.Min(90, opacityPct));
        if (!OpacityBrushCache.TryGetValue(clamped, out var pair))
        {
            byte bgAlpha = (byte)Math.Round(clamped * 2.55);
            pair = (
                CreateFrozenBrush(Color.FromArgb(bgAlpha, 8, 11, 18)),
                CreateFrozenBrush(Color.FromArgb((byte)Math.Min(120, bgAlpha + 25), 255, 255, 255))
            );
            OpacityBrushCache[clamped] = pair;
        }
        return pair;
    }

    /// <summary>
    /// Retained visual tree controller: creates WPF nodes once per layout/config change,
    /// then updates TextBlock.Text & Polyline.Points in place on every 500ms tick!
    /// </summary>
    public sealed class RetainedOsdVisual
    {
        public Border Root { get; private set; }
        private string _structureKey = "";
        private readonly List<(TextBlock tagTb, TextBlock valTb)> _rowSlots = new List<(TextBlock, TextBlock)>();
        private Polyline _sparkLine;
        private PointCollection _sparkPts;

        public Border Update(OverlayOsdConfig cfg, TelemetrySnapshot snap, FpsMetricsSnapshot fps, bool dragMode)
        {
            cfg = cfg ?? OverlayOsdConfig.CreateDefault();
            var lines = BuildMetricLines(cfg, snap, fps);
            bool horizontal = string.Equals(cfg.LayoutMode, "Horizontal", StringComparison.OrdinalIgnoreCase);
            bool showGraph = !horizontal && cfg.VisibleMetrics != null && cfg.VisibleMetrics.Contains("frametime_graph");
            double fs = Math.Max(11, Math.Min(20, cfg.FontSize));

            // Structural fingerprint: rebuild visual tree ONLY if count/tags/style/font/opacity/drag changed
            var keySb = new StringBuilder(64);
            keySb.Append(cfg.LayoutMode).Append('|').Append(cfg.ColorPreset).Append('|')
                 .Append(cfg.FontSize).Append('|').Append(cfg.BgOpacityPercent).Append('|')
                 .Append(dragMode ? '1' : '0').Append('|').Append(showGraph ? '1' : '0').Append('|');
            for (int i = 0; i < lines.Count; i++)
                keySb.Append(lines[i].tag).Append(lines[i].colorSlot).Append(',');
            string newKey = keySb.ToString();

            if (Root == null || !string.Equals(_structureKey, newKey, StringComparison.Ordinal))
            {
                _structureKey = newKey;
                BuildTree(cfg, lines, horizontal, showGraph, fs, dragMode);
            }

            // Fast in-place text update (only touches DependencyProperty if text actually changed!)
            for (int i = 0; i < lines.Count && i < _rowSlots.Count; i++)
            {
                var tb = _rowSlots[i].valTb;
                string txt = lines[i].text;
                if (!string.Equals(tb.Text, txt, StringComparison.Ordinal))
                    tb.Text = txt;
            }

            if (showGraph && _sparkPts != null)
                UpdateSparklinePoints(_sparkPts, fps?.RecentFrameTimesMs, 210, 26);

            return Root;
        }

        private void BuildTree(OverlayOsdConfig cfg, List<(string tag, string text, int colorSlot)> lines, bool horizontal, bool showGraph, double fs, bool dragMode)
        {
            _rowSlots.Clear();
            _sparkLine = null;
            _sparkPts = null;

            var (cLabel, cVal, cAccent, cGood, cGraph) = ResolveColors(cfg.ColorPreset);
            var (bgBrush, borderBrush) = GetCachedBackdropBrushes(cfg.BgOpacityPercent);
            Brush BrushForSlot(int slot) => slot == 0 ? cGood : (slot == 2 ? cAccent : cVal);

            Panel container;
            if (horizontal)
            {
                var wp = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                for (int i = 0; i < lines.Count; i++)
                {
                    var item = lines[i];
                    var seg = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(i == 0 ? 0 : 12, 0, 0, 0) };
                    var tTag = new TextBlock { Text = item.tag + " ", Foreground = cLabel, FontFamily = MonoFont, FontSize = fs, FontWeight = FontWeights.Bold };
                    var tVal = new TextBlock { Text = item.text, Foreground = BrushForSlot(item.colorSlot), FontFamily = MonoFont, FontSize = fs, FontWeight = FontWeights.Bold };
                    seg.Children.Add(tTag);
                    seg.Children.Add(tVal);
                    wp.Children.Add(seg);
                    _rowSlots.Add((tTag, tVal));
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
                        FontFamily = MonoFont,
                        FontSize = Math.Max(10, fs - 2),
                        FontWeight = FontWeights.Bold,
                        Margin = new Thickness(0, 0, 0, 4)
                    });
                }

                double tagColW = Math.Max(36, fs * 3.1);
                for (int i = 0; i < lines.Count; i++)
                {
                    var item = lines[i];
                    var row = new Grid { Margin = new Thickness(0, 0.5, 0, 0.5) };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(tagColW) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    var tTag = new TextBlock { Text = item.tag, Foreground = cLabel, FontFamily = MonoFont, FontSize = fs, FontWeight = FontWeights.Bold };
                    var tVal = new TextBlock { Text = item.text, Foreground = BrushForSlot(item.colorSlot), FontFamily = MonoFont, FontSize = fs, FontWeight = FontWeights.Bold };
                    Grid.SetColumn(tVal, 1);
                    row.Children.Add(tTag);
                    row.Children.Add(tVal);
                    sp.Children.Add(row);
                    _rowSlots.Add((tTag, tVal));
                }

                if (showGraph)
                {
                    var canvas = new Canvas { Width = 210, Height = 26, ClipToBounds = true, Margin = new Thickness(0, 5, 0, 1) };
                    canvas.Children.Add(new Line { X1 = 0, Y1 = 25, X2 = 210, Y2 = 25, Stroke = SparkGuideBrush, StrokeThickness = 1 });
                    _sparkPts = new PointCollection(48);
                    _sparkLine = new Polyline { Points = _sparkPts, Stroke = cGraph, StrokeThickness = 1.6, StrokeLineJoin = PenLineJoin.Round };
                    canvas.Children.Add(_sparkLine);
                    sp.Children.Add(canvas);
                }
                container = sp;
            }

            // ZERO per-TextBlock DropShadowEffect shaders! Only apply 1 frozen shadow on container when fully transparent (BgOpacity == 0)
            if (cfg.BgOpacityPercent <= 5)
                container.Effect = TransparentModeShadow;

            Root = new Border
            {
                Background = bgBrush,
                BorderBrush = dragMode ? cLabel : borderBrush,
                BorderThickness = new Thickness(dragMode ? 1.5 : 0.8),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 6, 10, 6),
                MinWidth = horizontal ? 0 : 230,
                Child = container
            };
        }
    }

    private OverlayOsdConfig _cfg;
    private bool _dragMode;
    private bool _stylesApplied;
    private bool _lastAppliedClickThrough;
    private readonly Border _host;
    private readonly RetainedOsdVisual _retained = new RetainedOsdVisual();

    private IntPtr _fgHook = IntPtr.Zero;
    private IntPtr _minHook = IntPtr.Zero;
    private WinEventDelegate _hookDelegate;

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
                    var hwnd = new WindowInteropHelper(this).Handle;
                    if (hwnd != IntPtr.Zero && GetWindowRect(hwnd, out var rc))
                    {
                        _cfg.PositionPreset = "Custom";
                        _cfg.CustomLeft = rc.Left;
                        _cfg.CustomTop = rc.Top;
                    }
                    else
                    {
                        _cfg.PositionPreset = "Custom";
                        _cfg.CustomLeft = Left;
                        _cfg.CustomTop = Top;
                    }
                    OverlayOsdConfig.Save(_cfg);
                    OnPositionDragged?.Invoke(_cfg.CustomLeft, _cfg.CustomTop);
                }
                catch { }
            }
        };

        SourceInitialized += (s, e) =>
        {
            ApplyExtendedStyles(force: true);
            StartHooks();
        };
        Loaded += (s, e) => ApplyPositionAndAssertTopmost(forceTopmost: true, preResolvedMon: null);
        Closed += (s, e) => StopHooks();
    }

    public void StartHooks()
    {
        try
        {
            if (_fgHook != IntPtr.Zero) return;
            _hookDelegate = OnSystemWinEvent;
            _fgHook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _hookDelegate, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
            _minHook = SetWinEventHook(EVENT_SYSTEM_MINIMIZEEND, EVENT_SYSTEM_MINIMIZEEND, IntPtr.Zero, _hookDelegate, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
        }
        catch { }
    }

    public void StopHooks()
    {
        try { if (_fgHook != IntPtr.Zero) { UnhookWinEvent(_fgHook); _fgHook = IntPtr.Zero; } } catch { }
        try { if (_minHook != IntPtr.Zero) { UnhookWinEvent(_minHook); _minHook = IntPtr.Zero; } } catch { }
    }

    private void OnSystemWinEvent(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
    {
        if (!IsVisible) return;
        try
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (IsVisible) ApplyPositionAndAssertTopmost(forceTopmost: true, preResolvedMon: null);
            }));
        }
        catch { }
    }

    public void SetDragMode(bool dragMode)
    {
        _dragMode = dragMode;
        ApplyExtendedStyles(force: true);
        ApplyPositionAndAssertTopmost(forceTopmost: true, preResolvedMon: null);
    }

    public void UpdateConfigAndRender(OverlayOsdConfig cfg, TelemetrySnapshot snap, FpsMetricsSnapshot fps)
    {
        _cfg = cfg ?? _cfg;
        var root = _retained.Update(_cfg, snap, fps, _dragMode);
        if (!ReferenceEquals(_host.Child, root))
            _host.Child = root;
        ApplyExtendedStyles(force: false);
        ApplyPositionAndAssertTopmost(forceTopmost: false, preResolvedMon: fps?.ResolvedMonitor);
    }

    public void EnsureTopmostNow()
    {
        if (!IsVisible) return;
        ApplyPositionAndAssertTopmost(forceTopmost: true, preResolvedMon: null);
    }

    private void ApplyExtendedStyles(bool force)
    {
        try
        {
            bool wantClickThrough = _cfg.ClickThrough && !_dragMode;
            if (!force && _stylesApplied && wantClickThrough == _lastAppliedClickThrough)
                return;

            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;

            int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
            ex |= WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            if (wantClickThrough) ex |= WS_EX_TRANSPARENT;
            else ex &= ~WS_EX_TRANSPARENT;

            SetWindowLong(hwnd, GWL_EXSTYLE, ex);
            SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_FRAMECHANGED | SWP_SHOWWINDOW);

            _stylesApplied = true;
            _lastAppliedClickThrough = wantClickThrough;
        }
        catch { }
    }

    private static bool IsWindowAboveUs(IntPtr ourHwnd, IntPtr targetHwnd)
    {
        if (targetHwnd == IntPtr.Zero || targetHwnd == ourHwnd) return false;
        IntPtr cur = GetWindow(ourHwnd, GW_HWNDPREV);
        int steps = 0;
        while (cur != IntPtr.Zero && steps++ < 16)
        {
            if (cur == targetHwnd) return true;
            cur = GetWindow(cur, GW_HWNDPREV);
        }
        return false;
    }

    public void ApplyPositionAndAssertTopmost(bool forceTopmost, DisplayMonitorInfo preResolvedMon = null)
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;

            int physW = 280, physH = 150;
            bool haveCur = GetWindowRect(hwnd, out var cur);
            if (haveCur && cur.Width > 20 && cur.Height > 20)
            {
                physW = cur.Width;
                physH = cur.Height;
            }

            IntPtr fg = GetForegroundWindow();
            var mon = preResolvedMon ?? DisplayMonitorHelper.ResolveTargetMonitor(_cfg.TargetMonitor, fg);
            const int pad = 16;

            int x, y;
            switch ((_cfg.PositionPreset ?? "TopLeft").ToLowerInvariant())
            {
                case "topright":
                    x = Math.Max(mon.Left, mon.Right - physW - pad);
                    y = mon.Top + pad;
                    break;
                case "bottomleft":
                    x = mon.Left + pad;
                    y = Math.Max(mon.Top, mon.Bottom - physH - pad);
                    break;
                case "bottomright":
                    x = Math.Max(mon.Left, mon.Right - physW - pad);
                    y = Math.Max(mon.Top, mon.Bottom - physH - pad);
                    break;
                case "custom":
                    x = (int)Math.Round(_cfg.CustomLeft);
                    y = (int)Math.Round(_cfg.CustomTop);
                    break;
                default:
                    x = mon.Left + pad;
                    y = mon.Top + pad;
                    break;
            }

            // Smart Z-order check: only re-assert HWND_TOPMOST if we actually lost WS_EX_TOPMOST
            // OR if the foreground game window itself climbed ABOVE our overlay (no blind 500ms SetWindowPos spam!)
            bool lostTopZ = forceTopmost
                || (GetWindowLong(hwnd, GWL_EXSTYLE) & WS_EX_TOPMOST) == 0
                || IsWindowAboveUs(hwnd, fg);

            bool moved = !haveCur || Math.Abs(cur.Left - x) > 3 || Math.Abs(cur.Top - y) > 3;

            if (lostTopZ || moved)
            {
                uint flags = SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW;
                if (!moved) flags |= SWP_NOMOVE;
                SetWindowPos(hwnd, HWND_TOPMOST, x, y, 0, 0, flags);
            }
        }
        catch { }
    }

    public static (bool ok, string message) ForceForegroundGameBorderless()
    {
        try
        {
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero) return (false, "Nenhuma janela ativa encontrada.");

            GetWindowThreadProcessId(fg, out uint pid);
            if (pid == 0 || pid == (uint)Process.GetCurrentProcess().Id)
                return (false, "Abra ou clique na janela do jogo primeiro e pressione Alt + F11.");

            string pname = TelemetryEngine.QueryProcessShortNameFast(pid);
            if (string.Equals(pname, "explorer", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pname, "dwm", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pname, "SearchHost", StringComparison.OrdinalIgnoreCase))
                return (false, "Clique dentro do jogo (não na Área de Trabalho) e pressione Alt + F11.");

            var mon = DisplayMonitorHelper.GetMonitorForWindow(fg);
            int style = GetWindowLong(fg, GWL_STYLE);
            style &= ~(WS_CAPTION | WS_THICKFRAME);
            SetWindowLong(fg, GWL_STYLE, style);
            SetWindowPos(fg, IntPtr.Zero, mon.Left, mon.Top, mon.Width, mon.Height, SWP_FRAMECHANGED | SWP_SHOWWINDOW);
            return (true, $"'{pname}' ajustado para Janela Sem Bordas ({mon.Width}×{mon.Height} @ {mon.RefreshHz} Hz).");
        }
        catch (Exception ex)
        {
            return (false, "Não foi possível alterar o estilo da janela: " + ex.Message);
        }
    }

    private static (Brush label, Brush valMain, Brush valAccent, Brush valGood, Brush graph) ResolveColors(string preset)
    {
        if (!string.IsNullOrEmpty(preset) && ColorCache.TryGetValue(preset, out var cached))
            return cached;
        return ColorCache["afterburner"];
    }

    private static List<(string tag, string text, int colorSlot)> BuildMetricLines(OverlayOsdConfig cfg, TelemetrySnapshot snap, FpsMetricsSnapshot fps)
    {
        cfg = cfg ?? OverlayOsdConfig.CreateDefault();
        snap = snap ?? new TelemetrySnapshot();
        fps = fps ?? new FpsMetricsSnapshot();

        bool Has(string id) => cfg.VisibleMetrics != null && cfg.VisibleMetrics.Contains(id);
        var lines = new List<(string tag, string text, int colorSlot)>(8);

        var fpsParts = new List<string>(3);
        if (Has("fps"))
            fpsParts.Add(fps.Fps > 0.5 ? $"{fps.Fps:0} FPS" : "0 FPS");
        if (Has("frametime") && fps.FrameTimeMs > 0.05)
            fpsParts.Add($"{fps.FrameTimeMs:0.0} ms");
        if (Has("fps_1low") && fps.OnePercentLowFps > 0.5)
            fpsParts.Add($"1%L {fps.OnePercentLowFps:0}");
        if (fpsParts.Count > 0)
        {
            string tag = fps.IsForegroundGameActive ? "D3D" : "FPS";
            lines.Add((tag, string.Join("  ", fpsParts), 0));
        }

        var gpuParts = new List<string>(4);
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
            lines.Add(("GPU", string.Join("  ", gpuParts), 1));

        var cpuParts = new List<string>(4);
        if (Has("cpu_usage"))
            cpuParts.Add(double.IsNaN(snap.CpuUsagePercent) ? "—%" : $"{snap.CpuUsagePercent:0}%");
        if (Has("cpu_clock"))
            cpuParts.Add(double.IsNaN(snap.CpuLiveClockMhz) || snap.CpuLiveClockMhz <= 0 ? "— GHz" : $"{snap.CpuLiveClockMhz / 1000.0:0.00} GHz");
        if (Has("cpu_cores"))
            cpuParts.Add($"{Math.Max(1, snap.PhysicalCores)}C/{Math.Max(1, snap.LogicalProcessors)}T");
        if (Has("cpu_model"))
            cpuParts.Add(ShortenHardwareName(snap.CpuName, 20));
        if (cpuParts.Count > 0)
            lines.Add(("CPU", string.Join("  ", cpuParts), 2));

        if (Has("ram_usage"))
        {
            string ramTxt = (!double.IsNaN(snap.RamUsedGb) && !double.IsNaN(snap.RamTotalGb) && snap.RamTotalGb > 0)
                ? $"{snap.RamUsedGb:0.0}/{snap.RamTotalGb:0.0}GB ({snap.RamUsagePercent:0}%)"
                : "— GB";
            lines.Add(("RAM", ramTxt, 1));
        }
        if (Has("ram_detail"))
        {
            string tot = double.IsNaN(snap.RamTotalGb) ? "—" : $"{snap.RamTotalGb:0}GB";
            string free = double.IsNaN(snap.RamAvailableGb) ? "—" : $"{snap.RamAvailableGb:0.0}GB";
            string sb = double.IsNaN(snap.RamStandbyGb) ? "—" : $"{snap.RamStandbyGb:0.0}GB";
            lines.Add(("MEM", $"Tot {tot} • Liv {free} • Stb {sb}", 1));
        }

        var netParts = new List<string>(2);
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
            netParts.Add($"D:{dn:0.0} U:{up:0.0} Mbps");
        }
        if (netParts.Count > 0)
            lines.Add(("NET", string.Join("  ", netParts), 2));

        if (Has("disk_free"))
            lines.Add(("SSD", $"{snap.SystemDriveFreeGb:0}/{snap.SystemDriveTotalGb:0} GB livre", 1));

        var sysParts = new List<string>(2);
        if (Has("clock_uptime"))
            sysParts.Add($"{DateTime.Now:HH:mm:ss} • Up {Rules.FormatTaskManagerUptime(TimeSpan.FromMilliseconds(GetTickCount64()))}");
        if (Has("timer_islc"))
        {
            // Lightweight ntdll query (zero PDH PerformanceCounter reads!)
            double curMs = IslcTimerEngine.QueryTimerResolution().currentMs;
            sysParts.Add($"Timer {curMs:0.00}ms");
        }
        if (sysParts.Count > 0)
            lines.Add(("SYS", string.Join("  ", sysParts), 0));

        if (lines.Count == 0 && !Has("frametime_graph"))
            lines.Add(("OSD", "Selecione métricas na tabela do Overlay", 1));

        return lines;
    }

    public static string BuildRtssFormattedText(OverlayOsdConfig cfg, TelemetrySnapshot snap, FpsMetricsSnapshot fps)
    {
        var lines = BuildMetricLines(cfg, snap, fps);
        var sb = new StringBuilder(256);
        sb.Append("<C0=FF8C00><C1=4ADE80><C2=FFE066><C3=38BDF8>");
        bool horiz = string.Equals(cfg?.LayoutMode, "Horizontal", StringComparison.OrdinalIgnoreCase);
        for (int i = 0; i < lines.Count; i++)
        {
            var ln = lines[i];
            string cVal = ln.colorSlot == 0 ? "<C1>" : (ln.colorSlot == 2 ? "<C3>" : "<C2>");
            string cleanTxt = (ln.text ?? "").Replace("°", "C").Replace("•", "|").Replace("—", "-");
            if (i > 0) sb.Append(horiz ? "   " : "\n");
            sb.Append($"<C0>{ln.tag,-4}{cVal}{cleanTxt}");
        }
        return sb.ToString();
    }

    public static UIElement BuildOsdVisual(OverlayOsdConfig cfg, TelemetrySnapshot snap, FpsMetricsSnapshot fps, bool dragMode = false)
    {
        return new RetainedOsdVisual().Update(cfg, snap, fps, dragMode);
    }

    private static void UpdateSparklinePoints(PointCollection pts, List<double> samples, double width, double height)
    {
        pts.Clear();
        if (samples == null || samples.Count < 2)
        {
            pts.Add(new Point(0, height * 0.65));
            pts.Add(new Point(width, height * 0.65));
            return;
        }
        double maxVal = 20.0;
        for (int i = 0; i < samples.Count; i++)
            if (samples[i] > maxVal) maxVal = samples[i];
        double scaleMax = maxVal * 1.15;
        int n = samples.Count;
        double denom = Math.Max(1, n - 1);
        for (int i = 0; i < n; i++)
        {
            double x = i / denom * width;
            double ratio = Math.Min(1.0, Math.Max(0.0, samples[i] / scaleMax));
            double y = height - 2 - (ratio * (height - 5));
            pts.Add(new Point(x, y));
        }
    }

    private static string ShortenHardwareName(string name, int maxLen)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";
        string s = name
            .Replace("AMD ", "")
            .Replace("NVIDIA ", "")
            .Replace("GeForce ", "")
            .Replace("Radeon ", "")
            .Replace("Intel(R) ", "")
            .Replace("Core(TM) ", "")
            .Replace("Six-Core Processor", "")
            .Replace("8-Core Processor", "")
            .Replace("12-Core Processor", "")
            .Replace("Processor", "")
            .Trim();
        while (s.Contains("  ")) s = s.Replace("  ", " ");
        return s.Length > maxLen ? s.Substring(0, maxLen).Trim() : s;
    }
}
