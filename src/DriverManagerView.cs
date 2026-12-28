using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

public partial class MainWindow
{
    // =========================================================================
    // 14. DRIVERS & HARDWARE (WHQL OFICIAL, BACKUP PNPUTIL & PORTAIS OEM)
    // =========================================================================
    private DriverInventoryResult _cachedDrivers;
    private WhqlSearchResult _lastWhqlResult;
    private bool _searchingWhql;
    private string _driverSearch = "";
    private string _driverCategory = "Todos";

    private async void BuildDriversPage()
    {
        int gen = _generation;

        _body.Children.Add(MakePageHeader(
            "Ignite Pro / Sistema & Apps / Drivers",
            "Drivers & Hardware (WHQL)",
            "Inventário completo dos drivers instalados, busca oficial WHQL via Microsoft Update, backup pnputil e portais oficiais dos fabricantes do seu PC.",
            MakePrimaryButton("download", _searchingWhql ? "Buscando WHQL…" : "Buscar Atualizações WHQL", () => _ = SearchWhqlDriversAsync(), capsule: _theme == AppTheme.Gamer, height: 38, fontSize: 13)));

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

        var inv = _cachedDrivers;

        // 1. 4-Column KPI Summary Strip
        var kpiGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        for (int i = 0; i < 4; i++) kpiGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var k1 = MakeMiniKpi("Drivers Assinados", inv.TotalCount.ToString(), $"{inv.ThirdPartyCount} de fabricantes (OEM)", false);
        var k2 = MakeMiniKpi("Dispositivos com Erro", inv.ErrorCount.ToString(), inv.ErrorCount == 0 ? "Hardware 100% saudável" : "Atenção: driver com falha", inv.ErrorCount > 0);
        string whqlVal = _searchingWhql ? "Buscando…" : _lastWhqlResult == null ? "Sob demanda" : _lastWhqlResult.Updates.Count == 0 ? "Em dia" : $"{_lastWhqlResult.Updates.Count} pendente(s)";
        string whqlSub = _lastWhqlResult == null ? "Clique em Buscar WHQL" : (_lastWhqlResult.Updates.Count == 0 ? "Catálogo Microsoft WHQL" : "Disponíveis para instalar");
        var k3 = MakeMiniKpi("Catálogo WHQL", whqlVal, whqlSub, _lastWhqlResult != null && _lastWhqlResult.Updates.Count > 0);
        var k4 = MakeMiniKpi("Fabricantes Detectados", inv.VendorPortals.Count.ToString(), "Portais oficiais abaixo", false);

        k1.Margin = new Thickness(0, 0, 6, 0); Grid.SetColumn(k1, 0);
        k2.Margin = new Thickness(3, 0, 3, 0); Grid.SetColumn(k2, 1);
        k3.Margin = new Thickness(3, 0, 3, 0); Grid.SetColumn(k3, 2);
        k4.Margin = new Thickness(6, 0, 0, 0); Grid.SetColumn(k4, 3);
        kpiGrid.Children.Add(k1); kpiGrid.Children.Add(k2); kpiGrid.Children.Add(k3); kpiGrid.Children.Add(k4);
        _body.Children.Add(kpiGrid);

        // 2. Official Actions & Detected Vendor Portals Card
        var actSp = new StackPanel();
        var actTop = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        actTop.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        actTop.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var actLeft = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        actLeft.Children.Add(new TextBlock { Text = "Ferramentas Oficiais & Portais dos Fabricantes", Foreground = _pal.TextPrimary, FontSize = 13.5, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap });
        actLeft.Children.Add(new TextBlock { Text = "Sempre faça um backup rápido (pnputil) antes de atualizar drivers de vídeo ou rede. Drivers de GPU saem mais rápido direto nos portais oficiais abaixo.", Foreground = _pal.TextMuted, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 12, 0) });
        actTop.Children.Add(actLeft);

        var toolsRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        toolsRow.Children.Add(MakeSecondaryButton("Backup de Drivers (pnputil)", () =>
        {
            if (AskConfirm("Exportar uma cópia de segurança de todos os drivers instalados (pnputil /export-driver) para sua pasta Documentos?\n\nO Windows solicitará autorização UAC."))
            {
                try
                {
                    string folder = DriverManager.LaunchDriverBackupElevated();
                    Notify("Backup de drivers iniciado em janela elevada!\n\nPasta de destino:\n" + folder);
                }
                catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { }
                catch (Exception ex) { Notify("Erro ao iniciar backup: " + ex.Message); }
            }
        }, 29, 11, iconKey: "backup", variant: "accent"));

        var optUpdBtn = MakeSecondaryButton("Drivers Opcionais (Windows)", () => LaunchExternal("ms-settings:windowsupdate-optionalupdates"), 29, 11, iconKey: "external");
        optUpdBtn.Margin = new Thickness(6, 0, 0, 0);
        toolsRow.Children.Add(optUpdBtn);

