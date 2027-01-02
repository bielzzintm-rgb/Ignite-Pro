using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

public partial class MainWindow
{
    // =========================================================================
    // MEDIDOR DE INTERNET NATIVO (ESTILO SPEEDTEST — CLOUDFLARE EDGE)
    // =========================================================================
    private SpeedtestResult _lastSpeedtest;
    private bool _speedtestRunning;
    private CancellationTokenSource _speedtestCts;

    private void BuildSpeedtestPage()
    {
        var actionBtn = _speedtestRunning
            ? MakeSecondaryButton("Cancelar Teste", () => _speedtestCts?.Cancel(), 38, 13, iconKey: "stop", variant: "danger")
            : MakePrimaryButton("play", _lastSpeedtest != null ? "Testar Novamente" : "Iniciar Speedtest", () => _ = RunSpeedtestFlowAsync(), capsule: true, height: 38, fontSize: 13);

        _body.Children.Add(MakePageHeader(
            "Ignite Pro / Monitoramento / Speedtest (Rede)",
            "Medidor de Internet (Speedtest)",
            "Medição multi-conexão real de Download, Upload, Ping, Jitter, Perda de Pacotes e Bufferbloat (sob carga) via servidor Edge mais próximo — 100% sob demanda.",
            actionBtn));

        // Main Hero: Animated Large Speedometer Dial + Live Phase + Real-Time Curve
        var heroSplit = MakeResponsiveSplitGrid(50, 50);

        // Left: Large Speedtest Gauge
        var gaugeSp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var phaseBadge = MakeBadge(_speedtestRunning ? "Testando…" : (_lastSpeedtest != null ? $"Concluído • {_lastSpeedtest.EdgeServer}" : "Pronto para medir"), accentStyle: _speedtestRunning || _lastSpeedtest != null);
        phaseBadge.HorizontalAlignment = HorizontalAlignment.Center;
        phaseBadge.Margin = new Thickness(0, 0, 0, 8);
        gaugeSp.Children.Add(phaseBadge);

        var (dialEl, updDial) = CreateLargeSpeedtestDial(_pal);
        gaugeSp.Children.Add(dialEl);

        var progressTrack = new ProgressBar
        {
            Height = 6,
            Minimum = 0,
            Maximum = 100,
            Value = _lastSpeedtest != null ? 100 : 0,
            Foreground = _pal.PrimaryGrad,
            Background = _pal.TrackBg,
            BorderThickness = new Thickness(0),
            Margin = new Thickness(12, 10, 12, 6)
        };
        gaugeSp.Children.Add(progressTrack);

        var statusTxt = new TextBlock
        {
            Text = _lastSpeedtest != null
                ? $"Último teste às {_lastSpeedtest.CompletedAt:HH:mm:ss} • Servidor: {_lastSpeedtest.EdgeServer}"
                : "Clique em \"Iniciar Speedtest\" para medir sua conexão real (nenhum dado pessoal é enviado).",
            Foreground = _pal.TextMuted,
            FontSize = 11,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        gaugeSp.Children.Add(statusTxt);

        var bigGoBtn = MakePrimaryButton(
            _speedtestRunning ? "stop" : "play",
            _speedtestRunning ? "Cancelar" : "INICIAR TESTE",
            () => { if (_speedtestRunning) _speedtestCts?.Cancel(); else _ = RunSpeedtestFlowAsync(); },
            capsule: true, height: 40, fontSize: 13.5);
        bigGoBtn.HorizontalAlignment = HorizontalAlignment.Center;
        bigGoBtn.Margin = new Thickness(0, 10, 0, 0);
        gaugeSp.Children.Add(bigGoBtn);

        var leftCard = MakeCard(gaugeSp, new Thickness(16, 14, 16, 14));
        leftCard.BorderBrush = _speedtestRunning ? _pal.Accent : _pal.Border;
        PlaceInResponsiveSplit(heroSplit, leftCard, 0);

        // Right: 6 Live Metric Tiles + Throughput Sparkline + Valorant Verdict
        var rightSp = new StackPanel();
        var kpiGrid = new System.Windows.Controls.Primitives.UniformGrid { Columns = IsCompactViewport ? 2 : 3 };

        TextBlock dlVal, ulVal, pingVal, jitVal, lossVal, bloatVal;
        kpiGrid.Children.Add(MakeSpeedKpiBox("DOWNLOAD", _lastSpeedtest != null ? $"{_lastSpeedtest.DownloadMbps:F1} Mbps" : "—", "#22C55E", out dlVal));
        kpiGrid.Children.Add(MakeSpeedKpiBox("UPLOAD", _lastSpeedtest != null ? $"{_lastSpeedtest.UploadMbps:F1} Mbps" : "—", "#8B5CF6", out ulVal));
        kpiGrid.Children.Add(MakeSpeedKpiBox("PING (IDLE)", _lastSpeedtest != null ? $"{_lastSpeedtest.IdlePingMs:F0} ms" : "—", "#38BDF8", out pingVal));
        kpiGrid.Children.Add(MakeSpeedKpiBox("JITTER", _lastSpeedtest != null ? $"{_lastSpeedtest.JitterMs:F1} ms" : "—", "#F59E0B", out jitVal));
        kpiGrid.Children.Add(MakeSpeedKpiBox("PERDA", _lastSpeedtest != null ? $"{_lastSpeedtest.PacketLossPercent:F1}%" : "—", "#F43F5E", out lossVal));
        kpiGrid.Children.Add(MakeSpeedKpiBox("BUFFERBLOAT", _lastSpeedtest != null ? $"Nota {_lastSpeedtest.BufferbloatGrade}" : "—", "#EC4899", out bloatVal));
        rightSp.Children.Add(kpiGrid);

        var (curveEl, updCurve) = Gauges.CreateSparkline(_pal, _pal.AccentColor, 64, true);
        var curveWrap = new Border
        {
            Background = _pal.SubSurfaceBg,
            BorderBrush = _pal.Border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(6, 6, 6, 4),
            Margin = new Thickness(3, 8, 3, 8),
            Child = curveEl
        };
        rightSp.Children.Add(curveWrap);

        var verdictTxt = new TextBlock
        {
            Text = _lastSpeedtest != null
                ? _lastSpeedtest.GamingVerdict
                : "O teste também mede Bufferbloat (ping sob carga de download/upload) para diagnosticar oscilações de ping no Valorant e CS2.",
            Foreground = _pal.TextSecondary,
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap
        };
        var verdictCard = new Border
        {
            Background = _pal.GuideBg,
            BorderBrush = _pal.GuideBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(3, 0, 3, 0),
            Child = verdictTxt
        };
        rightSp.Children.Add(verdictCard);

        var rightCard = MakeCard(rightSp, new Thickness(13, 12, 13, 12));
        PlaceInResponsiveSplit(heroSplit, rightCard, 1);
        _body.Children.Add(heroSplit);

        // Quick Network Actions Bar
        var netTools = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        var bDnsCf = MakeSecondaryButton("Aplicar DNS Cloudflare (1.1.1.1)", () =>
        {
            if (string.IsNullOrEmpty(_snap?.ActiveAdapterName)) { Notify("Nenhum adaptador de rede ativo detectado."); return; }
            if (AskConfirm($"Aplicar DNS Cloudflare (1.1.1.1 / 1.0.0.1) em '{_snap.ActiveAdapterName}'?"))
                RunSingleTask("DNS Cloudflare", () => Engine.Change("dns:" + _snap.ActiveAdapterName, "cloudflare", "DNS Cloudflare (" + _snap.ActiveAdapterName + ")"));
        }, 32, 11.5, iconKey: "network", variant: "accent");
        bDnsCf.Margin = new Thickness(0, 0, 8, 6);
        netTools.Children.Add(bDnsCf);

        var bFlush = MakeSecondaryButton("Limpar Cache DNS (flushdns)", async () =>
        {
            try
            {
                await Task.Run(() => Engine.Cmd("ipconfig.exe", "/flushdns"));
                NotifySuccess("Cache DNS limpo com sucesso (ipconfig /flushdns).", "Ignite Pro • Rede");
            }
            catch (Exception ex) { NotifyError("Erro ao limpar DNS: " + ex.Message); }
        }, 32, 11.5, iconKey: "refresh");
        bFlush.Margin = new Thickness(0, 0, 8, 6);
        netTools.Children.Add(bFlush);

        var bAntiStutter = MakeSecondaryButton("Ir para Anti-Stutter & TCP Nagle →", () => { _gamingSubTab = 1; Navigate(AppPage.GamingMode); }, 32, 11.5, iconKey: "gamepad");
        bAntiStutter.Margin = new Thickness(0, 0, 0, 6);
        netTools.Children.Add(bAntiStutter);
        _body.Children.Add(netTools);

        // Smooth 60fps interpolated gauge animation (glides smoothly like Speedtest.net with zero twitch!)
        double displayMbps = 0;
        double targetMbps = 0;
        string displayPhase = "PRONTO";
        var smoothTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(22) };
        double lastRenderedMbps = -1;
        string lastRenderedPhase = "";
        smoothTimer.Tick += (s, e) =>
        {
            double diff = targetMbps - displayMbps;
            if (Math.Abs(diff) < 0.05) displayMbps = targetMbps;
            else displayMbps += diff * 0.22;
            if (Math.Abs(displayMbps - lastRenderedMbps) < 0.02 && displayPhase == lastRenderedPhase) return;
            lastRenderedMbps = displayMbps;
            lastRenderedPhase = displayPhase;
            updDial(displayMbps, displayPhase);
        };

        // Populate initial gauge/curve if we have a previous result
        if (_lastSpeedtest != null)
        {
            displayMbps = targetMbps = _lastSpeedtest.DownloadMbps;
            displayPhase = "DOWNLOAD";
            updDial(_lastSpeedtest.DownloadMbps, "DOWNLOAD");
            if (_lastSpeedtest.DownloadCurve.Count >= 2)
                updCurve(_lastSpeedtest.DownloadCurve, Math.Max(50, _lastSpeedtest.DownloadCurve.Max() * 1.15));
        }

        if (_speedtestRunning) smoothTimer.Start();
        gaugeSp.Unloaded += (s, e) => smoothTimer.Stop();

        string lastPhase = "";
        // Bind live updater delegates so RunSpeedtestFlowAsync updates in-place without redrawing!
        _speedtestLiveHandler = p =>
        {
            if (phaseBadge.Child is TextBlock pb) pb.Text = string.IsNullOrEmpty(p.EdgeServer) ? p.Phase : $"{p.Phase} • {p.EdgeServer}";
            progressTrack.Value = Math.Max(0, Math.Min(100, p.ProgressPercent));
            statusTxt.Text = p.StatusNote;

            if (p.Phase != lastPhase)
            {
                if (p.Phase == "Download" || p.Phase == "Upload") _liveSpeedCurve.Clear();
                lastPhase = p.Phase;
            }
            targetMbps = double.IsNaN(p.LiveMbps) ? 0 : Math.Max(0, p.LiveMbps);
            displayPhase = p.Phase.ToUpperInvariant();
            if (!smoothTimer.IsEnabled) updDial(targetMbps, displayPhase);

            if (!double.IsNaN(p.PingMs)) pingVal.Text = $"{p.PingMs:F0} ms";
            if (!double.IsNaN(p.JitterMs)) jitVal.Text = $"{p.JitterMs:F1} ms";
            if (!double.IsNaN(p.PacketLossPercent)) lossVal.Text = $"{p.PacketLossPercent:F1}%";
            if (!double.IsNaN(p.DownloadMbps)) dlVal.Text = $"{p.DownloadMbps:F1} Mbps";
            if (!double.IsNaN(p.UploadMbps)) ulVal.Text = $"{p.UploadMbps:F1} Mbps";

            if ((p.Phase == "Download" || p.Phase == "Upload") && p.LiveMbps > 0.1)
            {
                _liveSpeedCurve.Add(p.LiveMbps);
                if (_liveSpeedCurve.Count > 55) _liveSpeedCurve.RemoveAt(0);
                if (_liveSpeedCurve.Count >= 2)
                    updCurve(_liveSpeedCurve, Math.Max(25, _liveSpeedCurve.Max() * 1.18));
            }
            if (!double.IsNaN(p.LoadedDownloadPingMs) || !double.IsNaN(p.LoadedUploadPingMs))
            {
                double worst = Math.Max(double.IsNaN(p.LoadedDownloadPingMs) ? 0 : p.LoadedDownloadPingMs,
                                        double.IsNaN(p.LoadedUploadPingMs) ? 0 : p.LoadedUploadPingMs);
                if (worst > 0 && !double.IsNaN(p.PingMs))
                    bloatVal.Text = $"Nota {SpeedtestEngine.ComputeBufferbloatGrade(p.PingMs, worst)} (+{Math.Max(0, worst - p.PingMs):0}ms)";
            }
        };
    }

