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
    // DRIVERS & HARDWARE (DRIVER BOOSTER-INSPIRED HERO + 1-CLICK INSTALL ALL WHQL)
    // =========================================================================
    private DriverInventoryResult _cachedDrivers;
    private WhqlSearchResult _lastWhqlResult;
    private bool _searchingWhql;
    private bool _autoWhqlTriggered;
    private string _driverSearch = "";
    private string _driverCategory = "Todos";
    private int _driversSubTab = 0; // 0 = Drivers do PC, 1 = Programas & Runtimes
    private string _softCategory = "Todos";
    private string _softSearch = "";
    private readonly HashSet<string> _selectedSoftIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _detectedInstalledSoftIds;

    private TextBlock _softHeroTitle;
    private StackPanel _softHeroBtns;
    private Button _headerSoftInstallBtn;

    private void UpdateSoftwareSelectionUiInPlace()
    {
        int cnt = _selectedSoftIds.Count;
        int installedCount = _detectedInstalledSoftIds?.Count ?? 0;

        if (_softHeroTitle != null)
        {
            _softHeroTitle.Text = cnt > 0
                ? $"Fila de Pré-instalação — {cnt} item(ns) marcado(s)"
                : $"Central de Pré-instalação — {SoftwareCatalogEngine.Catalog.Length} itens oficiais ({installedCount} já instalados)";
        }

        if (_softHeroBtns != null)
        {
            _softHeroBtns.Children.Clear();
            var kitBtn = MakeSecondaryButton("Kit Pós-Formatação", SelectPostFormatKit, 34, 11.5, iconKey: "check", variant: "success");
            kitBtn.Margin = new Thickness(0, 0, 8, 0);
            _softHeroBtns.Children.Add(kitBtn);
            if (cnt > 0)
            {
                var clrBtn = MakeSecondaryButton("Limpar", () => { _selectedSoftIds.Clear(); BuildShellAndDraw(preserveScroll: true); }, 34, 11.5, iconKey: "trash");
                clrBtn.Margin = new Thickness(0, 0, 8, 0);
                _softHeroBtns.Children.Add(clrBtn);
                _softHeroBtns.Children.Add(MakePrimaryButton("download", $"Instalar ({cnt})", LaunchSelectedSoftwareInstall, capsule: true, height: 34, fontSize: 12));
            }
        }

        if (_headerSoftInstallBtn != null && _headerSoftInstallBtn.Content is Border bd && bd.Child is StackPanel sp)
        {
            var tb = sp.Children.OfType<TextBlock>().FirstOrDefault();
            if (tb != null)
                tb.Text = cnt > 0 ? $"Instalar Selecionados ({cnt})" : "Selecionar Kit Pós-Formatação";
        }
    }

    private async void BuildDriversPage()
    {
        int gen = _generation;
        int pendingCount = _lastWhqlResult?.Updates?.Count ?? 0;

        _headerSoftInstallBtn = null;
        UIElement headerAction;
        if (_driversSubTab == 0)
        {
            headerAction = MakePrimaryButton("refresh", _searchingWhql ? "Verificando…" : "Verificar Drivers", () => _ = SearchWhqlDriversAsync(autoPromptInstall: false), capsule: _theme == AppTheme.Gamer, height: 38, fontSize: 13);
        }
        else
        {
            _headerSoftInstallBtn = MakePrimaryButton("download",
                _selectedSoftIds.Count > 0 ? $"Instalar Selecionados ({_selectedSoftIds.Count})" : "Selecionar Kit Pós-Formatação",
                () =>
                {
                    if (_selectedSoftIds.Count > 0) LaunchSelectedSoftwareInstall();
                    else SelectPostFormatKit();
                },
                capsule: _theme == AppTheme.Gamer, height: 38, fontSize: 13);
            headerAction = _headerSoftInstallBtn;
        }

        _body.Children.Add(MakePageHeader(
            _driversSubTab == 0 ? "Ignite Pro / Sistema & Apps / Drivers e App" : "Ignite Pro / Sistema & Apps / Drivers e App / Programas",
            _driversSubTab == 0 ? "Drivers e App" : "Programas, Runtimes & Drivers de GPU",
            _driversSubTab == 0
                ? "Busca automática ao vivo de drivers pendentes no catálogo oficial Microsoft Update (sem precisar atualizar o Ignite Pro) e backup seguro pnputil."
                : "Pré-instale em 1 clique programas essenciais (Discord, Chrome, Brave, WinRAR, 7-Zip), Visual C++, DirectX e drivers oficiais AMD Adrenalin / NVIDIA com escolha de pasta e log ao vivo.",
            headerAction));

        // 2-Tab Sub-Navigation Strip (Drivers do PC vs Programas & Runtimes)
        var subTabGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        subTabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        subTabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var tabSpecs = new[]
        {
            (0, "driver", "Drivers do PC (Ao Vivo)"),
            (1, "apps",   "Programas & Runtimes")
        };
        foreach (var ts in tabSpecs)
        {
            int idx = ts.Item1;
            bool active = _driversSubTab == idx;
            UIElement tb = active
                ? MakePrimaryButton(ts.Item2, ts.Item3, () => { _driversSubTab = idx; BuildShellAndDraw(); }, capsule: false, height: 36, fontSize: 12.5)
                : MakeSecondaryButton(ts.Item3, () => { _driversSubTab = idx; BuildShellAndDraw(); }, 36, 12.5, iconKey: ts.Item2);
            if (tb is FrameworkElement fe) fe.Margin = new Thickness(idx == 0 ? 0 : 6, 0, idx == 0 ? 6 : 0, 0);
            Grid.SetColumn(tb, idx);
            subTabGrid.Children.Add(tb);
        }
        _body.Children.Add(subTabGrid);

        if (_driversSubTab == 1)
        {
            await BuildSoftwareCatalogSubTabAsync(gen);
            return;
        }

        if (_cachedDrivers == null)
        {
            _body.Children.Add(MakeCard(new TextBlock
            {
                Text = "Lendo inventário de drivers assinados (WMI Win32_PnPSignedDriver)…",
                Foreground = _pal.TextMuted,
                FontSize = 12,
                Margin = new Thickness(4, 12, 4, 12)
            }));
            var res = await Task.Run(() => DriverManager.DiscoverDrivers());
            if (gen != _generation) return;
            _cachedDrivers = res;
            BuildShellAndDraw();
            return;
        }

        // Driver Booster-style automatic live check on first open (queries Microsoft Update live — never needs app update!)
        if (!_autoWhqlTriggered && _lastWhqlResult == null && !_searchingWhql && string.IsNullOrEmpty(_captureDir))
        {
            _autoWhqlTriggered = true;
            _ = SearchWhqlDriversAsync(autoPromptInstall: false);
        }

        var inv = _cachedDrivers;

        // 1. Driver Booster-Inspired Hero Action Banner (Status Circle + Big "Instalar Todos os Pendentes" Button!)
        var heroGrid = new Grid();
        heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        bool hasPendingOrErr = pendingCount > 0 || inv.ErrorCount > 0;
        Brush ringTone = hasPendingOrErr ? _pal.Accent : ThemePalette.B("#22C55E");

        var statusRing = new Border
        {
            Width = 56,
            Height = 56,
            CornerRadius = new CornerRadius(28),
            Background = _pal.SubSurfaceBg,
            BorderBrush = ringTone,
            BorderThickness = new Thickness(2.5),
            Margin = new Thickness(0, 0, 14, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = _searchingWhql
                ? VectorIcons.Create("refresh", _pal.Accent, 24)
                : pendingCount > 0
                    ? (UIElement)new TextBlock { Text = pendingCount.ToString(), Foreground = _pal.Accent, FontSize = 20, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                    : VectorIcons.Create(inv.ErrorCount > 0 ? "warning" : "check", ringTone, 24)
        };
        heroGrid.Children.Add(statusRing);

        var heroCenter = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
        string heroHeadline = _searchingWhql
            ? "Verificando catálogo oficial de drivers WHQL…"
            : _lastWhqlResult == null
                ? $"{inv.TotalCount} drivers detectados • Clique em \"Verificar Drivers\" para buscar pendentes"
                : pendingCount > 0
                    ? $"{pendingCount} driver(s) pendente(s) pronto(s) para instalação!"
                    : "Nenhum driver pendente — tudo está atualizado!";
        string heroSub = _lastWhqlResult != null
            ? _lastWhqlResult.StatusMessage
            : $"{inv.ThirdPartyCount} drivers de fabricantes • {inv.ErrorCount} dispositivo(s) com erro • Nenhum botão de instalação aparece quando não há drivers pendentes.";

        heroCenter.Children.Add(new TextBlock { Text = heroHeadline, Foreground = _pal.TextPrimary, FontSize = 15, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap });
        heroCenter.Children.Add(new TextBlock { Text = heroSub, Foreground = _pal.TextMuted, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
        Grid.SetColumn(heroCenter, 1);
        heroGrid.Children.Add(heroCenter);

        var heroActions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        // STRICT UX RULE: Only show Install/Update button when pending drivers ACTUALLY exist!
        if (pendingCount > 0)
        {
            heroActions.Children.Add(MakePrimaryButton("download", $"Instalar Todos ({pendingCount})", ConfirmAndInstallAllPendingDrivers, capsule: true, height: 40, fontSize: 13));
        }
        else if (_lastWhqlResult != null && !_searchingWhql)
        {
            var okPill = MakeBadge("✓ Tudo Atualizado", accentStyle: true);
            okPill.Margin = new Thickness(0, 0, 4, 0);
            heroActions.Children.Add(okPill);
        }
        else
        {
            heroActions.Children.Add(MakePrimaryButton("search", _searchingWhql ? "Verificando…" : "Verificar Drivers Pendentes", () => _ = SearchWhqlDriversAsync(autoPromptInstall: false), capsule: true, height: 38, fontSize: 12.5));
        }

        var bkpBtn = MakeSecondaryButton("Backup (pnputil)", () =>
        {
            if (AskConfirm("Exportar uma cópia de segurança de todos os drivers instalados (pnputil /export-driver) para sua pasta Documentos?\n\nO Windows solicitará autorização UAC.", "Ignite Pro • Backup de Drivers", "Fazer Backup"))
            {
                try
                {
                    string folder = DriverManager.LaunchDriverBackupElevated();
                    NotifySuccess("Backup de drivers iniciado em janela elevada!\n\nPasta de destino:\n" + folder, "Ignite Pro • Backup");
                }
                catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { }
                catch (Exception ex) { NotifyError("Erro ao iniciar backup: " + ex.Message); }
            }
        }, 34, 11.5, iconKey: "backup", variant: "accent");
        bkpBtn.Margin = new Thickness(8, 0, 0, 0);
        heroActions.Children.Add(bkpBtn);

        Grid.SetColumn(heroActions, 2);
        heroGrid.Children.Add(heroActions);

        var heroCard = MakeCard(heroGrid, new Thickness(16, 13, 16, 13));
        heroCard.BorderBrush = ringTone;
        heroCard.Margin = new Thickness(0, 0, 0, 10);
        _body.Children.Add(heroCard);

        // 2. Pending WHQL Drivers Queue Card (Driver Booster style list when updates are found!)
        if (_lastWhqlResult != null && _lastWhqlResult.Updates.Count > 0)
        {
            var pSp = new StackPanel();
            var pHead = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            pHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            pHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            double totalMb = _lastWhqlResult.Updates.Sum(u => u.SizeMB);
            pHead.Children.Add(new TextBlock
            {
                Text = $"Fila de Atualizações Pendentes — {_lastWhqlResult.Updates.Count} driver(s) ({totalMb:F1} MB total)",
                Foreground = _pal.Accent,
                FontSize = 13.5,
                FontWeight = FontWeights.Bold
            });
            var instNow = MakePrimaryButton("download", $"Atualizar Todos ({_lastWhqlResult.Updates.Count})", ConfirmAndInstallAllPendingDrivers, capsule: true, height: 28, fontSize: 11.5);
            Grid.SetColumn(instNow, 1);
            pHead.Children.Add(instNow);
            pSp.Children.Add(pHead);

            bool firstPend = true;
            foreach (var u in _lastWhqlResult.Updates)
            {
                if (!firstPend) pSp.Children.Add(new Border { Height = 1, Background = _pal.Divider });
                firstPend = false;
                var rightB = MakeBadge($"Pendente • {u.SizeMB:F1} MB", accentStyle: true);
                pSp.Children.Add(MakeSettingRow("download", u.Title, $"{u.DriverManufacturer} • {u.DriverClass} • Data: {u.DriverVerDate}", rightB, titleWidth: 320));
            }

            var pCard = MakeCard(pSp, new Thickness(14, 10, 14, 8));
            pCard.BorderBrush = _pal.Accent;
            pCard.Margin = new Thickness(0, 0, 0, 10);
            _body.Children.Add(pCard);
        }

        // 3. Compact 4-Column KPI + OEM Portals Row
        var kpiGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        for (int i = 0; i < 4; i++) kpiGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var k1 = MakeMiniKpi("Drivers Assinados", inv.TotalCount.ToString(), $"{inv.ThirdPartyCount} de fabricantes (OEM)", false);
        var k2 = MakeMiniKpi("Dispositivos com Erro", inv.ErrorCount.ToString(), inv.ErrorCount == 0 ? "Hardware 100% saudável" : "Atenção: driver com falha", inv.ErrorCount > 0);
        string whqlVal = _searchingWhql ? "Buscando…" : _lastWhqlResult == null ? "Pronto" : pendingCount == 0 ? "Em dia" : $"{pendingCount} pendente(s)";
        var k3 = MakeMiniKpi("Catálogo WHQL", whqlVal, "Microsoft Update Oficial", pendingCount > 0);
        var k4 = MakeMiniKpi("Portais Detectados", inv.VendorPortals.Count.ToString(), "Drivers diretos do fabricante", false);

        k1.Margin = new Thickness(0, 0, 6, 0); Grid.SetColumn(k1, 0);
        k2.Margin = new Thickness(3, 0, 3, 0); Grid.SetColumn(k2, 1);
        k3.Margin = new Thickness(3, 0, 3, 0); Grid.SetColumn(k3, 2);
        k4.Margin = new Thickness(6, 0, 0, 0); Grid.SetColumn(k4, 3);
        kpiGrid.Children.Add(k1); kpiGrid.Children.Add(k2); kpiGrid.Children.Add(k3); kpiGrid.Children.Add(k4);
        _body.Children.Add(kpiGrid);

        // 4. Detected Vendor Portals + Native Windows Driver Tools
        var vBar = new Grid();
        vBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        vBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var vWrap = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var vp in inv.VendorPortals)
        {
            var portal = vp;
            var vb = MakeSecondaryButton($"{portal.VendorName}", () => LaunchExternal(portal.OfficialUrl), 27, 11, iconKey: "external");
            vb.ToolTip = portal.DetectedHardware;
            vb.Margin = new Thickness(0, 0, 6, 4);
            vWrap.Children.Add(vb);
        }
        vBar.Children.Add(vWrap);

        var natTools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        natTools.Children.Add(MakeSecondaryButton("Drivers Opcionais", () => LaunchExternal("ms-settings:windowsupdate-optionalupdates"), 27, 11, iconKey: "external"));
        var devMgmt = MakeSecondaryButton("Gerenciador", () => LaunchExternal("devmgmt.msc"), 27, 11, iconKey: "driver");
        devMgmt.Margin = new Thickness(6, 0, 0, 0);
        natTools.Children.Add(devMgmt);
        var refBtn = MakeSecondaryButton("Reescanear", () => { _cachedDrivers = null; BuildShellAndDraw(); }, 27, 11, iconKey: "refresh");
        refBtn.Margin = new Thickness(6, 0, 0, 0);
        natTools.Children.Add(refBtn);
        Grid.SetColumn(natTools, 1);
        vBar.Children.Add(natTools);

        var vCard = MakeCard(vBar, new Thickness(12, 8, 12, 6));
        vCard.Margin = new Thickness(0, 0, 0, 10);
        _body.Children.Add(vCard);

        // 5. Filter Bar + Driver Inventory List
        var filterRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        filterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(240) });
        filterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        filterRow.Children.Add(MakeSearchBoxWithPlaceholder(_driverSearch, "Pesquisar driver, GPU, Realtek, Intel…", out var dSearchBox));

        var pills = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        foreach (var cat in new[] { "Todos", "Vídeo / GPU", "Rede", "Áudio", "Bluetooth", "Armazenamento", "Chipset / Sistema", "USB & Periféricos" })
        {
            string c = cat;
            UIElement b = _driverCategory == c
                ? MakePrimaryButton(null, c, () => { _driverCategory = c; BuildShellAndDraw(); }, capsule: true, height: 26, fontSize: 10.5)
                : MakeSecondaryButton(c, () => { _driverCategory = c; BuildShellAndDraw(); }, 26, 10.5);
            var wrap = new Border { Margin = new Thickness(4, 0, 0, 0), Child = b };
            pills.Children.Add(wrap);
        }
        Grid.SetColumn(pills, 1);
        filterRow.Children.Add(pills);
        _body.Children.Add(filterRow);

        var countLbl = new TextBlock { Foreground = _pal.TextMuted, FontSize = 11, Margin = new Thickness(2, 0, 0, 6) };
        _body.Children.Add(countLbl);

        // Driver Booster-style green "Atualizados (N)" section header + clean list!
        var updatedSectionSp = new StackPanel();
        var updatedHeaderGrid = new Grid { Margin = new Thickness(0, 2, 0, 8) };
        updatedHeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        updatedHeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        updatedHeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var updIco = VectorIcons.Create("check", ThemePalette.B("#22C55E"), 16);
        updIco.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        updatedHeaderGrid.Children.Add(updIco);

        var updatedSectionTitle = new TextBlock
        {
            Text = $"Atualizados ({inv.TotalCount - inv.ErrorCount})",
            Foreground = ThemePalette.B("#22C55E"),
            FontSize = 13.5,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(updatedSectionTitle, 1);
        updatedHeaderGrid.Children.Add(updatedSectionTitle);

        var updatedSectionSub = MakeBadge("Não precisam de atualização", accentStyle: true);
        Grid.SetColumn(updatedSectionSub, 2);
        updatedHeaderGrid.Children.Add(updatedSectionSub);

        updatedSectionSp.Children.Add(updatedHeaderGrid);
        updatedSectionSp.Children.Add(new Border { Height = 1, Background = _pal.Divider, Margin = new Thickness(0, 0, 0, 4) });

        var listHost = new StackPanel();
        updatedSectionSp.Children.Add(listHost);
        _body.Children.Add(MakeCard(updatedSectionSp, new Thickness(14, 10, 14, 8)));

        Action renderDrivers = () =>
        {
            listHost.Children.Clear();
            string q = (_driverSearch ?? "").Trim();
            var filtered = inv.Drivers.Where(d =>
            {
                if (_driverCategory != "Todos" && d.Category != _driverCategory) return false;
                if (!string.IsNullOrEmpty(q))
                    return d.DeviceName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                           d.Provider.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                           d.Category.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                           d.Version.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                return true;
            }).ToList();

            int upToDateCount = filtered.Count(d => !d.HasError);
            updatedSectionTitle.Text = $"Drivers Atualizados ({upToDateCount})";
            countLbl.Text = $"Exibindo {Math.Min(filtered.Count, 80)} de {filtered.Count} driver(s) ({inv.TotalCount} verificados no sistema)";

            if (filtered.Count == 0)
            {
                listHost.Children.Add(new TextBlock { Text = "Nenhum driver encontrado para este filtro.", Foreground = _pal.TextMuted, FontSize = 12, Margin = new Thickness(4, 10, 4, 10) });
                return;
            }

            bool first = true;
            foreach (var d in filtered.Take(80))
            {
                if (!first) listHost.Children.Add(new Border { Height = 1, Background = _pal.Divider });
                first = false;

                var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var catBadge = MakeBadge(d.Category);
                catBadge.Margin = new Thickness(0, 0, 8, 0);
                right.Children.Add(catBadge);

                // Driver Booster-style clear green "✓ Atualizado" status pill (or red Error pill if device has error)
                if (d.HasError)
                {
                    var errPill = new Border
                    {
                        Background = ThemePalette.B("#22EF4444"),
                        BorderBrush = ThemePalette.B("#EF4444"),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(10),
                        Padding = new Thickness(9, 2.5, 9, 2.5),
                        Child = new TextBlock { Text = $"Com Erro ({d.ErrorCode})", Foreground = ThemePalette.B("#FCA5A5"), FontSize = 10.5, FontWeight = FontWeights.SemiBold }
                    };
                    right.Children.Add(errPill);
                }
                else
                {
                    var okSp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    okSp.Children.Add(VectorIcons.Create("check", ThemePalette.B("#22C55E"), 12));
                    okSp.Children.Add(new TextBlock
                    {
                        Text = "Atualizado",
                        Foreground = ThemePalette.B(_theme == AppTheme.Light ? "#15803D" : "#86EFAC"),
                        FontSize = 10.5,
                        FontWeight = FontWeights.SemiBold,
                        Margin = new Thickness(5, 0, 0, 0),
                        VerticalAlignment = VerticalAlignment.Center
                    });
                    var okPill = new Border
                    {
                        Background = ThemePalette.B(_theme == AppTheme.Light ? "#F0FDF4" : "#1C22C55E"),
                        BorderBrush = ThemePalette.B(_theme == AppTheme.Light ? "#BBF7D0" : "#5522C55E"),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(10),
                        Padding = new Thickness(9, 2.5, 10, 2.5),
                        Child = okSp
                    };
                    right.Children.Add(okPill);
                }

                string iconKey = d.Category == "Vídeo / GPU" ? "gpu"
                               : d.Category == "Rede" ? "network"
                               : d.Category == "Armazenamento" ? "disk"
                               : d.Category == "Chipset / Sistema" ? "cpu"
                               : "driver";
                string meta = $"{d.Provider} • v{d.Version} • Data: {d.DriverDateLabel}" + (!string.IsNullOrEmpty(d.InfName) ? $" • {d.InfName}" : "");
                listHost.Children.Add(MakeSettingRow(iconKey, d.DeviceName, meta, right, titleWidth: 270));
            }
        };

        dSearchBox.TextChanged += (s, e) => { _driverSearch = dSearchBox.Text; renderDrivers(); };
        renderDrivers();
    }

    private void ConfirmAndInstallAllPendingDrivers()
    {
        if (_lastWhqlResult == null || _lastWhqlResult.Updates.Count == 0) return;
        var names = string.Join("\n", _lastWhqlResult.Updates.Take(10).Select(u => $"• {u.Title} ({u.SizeMB:F1} MB)"));
        if (_lastWhqlResult.Updates.Count > 10) names += $"\n… e mais {_lastWhqlResult.Updates.Count - 10} driver(s).";

        if (AskConfirm(
            $"Baixar e instalar TODOS os {_lastWhqlResult.Updates.Count} driver(s) pendente(s) assinados WHQL pela Microsoft?\n\n" +
            names +
            "\n\nO acompanhamento ao vivo mostrará cada driver sendo baixado e instalado na tela.",
            "Ignite Pro • Instalar Drivers Pendentes",
            "Instalar Agora"))
        {
            var dlg = new DriverInstallProgressWindow(this, _pal, _lastWhqlResult.Updates, previewOnly: false);
            dlg.ShowDialog();
            if (dlg.CompletedAny)
            {
                _cachedDrivers = null;
                _lastWhqlResult = null;
                BuildShellAndDraw();
            }
        }
    }

    private async Task SearchWhqlDriversAsync(bool autoPromptInstall)
    {
        if (_searchingWhql) return;
        _searchingWhql = true;
        _footerBar.Visibility = Visibility.Visible;
        _footerStatus.Text = "Consultando catálogo oficial de drivers WHQL da Microsoft…";
        _footerProgress.IsIndeterminate = true;
        BuildShellAndDraw();

        _lastWhqlResult = await DriverManager.SearchOfficialWhqlUpdatesAsync();

        _searchingWhql = false;
        _footerProgress.IsIndeterminate = false;
        _footerStatus.Text = _lastWhqlResult.StatusMessage;
        BuildShellAndDraw();

        if (autoPromptInstall)
        {
            if (_lastWhqlResult.Updates.Count > 0)
                ConfirmAndInstallAllPendingDrivers();
            else
                NotifySuccess(_lastWhqlResult.StatusMessage, "Ignite Pro • Drivers WHQL");
        }
    }

    // =========================================================================
    // SUB-ABA: PROGRAMAS, RUNTIMES (C++ / DIRECTX) & DRIVERS OFICIAIS DE GPU
    // =========================================================================
    private async Task BuildSoftwareCatalogSubTabAsync(int gen)
    {
        if (_detectedInstalledSoftIds == null)
        {
            _body.Children.Add(MakeCard(new TextBlock
            {
                Text = "Verificando quais programas e runtimes já estão instalados neste computador…",
                Foreground = _pal.TextMuted,
                FontSize = 12,
                Margin = new Thickness(4, 12, 4, 12)
            }));
            var detected = await Task.Run(() =>
            {
                try
                {
                    var apps = AppUninstaller.DiscoverAllApps();
                    return SoftwareCatalogEngine.DetectInstalledItemIds(apps.Select(a => a.Name));
                }
                catch { return new HashSet<string>(StringComparer.OrdinalIgnoreCase); }
            });
            if (gen != _generation) return;
            _detectedInstalledSoftIds = detected;
            BuildShellAndDraw();
            return;
        }

        string gpuName = _snap?.GpuName ?? "";
        string gpuVendor = SoftwareCatalogEngine.DetectGpuVendor(gpuName);
        bool wingetOk = SoftwareCatalogEngine.IsWingetAvailable();
        int installedCount = _detectedInstalledSoftIds.Count;
        int selectedCount = _selectedSoftIds.Count;

        // 1. Hero Card: Detected GPU + Post-Format Kit + Install Selected Button
        var heroGrid = new Grid();
        heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var hl = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
        var hTop = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        hTop.Children.Add(VectorIcons.Create("apps", _pal.Accent, 18));
        _softHeroTitle = new TextBlock
        {
            Text = selectedCount > 0
                ? $"Fila de Pré-instalação — {selectedCount} item(ns) marcado(s)"
                : $"Central de Pré-instalação — {SoftwareCatalogEngine.Catalog.Length} itens oficiais ({installedCount} já instalados)",
            Foreground = _pal.TextPrimary,
            FontSize = 14,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(8, 0, 10, 0),
            TextWrapping = TextWrapping.Wrap
        };
        hTop.Children.Add(_softHeroTitle);
        if (!string.IsNullOrEmpty(gpuVendor))
        {
            hTop.Children.Add(MakeBadge($"GPU: {gpuName}", accentStyle: true));
        }
        hl.Children.Add(hTop);
        hl.Children.Add(new TextBlock
        {
            Text = wingetOk
                ? "Instalação silenciosa direto do catálogo oficial Microsoft winget (modo rápido WinINet) e portais oficiais AMD / NVIDIA — sem anúncios."
                : "Alguns programas abrirão o site oficial do fabricante porque o utilitário winget não foi localizado neste Windows.",
            Foreground = _pal.TextMuted,
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 0)
        });
        heroGrid.Children.Add(hl);

        _softHeroBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(_softHeroBtns, 1);
        heroGrid.Children.Add(_softHeroBtns);
        UpdateSoftwareSelectionUiInPlace();

        var heroCard = MakeCard(heroGrid, new Thickness(15, 12, 15, 12));
        heroCard.BorderBrush = _pal.Accent;
        heroCard.Margin = new Thickness(0, 0, 0, 10);
        _body.Children.Add(heroCard);

        // 2. Search + Category Filter Pills (compact labels on 1 row)
        var filterRow = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        filterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        filterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        filterRow.Children.Add(MakeSearchBoxWithPlaceholder(_softSearch, "Pesquisar Discord, Chrome, C++, AMD…", out var sSearchBox));

        var pills = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var catMap = new[]
        {
            Tuple.Create("Todos", "Todos"),
            Tuple.Create("GPU & Drivers Oficiais", "GPU"),
            Tuple.Create("Runtimes (C++ / DirectX)", "Runtimes"),
            Tuple.Create("Navegadores", "Navegadores"),
            Tuple.Create("Utilitários Essenciais", "Utilitários"),
            Tuple.Create("Comunicação & Jogos", "Jogos"),
            Tuple.Create("Mídia & Captura", "Mídia")
        };
        foreach (var cm in catMap)
        {
            string cKey = cm.Item1;
            string cLbl = cm.Item2;
            UIElement b = _softCategory == cKey
                ? MakePrimaryButton(null, cLbl, () => { _softCategory = cKey; BuildShellAndDraw(); }, capsule: true, height: 26, fontSize: 11)
                : MakeSecondaryButton(cLbl, () => { _softCategory = cKey; BuildShellAndDraw(); }, 26, 11);
            var wrap = new Border { Margin = new Thickness(4, 0, 0, 0), Child = b };
            pills.Children.Add(wrap);
        }
        Grid.SetColumn(pills, 1);
        filterRow.Children.Add(pills);
        _body.Children.Add(filterRow);

        var catalogHost = new StackPanel();
        _body.Children.Add(catalogHost);

        Action renderCatalog = () =>
        {
            catalogHost.Children.Clear();
            string q = (_softSearch ?? "").Trim();

            var filtered = SoftwareCatalogEngine.Catalog.Where(item =>
            {
                if (_softCategory != "Todos" && item.Category != _softCategory) return false;
                if (!string.IsNullOrEmpty(q))
                    return item.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                           item.Vendor.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                           item.Description.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                           item.Category.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                return true;
            }).ToList();

            if (filtered.Count == 0)
            {
                catalogHost.Children.Add(MakeCard(new TextBlock
                {
                    Text = "Nenhum programa ou runtime encontrado para este filtro.",
                    Foreground = _pal.TextMuted,
                    FontSize = 12,
                    Margin = new Thickness(4, 10, 4, 10)
                }));
                return;
            }

            foreach (var grp in filtered.GroupBy(i => i.Category))
            {
                var gSp = new StackPanel();
                var gHead = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                gHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                gHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                gHead.Children.Add(new TextBlock { Text = grp.Key, Foreground = _pal.TextPrimary, FontSize = 13.5, FontWeight = FontWeights.Bold });
                var gCnt = MakeBadge($"{grp.Count()} item(ns)");
                Grid.SetColumn(gCnt, 1);
                gHead.Children.Add(gCnt);
                gSp.Children.Add(gHead);

                // Sort detected GPU first inside GPU category
                var ordered = grp.Key == "GPU & Drivers Oficiais" && !string.IsNullOrEmpty(gpuVendor)
                    ? grp.OrderByDescending(i => string.Equals(i.GpuVendorHint, gpuVendor, StringComparison.OrdinalIgnoreCase)).ToList()
                    : grp.ToList();

                bool first = true;
                foreach (var it in ordered)
                {
                    if (!first) gSp.Children.Add(new Border { Height = 1, Background = _pal.Divider });
                    first = false;

                    var item = it;
                    bool isInstalled = _detectedInstalledSoftIds.Contains(item.Id);
                    bool isMyGpu = !string.IsNullOrEmpty(gpuVendor) && string.Equals(item.GpuVendorHint, gpuVendor, StringComparison.OrdinalIgnoreCase);
                    bool isSelected = _selectedSoftIds.Contains(item.Id);

                    var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

                    if (isMyGpu)
                    {
                        var gpuBadge = MakeBadge("★ Sua GPU Detectada", accentStyle: true);
                        gpuBadge.Margin = new Thickness(0, 0, 6, 0);
                        right.Children.Add(gpuBadge);
                    }

                    if (isInstalled)
                    {
                        // STRICT UX RULE: Already installed -> ONLY show green "✓ Já Instalado" badge, NO reinstall button or toggle!
                        var okSp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                        okSp.Children.Add(VectorIcons.Create("check", ThemePalette.B("#22C55E"), 12));
                        okSp.Children.Add(new TextBlock
                        {
                            Text = "Já Instalado",
                            Foreground = ThemePalette.B(_theme == AppTheme.Light ? "#15803D" : "#86EFAC"),
                            FontSize = 11,
                            FontWeight = FontWeights.SemiBold,
                            Margin = new Thickness(5, 0, 0, 0)
                        });
                        var okPill = new Border
                        {
                            Background = ThemePalette.B(_theme == AppTheme.Light ? "#F0FDF4" : "#1C22C55E"),
                            BorderBrush = ThemePalette.B(_theme == AppTheme.Light ? "#BBF7D0" : "#5522C55E"),
                            BorderThickness = new Thickness(1),
                            CornerRadius = new CornerRadius(10),
                            Padding = new Thickness(10, 3, 11, 3),
                            Child = okSp
                        };
                        right.Children.Add(okPill);
                    }
                    else
                    {
                        var srcBdg = MakeBadge(item.IsDirectVendorInstaller ? "Download Direto Oficial" : item.IsWebPortalOnly ? "Portal Oficial" : "winget Oficial");
                        srcBdg.Margin = new Thickness(0, 0, 8, 0);
                        right.Children.Add(srcBdg);

                        var singleBtn = MakeSecondaryButton(
                            item.IsDirectVendorInstaller ? "Instalar Direto" : item.IsWebPortalOnly ? "Baixar Oficial" : "Instalar",
                            () => LaunchSoftwareInstallList(new List<CuratedSoftwareItem> { item }),
                            26, 11,
                            iconKey: item.IsWebPortalOnly ? "external" : "download",
                            variant: isMyGpu ? "accent" : "default");
                        singleBtn.Margin = new Thickness(0, 0, 8, 0);
                        right.Children.Add(singleBtn);

                        // Toggle to include in multi-install batch — updates header in-place WITHOUT jumping scroll to top!
                        if (!item.IsWebPortalOnly)
                        {
                            right.Children.Add(Gauges.CreateToggleSwitch(_pal, isSelected, on =>
                            {
                                if (on) _selectedSoftIds.Add(item.Id);
                                else _selectedSoftIds.Remove(item.Id);
                                UpdateSoftwareSelectionUiInPlace();
                            }, "Selecionar " + item.Name));
                        }
                    }

                    gSp.Children.Add(MakeSettingRow(item.IconKey, item.Name, $"{item.Vendor} • {item.Description}", right, titleWidth: 265));
                }

                var gCard = MakeCard(gSp, new Thickness(14, 10, 14, 8));
                gCard.Margin = new Thickness(0, 0, 0, 10);
                catalogHost.Children.Add(gCard);
            }
        };

        sSearchBox.TextChanged += (s, e) => { _softSearch = sSearchBox.Text; renderCatalog(); };
        renderCatalog();
    }

    private void SelectPostFormatKit()
    {
        _selectedSoftIds.Clear();
        foreach (var item in SoftwareCatalogEngine.Catalog)
        {
            if (item.RecommendedPostFormat && !item.IsWebPortalOnly)
            {
                if (_detectedInstalledSoftIds == null || !_detectedInstalledSoftIds.Contains(item.Id))
                    _selectedSoftIds.Add(item.Id);
            }
        }
        if (_selectedSoftIds.Count == 0)
            NotifySuccess("Todos os programas e runtimes essenciais do Kit Pós-Formatação já estão instalados neste computador!", "Ignite Pro • Tudo Instalado");
        BuildShellAndDraw(preserveScroll: true);
    }

    private void LaunchSelectedSoftwareInstall()
    {
        var list = SoftwareCatalogEngine.Catalog.Where(i => _selectedSoftIds.Contains(i.Id)).ToList();
        if (list.Count == 0) return;
        LaunchSoftwareInstallList(list);
    }

    private void LaunchSoftwareInstallList(List<CuratedSoftwareItem> items)
    {
        if (items == null || items.Count == 0) return;
        if (items.Count == 1 && items[0].IsWebPortalOnly)
        {
            LaunchExternal(items[0].OfficialUrl);
            return;
        }

        // Opens the interactive installer directly: prompts destination folder for EACH app + shows live command line & log!
        var dlg = new SoftwareInstallProgressWindow(this, _pal, items, previewOnly: false);
        dlg.ShowDialog();
        if (dlg.InstalledCount > 0)
        {
            foreach (var it in items) _selectedSoftIds.Remove(it.Id);
            _detectedInstalledSoftIds = null;
            BuildShellAndDraw();
        }
    }
}
