using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

public partial class MainWindow
{
    // =========================================================================
    // SUB-ABA GAMING MODE: ANTI-STUTTER (VALORANT / AMD / 1% LOW) & REGISTRO PRO
    // =========================================================================
    private AntiStutterSnapshot _cachedAntiStutter;

    private async Task BuildAntiStutterSubTabAsync(int gen)
    {
        if (_cachedAntiStutter == null)
        {
            _body.Children.Add(MakeCard(new TextBlock
            {
                Text = "Diagnosticando registro do Windows, GPU AMD, MMCSS, Hibernação, Timer e configurações do Valorant…",
                Foreground = _pal.TextMuted,
                FontSize = 12,
                Margin = new Thickness(4, 10, 4, 10)
            }));
            var s = await Task.Run(() => AntiStutterEngine.ReadSnapshot());
            if (gen != _generation) return;
            _cachedAntiStutter = s;
            BuildShellAndDraw(preserveScroll: true);
            return;
        }

        var st = _cachedAntiStutter;
        double ramGb = _snap?.RamTotalGb > 1 ? _snap.RamTotalGb : 16;
        uint exactSvcHostKb = AntiStutterEngine.ComputeExactSvcHostKbForRamGb(ramGb);

        // 1. Hero Action Card: 1-Click Safe Anti-Stutter Profile
        var heroSplit = MakeResponsiveSplitGrid(68, 32);
        var hLeft = new StackPanel();
        var hTop = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        hTop.Children.Add(VectorIcons.Create("zap", _pal.Accent, 18));
        hTop.Children.Add(new TextBlock
        {
            Text = "Central Anti-Stutter (1% Low / Valorant) & Registro Pro",
            Foreground = _pal.TextPrimary,
            FontSize = 15,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(8, 0, 8, 0),
            TextWrapping = TextWrapping.Wrap
        });
        hTop.Children.Add(MakeBadge("100% Reversível • Seguro p/ Vanguard", accentStyle: true));
        hLeft.Children.Add(hTop);
        hLeft.Children.Add(new TextBlock
        {
            Text = "Corrige as causas reais de microtravamentos no Windows 11 (MPO, AMD Shader Cache/ULPS, MMCSS, Hibernação, Timer Global 0.50ms, PROCTHROTTLEMIN=5%, TCP Nagle e Registro).",
            Foreground = _pal.TextMuted,
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 0)
        });
        PlaceInResponsiveSplit(heroSplit, hLeft, 0);

        var hBtns = new WrapPanel { HorizontalAlignment = IsCompactViewport ? HorizontalAlignment.Left : HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var applyAllBtn = MakePrimaryButton("flame", "Aplicar Perfil Anti-Stutter", () => ApplyRecommendedAntiStutterProfile(st), capsule: true, height: 36, fontSize: 12);
        applyAllBtn.Margin = new Thickness(0, 0, 6, 4);
        hBtns.Children.Add(applyAllBtn);
        var refBtn = MakeSecondaryButton("Reescanear", () => { _cachedAntiStutter = null; BuildShellAndDraw(preserveScroll: true); }, 36, 11.5, iconKey: "refresh");
        refBtn.Margin = new Thickness(0, 0, 0, 4);
        hBtns.Children.Add(refBtn);
        PlaceInResponsiveSplit(heroSplit, hBtns, 1);

        var heroCard = MakeCard(heroSplit, new Thickness(15, 12, 15, 12));
        heroCard.BorderBrush = _pal.Accent;
        heroCard.Margin = new Thickness(0, 0, 0, 12);
        _body.Children.Add(heroCard);

        // 2. Valorant Live Inspector Card (if Valorant config is detected!)
        if (st.Valorant != null && st.Valorant.Found)
        {
            var vSp = new StackPanel();
            var vHead = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 6) };
            vHead.Children.Add(VectorIcons.Create("gamepad", _pal.Accent, 16));
            vHead.Children.Add(new TextBlock { Text = "Diagnóstico Valorant (Somente Leitura)", Foreground = _pal.TextPrimary, FontSize = 13.5, FontWeight = FontWeights.Bold, Margin = new Thickness(7, 0, 10, 0) });
            vHead.Children.Add(MakeBadge($"Monitor: {st.Valorant.MonitorRefreshHz} Hz • {st.Valorant.ResolutionX}×{st.Valorant.ResolutionY}", accentStyle: true));
            vSp.Children.Add(vHead);

