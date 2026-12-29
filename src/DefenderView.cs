using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Forms = System.Windows.Forms;

public partial class MainWindow
{
    // =========================================================================
    // CONTROLE: WINDOWS DEFENDER & EXCLUSÕES DE JOGOS (BASE v9.0 -> v10.0)
    // =========================================================================
    private DefenderStatusSnapshot _cachedDefender;
    private List<string> _detectedGameExclFolders;

    private async void BuildDefenderPage()
    {
        int gen = _generation;

        _body.Children.Add(MakePageHeader(
            "Ignite Pro / Controle / Windows Defender",
            "Windows Defender & Exclusões de Jogos",
            "Gerencie exclusões de pastas de jogos (elimina stutters do MsMpEng.exe durante partidas) e controle a Proteção em Tempo Real de forma transparente e compatível com o Windows 11.",
            MakePrimaryButton("refresh", "Atualizar Status", () => { _cachedDefender = null; BuildShellAndDraw(preserveScroll: true); }, capsule: _theme == AppTheme.Gamer, height: 38, fontSize: 13)));

        if (_cachedDefender == null)
        {
            _body.Children.Add(MakeCard(new TextBlock
            {
                Text = "Consultando status oficial do Microsoft Defender (MSFT_MpComputerStatus)…",
                Foreground = _pal.TextMuted,
                FontSize = 12,
                Margin = new Thickness(4, 10, 4, 10)
            }));
            var st = await Task.Run(() => DefenderEngine.ReadStatus());
            var dirs = await Task.Run(() => DefenderEngine.DiscoverGameFoldersForExclusion());
            if (gen != _generation) return;
            _cachedDefender = st;
            _detectedGameExclFolders = dirs;
            BuildShellAndDraw(preserveScroll: true);
            return;
        }

        var d = _cachedDefender;

        // 1. Live Status KPI Strip (Responsive 4 -> 2 -> 2)
        var kpiGrid = MakeResponsiveUniformGrid(4, 2, 2);
        kpiGrid.Margin = new Thickness(0, 0, 0, 12);
        kpiGrid.Children.Add(MakeMiniKpi("Proteção em Tempo Real", d.RealTimeProtectionEnabled ? "Ativada" : "Desativada", d.RealTimeProtectionEnabled ? "Escaneamento ativo" : "Pausada pelo usuário", !d.RealTimeProtectionEnabled));
        kpiGrid.Children.Add(MakeMiniKpi("Tamper Protection", d.IsTamperProtected ? "Ligada (Win 11)" : "Desligada", d.IsTamperProtected ? "Bloqueia alterações externas" : "Controle pelo app liberado", d.IsTamperProtected));
        kpiGrid.Children.Add(MakeMiniKpi("Monitor Comportamento", d.BehaviorMonitorEnabled ? "Ativo" : "Inativo", "Análise heurística", false));
        kpiGrid.Children.Add(MakeMiniKpi("Exclusões Ativas", d.ExclusionPaths.Count.ToString(), "Pastas ignoradas no scan", d.ExclusionPaths.Count > 0));
        _body.Children.Add(kpiGrid);

        // 2. Real-Time Protection Control Card (Honest Tamper Protection Handling & SignPath Compliant!)
        var rtSp = new StackPanel();
        var rtHead = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 6) };
        rtHead.Children.Add(VectorIcons.Create("shield", _pal.Accent, 18));
        rtHead.Children.Add(new TextBlock
        {
            Text = "Controle da Proteção em Tempo Real (Microsoft Defender)",
            Foreground = _pal.TextPrimary,
            FontSize = 14.5,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(8, 0, 10, 0)
        });
        rtHead.Children.Add(MakeBadge(d.RealTimeProtectionEnabled ? "ATIVO" : "DESATIVADO", accentStyle: !d.RealTimeProtectionEnabled));
        rtSp.Children.Add(rtHead);

        rtSp.Children.Add(new TextBlock
        {
            Text = d.StatusSummary + "\nPreparado para a futura versão 10.0 — zero técnicas invasivas ou bypasses que gerem falsos positivos no SmartScreen/SignPath.",
            Foreground = _pal.TextMuted,
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10)
        });

        if (d.IsTamperProtected)
        {
            var warnBox = MakeVisualGuideBox(
                "No Windows 11, a 'Proteção contra Adulteração' (Tamper Protection) impede que qualquer aplicativo desligue o Defender automaticamente. " +
                "Para desligar a Proteção em Tempo Real: (1) Clique em 'Abrir Segurança do Windows' abaixo → (2) Desative 'Proteção contra Adulteração' ou pause 'Proteção em Tempo Real' diretamente → (3) Clique em 'Atualizar Status'.",
                false, forceMandatory: true);
            if (warnBox is FrameworkElement wfe) wfe.Margin = new Thickness(0, 0, 0, 10);
            rtSp.Children.Add(warnBox);

            var btns = new WrapPanel();
            var openWinSec = MakePrimaryButton("external", "Abrir Segurança do Windows", () => DefenderEngine.OpenWindowsDefenderThreatSettings(), capsule: true, height: 34, fontSize: 12);
            openWinSec.Margin = new Thickness(0, 0, 8, 6);
            btns.Children.Add(openWinSec);
            var refBtn = MakeSecondaryButton("Já desativei o Tamper — Recarregar", () => { _cachedDefender = null; BuildShellAndDraw(preserveScroll: true); }, 34, 11.5, iconKey: "refresh");
            refBtn.Margin = new Thickness(0, 0, 0, 6);
            btns.Children.Add(refBtn);
            rtSp.Children.Add(btns);
        }
        else
        {
            var btns = new WrapPanel();
            bool isOn = d.RealTimeProtectionEnabled;
            var toggleBtn = isOn
                ? MakeSecondaryButton("Desativar Proteção em Tempo Real", () =>
                {
                    if (AskConfirm(
                        "Desativar temporariamente a Proteção em Tempo Real do Microsoft Defender?\n\n" +
                        "AVISO DE SEGURANÇA: Seu computador ficará sem verificação antivírus em tempo real até que você reative aqui ou instale outro antivírus.\n" +
                        "100% reversível em 1 clique no app ou no Histórico.",
                        "Ignite Pro • Desativar Windows Defender", "Desativar Agora", danger: true))
                    {
                        RunSingleTask("Desativar Proteção em Tempo Real (Defender)", () =>
                        {
                            var res = Engine.Change("defender_realtime", "0", "Windows Defender: Desativar Proteção em Tempo Real");
                            _cachedDefender = null;
                            return res;
                        });
                    }
                }, 36, 12, iconKey: "warning", variant: "danger")
                : MakePrimaryButton("shield", "Reativar Proteção em Tempo Real", () =>
                {
                    RunSingleTask("Reativar Proteção em Tempo Real (Defender)", () =>
                    {
                        var res = Engine.Change("defender_realtime", "1", "Windows Defender: Reativar Proteção em Tempo Real");
                        _cachedDefender = null;
                        return res;
                    });
                }, capsule: true, height: 36, fontSize: 12.5);

            toggleBtn.Margin = new Thickness(0, 0, 8, 6);
            btns.Children.Add(toggleBtn);
            var openWinSec = MakeSecondaryButton("Abrir Segurança do Windows", () => DefenderEngine.OpenWindowsDefenderThreatSettings(), 36, 11.5, iconKey: "external");
            openWinSec.Margin = new Thickness(0, 0, 0, 6);
            btns.Children.Add(openWinSec);
            rtSp.Children.Add(btns);
        }

        var rtCard = MakeCard(rtSp, new Thickness(15, 13, 15, 13));
        rtCard.BorderBrush = d.RealTimeProtectionEnabled ? _pal.Border : ThemePalette.B("#F59E0B");
        rtCard.Margin = new Thickness(0, 0, 0, 12);
        _body.Children.Add(rtCard);

        // 3. Recommended Game Folder Exclusions Card (Best way to eliminate MsMpEng stutters SAFELY!)
        var exSp = new StackPanel();
        var exHead = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        exHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        exHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var exTitle = new StackPanel();
        exTitle.Children.Add(new TextBlock { Text = "Exclusões Inteligentes de Pastas de Jogos (Anti-Stutter Seguro)", Foreground = _pal.TextPrimary, FontSize = 14, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap });
        exTitle.Children.Add(new TextBlock { Text = "Impede o Windows Defender (MsMpEng.exe) de escanear mapas e assets do Valorant/Steam durante partidas sem desligar sua segurança geral.", Foreground = _pal.TextMuted, FontSize = 11.5, TextWrapping = TextWrapping.Wrap });
        exHead.Children.Add(exTitle);

        var addCustomBtn = MakeSecondaryButton("Adicionar Pasta…", () =>
        {
            using (var dlg = new Forms.FolderBrowserDialog { Description = "Escolha a pasta do jogo para adicionar às exclusões do Microsoft Defender:" })
            {
                if (dlg.ShowDialog() == Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
                {
                    string path = dlg.SelectedPath;
                    if (!DefenderEngine.IsSafeExclusionPath(path))
                    {
                        NotifyWarning("Por segurança, não é permitido excluir a raiz do disco ou a pasta Windows.", "Ignite Pro • Defender");
                        return;
                    }
                    RunSingleTask("Exclusão Defender: " + path, () =>
                    {
                        var res = Engine.Change("defender_excl:" + path, "1", "Defender Exclusão • " + path);
                        _cachedDefender = null;
                        return res;
                    });
                }
            }
        }, 30, 11.5, iconKey: "folder", variant: "accent");
        Grid.SetColumn(addCustomBtn, 1);
        exHead.Children.Add(addCustomBtn);
        exSp.Children.Add(exHead);

        var gameDirs = _detectedGameExclFolders ?? new List<string>();
        if (gameDirs.Count == 0)
        {
            exSp.Children.Add(new TextBlock { Text = "Nenhuma pasta padrão de jogos (Riot Games / Steam / Epic) detectada automaticamente. Use 'Adicionar Pasta…' acima.", Foreground = _pal.TextMuted, FontSize = 11.5, Margin = new Thickness(0, 4, 0, 4) });
        }
        else
        {
            bool first = true;
            foreach (var dir in gameDirs)
            {
                if (!first) exSp.Children.Add(new Border { Height = 1, Background = _pal.Divider });
                first = false;
                string folder = dir;
                bool excluded = d.ExclusionPaths.Any(x => string.Equals(x.TrimEnd('\\'), folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));

                var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var bdg = MakeBadge(excluded ? "✓ Na Exclusão" : "Monitorada", accentStyle: excluded);
                bdg.Margin = new Thickness(0, 0, 8, 0);
                right.Children.Add(bdg);

                right.Children.Add(Gauges.CreateToggleSwitch(_pal, excluded, on =>
                {
                    RunSingleTask((on ? "Adicionar" : "Remover") + " exclusão Defender: " + folder, () =>
                    {
                        var res = Engine.Change("defender_excl:" + folder, on ? "1" : "0", "Defender Exclusão • " + folder);
                        _cachedDefender = null;
                        return res;
                    });
                }, "Exclusão " + folder));

                exSp.Children.Add(MakeSettingRow("gamepad", System.IO.Path.GetFileName(folder.TrimEnd('\\')), folder, right, titleWidth: 190));
            }
        }

        var exCard = MakeCard(exSp, new Thickness(15, 12, 15, 10));
        _body.Children.Add(exCard);
    }
}
