using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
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
    // 7. PROCESSOS — LAYOUT: FLUENT 2 MASTER-DETAIL SPLIT (TABLE + LIVE INSPECTOR)
    // =========================================================================
    private string _procSearch = "";
    private bool _procSortCpu = true;
    private bool _procOnlyUser = true;
    private ListView _procListView;
    private List<ProcessItem> _cachedProcs = new List<ProcessItem>();
    private ProcessIdentity? _selectedProcId;
    private StackPanel _procInspectorHost;

    private async void BuildProcessesPage()
    {
        _body.Children.Add(MakePageHeader(
            "Ignite Pro / Sistema & Apps / Processos",
            "Gerenciador de Processos",
            "Identidade composta (PID + criação + sessão), controle EcoQoS reversível e fechamento gracioso sem encerramento forçado.",
            MakePrimaryButton("refresh", "Atualizar Leitura", () => _ = RefreshProcessListAsync(), capsule: _theme == AppTheme.Gamer, height: 38, fontSize: 13)));

        // Toolbar
        var bar = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(240) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bar.Children.Add(MakeSearchBoxWithPlaceholder(_procSearch, "Pesquisar processo ou PID…", out var searchBox));

        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        btns.Children.Add(MakeSecondaryButton(_procSortCpu ? "● CPU" : "CPU", () => { _procSortCpu = true; RenderProcessTable(); }, 28, 11));
        var mb = MakeSecondaryButton(!_procSortCpu ? "● Memória" : "Memória", () => { _procSortCpu = false; RenderProcessTable(); }, 28, 11);
        mb.Margin = new Thickness(5, 0, 0, 0); btns.Children.Add(mb);
        var uf = MakeSecondaryButton(_procOnlyUser ? "Minha Sessão" : "Todas Sessões", () => { _procOnlyUser = !_procOnlyUser; RenderProcessTable(); }, 28, 11);
        uf.Margin = new Thickness(5, 0, 0, 0); btns.Children.Add(uf);
        var tm = MakeSecondaryButton("Gerenciador do Windows", () => LaunchExternal("taskmgr.exe"), 28, 11);
        tm.Margin = new Thickness(5, 0, 0, 0); btns.Children.Add(tm);
        Grid.SetColumn(btns, 1);
        bar.Children.Add(btns);
        _body.Children.Add(bar);

        // Master-Detail 2-Column Split (Left 63% Virtualized Table | Right 37% Live Inspector!)
        var split = new Grid();
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(63, GridUnitType.Star) });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(37, GridUnitType.Star) });

        _procListView = new ListView
        {
            Height = 395,
            Background = _pal.CardBg,
            Foreground = _pal.TextPrimary,
            BorderBrush = _pal.Border,
            BorderThickness = new Thickness(1),
            FontSize = 11.5
        };
        VirtualizingPanel.SetIsVirtualizing(_procListView, true);
        VirtualizingPanel.SetVirtualizationMode(_procListView, VirtualizationMode.Recycling);

        var gv = new GridView();
        var hdrStyle = new Style(typeof(GridViewColumnHeader));
        hdrStyle.Setters.Add(new Setter(Control.BackgroundProperty, _pal.SubSurfaceBg));
        hdrStyle.Setters.Add(new Setter(Control.ForegroundProperty, _pal.TextSecondary));
        hdrStyle.Setters.Add(new Setter(Control.BorderBrushProperty, _pal.Border));
        hdrStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0, 0, 1, 1)));
        hdrStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(7, 5, 7, 5)));
        hdrStyle.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));
        hdrStyle.Setters.Add(new Setter(Control.FontSizeProperty, 11.0));
        gv.ColumnHeaderContainerStyle = hdrStyle;

        var itemStyle = new Style(typeof(ListViewItem));
        itemStyle.Setters.Add(new Setter(Control.ForegroundProperty, _pal.TextPrimary));
        itemStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(3, 3, 3, 3)));
        _procListView.ItemContainerStyle = itemStyle;

        gv.Columns.Add(new GridViewColumn { Header = "Processo", Width = 175, DisplayMemberBinding = new System.Windows.Data.Binding("Name") });
        gv.Columns.Add(new GridViewColumn { Header = "PID", Width = 58, DisplayMemberBinding = new System.Windows.Data.Binding("Pid") });
        gv.Columns.Add(new GridViewColumn { Header = "CPU %", Width = 62, DisplayMemberBinding = new System.Windows.Data.Binding("CpuPercent") { StringFormat = "{0:F1}%" } });
        gv.Columns.Add(new GridViewColumn { Header = "Privado", Width = 78, DisplayMemberBinding = new System.Windows.Data.Binding("PrivateBytesMB") { StringFormat = "{0:F0} MB" } });
        gv.Columns.Add(new GridViewColumn { Header = "Residente", Width = 78, DisplayMemberBinding = new System.Windows.Data.Binding("WorkingSetMB") { StringFormat = "{0:F0} MB" } });
        gv.Columns.Add(new GridViewColumn { Header = "Estado", Width = 100, DisplayMemberBinding = new System.Windows.Data.Binding("StatusBadge") });
        _procListView.Resources[SystemColors.HighlightBrushKey] = _pal.NavActiveBg;
        _procListView.Resources[SystemColors.InactiveSelectionHighlightBrushKey] = _pal.NavActiveBg;
        _procListView.Resources[SystemColors.HighlightTextBrushKey] = _pal.TextPrimary;
        _procListView.Resources[SystemColors.InactiveSelectionHighlightTextBrushKey] = _pal.TextPrimary;
        _procListView.View = gv;

        var leftWrap = new Border { Margin = new Thickness(0, 0, 10, 0), Child = _procListView };
        Grid.SetColumn(leftWrap, 0);
        split.Children.Add(leftWrap);

        _procInspectorHost = new StackPanel();
        var rightCard = MakeCard(_procInspectorHost, new Thickness(14, 12, 14, 12));
        rightCard.VerticalAlignment = VerticalAlignment.Stretch;
        Grid.SetColumn(rightCard, 1);
        split.Children.Add(rightCard);
        _body.Children.Add(split);

        RenderEmptyProcessInspector();

        _procListView.SelectionChanged += (s, e) =>
        {
            if (_procListView.SelectedItem is ProcessItem sel)
            {
                _selectedProcId = sel.Identity;
                UpdateProcessInspector(sel);
            }
        };
        searchBox.TextChanged += (s, e) => { _procSearch = searchBox.Text; RenderProcessTable(); };
        await RefreshProcessListAsync();
    }

    private void RenderEmptyProcessInspector()
    {
        _procInspectorHost.Children.Clear();
        _procInspectorHost.Children.Add(new TextBlock { Text = "Inspetor de Processo", Foreground = _pal.TextPrimary, FontSize = 14, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 8) });
        _procInspectorHost.Children.Add(new TextBlock { Text = "Selecione qualquer linha na tabela à esquerda para inspecionar caminho, assinatura digital, consumo de E/S, aplicar EcoQoS ou solicitar fechamento seguro.", Foreground = _pal.TextMuted, FontSize = 12, TextWrapping = TextWrapping.Wrap });
        _procInspectorHost.Children.Add(MakeVisualGuideBox("Processos críticos do Windows, antivírus, anti-cheat e o próprio Ignite Pro ficam bloqueados em somente leitura.", false, forceMandatory: true));
    }

    private async Task RefreshProcessListAsync()
    {
        int gen = _generation;
        _cachedProcs = await ProcessManager.CollectAsync();
        if (gen != _generation || _procListView == null) return;
        RenderProcessTable();
    }

    private void RenderProcessTable()
    {
        if (_procListView == null) return;
        var q = (_procSearch ?? "").Trim();
        var filtered = _cachedProcs.Where(p =>
        {
            if (_procOnlyUser && !p.IsCurrentUserSession) return false;
            if (!string.IsNullOrEmpty(q) && p.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 && p.Pid.ToString() != q) return false;
            return true;
        });
        var sorted = (_procSortCpu
            ? filtered.OrderByDescending(p => p.CpuPercent).ThenByDescending(p => p.PrivateBytesMB).ThenBy(p => p.Pid)
            : filtered.OrderByDescending(p => p.PrivateBytesMB).ThenByDescending(p => p.CpuPercent).ThenBy(p => p.Pid)).ToList();

        _procListView.ItemsSource = sorted;
        if (_selectedProcId.HasValue)
        {
            var match = sorted.FirstOrDefault(x => x.Identity.Equals(_selectedProcId.Value));
            if (match != null) { _procListView.SelectedItem = match; UpdateProcessInspector(match); }
        }
        else if (sorted.Count > 0)
        {
            _procListView.SelectedIndex = 0;
        }
    }

    private void UpdateProcessInspector(ProcessItem item)
    {
        _procInspectorHost.Children.Clear();
        _procInspectorHost.Children.Add(new TextBlock { Text = item.Name, Foreground = _pal.TextPrimary, FontSize = 16, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis });
        var badges = new WrapPanel { Margin = new Thickness(0, 5, 0, 10) };
        var b1 = MakeBadge($"PID {item.Pid}"); b1.Margin = new Thickness(0, 0, 5, 4); badges.Children.Add(b1);
        var b2 = MakeBadge(item.StatusBadge, accentStyle: item.EcoQoSActive); b2.Margin = new Thickness(0, 0, 5, 4); badges.Children.Add(b2);
        badges.Children.Add(MakeBadge($"Sessão {item.SessionId}"));
        _procInspectorHost.Children.Add(badges);

        void KV(string k, string v)
        {
            _procInspectorHost.Children.Add(new TextBlock { Text = k, Foreground = _pal.TextMuted, FontSize = 10.5, Margin = new Thickness(0, 4, 0, 0) });
            _procInspectorHost.Children.Add(new TextBlock { Text = v, Foreground = _pal.TextSecondary, FontSize = 11.5, TextWrapping = TextWrapping.Wrap });
        }

        KV("Editor / Assinatura", item.Publisher);
        KV("Memória", $"{item.PrivateBytesMB:F1} MB privados • {item.WorkingSetMB:F1} MB residente");
        KV("CPU & E/S", $"{item.CpuPercent:F1}% CPU • {item.IoBytesPerSec / 1024.0:F1} KB/s E/S");
        KV("Caminho Local", item.ExecutablePath);
        KV("Classificação", item.AccessNote);

        _procInspectorHost.Children.Add(new Border { Height = 1, Background = _pal.Divider, Margin = new Thickness(0, 10, 0, 10) });

        if (item.CanControl)
        {
            var bEco = MakePrimaryButton("silence", item.EcoQoSActive ? "Desativar EcoQoS" : "Ativar EcoQoS (Eficiência)", () =>
            {
                var (_, msg) = ProcessManager.SetEcoQoSSafe(item.Identity, !item.EcoQoSActive);
                Notify(msg);
                _ = RefreshProcessListAsync();
            }, capsule: _theme == AppTheme.Gamer, height: 30, fontSize: 11.5);
            bEco.Margin = new Thickness(0, 0, 0, 6);
            _procInspectorHost.Children.Add(bEco);

            var bPrio = MakeSecondaryButton("Prioridade: Abaixo do Normal", () =>
            {
                var (_, msg) = ProcessManager.SetPrioritySafe(item.Identity, ProcessPriorityClass.BelowNormal);
                Notify(msg);
                _ = RefreshProcessListAsync();
            }, 28, 11.5);
            bPrio.Margin = new Thickness(0, 0, 0, 6);
            _procInspectorHost.Children.Add(bPrio);

            if (ProcessManager.ModifiedProcesses.ContainsKey(item.Identity))
            {
                var bRes = MakeSecondaryButton("Restaurar Padrão", () =>
                {
                    var (_, msg) = ProcessManager.RestoreProcess(item.Identity);
                    Notify(msg);
                    _ = RefreshProcessListAsync();
                }, 28, 11.5);
                bRes.Margin = new Thickness(0, 0, 0, 6);
                _procInspectorHost.Children.Add(bRes);
            }

            if (item.HasMainWindow)
            {
                _procInspectorHost.Children.Add(MakeSecondaryButton("Solicitar Fechamento Gracioso", async () =>
                {
                    if (!AskConfirm($"Solicitar fechamento gracioso de '{item.Name}' (PID {item.Pid})?\nSalve seus arquivos abertos antes. Não usa término forçado e não possui Desfazer.")) return;
                    var (st, msg) = await ProcessManager.RequestGracefulCloseAsync(item.Identity);
                    Notify($"[{st}] {msg}");
                    await RefreshProcessListAsync();
                }, 28, 11.5));
            }
        }
        else
        {
            _procInspectorHost.Children.Add(MakeSecondaryButton("Somente Leitura (Protegido)", () => { }, 28, 11.5, disabled: true));
        }
    }

    // =========================================================================
    // 8. SERVIÇOS — LAYOUT: FLUENT 2 MASTER-DETAIL SCM INSPECTOR
    // =========================================================================
    private string _svcSearch = "";
    private string _svcFilter = "Todos";
    private List<ServiceInfoItem> _cachedServices;
    private ServiceInfoItem _selectedService;
    private StackPanel _svcInspectorHost;

    private async void BuildServicesPage()
    {
        int gen = _generation;
        var hdrBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var optUselessBtn = MakePrimaryButton("broom", "Desativar Inúteis Recomendados", OptimizeRecommendedUselessServices, capsule: _theme == AppTheme.Gamer, height: 36, fontSize: 12);
        optUselessBtn.Margin = new Thickness(0, 0, 6, 0);
        hdrBtns.Children.Add(optUselessBtn);
        hdrBtns.Children.Add(MakeSecondaryButton("Reconsultar", () => BuildShellAndDraw(preserveScroll: true), 36, 12, iconKey: "refresh"));

        _body.Children.Add(MakePageHeader(
            "Ignite Pro / Sistema & Apps / Serviços",
            "Serviços do Windows (SCM)",
            "Desativação segura de 30+ serviços inúteis em segundo plano (SysMain, DPS, PcaSvc, IA/Copilot, Telemetria, Telefonia, Fax, Mapas) — preservando 100% Riot Vanguard (vgc/vgk), Rede e Áudio.",
            hdrBtns));

        var filterRow = MakeResponsiveSplitGrid(35, 65);
        filterRow.Margin = new Thickness(0, 0, 0, 10);
        PlaceInResponsiveSplit(filterRow, MakeSearchBoxWithPlaceholder(_svcSearch, "Pesquisar serviço (SysMain, TapiSrv…)…", out var searchBox), 0);

        var pills = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = IsCompactViewport ? HorizontalAlignment.Left : HorizontalAlignment.Right };
        foreach (var f in new[] { "Inúteis Recomendados", "Todos", "Homologados", "Em execução", "Manual", "Protegidos" })
        {
            string fl = f;
            var btn = fl == _svcFilter
                ? MakePrimaryButton(null, fl, () => { _svcFilter = fl; BuildShellAndDraw(preserveScroll: true); }, capsule: true, height: 27, fontSize: 11)
                : MakeSecondaryButton(fl, () => { _svcFilter = fl; BuildShellAndDraw(preserveScroll: true); }, height: 27, fontSize: 11);
            btn.Margin = new Thickness(4, 2, 0, 2);
            pills.Children.Add(btn);
        }
        PlaceInResponsiveSplit(filterRow, pills, 1);
        _body.Children.Add(filterRow);

        var split = MakeResponsiveSplitGrid(56, 44);

        var svcListBox = new ListBox
        {
            Height = 395,
            Background = _pal.CardBg,
            Foreground = _pal.TextPrimary,
            BorderBrush = _pal.Border,
            BorderThickness = new Thickness(1),
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(svcListBox, ScrollBarVisibility.Disabled);
        svcListBox.Resources[SystemColors.HighlightBrushKey] = _pal.NavActiveBg;
        svcListBox.Resources[SystemColors.InactiveSelectionHighlightBrushKey] = _pal.NavActiveBg;
        svcListBox.Resources[SystemColors.HighlightTextBrushKey] = _pal.TextPrimary;
        svcListBox.Resources[SystemColors.InactiveSelectionHighlightTextBrushKey] = _pal.TextPrimary;
        var leftWrap = new Border { Child = svcListBox };
        PlaceInResponsiveSplit(split, leftWrap, 0);

        _svcInspectorHost = new StackPanel();
        var rightCard = MakeCard(_svcInspectorHost, new Thickness(14, 12, 14, 12));
        PlaceInResponsiveSplit(split, rightCard, 1);
        _body.Children.Add(split);

        _svcInspectorHost.Children.Add(new TextBlock { Text = "Consultando Service Control Manager…", Foreground = _pal.TextMuted, FontSize = 12 });

        _cachedServices = await Task.Run(() => ServiceManager.DiscoverAll());
        if (gen != _generation) return;

        Action renderSvcList = () =>
        {
            svcListBox.Items.Clear();
            var q = (_svcSearch ?? "").Trim();
            var filtered = _cachedServices.Where(s =>
            {
                if (_svcFilter == "Inúteis Recomendados" && !Rules.RecommendedUselessServices.Contains(s.ServiceName)) return false;
                if (_svcFilter == "Homologados" && !s.IsHomologated) return false;
                if (_svcFilter == "Em execução" && s.Status != System.ServiceProcess.ServiceControllerStatus.Running) return false;
                if (_svcFilter == "Manual" && s.StartTypeCode != "3") return false;
                if (_svcFilter == "Protegidos" && !s.IsProtected) return false;
                if (!string.IsNullOrEmpty(q) &&
                    s.DisplayName.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                    s.ServiceName.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                    s.Category.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) return false;
                return true;
            }).Take(100).ToList();

            foreach (var svc in filtered)
            {
                var row = new Grid { Margin = new Thickness(4, 3, 4, 3) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var t = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
                t.Children.Add(new TextBlock { Text = svc.DisplayName, Foreground = _pal.TextPrimary, FontSize = 12, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                t.Children.Add(new TextBlock { Text = $"{svc.ServiceName} • {svc.StartTypeLabel} • {svc.StatusText}", Foreground = _pal.TextMuted, FontSize = 10.5, TextTrimming = TextTrimming.CharacterEllipsis });
                row.Children.Add(t);
                var bdg = MakeBadge(svc.IsHomologated ? "Homologado" : svc.IsProtected ? "Protegido" : "Leitura", accentStyle: svc.IsHomologated);
                bdg.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(bdg, 1);
                row.Children.Add(bdg);
                svcListBox.Items.Add(new ListBoxItem { Content = row, Tag = svc, Padding = new Thickness(4, 3, 4, 3), HorizontalContentAlignment = HorizontalAlignment.Stretch });
            }
            if (filtered.Count > 0)
            {
                svcListBox.SelectedIndex = 0;
                UpdateServiceInspector(filtered[0]);
            }
        };

        svcListBox.SelectionChanged += (s, e) =>
        {
            if (svcListBox.SelectedItem is ListBoxItem li && li.Tag is ServiceInfoItem svc)
            {
                _selectedService = svc;
                UpdateServiceInspector(svc);
            }
        };
        searchBox.TextChanged += (s, e) => { _svcSearch = searchBox.Text; renderSvcList(); };
        renderSvcList();
    }

    private void UpdateServiceInspector(ServiceInfoItem svc)
    {
        _svcInspectorHost.Children.Clear();
        _svcInspectorHost.Children.Add(new TextBlock { Text = svc.DisplayName, Foreground = _pal.TextPrimary, FontSize = 15, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap });
        _svcInspectorHost.Children.Add(new TextBlock { Text = $"{svc.ServiceName} • Categoria: {svc.Category}", Foreground = _pal.TextMuted, FontSize = 11, Margin = new Thickness(0, 2, 0, 8) });

        var badges = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        var b1 = MakeBadge(svc.StatusText, accentStyle: svc.Status == System.ServiceProcess.ServiceControllerStatus.Running); b1.Margin = new Thickness(0, 0, 5, 4); badges.Children.Add(b1);
        var b2 = MakeBadge(svc.StartTypeLabel); b2.Margin = new Thickness(0, 0, 5, 4); badges.Children.Add(b2);
        if (svc.TriggerCount > 0) badges.Children.Add(MakeBadge($"{svc.TriggerCount} gatilho(s)"));
        _svcInspectorHost.Children.Add(badges);

        _svcInspectorHost.Children.Add(MakeVisualGuideBox(svc.ImpactText, false, forceMandatory: true));

        void KV(string k, string v)
        {
            _svcInspectorHost.Children.Add(new TextBlock { Text = k, Foreground = _pal.TextMuted, FontSize = 10.5, Margin = new Thickness(0, 6, 0, 0) });
            _svcInspectorHost.Children.Add(new TextBlock { Text = v, Foreground = _pal.TextSecondary, FontSize = 11.5, TextWrapping = TextWrapping.Wrap });
        }
        KV("Depende de", svc.DependsOn.Count > 0 ? string.Join(", ", svc.DependsOn) : "Nenhum");
        KV("Dependentes", svc.Dependents.Count > 0 ? string.Join(", ", svc.Dependents) : "Nenhum");
        KV("Início Atrasado / Por Usuário", $"{(svc.DelayedAutoStart ? "Sim" : "Não")} / {(svc.IsPerUser ? "Sim" : "Não")}");
        if (!string.IsNullOrEmpty(svc.BlockReason)) KV("Política de Segurança", svc.BlockReason);

        _svcInspectorHost.Children.Add(new Border { Height = 1, Background = _pal.Divider, Margin = new Thickness(0, 10, 0, 10) });

        if (svc.CanModifyStartMode)
        {
            bool isDisabled = svc.StartTypeCode == "4";
            string actionLabel = isDisabled
                ? "Restaurar Modo Manual"
                : (svc.Status == System.ServiceProcess.ServiceControllerStatus.Running ? "Parar e Desativar Serviço" : "Desativar Serviço Opcional");
            _svcInspectorHost.Children.Add(MakePrimaryButton("services", actionLabel, () =>
            {
                string next = isDisabled ? "3" : "4";
                string nextLbl = isDisabled ? "Manual" : "Desativado";
                if (AskConfirm($"Alterar '{svc.DisplayName}' ({svc.ServiceName}) para {nextLbl}?\n\nImpacto: {svc.ImpactText}\nReversível pelo Histórico: Sim"))
                    RunSingleTask($"Serviço {svc.DisplayName} → {nextLbl}", () => Engine.Change(svc.ServiceName, next, $"Serviço {svc.DisplayName} ({nextLbl})"));
            }, capsule: _theme == AppTheme.Gamer, height: 32, fontSize: 11.5));
        }
        else
        {
            _svcInspectorHost.Children.Add(MakeSecondaryButton(svc.IsProtected ? "Serviço Protegido (Somente Leitura)" : "Somente Leitura", () => { }, 28, 11.5, disabled: true));
        }
    }

    private void OptimizeRecommendedUselessServices()
    {
        if (_cachedServices == null) return;
        var targets = _cachedServices
            .Where(s => Rules.RecommendedUselessServices.Contains(s.ServiceName) && s.CanModifyStartMode && s.StartTypeCode != "4")
            .ToList();

        if (targets.Count == 0)
        {
            NotifySuccess("Todos os serviços inúteis recomendados (SysMain, Telefonia, Fax, Telemetria, Mapas, etc.) já estão desativados!", "Ignite Pro • Serviços");
            return;
        }

        string listTxt = string.Join("\n", targets.Select(t => $"• {t.DisplayName} ({t.ServiceName})"));
        if (!AskConfirm(
            $"Parar e desativar {targets.Count} serviço(s) opcionais/inúteis abaixo?\n\n" +
            listTxt +
            "\n\n100% blindado: Riot Vanguard (vgc/vgk), Áudio, Rede, Windows Update e Impressão NÃO são tocados. Tudo reversível no Histórico.",
            "Ignite Pro 9.0 • Otimizar Serviços", "Desativar Selecionados"))
            return;

        var steps = targets.Select(t => new BatchStep
        {
            Id = "svc_" + t.ServiceName,
            Name = $"Desativar {t.ServiceName}",
            Work = () => Engine.Change(t.ServiceName, "4", $"Serviço {t.DisplayName} (Desativado)")
        }).ToList();

        RunBatchTasks(steps);
    }

    // =========================================================================
    // 9. INICIALIZAÇÃO — SEGUNDO PLANO (PRÉ-ABERTO) vs JANELA ABERTA + ADICIONAR APP
    // =========================================================================
    private string _startupTab = "Todos";

    private void BuildStartupManagerPage()
    {
        var entries = Engine.GetStartupEntries();
        string igniteState = Engine.ReadState("start"); // "0" = off, "1" = Segundo Plano (--tray), "2" = Janela Aberta
        bool igniteOn = igniteState == "1" || igniteState == "2";
        bool igniteBg = igniteState != "2";

        Action openAddStartupApp = () =>
        {
            var dlg = new AddStartupAppDialog(this, _pal);
            dlg.ShowDialog();
            if (dlg.Confirmed && !string.IsNullOrWhiteSpace(dlg.SelectedEntryName) && !string.IsNullOrWhiteSpace(dlg.SelectedCommandLine))
            {
                string modeTag = dlg.StartInBackground ? "Segundo Plano" : "Janela Aberta";
                RunSingleTask($"Adicionar na inicialização ({modeTag}) • " + dlg.SelectedEntryName,
                    () => Engine.SetStartupAppEntry(dlg.SelectedEntryName, dlg.SelectedCommandLine, dlg.StartInBackground));
            }
        };

        var hdrBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var winAppsBtn = MakeSecondaryButton("Apps no Windows", () => LaunchExternal("ms-settings:startupapps"), 36, 12, iconKey: "external");
        winAppsBtn.Margin = new Thickness(0, 0, 8, 0);
        hdrBtns.Children.Add(winAppsBtn);
        hdrBtns.Children.Add(MakePrimaryButton("plus", "Adicionar App", openAddStartupApp, capsule: _theme == AppTheme.Gamer, height: 36, fontSize: 12.5));

        _body.Children.Add(MakePageHeader(
            "Ignite Pro / Sistema & Apps / Inicialização",
            "Gerenciador de Inicialização",
            "Escolha quais apps iniciam pré-abertos em Segundo Plano (sem abrir tela) ou com a Janela Aberta já na primeira tela.",
            hdrBtns));

        // Hero Ignite Pro Startup Card (On/Off + Segundo Plano vs Janela Aberta)
        var heroGrid = new Grid();
        heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var hl = new StackPanel();
        var hlTop = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        hlTop.Children.Add(new TextBlock { Text = "Ignite Pro ao Iniciar o Windows", Foreground = _pal.TextPrimary, FontSize = 14.5, FontWeight = FontWeights.Bold });
        var igniteStatusBadge = MakeBadge(
            !igniteOn ? "Desativado" : (igniteBg ? "Segundo Plano (Bandeja)" : "Janela Aberta (1ª Aba)"),
            accentStyle: igniteOn);
        igniteStatusBadge.Margin = new Thickness(10, 0, 0, 0);
        hlTop.Children.Add(igniteStatusBadge);
        hl.Children.Add(hlTop);
        hl.Children.Add(new TextBlock
        {
            Text = igniteBg
                ? "Modo Segundo Plano: fica pré-aberto na bandeja sem abrir janela na tela e sem consumir CPU de renderização."
                : "Modo Janela Aberta: abre o Ignite Pro diretamente na primeira aba assim que o Windows iniciar.",
            Foreground = _pal.TextMuted,
            FontSize = 11.5,
            Margin = new Thickness(0, 3, 12, 0)
        });
        heroGrid.Children.Add(hl);

        var heroRight = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var igModeBgBtn = (igniteOn && igniteBg)
            ? MakePrimaryButton(null, "Segundo Plano", () => { }, capsule: true, height: 27, fontSize: 11)
            : MakeSecondaryButton("Segundo Plano", () =>
                RunSingleTask("Ignite Pro • Segundo Plano", () => Engine.Change("start", "1", "Ignite Pro na inicialização (Segundo Plano)")), 27, 11);
        var igModeVisBtn = (igniteOn && !igniteBg)
            ? MakePrimaryButton(null, "Janela Aberta", () => { }, capsule: true, height: 27, fontSize: 11)
            : MakeSecondaryButton("Janela Aberta", () =>
                RunSingleTask("Ignite Pro • Janela Aberta", () => Engine.Change("start", "2", "Ignite Pro na inicialização (Janela Aberta)")), 27, 11);
        igModeVisBtn.Margin = new Thickness(5, 0, 12, 0);
        heroRight.Children.Add(igModeBgBtn);
        heroRight.Children.Add(igModeVisBtn);

        var sw = Gauges.CreateToggleSwitch(_pal, igniteOn, on =>
            RunSingleTask("Inicialização do Ignite Pro", () => Engine.Change("start", on ? (igniteBg ? "1" : "2") : "0", "Inicialização automática do Ignite Pro")),
            "Iniciar Ignite Pro com o Windows");
        heroRight.Children.Add(sw);
        Grid.SetColumn(heroRight, 1);
        heroGrid.Children.Add(heroRight);

        var heroCard = MakeCard(heroGrid, new Thickness(15, 12, 15, 12));
        heroCard.Margin = new Thickness(0, 0, 0, 10);
        _body.Children.Add(heroCard);

        var hkcuItems = entries.Where(e => e.Scope.Contains("HKCU") && !e.Name.Equals("IgnitePro", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(e => e.IsEnabled).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
        var hklmItems = entries.Where(e => e.Scope.Contains("HKLM")).ToList();
        int bgCount = hkcuItems.Count(e => e.IsEnabled && e.StartsInBackground);
        int visCount = hkcuItems.Count(e => e.IsEnabled && !e.StartsInBackground);
        int offCount = hkcuItems.Count(e => !e.IsEnabled);

        // Mode Sub-Tabs: Todos | Segundo Plano | Janela Aberta | Desativados | Sistema (HKLM)
        var tabBar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        var tabs = new[]
        {
            Tuple.Create("Todos", $"Todos ({hkcuItems.Count + hklmItems.Count})"),
            Tuple.Create("Segundo Plano", $"Segundo Plano ({bgCount})"),
            Tuple.Create("Janela Aberta", $"Janela Aberta ({visCount})"),
            Tuple.Create("Desativados", $"Desativados ({offCount})"),
            Tuple.Create("Sistema", $"Sistema ({hklmItems.Count})")
        };
        foreach (var t in tabs)
        {
            string tabKey = t.Item1;
            string tabLbl = t.Item2;
            UIElement tb = _startupTab == tabKey
                ? MakePrimaryButton(null, tabLbl, () => { _startupTab = tabKey; BuildShellAndDraw(); }, capsule: true, height: 28, fontSize: 11.5)
                : MakeSecondaryButton(tabLbl, () => { _startupTab = tabKey; BuildShellAndDraw(); }, 28, 11.5);
            var wrap = new Border { Margin = new Thickness(0, 0, 6, 0), Child = tb };
            tabBar.Children.Add(wrap);
        }
        _body.Children.Add(tabBar);

        // User Startup Entries (HKCU) — Disabled items stay visible so you can re-enable in 1 click!
        if (_startupTab != "Sistema")
        {
            var filteredUser = hkcuItems.Where(e =>
                _startupTab == "Todos" ||
                (_startupTab == "Segundo Plano" && e.IsEnabled && e.StartsInBackground) ||
                (_startupTab == "Janela Aberta" && e.IsEnabled && !e.StartsInBackground) ||
                (_startupTab == "Desativados" && !e.IsEnabled)).ToList();

            var userSp = new StackPanel();
            var uHead = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            uHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            uHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            string sectionTitle = _startupTab == "Segundo Plano"
                ? $"Apps em Segundo Plano — Pré-abertos sem tela ({filteredUser.Count})"
                : _startupTab == "Janela Aberta"
                    ? $"Apps com Janela Aberta na 1ª tela ({filteredUser.Count})"
                    : _startupTab == "Desativados"
                        ? $"Apps Desativados na Inicialização ({filteredUser.Count})"
                        : $"Seus Aplicativos na Inicialização — HKCU ({filteredUser.Count})";
            uHead.Children.Add(new TextBlock { Text = sectionTitle, Foreground = _pal.TextPrimary, FontSize = 13.5, FontWeight = FontWeights.Bold });
            var uBadge = MakeBadge("Desmarcar não apaga • Reative em 1 clique");
            Grid.SetColumn(uBadge, 1);
            uHead.Children.Add(uBadge);
            userSp.Children.Add(uHead);

            if (filteredUser.Count == 0)
            {
                string emptyMsg = _startupTab == "Segundo Plano"
                    ? "Nenhum app ativo está marcado para abrir em Segundo Plano ainda."
                    : _startupTab == "Janela Aberta"
                        ? "Nenhum app ativo está marcado para abrir com Janela Aberta."
                        : _startupTab == "Desativados"
                            ? "Nenhum aplicativo desativado. Quando você desmarcar algum app, ele ficará salvo aqui para reativar quando quiser."
                            : "Nenhum aplicativo de usuário configurado na inicialização ainda. Clique em \"+ Adicionar App\" acima.";
                userSp.Children.Add(new TextBlock { Text = emptyMsg, Foreground = _pal.TextMuted, FontSize = 12, Margin = new Thickness(0, 4, 0, 4), TextWrapping = TextWrapping.Wrap });
            }
            else
            {
                bool first = true;
                foreach (var e in filteredUser)
                {
                    if (!first) userSp.Children.Add(new Border { Height = 1, Background = _pal.Divider, Margin = new Thickness(0, 6, 0, 6) });
                    first = false;
                    var item = e;

                    var row = new Grid { Opacity = item.IsEnabled ? 1.0 : 0.72 };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    // Native App Icon
                    var ico = !string.IsNullOrWhiteSpace(item.ExecutablePath) ? AppIconExtractor.GetIcon(item.ExecutablePath) : null;
                    UIElement iconEl = ico != null
                        ? (UIElement)new Image { Source = ico, Width = 20, Height = 20, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left }
                        : VectorIcons.Create("rocket", _pal.Accent, 16);
                    row.Children.Add(iconEl);

                    // Title + Mode Description
                    var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
                    var nameRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    nameRow.Children.Add(new TextBlock { Text = item.Name, Foreground = _pal.TextPrimary, FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                    if (!item.IsEnabled)
                    {
                        var offBdg = MakeBadge("Desativado");
                        offBdg.Margin = new Thickness(8, 0, 0, 0);
                        nameRow.Children.Add(offBdg);
                    }
                    mid.Children.Add(nameRow);
                    mid.Children.Add(new TextBlock { Text = item.ImpactHint, Foreground = _pal.TextMuted, FontSize = 10.5, TextTrimming = TextTrimming.CharacterEllipsis });
                    Grid.SetColumn(mid, 1);
                    row.Children.Add(mid);

                    // 1-Click Mode Switcher (Segundo Plano | Janela Aberta) + Persistent On/Off Toggle
                    var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    if (item.IsEnabled)
                    {
                        UIElement bgBtn = item.StartsInBackground
                            ? MakePrimaryButton(null, "Segundo Plano", () => { }, capsule: true, height: 25, fontSize: 10.5)
                            : MakeSecondaryButton("Segundo Plano", () =>
                            {
                                RunSingleTask($"Segundo Plano • {item.Name}",
                                    () => Engine.SetStartupAppEntry(item.Name, item.Command, startInBackground: true));
                            }, 25, 10.5);

                        UIElement visBtn = !item.StartsInBackground
                            ? MakePrimaryButton(null, "Janela Aberta", () => { }, capsule: true, height: 25, fontSize: 10.5)
                            : MakeSecondaryButton("Janela Aberta", () =>
                            {
                                RunSingleTask($"Janela Aberta • {item.Name}",
                                    () => Engine.SetStartupAppEntry(item.Name, item.Command, startInBackground: false));
                            }, 25, 10.5);
                        if (visBtn is FrameworkElement feVis) feVis.Margin = new Thickness(5, 0, 10, 0);

                        right.Children.Add(bgBtn);
                        right.Children.Add(visBtn);
                    }
                    else
                    {
                        // Small forget button only if user really wants to clear a disabled item from list
                        var delBtn = MakeSecondaryButton("Remover da Lista", () =>
                        {
                            if (AskConfirm($"Remover '{item.Name}' definitivamente da lista de desativados?", "Ignite Pro • Inicialização", "Remover", danger: true))
                            {
                                Engine.ForgetDisabledStartupItem(item.Name);
                                BuildShellAndDraw();
                            }
                        }, 25, 10.5, iconKey: "trash");
                        delBtn.Margin = new Thickness(0, 0, 10, 0);
                        right.Children.Add(delBtn);
                    }

                    right.Children.Add(Gauges.CreateToggleSwitch(_pal, item.IsEnabled, on =>
                    {
                        RunSingleTask((on ? "Reativar" : "Desativar") + " inicialização • " + item.Name,
                            () => Engine.SetStartupItemEnabled(item.Name, item.Command, on, item.StartsInBackground));
                    }, item.Name));
                    Grid.SetColumn(right, 2);
                    row.Children.Add(right);

                    userSp.Children.Add(row);
                }
            }

            var userCard = MakeCard(userSp, new Thickness(14, 12, 14, 12));
            userCard.Margin = new Thickness(0, 0, 0, 10);
            _body.Children.Add(userCard);
        }

        // System / Protected Entries (HKLM) shown in "Todos" and "Sistema"
        if (_startupTab == "Todos" || _startupTab == "Sistema")
        {
            var rightSp = new StackPanel();
            rightSp.Children.Add(new TextBlock { Text = $"Computador & Drivers — HKLM ({hklmItems.Count} protegidos)", Foreground = _pal.TextPrimary, FontSize = 13.5, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 8) });
            if (hklmItems.Count == 0) rightSp.Children.Add(new TextBlock { Text = "Nenhuma entrada global detectada.", Foreground = _pal.TextMuted, FontSize = 12 });
            bool f2 = true;
            foreach (var e in hklmItems)
            {
                if (!f2) rightSp.Children.Add(new Border { Height = 1, Background = _pal.Divider, Margin = new Thickness(0, 5, 0, 5) });
                f2 = false;
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var ts = new StackPanel();
                ts.Children.Add(new TextBlock { Text = e.Name, Foreground = _pal.TextPrimary, FontSize = 12, FontWeight = FontWeights.SemiBold });
                ts.Children.Add(new TextBlock { Text = e.ImpactHint, Foreground = _pal.TextMuted, FontSize = 10.5 });
                g.Children.Add(ts);
                var lb = MakeBadge("Protegido");
                Grid.SetColumn(lb, 1);
                g.Children.Add(lb);
                rightSp.Children.Add(g);
            }
            var rc = MakeCard(rightSp, new Thickness(14, 12, 14, 12));
            _body.Children.Add(rc);
        }
    }

    // =========================================================================
    // 10. HISTÓRICO — TIMELINE + LIMPAR ERROS + APAGAR TODO O HISTÓRICO
    // =========================================================================
    private string _histFilter = "Todas";

    private void BuildHistoryPage()
    {
        int errCount = Log.Count(e => e.Status == "Falhou" || e.Status == "Recusado" || e.Status == "Conflito externo" || e.Status == "Ignorado" || e.Status == "Aguardando verificação" || e.Status == "Pendente");
        string diskSize = Engine.Journal != null ? Engine.Journal.GetDiskSizeLabel() : "0 B";

        var hdrActions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (errCount > 0)
        {
            var clrErrBtn = MakeSecondaryButton($"Apagar Erros ({errCount})", () =>
            {
                if (AskConfirm($"Apagar {errCount} registro(s) de erro/falha/recusados do histórico?\n\nAs operações aplicadas com sucesso continuam salvas para desfazer depois.", "Ignite Pro • Apagar Erros", "Apagar Erros", danger: true))
                {
                    int n = Engine.Journal.ClearErrorEntries();
                    NotifySuccess($"{n} registro(s) de erro removidos do histórico.", "Ignite Pro • Histórico");
                    BuildShellAndDraw();
                }
            }, 34, 11.5, iconKey: "warning", variant: "danger");
            clrErrBtn.Margin = new Thickness(0, 0, 6, 0);
            hdrActions.Children.Add(clrErrBtn);
        }

        if (Log.Count > 0)
        {
            var clrAllBtn = MakeSecondaryButton("Limpar Histórico", () =>
            {
                if (AskConfirm($"Apagar TODOS os {Log.Count} registro(s) do histórico e arquivos de backup ({diskSize}) para liberar espaço?\n\nAviso: após limpar, não será possível usar o botão 'Desfazer' para alterações antigas.", "Ignite Pro • Limpar Todo o Histórico", "Apagar Tudo", danger: true))
                {
                    int n = Engine.Journal.ClearAllEntries();
                    NotifySuccess($"Histórico limpo com sucesso ({n} registros e arquivos de backup removidos).", "Ignite Pro • Histórico");
                    BuildShellAndDraw();
                }
            }, 34, 11.5, iconKey: "trash", variant: "danger");
            clrAllBtn.Margin = new Thickness(0, 0, 6, 0);
            hdrActions.Children.Add(clrAllBtn);
        }

        hdrActions.Children.Add(MakePrimaryButton("refresh", "Conferir Estado", ReconcileAllJournalEntries, capsule: _theme == AppTheme.Gamer, height: 34, fontSize: 12));

        _body.Children.Add(MakePageHeader(
            "Ignite Pro / Controle / Histórico",
            "Linha do Tempo de Alterações",
            $"Diário transacional v2 com reversão segura • {Log.Count} registro(s) • Espaço em disco: {diskSize}",
            hdrActions));

        var pills = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        foreach (var f in new[] { "Todas", "Ativas", "Restauradas", "Conflitos", "Erros" })
        {
            string fl = f;
            var b = fl == _histFilter
                ? MakePrimaryButton(null, fl, () => { _histFilter = fl; BuildShellAndDraw(); }, capsule: true, height: 27, fontSize: 11)
                : MakeSecondaryButton(fl, () => { _histFilter = fl; BuildShellAndDraw(); }, height: 27, fontSize: 11);
            b.Margin = new Thickness(0, 0, 6, 0);
            pills.Children.Add(b);
        }
        _body.Children.Add(pills);

        var items = Log.Where(e =>
        {
            if (_histFilter == "Ativas") return e.Status == "Aplicado" || e.Status == "Concluído";
            if (_histFilter == "Restauradas") return e.Status == "Restaurado";
            if (_histFilter == "Conflitos") return e.Status == "Conflito externo" || e.Status == "Aguardando verificação" || e.Status == "Pendente";
            if (_histFilter == "Erros") return e.Status == "Falhou" || e.Status == "Recusado" || e.Status == "Ignorado";
            return true;
        }).Take(40).ToList();

        if (items.Count == 0)
        {
            _body.Children.Add(MakeCard(new TextBlock { Text = "Nenhuma operação registrada neste filtro. Todas as otimizações aplicadas aparecerão aqui com opção de Desfazer.", Foreground = _pal.TextMuted, FontSize = 12.5, Margin = new Thickness(4, 12, 4, 12) }));
            return;
        }

        foreach (var entry in items)
        {
            var e = entry;
            Brush stripColor = e.Status == "Restaurado" ? ThemePalette.B("#22C55E")
                             : (e.Status == "Aplicado" || e.Status == "Concluído") ? _pal.Accent
                             : ThemePalette.B("#F59E0B");

            var rowGrid = new Grid();
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            rowGrid.Children.Add(new Border { Width = 4, Background = stripColor, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 2, 0, 2) });

            var mid = new StackPanel { Margin = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            mid.Children.Add(new TextBlock { Text = e.Label, Foreground = _pal.TextPrimary, FontSize = 13, FontWeight = FontWeights.Bold });
            mid.Children.Add(new TextBlock { Text = $"{e.When} • {e.Status} • Escopo: {e.Scope} • Antes: {e.PreState} → Depois: {e.PostStateExpected}", Foreground = _pal.TextMuted, FontSize = 11, Margin = new Thickness(0, 2, 0, 0) });
            Grid.SetColumn(mid, 1);
            rowGrid.Children.Add(mid);

            var acts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (!e.Irreversible && e.Status != "Restaurado" && e.Status != "Falhou" && e.Status != "Recusado")
            {
                acts.Children.Add(MakeSecondaryButton(Apps.ContainsKey(e.TargetId) ? "Reinstalar na Loja" : "Desfazer", () =>
                {
                    if (AskConfirm($"Restaurar esta operação?\n\n{e.Label}\nAntes: {e.PreState} | Atual esperado: {e.PostStateExpected}"))
                        RunSingleTask("Restaurar: " + e.Label, () => { Engine.Undo(e); return new StepOutcome { Status = StepStatus.Applied, Message = "Restaurado com sucesso." }; });
                }, 26, 11));
                var chk = MakeSecondaryButton("Conferir", () => ReconcileSingleEntry(e), 26, 11);
                chk.Margin = new Thickness(6, 0, 0, 0);
                acts.Children.Add(chk);
            }
            else
            {
                acts.Children.Add(MakeBadge(e.Status, accentStyle: e.Status == "Restaurado"));
            }
            Grid.SetColumn(acts, 2);
            rowGrid.Children.Add(acts);

            var card = MakeCard(rowGrid, new Thickness(12, 10, 12, 10), 9);
            card.Margin = new Thickness(0, 0, 0, 7);
            _body.Children.Add(card);
        }
    }

    private void ReconcileSingleEntry(JournalEntry e)
    {
        RunSingleTask("Conferir: " + e.Label, () =>
        {
            string now = Engine.ReadState(e.TargetId);
            string st = Rules.CanUndo(e.PreState, now) ? "Restaurado" : Rules.CanUndo(e.PostStateExpected, now) ? "Aplicado" : "Conflito externo";
            Engine.Journal.Complete(e, now, st);
            return new StepOutcome { Status = StepStatus.Applied, Message = $"Estado atual: {st} ({now})." };
        });
    }

    private void ReconcileAllJournalEntries()
    {
        var pending = Log.Where(e => !e.Irreversible && e.Status != "Restaurado").Take(15).ToList();
        if (pending.Count == 0) { Notify("Não há entradas ativas ou pendentes para conferir."); return; }
        RunBatchTasks(pending.Select(e => new BatchStep
        {
            Id = e.OperationId,
            Name = "Conferir " + e.Label,
            Work = () =>
            {
                string now = Engine.ReadState(e.TargetId);
                string st = Rules.CanUndo(e.PreState, now) ? "Restaurado" : Rules.CanUndo(e.PostStateExpected, now) ? "Aplicado" : "Conflito externo";
                Engine.Journal.Complete(e, now, st);
                return new StepOutcome { Status = StepStatus.Applied, Message = st };
            }
        }).ToList());
    }

    // =========================================================================
    // 11. CONFIGURAÇÕES — 4 SUBTABS: GERAL, ATUALIZAÇÕES & LGPD, MEU PC, SOBRE & WIKI
    // =========================================================================
    private int _settingsTab;
    private string _wikiSearch = "";
    private UpdateCheckResult _lastUpdateCheck;

    private void BuildSettingsPage()
    {
        _body.Children.Add(MakePageHeader(
            "Ignite Pro / Controle / Configurações",
            "Configurações, Atualizações & Wiki",
            "Aparência, atualizações oficiais verificadas por SHA-256, peças do seu computador e enciclopédia completa das funções.",
            MakePrimaryButton("history", "Abrir Histórico", () => Navigate(AppPage.History), capsule: _theme == AppTheme.Gamer, height: 38, fontSize: 13)));

        if (Engine.GamerModeActive)
        {
            var bg = new Grid();
            bg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var bt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            bt.Children.Add(new TextBlock { Text = _theme == AppTheme.Gamer ? "Modo Gamer Ativo — Desempenho Máximo (Tema Vermelho)" : "Modo Gamer Ativo — Desempenho Máximo (Tema Personalizado)", Foreground = _pal.StatusPillFg, FontSize = 13, FontWeight = FontWeights.Bold });
            bt.Children.Add(new TextBlock { Text = "Você pode alternar livremente entre Escuro, Claro e Gamer sem desativar o desempenho máximo.", Foreground = _pal.TextSecondary, FontSize = 11 });
            bg.Children.Add(bt);

            var btnGroup = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var switchThemeBtn = MakeSecondaryButton(_theme == AppTheme.Gamer ? "Usar Tema Escuro" : "Usar Tema Vermelho",
                () => SetTheme(_theme == AppTheme.Gamer ? AppTheme.Dark : AppTheme.Gamer), 30, 11.5);
            btnGroup.Children.Add(switchThemeBtn);
            var off = MakePrimaryButton("check", "Desativar Modo Gamer", () => ToggleGamerExtremeMode(false), capsule: true, height: 30, fontSize: 11.5);
            off.Margin = new Thickness(8, 0, 0, 0);
            btnGroup.Children.Add(off);

            Grid.SetColumn(btnGroup, 1);
            bg.Children.Add(btnGroup);
            var bCard = MakeCard(bg, new Thickness(14, 9, 14, 9));
            bCard.BorderBrush = _pal.Accent;
            bCard.Margin = new Thickness(0, 0, 0, 10);
            _body.Children.Add(bCard);
        }

        // 4 Clean Settings Subtabs (Responsive 4 -> 2 -> 2)
        var stGrid = MakeResponsiveUniformGrid(4, 2, 2);
        stGrid.Margin = new Thickness(-4, 0, -4, 12);
        var stSpecs = new[]
        {
            ("settings", "Geral & Aparência"),
            ("download", "Atualizações"),
            ("cpu", "Meu Computador (Peças)"),
            ("book", "Sobre & Wiki")
        };
        for (int i = 0; i < 4; i++)
        {
            int idx = i;
            UIElement b = _settingsTab == i
                ? MakePrimaryButton(stSpecs[i].Item1, stSpecs[i].Item2, () => { _settingsTab = idx; BuildShellAndDraw(); }, capsule: false, height: 32, fontSize: 11.5)
                : MakeSecondaryButton(stSpecs[i].Item2, () => { _settingsTab = idx; BuildShellAndDraw(); }, height: 32, fontSize: 11.5, iconKey: stSpecs[i].Item1);
            var w = new Border { Margin = new Thickness(4, 2, 4, 2), Child = b };
            stGrid.Children.Add(w);
        }
        _body.Children.Add(stGrid);

        switch (_settingsTab)
        {
            case 0: BuildSettingsGeneralTab(); break;
            case 1: BuildSettingsUpdatesLgpdTab(); break;
            case 2: BuildSettingsHardwareTab(); break;
            case 3: BuildSettingsWikiTab(); break;
        }
    }

    private void BuildSettingsGeneralTab()
    {
        var tGrid = MakeResponsiveUniformGrid(3, 3, 1);
        tGrid.Margin = new Thickness(-4, 0, -4, 12);

        var sw1 = MakeThemePreviewCard("Claro", "Fundo branco limpo • Alto contraste", "#F8FAFC", "#FFFFFF", "#E11D48", _theme == AppTheme.Light, () => SetTheme(AppTheme.Light));
        var sw2 = MakeThemePreviewCard("Escuro", "Azul profundo • Conforto noturno", "#0E121D", "#1B2233", "#8B5CF6", _theme == AppTheme.Dark, () => SetTheme(AppTheme.Dark));
        var sw3 = MakeThemePreviewCard("Gamer", "Preto carmesim • Modo Jogos", "#10070A", "#220D14", "#FF2A4B", _theme == AppTheme.Gamer, () => SetTheme(AppTheme.Gamer));
        sw1.Margin = new Thickness(4); sw2.Margin = new Thickness(4); sw3.Margin = new Thickness(4);
        tGrid.Children.Add(sw1); tGrid.Children.Add(sw2); tGrid.Children.Add(sw3);
        _body.Children.Add(tGrid);

        var rows = new StackPanel();
        rows.Children.Add(MakeSettingRow("gamepad", "Tema Vermelho no Modo Gamer", "Desative para manter o tema Escuro ou Claro mesmo com o Modo Gamer (desempenho máximo) ligado",
            Gauges.CreateToggleSwitch(_pal, _gamerAutoRedTheme, on => SetGamerAutoRedTheme(on), "Tema Vermelho no Modo Gamer")));
        rows.Children.Add(new Border { Height = 1, Background = _pal.Divider });
        rows.Children.Add(MakeSettingRow("info", "Guias Visuais", "Mostrar explicações contextuais dentro dos cartões",
            Gauges.CreateToggleSwitch(_pal, _guides, on => { _guides = on; if (_guides) File.Delete(PrefPath("noguides")); else File.WriteAllText(PrefPath("noguides"), "1"); BuildShellAndDraw(); }, "Guias Visuais")));
        rows.Children.Add(new Border { Height = 1, Background = _pal.Divider });
        rows.Children.Add(MakeSettingRow("check", "Notificações", "Exibir resumo quando uma otimização terminar",
            Gauges.CreateToggleSwitch(_pal, _notifications, on => { _notifications = on; if (_notifications) File.Delete(PrefPath("nonotify")); else File.WriteAllText(PrefPath("nonotify"), "1"); }, "Notificações")));
        rows.Children.Add(new Border { Height = 1, Background = _pal.Divider });

        var pingBtns = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var host in new[] { "1.1.1.1", "8.8.8.8", "9.9.9.9" })
        {
            string h = host;
            var pb = TelemetryEngine.PingTargetHost == h
                ? MakePrimaryButton(null, h, () => { TelemetryEngine.PingTargetHost = h; BuildShellAndDraw(); }, capsule: true, height: 24, fontSize: 11)
                : MakeSecondaryButton(h, () => { TelemetryEngine.PingTargetHost = h; BuildShellAndDraw(); }, 24, 11);
            pb.Margin = new Thickness(4, 0, 0, 0);
            pingBtns.Children.Add(pb);
        }
        var modeBtn = MakeSecondaryButton(_lightModeSampling ? "Intervalo: 5s (Leve)" : "Intervalo: 2s", () =>
        {
            _lightModeSampling = !_lightModeSampling;
            _timer.Interval = TimeSpan.FromSeconds(_lightModeSampling ? 5 : 2);
            BuildShellAndDraw();
        }, 24, 11);
        modeBtn.Margin = new Thickness(8, 0, 0, 0);
        pingBtns.Children.Add(modeBtn);
        rows.Children.Add(MakeSettingRow("network", "Ping ICMP & Frequência", "Servidor de referência de latência e taxa de coleta", pingBtns));
        rows.Children.Add(new Border { Height = 1, Background = _pal.Divider });

        var toolsBtns = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var pair in new[] { ("Segurança", "windowsdefender:"), ("Drivers", "devmgmt.msc"), ("Update", "ms-settings:windowsupdate"), ("Rede/DNS", "ncpa.cpl"), ("Dados Locais", Engine.Root) })
        {
            var p = pair;
            var b = MakeSecondaryButton(p.Item1, () => LaunchExternal(p.Item2), 25, 11);
            b.Margin = new Thickness(4, 0, 0, 0);
            toolsBtns.Children.Add(b);
        }
        rows.Children.Add(MakeSettingRow("settings", "Ferramentas do Windows", "Drivers, segurança, rede, atualizações e pasta do diário", toolsBtns));
        _body.Children.Add(MakeCard(rows, new Thickness(14, 6, 14, 6)));
    }

    private void BuildSettingsUpdatesLgpdTab()
    {
        string currentRepo = UpdateService.LoadConfiguredRepo(Engine.Root);

        // 1. Official Updates Card (HTTPS TLS 1.2+, Domain Allowlist, Mandatory SHA-256 — Zero personal/repo link exposed in UI!)
        var updSp = new StackPanel();
        var top = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var tl = new StackPanel();
        tl.Children.Add(new TextBlock { Text = $"Atualizações Oficiais — Versão Atual: v{Rules.AppVersion}", Foreground = _pal.TextPrimary, FontSize = 14.5, FontWeight = FontWeights.Bold });
        tl.Children.Add(new TextBlock { Text = "Notificação discreta apenas dentro do aplicativo (nunca usa notificações do Windows). Valida HTTPS (TLS 1.2+) e hash SHA-256 obrigatório antes de instalar.", Foreground = _pal.TextMuted, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
        top.Children.Add(tl);

        var statusBadge = MakeBadge(_lastUpdateCheck == null ? "Pronto" : _lastUpdateCheck.UpdateAvailable ? "Atualização disponível" : "Atualizado", accentStyle: _lastUpdateCheck?.UpdateAvailable == true);
        Grid.SetColumn(statusBadge, 1);
        top.Children.Add(statusBadge);
        updSp.Children.Add(top);

        var actBar = new Grid { Margin = new Thickness(0, 2, 0, 8) };
        actBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        actBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var autoRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        autoRow.Children.Add(Gauges.CreateToggleSwitch(_pal, _autoCheckUpdatesOnStart, on =>
        {
            _autoCheckUpdatesOnStart = on;
            try
            {
                if (on) File.Delete(PrefPath("noautoupdate"));
                else File.WriteAllText(PrefPath("noautoupdate"), "1");
            }
            catch { }
            BuildShellAndDraw();
        }, "Verificar atualizações ao abrir o app"));
        autoRow.Children.Add(new TextBlock
        {
            Text = "Verificar atualizações automaticamente ao abrir (aviso apenas dentro do app)",
            Foreground = _pal.TextSecondary,
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 12, 0)
        });
        actBar.Children.Add(autoRow);

        var checkBtn = MakePrimaryButton("download", _checkingUpdates ? "Verificando…" : "Verificar Atualizações", () => _ = CheckForUpdatesSilentlyAsync(userInitiated: true), capsule: true, height: 32, fontSize: 12);
        Grid.SetColumn(checkBtn, 1);
        actBar.Children.Add(checkBtn);
        updSp.Children.Add(actBar);

        if (_lastUpdateCheck != null)
        {
            var resBox = new StackPanel();
            resBox.Children.Add(new TextBlock { Text = _lastUpdateCheck.StatusMessage, Foreground = _lastUpdateCheck.UpdateAvailable ? _pal.Accent : _pal.TextPrimary, FontSize = 12.5, FontWeight = FontWeights.SemiBold });
            if (!string.IsNullOrWhiteSpace(_lastUpdateCheck.ReleaseNotes))
                resBox.Children.Add(new TextBlock { Text = _lastUpdateCheck.ReleaseNotes, Foreground = _pal.TextMuted, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8), MaxHeight = 70 });

            if (_lastUpdateCheck.UpdateAvailable && (_lastUpdateCheck.CanDirectUpdate || !string.IsNullOrEmpty(_lastUpdateCheck.InstallerDownloadUrl)))
            {
                var actRow = new StackPanel { Orientation = Orientation.Horizontal };
                actRow.Children.Add(MakePrimaryButton("download", $"Atualizar Diretamente para v{_lastUpdateCheck.LatestVersion} (Sem Reinstalar)", () => _ = TriggerQuickUpdateDownloadAsync(), capsule: true, height: 32, fontSize: 12));
                resBox.Children.Add(actRow);
            }
            updSp.Children.Add(new Border { Background = _pal.SubSurfaceBg, BorderBrush = _pal.Border, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(11, 9, 11, 9), Child = resBox });
        }

        // Compact Privacy / LGPD notice inside Updates tab with redirect to GitHub docs
        updSp.Children.Add(new Border { Height = 1, Background = _pal.Divider, Margin = new Thickness(0, 12, 0, 10) });
        var privGrid = new Grid();
        privGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        privGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var privLeft = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        privLeft.Children.Add(new TextBlock { Text = "Termos de Privacidade & LGPD (Lei nº 13.709/2018)", Foreground = _pal.TextPrimary, FontSize = 12.5, FontWeight = FontWeights.SemiBold });
        privLeft.Children.Add(new TextBlock { Text = "Zero telemetria externa, dados 100% locais (%LOCALAPPDATA%\\IgnitePro7) e verificação obrigatória de integridade SHA-256 nas atualizações.", Foreground = _pal.TextMuted, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
        privGrid.Children.Add(privLeft);

        var privBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var openFolderBtn = MakeSecondaryButton("Dados Locais", () => LaunchExternal(Engine.Root), 28, 11, iconKey: "folder");
        openFolderBtn.Margin = new Thickness(0, 0, 6, 0);
        privBtns.Children.Add(openFolderBtn);
        privBtns.Children.Add(MakeSecondaryButton("Ver Termos LGPD no GitHub", () => LaunchExternal("https://ignite-pro.pages.dev/privacidade"), 28, 11, iconKey: "external", variant: "accent"));
        Grid.SetColumn(privBtns, 1);
        privGrid.Children.Add(privBtns);
        updSp.Children.Add(privGrid);

        var updCard = MakeCard(updSp, new Thickness(15, 13, 15, 13));
        updCard.BorderBrush = _pal.Accent;
        _body.Children.Add(updCard);
    }

    private void BuildSettingsHardwareTab()
    {
        var parts = HardwareInventory.CollectDetailedParts(_snap);
        var grid = MakeResponsiveUniformGrid(2, 2, 1);
        foreach (var part in parts)
        {
            var sp = new StackPanel();
            var top = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
            top.Children.Add(VectorIcons.Create(part.IconKey, _pal.Accent, 16));
            top.Children.Add(new TextBlock { Text = part.Category, Foreground = _pal.TextMuted, FontSize = 11, FontWeight = FontWeights.SemiBold, Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(top);

            sp.Children.Add(new TextBlock { Text = part.ModelName, Foreground = _pal.TextPrimary, FontSize = 14, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap });
            sp.Children.Add(new TextBlock { Text = part.TechnicalSpecs, Foreground = _pal.Accent, FontSize = 11, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 6) });
            sp.Children.Add(new TextBlock { Text = part.PlainExplanation, Foreground = _pal.TextSecondary, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, LineHeight = 15.5 });
            sp.Children.Add(MakeVisualGuideBox(part.HowIgniteHelps, false, forceMandatory: true));

            var card = MakeCard(sp, new Thickness(13, 11, 13, 11));
            card.Margin = new Thickness(0, 0, 8, 8);
            grid.Children.Add(card);
        }
        _body.Children.Add(grid);
    }

    private void BuildSettingsWikiTab()
    {
        // App Overview Hero Card
        var aboutSp = new StackPanel();
        aboutSp.Children.Add(new TextBlock { Text = $"Sobre o Ignite Pro {Rules.DisplayVersion} (v{Rules.AppVersion})", Foreground = _pal.TextPrimary, FontSize = 15, FontWeight = FontWeights.Bold });
        aboutSp.Children.Add(new TextBlock
        {
            Text = "O Ignite Pro é um otimizador de desempenho e central gamer nativo para Windows 10/11 (C# WPF), projetado para entregar fluidez real, baixa latência, controle total sobre apps/serviços/processos e telemetria honesta de hardware — sem driver de kernel, sem telemetria oculta e com reversão transacional de todas as alterações.",
            Foreground = _pal.TextSecondary,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 5, 0, 8),
            LineHeight = 17
        });
        var focusRow = new WrapPanel();
        foreach (var tag in new[] { "Desempenho Real (powrprof.dll)", "100% Reversível (Diário v2)", "Zero Driver de Kernel", "Seguro com Anti-Cheat", "Privacidade LGPD", "Remoção Edge sem quebrar WebView2" })
        {
            var b = MakeBadge(tag, accentStyle: true);
            b.Margin = new Thickness(0, 0, 6, 4);
            focusRow.Children.Add(b);
        }
        aboutSp.Children.Add(focusRow);
        var aboutCard = MakeCard(aboutSp, new Thickness(15, 12, 15, 12));
        aboutCard.Margin = new Thickness(0, 0, 0, 12);
        _body.Children.Add(aboutCard);

        // Searchable Interactive Wiki of All Functions!
        var wikiTop = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        wikiTop.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        wikiTop.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(285) });
        wikiTop.Children.Add(new TextBlock { Text = "Wiki das Funções & Glossário Técnico", Foreground = _pal.TextPrimary, FontSize = 14, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
        var searchEl = MakeSearchBoxWithPlaceholder(_wikiSearch, "Pesquisar na Wiki (ex.: EcoQoS, LGPD)…", out var wBox);
        Grid.SetColumn(searchEl, 1);
        wikiTop.Children.Add(searchEl);
        _body.Children.Add(wikiTop);

        var wikiEntries = new[]
        {
            ("Dashboard (Telemetria Real)", "Monitora CPU (uso e clock boost real via % Processor Performance), RAM (uso ativo + Standby Cache), GPU (VRAM global + temperatura WDDM sem driver) e Rede (ping ICMP, jitter e Mbps)."),
            ("Modo Gamer Global & Perfis por Categoria", "Muda toda a interface para o tema vermelho carmesim, ativa o plano Ignite Máximo (100% núcleos, Turbo Agressivo, PROCFREQMAX=0, PCIe ASPM e USB Suspend desligados), aplica EcoQoS em apps de fundo e organiza jogos em categorias com arquivos individuais .cfg."),
            ("Energia & CPU (CPMINCORES / PERFBOOSTMODE / PROCFREQMAX)", "CPMINCORES=100% evita que núcleos sejam estacionados; PERFBOOSTMODE=2 libera o Turbo Boost Agressivo (Precision Boost / Intel Turbo); PROCFREQMAX=0 remove qualquer teto artificial de MHz na tomada sem afetar a bateria."),
            ("Por que o Clock difere do Gerenciador de Tarefas?", "Em builds recentes do Windows 11 com CPUs AMD Ryzen, o Gerenciador de Tarefas pode travar visualmente no clock base (ex.: 3,40 GHz). O Ignite Pro lê o contador real de hardware APERF/MPERF (% Processor Performance), exibindo o boost verdadeiro (ex.: 3,66 GHz)."),
            ("Memory Cleaner (Working Set vs Standby Cache)", "O Standby Cache guarda arquivos recentes para abrir programas mais rápido e o Windows libera sozinho quando um jogo precisa. O botão Otimizar Working Set reduz apenas memória ociosa de apps em segundo plano sem destruir o cache do sistema."),
            ("Disk Optimizer (TRIM & Proteção contra Symlinks)", "Exibe todas as unidades (SSD/HDD/USB), limpa pastas temporárias ignorando links simbólicos (ReparsePoint) e pastas pessoais, e abre o otimizador nativo do Windows para TRIM seguro em SSDs."),
            ("Desinstalar Apps & Microsoft Edge (WebView2 Preservado)", "Inventaria programas Desktop (Win32/MSI), apps da Microsoft Store (UWP) e o Microsoft Edge. Remove o navegador Edge via setup.exe oficial mantendo 100% intacto o Microsoft Edge WebView2 Runtime usado por aplicativos do Windows."),
            ("Processos (Identidade Composta & EcoQoS)", "Verifica PID + Hora de Criação + Sessão no mesmo handle para impedir erro por PID reciclado. EcoQoS (Modo Eficiência) reduz consumo de tarefas de fundo. Fechar programa envia sinal gracioso pela janela, sem matar documentos não salvos."),
            ("Serviços do Windows (SCM)", "Consulta gatilhos, início atrasado e dependências bidirecionais via advapi32.dll. Protege Defender, Firewall, Update, áudio, rede e anti-cheat; permite alternar apenas serviços opcionais homologados, parados e sem dependentes."),
            ("Histórico (Diário Transacional v2)", "Grava a intenção em disco com checksum SHA-256 e backup .bak antes de tocar no Windows. Detecta alterações externas para não sobrescrever ajustes manuais e permite desfazer operações independentes em qualquer ordem."),
            ("Executor de Scripts (.ps1 / .bat)", "Ambiente 100% limpo (sem scripts pré-selecionados) para escrever, colar ou importar seus próprios arquivos PowerShell (.ps1) ou Batch (.bat), executar sob demanda e acompanhar a saída do console em tempo real."),
            ("Reparo do Windows (DISM / SFC / Rede / Disco)", "Central dedicada de integridade com comandos oficiais do System32: DISM (/CheckHealth, /ScanHealth, /RestoreHealth, /StartComponentCleanup), sfc /scannow, Flush DNS, redefinição Winsock/TCP-IP, chkdsk online, wsreset e Diagnóstico de Memória."),
            ("Drivers & Hardware (WHQL & Backup pnputil)", "Inventaria todos os drivers assinados do PC por categoria (GPU, Rede, Áudio, Bluetooth, Armazenamento, Chipset), alerta dispositivos com erro, consulta atualizações oficiais WHQL via Windows Update Agent sob demanda, faz backup com pnputil e detecta os portais oficiais dos fabricantes do seu hardware."),
            ("Atualizador Seguro (SHA-256 & LGPD)", "100% sob demanda (nunca conecta sem seu clique). Consulta o canal oficial via TLS 1.2+ sem enviar dados pessoais e exige conferência criptográfica SHA-256 antes de instalar qualquer atualização.")
        };

        var listHost = new StackPanel();
        Action renderWiki = () =>
        {
            listHost.Children.Clear();
            string q = (_wikiSearch ?? "").Trim();
            var filtered = wikiEntries.Where(w => string.IsNullOrEmpty(q) ||
                w.Item1.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                w.Item2.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0).ToList();

            bool first = true;
            foreach (var entry in filtered)
            {
                if (!first) listHost.Children.Add(new Border { Height = 1, Background = _pal.Divider, Margin = new Thickness(0, 6, 0, 6) });
                first = false;
                var sp = new StackPanel { Margin = new Thickness(0, 2, 0, 2) };
                sp.Children.Add(new TextBlock { Text = entry.Item1, Foreground = _pal.Accent, FontSize = 12.5, FontWeight = FontWeights.Bold });
                sp.Children.Add(new TextBlock { Text = entry.Item2, Foreground = _pal.TextSecondary, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0), LineHeight = 16 });
                listHost.Children.Add(sp);
            }
        };
        wBox.TextChanged += (s, e) => { _wikiSearch = wBox.Text; renderWiki(); };
        renderWiki();
        _body.Children.Add(MakeCard(listHost, new Thickness(14, 10, 14, 10)));
    }

    private Border MakeThemePreviewCard(string title, string desc, string bgHex, string cardHex, string accHex, bool active, Action onClick)
    {
        var sp = new StackPanel();
        var swatch = new Border { Height = 44, CornerRadius = new CornerRadius(7), Background = ThemePalette.B(bgHex), BorderBrush = _pal.Border, BorderThickness = new Thickness(1), Padding = new Thickness(6), Margin = new Thickness(0, 0, 0, 8) };
        var swGrid = new Grid();
        swGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
        swGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        swGrid.Children.Add(new Border { Background = ThemePalette.B(cardHex), CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 6, 0) });
        var rightMini = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        rightMini.Children.Add(new Border { Height = 7, Width = 64, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(3), Background = ThemePalette.B(accHex), Margin = new Thickness(0, 0, 0, 5) });
        rightMini.Children.Add(new Border { Height = 12, CornerRadius = new CornerRadius(4), Background = ThemePalette.B(cardHex) });
        Grid.SetColumn(rightMini, 1);
        swGrid.Children.Add(rightMini);
        swatch.Child = swGrid;
        sp.Children.Add(swatch);

        sp.Children.Add(new TextBlock { Text = title + (active ? " • Ativo" : ""), Foreground = _pal.TextPrimary, FontSize = 14, FontWeight = FontWeights.Bold });
        sp.Children.Add(new TextBlock { Text = desc, Foreground = _pal.TextMuted, FontSize = 11, Margin = new Thickness(0, 2, 0, 0) });

        var c = MakeCard(sp, new Thickness(12, 10, 12, 10));
        if (active) c.BorderBrush = _pal.Accent;
        c.Cursor = System.Windows.Input.Cursors.Hand;
        c.MouseLeftButtonUp += (s, e) => { if (!_busy) onClick(); };
        return c;
    }
}
