using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using static Rules;

public partial class MainWindow
{
    // =========================================================================
    // 1. DASHBOARD (CLARO 2x2 | ESCURO 4x1 | GLOBAL GAMER 4x1)
    // =========================================================================
    private void BuildDashboardPage()
    {
        bool isLight = _theme == AppTheme.Light;

        // Responsive Top Header (never clips buttons on medium/small windows!)
        var headSplit = MakeResponsiveSplitGrid(58, 42);
        headSplit.Margin = new Thickness(0, 0, 0, 10);

        var leftHead = new StackPanel();
        leftHead.Children.Add(new TextBlock { Text = "Welcome", Foreground = _pal.TextMuted, FontSize = 12 });

        var statusRow = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 0, 3) };
        var statusTitle = new TextBlock
        {
            Text = "Status do Sistema: Monitorando",
            Foreground = _pal.TextPrimary,
            FontSize = IsCompactViewport ? 19 : 21.5,
            FontWeight = FontWeights.Bold,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 2),
            TextWrapping = TextWrapping.Wrap
        };
        statusRow.Children.Add(statusTitle);

        var pillRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        pillRow.Children.Add(VectorIcons.Create(_theme == AppTheme.Gamer ? "flame" : "check", _pal.StatusPillFg, 13, filled: _theme == AppTheme.Gamer));
        var pillTxt = new TextBlock
        {
            Text = "Telemetria em tempo real ativa",
            Foreground = _pal.StatusPillFg,
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        pillRow.Children.Add(pillTxt);
        statusRow.Children.Add(new Border
        {
            Background = _pal.StatusPillBg,
            BorderBrush = _pal.StatusPillBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10, 3.5, 10, 3.5),
            Margin = new Thickness(0, 2, 0, 2),
            VerticalAlignment = VerticalAlignment.Center,
            Child = pillRow
        });
        leftHead.Children.Add(statusRow);

        var scanInfo = new TextBlock { Text = "Última leitura: aguardando amostra…", Foreground = _pal.TextMuted, FontSize = 11.5, TextWrapping = TextWrapping.Wrap };
        leftHead.Children.Add(scanInfo);
        PlaceInResponsiveSplit(headSplit, leftHead, 0);

        var rightHead = new StackPanel { HorizontalAlignment = IsCompactViewport ? HorizontalAlignment.Left : HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var topActs = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = IsCompactViewport ? HorizontalAlignment.Left : HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };

        var optAllBtn = MakePrimaryButton(
            _theme == AppTheme.Gamer ? "flame" : "sparkle",
            "Otimização Completa",
            () => _ = RunCompleteAllInOneOptimizationAsync(),
            capsule: true,
            height: 36,
            fontSize: 12);
        optAllBtn.Margin = new Thickness(0, 0, 6, 4);
        topActs.Children.Add(optAllBtn);

        var gamerQuickBtn = MakeSecondaryButton(
            Engine.GamerModeActive ? "Modo Gamer: Ativo" : "Ativar Modo Gamer",
            ActivateGamerFromDashboard,
            36, 11.5,
            iconKey: "gamepad",
            variant: Engine.GamerModeActive ? "success" : "danger");
        gamerQuickBtn.Margin = new Thickness(0, 0, 6, 4);
        topActs.Children.Add(gamerQuickBtn);

        var liveQuickBtn = MakeSecondaryButton(
            LiveStreamEngine.LiveModeActive ? "Modo Live: No Ar" : "Ativar Modo Live",
            ActivateLiveFromDashboard,
            36, 11.5,
            iconKey: "broadcast",
            variant: LiveStreamEngine.LiveModeActive ? "success" : "accent");
        liveQuickBtn.Margin = new Thickness(0, 0, 0, 4);
        topActs.Children.Add(liveQuickBtn);

        rightHead.Children.Add(topActs);
        rightHead.Children.Add(new TextBlock
        {
            Text = "Perfis rápidos: Otimização Geral • Gamer (FPS) • Live / Stream",
            Foreground = _pal.TextMuted,
            FontSize = 10.5,
            HorizontalAlignment = IsCompactViewport ? HorizontalAlignment.Left : HorizontalAlignment.Right,
            Margin = new Thickness(0, 3, 2, 0),
            TextWrapping = TextWrapping.Wrap
        });
        PlaceInResponsiveSplit(headSplit, rightHead, 1);
        _body.Children.Add(headSplit);

        _body.Children.Add(new Border { Height = 1, Background = _pal.Divider, Margin = new Thickness(0, 2, 0, 12) });
        _body.Children.Add(new TextBlock { Text = "Painel de Desempenho em Tempo Real (Hardware Telemetry)", Foreground = _pal.TextPrimary, FontSize = 15, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 10), TextWrapping = TextWrapping.Wrap });

        if (isLight) BuildLightDashboardCards();
        else BuildDarkDashboardCards();

        // Middle Status Strips (Responsive 3 -> 2 -> 1)
        var midGrid = MakeResponsiveUniformGrid(3, 2, 1);
        midGrid.Margin = new Thickness(-4, 12, -4, 10);

        var ssdTxt = new TextBlock { Text = "Disco (C:): consultando…", Foreground = _pal.TextPrimary, FontSize = 12, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        var ssdSub = new TextBlock { Text = "Espaço e unidades", Foreground = _pal.TextMuted, FontSize = 11 };
        var freqTxt = new TextBlock { Text = "Energia: consultando…", Foreground = _pal.TextPrimary, FontSize = 12, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        var freqSub = new TextBlock { Text = "Plano e boost", Foreground = _pal.TextMuted, FontSize = 11 };
        var procTxt = new TextBlock { Text = "Processos Ativos: —", Foreground = _pal.TextPrimary, FontSize = 12, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        var procSub = new TextBlock { Text = "Consumo monitorado", Foreground = _pal.TextMuted, FontSize = 11 };

        var s1 = MakeCompactInfoStrip("disk", ssdTxt, isLight ? null : ssdSub, () => Navigate(AppPage.DiskOptimizer));
        var s2 = MakeCompactInfoStrip("pulse", freqTxt, isLight ? null : freqSub, () => Navigate(AppPage.EnergyCpu));
        var s3 = MakeCompactInfoStrip("cpu", procTxt, isLight ? null : procSub, () => Navigate(AppPage.Processes));
        s1.Margin = new Thickness(4); s2.Margin = new Thickness(4); s3.Margin = new Thickness(4);
        midGrid.Children.Add(s1); midGrid.Children.Add(s2); midGrid.Children.Add(s3);
        _body.Children.Add(midGrid);

        // Bottom Quick Action Cards (Responsive 3 -> 2 -> 1)
        var actGrid = MakeResponsiveUniformGrid(3, 2, 1);
        actGrid.Margin = new Thickness(-4, 0, -4, 0);

        var a1 = MakeQuickActionCard("network", _pal.Accent, "Speedtest (Rede)", "Download, Upload, Ping & Jitter", "Medir", () => Navigate(AppPage.Speedtest));
        var a2 = MakeQuickActionCard("gamepad", _pal.Violet, "Anti-Stutter Valorant", "MPO, AMD Shader, ISLC & Registro", "Abrir", () => { _gamingSubTab = 1; Navigate(AppPage.GamingMode); });
        var a3 = MakeQuickActionCard("shield", _pal.Violet, "Windows Assignments", "Defender, Windows Update & Exclusões", "Gerenciar", () => Navigate(AppPage.Defender));
        a1.Margin = new Thickness(4); a2.Margin = new Thickness(4); a3.Margin = new Thickness(4);
        actGrid.Children.Add(a1); actGrid.Children.Add(a2); actGrid.Children.Add(a3);
        _body.Children.Add(actGrid);

        _refreshCallbacks.Add(() =>
        {
            bool healthy = !double.IsNaN(_snap.CpuUsagePercent) && _snap.CpuUsagePercent < 85 && (double.IsNaN(_snap.RamUsagePercent) || _snap.RamUsagePercent < 85);
            statusTitle.Text = Engine.GamerModeActive ? "Modo Gamer: Ativo" : (healthy ? "Status do Sistema: Saudável" : "Status do Sistema: Carga Elevada");
            pillTxt.Text = Engine.GamerModeActive ? "MODO GAMER ATIVO — DESEMPENHO MÁXIMO" : (healthy ? "Todos os sensores monitorados em tempo real" : "Alta utilização detectada — revise processos");
            scanInfo.Text = $"Última leitura: {_snap.CapturedAt:HH:mm:ss} • {_snap.CpuName} • {_snap.Power.ActiveSchemeName}";

            if (isLight)
            {
                ssdTxt.Text = $"Armazenamento: {_snap.SystemDriveSummary}";
                freqTxt.Text = $"Energia: {_snap.Power.ActiveSchemeName} • {FormatGhz(_snap.CpuLiveClockMhz)}";
                procTxt.Text = $"Processos Ativos: {_snap.TotalProcessCount} • Ignite {_snap.SelfPrivateMemoryMB:0} MB";
            }
            else
            {
                ssdTxt.Text = $"SSD (C:) • {_snap.SystemDriveFreeGb:0} GB livres";
                ssdSub.Text = $"{_snap.SystemDriveUsedGb:0} / {_snap.SystemDriveTotalGb:0} GB • {_snap.Drives.Count} unidade(s)";
                freqTxt.Text = _snap.Power.ActiveSchemeName;
                freqSub.Text = $"Clock: {FormatGhz(_snap.CpuLiveClockMhz)} • {(_snap.Power.IsOnAcPower ? "Na tomada" : "Bateria")}";
                procTxt.Text = "Processos Monitorados";
                procSub.Text = $"{_snap.TotalProcessCount} ativos • {Engine.SilencedBackgroundCount} em EcoQoS";
            }
        });
    }

    private void ActivateGamerFromDashboard()
    {
        if (Engine.GamerModeActive)
        {
            Navigate(AppPage.GamingMode);
            return;
        }
        if (!AskConfirm(
            "Ativar o Modo Gamer (Desempenho Máximo) agora?\n\n" +
            "• Plano Ignite Máximo (100% núcleos ativos, Turbo Boost Agressivo, clock deslimitado)\n" +
            "• Modo de Jogo do Windows ativado + PCIe/USB em baixa latência\n" +
            "• Apps ociosos silenciados em EcoQoS (sem tocar em anti-cheats)\n\n" +
            "100% reversível em 1 clique.",
            "Ignite Pro 8.0 • Ativar Modo Gamer", "Ativar Modo Gamer"))
            return;

        _page = AppPage.GamingMode;
        var (ok, msg) = Engine.ActivateGamerExtremeMode(true);
        if (ok)
        {
            if (_gamerAutoRedTheme) _theme = AppTheme.Gamer;
            NotifySuccess(msg, "Ignite Pro 8.0 • Modo Gamer Ativo");
        }
        else
        {
            NotifyWarning(msg, "Ignite Pro 8.0 • Modo Gamer");
        }
        BuildShellAndDraw();
    }

    private void ActivateLiveFromDashboard()
    {
        if (LiveStreamEngine.LiveModeActive)
        {
            Navigate(AppPage.LiveStream);
            return;
        }
        _page = AppPage.LiveStream;
        var (ok, msg) = LiveStreamEngine.ActivateLiveMode(_liveTameAuxiliaries, _liveSilenceBgAndRam, disableGameDvr: true);
        if (ok) NotifySuccess(msg, "Ignite Pro 8.0 • Modo Live No Ar");
        else NotifyWarning(msg, "Ignite Pro 8.0 • Modo Live");
        BuildShellAndDraw();
    }

    /// <summary>
    /// True All-in-One Complete Optimization from the Dashboard:
    /// Integrates Disk Temp Cleanup + RAM Working Set Trim + Windows Game Mode + ALL pending Debloat tweaks
    /// and unnecessary Windows bloatware removal (automatically skipping anything already applied!).
    /// </summary>
    private async Task RunCompleteAllInOneOptimizationAsync()
    {
        if (_busy) return;
        EnsureDebloatDefaults();

        // Discover pending bloatware UWP apps if not yet loaded
        if (_cachedDebloatInstalledApps == null)
        {
            _footerBar.Visibility = Visibility.Visible;
            _footerStatus.Text = "Analisando otimizações pendentes do sistema…";
            _footerProgress.IsIndeterminate = true;
            try { _cachedDebloatInstalledApps = await Task.Run(() => Engine.InstalledApps()); }
            catch { _cachedDebloatInstalledApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase); }
            _footerProgress.IsIndeterminate = false;
            _footerBar.Visibility = Visibility.Collapsed;
        }

        var pendingTweaks = DebloatEngine.SystemTweaks
            .Where(t => t.DefaultSelected && !IsDebloatTweakAlreadyApplied(t))
            .ToList();

        var pendingApps = Apps
            .Where(kv => _cachedDebloatInstalledApps.Contains(kv.Key) &&
                         _debloatAppSelection.TryGetValue(kv.Key, out bool sel) && sel)
            .ToList();

        string msg =
            "A Otimização Completa do Ignite Pro 9.1 integra tudo em uma única sequência segura:\n\n" +
            "• Limpeza de arquivos temporários do usuário (%TEMP%)\n" +
            "• Limpeza inteligente de Memória RAM (Working Sets ociosos)\n" +
            "• Modo de Jogo do Windows ativado\n" +
            (pendingTweaks.Count > 0
                ? $"• {pendingTweaks.Count} otimização(ões) de Debloat pendentes (OneDrive, Copilot, Telemetria, Serviços)\n"
                : "• Debloat do sistema: ✓ Tudo já aplicado (nada será refeito)\n") +
            (pendingApps.Count > 0
                ? $"• {pendingApps.Count} app(s) bloatware da Microsoft para remover\n"
                : "• Apps Bloatware: ✓ Nenhum pendente\n") +
            "\nItens já aplicados são pulados automaticamente. Store, Defender, WebView2 e seus arquivos pessoais permanecem 100% protegidos.";

        if (!AskConfirm(msg, "Ignite Pro 9.1 • Otimização Completa", "Executar Otimização Completa"))
            return;

        // Phase 1: Instant 0-UAC safe optimizations (Temp Cleanup + RAM Trim + Windows Game Mode)
        var (cleanedFiles, freedMb, trimCount, trimMb) = await Task.Run(() =>
        {
            int files = 0;
            long bytes = 0;
            try
            {
                string tmp = Path.GetTempPath();
                foreach (var f in Directory.EnumerateFiles(tmp))
                {
                    try
                    {
                        var fi = new FileInfo(f);
                        long len = fi.Length;
                        fi.Delete();
                        files++;
                        bytes += len;
                    }
                    catch { }
                }
            }
            catch { }

            try { Engine.Change("gamemode_win", "1", "Otimização Completa: Modo de Jogo do Windows"); } catch { }
            var (tc, tm) = ProcessManager.TrimIdleUserWorkingSets(new HashSet<int> { Process.GetCurrentProcess().Id });
            return (files, bytes / (1024.0 * 1024.0), tc, tm);
        });

        // Phase 2: If there are pending Debloat tweaks or bloatware apps, launch the 1-UAC Debloat Wizard
        if (pendingTweaks.Count > 0 || pendingApps.Count > 0)
        {
            var wizardItems = new List<DebloatWizardItem>();
            string batchId = "fullopt-" + DateTime.UtcNow.ToString("HHmmss");
            int seq = 0;

            foreach (var item in pendingTweaks)
            {
                var tw = item;
                int mySeq = ++seq;
                wizardItems.Add(new DebloatWizardItem
                {
                    Key = tw.Id,
                    Name = tw.Name,
                    KindLabel = tw.Category,
                    IconKey = tw.IconKey,
                    Description = tw.Description,
                    VisualGuideTip = tw.VisualGuide,
                    ExecuteWork = () => Engine.Change(tw.Id, "1", "Otimização Completa • " + tw.Name, batchId, mySeq)
                });
            }
            foreach (var kv in pendingApps)
            {
                string key = kv.Key;
                string title = kv.Value;
                string desc = AppDescriptions.TryGetValue(key, out var d) ? d : "App opcional pré-instalado da Microsoft.";
                int mySeq = ++seq;
                wizardItems.Add(new DebloatWizardItem
                {
                    Key = key,
                    Name = title,
                    KindLabel = "App Bloatware",
                    IconKey = "apps",
                    Description = desc,
                    VisualGuideTip = $"Remove o app opcional '{title}'. Reinstalável na Microsoft Store.",
                    ExecuteWork = () => Engine.Change(key, "0", "Otimização Completa • " + title, batchId, mySeq)
                });
            }

            var wiz = new DebloatWizardWindow(this, _pal, wizardItems, previewOnly: false);
            wiz.ShowDialog();
            if (wiz.AnyApplied)
            {
                _cachedDebloatInstalledApps = null;
                _cachedInstalledApps = null;
            }
        }

        await SampleTelemetryAsync();
        NotifySuccess(
            $"Otimização Completa finalizada!\n\n" +
            $"• Temporários removidos: {cleanedFiles} arquivo(s) ({freedMb:F1} MB livres)\n" +
            $"• Memória RAM otimizada: {trimCount} processo(s) ({trimMb:F0} MB liberados)\n" +
            $"• Modo de Jogo do Windows: Ativado\n" +
            $"• Debloat & Bloatware pendentes: revisados/aplicados com 1 único UAC.",
            "Ignite Pro 8.0 • Otimização Concluída");
        BuildShellAndDraw();
    }

    private void BuildLightDashboardCards()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var cpuCard = MakeLightMetricCard("cpu", "CPU (Processador)", _pal.CpuGaugeGrad, ThemePalette.C("#E11D48"), false, out var cpuArc, out var cpuSpark, out var cpuLine1, out var cpuLine2, out var cpuGuide);
        var ramCard = MakeLightMetricCard("ram", "Memória RAM", _pal.RamGaugeGrad, ThemePalette.C("#7C3AED"), false, out var ramArc, out var ramSpark, out var ramLine1, out var ramLine2, out var ramGuide);
        var gpuCard = MakeLightMetricCard("gpu", "Placa de Vídeo (GPU)", _pal.GpuGaugeGrad, ThemePalette.C("#E11D48"), false, out var gpuArc, out var gpuSpark, out var gpuLine1, out var gpuLine2, out var gpuGuide);
        var netCard = MakeLightMetricCard("network", "Rede & Latência", _pal.NetGaugeGrad, ThemePalette.C("#6D28D9"), true, out var netArc, out var netSpark, out var netLine1, out var netLine2, out var netGuide);

        cpuCard.Margin = new Thickness(0, 0, 7, 10); Grid.SetRow(cpuCard, 0); Grid.SetColumn(cpuCard, 0);
        ramCard.Margin = new Thickness(7, 0, 0, 10); Grid.SetRow(ramCard, 0); Grid.SetColumn(ramCard, 1);
        gpuCard.Margin = new Thickness(0, 0, 7, 0); Grid.SetRow(gpuCard, 1); Grid.SetColumn(gpuCard, 0);
        netCard.Margin = new Thickness(7, 0, 0, 0); Grid.SetRow(netCard, 1); Grid.SetColumn(netCard, 1);

        grid.Children.Add(cpuCard); grid.Children.Add(ramCard); grid.Children.Add(gpuCard); grid.Children.Add(netCard);
        _body.Children.Add(grid);

        _refreshCallbacks.Add(() =>
        {
            cpuArc(_snap.CpuUsagePercent, Percent(_snap.CpuUsagePercent));
            cpuLine1.Text = $"{Percent(_snap.CpuUsagePercent)} | {FormatGhz(_snap.CpuLiveClockMhz)}";
            cpuLine2.Text = (double.IsNaN(_snap.CpuTempCelsius) ? "Base: " + FormatGhz(_snap.CpuBaseClockMhz) : $"Temperatura: {_snap.CpuTempCelsius:0}°C") + $" • Núcleos Lógicos: {_snap.LogicalProcessors}";
            cpuGuide.Text = _snap.IsBoostActive ? "Boost dinâmico ativo acima do clock base." : "Uso balanceado entre núcleos físicos e lógicos.";
            if (_history.TryGetValue("CPU", out var hCpu)) cpuSpark(hCpu, 100);

            ramArc(_snap.RamUsagePercent, Percent(_snap.RamUsagePercent));
            ramLine1.Text = $"{Percent(_snap.RamUsagePercent)} | {_snap.RamUsedGb:F1} GB / {_snap.RamTotalGb:F1} GB";
            ramLine2.Text = $"Standby Cache: {(double.IsNaN(_snap.RamStandbyGb) ? "N/D" : _snap.RamStandbyGb.ToString("F1") + " GB")} • Livre: {_snap.RamAvailableGb:F1} GB";
            ramGuide.Text = _snap.RamUsagePercent > 80 ? "Pressão de memória elevada. Revise os processos." : "Sem gargalo. Memória disponível saudável.";
            if (_history.TryGetValue("RAM", out var hRam)) ramSpark(hRam, 100);

            gpuArc(_snap.GpuUsagePercent, Percent(_snap.GpuUsagePercent));
            string vramTxt = double.IsNaN(_snap.GpuVramTotalGb) ? "VRAM: N/D" : $"VRAM: {(double.IsNaN(_snap.GpuVramUsedGb) ? "—" : _snap.GpuVramUsedGb.ToString("F1"))} GB / {_snap.GpuVramTotalGb:F1} GB";
            gpuLine1.Text = $"{Percent(_snap.GpuUsagePercent)} | {vramTxt}";
            gpuLine2.Text = (double.IsNaN(_snap.GpuTempCelsius) ? "" : $"Temperatura: {_snap.GpuTempCelsius:0}°C • ") + _snap.GpuName;
            gpuGuide.Text = double.IsNaN(_snap.GpuTempCelsius) ? "Leitura nativa DXGI + motor gráfico Windows." : $"Sensor térmico WDDM ativo ({_snap.GpuTempCelsius:0}°C). Driver {_snap.GpuDriverVersion}.";
            if (_history.TryGetValue("GPU", out var hGpu)) gpuSpark(hGpu, 100);

            double pingPct = double.IsNaN(_snap.PingMs) ? 10 : Math.Min(100, _snap.PingMs * 1.2);
            netArc(pingPct, double.IsNaN(_snap.PingMs) ? "—" : $"{_snap.PingMs:0} ms");
            netLine1.Text = double.IsNaN(_snap.PingMs) ? "Latência: indisponível" : $"Latência: {_snap.PingMs:0} ms • {(_snap.PingMs < 40 ? "Ping Estável" : "Latência Alta")}";
            netLine2.Text = $"Download: {(double.IsNaN(_snap.NetDownloadMbps) ? "0,0" : _snap.NetDownloadMbps.ToString("F1"))} Mbps • Upload: {(double.IsNaN(_snap.NetUploadMbps) ? "0,0" : _snap.NetUploadMbps.ToString("F1"))} Mbps";
            netGuide.Text = $"Destino {_snap.PingTarget} • Jitter: {(double.IsNaN(_snap.JitterMs) ? "—" : _snap.JitterMs.ToString("F1") + " ms")}.";
            if (_history.TryGetValue("NET_PING", out var hNet)) netSpark(hNet, Math.Max(30, hNet.Count > 0 ? hNet.Max() * 1.3 : 50));
        });
    }

    private Border MakeLightMetricCard(
        string iconKey, string title, Brush gaugeBrush, Color sparkColor, bool isTickArc,
        out Action<double, string> updArc, out Action<IList<double>, double> updSpark,
        out TextBlock line1, out TextBlock line2, out TextBlock guideRun)
    {
        var sp = new StackPanel();
        var top = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        top.Children.Add(VectorIcons.Create(iconKey, _pal.TextSecondary, 15));
        top.Children.Add(new TextBlock { Text = title, Foreground = _pal.TextPrimary, FontSize = 13.5, FontWeight = FontWeights.Bold, Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        sp.Children.Add(top);

        var mid = new Grid { Margin = new Thickness(0, 2, 0, 4) };
        mid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(82) });
        mid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        mid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(128) });

        var (arcEl, arcFn) = Gauges.CreateSemiArc(_pal, gaugeBrush, 76, 46, isTickArc);
        updArc = arcFn;
        mid.Children.Add(arcEl);

        var centerTxt = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 6, 0) };
        line1 = new TextBlock { Text = "—", Foreground = _pal.TextPrimary, FontSize = 13.5, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis };
        line2 = new TextBlock { Text = "Consultando…", Foreground = _pal.TextMuted, FontSize = 11, Margin = new Thickness(0, 3, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        centerTxt.Children.Add(line1);
        centerTxt.Children.Add(line2);
        Grid.SetColumn(centerTxt, 1);
        mid.Children.Add(centerTxt);

        var (sparkEl, sparkFn) = Gauges.CreateSparkline(_pal, sparkColor, 40, false);
        updSpark = sparkFn;
        Grid.SetColumn(sparkEl, 2);
        mid.Children.Add(sparkEl);
        sp.Children.Add(mid);

        guideRun = new TextBlock { Text = "Consultando telemetria…", Foreground = _pal.TextSecondary, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        if (_guides)
        {
            var gBox = new Border { Background = _pal.GuideBg, BorderBrush = _pal.GuideBorder, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 8, 0, 0) };
            var gRow = new StackPanel { Orientation = Orientation.Horizontal };
            gRow.Children.Add(VectorIcons.Create("info", _pal.TextSecondary, 12));
            gRow.Children.Add(new TextBlock { Text = "GUIA VISUAL: ", Foreground = _pal.TextPrimary, FontSize = 10.5, FontWeight = FontWeights.Bold, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            gRow.Children.Add(guideRun);
            gBox.Child = gRow;
            sp.Children.Add(gBox);
        }
        return MakeCard(sp, new Thickness(14, 11, 14, 11));
    }

    private void BuildDarkDashboardCards()
    {
        bool isGamer = _theme == AppTheme.Gamer;
        var grid = MakeResponsiveUniformGrid(4, 2, 1);
        grid.Margin = new Thickness(-4, 0, -4, 0);

        var cpuCard = MakeDarkTallCard("cpu", "CPU (Processador)", _pal.CpuGaugeGrad, isGamer ? ThemePalette.C("#FF3B5C") : ThemePalette.C("#F43F5E"), false, out var cpuGauge, out _, out var cpuSpark, out var cpuSub, out var cpuGuide);
        var ramCard = MakeDarkTallCard("ram", "Memória RAM", _pal.RamGaugeGrad, isGamer ? ThemePalette.C("#FF2A4B") : ThemePalette.C("#8B5CF6"), false, out var ramGauge, out _, out var ramSpark, out var ramSub, out var ramGuide);
        var gpuCard = MakeDarkTallCard("gpu", "Placa de Vídeo (GPU)", _pal.GpuGaugeGrad, isGamer ? ThemePalette.C("#FF4D6A") : ThemePalette.C("#EC4899"), false, out var gpuGauge, out _, out var gpuSpark, out var gpuSub, out var gpuGuide);
        var netCard = MakeDarkTallCard("network", "Rede & Latência", _pal.NetGaugeGrad, isGamer ? ThemePalette.C("#E11D48") : ThemePalette.C("#6366F1"), true, out _, out var netSpeedo, out var netSpark, out var netSub, out var netGuide);

        cpuCard.Margin = new Thickness(4);
        ramCard.Margin = new Thickness(4);
        gpuCard.Margin = new Thickness(4);
        netCard.Margin = new Thickness(4);

        grid.Children.Add(cpuCard); grid.Children.Add(ramCard); grid.Children.Add(gpuCard); grid.Children.Add(netCard);
        _body.Children.Add(grid);

        _refreshCallbacks.Add(() =>
        {
            cpuGauge(_snap.CpuUsagePercent, Percent(_snap.CpuUsagePercent), FormatGhz(_snap.CpuLiveClockMhz));
            cpuSub.Text = $"Base: {FormatGhz(_snap.CpuBaseClockMhz)} • Núcleos: {_snap.LogicalProcessors}";
            cpuGuide.Text = _snap.IsBoostActive ? "Boost dinâmico ativo acima da frequência base." : "Carga balanceada entre núcleos lógicos.";
            if (_history.TryGetValue("CPU", out var hCpu)) cpuSpark(hCpu, 100);

            ramGauge(_snap.RamUsagePercent, Percent(_snap.RamUsagePercent), $"{_snap.RamUsedGb:F1} GB / {_snap.RamTotalGb:F0} GB");
            ramSub.Text = $"Standby: {(double.IsNaN(_snap.RamStandbyGb) ? "N/D" : _snap.RamStandbyGb.ToString("F1") + " GB")} • Livre: {_snap.RamAvailableGb:F1} GB";
            ramGuide.Text = _snap.RamUsagePercent > 80 ? "Uso alto de RAM. Verifique os processos." : "Memória disponível sem gargalo de paginação.";
            if (_history.TryGetValue("RAM", out var hRam)) ramSpark(hRam, 100);

            string vramLabel = double.IsNaN(_snap.GpuVramTotalGb) ? "VRAM: N/D" : $"VRAM: {(double.IsNaN(_snap.GpuVramUsedGb) ? "—" : _snap.GpuVramUsedGb.ToString("F1"))} / {_snap.GpuVramTotalGb:F0} GB";
            gpuGauge(_snap.GpuUsagePercent, Percent(_snap.GpuUsagePercent), vramLabel);
            gpuSub.Text = (double.IsNaN(_snap.GpuTempCelsius) ? "" : $"Temp: {_snap.GpuTempCelsius:0}°C • ") + _snap.GpuName;
            gpuGuide.Text = double.IsNaN(_snap.GpuTempCelsius) ? "Telemetria nativa DXGI + contador de motor 3D." : $"Temperatura WDDM: {_snap.GpuTempCelsius:0}°C" + (!double.IsNaN(_snap.GpuPowerWatts) ? $" • {_snap.GpuPowerWatts:F0} W" : "") + ".";
            if (_history.TryGetValue("GPU", out var hGpu)) gpuSpark(hGpu, 100);

            double pingPct = double.IsNaN(_snap.PingMs) ? 12 : Math.Min(100, _snap.PingMs * 1.15);
            netSpeedo(pingPct, double.IsNaN(_snap.PingMs) ? "Latência: N/D" : $"Latência: {_snap.PingMs:0} ms • {(_snap.PingMs < 45 ? "Estável" : "Alta")}");
            netSub.Text = $"Down: {(double.IsNaN(_snap.NetDownloadMbps) ? "0,0" : _snap.NetDownloadMbps.ToString("F1"))} • Up: {(double.IsNaN(_snap.NetUploadMbps) ? "0,0" : _snap.NetUploadMbps.ToString("F1"))} Mbps";
            netGuide.Text = $"Ping {_snap.PingTarget} • Jitter: {(double.IsNaN(_snap.JitterMs) ? "—" : _snap.JitterMs.ToString("F1") + " ms")}.";
            if (_history.TryGetValue("NET_PING", out var hNet)) netSpark(hNet, Math.Max(30, hNet.Count > 0 ? hNet.Max() * 1.3 : 50));
        });
    }

    private Border MakeDarkTallCard(
        string iconKey, string title, Brush gaugeBrush, Color sparkColor, bool isSpeedometer,
        out Action<double, string, string> updHorseshoe, out Action<double, string> updSpeedo,
        out Action<IList<double>, double> updSpark, out TextBlock subLine, out TextBlock guideTxt)
    {
        updHorseshoe = null; updSpeedo = null;
        Brush headerIconBrush = _theme == AppTheme.Gamer ? _pal.Accent : ThemePalette.B("#818CF8");
        Brush infoIconBrush = _theme == AppTheme.Gamer ? _pal.Accent : ThemePalette.B("#60A5FA");

        var sp = new StackPanel();
        var top = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        top.Children.Add(VectorIcons.Create(iconKey, headerIconBrush, 15));
        top.Children.Add(new TextBlock { Text = title, Foreground = _pal.TextPrimary, FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        sp.Children.Add(top);

        if (isSpeedometer) { var (el, fn) = Gauges.CreateSpeedometer(_pal); updSpeedo = fn; sp.Children.Add(el); }
        else { var (el, fn) = Gauges.CreateHorseshoe(_pal, gaugeBrush, sparkColor); updHorseshoe = fn; sp.Children.Add(el); }

        var (sparkEl, sparkFn) = Gauges.CreateSparkline(_pal, sparkColor, 36, true);
        updSpark = sparkFn;
        sp.Children.Add(new Border { Margin = new Thickness(0, 6, 0, 6), Child = sparkEl });

        subLine = new TextBlock { Text = "Consultando…", Foreground = _pal.TextMuted, FontSize = 10.5, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        sp.Children.Add(subLine);

        guideTxt = new TextBlock { Text = "Consultando sensores…", Foreground = _pal.TextSecondary, FontSize = 10.5, TextWrapping = TextWrapping.Wrap, LineHeight = 14 };
        if (_guides)
        {
            var gSp = new StackPanel();
            var gTop = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 2) };
            gTop.Children.Add(VectorIcons.Create("info", infoIconBrush, 11));
            gTop.Children.Add(new TextBlock { Text = "GUIA VISUAL", Foreground = _pal.TextPrimary, FontSize = 9.5, FontWeight = FontWeights.Bold, Margin = new Thickness(5, 0, 0, 0) });
            gSp.Children.Add(gTop);
            gSp.Children.Add(guideTxt);
            sp.Children.Add(new Border { Background = _pal.GuideBg, BorderBrush = _pal.GuideBorder, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7), Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 8, 0, 0), MinHeight = 52, Child = gSp });
        }
        return MakeCard(sp, new Thickness(12, 11, 12, 11));
    }

    private Border MakeCompactInfoStrip(string iconKey, TextBlock title, TextBlock sub, Action onClick)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(VectorIcons.Create(iconKey, _pal.TextMuted, 16));
        var txt = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        txt.Children.Add(title);
        if (sub != null) txt.Children.Add(sub);
        row.Children.Add(txt);
        var card = MakeCard(row, new Thickness(12, sub == null ? 9 : 11, 12, sub == null ? 9 : 11), 9);
        card.Cursor = System.Windows.Input.Cursors.Hand;
        card.MouseLeftButtonUp += (s, e) => { if (!_busy) onClick(); };
        return card;
    }

    private Border MakeQuickActionCard(string iconKey, Brush iconColor, string title, string subtitle, string btnText, Action onClick)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        grid.Children.Add(VectorIcons.Create(iconKey, iconColor, 18));
        var txt = new StackPanel { Margin = new Thickness(9, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        txt.Children.Add(new TextBlock { Text = title, Foreground = _pal.TextPrimary, FontSize = 12, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        txt.Children.Add(new TextBlock { Text = subtitle, Foreground = _pal.TextMuted, FontSize = 10.5, Margin = new Thickness(0, 1, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
        Grid.SetColumn(txt, 1);
        grid.Children.Add(txt);

        var btn = MakeSecondaryButton(btnText, onClick, 26, 11);
        Grid.SetColumn(btn, 2);
        grid.Children.Add(btn);
        return MakeCard(grid, new Thickness(11, 10, 11, 10), 10);
    }

    // =========================================================================
    // 2. COMPLETE GAMING MODE HUB v9.0 (RESPONSIVE + ANTI-STUTTER & REGISTRO PRO!)
    // =========================================================================
    private int _gamingSubTab = 0; // 0 = Painel Gamer, 1 = Anti-Stutter & Registro Pro, 2 = Biblioteca de Jogos
    private string _selectedGameCategory = "Todos";
    private GameProfile _editingGameProfile;

    private async void BuildGamingModePage()
    {
        int gen = _generation;
        bool active = Engine.GamerModeActive || _snap.Power.IsGamerBoostFullyActive;

        // Responsive Header Row (NEVER clips "Desativar e Restaurar" or subtitle on smaller windows!)
        var headSplit = MakeResponsiveSplitGrid(68, 32);
        headSplit.Margin = new Thickness(0, 0, 0, 10);

        var leftHead = new StackPanel();
        var titleRow = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        titleRow.Children.Add(new TextBlock
        {
            Text = "Modo Gamer: Desempenho Extremo",
            Foreground = _pal.TextPrimary,
            FontSize = IsCompactViewport ? 19 : 21.5,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 0, 10, 2),
            TextWrapping = TextWrapping.Wrap
        });

        var badgeInner = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        badgeInner.Children.Add(VectorIcons.Create("flame", _pal.Accent, 12, filled: true));
        badgeInner.Children.Add(new TextBlock
        {
            Text = active ? "MODO GAMER ATIVO" : "MODO GAMER PRONTO",
            Foreground = _pal.StatusPillFg,
            FontSize = 10.5,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(5, 0, 0, 0)
        });
        titleRow.Children.Add(new Border
        {
            Background = _pal.StatusPillBg,
            BorderBrush = _pal.StatusPillBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10, 3.5, 10, 3.5),
            Margin = new Thickness(0, 2, 0, 2),
            Child = badgeInner
        });
        leftHead.Children.Add(titleRow);
        leftHead.Children.Add(new TextBlock
        {
            Text = "CPU deslimitado (PROCTHROTTLEMIN=5% anti-stutter), Turbo Agressivo, ISLC/Timer 0.50ms, Anti-Stutter Valorant e biblioteca de jogos.",
            Foreground = _pal.TextMuted,
            FontSize = 11.5,
            Margin = new Thickness(0, 3, 0, 0),
            TextWrapping = TextWrapping.Wrap
        });
        PlaceInResponsiveSplit(headSplit, leftHead, 0);

        var rightHead = new StackPanel { HorizontalAlignment = IsCompactViewport ? HorizontalAlignment.Left : HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        rightHead.Children.Add(MakePrimaryButton(active ? "check" : "flame", active ? "Desativar e Restaurar" : "Otimizar para Jogo (1-Click)", () => ToggleGamerExtremeMode(!active), capsule: true, height: 38, fontSize: 12.5));
        PlaceInResponsiveSplit(headSplit, rightHead, 1);
        _body.Children.Add(headSplit);

        // 3-Tab Sub-Navigation Strip (Painel Gamer | Anti-Stutter & Registro Pro | Biblioteca de Jogos)
        var subTabGrid = MakeResponsiveUniformGrid(3, 3, 1);
        subTabGrid.Margin = new Thickness(-4, 0, -4, 12);
        var gTabs = new[]
        {
            (0, "gamepad", "Painel Gamer & Hardware"),
            (1, "zap",     "Anti-Stutter (Valorant) & Registro"),
            (2, "apps",    "Biblioteca & Perfis (.cfg)")
        };
        foreach (var gt in gTabs)
        {
            int idx = gt.Item1;
            bool sel = _gamingSubTab == idx;
            UIElement tb = sel
                ? MakePrimaryButton(gt.Item2, gt.Item3, () => { _gamingSubTab = idx; BuildShellAndDraw(); }, capsule: false, height: 35, fontSize: 12)
                : MakeSecondaryButton(gt.Item3, () => { _gamingSubTab = idx; BuildShellAndDraw(); }, 35, 12, iconKey: gt.Item2);
            if (tb is FrameworkElement fe) fe.Margin = new Thickness(4, 2, 4, 2);
            subTabGrid.Children.Add(tb);
        }
        _body.Children.Add(subTabGrid);

        if (_gamingSubTab == 1)
        {
            await BuildAntiStutterSubTabAsync(gen);
            return;
        }
        if (_gamingSubTab == 2)
        {
            BuildGameLibrarySection();
            return;
        }

        // Section 1: Hardware Telemetry (RESPONSIVE 4 -> 2 -> 1 — NEVER clips 4th card!)
        _body.Children.Add(new TextBlock { Text = "Monitoramento de Hardware Gamer em Tempo Real", Foreground = _pal.TextPrimary, FontSize = 14, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 8) });
        var hwGrid = MakeResponsiveUniformGrid(4, 2, 1);
        hwGrid.Margin = new Thickness(-4, 0, -4, 0);

        var cpuCard = MakeGamerHwCard("cpu", "CPU (Processador)", false, out var cpuTach, out var cpuSpark, out var cpuMain, out var cpuSub, out var cpuGuide);
        var gpuCard = MakeGamerHwCard("gpu", "GPU (Placa de Vídeo)", false, out var gpuTach, out var gpuSpark, out var gpuMain, out var gpuSub, out var gpuGuide);
        var ramCard = MakeGamerHwCard("ram", "Memória RAM", false, out var ramTach, out var ramSpark, out var ramMain, out var ramSub, out var ramGuide);
        var netCard = MakeGamerHwCard("network", "Rede & Ping (Latência)", true, out var netTach, out var netSpark, out var netMain, out var netSub, out var netGuide);

        cpuCard.Margin = new Thickness(4);
        gpuCard.Margin = new Thickness(4);
        ramCard.Margin = new Thickness(4);
        netCard.Margin = new Thickness(4);
        hwGrid.Children.Add(cpuCard); hwGrid.Children.Add(gpuCard); hwGrid.Children.Add(ramCard); hwGrid.Children.Add(netCard);
        _body.Children.Add(hwGrid);

        // Section 2: Gaming Specific Optimizations (RESPONSIVE 4 -> 2 -> 1 — ZERO truncated titles!)
        _body.Children.Add(new TextBlock { Text = "Otimizações Rápidas para Jogos", Foreground = _pal.TextPrimary, FontSize = 14, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 11, 0, 7) });
        var optGrid = MakeResponsiveUniformGrid(4, 2, 1);
        optGrid.Margin = new Thickness(-4, 0, -4, 0);

        var opt1 = MakeGamerOptToggleCard("cpu", "CPU Boost Anti-Stutter", "100% núcleos + PROCTHROTTLEMIN=5% + Turbo", _snap.Power.IsGamerBoostFullyActive, on => ToggleGamerExtremeMode(on));
        var opt2 = MakeGamerOptToggleCard("silence", "Supressão EcoQoS", Engine.SilencedBackgroundCount > 0 ? $"{Engine.SilencedBackgroundCount} apps em EcoQoS (jogos protegidos)" : "Silencia apps de fundo (preserva Valorant/Riot)", Engine.SilencedBackgroundCount > 0, on =>
        {
            if (on) { int n = ProcessManager.SilenceBackgroundAppsForGaming(new HashSet<int> { Process.GetCurrentProcess().Id }); Notify($"{n} app(s) de fundo colocados em EcoQoS (jogos e anti-cheat blindados)."); }
            else { int r = ProcessManager.RestoreAllModifiedProcesses(); Notify($"{r} processo(s) restaurados."); }
            BuildShellAndDraw(preserveScroll: true);
        });
        string dnsShort = string.IsNullOrEmpty(_snap.ActiveDnsServers) ? "Automático (DHCP)" : _snap.ActiveDnsServers.Contains("1.1.1.1") ? "Cloudflare (1.1.1.1)" : _snap.ActiveDnsServers.Contains("8.8.8.8") ? "Google (8.8.8.8)" : "Provedor / IPv6";
        var opt3 = MakeGamerOptToggleCard("network", "Latência de Rede (DNS)", $"DNS: {dnsShort}", _snap.ActiveDnsServers != null && _snap.ActiveDnsServers.Contains("1.1.1.1"), on =>
        {
            if (string.IsNullOrEmpty(_snap.ActiveAdapterName)) { Notify("Nenhum adaptador ativo."); return; }
            string target = on ? "cloudflare" : "dhcp";
            if (AskConfirm(on ? $"Aplicar DNS Cloudflare (1.1.1.1) em '{_snap.ActiveAdapterName}'?" : $"Restaurar DHCP em '{_snap.ActiveAdapterName}'?"))
                RunSingleTask("DNS Gamer", () => Engine.Change("dns:" + _snap.ActiveAdapterName, target, "DNS " + target + " (" + _snap.ActiveAdapterName + ")"));
        });
        var islcSt = IslcTimerEngine.GetStatus();
        var opt4 = MakeGamerOptToggleCard("rocket", "Auto-Boost (Ao Abrir Jogo)",
            _autoGameBoostActive ? $"Boost automático ativo: {_autoBoostedGameName}" : "Ativa ISLC 0.50ms + EcoQoS ao detectar jogo e restaura ao fechar",
            _autoGameBoostEnabled, on =>
            {
                _autoGameBoostEnabled = on;
                try
                {
                    if (on) File.WriteAllText(PrefPath("autogameboost"), "1");
                    else File.Delete(PrefPath("autogameboost"));
                }
                catch { }
                Notify(on ? "Auto-Game Boost ativado! Ao abrir Valorant/jogos da biblioteca, ISLC 0.50ms e EcoQoS ativam sozinhos." : "Auto-Game Boost desativado.");
                BuildShellAndDraw(preserveScroll: true);
            });
        opt1.Margin = new Thickness(4); opt2.Margin = new Thickness(4); opt3.Margin = new Thickness(4); opt4.Margin = new Thickness(4);
        optGrid.Children.Add(opt1); optGrid.Children.Add(opt2); optGrid.Children.Add(opt3); optGrid.Children.Add(opt4);
        _body.Children.Add(optGrid);

        BuildGameLibrarySection();

        // Telemetry refresh callback
        _refreshCallbacks.Add(() =>
        {
            cpuTach(_snap.CpuUsagePercent);
            cpuMain.Text = $"{Percent(_snap.CpuUsagePercent)} | {FormatGhz(_snap.CpuLiveClockMhz)}" + (_snap.IsBoostActive ? " (Boost Ativo)" : "");
            cpuSub.Text = $"Base: {FormatGhz(_snap.CpuBaseClockMhz)} • {_snap.LogicalProcessors} Threads";
            cpuGuide.Text = _snap.Power.IsGamerBoostFullyActive ? "Plano Ignite v9 ativo (100% núcleos + 5% min anti-stutter)." : "Ative Otimizar para Jogo para liberar boost com baixa latência.";
            if (_history.TryGetValue("CPU", out var hCpu)) cpuSpark(hCpu, 100);

            gpuTach(_snap.GpuUsagePercent);
            string vram = double.IsNaN(_snap.GpuVramTotalGb) ? "VRAM: N/D" : $"VRAM: {(double.IsNaN(_snap.GpuVramUsedGb) ? "—" : _snap.GpuVramUsedGb.ToString("F1"))} / {_snap.GpuVramTotalGb:F0} GB";
            gpuMain.Text = $"{Percent(_snap.GpuUsagePercent)} | {vram}";
            gpuSub.Text = (double.IsNaN(_snap.GpuTempCelsius) ? "" : $"Temp: {_snap.GpuTempCelsius:0}°C • ") + (!double.IsNaN(_snap.GpuPowerWatts) ? $"{_snap.GpuPowerWatts:F0}W • " : "") + _snap.GpuName;
            gpuGuide.Text = _snap.Power.PcieAspmAc == 0 ? "PCIe ASPM desativado na tomada • Sensor WDDM ativo." : "Leitura nativa DXGI/WDDM sem injeção em jogos.";
            if (_history.TryGetValue("GPU", out var hGpu)) gpuSpark(hGpu, 100);

            ramTach(_snap.RamUsagePercent);
            ramMain.Text = $"{Percent(_snap.RamUsagePercent)} | {_snap.RamUsedGb:F1} / {_snap.RamTotalGb:F0} GB";
            ramSub.Text = $"Disponível: {_snap.RamAvailableGb:F1} GB • Standby: {(double.IsNaN(_snap.RamStandbyGb) ? "N/D" : _snap.RamStandbyGb.ToString("F1") + " GB")}";
            ramGuide.Text = _snap.RamUsagePercent > 82 ? "RAM acima de 82%. Use o ISLC Nativo para manter folga." : "Use o ISLC Nativo (0.50ms) na aba Memory & ISLC.";
            if (_history.TryGetValue("RAM", out var hRam)) ramSpark(hRam, 100);

            double pingPct = double.IsNaN(_snap.PingMs) ? 10 : Math.Min(100, _snap.PingMs * 1.15);
            netTach(pingPct);
            netMain.Text = double.IsNaN(_snap.PingMs) ? "Ping: indisponível" : $"Ping: {_snap.PingMs:0} ms • Jitter: {(double.IsNaN(_snap.JitterMs) ? "0" : _snap.JitterMs.ToString("0"))} ms";
            netSub.Text = $"Destino: {_snap.PingTarget} • Perda: {(double.IsNaN(_snap.PacketLossPercent) ? "0" : _snap.PacketLossPercent.ToString("0"))}%";
            netGuide.Text = "Monitoramento ICMP • Use Speedtest para medir Bufferbloat.";
            if (_history.TryGetValue("NET_PING", out var hNet)) netSpark(hNet, Math.Max(30, hNet.Count > 0 ? hNet.Max() * 1.3 : 50));
        });
    }

    private void BuildGameLibrarySection()
    {
        var libHeader = MakeResponsiveSplitGrid(56, 44);
        libHeader.Margin = new Thickness(0, 12, 0, 8);

        var libTitle = new StackPanel();
        libTitle.Children.Add(new TextBlock { Text = "Launcher Rápido & Biblioteca de Perfis por Categoria", Foreground = _pal.TextPrimary, FontSize = 14, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap });
        libTitle.Children.Add(new TextBlock { Text = "Perfis salvos em %LOCALAPPDATA%\\IgnitePro7\\gaming\\profiles", Foreground = _pal.TextMuted, FontSize = 10.5, TextWrapping = TextWrapping.Wrap });
        PlaceInResponsiveSplit(libHeader, libTitle, 0);

        var libActions = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = IsCompactViewport ? HorizontalAlignment.Left : HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var scanBtn = MakeSecondaryButton("Escanear Jogos", () =>
        {
            var found = GameProfileManager.ScanInstalledGamesReadOnly();
            if (found.Count == 0) { Notify("Nenhum novo jogo detectado automaticamente nas pastas padrão (Steam/Epic/Riot). Use '+ Adicionar Jogo' para escolher manualmente qualquer .exe."); return; }
            if (AskConfirm($"Foram detectados {found.Count} jogo(s):\n" + string.Join("\n", found.Take(8).Select(g => $"• {g.Name} ({g.Category})")) + "\n\nImportar para sua biblioteca de perfis?"))
            {
                foreach (var g in found) GameProfileManager.SaveProfile(g);
                BuildShellAndDraw(preserveScroll: true);
            }
        }, 28, 11, iconKey: "search", variant: "accent");
        scanBtn.Margin = new Thickness(0, 2, 6, 2);
        libActions.Children.Add(scanBtn);

        var newCatBtn = MakeSecondaryButton("Categoria", PromptAddGameCategory, 28, 11, iconKey: "plus");
        newCatBtn.Margin = new Thickness(0, 2, 6, 2);
        libActions.Children.Add(newCatBtn);

        var addExeBtn = MakePrimaryButton("plus", "Adicionar Jogo", () => AddNewGameExe(), capsule: true, height: 28, fontSize: 11);
        addExeBtn.Margin = new Thickness(0, 2, 0, 2);
        libActions.Children.Add(addExeBtn);
        PlaceInResponsiveSplit(libHeader, libActions, 1);
        _body.Children.Add(libHeader);

        // Category Filter Pills Bar
        var categories = GameProfileManager.LoadCategories();
        var allProfiles = GameProfileManager.LoadAllProfiles();
        var catBar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        foreach (var cat in new[] { "Todos" }.Concat(categories))
        {
            string c = cat;
            int cnt = c == "Todos" ? allProfiles.Count : allProfiles.Count(p => string.Equals(p.Category, c, StringComparison.OrdinalIgnoreCase));
            var btn = string.Equals(_selectedGameCategory, c, StringComparison.OrdinalIgnoreCase)
                ? MakePrimaryButton(null, $"{c} ({cnt})", () => { _selectedGameCategory = c; BuildShellAndDraw(preserveScroll: true); }, capsule: true, height: 26, fontSize: 11)
                : MakeSecondaryButton($"{c} ({cnt})", () => { _selectedGameCategory = c; BuildShellAndDraw(preserveScroll: true); }, height: 26, fontSize: 11);
            btn.Margin = new Thickness(0, 0, 6, 4);
            catBar.Children.Add(btn);
        }
        _body.Children.Add(catBar);

        var visibleGames = _selectedGameCategory == "Todos"
            ? allProfiles
            : allProfiles.Where(p => string.Equals(p.Category, _selectedGameCategory, StringComparison.OrdinalIgnoreCase)).ToList();

        if (visibleGames.Count == 0)
        {
            var emptyRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            emptyRow.Children.Add(VectorIcons.Create("plus", _pal.TextMuted, 14));
            emptyRow.Children.Add(new TextBlock { Text = $"Nenhum jogo na categoria '{_selectedGameCategory}'. Clique em 'Adicionar Jogo' ou 'Escanear Jogos'.", Foreground = _pal.TextSecondary, FontSize = 12, Margin = new Thickness(8, 0, 0, 0), TextWrapping = TextWrapping.Wrap });
            var emptyCard = MakeCard(emptyRow, new Thickness(14, 18, 14, 18), 10);
            emptyCard.Cursor = System.Windows.Input.Cursors.Hand;
            emptyCard.MouseLeftButtonUp += (s, e) => AddNewGameExe();
            _body.Children.Add(emptyCard);
        }
        else
        {
            var ug = MakeResponsiveUniformGrid(3, 2, 1);
            ug.Margin = new Thickness(-4, 0, -4, 0);
            foreach (var gp in visibleGames)
            {
                var tile = MakeGameProfileTile(gp);
                tile.Margin = new Thickness(4);
                ug.Children.Add(tile);
            }
            _body.Children.Add(ug);
        }

        if (_editingGameProfile != null)
        {
            _body.Children.Add(BuildInlineGameProfileEditor(_editingGameProfile, categories));
        }
    }

    private void AddNewGameExe()
    {
        var dlg = new OpenFileDialog { Title = "Selecionar executável do jogo", Filter = "Jogos Windows (*.exe)|*.exe" };
        if (dlg.ShowDialog(this) == true && File.Exists(dlg.FileName))
        {
            var gp = new GameProfile
            {
                Name = Path.GetFileNameWithoutExtension(dlg.FileName),
                ExePath = dlg.FileName,
                Category = _selectedGameCategory == "Todos" ? GameProfileManager.GuessCategory(dlg.FileName) : _selectedGameCategory
            };
            GameProfileManager.SaveProfile(gp);
            _editingGameProfile = gp;
            BuildShellAndDraw();
        }
    }

    private void PromptAddGameCategory()
    {
        var w = new Window
        {
            Title = "Nova Categoria de Jogos",
            Width = 360,
            Height = 165,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            Background = _pal.CardBg,
            ResizeMode = ResizeMode.NoResize
        };
        var sp = new StackPanel { Margin = new Thickness(16) };
        sp.Children.Add(new TextBlock { Text = "Nome da nova categoria (ex.: Emuladores, Coop, Corrida):", Foreground = _pal.TextPrimary, FontSize = 12, Margin = new Thickness(0, 0, 0, 8) });
        var tb = new TextBox { Background = _pal.SubSurfaceBg, Foreground = _pal.TextPrimary, CaretBrush = _pal.TextPrimary, BorderBrush = _pal.Border, Padding = new Thickness(8, 5, 8, 5), FontSize = 12.5 };
        sp.Children.Add(tb);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        row.Children.Add(MakeSecondaryButton("Cancelar", () => w.Close(), 28, 11.5));
        var okBtn = MakePrimaryButton("plus", "Criar", () =>
        {
            if (GameProfileManager.AddCategory(tb.Text)) { _selectedGameCategory = tb.Text.Trim(); w.Close(); BuildShellAndDraw(); }
            else IgniteDialog.ShowWarning(w, _pal, "Digite um nome válido e não duplicado.", "Ignite Pro • Categorias");
        }, capsule: true, height: 28, fontSize: 11.5);
        okBtn.Margin = new Thickness(8, 0, 0, 0);
        row.Children.Add(okBtn);
        sp.Children.Add(row);
        w.Content = sp;
        w.ShowDialog();
    }

    private Border MakeGameProfileTile(GameProfile gp)
    {
        var sp = new StackPanel();
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        UIElement iconEl = VectorIcons.Create("gamepad", _pal.Accent, 24);
        try
        {
            if (File.Exists(gp.ExePath))
            {
                using (var ico = System.Drawing.Icon.ExtractAssociatedIcon(gp.ExePath))
                {
                    if (ico != null)
                        iconEl = new Image { Source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(ico.Handle, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(32, 32)), Width = 32, Height = 32 };
                }
            }
        }
        catch { }

        top.Children.Add(new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(8), Background = _pal.SubSurfaceBg, Child = iconEl, Margin = new Thickness(0, 0, 9, 0) });
        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(new TextBlock { Text = gp.Name, Foreground = _pal.TextPrimary, FontSize = 12.5, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis });
        info.Children.Add(new TextBlock { Text = gp.Category, Foreground = _pal.TextMuted, FontSize = 10.5, TextTrimming = TextTrimming.CharacterEllipsis });
        Grid.SetColumn(info, 1);
        top.Children.Add(info);

        var badge = MakeBadge(gp.AutoBoost ? "+Boost" : "Manual", accentStyle: gp.AutoBoost);
        Grid.SetColumn(badge, 2);
        top.Children.Add(badge);
        sp.Children.Add(top);

        var footer = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 9, 0, 0) };
        footer.Children.Add(MakePrimaryButton("play", "Jogar", () => LaunchGameProfile(gp), capsule: true, height: 26, fontSize: 11));
        var cfgBtn = MakeSecondaryButton("Perfil", () => { _editingGameProfile = gp; BuildShellAndDraw(); }, 26, 11);
        cfgBtn.Margin = new Thickness(6, 0, 0, 0);
        footer.Children.Add(cfgBtn);
        var delBtn = MakeSecondaryButton("✕", () =>
        {
            if (AskConfirm($"Remover o perfil de '{gp.Name}' da biblioteca? (O jogo instalado no PC não é afetado.)"))
            {
                if (_editingGameProfile?.Id == gp.Id) _editingGameProfile = null;
                GameProfileManager.DeleteProfile(gp);
                BuildShellAndDraw();
            }
        }, 26, 10.5);
        delBtn.Margin = new Thickness(6, 0, 0, 0);
        footer.Children.Add(delBtn);
        sp.Children.Add(footer);

        var card = MakeCard(sp, new Thickness(11, 10, 11, 10), 10);
        if (_editingGameProfile?.Id == gp.Id) card.BorderBrush = _pal.Accent;
        return card;
    }

    private Border BuildInlineGameProfileEditor(GameProfile gp, List<string> categories)
    {
        var sp = new StackPanel();
        var top = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.Children.Add(new TextBlock { Text = $"Editor de Perfil • {gp.Name} ({Path.GetFileName(GameProfileManager.ProfileFilePath(gp))})", Foreground = _pal.TextPrimary, FontSize = 13.5, FontWeight = FontWeights.Bold });
        var closeBtn = MakeSecondaryButton("Fechar Editor", () => { _editingGameProfile = null; BuildShellAndDraw(); }, 24, 11);
        Grid.SetColumn(closeBtn, 1);
        top.Children.Add(closeBtn);
        sp.Children.Add(top);

        var catCombo = new ComboBox { Width = 210, ItemsSource = categories, SelectedItem = categories.Contains(gp.Category) ? gp.Category : categories.FirstOrDefault(), FontSize = 12 };
        sp.Children.Add(MakeSettingRow("gamepad", "Categoria do Jogo", "Define em qual pasta/categoria da biblioteca este jogo fica organizado.", catCombo));
        sp.Children.Add(new Border { Height = 1, Background = _pal.Divider });
        sp.Children.Add(MakeSettingRow("startup", "Auto-Boost ao Iniciar", "Ativa Modo Gamer + tema vermelho automaticamente ao abrir e restaura ao sair.", Gauges.CreateToggleSwitch(_pal, gp.AutoBoost, on => gp.AutoBoost = on, "Auto-Boost")));
        sp.Children.Add(new Border { Height = 1, Background = _pal.Divider });
        sp.Children.Add(MakeSettingRow("silence", "Silenciar Apps de Fundo (EcoQoS)", "Aplica EcoQoS em navegadores/apps ociosos durante a sessão do jogo.", Gauges.CreateToggleSwitch(_pal, gp.SilenceBackgroundEcoQoS, on => gp.SilenceBackgroundEcoQoS = on, "EcoQoS")));
        sp.Children.Add(new Border { Height = 1, Background = _pal.Divider });
        sp.Children.Add(MakeSettingRow("ram", "Otimizar Working Set antes de abrir", "Reduz memória ociosa de fundo sem tocar no cache do sistema.", Gauges.CreateToggleSwitch(_pal, gp.TrimMemoryOnLaunch, on => gp.TrimMemoryOnLaunch = on, "Trim RAM")));

        var btnRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        btnRow.Children.Add(MakePrimaryButton("save", "Salvar Perfil", () =>
        {
            if (catCombo.SelectedItem is string chosen) gp.Category = chosen;
            GameProfileManager.SaveProfile(gp);
            Notify($"Perfil '{gp.Name}' salvo na categoria '{gp.Category}'!");
            BuildShellAndDraw();
        }, capsule: true, height: 30, fontSize: 11.5));
        var openDir = MakeSecondaryButton("Abrir Pasta dos Perfis", () => LaunchExternal(GameProfileManager.ProfilesDir), 30, 11.5);
        openDir.Margin = new Thickness(8, 0, 0, 0);
        btnRow.Children.Add(openDir);
        sp.Children.Add(btnRow);

        var card = MakeCard(sp, new Thickness(14, 12, 14, 12));
        card.BorderBrush = _pal.Accent;
        card.Margin = new Thickness(0, 8, 0, 0);
        return card;
    }

    private async void LaunchGameProfile(GameProfile gp)
    {
        if (!File.Exists(gp.ExePath)) { Notify("Executável não encontrado: " + gp.ExePath); return; }

        bool tempActivated = false;
        if (gp.AutoBoost && !Engine.GamerModeActive)
        {
            var (ok, _) = await Task.Run(() => Engine.ActivateGamerExtremeMode(gp.SilenceBackgroundEcoQoS));
            tempActivated = ok;
            if (ok) { _theme = AppTheme.Gamer; BuildShellAndDraw(); }
        }
        if (gp.TrimMemoryOnLaunch)
            await Task.Run(() => ProcessManager.TrimIdleUserWorkingSets(new HashSet<int> { Process.GetCurrentProcess().Id }));

        gp.LaunchCount++;
        gp.LastPlayedUtc = DateTime.UtcNow.ToString("O");
        GameProfileManager.SaveProfile(gp);

        try
        {
            var proc = Process.Start(new ProcessStartInfo(gp.ExePath) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(gp.ExePath) });
            if (tempActivated && proc != null)
            {
                await Task.Run(() => { try { proc.WaitForExit(); } catch { } });
                await Task.Run(() => Engine.DeactivateGamerExtremeMode());
                _theme = _themeBeforeGamer == AppTheme.Gamer ? AppTheme.Dark : _themeBeforeGamer;
                BuildShellAndDraw();
                Notify($"Sessão de '{gp.Name}' encerrada. Plano de energia, EcoQoS e tema restaurados.");
            }
        }
        catch (Exception ex)
        {
            if (tempActivated) { await Task.Run(() => Engine.DeactivateGamerExtremeMode()); BuildShellAndDraw(); }
            Notify("Erro ao iniciar o jogo: " + ex.Message);
        }
    }

    private void ToggleGamerExtremeMode(bool activate)
    {
        if (activate)
        {
            if (!AskConfirm(
                "Ativar Modo Gamer: Desempenho Extremo?\n\n" +
                "• Toda a interface assume o tema vermelho Gamer em todas as abas\n" +
                "• Ativa plano Ignite Máximo (100% núcleos, Turbo Agressivo, PROCFREQMAX=0)\n" +
                "• Desativa PCIe ASPM e Suspensão Seletiva USB na tomada\n" +
                "• Aplica EcoQoS em apps de fundo não essenciais\n\n" +
                "100% reversível em 1 clique. O Windows pode solicitar autorização UAC.")) return;

            RunSingleTask("Ativar Modo Gamer: Desempenho Extremo", () =>
            {
                var (ok, msg) = Engine.ActivateGamerExtremeMode(true);
                if (ok && _gamerAutoRedTheme) Dispatcher.Invoke(() => { _theme = AppTheme.Gamer; });
                return new StepOutcome { Status = ok ? StepStatus.Applied : StepStatus.Failed, Message = msg };
            });
        }
        else
        {
            if (!AskConfirm("Desativar Modo Gamer e restaurar o plano de energia original, processos em EcoQoS e o tema anterior?")) return;
            RunSingleTask("Desativar Modo Gamer e Restaurar", () =>
            {
                var (ok, msg) = Engine.DeactivateGamerExtremeMode();
                if (ok) Dispatcher.Invoke(() =>
                {
                    _theme = _themeBeforeGamer == AppTheme.Gamer ? AppTheme.Dark : _themeBeforeGamer;
                    if (_page == AppPage.GamingMode) _page = AppPage.Dashboard;
                });
                return new StepOutcome { Status = ok ? StepStatus.Applied : StepStatus.Failed, Message = msg };
            });
        }
    }

    private Border MakeGamerHwCard(string iconKey, string title, bool isSemiSpeedo, out Action<double> updTach, out Action<IList<double>, double> updSpark, out TextBlock mainTxt, out TextBlock subTxt, out TextBlock guideTxt)
    {
        var sp = new StackPanel();
        var top = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        top.Children.Add(VectorIcons.Create(iconKey, _pal.Accent, 14));
        top.Children.Add(new TextBlock { Text = title, Foreground = _pal.TextPrimary, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(6, 0, 0, 0) });
        sp.Children.Add(top);

        var vizRow = new Grid { Margin = new Thickness(0, 2, 0, 6) };
        vizRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(62) });
        vizRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var (tachEl, tachFn) = Gauges.CreateGamerTachometer(_pal, isSemiSpeedo);
        updTach = tachFn;
        vizRow.Children.Add(tachEl);

        var (sparkEl, sparkFn) = Gauges.CreateSparkline(_pal, ThemePalette.C("#FF3B5C"), 48, true);
        updSpark = sparkFn;
        var sb = new Border { Background = ThemePalette.B("#17080D"), BorderBrush = ThemePalette.B("#3D1722"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(2), Child = sparkEl };
        Grid.SetColumn(sb, 1);
        vizRow.Children.Add(sb);
        sp.Children.Add(vizRow);

        mainTxt = new TextBlock { Text = "—", Foreground = _pal.TextPrimary, FontSize = 12.5, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis };
        subTxt = new TextBlock { Text = "Consultando…", Foreground = _pal.TextMuted, FontSize = 10, Margin = new Thickness(0, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        sp.Children.Add(mainTxt);
        sp.Children.Add(subTxt);

        guideTxt = new TextBlock { Text = "Aguardando leitura…", Foreground = _pal.TextSecondary, FontSize = 10, TextWrapping = TextWrapping.Wrap, LineHeight = 13.5 };
        if (_guides)
        {
            var gSp = new StackPanel();
            var gTop = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 2) };
            gTop.Children.Add(VectorIcons.Create("info", _pal.Accent, 11));
            gTop.Children.Add(new TextBlock { Text = "GUIA VISUAL", Foreground = _pal.TextPrimary, FontSize = 9.5, FontWeight = FontWeights.Bold, Margin = new Thickness(5, 0, 0, 0) });
            gSp.Children.Add(gTop);
            gSp.Children.Add(guideTxt);
            sp.Children.Add(new Border { Background = _pal.GuideBg, BorderBrush = _pal.GuideBorder, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 7, 0, 0), MinHeight = 46, Child = gSp });
        }
        return MakeCard(sp, new Thickness(11, 10, 11, 10));
    }

    private Border MakeGamerOptToggleCard(string iconKey, string title, string subtitle, bool isOn, Action<bool> onToggle)
    {
        var sp = new StackPanel();
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.Children.Add(VectorIcons.Create(iconKey, _pal.Accent, 14));
        var t = new TextBlock { Text = title, Foreground = _pal.TextPrimary, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        Grid.SetColumn(t, 1); top.Children.Add(t);
        var sw = Gauges.CreateToggleSwitch(_pal, isOn, onToggle, title);
        Grid.SetColumn(sw, 2); top.Children.Add(sw);
        sp.Children.Add(top);
        sp.Children.Add(new TextBlock { Text = subtitle, Foreground = _pal.TextMuted, FontSize = 10.5, Margin = new Thickness(0, 5, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
        return MakeCard(sp, new Thickness(11, 9, 11, 9), 9);
    }

    private Border MakeGamerOptActionCard(string iconKey, string title, string subtitle, string btnText, Action onClick)
    {
        var sp = new StackPanel();
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.Children.Add(VectorIcons.Create(iconKey, _pal.Accent, 14));
        var t = new TextBlock { Text = title, Foreground = _pal.TextPrimary, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        Grid.SetColumn(t, 1); top.Children.Add(t);
        var btn = MakeSecondaryButton(btnText, onClick, 22, 10.5);
        Grid.SetColumn(btn, 2); top.Children.Add(btn);
        sp.Children.Add(top);
        sp.Children.Add(new TextBlock { Text = subtitle, Foreground = _pal.TextMuted, FontSize = 10.5, Margin = new Thickness(0, 5, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
        return MakeCard(sp, new Thickness(11, 9, 11, 9), 9);
    }
}
