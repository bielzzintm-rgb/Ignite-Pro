using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static Engine;
using static Rules;

public partial class MainWindow
{
    // =========================================================================
    // 3. ENERGIA & CPU — LAYOUT: 2-COLUMN HARDWARE SPLIT (CORE MATRIX + POWER RACK)
    // =========================================================================
    private void BuildEnergyCpuPage()
    {
        var p = _snap.Power;
        _body.Children.Add(MakePageHeader(
            "Ignite Pro / Otimização / Energia & CPU",
            "Energia & Processador",
            "Topologia em tempo real dos núcleos lógicos e controle direto das políticas AC/DC via powrprof.dll.",
            MakePrimaryButton("startup", p.IsIgnitePlanActive ? "Restaurar Plano Original" : "Ativar Ignite Máximo",
                () => ToggleGamerExtremeMode(!p.IsIgnitePlanActive), capsule: _theme == AppTheme.Gamer, height: 38, fontSize: 13)));

        // Top Compact Hardware Banner Strip (Responsive 4 -> 2 -> 2)
        var kpiGrid = MakeResponsiveUniformGrid(4, 2, 2);
        kpiGrid.Margin = new Thickness(-4, 0, -4, 12);

        var k1 = MakeMiniKpi("Plano Ativo", p.ActiveSchemeName, p.IsIgnitePlanActive ? "Desempenho Máximo" : "Padrão do Windows", p.IsIgnitePlanActive);
        var k2 = MakeMiniKpi("Clock Dinâmico", FormatGhz(_snap.CpuLiveClockMhz), $"Base: {FormatGhz(_snap.CpuBaseClockMhz)} • {(_snap.IsBoostActive ? "Boost Ativo" : "Nominal")}", _snap.IsBoostActive);
        var k3 = MakeMiniKpi("Topologia CPU", $"{_snap.PhysicalCores}C / {_snap.LogicalProcessors}T", _snap.IsHybridCpu ? "Híbrida (P+E)" : _snap.CpuName, false);
        var k4 = MakeMiniKpi("Alimentação", p.IsOnAcPower ? "Na Tomada (AC)" : $"Bateria ({p.BatteryPercent}%)", "Política DC preservada", false);

        k1.Margin = new Thickness(4); k2.Margin = new Thickness(4); k3.Margin = new Thickness(4); k4.Margin = new Thickness(4);
        kpiGrid.Children.Add(k1); kpiGrid.Children.Add(k2); kpiGrid.Children.Add(k3); kpiGrid.Children.Add(k4);
        _body.Children.Add(kpiGrid);

        // Responsive 2-Column Split (stacks cleanly on compact windows!)
        var split = MakeResponsiveSplitGrid(56, 44);

        // Left: Live Core Matrix
        var leftSp = new StackPanel();
        var leftHead = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        leftHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        leftHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        leftHead.Children.Add(new TextBlock { Text = "Matriz de Processadores Lógicos (Tempo Real)", Foreground = _pal.TextPrimary, FontSize = 13.5, FontWeight = FontWeights.Bold });
        var parkBadge = MakeBadge($"{_snap.UnparkedCoreCount} ativos • {_snap.ParkedCoreCount} estacionados", accentStyle: _snap.ParkedCoreCount == 0);
        Grid.SetColumn(parkBadge, 1);
        leftHead.Children.Add(parkBadge);
        leftSp.Children.Add(leftHead);

        var coreMatrix = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 };
        leftSp.Children.Add(coreMatrix);

        var leftCard = MakeCard(leftSp, new Thickness(13, 12, 13, 12));
        PlaceInResponsiveSplit(split, leftCard, 0);

