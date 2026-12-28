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
    // DEDICATED TOP-LEVEL TAB: DEBLOAT COMPLETO (Win11Debloat + WinUtil + Scripts)
    // =========================================================================
    private readonly Dictionary<string, bool> _debloatTweakSelection = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, bool> _debloatAppSelection = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
    private bool _debloatSelectionInitialized;
    private string _debloatActiveCat = "Todos";
    private HashSet<string> _cachedDebloatInstalledApps;

    private void EnsureDebloatDefaults()
    {
        if (_debloatSelectionInitialized) return;
        _debloatSelectionInitialized = true;
        foreach (var t in DebloatEngine.SystemTweaks)
            _debloatTweakSelection[t.Id] = t.DefaultSelected;
        foreach (var a in Apps)
            _debloatAppSelection[a.Key] = BasicDefaultAppIds.Contains(a.Key) ||
                (!a.Key.Equals("Microsoft.MicrosoftStickyNotes", StringComparison.OrdinalIgnoreCase) &&
                 !a.Key.Equals("Microsoft.GamingApp", StringComparison.OrdinalIgnoreCase) &&
                 !a.Key.Equals("Microsoft.XboxApp", StringComparison.OrdinalIgnoreCase));
    }

    private async void BuildDebloatPage()
    {
        int gen = _generation;
        EnsureDebloatDefaults();

        Action runDebloatNow = () => LaunchUnifiedDebloat(autoApproveStart: false);

        _body.Children.Add(MakePageHeader(
            "Ignite Pro / Sistema & Apps / Debloat",
            "Debloat",
            "Remove OneDrive, Copilot/IA, LinkedIn, Adobe Express/Experience, Teams, Widgets, apps recomendados, telemetria e serviços ociosos em um único lote (apenas 1 UAC).",
            MakePrimaryButton("debloat", "Deblotar Agora", runDebloatNow, capsule: true, height: 38, fontSize: 13)));

        // Hero Action Card: 1-Click "Deblotar Agora" + Restore Point + History
        var heroGrid = new Grid();
        heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        int selectedTweaksCount = DebloatEngine.SystemTweaks.Count(t => _debloatTweakSelection.TryGetValue(t.Id, out bool on) && on);
        int installedBloatCount = _cachedDebloatInstalledApps == null
            ? 0
            : Apps.Keys.Count(k => _cachedDebloatInstalledApps.Contains(k) && _debloatAppSelection.TryGetValue(k, out bool on) && on);
        int totalSelected = selectedTweaksCount + installedBloatCount;

        var heroLeft = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var hTitle = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        hTitle.Children.Add(VectorIcons.Create("debloat", _pal.Accent, 18));
        hTitle.Children.Add(new TextBlock
        {
            Text = $"Pacote de Limpeza Pronto — {totalSelected} item(ns) selecionado(s)",
            Foreground = _pal.TextPrimary,
            FontSize = 15,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(8, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
        hTitle.Children.Add(MakeBadge("100% Reversível", accentStyle: true));
        heroLeft.Children.Add(hTitle);

        heroLeft.Children.Add(new TextBlock
        {
            Text = "Você revisa e aprova tudo dentro do Ignite Pro (zero janelas repetidas de UAC). Ao final, tudo é aplicado em 1 único lote elevado — Store, Defender, Update e WebView2 permanecem protegidos.",
            Foreground = _pal.TextMuted,
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 5, 14, 0)
        });
        heroGrid.Children.Add(heroLeft);

        var heroBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        heroBtns.Children.Add(MakeSecondaryButton("Criar Ponto de Restauração", () =>
        {
            if (AskConfirm("Criar um Ponto de Restauração do Windows antes do Debloat?\n\nRecomendado caso deseje restaurar o sistema inteiro posteriormente.", "Ignite Pro • Ponto de Restauração", "Criar Ponto"))
            {
                try
                {
                    DebloatEngine.LaunchRestorePointElevated();
                    NotifySuccess("Criação do Ponto de Restauração iniciada com sucesso!", "Ignite Pro • Restauração");
                }
                catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { }
                catch (Exception ex) { NotifyError("Não foi possível criar o ponto de restauração: " + ex.Message); }
            }
        }, 32, 11.5, iconKey: "backup", variant: "accent"));

        var debloatOneClick = MakePrimaryButton("play", "Deblotar Agora", runDebloatNow, capsule: true, height: 34, fontSize: 12.5);
        debloatOneClick.Margin = new Thickness(8, 0, 0, 0);
        heroBtns.Children.Add(debloatOneClick);

        Grid.SetColumn(heroBtns, 1);
        heroGrid.Children.Add(heroBtns);

        var heroCard = MakeCard(heroGrid, new Thickness(15, 12, 15, 12));
        heroCard.BorderBrush = _pal.Accent;
        heroCard.Margin = new Thickness(0, 0, 0, 10);
        _body.Children.Add(heroCard);

        // Category Filter Bar + Quick Select Buttons (compact labels so all 6 fit on 1 row)
        var bar = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var catPills = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var cats = new[]
        {
            Tuple.Create("Todos", "Todos"),
            Tuple.Create("Remoção Profunda", "Profundo"),
            Tuple.Create("Serviços & Processos", "Serviços"),
            Tuple.Create("Telemetria & Privacidade", "Telemetria"),
            Tuple.Create("Jogos & Interface", "Jogos"),
            Tuple.Create("Apps Bloatware", "Apps")
        };
        foreach (var cat in cats)
        {
            string catKey = cat.Item1;
            string catLabel = cat.Item2;
            UIElement b = _debloatActiveCat == catKey
                ? MakePrimaryButton(null, catLabel, () => { _debloatActiveCat = catKey; BuildShellAndDraw(); }, capsule: true, height: 27, fontSize: 11)
                : MakeSecondaryButton(catLabel, () => { _debloatActiveCat = catKey; BuildShellAndDraw(); }, 27, 11);
            var wrap = new Border { Margin = new Thickness(0, 0, 5, 0), Child = b };
            catPills.Children.Add(wrap);
        }
        bar.Children.Add(catPills);

        var quickSel = new StackPanel { Orientation = Orientation.Horizontal };
        quickSel.Children.Add(MakeSecondaryButton("Recomendado", () =>
        {
            _debloatSelectionInitialized = false;
            EnsureDebloatDefaults();
            BuildShellAndDraw();
        }, 27, 11, iconKey: "check", variant: "success"));
        var clearBtn = MakeSecondaryButton("Desmarcar Tudo", () =>
        {
            foreach (var k in _debloatTweakSelection.Keys.ToList()) _debloatTweakSelection[k] = false;
            foreach (var k in _debloatAppSelection.Keys.ToList()) _debloatAppSelection[k] = false;
            BuildShellAndDraw();
        }, 27, 11, iconKey: "trash");
        clearBtn.Margin = new Thickness(6, 0, 0, 0);
        quickSel.Children.Add(clearBtn);
        Grid.SetColumn(quickSel, 1);
        bar.Children.Add(quickSel);
        _body.Children.Add(bar);

        // System Tweaks Sections (grouped cleanly by category)
        if (_debloatActiveCat != "Apps Bloatware")
        {
            var groups = DebloatEngine.SystemTweaks
                .Where(t => _debloatActiveCat == "Todos" || t.Category == _debloatActiveCat)
                .GroupBy(t => t.Category);

            foreach (var grp in groups)
            {
                var gSp = new StackPanel();
                var gHead = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                gHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                gHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                gHead.Children.Add(new TextBlock { Text = grp.Key, Foreground = _pal.TextPrimary, FontSize = 13.5, FontWeight = FontWeights.Bold });
                var cntBadge = MakeBadge($"{grp.Count()} otimização(ões)");
                Grid.SetColumn(cntBadge, 1);
                gHead.Children.Add(cntBadge);
                gSp.Children.Add(gHead);

                bool first = true;
                foreach (var tweak in grp)
                {
                    if (!first) gSp.Children.Add(new Border { Height = 1, Background = _pal.Divider });
                    first = false;
                    var item = tweak;
                    bool isSel = _debloatTweakSelection.TryGetValue(item.Id, out bool v) && v;
                    bool alreadyApplied = DebloatEngine.ReadTweakState(item.Id) == "1" ||
                        (item.Id == "debloat_svchost_split" && long.TryParse(DebloatEngine.ReadTweakState(item.Id), out long kb) && kb >= 16777216);

                    var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    var srcBadge = MakeBadge(alreadyApplied ? "Já Aplicado" : item.SourceTag, accentStyle: alreadyApplied);
                    srcBadge.Margin = new Thickness(0, 0, 8, 0);
                    right.Children.Add(srcBadge);
                    right.Children.Add(Gauges.CreateToggleSwitch(_pal, isSel, on => _debloatTweakSelection[item.Id] = on, item.Name));

                    gSp.Children.Add(MakeSettingRow(item.IconKey, item.Name, item.Description, right, titleWidth: 270));
                }

                var gCard = MakeCard(gSp, new Thickness(14, 10, 14, 8));
                gCard.Margin = new Thickness(0, 0, 0, 10);
                _body.Children.Add(gCard);
            }
        }

        // Microsoft / Sponsored Bloatware UWP Apps Section
        if (_debloatActiveCat == "Todos" || _debloatActiveCat == "Apps Bloatware")
        {
            var appsSp = new StackPanel();
            var aHead = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            aHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            aHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            aHead.Children.Add(new TextBlock { Text = "Apps Bloatware da Microsoft & Patrocinados Instalados", Foreground = _pal.TextPrimary, FontSize = 13.5, FontWeight = FontWeights.Bold });
            var aBadge = MakeBadge("Win11Debloat • Windows10Debloater");
            Grid.SetColumn(aBadge, 1);
            aHead.Children.Add(aBadge);
            appsSp.Children.Add(aHead);

            var appsListHost = new StackPanel();
            appsListHost.Children.Add(new TextBlock { Text = "Detectando bloatware instalado neste PC…", Foreground = _pal.TextMuted, FontSize = 11.5, Margin = new Thickness(0, 6, 0, 6) });
            appsSp.Children.Add(appsListHost);

            var aCard = MakeCard(appsSp, new Thickness(14, 10, 14, 8));
            aCard.Margin = new Thickness(0, 0, 0, 10);
            _body.Children.Add(aCard);

            if (_cachedDebloatInstalledApps == null)
            {
                try { _cachedDebloatInstalledApps = await Task.Run(() => Engine.InstalledApps()); }
                catch { _cachedDebloatInstalledApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase); }
            }
            if (gen != _generation) return;

            appsListHost.Children.Clear();
            var presentApps = Apps.Where(kv => _cachedDebloatInstalledApps.Contains(kv.Key)).ToList();
            if (presentApps.Count == 0)
            {
                appsListHost.Children.Add(new TextBlock
                {
                    Text = "Excelente! Nenhum app bloatware da lista foi encontrado instalado nesta conta.",
                    Foreground = _pal.StatusPillFg,
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(0, 6, 0, 6)
                });
            }
            else
            {
                bool first = true;
                foreach (var kv in presentApps)
                {
                    if (!first) appsListHost.Children.Add(new Border { Height = 1, Background = _pal.Divider });
                    first = false;
                    string key = kv.Key;
                    string name = kv.Value;
                    string desc = AppDescriptions.TryGetValue(key, out var d) ? d : "App pré-instalado opcional";
                    bool isSel = _debloatAppSelection.TryGetValue(key, out bool onVal) && onVal;
                    appsListHost.Children.Add(MakeSettingRow("apps", name, desc,
                        Gauges.CreateToggleSwitch(_pal, isSel, on => _debloatAppSelection[key] = on, name), titleWidth: 270));
                }
            }
        }
    }

    private void LaunchUnifiedDebloat(bool autoApproveStart)
    {
        var wizardItems = new List<DebloatWizardItem>();
        string batchId = "debloat-" + DateTime.UtcNow.ToString("HHmmss");
        int seq = 0;

        // 1. Selected System / Service / Registry / Telemetry Tweaks
        foreach (var tweak in DebloatEngine.SystemTweaks)
        {
            if (!_debloatTweakSelection.TryGetValue(tweak.Id, out bool sel) || !sel) continue;
            var item = tweak;
            int mySeq = ++seq;
            wizardItems.Add(new DebloatWizardItem
            {
                Key = item.Id,
                Name = item.Name,
                KindLabel = item.Category,
                IconKey = item.IconKey,
                Description = item.Description,
                VisualGuideTip = item.VisualGuide,
                ExecuteWork = () => Engine.Change(item.Id, "1", "Debloat • " + item.Name, batchId, mySeq)
            });
        }

        // 2. Selected Installed Microsoft Bloatware Apps
        if (_cachedDebloatInstalledApps != null)
        {
            foreach (var kv in Apps)
            {
                if (!_cachedDebloatInstalledApps.Contains(kv.Key)) continue;
                if (!_debloatAppSelection.TryGetValue(kv.Key, out bool sel) || !sel) continue;
                string key = kv.Key;
                string title = kv.Value;
                string desc = AppDescriptions.TryGetValue(key, out var d) ? d : "Aplicativo opcional pré-instalado da Microsoft.";
                int mySeq = ++seq;

                wizardItems.Add(new DebloatWizardItem
                {
                    Key = key,
                    Name = title,
                    KindLabel = "App Bloatware",
                    IconKey = "apps",
                    Description = desc,
                    VisualGuideTip = $"Remove apenas o app opcional '{title}' desta conta. Reinstalável pela Microsoft Store. WebView2, Store e Defender permanecem intactos.",
                    ExecuteWork = () => Engine.Change(key, "0", "Debloat App • " + title, batchId, mySeq)
                });
            }
        }

        if (wizardItems.Count == 0)
        {
            NotifyWarning("Selecione pelo menos um item de Debloat antes de iniciar.", "Ignite Pro • Debloat");
            return;
        }

        var dlg = new DebloatWizardWindow(this, _pal, wizardItems, previewOnly: false);
        dlg.ShowDialog();
        if (dlg.AnyApplied)
        {
            _cachedDebloatInstalledApps = null;
            _cachedInstalledApps = null;
            BuildShellAndDraw();
        }
    }
}
