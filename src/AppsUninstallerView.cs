using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using static Engine;

public partial class MainWindow
{
    // =========================================================================
    // DEDICATED TOP-LEVEL TAB: DESINSTALAR APPS (Clean, Native Logos, WebView2 Safe)
    // =========================================================================
    private string _appSearch = "";
    private string _appCategoryFilter = "Todos";
    private List<InstalledAppItem> _cachedInstalledApps;

    private async void BuildUninstallAppsPage()
    {
        int gen = _generation;

        _body.Children.Add(MakePageHeader(
            "Ignite Pro / Sistema & Apps / Desinstalar Apps",
            "Desinstalar Apps",
            "Inventário completo de programas Desktop (Win32/MSI) e apps da Microsoft Store (UWP) com logos reais nativas.",
            MakePrimaryButton("refresh", "Atualizar Inventário", () => { _cachedInstalledApps = null; BuildShellAndDraw(); }, capsule: _theme == AppTheme.Gamer, height: 38, fontSize: 13)));

        // Compact WebView2 Protection Banner (clean, zero Edge clutter!)
        var wvGrid = new Grid();
        wvGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        wvGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        wvGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var shieldBox = new Border
        {
            Width = 30,
            Height = 30,
            CornerRadius = new CornerRadius(8),
            Background = _pal.StatusPillBg,
            BorderBrush = _pal.StatusPillBorder,
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = VectorIcons.Create("shield", _pal.StatusPillFg, 15)
        };
        wvGrid.Children.Add(shieldBox);

        var wvTxt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        wvTxt.Children.Add(new TextBlock
        {
            Text = "Proteção WebView2 & Componentes Essenciais Ativa",
            Foreground = _pal.TextPrimary,
            FontSize = 12.5,
            FontWeight = FontWeights.Bold
        });
        wvTxt.Children.Add(new TextBlock
        {
            Text = "O WebView2 Runtime, Microsoft Store, drivers gráficos e Visual C++ são preservados automaticamente para não quebrar outros programas do Windows.",
            Foreground = _pal.TextMuted,
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap
        });
        Grid.SetColumn(wvTxt, 1);
        wvGrid.Children.Add(wvTxt);

        var goDebloatBtn = MakeSecondaryButton("Abrir Aba Debloat →", () => Navigate(AppPage.Debloat), 28, 11, iconKey: "debloat", variant: "accent");
        Grid.SetColumn(goDebloatBtn, 2);
        wvGrid.Children.Add(goDebloatBtn);

        var wvCard = MakeCard(wvGrid, new Thickness(13, 9, 13, 9));
        wvCard.Margin = new Thickness(0, 0, 0, 10);
        _body.Children.Add(wvCard);

        // Search + Category Filter Tabs
        var filterRow = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        filterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(280) });
        filterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var searchWrap = MakeSearchBoxWithPlaceholder(_appSearch, "Pesquisar aplicativo, editor ou pacote…", out var searchBox);
        filterRow.Children.Add(searchWrap);

        var pills = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var f in new[] { "Todos", "Desktop", "UWP / Loja", "Protegidos" })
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

        // Main App Inventory List
        var countLabel = new TextBlock { Text = "Inventariando programas Desktop e aplicativos Microsoft Store…", Foreground = _pal.TextMuted, FontSize = 11.5, Margin = new Thickness(2, 0, 0, 6) };
        _body.Children.Add(countLabel);

        var listHost = new StackPanel();
        listHost.Children.Add(new TextBlock { Text = "Consultando Registro e AppxPackage…", Foreground = _pal.TextMuted, FontSize = 12, Margin = new Thickness(4, 10, 4, 10) });
        _body.Children.Add(MakeCard(listHost, new Thickness(12, 6, 12, 6)));

        if (_cachedInstalledApps == null)
            _cachedInstalledApps = await Task.Run(() => AppUninstaller.DiscoverAllApps());
        if (gen != _generation) return;

        Action renderList = () =>
        {
            listHost.Children.Clear();
            var q = (_appSearch ?? "").Trim();
            var filtered = _cachedInstalledApps.Where(a =>
            {
                if (_appCategoryFilter == "Desktop" && a.Kind != "Desktop" && a.Kind != "Edge") return false;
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
                var kindBadge = MakeBadge(item.Kind == "UWP" ? "Store / UWP" : "Desktop");
                kindBadge.Margin = new Thickness(0, 0, 8, 0);
                rightStack.Children.Add(kindBadge);

                if (item.IsProtected)
                {
                    rightStack.Children.Add(MakeSecondaryButton("Protegido", () => { }, 26, 11, disabled: true, iconKey: "shield"));
                }
                else if (item.IsMicrosoftEdge)
                {
                    rightStack.Children.Add(MakeSecondaryButton("Desinstalar", () => ConfirmAndUninstallEdge(AppUninstaller.InspectMicrosoftEdge()), 26, 11, iconKey: "trash", variant: "danger"));
                }
                else if (item.Kind == "UWP")
                {
                    rightStack.Children.Add(MakeSecondaryButton("Desinstalar", () =>
                    {
                        if (AskConfirm($"Remover o aplicativo '{item.Name}' desta conta?\nDados locais do app podem ser apagados.", "Ignite Pro • Desinstalar App", "Remover", danger: true))
                        {
                            RunSingleTask("Remover " + item.Name, () =>
                            {
                                var (ok, msg) = AppUninstaller.UninstallUwpPackage(item);
                                if (ok) _cachedInstalledApps = null;
                                return new StepOutcome { Status = ok ? StepStatus.Applied : StepStatus.Failed, Message = msg };
                            });
                        }
                    }, 26, 11, iconKey: "trash", variant: "danger"));
                }
                else
                {
                    rightStack.Children.Add(MakeSecondaryButton("Desinstalar", () =>
                    {
                        if (AskConfirm($"Iniciar o desinstalador oficial de '{item.Name}'?", "Ignite Pro • Desinstalar Programa", "Desinstalar", danger: true))
                        {
                            var (ok, msg) = AppUninstaller.LaunchWin32Uninstaller(item);
                            if (ok) Notify(msg, "Ignite Pro • Desinstalar");
                            else NotifyError(msg);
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

    // Native Windows-style App Row displaying the real extracted application logo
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
            "• O WebView2 Runtime, EdgeCore e EdgeUpdate serão 100% PRESERVADOS para manter todos os apps do Windows funcionando.\n" +
            "• O Windows solicitará autorização UAC. Continuar?",
            "Ignite Pro • Desinstalar Navegador", "Desinstalar", danger: true)) return;

        RunSingleTask("Desinstalar navegador (WebView2 preservado)", () =>
        {
            var entry = Engine.Journal.RecordIntent("app:Microsoft.Edge", "edge_uninstall", $"Desinstalar Microsoft Edge v{edge.Version}", "String", edge.Version, "0", "Machine", "", 0, irreversible: true);
            try
            {
                Engine.Elevate("edge_uninstall");
                Engine.Journal.Complete(entry, "Removido (WebView2 intacto)", "Irreversível");
                _cachedInstalledApps = null;
                return new StepOutcome { Status = StepStatus.Applied, Message = "Navegador removido com sucesso! WebView2 100% preservado." };
            }
            catch (Exception ex)
            {
                Engine.Journal.Complete(entry, edge.Version, ex is UnauthorizedAccessException ? "Recusado" : "Falhou");
                throw;
            }
        });
    }
}
