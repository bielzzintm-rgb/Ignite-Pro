using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

public partial class MainWindow
{
    // =========================================================================
    // MODO LIVE / STREAM — DESIGN FIEL AO CONCEITO APROVADO (NO AR)
    // =========================================================================
    private bool _liveTameAuxiliaries = true;
    private bool _liveSilenceBgAndRam = true;

    private void BuildLiveStreamPage()
    {
        bool liveOn = LiveStreamEngine.LiveModeActive;
        bool hagsOff = LiveStreamEngine.IsHagsDisabled();
        bool gameDvrOff = DebloatEngine.ReadTweakState("debloat_gamedvr") == "1";
        bool qosOn = LiveStreamEngine.IsLiveQosActive();
        var split = LiveStreamEngine.ComputeCoreSplit(Environment.ProcessorCount);
        var activeStreamApps = LiveStreamEngine.DetectActiveStreamingApps();
        var rec = LiveStreamEngine.BuildRecommendations(_snap?.GpuName ?? "", split.TotalLogicalCores, _snap?.RamTotalGb ?? 16);

        // 1. HERO BANNER (Modo Live / Stream + "100% Seguro com Anti-Cheat" + "Ativar Modo No Ar")
        var heroGrid = new Grid();
        heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var hLeft = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        titleRow.Children.Add(new TextBlock
        {
            Text = "Modo Live / Stream",
            Foreground = _pal.TextPrimary,
            FontSize = 21,
            FontWeight = FontWeights.Bold,
            VerticalAlignment = VerticalAlignment.Center
        });

        var antiCheatPill = MakeLiveStatusPill("100% Seguro com Anti-Cheat", "#22C55E");
        antiCheatPill.Margin = new Thickness(12, 0, 0, 0);
        titleRow.Children.Add(antiCheatPill);

        if (liveOn)
        {
            var onAirPill = MakeLiveStatusPill($"● NO AR • {LiveStreamEngine.TamedStreamProcessCount} isolado(s)", "#EC4899");
            onAirPill.Margin = new Thickness(8, 0, 0, 0);
            titleRow.Children.Add(onAirPill);
        }
        hLeft.Children.Add(titleRow);

        hLeft.Children.Add(new TextBlock
        {
            Text = "Estabilidade de FPS (1% low) e zero travamentos em lives (TikTok LIVE Studio, OBS Studio, Streamlabs).",
            Foreground = _pal.TextMuted,
            FontSize = 12,
            Margin = new Thickness(0, 4, 0, 0),
            TextWrapping = TextWrapping.Wrap
        });
        heroGrid.Children.Add(hLeft);

        var ctaBtn = MakePrimaryButton(
            "broadcast",
            liveOn ? "Encerrar Modo No Ar" : "Ativar Modo No Ar",
            ToggleLiveStreamMode,
            capsule: true,
            height: 42,
            fontSize: 13.5);
        Grid.SetColumn(ctaBtn, 1);
        heroGrid.Children.Add(ctaBtn);

        var heroCard = MakeCard(heroGrid, new Thickness(18, 15, 18, 15));
        heroCard.BorderBrush = liveOn ? _pal.Accent : _pal.Border;
        heroCard.Margin = new Thickness(0, 0, 0, 12);
        _body.Children.Add(heroCard);

        // 2. MAIN 2-COLUMN SPLIT (Responsive: stacks cleanly on small windows!)
        var mainSplit = MakeResponsiveSplitGrid(50, 50);
        mainSplit.Margin = new Thickness(0, 0, 0, 12);

        // ---- LEFT CARD: Visual CPU Core Isolation Diagram ----
        var cpuSp = new StackPanel();
        var cpuHead = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        cpuHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cpuHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        cpuHead.Children.Add(new TextBlock
        {
            Text = "Isolamento Inteligente de CPU",
            Foreground = _pal.TextPrimary,
            FontSize = 15,
            FontWeight = FontWeights.Bold
        });
        var cpuTotalBadge = MakeBadge($"{split.TotalLogicalCores} threads detectadas");
        Grid.SetColumn(cpuTotalBadge, 1);
        cpuHead.Children.Add(cpuTotalBadge);
        cpuSp.Children.Add(cpuHead);

        // Two-Zone Core Visual Grid (balanced 56/44 split so both labels have generous room!)
        var coreZones = new Grid { Margin = new Thickness(0, 4, 0, 10) };
        coreZones.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56, GridUnitType.Star) });
        coreZones.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        coreZones.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44, GridUnitType.Star) });

        // Left Core Group: Main Game Cores (1..GameCoreCount) in Cyan/Emerald
        var gameZone = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        var gameTiles = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 230 };
        int displayGameCount = Math.Min(split.GameCoreCount, 12);
        for (int c = 1; c <= displayGameCount; c++)
        {
            bool isCyan = (c % 2 == 1);
            gameTiles.Children.Add(MakeCoreTile(c.ToString(), isCyan ? "#06B6D4" : "#10B981"));
        }
        if (split.GameCoreCount > 12)
            gameTiles.Children.Add(MakeCoreTile($"+{split.GameCoreCount - 12}", "#10B981"));
        gameZone.Children.Add(gameTiles);

        gameZone.Children.Add(new TextBlock
        {
            Text = $"Núcleos Principais (1–{split.GameCoreCount})",
            Foreground = _pal.TextPrimary,
            FontSize = 12,
            FontWeight = FontWeights.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 10, 0, 1)
        });
        gameZone.Children.Add(new TextBlock
        {
            Text = "→ JOGO (Valorant / CS2 / etc.)",
            Foreground = _pal.TextSecondary,
            FontSize = 11,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 7)
        });
        var freePill = MakeLiveStatusPill("Livre de engasgos", "#22C55E");
        freePill.HorizontalAlignment = HorizontalAlignment.Center;
        gameZone.Children.Add(freePill);
        Grid.SetColumn(gameZone, 0);
        coreZones.Children.Add(gameZone);

        // Dashed Vertical Divider
        var sep = new Border
        {
            Width = 1,
            Background = _pal.Divider,
            Margin = new Thickness(8, 4, 8, 4),
            VerticalAlignment = VerticalAlignment.Stretch
        };
        Grid.SetColumn(sep, 1);
        coreZones.Children.Add(sep);

        // Right Core Group: Last Cores (GameCoreCount+1 .. Total) in Purple/Amber
        var streamZone = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        var streamTiles = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 140 };
        int shownStream = 0;
        for (int c = split.GameCoreCount + 1; c <= split.TotalLogicalCores && shownStream < 8; c++, shownStream++)
        {
            bool isPurple = shownStream < Math.Max(1, split.StreamCoreCount / 2);
            streamTiles.Children.Add(MakeCoreTile(c.ToString(), isPurple ? "#8B5CF6" : "#F59E0B"));
        }
        streamZone.Children.Add(streamTiles);

        streamZone.Children.Add(new TextBlock
        {
            Text = $"Últimos Núcleos ({split.GameCoreCount + 1}–{split.TotalLogicalCores})",
            Foreground = _pal.TextPrimary,
            FontSize = 12,
            FontWeight = FontWeights.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 10, 0, 1)
        });
        streamZone.Children.Add(new TextBlock
        {
            Text = "→ TikTok Studio / AISDK / OBS",
            Foreground = _pal.TextSecondary,
            FontSize = 11,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 7)
        });
        var ctrlPill = MakeLiveStatusPill("Prioridade controlada", "#F59E0B");
        ctrlPill.HorizontalAlignment = HorizontalAlignment.Center;
        streamZone.Children.Add(ctrlPill);
        Grid.SetColumn(streamZone, 2);
        coreZones.Children.Add(streamZone);

        cpuSp.Children.Add(coreZones);

        // Live Detection Footer Strip inside CPU Card (2-column Grid so text wraps cleanly!)
        var detBox = new Border
        {
            Background = _pal.SubSurfaceBg,
            BorderBrush = _pal.Border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(11, 8, 11, 8),
            Margin = new Thickness(0, 8, 0, 0)
        };
        var detRow = new Grid();
        detRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        detRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var detIco = VectorIcons.Create("broadcast", activeStreamApps.Count > 0 ? ThemePalette.B("#22C55E") : _pal.TextMuted, 14);
        detIco.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        detRow.Children.Add(detIco);
        var detTb = new TextBlock
        {
            Text = activeStreamApps.Count > 0
                ? $"App(s) de live detectados agora: {string.Join(", ", activeStreamApps)}"
                : "Monitoramento automático pronto — detecta TikTok Studio / OBS assim que abrir.",
            Foreground = activeStreamApps.Count > 0 ? _pal.TextPrimary : _pal.TextMuted,
            FontSize = 11,
            Margin = new Thickness(8, 0, 0, 0),
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(detTb, 1);
        detRow.Children.Add(detTb);
        detBox.Child = detRow;
        cpuSp.Children.Add(detBox);

        var leftCard = MakeCard(cpuSp, new Thickness(16, 14, 16, 14));
        PlaceInResponsiveSplit(mainSplit, leftCard, 0);

        // ---- RIGHT CARD: GPU, Encoder & Rede Controls ----
        var rightSp = new StackPanel();
        rightSp.Children.Add(new TextBlock
        {
            Text = "GPU, Encoder & Rede",
            Foreground = _pal.TextPrimary,
            FontSize = 15,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 0, 0, 10)
        });

        // Toggle 1: Desativar HAGS & GameDVR
        rightSp.Children.Add(MakeLiveToggleCard(
            "Desativar HAGS & GameDVR",
            hagsOff
                ? "HAGS desativado + GameDVR bloqueado (recomendação oficial do OBS contra engasgos)."
                : "Evita conflito de captura e duplo encoder na GPU (HAGS requer reiniciar o PC).",
            hagsOff && gameDvrOff,
            on =>
            {
                if (on)
                {
                    if (AskConfirm("Desativar HAGS (Agendamento de GPU) e GameDVR para eliminar conflito de captura e duplo encoder?\n\n• 100% reversível pelo Histórico.\n• A mudança do HAGS entra em vigor ao reiniciar o PC.", "Ignite Pro • Modo Live"))
                    {
                        RunBatchTasks(new List<BatchStep>
                        {
                            new BatchStep { Id = "live_hags", Name = "Desativar HAGS (HwSchMode=1)", Work = () => Engine.Change("live_hags", "1", "Modo Live: Desativar HAGS (OBS/Capturas)") },
                            new BatchStep { Id = "live_dvr", Name = "Desativar GameDVR (Anti-Duplo Encoder)", Work = () => Engine.Change("debloat_gamedvr", "1", "Modo Live: Desativar GameDVR") }
                        });
                    }
                    else BuildShellAndDraw();
                }
                else
                {
                    RunSingleTask("Reativar HAGS (HwSchMode=2)", () => Engine.Change("live_hags", "2", "Modo Live: Reativar HAGS"));
                }
            }));

        // Toggle 2: Domar AISDK_server & Auxiliares
        rightSp.Children.Add(MakeLiveToggleCard(
            "Domar AISDK_server & Auxiliares",
            "Isola processos pesados do TikTok LIVE Studio e alertas OBS nos últimos núcleos com prioridade controlada.",
            _liveTameAuxiliaries,
            on =>
            {
                _liveTameAuxiliaries = on;
                if (LiveStreamEngine.LiveModeActive)
                {
                    if (on) LiveStreamEngine.ApplyLiveCoreIsolation(true);
                    else LiveStreamEngine.RestoreAllStreamProcesses();
                }
                BuildShellAndDraw();
            }));

        // Toggle 3: Prioridade de Upload & USB (QoS)
        rightSp.Children.Add(MakeLiveToggleCard(
            "Prioridade de Upload, Valorant & USB (QoS DSCP 46)",
            qosOn
                ? "Política QoS DSCP EF-46 ativa para TikTok Studio, OBS e Valorant + USB/PCIe sem suspensão de energia."
                : "Prioriza pacotes da live e do Valorant (DSCP 46) mantendo ping estável e evitando quedas de microfone/webcam USB.",
            qosOn,
            on =>
            {
                RunSingleTask(
                    on ? "Ativar QoS de Live & Estabilidade USB" : "Remover QoS de Live",
                    () => Engine.Change("live_net_usb", on ? "1" : "0", on ? "Modo Live: Prioridade Upload (QoS) & USB" : "Modo Live: Remover QoS"));
            }));

        // Toggle 4: Silenciar Apps Paralelos & Limpar Standby RAM
        rightSp.Children.Add(MakeLiveToggleCard(
            "Silenciar Segundo Plano & Limpar RAM",
            "Coloca apps paralelos (navegadores/launchers) em EcoQoS e limpa memória ociosa ao entrar No Ar.",
            _liveSilenceBgAndRam,
            on => { _liveSilenceBgAndRam = on; BuildShellAndDraw(); }));

        var rightCard = MakeCard(rightSp, new Thickness(16, 14, 16, 10));
        PlaceInResponsiveSplit(mainSplit, rightCard, 1);

        _body.Children.Add(mainSplit);

        // 3. BOTTOM FULL-WIDTH CARD: Recomendação Automática para seu PC
        var recSp = new StackPanel();
        var recHead = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        recHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        recHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        recHead.Children.Add(new TextBlock
        {
            Text = "Recomendação Automática para seu PC",
            Foreground = _pal.TextPrimary,
            FontSize = 14.5,
            FontWeight = FontWeights.Bold
        });
        string hwSummary = $"{(_snap?.GpuName ?? "GPU")} • {split.TotalLogicalCores} threads • {(_snap?.RamTotalGb ?? 0):0} GB RAM";
        var hwBadge = MakeBadge(hwSummary, accentStyle: true);
        Grid.SetColumn(hwBadge, 1);
        recHead.Children.Add(hwBadge);
        recSp.Children.Add(recHead);

        var recGrid = MakeResponsiveUniformGrid(3, 2, 1);
        recGrid.Margin = new Thickness(-3, 0, -3, 0);

        var p1 = MakeRecPill("gpu", rec.EncoderText);
        var p2 = MakeRecPill("play", rec.QualityText);
        string bitrateTip = _lastSpeedtest != null && _lastSpeedtest.UploadMbps > 2
            ? $"Upload medido: {_lastSpeedtest.UploadMbps:0.0} Mbps → Bitrate seguro: {Math.Min(8000, Math.Max(2500, (int)(_lastSpeedtest.UploadMbps * 450)))} kbps (Bufferbloat {_lastSpeedtest.BufferbloatGrade})."
            : rec.GameTipText;
        var p3 = MakeRecPill("sparkle", bitrateTip);
        p1.Margin = new Thickness(3);
        p2.Margin = new Thickness(3);
        p3.Margin = new Thickness(3);
        recGrid.Children.Add(p1); recGrid.Children.Add(p2); recGrid.Children.Add(p3);
        recSp.Children.Add(recGrid);

        var liveProBar = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        var bSpd = MakeSecondaryButton("Medir Upload & Bufferbloat (Speedtest) →", () => Navigate(AppPage.Speedtest), 28, 11, iconKey: "network", variant: "accent");
        bSpd.Margin = new Thickness(0, 0, 8, 4);
        liveProBar.Children.Add(bSpd);
        var bCpuOvb = MakeSecondaryButton("CPU Overboost Pro (Ryzen/Intel) →", () => Navigate(AppPage.CpuOverboost), 28, 11, iconKey: "zap");
        bCpuOvb.Margin = new Thickness(0, 0, 8, 4);
        liveProBar.Children.Add(bCpuOvb);
        var bAntiSt = MakeSecondaryButton("Anti-Stutter & MSI Mode GPU →", () => { _gamingSubTab = 1; Navigate(AppPage.GamingMode); }, 28, 11, iconKey: "gamepad");
        liveProBar.Children.Add(bAntiSt);
        recSp.Children.Add(liveProBar);

        _body.Children.Add(MakeCard(recSp, new Thickness(16, 13, 16, 13)));
    }

    private Border MakeCoreTile(string label, string hexAccent)
    {
        var accent = ThemePalette.B(hexAccent);
        var bgHex = _theme == AppTheme.Light ? "#F8FAFC" : ("#22" + hexAccent.TrimStart('#'));
        return new Border
        {
            Width = 42,
            Height = 42,
            CornerRadius = new CornerRadius(9),
            Background = ThemePalette.B(bgHex),
            BorderBrush = accent,
            BorderThickness = new Thickness(1.6),
            Margin = new Thickness(4),
            Child = new TextBlock
            {
                Text = label,
                Foreground = _theme == AppTheme.Light ? accent : Brushes.White,
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
    }

    private Border MakeLiveStatusPill(string text, string hexColor)
    {
        var fg = ThemePalette.B(hexColor);
        var bg = ThemePalette.B(_theme == AppTheme.Light ? "#F0FDF4" : ("#20" + hexColor.TrimStart('#')));
        return new Border
        {
            Background = bg,
            BorderBrush = fg,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10, 3, 10, 3),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = text,
                Foreground = _theme == AppTheme.Light ? fg : ThemePalette.B(hexColor == "#22C55E" ? "#86EFAC" : hexColor == "#F59E0B" ? "#FCD34D" : "#F9A8D4"),
                FontSize = 11,
                FontWeight = FontWeights.SemiBold
            }
        };
    }

    private Border MakeLiveToggleCard(string title, string sub, bool isOn, Action<bool> onToggle)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        sp.Children.Add(new TextBlock { Text = title, Foreground = _pal.TextPrimary, FontSize = 13, FontWeight = FontWeights.Bold });
        sp.Children.Add(new TextBlock { Text = sub, Foreground = _pal.TextMuted, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
        g.Children.Add(sp);

        var sw = Gauges.CreateToggleSwitch(_pal, isOn, onToggle, title);
        Grid.SetColumn(sw, 1);
        g.Children.Add(sw);

        return new Border
        {
            Background = _pal.SubSurfaceBg,
            BorderBrush = _pal.Border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(13, 10, 13, 10),
            Margin = new Thickness(0, 0, 0, 8),
            Child = g
        };
    }

    private Border MakeRecPill(string iconKey, string text)
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var ico = VectorIcons.Create(iconKey, _pal.Accent, 15);
        ico.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        row.Children.Add(ico);
        var tb = new TextBlock
        {
            Text = text,
            Foreground = _pal.TextPrimary,
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(8, 0, 0, 0),
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(tb, 1);
        row.Children.Add(tb);
        return new Border
        {
            Background = _pal.SubSurfaceBg,
            BorderBrush = _pal.Border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(11, 9, 11, 9),
            Child = row
        };
    }

    private void ToggleLiveStreamMode()
    {
        if (LiveStreamEngine.LiveModeActive)
        {
            var (_, msg) = LiveStreamEngine.DeactivateLiveMode();
            NotifySuccess(msg, "Ignite Pro • Modo Live Encerrado");
            BuildShellAndDraw();
        }
        else
        {
            var (ok, msg) = LiveStreamEngine.ActivateLiveMode(_liveTameAuxiliaries, _liveSilenceBgAndRam, disableGameDvr: true);
            if (ok) NotifySuccess(msg, "Ignite Pro • Modo No Ar Ativo");
            else NotifyWarning(msg, "Ignite Pro • Modo Live");
            BuildShellAndDraw();
        }
    }
}
