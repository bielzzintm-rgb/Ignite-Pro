using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using static Engine;
using static Rules;

public partial class MainWindow
{
    // =========================================================================
    // 6. DEDICATED TOP-LEVEL TAB: DESINSTALAR APPS & MICROSOFT EDGE + DEBLOAT
    // =========================================================================
    private string _appSearch = "";
    private string _appCategoryFilter = "Todos";
    private List<InstalledAppItem> _cachedInstalledApps;

    private async void BuildUninstallAppsPage()
    {
        int gen = _generation;
        var edge = AppUninstaller.InspectMicrosoftEdge();

        _body.Children.Add(MakePageHeader(
            "Ignite Pro / Sistema & Apps / Desinstalar Apps",
            "Desinstalar Apps & Microsoft Edge",
            "Aba dedicada para remover qualquer aplicativo instalado, programas Desktop, apps da Loja e o Microsoft Edge preservando o WebView2.",
            MakePrimaryButton("refresh", "Atualizar Inventário", () => BuildShellAndDraw(), capsule: _theme == AppTheme.Gamer, height: 38, fontSize: 13)));

        // Hero Banner: Microsoft Edge Safe Removal (Prominent, Transparent, WebView2 Protected!)
        var edgeGrid = new Grid();
        edgeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        edgeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var edgeLeft = new StackPanel();
        var eTitleRow = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var edgeLogoSrc = edge.IsInstalled ? AppIconExtractor.GetIcon(edge.BrowserExePath) : null;
        if (edgeLogoSrc != null)
        {
            var edgeImg = new Image { Source = edgeLogoSrc, Width = 24, Height = 24, VerticalAlignment = VerticalAlignment.Center };
            System.Windows.Media.RenderOptions.SetBitmapScalingMode(edgeImg, System.Windows.Media.BitmapScalingMode.HighQuality);
            eTitleRow.Children.Add(edgeImg);
        }
        else
        {
            eTitleRow.Children.Add(VectorIcons.Create("broom", _pal.Accent, 18));
        }
        eTitleRow.Children.Add(new TextBlock
        {
            Text = edge.IsInstalled ? $"Microsoft Edge detectado (v{edge.Version})" : "Microsoft Edge não está instalado",
            Foreground = _pal.TextPrimary,
            FontSize = 15,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(8, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
        eTitleRow.Children.Add(MakeBadge("WebView2 100% Preservado", accentStyle: true));
        edgeLeft.Children.Add(eTitleRow);

        edgeLeft.Children.Add(new TextBlock
        {
            Text = edge.IsInstalled
                ? "Remove APENAS o navegador Microsoft Edge (msedge.exe, atalhos e registro de navegador), preservando 100% o WebView2 Runtime, EdgeCore e EdgeUpdate para não quebrar outros apps."
                : "O navegador Edge foi removido. Os componentes WebView2 Runtime e EdgeCore continuam 100% intactos para apps do Windows.",
            Foreground = _pal.TextMuted,
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 14, 6)
        });

        var blockRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        blockRow.Children.Add(Gauges.CreateToggleSwitch(_pal, edge.ReinstallBlocked, on =>
        {
            RunSingleTask(on ? "Bloquear reinstalação automática do navegador Edge" : "Permitir reinstalação do navegador Edge",
                () => Engine.Change("edge_block_reinstall", on ? "1" : "0", "Política de reinstalação do navegador Microsoft Edge"));
        }, "Bloquear reinstalação automática do navegador Microsoft Edge"));
        blockRow.Children.Add(new TextBlock
        {
            Text = "Bloquear reinstalação automática apenas do navegador Edge (mantém WebView2 atualizando • reversível)",
            Foreground = _pal.TextSecondary,
            FontSize = 11.5,
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
        edgeLeft.Children.Add(blockRow);
        edgeGrid.Children.Add(edgeLeft);

        var edgeRight = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        if (edge.IsInstalled)
        {
            edgeRight.Children.Add(MakePrimaryButton("trash", "Desinstalar Edge", () => ConfirmAndUninstallEdge(edge), capsule: true, height: 38, fontSize: 13));
        }
        else
        {
            edgeRight.Children.Add(MakeSecondaryButton("Edge Removido", () => { }, 32, 12, disabled: true));
        }
        Grid.SetColumn(edgeRight, 1);
        edgeGrid.Children.Add(edgeRight);

        var edgeHero = MakeCard(edgeGrid, new Thickness(15, 12, 15, 12));
        edgeHero.BorderBrush = _pal.Accent;
        edgeHero.Margin = new Thickness(0, 0, 0, 12);
        _body.Children.Add(edgeHero);

        // Search + Category Filter Tabs (including Debloat Rápido!)
        var filterRow = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        filterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(260) });
        filterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var searchWrap = MakeSearchBoxWithPlaceholder(_appSearch, "Pesquisar aplicativo, editor ou pacote…", out var searchBox);
        filterRow.Children.Add(searchWrap);

        var pills = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var f in new[] { "Todos", "Desktop", "UWP / Loja", "Debloat Rápido", "Protegidos" })
        {
            string fl = f;
            var btn = fl == _appCategoryFilter
                ? MakePrimaryButton(null, fl, () => { _appCategoryFilter = fl; BuildShellAndDraw(); }, capsule: true, height: 28, fontSize: 11)
                : MakeSecondaryButton(fl, () => { _appCategoryFilter = fl; BuildShellAndDraw(); }, height: 28, fontSize: 11);
            btn.Margin = new Thickness(4, 0, 0, 0);
            pills.Children.Add(btn);
        }
        Grid.SetColumn(pills, 1);
        filterRow.Children.Add(pills);
        _body.Children.Add(filterRow);

        if (_appCategoryFilter == "Debloat Rápido")
        {
            BuildCuratedDebloatSection(gen);
            return;
        }

        // Main App Inventory List
        var countLabel = new TextBlock { Text = "Inventariando programas Desktop e aplicativos Microsoft Store…", Foreground = _pal.TextMuted, FontSize = 11.5, Margin = new Thickness(2, 0, 0, 6) };
        _body.Children.Add(countLabel);

        var listHost = new StackPanel();
        listHost.Children.Add(new TextBlock { Text = "Consultando Registro e AppxPackage…", Foreground = _pal.TextMuted, FontSize = 12, Margin = new Thickness(4, 10, 4, 10) });
        _body.Children.Add(MakeCard(listHost, new Thickness(12, 6, 12, 6)));
        _body.Children.Add(MakeVisualGuideBox("Microsoft Store, WebView2 Runtime, drivers gráficos, Visual C++ e o próprio Ignite Pro ficam protegidos contra remoção acidental.", true, forceMandatory: true));

        _cachedInstalledApps = await Task.Run(() => AppUninstaller.DiscoverAllApps());
        if (gen != _generation) return;

        Action renderList = () =>
        {
            listHost.Children.Clear();
            var q = (_appSearch ?? "").Trim();
            var filtered = _cachedInstalledApps.Where(a =>
            {
                if (_appCategoryFilter == "Desktop" && a.Kind != "Desktop") return false;
                if (_appCategoryFilter == "UWP / Loja" && a.Kind != "UWP") return false;
                if (_appCategoryFilter == "Protegidos" && !a.IsProtected) return false;
                if (!string.IsNullOrEmpty(q) &&
                    a.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                    a.Publisher.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) return false;
                return true;
            }).ToList();

            countLabel.Text = $"Exibindo {Math.Min(80, filtered.Count)} de {filtered.Count} aplicativo(s) encontrados ({_cachedInstalledApps.Count} no total)";

            if (filtered.Count == 0)
            {
                listHost.Children.Add(new TextBlock { Text = "Nenhum aplicativo corresponde à busca.", Foreground = _pal.TextMuted, FontSize = 12, Margin = new Thickness(4, 10, 4, 10) });
                return;
            }

            bool first = true;
            foreach (var app in filtered.Take(80))
            {
                if (!first) listHost.Children.Add(new Border { Height = 1, Background = _pal.Divider });
                first = false;
                var item = app;

                var rightStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var kindBadge = MakeBadge(item.Kind == "Edge" ? "Edge" : item.Kind == "UWP" ? "Store / UWP" : "Desktop", accentStyle: item.Kind == "Edge");
                kindBadge.Margin = new Thickness(0, 0, 8, 0);
                rightStack.Children.Add(kindBadge);

                if (item.IsProtected)
                {
                    rightStack.Children.Add(MakeSecondaryButton("Protegido", () => { }, 26, 11, disabled: true, iconKey: "shield"));
                }
                else if (item.IsMicrosoftEdge)
                {
                    rightStack.Children.Add(MakeSecondaryButton("Desinstalar Edge", () => ConfirmAndUninstallEdge(edge), 26, 11, iconKey: "trash", variant: "danger"));
                }
                else if (item.Kind == "UWP")
                {
                    rightStack.Children.Add(MakeSecondaryButton("Remover App", () =>
                    {
                        if (AskConfirm($"Remover o aplicativo da Loja '{item.Name}' desta conta?\nDados locais do app podem ser apagados."))
                        {
                            RunSingleTask("Remover " + item.Name, () =>
                            {
                                var (ok, msg) = AppUninstaller.UninstallUwpPackage(item);
                                return new StepOutcome { Status = ok ? StepStatus.Applied : StepStatus.Failed, Message = msg };
                            });
                        }
                    }, 26, 11, iconKey: "trash", variant: "danger"));
                }
                else
                {
                    rightStack.Children.Add(MakeSecondaryButton("Desinstalar", () =>
                    {
                        if (AskConfirm($"Iniciar o desinstalador oficial de '{item.Name}'?"))
                        {
                            var (ok, msg) = AppUninstaller.LaunchWin32Uninstaller(item);
                            Notify(msg);
                        }
                    }, 26, 11, iconKey: "trash", variant: "danger"));
                }

                string meta = $"{item.Publisher}" + (!string.IsNullOrEmpty(item.Version) ? $" • v{item.Version}" : "") + (!string.IsNullOrEmpty(item.SizeLabel) ? $" • {item.SizeLabel}" : "");
                listHost.Children.Add(MakeInstalledAppRow(item, meta, rightStack));
            }
        };

        searchBox.TextChanged += (s, e) => { _appSearch = searchBox.Text; renderList(); };
        renderList();
    }

    // Native Windows-style App Row displaying the real extracted application logo!
    private Grid MakeInstalledAppRow(InstalledAppItem item, string meta, UIElement rightAction)
    {
        var g = new Grid { Margin = new Thickness(0, 7, 0, 7) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var logoSrc = AppIconExtractor.GetIcon(item.IconSourcePath);
        UIElement iconVisual;
        if (logoSrc != null)
        {
            var img = new Image
            {
                Source = logoSrc,
                Width = 24,
                Height = 24,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            System.Windows.Media.RenderOptions.SetBitmapScalingMode(img, System.Windows.Media.BitmapScalingMode.HighQuality);
            iconVisual = img;
        }
        else
        {
            // Clean fallback monogram badge if app registers no icon resource on disk
            string initial = !string.IsNullOrWhiteSpace(item.Name) ? item.Name.Trim().Substring(0, 1).ToUpperInvariant() : "?";
            iconVisual = item.IsProtected
                ? VectorIcons.Create("lock", _pal.Accent, 15)
                : (UIElement)new TextBlock
                {
                    Text = initial,
                    Foreground = _pal.Accent,
                    FontSize = 13,
                    FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
        }

        var iconBox = new Border
        {
            Width = 32,
            Height = 32,
            CornerRadius = new CornerRadius(7),
            Background = _pal.SubSurfaceBg,
            BorderBrush = _pal.Border,
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Child = iconVisual
        };
        g.Children.Add(iconBox);

        var titleTb = new TextBlock
        {
            Text = item.Name,
            Foreground = _pal.TextPrimary,
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 0, 10, 0)
        };
        Grid.SetColumn(titleTb, 1);
        g.Children.Add(titleTb);

        var metaTb = new TextBlock
        {
            Text = meta,
            Foreground = _pal.TextMuted,
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 0, 12, 0)
        };
        Grid.SetColumn(metaTb, 2);
        g.Children.Add(metaTb);

        Grid.SetColumn(rightAction, 3);
        g.Children.Add(rightAction);
        return g;
    }

    private void ConfirmAndUninstallEdge(EdgeStatusInfo edge)
    {
        if (!AskConfirm(
            $"Desinstalar o navegador Microsoft Edge (versão {edge.Version})?\n\n" +
            "• Usa o instalador oficial da Microsoft (setup.exe --uninstall --system-level --force-uninstall).\n" +
            "• O Microsoft Edge WebView2 Runtime será PRESERVADO para manter todos os apps do Windows funcionando.\n" +
            "• Você pode reinstalar o Edge depois via site da Microsoft ou 'winget install Microsoft.Edge'.\n" +
            "• O Windows solicitará autorização UAC. Continuar?")) return;

        RunSingleTask("Desinstalar Microsoft Edge (preservando WebView2)", () =>
        {
            var entry = Engine.Journal.RecordIntent("app:Microsoft.Edge", "edge_uninstall", $"Desinstalar Microsoft Edge v{edge.Version}", "String", edge.Version, "0", "Machine", "", 0, irreversible: true);
            try
            {
                Engine.Elevate("edge_uninstall");
                Engine.Journal.Complete(entry, "Removido (WebView2 intacto)", "Irreversível");
                return new StepOutcome { Status = StepStatus.Applied, Message = "Microsoft Edge removido com sucesso! WebView2 preservado." };
            }
            catch (Exception ex)
            {
                Engine.Journal.Complete(entry, edge.Version, ex is UnauthorizedAccessException ? "Recusado" : "Falhou");
                throw;
            }
        });
    }

    private async void BuildCuratedDebloatSection(int gen)
    {
        var pGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        for (int i = 0; i < 3; i++) pGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var p1 = MakeMiniKpi("Perfil 1 • Só Aplicativos", "Essencial", "Clipchamp, Notícias e Solitaire (explícitos)", _debloatProfile == 0);
        var p2 = MakeMiniKpi("Perfil 2 • Equilibrado", "Recomendado", "Inclui preferências de dicas e sugestões", _debloatProfile == 1);
        var p3 = MakeMiniKpi("Perfil 3 • Personalizado", "Sua Seleção", "Recupera sua lista salva localmente", _debloatProfile == 2);
        p1.Cursor = System.Windows.Input.Cursors.Hand; p1.MouseLeftButtonUp += (s, e) => { _debloatProfile = 0; BuildShellAndDraw(); };
        p2.Cursor = System.Windows.Input.Cursors.Hand; p2.MouseLeftButtonUp += (s, e) => { _debloatProfile = 1; BuildShellAndDraw(); };
        p3.Cursor = System.Windows.Input.Cursors.Hand; p3.MouseLeftButtonUp += (s, e) => { _debloatProfile = 2; BuildShellAndDraw(); };
        p1.Margin = new Thickness(0, 0, 6, 0); Grid.SetColumn(p1, 0);
        p2.Margin = new Thickness(4, 0, 4, 0); Grid.SetColumn(p2, 1);
        p3.Margin = new Thickness(6, 0, 0, 0); Grid.SetColumn(p3, 2);
        pGrid.Children.Add(p1); pGrid.Children.Add(p2); pGrid.Children.Add(p3);
        _body.Children.Add(pGrid);

        var listHost = new StackPanel();
        listHost.Children.Add(new TextBlock { Text = "Consultando aplicativos opcionais do catálogo…", Foreground = _pal.TextMuted, FontSize = 12, Margin = new Thickness(4, 8, 4, 8) });
        _body.Children.Add(MakeCard(listHost, new Thickness(14, 6, 14, 6)));

        var selectedMap = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var btnRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        btnRow.Children.Add(MakePrimaryButton("broom", "Iniciar Debloat Interativo (Passo a Passo)", () =>
        {
            var keys = Rules.Filter(selectedMap.Where(kv => kv.Value).Select(kv => kv.Key));
            if (keys.Length == 0) { Notify("Selecione pelo menos um item para revisar no assistente."); return; }
            string batchId = "debloat-" + DateTime.UtcNow.ToString("HHmmss");
            int seq = 0;

            var wizardItems = keys.Select(k =>
            {
                bool isApp = Apps.ContainsKey(k);
                string title = isApp ? Apps[k] : Options[k];
                string desc = isApp
                    ? (AppDescriptions.TryGetValue(k, out var d) ? d : "Aplicativo opcional pré-instalado do Windows.")
                    : "Preferência de sugestões e anúncios na conta atual do Windows (HKCU).";
                string tip = isApp
                    ? $"Remove apenas o aplicativo opcional '{title}' da sua conta. Você pode reinstalá-lo quando quiser na Microsoft Store. Nenhum componente essencial do sistema é afetado."
                    : $"Desativa '{title}' apenas na sua conta de usuário (HKCU). 100% reversível em 1 clique na aba Histórico do Ignite Pro.";

                return new DebloatWizardItem
                {
                    Key = k,
                    Name = title,
                    KindLabel = isApp ? "App UWP Opcional" : "Preferência HKCU",
                    IconKey = isApp ? "broom" : "settings",
                    Description = desc,
                    VisualGuideTip = tip,
                    ExecuteWork = () => Engine.Change(k, "0", (isApp ? "Remover app • " : "Desativar • ") + title, batchId, ++seq)
                };
            }).ToList();

            var dlg = new DebloatWizardWindow(this, _pal, wizardItems);
            dlg.ShowDialog();
            if (dlg.AnyApplied)
            {
                _cachedInstalledApps = null;
                BuildShellAndDraw();
            }
        }, capsule: _theme == AppTheme.Gamer, height: 34, fontSize: 12));
        var saveBtn = MakeSecondaryButton("Salvar Perfil", () =>
        {
            var ids = Rules.Filter(selectedMap.Where(kv => kv.Value).Select(kv => kv.Key));
            File.WriteAllLines(PrefPath("profile"), ids);
            Notify($"Perfil salvo ({ids.Length} itens).");
        }, 34, 12, iconKey: "save", variant: "success");
        saveBtn.Margin = new Thickness(8, 0, 0, 0);
        btnRow.Children.Add(saveBtn);
        _body.Children.Add(btnRow);

        HashSet<string> installed;
        try { installed = await Task.Run(() => Engine.InstalledApps()); }
        catch { installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase); }
        if (gen != _generation) return;

        listHost.Children.Clear();
        var saved = File.Exists(PrefPath("profile")) ? Rules.Filter(File.ReadAllLines(PrefPath("profile"))) : Array.Empty<string>();
        bool first = true;
        foreach (var app in Apps)
        {
            if (!installed.Contains(app.Key)) continue;
            if (!first) listHost.Children.Add(new Border { Height = 1, Background = _pal.Divider });
            first = false;
            bool def = _debloatProfile == 2 ? saved.Contains(app.Key) : Rules.Default(app.Key, _debloatProfile);
            selectedMap[app.Key] = def;
            string desc = AppDescriptions.TryGetValue(app.Key, out var d) ? d : "App opcional";
            listHost.Children.Add(MakeSettingRow("broom", app.Value, desc, Gauges.CreateToggleSwitch(_pal, def, on => selectedMap[app.Key] = on, app.Value)));
        }
        if (_debloatProfile >= 1)
        {
            foreach (var opt in Options)
            {
                if (!first) listHost.Children.Add(new Border { Height = 1, Background = _pal.Divider });
                first = false;
                bool def = _debloatProfile == 2 ? saved.Contains(opt.Key) : Rules.Default(opt.Key, _debloatProfile);
                selectedMap[opt.Key] = def;
                listHost.Children.Add(MakeSettingRow("settings", opt.Value, "Preferência HKCU reversível", Gauges.CreateToggleSwitch(_pal, def, on => selectedMap[opt.Key] = on, opt.Value)));
            }
        }
    }
}