    private Action<SpeedtestProgress> _speedtestLiveHandler;
    private readonly List<double> _liveSpeedCurve = new List<double>();

    private async Task RunSpeedtestFlowAsync()
    {
        if (_speedtestRunning) return;
        _speedtestRunning = true;
        _liveSpeedCurve.Clear();
        _speedtestCts = new CancellationTokenSource();
        BuildShellAndDraw(preserveScroll: true);

        var prog = new Progress<SpeedtestProgress>(p => _speedtestLiveHandler?.Invoke(p));
        var res = await SpeedtestEngine.RunAsync(prog, _speedtestCts.Token);

        _speedtestRunning = false;
        _speedtestCts?.Dispose();
        _speedtestCts = null;

        if (res.Success)
            _lastSpeedtest = res;
        else if (!res.Cancelled && !string.IsNullOrEmpty(res.ErrorMessage))
            NotifyWarning(res.ErrorMessage, "Ignite Pro • Speedtest");

        BuildShellAndDraw(preserveScroll: true);
    }

    private Border MakeSpeedKpiBox(string label, string value, string accentHex, out TextBlock valTb)
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = label, Foreground = _pal.TextMuted, FontSize = 9.5, FontWeight = FontWeights.Bold });
        valTb = new TextBlock
        {
            Text = value,
            Foreground = ThemePalette.B(accentHex),
            FontSize = 15,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 3, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        sp.Children.Add(valTb);
        return new Border
        {
            Background = _pal.SubSurfaceBg,
            BorderBrush = _pal.Border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(3),
            Child = sp
        };
    }

    private static (UIElement root, Action<double, string> update) CreateLargeSpeedtestDial(ThemePalette pal)
    {
        double w = 230, h = 152;
        var canvas = new Canvas { Width = w, Height = h, HorizontalAlignment = HorizontalAlignment.Center };
        double cx = w / 2.0, cy = 114, r = 84;

        PointCollection Arc(double startDeg, double sweepDeg)
        {
            var pts = new PointCollection();
            if (Math.Abs(sweepDeg) < 0.5) return pts;
            for (int i = 0; i <= 72; i++)
            {
                double rad = (startDeg + sweepDeg * i / 72.0) * Math.PI / 180.0;
                pts.Add(new Point(cx + r * Math.Cos(rad), cy + r * Math.Sin(rad)));
            }
            return pts;
        }

        var bgArc = new Polyline
        {
            Stroke = pal.TrackBg,
            StrokeThickness = 12,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Points = Arc(160, 220)
        };
        var fgArc = new Polyline
        {
            Stroke = pal.PrimaryGrad,
            StrokeThickness = 12,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 0, Color = pal.GlowColor, Opacity = 0.55 }
        };
        canvas.Children.Add(bgArc);
        canvas.Children.Add(fgArc);

        // Speed scale labels (0, 50, 200, 500, 1000)
        var valTxt = new TextBlock
        {
            Text = "0.0",
            Foreground = pal.TextPrimary,
            FontSize = 34,
            FontWeight = FontWeights.Bold,
            Width = w,
            TextAlignment = TextAlignment.Center
        };
        Canvas.SetTop(valTxt, 66);

        var unitTxt = new TextBlock
        {
            Text = "Mbps • PRONTO",
            Foreground = pal.Accent,
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Width = w,
            TextAlignment = TextAlignment.Center
        };
        Canvas.SetTop(unitTxt, 112);

        canvas.Children.Add(valTxt);
        canvas.Children.Add(unitTxt);

        Action<double, string> upd = (mbps, phase) =>
        {
            double v = double.IsNaN(mbps) || mbps < 0 ? 0 : mbps;
            valTxt.Text = v >= 100 ? v.ToString("0") : v.ToString("0.0");
            unitTxt.Text = $"Mbps • {phase}";
            // Non-linear speedometer scale so both 30 Mbps and 1000 Mbps look crisp!
            double pct = Math.Min(100.0, Math.Log10(1.0 + v) / Math.Log10(1001.0) * 100.0);
            fgArc.Points = Arc(160, 220.0 * pct / 100.0);
        };

        return (new Viewbox { MaxWidth = w, MaxHeight = h, Stretch = Stretch.Uniform, Child = canvas }, upd);
    }
}
