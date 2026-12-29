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
    // CONTROLE: WINDOWS ASSIGNMENTS (DEFENDER, WINDOWS UPDATE & EXCLUSÕES)
    // =========================================================================
    private DefenderStatusSnapshot _cachedDefender;
    private List<string> _detectedGameExclFolders;

    private async void BuildDefenderPage()
    {
        int gen = _generation;

        _body.Children.Add(MakePageHeader(
            "Ignite Pro / Controle / Windows Assignments",
            "Windows Assignments",
            "Controle centralizado e reversível do Windows Defender, Windows Update (pausar/desativar e impedir sobrescrita de drivers GPU) e exclusões de pastas de jogos.",
            MakePrimaryButton("refresh", "Atualizar Status", () => { _cachedDefender = null; BuildShellAndDraw(preserveScroll: true); }, capsule: _theme == AppTheme.Gamer, height: 38, fontSize: 13)));

        if (_cachedDefender == null)
        {
            _body.Children.Add(MakeCard(new TextBlock
            {
                Text = "Consultando status oficial do Windows Defender e Windows Update…",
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
        var wu = d.WindowsUpdate ?? new WindowsUpdateStatusSnapshot();

        // 1. Live Status KPI Strip (Responsive 4 -> 2 -> 2)
        var kpiGrid = MakeResponsiveUniformGrid(4, 2, 2);
        kpiGrid.Margin = new Thickness(0, 0, 0, 12);
        kpiGrid.Children.Add(MakeMiniKpi("Windows Defender", d.RealTimeProtectionEnabled ? "Ativado" : "Desativado", d.IsTamperProtected ? "Tamper Protection ligada" : "Controle direto liberado", !d.RealTimeProtectionEnabled));
        kpiGrid.Children.Add(MakeMiniKpi("Windows Update", wu.ServiceDisabled ? "Desativado" : (wu.AutoUpdateBlockedPolicy ? "Manual" : "Ativo"), wu.ServiceRunning ? "Serviço em execução" : "Serviço parado", wu.ServiceDisabled));
        kpiGrid.Children.Add(MakeMiniKpi("Drivers via Update", wu.DriverUpdatesBlocked ? "Bloqueados" : "Automáticos", wu.DriverUpdatesBlocked ? "Protege AMD/NVIDIA" : "Pode sobrescrever GPU", wu.DriverUpdatesBlocked));
        kpiGrid.Children.Add(MakeMiniKpi("Exclusões de Jogos", d.ExclusionPaths.Count.ToString(), "Pastas ignoradas no scan", d.ExclusionPaths.Count > 0));
        _body.Children.Add(kpiGrid);

        // 2. Microsoft Defender Control Card (Always shows explicit Disable / Enable button!)
        var rtSp = new StackPanel();
        var rtHead = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 6) };
        rtHead.Children.Add(VectorIcons.Create("shield", _pal.Accent, 18));
        rtHead.Children.Add(new TextBlock
        {
            Text = "Controle do Windows Defender (Proteção em Tempo Real)",
            Foreground = _pal.TextPrimary,
            FontSize = 14.5,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(8, 0, 10, 0),
            TextWrapping = TextWrapping.Wrap
        });
        rtHead.Children.Add(MakeBadge(d.RealTimeProtectionEnabled ? "ATIVO" : "DESATIVADO", accentStyle: !d.RealTimeProtectionEnabled));
        rtSp.Children.Add(rtHead);

        rtSp.Children.Add(new TextBlock
        {
            Text = d.StatusSummary + (d.IsTamperProtected
                ? "\nNota: no Windows 11, se a 'Proteção contra Adulteração' (Tamper Protection) estiver ligada, basta desmarcá-la 1 vez na Segurança do Windows para o botão abaixo desligar o Defender direto pelo Ignite Pro."
                : "\nPronto para alternar diretamente em 1 clique — 100% reversível aqui ou no Histórico."),
            Foreground = _pal.TextMuted,
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10)
        });

        var defBtns = new WrapPanel { Orientation = Orientation.Horizontal };
        bool defOn = d.RealTimeProtectionEnabled;
        var defToggleBtn = defOn
            ? MakeSecondaryButton("Desativar Windows Defender", () =>
            {
                if (d.IsTamperProtected)
                {
                    if (AskConfirm(
                        "A 'Proteção contra Adulteração' (Tamper Protection) do Windows 11 está LIGADA.\n\n" +
                        "Por segurança do próprio Windows (sem bypass invasivo), nenhum aplicativo consegue desligar o Defender enquanto o Tamper estiver ligado.\n\n" +
                        "Passo rápido (10 segundos):\n" +
                        "1. Clique em 'Abrir Segurança do Windows' abaixo;\n" +
                        "2. Desative 'Proteção contra Adulteração' (ou desligue 'Proteção em Tempo Real' direto lá);\n" +
                        "3. Volte aqui e clique em 'Atualizar Status' para liberar o botão direto no Ignite Pro.",
                        "Windows Assignments • Tamper Protection", "Abrir Segurança do Windows"))
                    {
                        DefenderEngine.OpenWindowsDefenderThreatSettings();
                    }
                    return;
                }

                if (AskConfirm(
                    "Desativar a Proteção em Tempo Real do Windows Defender?\n\n" +
                    "AVISO: Seu PC ficará sem proteção antivírus em tempo real até você clicar em 'Reativar Windows Defender' ou instalar outro antivírus.\n" +
                    "100% reversível em 1 clique.",
                    "Windows Assignments • Desativar Defender", "Desativar Agora", danger: true))
                {
                    RunSingleTask("Desativar Proteção em Tempo Real (Defender)", () =>
                    {
                        var res = Engine.Change("defender_realtime", "0", "Windows Assignments: Desativar Windows Defender");
                        _cachedDefender = null;
                        return res;
                    });
                }
            }, 36, 12, iconKey: "warning", variant: "danger")
            : MakePrimaryButton("shield", "Reativar Windows Defender", () =>
            {
                RunSingleTask("Reativar Proteção em Tempo Real (Defender)", () =>
                {
                    var res = Engine.Change("defender_realtime", "1", "Windows Assignments: Reativar Windows Defender");
                    _cachedDefender = null;
                    return res;
                });
            }, capsule: true, height: 36, fontSize: 12.5);

        defToggleBtn.Margin = new Thickness(0, 0, 8, 6);
        defBtns.Children.Add(defToggleBtn);

        var openWinSec = MakeSecondaryButton("Abrir Segurança do Windows", () => DefenderEngine.OpenWindowsDefenderThreatSettings(), 36, 11.5, iconKey: "external");
        openWinSec.Margin = new Thickness(0, 0, 8, 6);
        defBtns.Children.Add(openWinSec);

        if (d.IsTamperProtected)
        {
            var recheckBtn = MakeSecondaryButton("Já desativei o Tamper — Recarregar", () => { _cachedDefender = null; BuildShellAndDraw(preserveScroll: true); }, 36, 11.5, iconKey: "refresh");
            recheckBtn.Margin = new Thickness(0, 0, 0, 6);
            defBtns.Children.Add(recheckBtn);
        }
        rtSp.Children.Add(defBtns);

        var rtCard = MakeCard(rtSp, new Thickness(15, 13, 15, 13));
        rtCard.BorderBrush = d.RealTimeProtectionEnabled ? _pal.Border : ThemePalette.B("#F59E0B");
        rtCard.Margin = new Thickness(0, 0, 0, 12);
        _body.Children.Add(rtCard);

        // 3. Windows Update Control Card (Disable / Re-enable + Block Automatic GPU Driver Overwrites!)
        var wuSp = new StackPanel();
        var wuHead = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 6) };
        wuHead.Children.Add(VectorIcons.Create("download", _pal.Accent, 18));
        wuHead.Children.Add(new TextBlock
        {
            Text = "Controle do Windows Update & Drivers Automáticos",
            Foreground = _pal.TextPrimary,
            FontSize = 14.5,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(8, 0, 10, 0),
            TextWrapping = TextWrapping.Wrap
        });
        wuHead.Children.Add(MakeBadge(wu.StatusLabel, accentStyle: wu.ServiceDisabled || wu.AutoUpdateBlockedPolicy));
        wuSp.Children.Add(wuHead);

        wuSp.Children.Add(new TextBlock
        {
            Text = "Impede o Windows Update de baixar atualizações pesadas durante partidas/lives ou sobrescrever seus drivers AMD/NVIDIA automaticamente. 100% reversível em 1 clique.",
            Foreground = _pal.TextMuted,
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10)
        });

        var wuBtns = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        bool wuDisabled = wu.ServiceDisabled;
        var wuToggleBtn = !wuDisabled
            ? MakeSecondaryButton("Desativar Windows Update", () =>
            {
                if (AskConfirm(
                    "Desativar o Windows Update (Política NoAutoUpdate=1 + parar e desativar serviço wuauserv)?\n\n" +
                    "• Impede downloads e reinícios automáticos em segundo plano durante jogos e lives.\n" +
                    "• Aviso: enquanto estiver desativado, a Microsoft Store e o buscador de drivers WHQL ficam pausados.\n" +
                    "• Você pode clicar em 'Reativar Windows Update' aqui quando quiser atualizar o PC.",
                    "Windows Assignments • Desativar Windows Update", "Desativar Windows Update", danger: true))
                {
                    RunSingleTask("Desativar Windows Update", () =>
                    {
                        Engine.Elevate("win_update", "disable_full");
                        _cachedDefender = null;
                        return new StepOutcome { Status = StepStatus.Applied, Message = "Windows Update desativado (política + serviço wuauserv)." };
                    });
                }
            }, 36, 12, iconKey: "stop", variant: "danger")
            : MakePrimaryButton("refresh", "Reativar Windows Update", () =>
            {
                RunSingleTask("Reativar Windows Update", () =>
                {
                    Engine.Elevate("win_update", "enable_restore");
                    _cachedDefender = null;
                    return new StepOutcome { Status = StepStatus.Applied, Message = "Windows Update restaurado para modo Manual!" };
                });
            }, capsule: true, height: 36, fontSize: 12.5);
        wuToggleBtn.Margin = new Thickness(0, 0, 8, 6);
        wuBtns.Children.Add(wuToggleBtn);

        var openWuBtn = MakeSecondaryButton("Abrir Windows Update do Sistema", () => DefenderEngine.OpenWindowsUpdateSettings(), 36, 11.5, iconKey: "external");
        openWuBtn.Margin = new Thickness(0, 0, 0, 6);
        wuBtns.Children.Add(openWuBtn);
        wuSp.Children.Add(wuBtns);

        wuSp.Children.Add(new Border { Height = 1, Background = _pal.Divider, Margin = new Thickness(0, 0, 0, 4) });
        wuSp.Children.Add(MakeSettingRow("gpu", "Bloquear Sobrescrita Automática de Drivers GPU",
            "Define ExcludeWUDriversInQualityUpdate = 1. Impede o Windows Update de instalar drivers antigos por cima do seu AMD Adrenalin / NVIDIA.",
            Gauges.CreateToggleSwitch(_pal, wu.DriverUpdatesBlocked, on =>
            {
                RunSingleTask(on ? "Bloquear Drivers via Windows Update" : "Permitir Drivers via Windows Update", () =>
                {
                    Engine.Elevate("win_update", on ? "block_drivers_on" : "block_drivers_off");
                    _cachedDefender = null;
                    return new StepOutcome { Status = StepStatus.Applied, Message = on ? "Sobrescrita automática de drivers bloqueada." : "Drivers via Windows Update liberados." };
                });
            }, "Bloquear Drivers Windows Update"), titleWidth: 235));

        var wuCard = MakeCard(wuSp, new Thickness(15, 13, 15, 11));
        wuCard.BorderBrush = wuDisabled ? ThemePalette.B("#F59E0B") : _pal.Border;
        wuCard.Margin = new Thickness(0, 0, 0, 12);
        _body.Children.Add(wuCard);

        // 4. Recommended Game Folder Exclusions Card
        var exSp = new StackPanel();
        var exHead = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        exHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        exHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var exTitle = new StackPanel();
        exTitle.Children.Add(new TextBlock { Text = "Exclusões Inteligentes de Pastas de Jogos (Anti-Stutter Seguro)", Foreground = _pal.TextPrimary, FontSize = 14, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap });
        exTitle.Children.Add(new TextBlock { Text = "Impede o MsMpEng.exe de escanear mapas e assets do Valorant/Steam durante partidas sem desligar sua proteção geral.", Foreground = _pal.TextMuted, FontSize = 11.5, TextWrapping = TextWrapping.Wrap });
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
                        NotifyWarning("Por segurança, não é permitido excluir a raiz do disco ou a pasta Windows.", "Ignite Pro • Windows Assignments");
                        return;
                    }
                    RunSingleTask("Exclusão Defender: " + path, () =>
                    {
                        var res = Engine.Change("defender_excl:" + path, "1", "Windows Assignments Exclusão • " + path);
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
                        var res = Engine.Change("defender_excl:" + folder, on ? "1" : "0", "Windows Assignments Exclusão • " + folder);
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