        // Right: Power Control Rack
        var rightSp = new StackPanel();
        rightSp.Children.Add(new TextBlock { Text = "Rack de Políticas de Energia (AC)", Foreground = _pal.TextPrimary, FontSize = 13.5, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 8) });

        rightSp.Children.Add(MakeCompactRackToggle("Desestacionar 100% Núcleos", $"CPMINCORES AC: {(p.CpMinCoresAc.HasValue ? p.CpMinCoresAc + "%" : "N/D")}", (p.CpMinCoresAc ?? 0) == 100, on =>
        {
            if (!p.IsIgnitePlanActive) { Notify("Ative o plano Ignite Máximo primeiro."); BuildShellAndDraw(); return; }
            RunSingleTask("CPMINCORES AC", () => Engine.Change("CPMINCORES", on ? "100" : "10", "Núcleos disponíveis na tomada"));
        }));
        rightSp.Children.Add(new Border { Height = 1, Background = _pal.Divider, Margin = new Thickness(0, 6, 0, 6) });

        rightSp.Children.Add(MakeCompactRackToggle("Turbo Boost Agressivo", $"PERFBOOSTMODE: {PowerEngine.BoostModeLabel(p.PerfBoostModeAc)}", (p.PerfBoostModeAc ?? 0) >= 2, on =>
        {
            if (!p.IsIgnitePlanActive) { Notify("Ative o plano Ignite Máximo primeiro."); BuildShellAndDraw(); return; }
            RunBatchTasks(new List<BatchStep>
            {
                new BatchStep { Id = "boost", Name = "Turbo Boost Agressivo", Work = () => Engine.Change("PERFBOOSTMODE", on ? "2" : "1", "Turbo Boost Agressivo (AC)") },
                new BatchStep { Id = "freq", Name = "Clock sem Limite (PROCFREQMAX=0)", DependsOnId = "boost", Work = () => Engine.Change("PROCFREQMAX", "0", "Clock Máximo sem Limite (AC)") }
            });
        }));
        rightSp.Children.Add(new Border { Height = 1, Background = _pal.Divider, Margin = new Thickness(0, 6, 0, 6) });

        rightSp.Children.Add(MakeCompactRackToggle("Desativar Economia PCIe ASPM", $"PCIe ASPM AC: {(p.PcieAspmAc == 0 ? "Desligado (Baixa Latência)" : "Economia Ativa")}", p.PcieAspmAc == 0, on =>
        {
            if (!p.IsIgnitePlanActive) { Notify("Ative o plano Ignite Máximo primeiro."); BuildShellAndDraw(); return; }
            RunSingleTask("PCIe ASPM AC", () => Engine.Change("PCIE_ASPM", on ? "0" : "2", "PCIe Link State Power Management"));
        }));
        rightSp.Children.Add(new Border { Height = 1, Background = _pal.Divider, Margin = new Thickness(0, 6, 0, 6) });

        rightSp.Children.Add(MakeCompactRackToggle("Desativar Suspensão USB", $"USB Suspend AC: {(p.UsbSuspendAc == 0 ? "Desligado (Periféricos)" : "Ativo")}", p.UsbSuspendAc == 0, on =>
        {
            if (!p.IsIgnitePlanActive) { Notify("Ative o plano Ignite Máximo primeiro."); BuildShellAndDraw(); return; }
            RunSingleTask("USB Selective Suspend AC", () => Engine.Change("USB_SUSPEND", on ? "0" : "1", "Suspensão Seletiva USB"));
        }));

        var toolBtn = MakeSecondaryButton("Abrir Opções de Energia (powercfg.cpl)", () => LaunchExternal("powercfg.cpl"), 28, 11.5);
        toolBtn.Margin = new Thickness(0, 12, 0, 0);
        rightSp.Children.Add(toolBtn);

        var rightCard = MakeCard(rightSp, new Thickness(13, 12, 13, 12));
        PlaceInResponsiveSplit(split, rightCard, 1);
        _body.Children.Add(split);

        _body.Children.Add(MakeVisualGuideBox("O Ignite Pro usa a API nativa powrprof.dll e lê o boost real via % Processor Performance (mesmo quando o Gerenciador de Tarefas do Windows 11 congela no clock base).", true, forceMandatory: true));

        _refreshCallbacks.Add(() =>
        {
            coreMatrix.Children.Clear();
            var cores = _snap.Cores;
            if (cores == null || cores.Count == 0)
            {
                for (int i = 0; i < Math.Min(12, _snap.LogicalProcessors); i++)
                    coreMatrix.Children.Add(MakeCoreTile($"0,{i}", _snap.CpuUsagePercent, _snap.CpuLiveClockMhz, false));
                return;
            }
            foreach (var c in cores.Take(16))
                coreMatrix.Children.Add(MakeCoreTile(c.Name, c.LoadPercent, c.FrequencyMhz, c.IsParked == true));
        });
    }

    private Border MakeMiniKpi(string label, string value, string sub, bool highlight)
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = label, Foreground = _pal.TextMuted, FontSize = 11 });
        sp.Children.Add(new TextBlock { Text = value, Foreground = highlight ? _pal.Accent : _pal.TextPrimary, FontSize = 16, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 2, 0, 2), TextTrimming = TextTrimming.CharacterEllipsis });
        sp.Children.Add(new TextBlock { Text = sub, Foreground = _pal.TextMuted, FontSize = 10.5, TextTrimming = TextTrimming.CharacterEllipsis });
        var c = MakeCard(sp, new Thickness(12, 9, 12, 9), 9);
        if (highlight) c.BorderBrush = _pal.Accent;
        return c;
    }

    private Border MakeCoreTile(string name, double load, double mhz, bool parked)
    {
        var sp = new StackPanel();
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.Children.Add(new TextBlock { Text = "CPU " + name, Foreground = _pal.TextSecondary, FontSize = 10.5, FontWeight = FontWeights.SemiBold });
        var pct = new TextBlock { Text = Percent(load), Foreground = _pal.Accent, FontSize = 11, FontWeight = FontWeights.Bold };
        Grid.SetColumn(pct, 1);
        top.Children.Add(pct);
        sp.Children.Add(top);

        var track = new Border { Height = 5, CornerRadius = new CornerRadius(2.5), Background = _pal.TrackBg, Margin = new Thickness(0, 5, 0, 5), ClipToBounds = true };
        double fillW = double.IsNaN(load) ? 4 : Math.Max(4, Math.Min(140, 125 * load / 100.0));
        track.Child = new Border { HorizontalAlignment = HorizontalAlignment.Left, Width = fillW, CornerRadius = new CornerRadius(2.5), Background = _pal.PrimaryGrad };
        sp.Children.Add(track);

        sp.Children.Add(new TextBlock { Text = $"{FormatGhz(mhz)} • {(parked ? "Estac." : "Ativo")}", Foreground = _pal.TextMuted, FontSize = 9.5, TextTrimming = TextTrimming.CharacterEllipsis });
        return new Border
        {
            Background = _pal.SubSurfaceBg,
            BorderBrush = _pal.Border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(8, 6, 8, 6),
            Margin = new Thickness(3),
            Child = sp
        };
    }

    private Grid MakeCompactRackToggle(string title, string sub, bool isOn, Action<bool> onToggle)
    {
        var g = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        txt.Children.Add(new TextBlock { Text = title, Foreground = _pal.TextPrimary, FontSize = 12.5, FontWeight = FontWeights.SemiBold });
        txt.Children.Add(new TextBlock { Text = sub, Foreground = _pal.TextMuted, FontSize = 11, Margin = new Thickness(0, 1, 0, 0) });
        g.Children.Add(txt);
        var sw = Gauges.CreateToggleSwitch(_pal, isOn, onToggle, title);
        Grid.SetColumn(sw, 1);
        g.Children.Add(sw);
        return g;
    }

    // =========================================================================
    // 4. MEMORY CLEANER — REAL STANDBY + WORKING SET CLEANER (NtSetSystemInformation)
    // =========================================================================
    private string _lastMemoryCleanSummary = "";

    private async void BuildMemoryCleanerPage()
    {
        int gen = _generation;

        Action runDeepMemoryClean = () =>
        {
            if (!AskConfirm(
                "Executar Limpeza Completa de Memória RAM agora?\n\n" +
                "• Limpa o Standby Cache (memória em espera), Modified Page List, Cache de Arquivos do Sistema e Working Sets ociosos.\n" +
                "• Utiliza exclusivamente a API nativa NtSetSystemInformation (mesmo método do ISLC / RAMMap / Mem Reduct, sem driver de kernel).\n" +
                "• O Windows solicitará autorização UAC para habilitar SeProfileSingleProcessPrivilege.",
                "Ignite Pro • Limpar Memória RAM", "Limpar Memória Agora")) return;

            RunSingleTask("Limpeza Profunda de Memória (Standby + Working Sets)", () =>
            {
                var res = MemoryCleanerEngine.RunFullCleanWithReport("full");
                _lastMemoryCleanSummary = res.Summary;
                return new StepOutcome { Status = StepStatus.Applied, Message = $"Standby liberado: {res.StandbyFreedMb / 1024.0:F2} GB • RAM Disponível: {res.AfterAvailableMb / 1024.0:F2} GB." };
            });
        };

        var headerBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var wsBtn = MakeSecondaryButton("Otimizar Working Set", () =>
        {
            if (AskConfirm("Solicitar redução rápida do Working Set de aplicativos ociosos da sua sessão (sem UAC)?", "Ignite Pro • Otimizar Working Set", "Otimizar"))
            {
                var (cnt, mb) = ProcessManager.TrimIdleUserWorkingSets(new HashSet<int> { Process.GetCurrentProcess().Id });
                NotifySuccess($"Otimização concluída!\n\n• {cnt} aplicativo(s) ajustados\n• ~{mb:F1} MB de Working Set reduzidos.", "Ignite Pro • Working Set");
                BuildShellAndDraw();
            }
        }, 38, 12, iconKey: "pulse");
        wsBtn.Margin = new Thickness(0, 0, 8, 0);
        headerBtns.Children.Add(wsBtn);
        headerBtns.Children.Add(MakePrimaryButton("broom", "Limpar Memória", runDeepMemoryClean, capsule: _theme == AppTheme.Gamer, height: 38, fontSize: 13));

        _body.Children.Add(MakePageHeader(
            "Ignite Pro / Otimização / Memory Cleaner",
            "Memory Cleaner & RAM",
            "Limpeza real de Standby Cache, Modified List e Working Sets via API nativa do Windows — libere gigabytes presos em espera.",
            headerBtns));

        // Hero Segmented Memory Composition Card
        double total = Math.Max(0.1, _snap.RamTotalGb);
        double used = Math.Max(0, _snap.RamUsedGb);
        double standby = double.IsNaN(_snap.RamStandbyGb) ? 0 : Math.Min(_snap.RamAvailableGb, _snap.RamStandbyGb);
        double free = Math.Max(0, total - used - standby);

        var heroSp = new StackPanel();
        var heroTop = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        heroTop.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        heroTop.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        heroTop.Children.Add(new TextBlock { Text = $"Alocação em Tempo Real — {used:F1} GB ativos de {total:F0} GB ({Percent(_snap.RamUsagePercent)})", Foreground = _pal.TextPrimary, FontSize = 15, FontWeight = FontWeights.Bold });
        var pressBadge = MakeBadge($"Standby em espera: {standby:F1} GB • {(double.IsNaN(_snap.MemoryPagesPerSec) ? "—" : _snap.MemoryPagesPerSec.ToString("0") + " pág/s")}", accentStyle: standby > 3.0 || _snap.RamUsagePercent > 80);
        Grid.SetColumn(pressBadge, 1);
        heroTop.Children.Add(pressBadge);
        heroSp.Children.Add(heroTop);

        // Segmented Proportional Bar (3 colored segments!)
        var segBar = new Grid { Height = 20, ClipToBounds = true };
        segBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(1, used), GridUnitType.Star) });
        segBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.5, standby), GridUnitType.Star) });
        segBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.5, free), GridUnitType.Star) });

        var segUsed = new Border { Background = _pal.Accent, CornerRadius = new CornerRadius(6, 0, 0, 6) };
        var segStandby = new Border { Background = _pal.Violet, Opacity = 0.85 };
        var segFree = new Border { Background = _pal.TrackBg, CornerRadius = new CornerRadius(0, 6, 6, 0) };
        Grid.SetColumn(segUsed, 0); Grid.SetColumn(segStandby, 1); Grid.SetColumn(segFree, 2);
        segBar.Children.Add(segUsed); segBar.Children.Add(segStandby); segBar.Children.Add(segFree);
        heroSp.Children.Add(segBar);

        // Legend + Quick Cleaner Modes Row
        var legend = new WrapPanel { Margin = new Thickness(0, 10, 0, 10) };
        legend.Children.Add(MakeLegendDot(_pal.Accent, $"Em Uso Ativo: {used:F1} GB"));
        legend.Children.Add(MakeLegendDot(_pal.Violet, $"Standby Cache: {standby:F1} GB"));
        legend.Children.Add(MakeLegendDot(_pal.TrackBg, $"Livre Imediato: {free:F1} GB"));
        heroSp.Children.Add(legend);

        var modeGrid = MakeResponsiveUniformGrid(3, 3, 1);
        modeGrid.Margin = new Thickness(-3, 0, -3, 0);

        var m1 = MakeMemoryActionTile("Limpar Memória Completa", "Standby + Modified + Working Sets + Cache", "broom", true, runDeepMemoryClean);
        var m2 = MakeMemoryActionTile("Purgar Apenas Standby Cache", "Estilo ISLC • Elimina stuttering em jogos", "ram", false, () =>
        {
            if (!AskConfirm("Purgar a Standby List (memória em espera) via NtSetSystemInformation?\n\nO Windows solicitará autorização UAC.", "Ignite Pro • Purgar Standby List", "Purgar Standby")) return;
            RunSingleTask("Purgar Standby List", () =>
            {
                var res = MemoryCleanerEngine.RunFullCleanWithReport("standby");
                _lastMemoryCleanSummary = res.Summary;
                return new StepOutcome { Status = StepStatus.Applied, Message = $"Standby liberado: {res.StandbyFreedMb / 1024.0:F2} GB." };
            });
        });
        var m3 = MakeMemoryActionTile("Otimizar Working Set", "Rápido, sem UAC • Reduz RAM de apps ociosos", "pulse", false, () =>
        {
            var (cnt, mb) = ProcessManager.TrimIdleUserWorkingSets(new HashSet<int> { Process.GetCurrentProcess().Id });
            NotifySuccess($"Working Set reduzido em {cnt} app(s) (~{mb:F1} MB).", "Ignite Pro • Working Set");
            BuildShellAndDraw(preserveScroll: true);
        });
        m1.Margin = new Thickness(3); m2.Margin = new Thickness(3); m3.Margin = new Thickness(3);
        modeGrid.Children.Add(m1); modeGrid.Children.Add(m2); modeGrid.Children.Add(m3);
        heroSp.Children.Add(modeGrid);

        var heroCard = MakeCard(heroSp, new Thickness(16, 14, 16, 14));
        heroCard.Margin = new Thickness(0, 0, 0, 12);
        _body.Children.Add(heroCard);

        // NATIVE ISLC + HIGH-PRECISION TIMER RESOLUTION (0.50 ms) PANEL!
        _body.Children.Add(BuildNativeIslcCard());

        // Ranked Top Consumers with Proportional Inline Bars
        var rankHead = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        rankHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        rankHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        rankHead.Children.Add(new TextBlock { Text = "Maiores Consumidores de Memória Privada", Foreground = _pal.TextPrimary, FontSize = 14, FontWeight = FontWeights.Bold });
        var goProc = MakeSecondaryButton("Abrir Gerenciador de Processos →", () => Navigate(AppPage.Processes), 26, 11);
        Grid.SetColumn(goProc, 1);
        rankHead.Children.Add(goProc);
        _body.Children.Add(rankHead);

        var rankList = new StackPanel();
        rankList.Children.Add(new TextBlock { Text = "Calculando consumo por aplicativo…", Foreground = _pal.TextMuted, FontSize = 12, Margin = new Thickness(4, 8, 4, 8) });
        _body.Children.Add(MakeCard(rankList, new Thickness(14, 8, 14, 8)));
        _body.Children.Add(MakeVisualGuideBox("Standby Cache mantém arquivos recentes em RAM para carregamento instantâneo e é liberado automaticamente pelo Windows quando um jogo precisa de memória.", true, forceMandatory: true));

        var procs = await ProcessManager.CollectAsync();
        if (gen != _generation) return;

        rankList.Children.Clear();
        var top8 = procs.GroupBy(x => x.Name).Select(g => new
        {
            Name = g.Key,
            Instances = g.Count(),
            PrivMB = g.Sum(i => i.PrivateBytesMB),
            WsMB = g.Sum(i => i.WorkingSetMB),
            FirstId = g.OrderByDescending(i => i.PrivateBytesMB).First().Identity
        }).OrderByDescending(x => x.PrivMB).Take(8).ToList();

        double maxMB = Math.Max(100, top8.FirstOrDefault()?.PrivMB ?? 500);
        bool first = true;
        foreach (var item in top8)
        {
            if (!first) rankList.Children.Add(new Border { Height = 1, Background = _pal.Divider, Margin = new Thickness(0, 4, 0, 4) });
            first = false;
            var row = new Grid { Height = 34 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            row.Children.Add(new TextBlock
            {
                Text = item.Instances > 1 ? $"{item.Name} ({item.Instances})" : item.Name,
                Foreground = _pal.TextPrimary,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            var barHost = new Border { Height = 8, CornerRadius = new CornerRadius(4), Background = _pal.TrackBg, Margin = new Thickness(10, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center, ClipToBounds = true };
            barHost.Child = new Border { HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(10, 340 * item.PrivMB / maxMB), CornerRadius = new CornerRadius(4), Background = _pal.PrimaryGrad };
            Grid.SetColumn(barHost, 1);
            row.Children.Add(barHost);

            var mbTxt = new TextBlock { Text = $"{item.PrivMB:0} MB priv. ({item.WsMB:0} MB res.)", Foreground = _pal.TextMuted, FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(mbTxt, 2);
            row.Children.Add(mbTxt);

            var pid = item.FirstId;
            var btn = MakeSecondaryButton("Inspecionar", () => { _selectedProcId = pid; Navigate(AppPage.Processes); }, 24, 11);
            Grid.SetColumn(btn, 3);
            row.Children.Add(btn);
            rankList.Children.Add(row);
        }
    }

    private Border BuildNativeIslcCard()
    {
        var cfg = IslcTimerEngine.Config;
        var st = IslcTimerEngine.GetStatus();
        bool globalTimerOn = AntiStutterEngine.ReadState("stutter_global_timer") == "1";

        var sp = new StackPanel();
        var headSplit = MakeResponsiveSplitGrid(68, 32);
        headSplit.Margin = new Thickness(0, 0, 0, 10);

        var hl = new StackPanel();
        var hTop = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        hTop.Children.Add(VectorIcons.Create("pulse", _pal.Accent, 17));
        hTop.Children.Add(new TextBlock
        {
            Text = "ISLC Nativo & Timer Resolution (0.50 ms)",
            Foreground = _pal.TextPrimary,
            FontSize = 14.5,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(7, 0, 8, 0)
        });
        hTop.Children.Add(MakeBadge(st.MonitorRunning ? $"ATIVO • Timer {st.CurrentTimerMs:0.000} ms" : $"Parado • Atual {st.CurrentTimerMs:0.000} ms", accentStyle: st.MonitorRunning));
        hl.Children.Add(hTop);
        hl.Children.Add(new TextBlock
        {
            Text = $"Replica o Intelligent Standby List Cleaner (ISLC) nativamente via ntdll.dll — sem driver! Limpezas: {st.PurgeCount} • Última: {st.LastPurgeTime}.",
            Foreground = _pal.TextMuted,
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 3, 0, 0)
        });
        PlaceInResponsiveSplit(headSplit, hl, 0);

        var hr = new WrapPanel { HorizontalAlignment = IsCompactViewport ? HorizontalAlignment.Left : HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var startStopBtn = st.MonitorRunning
            ? MakeSecondaryButton("Parar ISLC & Timer", () => { IslcTimerEngine.StopMonitor(); BuildShellAndDraw(preserveScroll: true); }, 34, 12, iconKey: "stop", variant: "danger")
            : MakePrimaryButton("play", "Iniciar ISLC (0.50 ms)", () => { IslcTimerEngine.StartMonitor(cfg); BuildShellAndDraw(preserveScroll: true); }, capsule: true, height: 34, fontSize: 12);
        hr.Children.Add(startStopBtn);
        PlaceInResponsiveSplit(headSplit, hr, 1);
        sp.Children.Add(headSplit);

        // Editable ISLC Parameters Row (Responsive 4 -> 2 -> 1)
        var inputsGrid = MakeResponsiveUniformGrid(4, 2, 1);
        inputsGrid.Margin = new Thickness(-4, 0, -4, 8);

        TextBox MakeIslcNumField(string label, string initial, out Border host)
        {
            var fsp = new StackPanel();
            fsp.Children.Add(new TextBlock { Text = label, Foreground = _pal.TextMuted, FontSize = 10.5, Margin = new Thickness(0, 0, 0, 4) });
            var tb = new TextBox
            {
                Text = initial,
                Background = _pal.CardBg,
                Foreground = _pal.TextPrimary,
                CaretBrush = _pal.TextPrimary,
                BorderBrush = _pal.Border,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 4, 8, 4),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 12
            };
            fsp.Children.Add(tb);
            host = new Border
            {
                Background = _pal.SubSurfaceBg,
                BorderBrush = _pal.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(9, 7, 9, 7),
                Margin = new Thickness(4),
                Child = fsp
            };
            return tb;
        }

        var tbTimer = MakeIslcNumField("Timer Desejado (ms — ex.: 0.50)", cfg.WantedTimerMs.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), out var bTimer);
        var tbStandby = MakeIslcNumField("Standby mínimo p/ limpar (MB)", cfg.StandbyThresholdMb.ToString(), out var bStandby);
        var tbFree = MakeIslcNumField("RAM livre menor que (MB — 0=sempre)", cfg.FreeMemoryThresholdMb.ToString(), out var bFree);
        var tbPoll = MakeIslcNumField("Intervalo de checagem (ms)", cfg.PollIntervalMs.ToString(), out var bPoll);
        inputsGrid.Children.Add(bTimer); inputsGrid.Children.Add(bStandby); inputsGrid.Children.Add(bFree); inputsGrid.Children.Add(bPoll);
        sp.Children.Add(inputsGrid);

        var optRow = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 0, 4) };
        var saveApplyBtn = MakeSecondaryButton("Salvar & Aplicar Parâmetros", () =>
        {
            if (double.TryParse(tbTimer.Text.Replace(',', '.'), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double tms))
                cfg.WantedTimerMs = Math.Max(0.50, Math.Min(15.625, tms));
            if (int.TryParse(tbStandby.Text, out int sb)) cfg.StandbyThresholdMb = Math.Max(64, sb);
            if (int.TryParse(tbFree.Text, out int fr)) cfg.FreeMemoryThresholdMb = Math.Max(0, fr);
            if (int.TryParse(tbPoll.Text, out int pl)) cfg.PollIntervalMs = Math.Max(1000, Math.Min(10000, pl));
            IslcTimerEngine.SaveConfig(cfg);
            if (st.MonitorRunning) IslcTimerEngine.StartMonitor(cfg);
            NotifySuccess($"Configuração ISLC salva! Timer: {cfg.WantedTimerMs:0.00} ms • Standby ≥ {cfg.StandbyThresholdMb} MB • Livre < {cfg.FreeMemoryThresholdMb} MB.", "Ignite Pro • ISLC Nativo");
            BuildShellAndDraw(preserveScroll: true);
        }, 30, 11.5, iconKey: "save", variant: "accent");
        saveApplyBtn.Margin = new Thickness(0, 2, 10, 4);
        optRow.Children.Add(saveApplyBtn);

        var preset050 = MakeSecondaryButton("Preset 0.50 ms + Metade RAM", () =>
        {
            cfg.WantedTimerMs = 0.50;
            cfg.StandbyThresholdMb = 1024;
            cfg.FreeMemoryThresholdMb = (int)IslcTimerEngine.GetRecommendedHalfRamMb();
            IslcTimerEngine.SaveConfig(cfg);
            BuildShellAndDraw(preserveScroll: true);
        }, 30, 11.5);
        preset050.Margin = new Thickness(0, 2, 10, 4);
        optRow.Children.Add(preset050);

        var gtBtn = MakeSecondaryButton(globalTimerOn ? "✓ GlobalTimer Win 11: ON" : "Ativar GlobalTimer Win 11", () =>
        {
            RunSingleTask("GlobalTimerResolutionRequests (Win 11)", () => Engine.Change("stutter_global_timer", globalTimerOn ? "0" : "1", "Registro: GlobalTimerResolutionRequests"));
        }, 30, 11.5, variant: globalTimerOn ? "success" : "default");
        gtBtn.Margin = new Thickness(0, 2, 0, 4);
        optRow.Children.Add(gtBtn);
        sp.Children.Add(optRow);

        sp.Children.Add(new Border { Height = 1, Background = _pal.Divider, Margin = new Thickness(0, 4, 0, 4) });
        sp.Children.Add(MakeCompactRackToggle("Iniciar ISLC & Timer 0.50 ms automaticamente com o Modo Gamer",
            $"Resolução de hardware suportada: {st.MaxTimerMs:0.000} ms – {st.MinTimerMs:0.000} ms • Restaura automaticamente ao sair.",
            cfg.AutoStartWithGamerMode, on => { cfg.AutoStartWithGamerMode = on; IslcTimerEngine.SaveConfig(cfg); }));

        var card = MakeCard(sp, new Thickness(15, 12, 15, 10));
        card.BorderBrush = st.MonitorRunning ? _pal.Accent : _pal.Border;
        card.Margin = new Thickness(0, 0, 0, 12);
        return card;
    }

    private StackPanel MakeLegendDot(Brush color, string text)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 18, 4), VerticalAlignment = VerticalAlignment.Center };
        sp.Children.Add(new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = color, Margin = new Thickness(0, 0, 6, 0) });
        sp.Children.Add(new TextBlock { Text = text, Foreground = _pal.TextSecondary, FontSize = 11.5 });
        return sp;
    }

    private Border MakeMemoryActionTile(string title, string sub, string iconKey, bool highlight, Action onClick)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var icoWrap = new Border
        {
            Width = 30,
            Height = 30,
            CornerRadius = new CornerRadius(8),
            Background = highlight ? _pal.NavActiveBg : _pal.CardBg,
            BorderBrush = highlight ? _pal.Accent : _pal.Border,
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 9, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = VectorIcons.Create(iconKey, _pal.Accent, 15)
        };
        g.Children.Add(icoWrap);

        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        sp.Children.Add(new TextBlock { Text = title, Foreground = _pal.TextPrimary, FontSize = 12, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis });
        sp.Children.Add(new TextBlock { Text = sub, Foreground = _pal.TextMuted, FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 0) });
        Grid.SetColumn(sp, 1);
        g.Children.Add(sp);

        var tile = new Border
        {
            Background = _pal.SubSurfaceBg,
            BorderBrush = highlight ? _pal.Accent : _pal.Border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(10, 8, 10, 8),
            Cursor = System.Windows.Input.Cursors.Hand,
            Child = g
        };
        tile.MouseEnter += (s, e) => tile.BorderBrush = _pal.Accent;
        tile.MouseLeave += (s, e) => tile.BorderBrush = highlight ? _pal.Accent : _pal.Border;
        tile.MouseLeftButtonUp += (s, e) => { if (!_busy) onClick(); };
        return tile;
    }

    // =========================================================================
    // 5. DISK OPTIMIZER — LAYOUT: MULTI-DRIVE STORAGE BENTO + 2-COL CLEANUP SPLIT
    // =========================================================================
    private List<DiskCleanupCategory> _cleanupCats;

    private async void BuildDiskOptimizerPage()
    {
        int gen = _generation;
        Action cleanSelected = () =>
        {
            if (_cleanupCats == null) return;
            var sel = _cleanupCats.Where(c => c.Selected).ToList();
            if (sel.Count == 0) { Notify("Marque pelo menos uma categoria antes de limpar."); return; }
            long est = sel.Sum(c => c.BytesEstimate);
            if (!AskConfirm("Confirmar exclusão permanente das categorias selecionadas?\n\n" +
                            string.Join("\n", sel.Select(c => $"• {c.Name} ({c.SizeFormatted} • {c.FileCount} arquivos)")) +
                            $"\n\nTotal estimado: {DiskCleanupCategory.FormatSize(est)}\nAviso: Exclusão definitiva (irreversível). Links simbólicos e pastas pessoais são ignorados."))
                return;

            var steps = sel.Select(cat => new BatchStep
            {
                Id = cat.Id,
                Name = "Limpar " + cat.Name,
                Work = () =>
                {
                    var (del, freed, skip) = TelemetryEngine.CleanCategorySafe(cat);
                    var entry = Engine.Journal.RecordIntent("disk:" + cat.Id, "cleanup", "Limpeza de Disco • " + cat.Name, "Bytes", est.ToString(), freed.ToString(), "User", "", 0, irreversible: true);
                    Engine.Journal.Complete(entry, $"{del} arquivos ({DiskCleanupCategory.FormatSize(freed)})", "Irreversível");
                    return new StepOutcome { Status = StepStatus.Applied, Message = $"{del} removidos ({DiskCleanupCategory.FormatSize(freed)}), {skip} ignorados/em uso." };
                }
            }).ToList();
            RunBatchTasks(steps);
        };

        _body.Children.Add(MakePageHeader(
            "Ignite Pro / Otimização / Disk Optimizer",
            "Armazenamento & Limpeza",
            "Visão de todas as unidades conectadas e limpeza segura de temporários com proteção contra links simbólicos.",
            MakePrimaryButton("broom", "Limpar selecionados", cleanSelected, capsule: _theme == AppTheme.Gamer, height: 38, fontSize: 13)));

        // Top Multi-Drive Bento Grid
        _body.Children.Add(new TextBlock { Text = "Unidades Conectadas", Foreground = _pal.TextPrimary, FontSize = 14, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 8) });
        var drives = _snap.Drives != null && _snap.Drives.Count > 0 ? _snap.Drives : new List<DriveSummary>();
        var drvGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        int cols = Math.Max(1, Math.Min(3, drives.Count));
        for (int i = 0; i < cols; i++) drvGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        for (int i = 0; i < Math.Min(3, drives.Count); i++)
        {
            var d = drives[i];
            var dsp = new StackPanel();
            var dTop = new Grid();
            dTop.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            dTop.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var leftT = new StackPanel { Orientation = Orientation.Horizontal };
            leftT.Children.Add(VectorIcons.Create("disk", _pal.Accent, 15));
            leftT.Children.Add(new TextBlock { Text = $"{d.Name} ({d.Label})", Foreground = _pal.TextPrimary, FontSize = 13.5, FontWeight = FontWeights.Bold, Margin = new Thickness(7, 0, 0, 0) });
            dTop.Children.Add(leftT);
            var fmt = MakeBadge(d.Format);
            Grid.SetColumn(fmt, 1);
            dTop.Children.Add(fmt);
            dsp.Children.Add(dTop);

            dsp.Children.Add(new TextBlock { Text = $"{d.FreeGb:F1} GB livres de {d.TotalGb:F0} GB", Foreground = _pal.TextSecondary, FontSize = 12, Margin = new Thickness(0, 6, 0, 6) });
            var bar = new Border { Height = 7, CornerRadius = new CornerRadius(3.5), Background = _pal.TrackBg, ClipToBounds = true };
            bar.Child = new Border { HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(8, 260 * d.UsedPercent / 100.0), CornerRadius = new CornerRadius(3.5), Background = _pal.PrimaryGrad };
            dsp.Children.Add(bar);
            dsp.Children.Add(new TextBlock { Text = $"{d.DriveTypeText} • {d.UsedPercent:F0}% ocupado", Foreground = _pal.TextMuted, FontSize = 10.5, Margin = new Thickness(0, 5, 0, 0) });

            var dc = MakeCard(dsp, new Thickness(13, 11, 13, 11));
            dc.Margin = new Thickness(i == 0 ? 0 : 5, 0, i == cols - 1 ? 0 : 5, 0);
            Grid.SetColumn(dc, i);
            drvGrid.Children.Add(dc);
        }
        _body.Children.Add(drvGrid);

        // Bottom 2-Column Split: Left (65%) Temp Categories | Right (35%) Native Windows Maintenance Tools
        var split = new Grid();
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(65, GridUnitType.Star) });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(35, GridUnitType.Star) });

        var catList = new StackPanel();
        var recHeader = new TextBlock { Text = "Categorias de Limpeza Segura (calculando…)", Foreground = _pal.TextPrimary, FontSize = 13.5, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 8) };
        catList.Children.Add(recHeader);
        var catRows = new StackPanel();
        catRows.Children.Add(new TextBlock { Text = "Escaneando arquivos temporários (reparse points bloqueados)…", Foreground = _pal.TextMuted, FontSize = 12, Margin = new Thickness(0, 8, 0, 8) });
        catList.Children.Add(catRows);
        var leftCard = MakeCard(catList, new Thickness(14, 12, 14, 12));
        leftCard.Margin = new Thickness(0, 0, 8, 0);
        Grid.SetColumn(leftCard, 0);
        split.Children.Add(leftCard);

        var maintSp = new StackPanel();
        maintSp.Children.Add(new TextBlock { Text = "Manutenção Nativa (TRIM / SSD)", Foreground = _pal.TextPrimary, FontSize = 13.5, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 6) });
        maintSp.Children.Add(new TextBlock { Text = "Para preservar a vida útil de SSDs NVMe/SATA, o comando TRIM e a desfragmentação de HDD são delegados ao utilitário oficial do Windows.", Foreground = _pal.TextMuted, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });

        var b1 = MakeSecondaryButton("Otimizar Unidades (TRIM / HDD)", () => LaunchExternal("dfrgui.exe"), 30, 11.5);
        b1.Margin = new Thickness(0, 0, 0, 7);
        var b2 = MakeSecondaryButton("Limpeza de Disco do Windows", () => LaunchExternal("cleanmgr.exe"), 30, 11.5);
        b2.Margin = new Thickness(0, 0, 0, 7);
        var b3 = MakeSecondaryButton("Sensor de Armazenamento", () => LaunchExternal("ms-settings:storagesense"), 30, 11.5);
        maintSp.Children.Add(b1); maintSp.Children.Add(b2); maintSp.Children.Add(b3);
        maintSp.Children.Add(MakeVisualGuideBox("Exclusão de temporários é permanente e não participa da reversão do Histórico.", false, forceMandatory: true));

        var rightCard = MakeCard(maintSp, new Thickness(14, 12, 14, 12));
        rightCard.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(rightCard, 1);
        split.Children.Add(rightCard);
        _body.Children.Add(split);

        _cleanupCats = await Task.Run(() => TelemetryEngine.ScanCleanupCategories());
        if (gen != _generation) return;

        long totalBytes = _cleanupCats.Sum(c => c.BytesEstimate);
        recHeader.Text = $"Categorias de Limpeza Segura — {DiskCleanupCategory.FormatSize(totalBytes)} recuperáveis";
        catRows.Children.Clear();
        bool first = true;
        foreach (var cat in _cleanupCats)
        {
            if (!first) catRows.Children.Add(new Border { Height = 1, Background = _pal.Divider });
            first = false;
            var item = cat;
            catRows.Children.Add(MakeSettingRow("broom", item.Name, $"{item.SizeFormatted} • {item.FileCount} arquivo(s) • {item.Description}",
                Gauges.CreateToggleSwitch(_pal, item.Selected, on => item.Selected = on, item.Name), titleWidth: 210));
        }
    }
}
