using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

public class RepairActionSpec
{
    public string Id { get; set; }
    public string Category { get; set; } // "Sistema" | "Rede & Disco"
    public string Title { get; set; }
    public string CommandPreview { get; set; }
    public string Description { get; set; }
    public string Badge { get; set; }
    public bool RequiresAdmin { get; set; }
    public bool MayNeedReboot { get; set; }
    public string ExeRelativeToSystem32 { get; set; }
    public string Arguments { get; set; }
    public bool IsFullCombo { get; set; }
    public bool LaunchDirectGui { get; set; }
}

public static class WindowsRepairCatalog
{
    public static readonly RepairActionSpec[] Actions =
    {
        new RepairActionSpec
        {
            Id = "dism_check",
            Category = "Sistema",
            Title = "DISM — Verificação Rápida",
            CommandPreview = "DISM /Online /Cleanup-Image /CheckHealth",
            Description = "Consulta instantaneamente se o Windows já sinalizou alguma corrupção na imagem do sistema (somente leitura).",
            Badge = "Rápido • Leitura",
            RequiresAdmin = true,
            ExeRelativeToSystem32 = "dism.exe",
            Arguments = "/Online /Cleanup-Image /CheckHealth"
        },
        new RepairActionSpec
        {
            Id = "dism_scan",
            Category = "Sistema",
            Title = "DISM — Varredura Profunda",
            CommandPreview = "DISM /Online /Cleanup-Image /ScanHealth",
            Description = "Analisa toda a Component Store (WinSxS) em busca de corrupção silenciosa sem alterar arquivos.",
            Badge = "Diagnóstico",
            RequiresAdmin = true,
            ExeRelativeToSystem32 = "dism.exe",
            Arguments = "/Online /Cleanup-Image /ScanHealth"
        },
        new RepairActionSpec
        {
            Id = "dism_restore",
            Category = "Sistema",
            Title = "DISM — Reparar Imagem do Windows",
            CommandPreview = "DISM /Online /Cleanup-Image /RestoreHealth",
            Description = "Repara componentes corrompidos da imagem do Windows usando o Windows Update oficial.",
            Badge = "Reparo Oficial",
            RequiresAdmin = true,
            ExeRelativeToSystem32 = "dism.exe",
            Arguments = "/Online /Cleanup-Image /RestoreHealth"
        },
        new RepairActionSpec
        {
            Id = "sfc_scannow",
            Category = "Sistema",
            Title = "SFC — Reparar Arquivos Protegidos",
            CommandPreview = "sfc /scannow",
            Description = "Verifica todas as DLLs e arquivos protegidos do Windows e substitui automaticamente arquivos corrompidos.",
            Badge = "Reparo Oficial",
            RequiresAdmin = true,
            MayNeedReboot = true,
            ExeRelativeToSystem32 = "sfc.exe",
            Arguments = "/scannow"
        },
        new RepairActionSpec
        {
            Id = "dism_cleanup",
            Category = "Sistema",
            Title = "DISM — Limpeza Segura WinSxS",
            CommandPreview = "DISM /Online /Cleanup-Image /StartComponentCleanup",
            Description = "Remove versões antigas substituídas de atualizações do Windows para liberar espaço com segurança.",
            Badge = "Espaço",
            RequiresAdmin = true,
            ExeRelativeToSystem32 = "dism.exe",
            Arguments = "/Online /Cleanup-Image /StartComponentCleanup"
        },
        new RepairActionSpec
        {
            Id = "dns_flush",
            Category = "Rede & Disco",
            Title = "Limpar Cache DNS",
            CommandPreview = "ipconfig /flushdns",
            Description = "Limpa entradas antigas do resolvedor DNS do Windows para corrigir sites que não abrem ou rotas presas.",
            Badge = "Instantâneo",
            RequiresAdmin = false,
            ExeRelativeToSystem32 = "ipconfig.exe",
            Arguments = "/flushdns"
        },
        new RepairActionSpec
        {
            Id = "net_reset",
            Category = "Rede & Disco",
            Title = "Redefinir Pilha de Rede (Winsock + IP)",
            CommandPreview = "netsh winsock reset && netsh int ip reset",
            Description = "Restaura o catálogo Winsock e a pilha TCP/IP para padrões de fábrica. Ideal para quedas ou erros de socket.",
            Badge = "Rede • Reiniciar",
            RequiresAdmin = true,
            MayNeedReboot = true,
            ExeRelativeToSystem32 = "netsh.exe",
            Arguments = "winsock reset"
        },
        new RepairActionSpec
        {
            Id = "chkdsk_scan",
            Category = "Rede & Disco",
            Title = "Verificar Disco Online (NTFS)",
            CommandPreview = "chkdsk C: /scan",
            Description = "Executa varredura online de integridade do sistema de arquivos NTFS na unidade C: sem reiniciar agora.",
            Badge = "Disco Online",
            RequiresAdmin = true,
            ExeRelativeToSystem32 = "chkdsk.exe",
            Arguments = "C: /scan"
        },
        new RepairActionSpec
        {
            Id = "wsreset",
            Category = "Rede & Disco",
            Title = "Reparar Cache da Microsoft Store",
            CommandPreview = "wsreset.exe",
            Description = "Limpa o cache interno da Microsoft Store quando downloads ficam travados (não apaga apps instalados).",
            Badge = "Loja",
            RequiresAdmin = false,
            LaunchDirectGui = true,
            ExeRelativeToSystem32 = "wsreset.exe",
            Arguments = ""
        },
        new RepairActionSpec
        {
            Id = "mdsched",
            Category = "Rede & Disco",
            Title = "Diagnóstico de Memória RAM",
            CommandPreview = "mdsched.exe",
            Description = "Abre a ferramenta oficial do Windows para testar erros físicos nos módulos de memória RAM.",
            Badge = "Hardware",
            RequiresAdmin = false,
            LaunchDirectGui = true,
            ExeRelativeToSystem32 = "mdsched.exe",
            Arguments = ""
        }
    };

