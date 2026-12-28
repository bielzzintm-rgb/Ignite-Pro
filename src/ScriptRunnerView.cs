using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

public partial class MainWindow
{
    // =========================================================================
    // 12. EXECUTOR DE SCRIPTS (.PS1 / .BAT) — AMBIENTE LIMPO SEM PRÉ-SELEÇÃO
    // =========================================================================
    private bool _scriptIsPowerShell = true; // true = .ps1 | false = .bat
    private bool _scriptRunAsAdmin;
    private bool _scriptRunning;
    private string _scriptCode = ""; // Sempre inicia 100% vazio (nenhum script pré-selecionado)
    private string _scriptLoadedFile = "";
    private string _scriptOutput = "";
    private string _scriptStatusText = "Pronto";
    private Process _activeScriptProc;
    private TextBox _scriptEditorBox;
    private TextBox _scriptConsoleBox;
    private TextBlock _scriptStatusPill;
    private TextBlock _scriptStatsText;

    private void BuildScriptRunnerPage()
    {
        var headerAction = _scriptRunning
            ? MakeSecondaryButton("Parar Execução", StopRunningScript, 36, 12.5, iconKey: "stop", variant: "danger")
            : MakePrimaryButton("play", "Executar (Run)", () => _ = ExecuteCurrentScriptAsync(), capsule: _theme == AppTheme.Gamer, height: 38, fontSize: 13);

        _body.Children.Add(MakePageHeader(
            "Ignite Pro / Controle / Executor de Scripts",
            "Executor de Scripts (.ps1 / .bat)",
            "Ambiente limpo para escrever, colar ou importar seus próprios scripts PowerShell (.ps1) ou Batch (.bat) e acompanhar a saída ao vivo.",
            headerAction));

        // Toolbar: Mode Toggle (.ps1 / .bat) + Insert File + Save + Clear + UAC Toggle
        var toolbar = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var leftTools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        var psBtn = _scriptIsPowerShell
            ? MakePrimaryButton("terminal", "PowerShell (.ps1)", () => { }, capsule: true, height: 30, fontSize: 11.5)
            : MakeSecondaryButton("PowerShell (.ps1)", () => { SyncEditorCode(); _scriptIsPowerShell = true; BuildShellAndDraw(); }, 30, 11.5);
        leftTools.Children.Add(psBtn);

        var batBtn = !_scriptIsPowerShell
            ? MakePrimaryButton("terminal", "Batch (.bat)", () => { }, capsule: true, height: 30, fontSize: 11.5)
            : MakeSecondaryButton("Batch (.bat)", () => { SyncEditorCode(); _scriptIsPowerShell = false; BuildShellAndDraw(); }, 30, 11.5);
        batBtn.Margin = new Thickness(6, 0, 12, 0);
        leftTools.Children.Add(batBtn);

        var insertBtn = MakeSecondaryButton("Inserir Arquivo (.ps1 / .bat)", InsertScriptFromFile, 30, 11.5, iconKey: "folder", variant: "accent");
        leftTools.Children.Add(insertBtn);

        var saveBtn = MakeSecondaryButton("Salvar", SaveScriptToFile, 30, 11.5, iconKey: "save", variant: "success");
        saveBtn.Margin = new Thickness(6, 0, 0, 0);
        leftTools.Children.Add(saveBtn);

        var clearBtn = MakeSecondaryButton("Limpar", () =>
        {
            if (_scriptRunning) { Notify("Aguarde ou interrompa o script em execução antes de limpar."); return; }
            _scriptCode = "";
            _scriptLoadedFile = "";
            _scriptOutput = "";
            _scriptStatusText = "Pronto";
            BuildShellAndDraw();
        }, 30, 11.5, iconKey: "trash", variant: "danger");
        clearBtn.Margin = new Thickness(6, 0, 0, 0);
        leftTools.Children.Add(clearBtn);

        toolbar.Children.Add(leftTools);

        var rightTools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var adminChk = new CheckBox
        {
            Content = "Executar como Admin (UAC)",
            IsChecked = _scriptRunAsAdmin,
            Foreground = _pal.TextSecondary,
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = "Desmarcado: executa como usuário padrão com saída ao vivo no console ao lado.\nMarcado: abre janela elevada (UAC) do PowerShell ou CMD."
        };
        adminChk.Checked += (s, e) => _scriptRunAsAdmin = true;
        adminChk.Unchecked += (s, e) => _scriptRunAsAdmin = false;
        rightTools.Children.Add(adminChk);

        if (_scriptRunning)
        {
            var stopBtn = MakeSecondaryButton("Parar", StopRunningScript, 28, 11.5);
            stopBtn.Margin = new Thickness(10, 0, 0, 0);
            rightTools.Children.Add(stopBtn);
        }

        Grid.SetColumn(rightTools, 1);
        toolbar.Children.Add(rightTools);
        _body.Children.Add(toolbar);

        // 2-Pane Split IDE Layout: Left 54% Script Editor | Right 46% Live Output Console
        var split = new Grid();
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(54, GridUnitType.Star) });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46, GridUnitType.Star) });

        // --- LEFT PANE: CLEAN BLANK SCRIPT EDITOR ---
        var editorSp = new StackPanel();
        var edHead = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        edHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        edHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var edTitleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        edTitleRow.Children.Add(VectorIcons.Create("terminal", _pal.Accent, 15));
        edTitleRow.Children.Add(new TextBlock
        {
            Text = _scriptIsPowerShell ? "Editor PowerShell (.ps1)" : "Editor Batch (.bat / .cmd)",
            Foreground = _pal.TextPrimary,
            FontSize = 13,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(7, 0, 8, 0)
        });
        if (!string.IsNullOrEmpty(_scriptLoadedFile))
            edTitleRow.Children.Add(MakeBadge(Path.GetFileName(_scriptLoadedFile), accentStyle: true));
        edHead.Children.Add(edTitleRow);

        _scriptStatsText = new TextBlock
        {
            Text = FormatEditorStats(_scriptCode),
            Foreground = _pal.TextMuted,
            FontSize = 10.5,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(_scriptStatsText, 1);
        edHead.Children.Add(_scriptStatsText);
        editorSp.Children.Add(edHead);

        var editorHost = new Grid { Height = 360 };
        _scriptEditorBox = new TextBox
        {
            Text = _scriptCode,
            AcceptsReturn = true,
            AcceptsTab = true,
            TextWrapping = TextWrapping.NoWrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 12.5,
            Background = _pal.SubSurfaceBg,
            Foreground = _pal.TextPrimary,
            CaretBrush = _pal.Accent,
            BorderBrush = _pal.Border,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 8, 10, 8)
        };
        var placeholder = new TextBlock
        {
            Text = _scriptIsPowerShell
                ? "Escreva ou cole seu script PowerShell (.ps1) aqui...\nOu clique em \"Inserir Arquivo (.ps1 / .bat)\" acima para carregar do PC."
                : "Escreva ou cole seu script Batch (.bat) aqui...\nOu clique em \"Inserir Arquivo (.ps1 / .bat)\" acima para carregar do PC.",
            Foreground = _pal.TextMuted,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 12,
            Margin = new Thickness(13, 10, 13, 10),
            IsHitTestVisible = false,
            TextWrapping = TextWrapping.Wrap,
            Visibility = string.IsNullOrEmpty(_scriptCode) ? Visibility.Visible : Visibility.Collapsed
        };
        _scriptEditorBox.TextChanged += (s, e) =>
        {
            _scriptCode = _scriptEditorBox.Text;
            placeholder.Visibility = string.IsNullOrEmpty(_scriptCode) ? Visibility.Visible : Visibility.Collapsed;
            if (_scriptStatsText != null) _scriptStatsText.Text = FormatEditorStats(_scriptCode);
        };
        editorHost.Children.Add(_scriptEditorBox);
        editorHost.Children.Add(placeholder);
        editorSp.Children.Add(editorHost);

        // Quick action bar below editor
        var edFoot = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        edFoot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        edFoot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        edFoot.Children.Add(new TextBlock
        {
            Text = "Nenhum script pré-carregado. Execução ocorre somente ao clicar em Executar (Run).",
            Foreground = _pal.TextMuted,
            FontSize = 10.5,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        });
        var runSmall = _scriptRunning
            ? MakeSecondaryButton("Parar", StopRunningScript, 28, 11.5, iconKey: "stop", variant: "danger")
            : MakePrimaryButton("play", "Run", () => _ = ExecuteCurrentScriptAsync(), capsule: true, height: 28, fontSize: 11.5);
        Grid.SetColumn(runSmall, 1);
        edFoot.Children.Add(runSmall);
        editorSp.Children.Add(edFoot);

        var leftCard = MakeCard(editorSp, new Thickness(14, 12, 14, 12));
        leftCard.Margin = new Thickness(0, 0, 10, 0);
        Grid.SetColumn(leftCard, 0);
        split.Children.Add(leftCard);

        // --- RIGHT PANE: LIVE CONSOLE OUTPUT ---
        var consoleSp = new StackPanel();
        var conHead = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        conHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        conHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var conTitleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        conTitleRow.Children.Add(new TextBlock
        {
            Text = "Saída do Console",
            Foreground = _pal.TextPrimary,
            FontSize = 13,
            FontWeight = FontWeights.Bold,
            VerticalAlignment = VerticalAlignment.Center
        });
        _scriptStatusPill = new TextBlock
        {
            Text = _scriptStatusText,
            Foreground = _scriptRunning ? _pal.Accent : _pal.StatusPillFg,
            FontSize = 10.5,
            FontWeight = FontWeights.SemiBold
        };
        var pillWrap = new Border
        {
            Background = _pal.StatusPillBg,
            BorderBrush = _pal.StatusPillBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(8, 2, 8, 2),
            Margin = new Thickness(8, 0, 0, 0),
            Child = _scriptStatusPill
        };
        conTitleRow.Children.Add(pillWrap);
        conHead.Children.Add(conTitleRow);

        var conActs = new StackPanel { Orientation = Orientation.Horizontal };
        conActs.Children.Add(MakeSecondaryButton("Copiar", () =>
        {
            if (!string.IsNullOrEmpty(_scriptOutput))
            {
                try { Clipboard.SetText(_scriptOutput); } catch { }
            }
        }, 25, 10.5, iconKey: "copy"));
        var clrOut = MakeSecondaryButton("Limpar Saída", () =>
        {
            _scriptOutput = "";
            if (_scriptConsoleBox != null) _scriptConsoleBox.Text = "";
        }, 25, 10.5, iconKey: "trash");
        clrOut.Margin = new Thickness(5, 0, 0, 0);
        conActs.Children.Add(clrOut);
        Grid.SetColumn(conActs, 1);
        conHead.Children.Add(conActs);
        consoleSp.Children.Add(conHead);

        _scriptConsoleBox = new TextBox
        {
            Text = string.IsNullOrEmpty(_scriptOutput)
                ? "Aguardando execução...\nA saída (stdout e stderr) do seu script aparecerá aqui em tempo real."
                : _scriptOutput,
            Height = 360,
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 11.5,
            Background = _theme == AppTheme.Light ? ThemePalette.B("#0F172A") : ThemePalette.B("#090C14"),
            Foreground = string.IsNullOrEmpty(_scriptOutput) ? ThemePalette.B("#64748B") : ThemePalette.B("#E2E8F0"),
            BorderBrush = _pal.Border,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 8, 10, 8)
        };
        consoleSp.Children.Add(_scriptConsoleBox);

        consoleSp.Children.Add(new TextBlock
        {
            Text = "Modo Admin (UAC) abre uma janela elevada separada para exibir o resultado completo.",
            Foreground = _pal.TextMuted,
            FontSize = 10.5,
            Margin = new Thickness(0, 8, 0, 0),
            TextWrapping = TextWrapping.Wrap
        });

        var rightCard = MakeCard(consoleSp, new Thickness(14, 12, 14, 12));
        Grid.SetColumn(rightCard, 1);
        split.Children.Add(rightCard);

        _body.Children.Add(split);
    }

    private void SyncEditorCode()
    {
        if (_scriptEditorBox != null) _scriptCode = _scriptEditorBox.Text;
    }

    private static string FormatEditorStats(string text)
    {
        if (string.IsNullOrEmpty(text)) return "0 linhas • 0 caracteres";
        int lines = text.Split('\n').Length;
        return $"{lines} linha(s) • {text.Length} caracteres";
    }

    private void InsertScriptFromFile()
    {
        var dlg = new OpenFileDialog
        {
            Title = "Inserir Script (.ps1 ou .bat)",
            Filter = "Scripts PowerShell / Batch (*.ps1;*.bat;*.cmd)|*.ps1;*.bat;*.cmd|PowerShell (*.ps1)|*.ps1|Batch (*.bat;*.cmd)|*.bat;*.cmd|Todos os arquivos (*.*)|*.*",
            CheckFileExists = true
        };
        if (dlg.ShowDialog(this) != true) return;

        try
        {
            using (var sr = new StreamReader(dlg.FileName, Encoding.UTF8, detectEncodingFromByteOrderMarks: true))
            {
                _scriptCode = sr.ReadToEnd();
            }
            _scriptLoadedFile = dlg.FileName;
            string ext = Path.GetExtension(dlg.FileName).ToLowerInvariant();
            if (ext == ".bat" || ext == ".cmd") _scriptIsPowerShell = false;
            else if (ext == ".ps1") _scriptIsPowerShell = true;
            _scriptStatusText = "Arquivo carregado";
            BuildShellAndDraw();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Não foi possível ler o arquivo selecionado:\n" + ex.Message, "Ignite Pro • Executor de Scripts", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void SaveScriptToFile()
    {
        SyncEditorCode();
        if (string.IsNullOrWhiteSpace(_scriptCode)) { Notify("O editor está vazio."); return; }
        var dlg = new SaveFileDialog
        {
            Title = "Salvar Script",
            Filter = _scriptIsPowerShell ? "PowerShell (*.ps1)|*.ps1|Todos os arquivos (*.*)|*.*" : "Batch (*.bat)|*.bat|Todos os arquivos (*.*)|*.*",
            DefaultExt = _scriptIsPowerShell ? ".ps1" : ".bat",
            FileName = string.IsNullOrEmpty(_scriptLoadedFile) ? (_scriptIsPowerShell ? "meu_script.ps1" : "meu_script.bat") : Path.GetFileName(_scriptLoadedFile)
        };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dlg.FileName, _scriptCode, new UTF8Encoding(false));
            _scriptLoadedFile = dlg.FileName;
            Notify("Script salvo em:\n" + dlg.FileName);
            BuildShellAndDraw();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Erro ao salvar arquivo:\n" + ex.Message, "Ignite Pro • Executor de Scripts", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void AppendConsoleLine(string line)
    {
        Dispatcher.Invoke(() =>
        {
            if (string.IsNullOrEmpty(_scriptOutput)) _scriptOutput = line;
            else _scriptOutput += Environment.NewLine + line;

            if (_scriptConsoleBox != null)
            {
                _scriptConsoleBox.Foreground = ThemePalette.B("#E2E8F0");
                _scriptConsoleBox.Text = _scriptOutput;
                _scriptConsoleBox.ScrollToEnd();
            }
        });
    }

    private async Task ExecuteCurrentScriptAsync()
    {
        SyncEditorCode();
        if (_scriptRunning) return;
        if (string.IsNullOrWhiteSpace(_scriptCode))
        {
            Notify("Insira ou digite um script (.ps1 ou .bat) no editor antes de executar.");
            return;
        }

        string tempDir = Path.Combine(Path.GetTempPath(), "IgniteProScripts");
        Directory.CreateDirectory(tempDir);
        string ext = _scriptIsPowerShell ? ".ps1" : ".bat";
        string scriptFile = Path.Combine(tempDir, "run_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ext);

        try
        {
            // PowerShell 5.1 handles UTF-8 with BOM reliably for Portuguese accents; Batch prefers ANSI/OEM or UTF-8 no-BOM
            var enc = _scriptIsPowerShell ? (Encoding)new UTF8Encoding(true) : Encoding.Default;
            File.WriteAllText(scriptFile, _scriptCode, enc);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Falha ao preparar arquivo temporário do script:\n" + ex.Message, "Ignite Pro • Executor de Scripts", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        // CWE-427 Hardening: Always resolve PowerShell/CMD from System32, never relative PATH/CWD!
        string psFullPath = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        string cmdFullPath = Path.Combine(Environment.SystemDirectory, "cmd.exe");

        // Elevated (UAC) path: opens dedicated elevated console so user gets full interactive & visible output
        if (_scriptRunAsAdmin)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = _scriptIsPowerShell ? psFullPath : cmdFullPath,
                    Arguments = _scriptIsPowerShell
                        ? $"-NoProfile -ExecutionPolicy Bypass -NoExit -File \"{scriptFile}\""
                        : $"/k \"{scriptFile}\"",
                    UseShellExecute = true,
                    Verb = "runas"
                };
                Process.Start(psi);
                _scriptOutput = $"[{DateTime.Now:HH:mm:ss}] Script iniciado em janela elevada (UAC) — {(_scriptIsPowerShell ? "PowerShell .ps1" : "Batch .bat")}.\nArquivo temporário: {scriptFile}";
                _scriptStatusText = "Aberto como Admin";
                BuildShellAndDraw();
            }
            catch (System.ComponentModel.Win32Exception)
            {
                _scriptOutput = $"[{DateTime.Now:HH:mm:ss}] Execução elevada cancelada pelo usuário no UAC.";
                _scriptStatusText = "Recusado (UAC)";
                try { File.Delete(scriptFile); } catch { }
                BuildShellAndDraw();
            }
            catch (Exception ex)
            {
                _scriptOutput = $"[{DateTime.Now:HH:mm:ss}] Erro ao iniciar script elevado: {ex.Message}";
                _scriptStatusText = "Erro";
                try { File.Delete(scriptFile); } catch { }
                BuildShellAndDraw();
            }
            return;
        }

        // Standard (asInvoker) live streaming execution inside the integrated console!
        _scriptRunning = true;
        _scriptStatusText = "Executando…";
        _scriptOutput = $"[{DateTime.Now:HH:mm:ss}] Executando {(_scriptIsPowerShell ? "PowerShell (.ps1)" : "Batch (.bat)")}...";
        BuildShellAndDraw();

        var sw = Stopwatch.StartNew();
        int exitCode = -1;
        bool killed = false;

        try
        {
            await Task.Run(() =>
            {
                var psi = new ProcessStartInfo
                {
                    FileName = _scriptIsPowerShell ? psFullPath : cmdFullPath,
                    Arguments = _scriptIsPowerShell
                        ? $"-NoProfile -ExecutionPolicy Bypass -File \"{scriptFile}\""
                        : $"/c \"{scriptFile}\"",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    WorkingDirectory = string.IsNullOrEmpty(_scriptLoadedFile)
                        ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
                        : Path.GetDirectoryName(_scriptLoadedFile)
                };

                using (var proc = new Process { StartInfo = psi })
                {
                    _activeScriptProc = proc;
                    proc.OutputDataReceived += (s, e) => { if (e.Data != null) AppendConsoleLine(e.Data); };
                    proc.ErrorDataReceived += (s, e) => { if (e.Data != null) AppendConsoleLine("[ERRO] " + e.Data); };
                    proc.Start();
                    proc.BeginOutputReadLine();
                    proc.BeginErrorReadLine();
                    proc.WaitForExit();
                    exitCode = proc.ExitCode;
                }
            });
        }
        catch (Exception ex)
        {
            AppendConsoleLine("[EXCEÇÃO] " + ex.Message);
            killed = true;
        }
        finally
        {
            sw.Stop();
            _activeScriptProc = null;
            _scriptRunning = false;
            try { if (File.Exists(scriptFile)) File.Delete(scriptFile); } catch { }
        }

        _scriptStatusText = killed
            ? "Interrompido"
            : (exitCode == 0 ? $"Concluído (0) • {sw.Elapsed.TotalSeconds:F1}s" : $"Código {exitCode} • {sw.Elapsed.TotalSeconds:F1}s");
        AppendConsoleLine($"[{DateTime.Now:HH:mm:ss}] Finalizado (código {exitCode}) em {sw.Elapsed.TotalSeconds:F2}s.");
        BuildShellAndDraw();
    }

    private void StopRunningScript()
    {
        try
        {
            if (_activeScriptProc != null && !_activeScriptProc.HasExited)
            {
                _activeScriptProc.Kill();
                AppendConsoleLine($"[{DateTime.Now:HH:mm:ss}] Execução interrompida pelo usuário.");
            }
        }
        catch { }
    }
}
