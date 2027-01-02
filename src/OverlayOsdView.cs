using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

public partial class MainWindow
{
    // =========================================================================
    // MONITORAMENTO: OVERLAY OSD PRO (ESTILO MSI AFTERBURNER / RTSS)
    // =========================================================================
    private OverlayOsdConfig _overlayCfg;
    private OverlayOsdWindow _overlayWin;
    private bool _overlayDragMode;
    private FpsMetricsSnapshot _lastFpsSnap = new FpsMetricsSnapshot { MonitorRefreshHz = 60, SourceMode = "Pronto" };
    private Border _overlayPreviewHost;

    private void EnsureOverlayConfigLoaded()
    {
        if (_overlayCfg == null)
            _overlayCfg = OverlayOsdConfig.Load();
    }

    private void SetOverlayActive(bool enable)
    {
        EnsureOverlayConfigLoaded();
        _overlayCfg.Enabled = enable;

        if (enable)
        {
            FpsEtwEngine.Start();
            if (_overlayWin == null)
            {
                _overlayWin = new OverlayOsdWindow(_overlayCfg);
                _overlayWin.OnPositionDragged = (x, y) =>
                {
                    _overlayCfg.PositionPreset = "Custom";
                    _overlayCfg.CustomLeft = x;
                    _overlayCfg.CustomTop = y;
                    OverlayOsdConfig.Save(_overlayCfg);
                };
            }
            _overlayWin.SetDragMode(_overlayDragMode);
            _lastFpsSnap = FpsEtwEngine.ReadSnapshot();
            _overlayWin.UpdateConfigAndRender(_overlayCfg, _snap, _lastFpsSnap);
            if (!_overlayWin.IsVisible) _overlayWin.Show();
            _overlayTimer.Start();
        }
        else
        {
            _overlayDragMode = false;
            _overlayTimer.Stop();
            try { _overlayWin?.Hide(); } catch { }
            FpsEtwEngine.Stop();
        }

        if (_page == AppPage.OverlayOsd)
            BuildShellAndDraw(preserveScroll: true);
    }

    private void TickOverlayOsd()
    {
        if (_overlayCfg == null || !_overlayCfg.Enabled) return;
        try
        {
            _lastFpsSnap = FpsEtwEngine.ReadSnapshot();
            _overlayWin?.UpdateConfigAndRender(_overlayCfg, _snap, _lastFpsSnap);
            if (_page == AppPage.OverlayOsd && _overlayPreviewHost != null)
                _overlayPreviewHost.Child = OverlayOsdWindow.BuildOsdVisual(_overlayCfg, _snap, _lastFpsSnap, _overlayDragMode);
        }
        catch { }
    }

    private string ReadLiveMetricValueForTable(string metricId)
    {
        var s = _snap ?? new TelemetrySnapshot();
        var f = _lastFpsSnap ?? new FpsMetricsSnapshot();
        switch (metricId)
        {
            case "fps": return f.Fps > 0.5 ? $"{f.Fps:0} FPS ({f.SourceMode})" : $"{(f.MonitorRefreshHz > 0 ? f.MonitorRefreshHz : 60):0} Hz (aguardando jogo)";
            case "fps_1low": return f.OnePercentLowFps > 0.5 ? $"{f.OnePercentLowFps:0} FPS" : "Ativo durante jogo";
            case "frametime": return f.FrameTimeMs > 0.05 ? $"{f.FrameTimeMs:0.0} ms" : "— ms";
            case "frametime_graph": return "Curva ao vivo (48 quadros)";
            case "gpu_usage": return double.IsNaN(s.GpuUsagePercent) ? "—" : $"{s.GpuUsagePercent:0}%";
            case "gpu_temp": return double.IsNaN(s.GpuTempCelsius) ? "Indisponível" : $"{s.GpuTempCelsius:0} °C";
            case "gpu_vram": return (!double.IsNaN(s.GpuVramUsedGb) && !double.IsNaN(s.GpuVramTotalGb)) ? $"{s.GpuVramUsedGb:0.0} / {s.GpuVramTotalGb:0.0} GB" : "—";
            case "gpu_power": return $"{(double.IsNaN(s.GpuPowerWatts) ? "—" : s.GpuPowerWatts.ToString("0") + " W")} • {s.GpuName}";
            case "cpu_usage": return double.IsNaN(s.CpuUsagePercent) ? "—" : $"{s.CpuUsagePercent:0}%";
            case "cpu_clock": return (!double.IsNaN(s.CpuLiveClockMhz) && s.CpuLiveClockMhz > 0) ? $"{s.CpuLiveClockMhz / 1000.0:0.00} GHz" : "—";
            case "cpu_cores": return $"{Math.Max(1, s.PhysicalCores)} Núcleos / {Math.Max(1, s.LogicalProcessors)} Threads";
            case "cpu_model": return s.CpuName;
            case "ram_usage": return (!double.IsNaN(s.RamUsedGb) && !double.IsNaN(s.RamTotalGb)) ? $"{s.RamUsedGb:0.0} / {s.RamTotalGb:0.0} GB ({s.RamUsagePercent:0}%)" : "—";
            case "ram_detail": return (!double.IsNaN(s.RamTotalGb)) ? $"Total: {s.RamTotalGb:0} GB • Livre: {s.RamAvailableGb:0.0} GB • Standby: {s.RamStandbyGb:0.0} GB" : "—";
            case "net_ping": return double.IsNaN(s.PingMs) ? "—" : $"{s.PingMs:0} ms • Jitter {(double.IsNaN(s.JitterMs) ? "0" : s.JitterMs.ToString("0"))} ms";
            case "net_speed": return $"↓ {(double.IsNaN(s.NetDownloadMbps) ? 0 : s.NetDownloadMbps):0.0} • ↑ {(double.IsNaN(s.NetUploadMbps) ? 0 : s.NetUploadMbps):0.0} Mbps";
            case "disk_free": return $"{s.SystemDriveFreeGb:0} GB livres de {s.SystemDriveTotalGb:0} GB (C:)";
            case "clock_uptime": return $"{DateTime.Now:HH:mm:ss} • Up {Rules.FormatTaskManagerUptime(TimeSpan.FromMilliseconds(GetTickCount64()))}";
            case "timer_islc": return $"{IslcTimerEngine.GetStatus().CurrentTimerMs:0.00} ms";
            default: return "—";
        }
    }