    // Security validation: every catalog binary must be a plain filename inside System32 (CWE-427 safe!)
    public static bool IsSafeSystem32Binary(string exeName)
    {
        if (string.IsNullOrWhiteSpace(exeName)) return false;
        if (exeName.Contains("\\") || exeName.Contains("/") || exeName.Contains("..")) return false;
        return exeName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
    }

    public static string ResolveSystem32Path(string exeName)
    {
        if (!IsSafeSystem32Binary(exeName)) throw new InvalidOperationException("Binário de sistema inválido.");
        return Path.Combine(Environment.SystemDirectory, exeName);
    }
}

public partial class MainWindow
{
    // =========================================================================
    // 13. REPARO DO WINDOWS — SFC, DISM, REDE, DISCO E LOGS OFICIAIS
    // =========================================================================
    private readonly List<string> _repairSessionLog = new List<string>();

    private void BuildWindowsRepairPage()
    {
        _body.Children.Add(MakePageHeader(
            "Ignite Pro / Controle / Reparo do Windows",
            "Reparo & Integridade do Windows",
            "Ferramentas oficiais do Windows (DISM, SFC, Rede, Disco e Loja) executadas direto do System32 com progresso ao vivo.",
            MakePrimaryButton("shield", "Reparo Completo (DISM + SFC)", RunFullWindowsRepairSequence, capsule: _theme == AppTheme.Gamer, height: 38, fontSize: 13)));

        // Hero Banner: Recommended Microsoft Official Repair Order
        var heroGrid = new Grid();
        heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var hLeft = new StackPanel();
        var hTitle = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        hTitle.Children.Add(VectorIcons.Create("wrench", _pal.Accent, 18));
        hTitle.Children.Add(new TextBlock
        {
            Text = "Sequência Oficial Recomendada pela Microsoft",
            Foreground = _pal.TextPrimary,
            FontSize = 14.5,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(8, 0, 10, 0)
        });
        hTitle.Children.Add(MakeBadge("System32 Oficial", accentStyle: true));
        hLeft.Children.Add(hTitle);
        hLeft.Children.Add(new TextBlock
        {
            Text = "Para corrigir travamentos, telas azuis (BSOD), DLLs ausentes ou falhas no Windows Update, execute primeiro DISM /RestoreHealth e em seguida sfc /scannow. O console oficial abre elevado (UAC) para exibir o progresso real em porcentagem.",
            Foreground = _pal.TextMuted,
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 14, 0)
        });
        heroGrid.Children.Add(hLeft);

        var hRight = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        hRight.Children.Add(MakeSecondaryButton("Log CBS (SFC)", () => OpenSystemLogFile(@"Logs\CBS\CBS.log"), 30, 11.5, iconKey: "doc", variant: "accent"));
        var dismLogBtn = MakeSecondaryButton("Log DISM", () => OpenSystemLogFile(@"Logs\DISM\dism.log"), 30, 11.5, iconKey: "doc", variant: "accent");
        dismLogBtn.Margin = new Thickness(6, 0, 0, 0);
        hRight.Children.Add(dismLogBtn);
        Grid.SetColumn(hRight, 1);
        heroGrid.Children.Add(hRight);

        var heroCard = MakeCard(heroGrid, new Thickness(15, 12, 15, 12));
        heroCard.BorderBrush = _pal.Accent;
        heroCard.Margin = new Thickness(0, 0, 0, 12);
        _body.Children.Add(heroCard);