        var devMgmtBtn = MakeSecondaryButton("Gerenciador", () => LaunchExternal("devmgmt.msc"), 29, 11, iconKey: "driver");
        devMgmtBtn.Margin = new Thickness(6, 0, 0, 0);
        toolsRow.Children.Add(devMgmtBtn);

        var refBtn = MakeSecondaryButton("Reescanear", () => { _cachedDrivers = null; BuildShellAndDraw(); }, 29, 11, iconKey: "refresh");
        refBtn.Margin = new Thickness(6, 0, 0, 0);
        toolsRow.Children.Add(refBtn);

        Grid.SetColumn(toolsRow, 1);
        actTop.Children.Add(toolsRow);
        actSp.Children.Add(actTop);

        if (inv.VendorPortals.Count > 0)
        {
            var vWrap = new WrapPanel { Orientation = Orientation.Horizontal };
            foreach (var vp in inv.VendorPortals)
            {
                var portal = vp;
                var vb = MakeSecondaryButton($"{portal.VendorName} ({portal.DetectedHardware})", () => LaunchExternal(portal.OfficialUrl), 27, 11, iconKey: "external");
                vb.Margin = new Thickness(0, 0, 6, 4);
                vWrap.Children.Add(vb);
            }
            actSp.Children.Add(vWrap);
        }

        var actCard = MakeCard(actSp, new Thickness(14, 11, 14, 11));
        actCard.BorderBrush = _pal.Accent;
        actCard.Margin = new Thickness(0, 0, 0, 10);
        _body.Children.Add(actCard);

        // 3. Pending WHQL Updates Banner (when user searched)
        if (_lastWhqlResult != null)
        {
            var wSp = new StackPanel();
            var wHead = new Grid();
            wHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            wHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            wHead.Children.Add(new TextBlock
            {
                Text = _lastWhqlResult.StatusMessage,
                Foreground = _lastWhqlResult.Updates.Count > 0 ? _pal.Accent : _pal.StatusPillFg,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            });

            if (_lastWhqlResult.Updates.Count > 0)
            {
                var instBtn = MakePrimaryButton("download", "Instalar Drivers WHQL (UAC)", () =>
                {
                    if (AskConfirm($"Baixar e instalar {_lastWhqlResult.Updates.Count} driver(s) oficial(is) assinado(s) WHQL via Windows Update Agent?\n\nO Windows solicitará autorização UAC."))
                    {
                        try { DriverManager.LaunchOfficialWhqlDriverInstallElevated(); }
                        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { }
                        catch (Exception ex) { Notify("Erro ao iniciar instalador WHQL: " + ex.Message); }
                    }
                }, capsule: true, height: 28, fontSize: 11.5);
                Grid.SetColumn(instBtn, 1);
                wHead.Children.Add(instBtn);
            }
            wSp.Children.Add(wHead);

            foreach (var u in _lastWhqlResult.Updates)
            {
                wSp.Children.Add(new TextBlock
                {
                    Text = $"• {u.Title} ({u.DriverClass} • {u.DriverVerDate} • {u.SizeMB:F1} MB)",
                    Foreground = _pal.TextSecondary,
                    FontSize = 11.5,
                    Margin = new Thickness(4, 4, 0, 0),
                    TextWrapping = TextWrapping.Wrap
                });
            }

            var wCard = MakeCard(wSp, new Thickness(14, 10, 14, 10));
            wCard.Margin = new Thickness(0, 0, 0, 10);
            _body.Children.Add(wCard);
        }

        // 4. Filter Bar + Driver Inventory List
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

        var listHost = new StackPanel();
        _body.Children.Add(MakeCard(listHost, new Thickness(14, 6, 14, 6)));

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

            countLbl.Text = $"Exibindo {Math.Min(filtered.Count, 80)} de {filtered.Count} driver(s) ({inv.TotalCount} assinados no sistema)";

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
                catBadge.Margin = new Thickness(0, 0, 6, 0);
                right.Children.Add(catBadge);

                string stText = d.HasError ? $"Erro ({d.ErrorCode})" : d.IsOld ? "Antigo (>2 anos)" : "WHQL OK";
                right.Children.Add(MakeBadge(stText, accentStyle: d.HasError || !d.IsOld));

                string iconKey = d.Category == "Vídeo / GPU" ? "gpu"
                               : d.Category == "Rede" ? "network"
                               : d.Category == "Armazenamento" ? "disk"
                               : d.Category == "Chipset / Sistema" ? "cpu"
                               : "settings";
                string meta = $"{d.Provider} • v{d.Version} • Data: {d.DriverDateLabel}" + (!string.IsNullOrEmpty(d.InfName) ? $" • {d.InfName}" : "");
                listHost.Children.Add(MakeSettingRow(iconKey, d.DeviceName, meta, right, titleWidth: 270));
            }
        };

        dSearchBox.TextChanged += (s, e) => { _driverSearch = dSearchBox.Text; renderDrivers(); };
        renderDrivers();
    }

    private async Task SearchWhqlDriversAsync()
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
    }
}