    private void BuildOverlayOsdPage()
    {
        EnsureOverlayConfigLoaded();
        var cfg = _overlayCfg;
        bool active = cfg.Enabled;

        var hdrBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (active)
        {
            var dragBtn = MakeSecondaryButton(_overlayDragMode ? "Travar Posição" : "Arrastar na Tela", () =>
            {
                _overlayDragMode = !_overlayDragMode;
                _overlayWin?.SetDragMode(_overlayDragMode);
                TickOverlayOsd();
                BuildShellAndDraw(preserveScroll: true);
            }, 36, 12, iconKey: "settings", variant: _overlayDragMode ? "accent" : null);
            dragBtn.Margin = new Thickness(0, 0, 8, 0);
            hdrBtns.Children.Add(dragBtn);
        }
        hdrBtns.Children.Add(MakePrimaryButton(active ? "stop" : "play",
            active ? "Desativar Overlay OSD" : "Ativar Overlay OSD",
            () => SetOverlayActive(!active),
            capsule: true, height: 36, fontSize: 12.5));

        _body.Children.Add(MakePageHeader(
            "Ignite Pro / Monitoramento / Overlay (OSD)",
            "Overlay OSD — FPS & Hardware (Estilo Afterburner)",
            "Exiba FPS, 1% Low, Frame Time, GPU, CPU, núcleos, memória RAM e Ping sobre a tela — 100% sem injeção de DLL (seguro com Riot Vanguard). Atalho rápido: Alt + F10.",
            hdrBtns));

        // 1. Top Split: Visual Settings (Left) + Live Preview Stage (Right)
        var topSplit = MakeResponsiveSplitGrid(55, 45);
        topSplit.Margin = new Thickness(0, 0, 0, 12);

        // Left Card: Appearance, Position, Layout, Colors, Font Size, Opacity
        var optSp = new StackPanel();
        var optHead = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 8) };
        optHead.Children.Add(new TextBlock { Text = "Aparência & Posicionamento do Overlay", Foreground = _pal.TextPrimary, FontSize = 14, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 8, 2) });
        optHead.Children.Add(MakeBadge(active ? (_lastFpsSnap.UsingEtw ? "● ATIVO • ETW PresentMon" : "● ATIVO • DWM") : "Desativado • Alt+F10", accentStyle: active));
        optSp.Children.Add(optHead);

        void ApplyLiveAndSave()
        {
            OverlayOsdConfig.Save(cfg);
            if (cfg.Enabled) _overlayWin?.UpdateConfigAndRender(cfg, _snap, _lastFpsSnap);
            if (_overlayPreviewHost != null) _overlayPreviewHost.Child = OverlayOsdWindow.BuildOsdVisual(cfg, _snap, _lastFpsSnap, _overlayDragMode);
        }

        // Position Presets
        var posRow = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 8) };
        posRow.Children.Add(new TextBlock { Text = "Posição: ", Foreground = _pal.TextMuted, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 4) });
        foreach (var p in new[] { ("TopLeft", "Sup. Esq."), ("TopRight", "Sup. Dir."), ("BottomLeft", "Inf. Esq."), ("BottomRight", "Inf. Dir.") })
        {
            string pid = p.Item1, plbl = p.Item2;
            bool cur = string.Equals(cfg.PositionPreset, pid, StringComparison.OrdinalIgnoreCase);
            UIElement b = cur
                ? MakePrimaryButton(null, plbl, () => { }, capsule: true, height: 25, fontSize: 10.5)
                : MakeSecondaryButton(plbl, () => { cfg.PositionPreset = pid; ApplyLiveAndSave(); BuildShellAndDraw(preserveScroll: true); }, 25, 10.5);
            if (b is FrameworkElement fe) fe.Margin = new Thickness(0, 0, 5, 4);
            posRow.Children.Add(b);
        }
        optSp.Children.Add(posRow);

        // Layout & Color Presets
        var styleRow = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        styleRow.Children.Add(new TextBlock { Text = "Formato: ", Foreground = _pal.TextMuted, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 4) });
        foreach (var l in new[] { ("Vertical", "Vertical (Afterburner)"), ("Horizontal", "Barra Horizontal") })
        {
            string lid = l.Item1, llbl = l.Item2;
            bool cur = string.Equals(cfg.LayoutMode, lid, StringComparison.OrdinalIgnoreCase);
            UIElement b = cur
                ? MakePrimaryButton(null, llbl, () => { }, capsule: true, height: 25, fontSize: 10.5)
                : MakeSecondaryButton(llbl, () => { cfg.LayoutMode = lid; ApplyLiveAndSave(); BuildShellAndDraw(preserveScroll: true); }, 25, 10.5);
            if (b is FrameworkElement fe) fe.Margin = new Thickness(0, 0, 5, 4);
            styleRow.Children.Add(b);
        }
        optSp.Children.Add(styleRow);

        var colorRow = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        colorRow.Children.Add(new TextBlock { Text = "Cores: ", Foreground = _pal.TextMuted, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 4) });
        foreach (var c in new[] { ("Afterburner", "Afterburner Laranja"), ("Ignite", "Ignite Carmesim"), ("NeonGreen", "Verde Neon"), ("CleanWhite", "Branco Limpo") })
        {
            string cid = c.Item1, clbl = c.Item2;
            bool cur = string.Equals(cfg.ColorPreset, cid, StringComparison.OrdinalIgnoreCase);
            UIElement b = cur
                ? MakePrimaryButton(null, clbl, () => { }, capsule: true, height: 25, fontSize: 10.5)
                : MakeSecondaryButton(clbl, () => { cfg.ColorPreset = cid; ApplyLiveAndSave(); BuildShellAndDraw(preserveScroll: true); }, 25, 10.5);
            if (b is FrameworkElement fe) fe.Margin = new Thickness(0, 0, 5, 4);
            colorRow.Children.Add(b);
        }
        optSp.Children.Add(colorRow);

        // Font Size & Opacity Sliders
        var slGrid = MakeResponsiveUniformGrid(2, 2, 1);
        slGrid.Margin = new Thickness(-4, 0, -4, 8);

        var fSp = new StackPanel();
        var fVal = new TextBlock { Text = $"Tamanho da Fonte: {cfg.FontSize} pt", Foreground = _pal.TextSecondary, FontSize = 11, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) };
        var fSl = new Slider { Minimum = 11, Maximum = 20, Value = cfg.FontSize, IsSnapToTickEnabled = true, TickFrequency = 1 };
        fSl.ValueChanged += (s, e) => { cfg.FontSize = (int)Math.Round(fSl.Value); fVal.Text = $"Tamanho da Fonte: {cfg.FontSize} pt"; ApplyLiveAndSave(); };
        fSp.Children.Add(fVal); fSp.Children.Add(fSl);
        slGrid.Children.Add(new Border { Background = _pal.SubSurfaceBg, BorderBrush = _pal.Border, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(9, 7, 9, 7), Margin = new Thickness(4), Child = fSp });

        var oSp = new StackPanel();
        var oVal = new TextBlock { Text = $"Opacidade do Fundo: {cfg.BgOpacityPercent}%", Foreground = _pal.TextSecondary, FontSize = 11, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) };
        var oSl = new Slider { Minimum = 0, Maximum = 90, Value = cfg.BgOpacityPercent, IsSnapToTickEnabled = true, TickFrequency = 5 };
        oSl.ValueChanged += (s, e) => { cfg.BgOpacityPercent = (int)Math.Round(oSl.Value); oVal.Text = $"Opacidade do Fundo: {cfg.BgOpacityPercent}%"; ApplyLiveAndSave(); };
        oSp.Children.Add(oVal); oSp.Children.Add(oSl);
        slGrid.Children.Add(new Border { Background = _pal.SubSurfaceBg, BorderBrush = _pal.Border, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(9, 7, 9, 7), Margin = new Thickness(4), Child = oSp });
        optSp.Children.Add(slGrid);

        // Start with Ignite Pro toggle
        var startRow = new Grid { Margin = new Thickness(2, 2, 2, 0) };
        startRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        startRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        startRow.Children.Add(new TextBlock { Text = "Iniciar Overlay automaticamente ao abrir o Ignite Pro", Foreground = _pal.TextSecondary, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
        var stSw = Gauges.CreateToggleSwitch(_pal, cfg.StartWithApp, on => { cfg.StartWithApp = on; OverlayOsdConfig.Save(cfg); }, "Iniciar Overlay automaticamente");
        Grid.SetColumn(stSw, 1);
        startRow.Children.Add(stSw);
        optSp.Children.Add(startRow);

        PlaceInResponsiveSplit(topSplit, MakeCard(optSp, new Thickness(14, 12, 14, 12)), 0);

        // Right Card: Live Visual Preview Stage
        var prevSp = new StackPanel();
        prevSp.Children.Add(new TextBlock { Text = "Prévia ao Vivo do Overlay (OSD)", Foreground = _pal.TextPrimary, FontSize = 14, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 6) });
        prevSp.Children.Add(new TextBlock { Text = "Atualiza na hora conforme você marca ou desmarca itens na tabela abaixo.", Foreground = _pal.TextMuted, FontSize = 11, Margin = new Thickness(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap });

        _overlayPreviewHost = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Child = OverlayOsdWindow.BuildOsdVisual(cfg, _snap, _lastFpsSnap, _overlayDragMode)
        };
        var stage = new Border
        {
            Background = ThemePalette.Grad("#141926", "#1E1B2E", 135),
            BorderBrush = _pal.Border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14),
            MinHeight = 175,
            Child = _overlayPreviewHost
        };
        prevSp.Children.Add(stage);

        var noteBox = MakeVisualGuideBox(
            "100% seguro com Riot Vanguard / EAC / BattlEye (zero injeção de DLL). Para aparecer sobre o Valorant/CS2, use o jogo em 'Janela Sem Bordas' (no Windows 11 Flip Model tem a mesma latência da tela cheia). Pressione Alt + F10 a qualquer momento para ligar/ocultar.",
            false, forceMandatory: true);
        if (noteBox is FrameworkElement nfe) nfe.Margin = new Thickness(0, 8, 0, 0);
        prevSp.Children.Add(noteBox);

        PlaceInResponsiveSplit(topSplit, MakeCard(prevSp, new Thickness(14, 12, 14, 12)), 1);
        _body.Children.Add(topSplit);

        // 2. DEDICATED METRICS TABLE (Tabela de Escolha de Métricas estilo MSI Afterburner!)
        var tblSp = new StackPanel();
        var tblHead = MakeResponsiveSplitGrid(54, 46);
        tblHead.Margin = new Thickness(0, 0, 0, 10);

        var thLeft = new StackPanel();
        var tblTitleTb = new TextBlock
        {
            Text = $"Tabela de Métricas do Overlay ({cfg.VisibleMetrics.Count} de {OverlayOsdConfig.Catalog.Length} ativas)",
            Foreground = _pal.TextPrimary,
            FontSize = 14.5,
            FontWeight = FontWeights.Bold,
            TextWrapping = TextWrapping.Wrap
        };
        thLeft.Children.Add(tblTitleTb);
        thLeft.Children.Add(new TextBlock
        {
            Text = "Escolha exatamente o que aparece ou fica oculto na tela (FPS, GPU, CPU, núcleos, RAM total/uso, Ping, Disco, Hora).",
            Foreground = _pal.TextMuted,
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap
        });
        PlaceInResponsiveSplit(tblHead, thLeft, 0);

        var presetBtns = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = IsCompactViewport ? HorizontalAlignment.Left : HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        foreach (var pr in new[] { ("afterburner", "Preset Afterburner"), ("compact", "Compacto"), ("all", "Marcar Tudo"), ("none", "Limpar") })
        {
            string prid = pr.Item1, prlbl = pr.Item2;
            var pb = MakeSecondaryButton(prlbl, () =>
            {
                OverlayOsdConfig.ApplyPreset(cfg, prid);
                ApplyLiveAndSave();
                BuildShellAndDraw(preserveScroll: true);
            }, 28, 11);
            pb.Margin = new Thickness(4, 2, 0, 2);
            presetBtns.Children.Add(pb);
        }
        PlaceInResponsiveSplit(tblHead, presetBtns, 1);
        tblSp.Children.Add(tblHead);

        // Table Header Row
        var headerRow = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
        headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
        headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(195) });
        headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        if (!IsCompactViewport)
            headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });

        void AddColHdr(int col, string text)
        {
            var tb = new TextBlock { Text = text, Foreground = _pal.TextMuted, FontSize = 10, FontWeight = FontWeights.Bold, Margin = new Thickness(6, 4, 6, 4) };
            Grid.SetColumn(tb, col);
            headerRow.Children.Add(tb);
        }
        AddColHdr(0, "EXIBIR");
        AddColHdr(1, "CATEGORIA");
        AddColHdr(2, "MÉTRICA");
        AddColHdr(3, "LEITURA NO SEU PC");
        if (!IsCompactViewport) AddColHdr(4, "DESCRIÇÃO");

        tblSp.Children.Add(new Border
        {
            Background = _pal.SubSurfaceBg,
            BorderBrush = _pal.Border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7, 7, 0, 0),
            Padding = new Thickness(4, 3, 4, 3),
            Child = headerRow
        });

        // Table Rows
        var rowsHost = new StackPanel();
        for (int i = 0; i < OverlayOsdConfig.Catalog.Length; i++)
        {
            var spec = OverlayOsdConfig.Catalog[i];
            string mid = spec.Id;
            bool isOn = cfg.VisibleMetrics.Contains(mid);

            var rGrid = new Grid { Margin = new Thickness(4, 5, 4, 5) };
            rGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
            rGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
            rGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(195) });
            rGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            if (!IsCompactViewport)
                rGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });

            var sw = Gauges.CreateToggleSwitch(_pal, isOn, on =>
            {
                if (on) cfg.VisibleMetrics.Add(mid);
                else cfg.VisibleMetrics.Remove(mid);
                tblTitleTb.Text = $"Tabela de Métricas do Overlay ({cfg.VisibleMetrics.Count} de {OverlayOsdConfig.Catalog.Length} ativas)";
                ApplyLiveAndSave();
            }, spec.Label);
            sw.HorizontalAlignment = HorizontalAlignment.Center;
            Grid.SetColumn(sw, 0);
            rGrid.Children.Add(sw);

            var catBdg = MakeBadge(spec.Category, accentStyle: spec.Category.StartsWith("Desempenho"));
            catBdg.HorizontalAlignment = HorizontalAlignment.Left;
            catBdg.VerticalAlignment = VerticalAlignment.Center;
            catBdg.Margin = new Thickness(4, 0, 4, 0);
            Grid.SetColumn(catBdg, 1);
            rGrid.Children.Add(catBdg);

            var nameTb = new TextBlock
            {
                Text = spec.Label,
                Foreground = _pal.TextPrimary,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 6, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(nameTb, 2);
            rGrid.Children.Add(nameTb);

            var valTb = new TextBlock
            {
                Text = ReadLiveMetricValueForTable(mid),
                Foreground = _pal.Accent,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 6, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(valTb, 3);
            rGrid.Children.Add(valTb);

            if (!IsCompactViewport)
            {
                var descTb = new TextBlock
                {
                    Text = spec.Description,
                    Foreground = _pal.TextMuted,
                    FontSize = 11,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(6, 0, 6, 0),
                    TextWrapping = TextWrapping.Wrap
                };
                Grid.SetColumn(descTb, 4);
                rGrid.Children.Add(descTb);
            }

            rowsHost.Children.Add(new Border
            {
                Background = (i % 2 == 1) ? _pal.SubSurfaceBg : Brushes.Transparent,
                BorderBrush = _pal.Divider,
                BorderThickness = new Thickness(0, 0, 0, i == OverlayOsdConfig.Catalog.Length - 1 ? 0 : 1),
                Child = rGrid
            });
        }

        tblSp.Children.Add(new Border
        {
            BorderBrush = _pal.Border,
            BorderThickness = new Thickness(1, 0, 1, 1),
            CornerRadius = new CornerRadius(0, 0, 7, 7),
            Child = rowsHost
        });

        _body.Children.Add(MakeCard(tblSp, new Thickness(14, 12, 14, 12)));
    }
}