        // 2-Column Structured Repair Grid: Left = Integridade do Sistema (DISM & SFC) | Right = Rede, Disco & Componentes
        var twoCol = new Grid();
        twoCol.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        twoCol.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var leftCol = BuildRepairCategoryCard(
            "Integridade do Sistema (DISM & SFC)",
            "Repara a imagem do Windows e arquivos protegidos sem perder seus dados pessoais.",
            "Sistema");
        leftCol.Margin = new Thickness(0, 0, 8, 0);
        Grid.SetColumn(leftCol, 0);
        twoCol.Children.Add(leftCol);

        var rightCol = BuildRepairCategoryCard(
            "Rede, Disco & Componentes",
            "Restaura DNS, pilha TCP/IP/Winsock, verifica NTFS online e repara Loja/RAM.",
            "Rede & Disco");
        rightCol.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(rightCol, 1);
        twoCol.Children.Add(rightCol);

        _body.Children.Add(twoCol);

        // Recent Session Log strip (if any repair was launched)
        if (_repairSessionLog.Count > 0)
        {
            var logSp = new StackPanel();
            logSp.Children.Add(new TextBlock
            {
                Text = "Atividades de Reparo nesta Sessão",
                Foreground = _pal.TextPrimary,
                FontSize = 12.5,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 0, 0, 4)
            });
            foreach (var line in _repairSessionLog)
            {
                logSp.Children.Add(new TextBlock
                {
                    Text = line,
                    Foreground = _pal.TextSecondary,
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 11,
                    Margin = new Thickness(0, 1, 0, 1)
                });
            }
            var logCard = MakeCard(logSp, new Thickness(14, 10, 14, 10));
            logCard.Margin = new Thickness(0, 12, 0, 0);
            _body.Children.Add(logCard);
        }
    }

    private Border BuildRepairCategoryCard(string title, string subtitle, string categoryKey)
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = title, Foreground = _pal.TextPrimary, FontSize = 14, FontWeight = FontWeights.Bold });
        sp.Children.Add(new TextBlock { Text = subtitle, Foreground = _pal.TextMuted, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 8) });

        bool first = true;
        foreach (var spec in WindowsRepairCatalog.Actions)
        {
            if (spec.Category != categoryKey) continue;
            if (!first) sp.Children.Add(new Border { Height = 1, Background = _pal.Divider, Margin = new Thickness(0, 6, 0, 6) });
            first = false;
            var action = spec;

            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var info = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
            var head = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            head.Children.Add(new TextBlock
            {
                Text = action.Title,
                Foreground = _pal.TextPrimary,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 7, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            head.Children.Add(MakeBadge(action.Badge, accentStyle: action.Id == "sfc_scannow" || action.Id == "dism_restore"));
            info.Children.Add(head);

            info.Children.Add(new TextBlock
            {
                Text = action.CommandPreview,
                Foreground = _pal.Accent,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 10.5,
                Margin = new Thickness(0, 2, 0, 2),
                TextWrapping = TextWrapping.Wrap
            });
            info.Children.Add(new TextBlock
            {
                Text = action.Description,
                Foreground = _pal.TextMuted,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 14.5
            });
            row.Children.Add(info);

            string btnIcon = action.Id.StartsWith("dism") || action.Id == "sfc_scannow" ? "wrench"
                           : action.Id == "dns_flush" || action.Id == "net_reset" ? "network"
                           : action.Id == "chkdsk_scan" ? "disk"
                           : action.LaunchDirectGui ? "external" : "play";
            var runBtn = MakeSecondaryButton(action.RequiresAdmin ? "Executar (UAC)" : "Executar", () => RunRepairAction(action), 29, 11, iconKey: btnIcon, variant: action.Id == "sfc_scannow" || action.Id == "dism_restore" ? "accent" : "default");
            runBtn.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(runBtn, 1);
            row.Children.Add(runBtn);

            sp.Children.Add(row);
        }

        return MakeCard(sp, new Thickness(14, 12, 14, 12));
    }

    private void RunFullWindowsRepairSequence()
    {
        if (!AskConfirm(
            "Iniciar o Reparo Completo do Windows?\n\n" +
            "Etapa 1: DISM /Online /Cleanup-Image /RestoreHealth\n" +
            "Etapa 2: sfc /scannow\n\n" +
            "• Nenhum arquivo pessoal ou programa será apagado.\n" +
            "• O processo pode levar de 3 a 15 minutos e exibirá o progresso ao vivo no console oficial elevado (UAC).\n" +
            "• Continuar?")) return;

        string dismExe = WindowsRepairCatalog.ResolveSystem32Path("dism.exe");
        string sfcExe = WindowsRepairCatalog.ResolveSystem32Path("sfc.exe");
        string cmdLine =
            $"title Ignite Pro — Reparo Completo do Windows (DISM + SFC) && " +
            $"echo ============================================================ && " +
            $"echo [ETAPA 1/2] Reparando Imagem do Windows (DISM /RestoreHealth)... && " +
            $"echo ============================================================ && " +
            $"\"{dismExe}\" /Online /Cleanup-Image /RestoreHealth && " +
            $"echo. && echo ============================================================ && " +
            $"echo [ETAPA 2/2] Verificando e Reparando Arquivos do Sistema (sfc /scannow)... && " +
            $"echo ============================================================ && " +
            $"\"{sfcExe}\" /scannow && " +
            $"echo. && echo [CONCLUIDO] Reparo oficial finalizado. Voce ja pode fechar esta janela.";

        LaunchRepairConsole(cmdLine, requiresAdmin: true, logLabel: "Reparo Completo (DISM /RestoreHealth + sfc /scannow)");
    }

    private void RunRepairAction(RepairActionSpec action)
    {
        string rebootNote = action.MayNeedReboot ? "\n• Pode ser necessário reiniciar o PC após concluir para aplicar 100%." : "";
        if (!AskConfirm($"Executar ferramenta oficial do Windows?\n\n{action.Title}\nComando: {action.CommandPreview}{rebootNote}\n\nNenhum arquivo pessoal será apagado. Continuar?"))
            return;

        string fullExe = WindowsRepairCatalog.ResolveSystem32Path(action.ExeRelativeToSystem32);

        if (action.LaunchDirectGui)
        {
            try
            {
                Process.Start(new ProcessStartInfo(fullExe, action.Arguments) { UseShellExecute = true });
                RecordRepairLog($"{action.Title} ({action.CommandPreview}) — iniciado.");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Não foi possível iniciar " + action.CommandPreview + ":\n" + ex.Message, "Ignite Pro • Reparo do Windows", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            return;
        }

        string cmdLine;
        if (action.Id == "net_reset")
        {
            cmdLine =
                $"title Ignite Pro — Redefinicao de Rede (Winsock + TCP/IP) && " +
                $"echo [1/2] Executando netsh winsock reset... && \"{fullExe}\" winsock reset && " +
                $"echo. && echo [2/2] Executando netsh int ip reset... && \"{fullExe}\" int ip reset && " +
                $"echo. && echo [CONCLUIDO] Reinicie o computador para concluir a redefinicao da pilha de rede.";
        }
        else
        {
            cmdLine =
                $"title Ignite Pro — {action.Title} && " +
                $"echo Executando: {action.CommandPreview} && echo ============================================================ && " +
                $"\"{fullExe}\" {action.Arguments} && " +
                $"echo. && echo [CONCLUIDO] Operacao finalizada. Revise o resultado acima antes de fechar.";
        }

        LaunchRepairConsole(cmdLine, action.RequiresAdmin, $"{action.Title} ({action.CommandPreview})");
    }

    private void LaunchRepairConsole(string cmdChain, bool requiresAdmin, string logLabel)
    {
        try
        {
            string cmdExe = WindowsRepairCatalog.ResolveSystem32Path("cmd.exe");
            var psi = new ProcessStartInfo
            {
                FileName = cmdExe,
                Arguments = $"/k \"{cmdChain}\"",
                UseShellExecute = true
            };
            if (requiresAdmin) psi.Verb = "runas";
            Process.Start(psi);
            RecordRepairLog(logLabel + (requiresAdmin ? " — iniciado elevado (UAC)." : " — iniciado."));
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            RecordRepairLog(logLabel + " — cancelado no UAC pelo usuário.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Não foi possível executar o comando de reparo:\n" + ex.Message, "Ignite Pro • Reparo do Windows", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void RecordRepairLog(string text)
    {
        _repairSessionLog.Insert(0, $"[{DateTime.Now:HH:mm:ss}] {text}");
        if (_repairSessionLog.Count > 6) _repairSessionLog.RemoveAt(_repairSessionLog.Count - 1);
        BuildShellAndDraw();
    }

    private void OpenSystemLogFile(string relativeUnderWindows)
    {
        try
        {
            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string full = Path.Combine(winDir, relativeUnderWindows);
            if (!File.Exists(full))
            {
                Notify($"O log '{relativeUnderWindows}' ainda não foi gerado pelo Windows neste PC.");
                return;
            }
            Process.Start(new ProcessStartInfo("notepad.exe", $"\"{full}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Notify("Não foi possível abrir o log do sistema: " + ex.Message);
        }
    }
}