            string fpsState = st.Valorant.FrameRateLimit == 0
                ? "FPS Destravado (0 — alto risco de gargalo de CPU e queda de 1% Low)"
                : $"Limite de FPS: {st.Valorant.FrameRateLimit:0} FPS";
            vSp.Children.Add(new TextBlock
            {
                Text = $"{fpsState} • V-Sync: {(st.Valorant.VSyncEnabled ? "Ligado" : "Desligado")} • Ajustes no Alto/Ultra: {st.Valorant.HighQualityCount}",
                Foreground = _pal.TextSecondary,
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 6)
            });

            foreach (var w in st.Valorant.Warnings)
            {
                vSp.Children.Add(new TextBlock { Text = "• " + w, Foreground = ThemePalette.B("#F59E0B"), FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 2) });
            }
            if (st.Valorant.Warnings.Count == 0)
            {
                vSp.Children.Add(new TextBlock { Text = "✓ Configurações de vídeo do Valorant estão equilibradas para baixa latência.", Foreground = ThemePalette.B("#22C55E"), FontSize = 11.5 });
            }

            var vBtns = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            var defBtn = MakeSecondaryButton("Excluir pasta Valorant no Defender →", () => Navigate(AppPage.Defender), 28, 11, iconKey: "shield", variant: "accent");
            defBtn.Margin = new Thickness(0, 0, 8, 4);
            vBtns.Children.Add(defBtn);
            var islcBtn = MakeSecondaryButton("Configurar ISLC & Timer 0.50 ms →", () => Navigate(AppPage.MemoryCleaner), 28, 11, iconKey: "ram");
            islcBtn.Margin = new Thickness(0, 0, 8, 4);
            vBtns.Children.Add(islcBtn);
            var ovbBtn = MakeSecondaryButton("CPU Overboost Pro (Ryzen/Intel) →", () => Navigate(AppPage.CpuOverboost), 28, 11, iconKey: "zap");
            ovbBtn.Margin = new Thickness(0, 0, 0, 4);
            vBtns.Children.Add(ovbBtn);
            vSp.Children.Add(vBtns);

            var vCard = MakeCard(vSp, new Thickness(14, 11, 14, 10));
            vCard.BorderBrush = st.Valorant.Warnings.Count > 0 ? ThemePalette.B("#F59E0B") : ThemePalette.B("#22C55E");
            vCard.Margin = new Thickness(0, 0, 0, 12);
            _body.Children.Add(vCard);
        }

        // 3. Graphics, AMD & Anti-Stutter Core Tweaks Card
        var gSp = new StackPanel();
        gSp.Children.Add(new TextBlock { Text = "Gráficos, Latência de Quadro (1% Low) & GPU", Foreground = _pal.TextPrimary, FontSize = 14, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 6) });

        void AddStutterToggle(StackPanel host, string icon, string title, string sub, bool isOn, string key, string label)
        {
            host.Children.Add(MakeSettingRow(icon, title, sub,
                Gauges.CreateToggleSwitch(_pal, isOn, on =>
                {
                    RunSingleTask(label, () =>
                    {
                        var r = Engine.Change(key, on ? "1" : "0", label);
                        _cachedAntiStutter = null;
                        return r;
                    });
                }, title), titleWidth: 225));
            host.Children.Add(new Border { Height = 1, Background = _pal.Divider });
        }

        AddStutterToggle(gSp, "gpu", "Desativar MPO (Multi-Plane Overlay)",
            "Define OverlayTestMode = 5 em DWM. Elimina microstutters clássicos de GPUs AMD/NVIDIA no Windows 11 (requer reinício).",
            st.MpoDisabled, "stutter_mpo_off", "Anti-Stutter: Desativar MPO (OverlayTestMode=5)");

        if (st.IsAmdGpu)
        {
            AddStutterToggle(gSp, "flame", "AMD Shader Cache: Sempre Ligado (32 00)",
                $"Detectada GPU AMD (chave {st.AmdGpuKey} • atual: {(string.IsNullOrEmpty(st.AmdShaderCacheHex) ? "Padrão" : st.AmdShaderCacheHex)}). Evita recompilação de shaders DX11/DXNavi no Valorant.",
                st.AmdShaderCacheAlwaysOn, "stutter_amd_shadercache", "Anti-Stutter: AMD Shader Cache Sempre Ligado (32 00)");

            AddStutterToggle(gSp, "zap", "Desativar AMD ULPS (Ultra-Low Power State)",
                "Define EnableUlps = 0 na GPU AMD. Evita engasgos quando a placa alterna estados de energia durante partidas.",
                st.AmdUlpsDisabled, "stutter_amd_ulps_off", "Anti-Stutter: Desativar AMD ULPS");
        }

        AddStutterToggle(gSp, "gamepad", "Modo de Jogo do Windows (Game Mode)",
            "Mantém AutoGameModeEnabled = 1 para priorizar threads de jogo e reduzir interferência de tarefas em segundo plano.",
            st.GameModeEnabled, "gamemode_win", "Anti-Stutter: Modo de Jogo do Windows");

        AddStutterToggle(gSp, "broadcast", "Desativar GameDVR / Captura em Fundo",
            "Impede o Windows de rodar gravação oculta em segundo plano durante jogos.",
            st.GameDvrDisabled, "debloat_gamedvr", "Anti-Stutter: Desativar GameDVR");

        // HAGS toggle
        gSp.Children.Add(MakeSettingRow("gpu", "Desativar HAGS (Agendamento GPU por Hardware)",
            $"Estado atual: {(st.HagsDisabled ? "Desativado (HwSchMode=1)" : "Ativado (HwSchMode=2)")}. Em RDNA2/OBS pode melhorar 1% Low; teste ambos (requer reinício).",
            Gauges.CreateToggleSwitch(_pal, st.HagsDisabled, on =>
            {
                RunSingleTask("HAGS (HwSchMode)", () =>
                {
                    var r = Engine.Change("live_hags", on ? "1" : "2", on ? "Anti-Stutter: Desativar HAGS (1)" : "Anti-Stutter: Ativar HAGS (2)");
                    _cachedAntiStutter = null;
                    return r;
                });
            }, "HAGS"), titleWidth: 225));
        gSp.Children.Add(new Border { Height = 1, Background = _pal.Divider });

        // GPU MSI Mode (estilo MSI_util_v3) + 1-Click Shader Cache Cleaner!
        if (!string.IsNullOrEmpty(st.PrimaryGpuPnpId))
        {
            AddStutterToggle(gSp, "zap", "GPU MSI Mode + Prioridade Alta (Estilo MSI_util_v3)",
                $"Placa: {st.PrimaryGpuName} • MSI: {(st.GpuMsiSupported ? "Ativo" : "Off")} • Prioridade Interrupção: {(st.GpuMsiHighPriority ? "Alta (3)" : "Padrão")}. Reduz latência DPC da GPU (requer reinício).",
                st.GpuMsiHighPriority, "stutter_gpu_msi_mode", "Anti-Stutter Pro: GPU MSI Mode Prioridade Alta");
        }

        AddStutterToggle(gSp, "gamepad", "Mouse 1:1 Raw Input (Aceleração OFF)",
            "Desativa 'Aprimorar precisão do ponteiro' no registro (MouseSpeed=0, Thresholds=0) para mira consistente no Valorant/CS2.",
            st.MouseRawInputClean, "stutter_mouse_raw", "Anti-Stutter Pro: Mouse 1:1 Raw Input (Aceleração OFF)");

        gSp.Children.Add(MakeSettingRow("broom", "Limpador de Cache de Shaders de GPU (AMD / DX / NVIDIA)",
            $"Cache atual detectado: {st.ShaderCacheSizeMb:0.0} MB (DxCache / D3DSCache / GLCache). Limpa shaders corrompidos após atualizar driver de vídeo (sem UAC).",
            MakeSecondaryButton("Limpar Shaders", () =>
            {
                var (cnt, mb) = AntiStutterEngine.CleanGpuShaderCaches();
                _cachedAntiStutter = null;
                NotifySuccess($"Limpeza concluída: {cnt} arquivo(s) de shader removidos ({mb:0.0} MB liberados). Na primeira partida o jogo recompilará os shaders limpos.", "Ignite Pro • Cache de Shaders");
                BuildShellAndDraw(preserveScroll: true);
            }, 30, 11.5, iconKey: "broom", variant: "accent"), titleWidth: 225));

        var gCard = MakeCard(gSp, new Thickness(15, 12, 15, 10));
        gCard.Margin = new Thickness(0, 0, 0, 12);
        _body.Children.Add(gCard);

        // 4. Registry Performance Tweaks Card (Hibernate OFF, SvcHost HEX Table, MMCSS, Win32PrioritySeparation, Global Timer, TCP Nagle, NTFS)
        var rSp = new StackPanel();
        rSp.Children.Add(new TextBlock { Text = "Editor de Registro — Máximo Desempenho (100% Reversível)", Foreground = _pal.TextPrimary, FontSize = 14, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 6) });

        AddStutterToggle(rSp, "power", "Desativar Hibernação & Fast Startup",
            "Executa 'powercfg /hibernate off' e HiberbootEnabled=0. Libera ~9–10 GB do SSD (hiberfil.sys) e evita bugs no Vanguard/drivers AMD.",
            st.HibernateDisabled, "stutter_hibernate_off", "Registro: Desativar Hibernação (powercfg /hibernate off)");

        AddStutterToggle(rSp, "pulse", "Global Timer Resolution Win 11 (ISLC 0.50ms)",
            "Define GlobalTimerResolutionRequests = 1 no kernel. Essencial no Windows 11 para o timer 0.50 ms valer globalmente no Valorant (requer reinício).",
            st.GlobalTimerEnabled, "stutter_global_timer", "Registro: GlobalTimerResolutionRequests = 1 (Win 11)");

        AddStutterToggle(rSp, "cpu", "MMCSS: Prioridade Máxima para Jogos",
            "SystemResponsiveness=10, NetworkThrottlingIndex=0xFFFFFFFF e Tasks\\Games (GPU Priority=8, Priority=6, Scheduling Category=High).",
            st.MmcssOptimized, "stutter_mmcss_gaming", "Registro: MMCSS Prioridade Máxima de Jogos");

        // Win32PrioritySeparation selector
        var prioPanel = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var opt in new[] { ("Padrão (0x02)", "2"), ("Gamer (0x26)", "38"), ("1% Low (0x28)", "40") })
        {
            string lbl = opt.Item1, val = opt.Item2;
            bool isCur = st.Win32PrioritySeparation.ToString() == val;
            UIElement b = isCur
                ? MakePrimaryButton(null, lbl, () => { }, capsule: true, height: 26, fontSize: 10.5)
                : MakeSecondaryButton(lbl, () =>
                {
                    RunSingleTask("Win32PrioritySeparation → " + lbl, () =>
                    {
                        var r = Engine.Change("stutter_win32_priority", val, "Registro: Win32PrioritySeparation " + lbl);
                        _cachedAntiStutter = null;
                        return r;
                    });
                }, 26, 10.5);
            if (b is FrameworkElement fe) fe.Margin = new Thickness(4, 2, 0, 2);
            prioPanel.Children.Add(b);
        }
        rSp.Children.Add(MakeSettingRow("services", "Win32PrioritySeparation (Quantum CPU)",
            $"Atual: {st.Win32PrioritySeparation} (0x{st.Win32PrioritySeparation:X}). 0x26 = equilibrado gamer; 0x28 = quantum curto fixo focado em 1% Low.",
            prioPanel, titleWidth: 225));
        rSp.Children.Add(new Border { Height = 1, Background = _pal.Divider });

        // SvcHostSplitThresholdInKB exact HEX RAM table selector!
        var svcHostPanel = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        bool isSvcDefault = st.SvcHostThresholdKb <= 4000000;
        bool isSvcExactRam = st.SvcHostThresholdKb == exactSvcHostKb;
        UIElement btnSvcDef = isSvcDefault
            ? MakePrimaryButton(null, "Padrão (0x380000)", () => { }, capsule: true, height: 26, fontSize: 10.5)
            : MakeSecondaryButton("Padrão (0x380000)", () =>
            {
                RunSingleTask("SvcHostSplitThresholdInKB → Padrão", () =>
                {
                    var r = Engine.Change("stutter_svchost_mode", "3670016", "Registro: SvcHostSplitThresholdInKB Padrão (0x380000)");
                    _cachedAntiStutter = null;
                    return r;
                });
            }, 26, 10.5);
        UIElement btnSvcRam = isSvcExactRam
            ? MakePrimaryButton(null, $"RAM {Math.Round(ramGb):0}GB ({AntiStutterEngine.FormatHex(exactSvcHostKb)})", () => { }, capsule: true, height: 26, fontSize: 10.5)
            : MakeSecondaryButton($"RAM {Math.Round(ramGb):0}GB ({AntiStutterEngine.FormatHex(exactSvcHostKb)})", () =>
            {
                RunSingleTask("SvcHostSplitThresholdInKB → RAM Exata", () =>
                {
                    var r = Engine.Change("stutter_svchost_mode", exactSvcHostKb.ToString(), $"Registro: SvcHostSplitThresholdInKB {Math.Round(ramGb):0}GB ({AntiStutterEngine.FormatHex(exactSvcHostKb)})");
                    _cachedAntiStutter = null;
                    return r;
                });
            }, 26, 10.5);
        if (btnSvcRam is FrameworkElement feRam) feRam.Margin = new Thickness(5, 2, 0, 2);
        svcHostPanel.Children.Add(btnSvcDef);
        svcHostPanel.Children.Add(btnSvcRam);
        rSp.Children.Add(MakeSettingRow("ram", "SvcHostSplitThresholdInKB (Tabela HEX)",
            $"Atual: {AntiStutterEngine.FormatHex(st.SvcHostThresholdKb)} ({st.SvcHostThresholdKb} KB). Padrão isola serviços no Win 11; RAM Exata consolida processos svchost.",
            svcHostPanel, titleWidth: 225));
        rSp.Children.Add(new Border { Height = 1, Background = _pal.Divider });

        AddStutterToggle(rSp, "ram", "DisablePagingExecutive (Kernel na RAM)",
            "Mantém drivers/código do kernel na memória física (recomendado p/ PCs com ≥16 GB RAM, reduz page faults).",
            st.DisablePagingExecutive, "stutter_paging_exec", "Registro: DisablePagingExecutive = 1");

        AddStutterToggle(rSp, "disk", "NTFS: Desativar Last Access Update (SSD)",
            "Executa fsutil disablelastaccess=1 para reduzir escritas desnecessárias no SSD durante carregamento de mapas.",
            st.NtfsLastAccessDisabled, "stutter_ntfs_lastaccess", "Registro: NTFS DisableLastAccessUpdate");

        AddStutterToggle(rSp, "network", "Desativar Algoritmo Nagle (TCPNoDelay)",
            "Define TcpAckFrequency=1 e TCPNoDelay=1 na placa de rede ativa para envio imediato de pacotes pequenos.",
            st.TcpNagleDisabled, "stutter_tcp_nagle_off", "Registro: TCP Nagle OFF (TcpAckFrequency/TCPNoDelay)");

        rSp.Children.Add(MakeSettingRow("sparkle", "MenuShowDelay = 10 ms (UI Instantânea)",
            "Reduz o atraso de abertura de menus do Windows de 400 ms para 10 ms.",
            Gauges.CreateToggleSwitch(_pal, st.MenuShowDelayFast, on =>
            {
                RunSingleTask("MenuShowDelay", () =>
                {
                    var r = Engine.Change("stutter_menu_delay", on ? "1" : "0", "Registro: MenuShowDelay (10 ms)");
                    _cachedAntiStutter = null;
                    return r;
                });
            }, "MenuShowDelay"), titleWidth: 225));

        var rCard = MakeCard(rSp, new Thickness(15, 12, 15, 10));
        rCard.Margin = new Thickness(0, 0, 0, 10);
        _body.Children.Add(rCard);

        // 5. Extra Hardware Health Footnote (VBS/HVCI + PROCTHROTTLEMIN + LatencyMon)
        string vbsNote = st.VbsActive
            ? "⚠ VBS / Integridade de Memória está ATIVA (pode reduzir FPS em CPUs Ryzen antigas)."
            : "✓ VBS / Integridade de Memória já está DESATIVADA (ótimo para FPS no Valorant).";
        string cpuMinNote = (st.ProcThrottleMinAc ?? 0) >= 95
            ? $"⚠ Estado mínimo da CPU está em {st.ProcThrottleMinAc}% — recomenda-se reativar o Modo Gamer v9 (que aplica 5% anti-stutter preservando VRMs e Precision Boost)."
            : $"✓ Estado mínimo da CPU saudável ({st.ProcThrottleMinAc?.ToString() ?? "Padrão"}%).";
        _body.Children.Add(MakeVisualGuideBox(
            $"{vbsNote}  |  {cpuMinNote}\n" +
            "Dica PRO: Se o stuttering persistir após reiniciar, verifique atualização de BIOS (correção AMD fTPM), teste o mouse em 1000 Hz/500 Hz e use LatencyMon para auditar drivers (ndis.sys/dxgkrnl.sys).",
            true, forceMandatory: true));
    }

    private void ApplyRecommendedAntiStutterProfile(AntiStutterSnapshot st)
    {
        if (!AskConfirm(
            "Aplicar o Perfil Anti-Stutter Seguro (Valorant / FPS Competitivo) em 1 clique?\n\n" +
            "• Desativar MPO (OverlayTestMode = 5)\n" +
            (st.IsAmdGpu ? "• AMD Shader Cache Sempre Ligado (32 00) + AMD ULPS Desativado\n" : "") +
            "• Modo de Jogo do Windows ON + GameDVR OFF\n" +
            "• MMCSS Prioridade Máxima de Jogos + GlobalTimerResolutionRequests = 1 (Win 11)\n" +
            "• Desativar Hibernação & Fast Startup (powercfg /hibernate off)\n" +
            "• TCP Nagle OFF + NTFS Last Access OFF + MenuShowDelay = 10 ms\n\n" +
            "Todas as alterações são 100% reversíveis no Histórico. Reinicie o PC após concluir para efetivar MPO, AMD e Timer Global.",
            "Ignite Pro 9.0 • Perfil Anti-Stutter", "Aplicar Agora"))
            return;

        var steps = new List<BatchStep>
        {
            new BatchStep { Id = "mpo", Name = "Desativar MPO (OverlayTestMode=5)", Work = () => Engine.Change("stutter_mpo_off", "1", "Anti-Stutter: Desativar MPO") },
            new BatchStep { Id = "gm", Name = "Modo de Jogo do Windows (ON)", Work = () => Engine.Change("gamemode_win", "1", "Anti-Stutter: Modo de Jogo do Windows") },
            new BatchStep { Id = "dvr", Name = "Desativar GameDVR", Work = () => Engine.Change("debloat_gamedvr", "1", "Anti-Stutter: Desativar GameDVR") },
            new BatchStep { Id = "mmcss", Name = "MMCSS Prioridade Jogos", Work = () => Engine.Change("stutter_mmcss_gaming", "1", "Registro: MMCSS Prioridade Jogos") },
            new BatchStep { Id = "gtimer", Name = "Global Timer Resolution (Win 11)", Work = () => Engine.Change("stutter_global_timer", "1", "Registro: GlobalTimerResolutionRequests = 1") },
            new BatchStep { Id = "hib", Name = "Desativar Hibernação", Work = () => Engine.Change("stutter_hibernate_off", "1", "Registro: Desativar Hibernação") },
            new BatchStep { Id = "ntfs", Name = "NTFS Last Access OFF", Work = () => Engine.Change("stutter_ntfs_lastaccess", "1", "Registro: NTFS DisableLastAccessUpdate") },
            new BatchStep { Id = "nagle", Name = "TCP Nagle OFF", Work = () => Engine.Change("stutter_tcp_nagle_off", "1", "Registro: TCP Nagle OFF") },
            new BatchStep { Id = "menu", Name = "MenuShowDelay 10ms", Work = () => Engine.Change("stutter_menu_delay", "1", "Registro: MenuShowDelay 10ms") }
        };
        if (st.IsAmdGpu)
        {
            steps.Insert(1, new BatchStep { Id = "amdsc", Name = "AMD Shader Cache Always On (32 00)", Work = () => Engine.Change("stutter_amd_shadercache", "1", "Anti-Stutter: AMD Shader Cache 32 00") });
            steps.Insert(2, new BatchStep { Id = "amdulps", Name = "AMD ULPS OFF", Work = () => Engine.Change("stutter_amd_ulps_off", "1", "Anti-Stutter: AMD ULPS OFF") });
        }

        _cachedAntiStutter = null;
        RunBatchTasks(steps);
    }
}
