using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;

public class SoftwareInstallRowState
{
    public CuratedSoftwareItem Item { get; set; }
    public string TargetDirectory { get; set; } = "";
    public string Phase { get; set; } = "Aguardando"; // Aguardando, Escolhendo pasta, Instalando, Concluído, Já instalado, Pulado, Falhou
    public string Detail { get; set; } = "Na fila";
}

/// <summary>
/// Full-featured themed installer modal for Programas & Runtimes:
/// 1) Prompts the user to confirm or choose the destination folder for EACH app before installing it.
/// 2) Displays a real-time command-line & stdout/stderr installation log console (exact command, directory, progress).
/// 3) Supports Microsoft `winget` (with `--location` + automatic fallback for fixed-path runtimes) AND direct
///    official AMD Adrenalin / NVIDIA App installer downloads & launch without opening a browser!
/// </summary>
public class SoftwareInstallProgressWindow : Window
{
    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private static readonly Regex AnsiEscapeRegex = new Regex(@"\x1B\[[0-9;?]*[A-Za-z]", RegexOptions.Compiled);

    private readonly ThemePalette _pal;
    private readonly List<SoftwareInstallRowState> _rows;
    private readonly bool _previewOnly;
    private readonly CancellationTokenSource _cts = new CancellationTokenSource();

    private TextBlock _headlineText;
    private TextBlock _currentItemText;
    private TextBlock _stepMetaText;
    private ProgressBar _progressBar;

    // Per-app destination folder picker panel
    private Border _dirPromptCard;
    private TextBlock _dirPromptTitle;
    private TextBlock _dirPromptHint;
    private TextBox _dirPathBox;
    private Button _browseDirBtn;
    private Button _skipItemBtn;
    private Button _installAllDefaultBtn;
    private Button _confirmDirBtn;
    private TaskCompletionSource<string> _pendingDirChoice;
    private bool _autoUseDefaultForRemaining;

    // Queue + Live Terminal Output
    private StackPanel _listHost;
    private TextBox _consoleBox;
    private Button _cancelOrCloseBtn;
    private bool _finished;

    public int InstalledCount { get; private set; }

    public SoftwareInstallProgressWindow(Window owner, ThemePalette palette, List<CuratedSoftwareItem> items, bool previewOnly = false)
    {
        _pal = palette ?? ThemePalette.Create(AppTheme.Dark);
        _previewOnly = previewOnly;
        if (owner != null && owner.IsVisible) Owner = owner;

        _rows = (items ?? new List<CuratedSoftwareItem>())
            .Select(i => new SoftwareInstallRowState
            {
                Item = i,
                TargetDirectory = SoftwareCatalogEngine.GetDefaultInstallFolder(i),
                Phase = "Aguardando",
                Detail = "Na fila"
            })
            .ToList();

        Title = "Ignite Pro 9.0 • Instalador de Programas & Drivers";
        Width = 710;
        Height = 620;
        WindowStartupLocation = owner != null && owner.IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Background = _pal.WindowBg;
        FontFamily = new FontFamily("Segoe UI");
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        Resources[typeof(ScrollBar)] = _pal.BuildScrollBarStyle();

        SourceInitialized += (s, e) =>
        {
            try
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                int pref = 2;
                DwmSetWindowAttribute(hwnd, 33, ref pref, sizeof(int));
            }
            catch { }
        };

        BuildUi();
        if (_previewOnly) ApplyPreviewState();
        else Loaded += async (s, e) => await RunRealInstallAsync();
    }

    private void BuildUi()
    {
        var frame = new Border
        {
            Background = _pal.WindowBg,
            BorderBrush = _pal.Accent,
            BorderThickness = new Thickness(1.3)
        };
        Content = frame;

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(42) });     // 0: Titlebar
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });       // 1: Progress Header Card
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });       // 2: Per-App Folder Picker Card
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(132) });   // 3: Queue List
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 4: Live Command & Log Console
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });       // 5: Footer
        frame.Child = root;

        // 0. Header
        var hdr = new Border
        {
            Background = _pal.TitleBarBg,
            BorderBrush = _pal.Divider,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(14, 0, 10, 0)
        };
        hdr.MouseLeftButtonDown += (s, e) => { try { DragMove(); } catch { } };

        var hGrid = new Grid();
        hGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        hGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var hl = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        hl.Children.Add(VectorIcons.CreateLogo(17));
        hl.Children.Add(new TextBlock
        {
            Text = "Instalador Oficial — Diretório de Instalação & Log ao Vivo",
            Foreground = _pal.TextPrimary,
            FontSize = 12.5,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
        hGrid.Children.Add(hl);

        var xBtn = new Button
        {
            Content = "✕",
            Width = 28,
            Height = 26,
            Background = Brushes.Transparent,
            Foreground = _pal.TextMuted,
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand
        };
        xBtn.Click += (s, e) => CancelOrClose();
        Grid.SetColumn(xBtn, 1);
        hGrid.Children.Add(xBtn);
        hdr.Child = hGrid;
        Grid.SetRow(hdr, 0);
        root.Children.Add(hdr);

        // 1. Live Progress Card
        var statusSp = new StackPanel();
        var topRow = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _headlineText = new TextBlock
        {
            Text = "Aguardando escolha do local de instalação…",
            Foreground = _pal.Accent,
            FontSize = 12,
            FontWeight = FontWeights.Bold
        };
        topRow.Children.Add(_headlineText);

        _stepMetaText = new TextBlock
        {
            Text = $"0 de {_rows.Count}",
            Foreground = _pal.TextSecondary,
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold
        };
        Grid.SetColumn(_stepMetaText, 1);
        topRow.Children.Add(_stepMetaText);
        statusSp.Children.Add(topRow);

        _currentItemText = new TextBlock
        {
            Text = _rows.FirstOrDefault()?.Item?.Name ?? "Pronto",
            Foreground = _pal.TextPrimary,
            FontSize = 15,
            FontWeight = FontWeights.Bold,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 0, 0, 8)
        };
        statusSp.Children.Add(_currentItemText);

        _progressBar = new ProgressBar
        {
            Height = 7,
            Minimum = 0,
            Maximum = Math.Max(1, _rows.Count),
            Value = 0,
            Foreground = _pal.PrimaryGrad,
            Background = _pal.TrackBg,
            BorderThickness = new Thickness(0)
        };
        statusSp.Children.Add(_progressBar);

        var statusCard = new Border
        {
            Background = _pal.CardBg,
            BorderBrush = _pal.Accent,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14, 10, 14, 10),
            Margin = new Thickness(16, 12, 16, 8),
            Child = statusSp
        };
        Grid.SetRow(statusCard, 1);
        root.Children.Add(statusCard);

        // 2. Per-App Destination Folder Picker Card
        var dirSp = new StackPanel();
        _dirPromptTitle = new TextBlock
        {
            Text = "Escolha a pasta de instalação:",
            Foreground = _pal.TextPrimary,
            FontSize = 12.5,
            FontWeight = FontWeights.Bold
        };
        dirSp.Children.Add(_dirPromptTitle);

        _dirPromptHint = new TextBlock
        {
            Text = "Você pode manter o diretório sugerido ou clicar em \"Procurar Pasta…\" para escolher outro disco/pasta.",
            Foreground = _pal.TextMuted,
            FontSize = 11,
            Margin = new Thickness(0, 2, 0, 8),
            TextWrapping = TextWrapping.Wrap
        };
        dirSp.Children.Add(_dirPromptHint);

        var pathRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        pathRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        pathRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _dirPathBox = new TextBox
        {
            Background = _pal.SubSurfaceBg,
            Foreground = _pal.TextPrimary,
            CaretBrush = _pal.TextPrimary,
            BorderBrush = _pal.Border,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(9, 5, 9, 5),
            FontFamily = new FontFamily("Consolas"),
            FontSize = 11.5,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        pathRow.Children.Add(_dirPathBox);

        _browseDirBtn = MakeSecondaryPillBtn("Procurar Pasta…", BrowseInstallFolder);
        _browseDirBtn.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(_browseDirBtn, 1);
        pathRow.Children.Add(_browseDirBtn);
        dirSp.Children.Add(pathRow);

        var dirBtns = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        _skipItemBtn = MakeSecondaryPillBtn("Pular Este", () => _pendingDirChoice?.TrySetResult(null));
        _skipItemBtn.Margin = new Thickness(0, 0, 8, 4);
        dirBtns.Children.Add(_skipItemBtn);

        if (_rows.Count > 1)
        {
            _installAllDefaultBtn = MakeSecondaryPillBtn("Instalar Todos no Padrão", () =>
            {
                _autoUseDefaultForRemaining = true;
                string chosen = (_dirPathBox.Text ?? "").Trim();
                _pendingDirChoice?.TrySetResult(string.IsNullOrWhiteSpace(chosen) ? "" : chosen);
            });
            _installAllDefaultBtn.Margin = new Thickness(0, 0, 8, 4);
            dirBtns.Children.Add(_installAllDefaultBtn);
        }

        _confirmDirBtn = MakePrimaryPillBtn("Instalar Neste Local", () =>
        {
            string chosen = (_dirPathBox.Text ?? "").Trim();
            _pendingDirChoice?.TrySetResult(string.IsNullOrWhiteSpace(chosen) ? "" : chosen);
        });
        _confirmDirBtn.Margin = new Thickness(0, 0, 0, 4);
        dirBtns.Children.Add(_confirmDirBtn);
        dirSp.Children.Add(dirBtns);

        _dirPromptCard = new Border
        {
            Background = _pal.CardBg,
            BorderBrush = _pal.Border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14, 10, 14, 10),
            Margin = new Thickness(16, 0, 16, 8),
            Child = dirSp
        };
        Grid.SetRow(_dirPromptCard, 2);
        root.Children.Add(_dirPromptCard);

        // 3. Queue List
        _listHost = new StackPanel();
        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _listHost
        };
        var listCard = new Border
        {
            Background = _pal.CardBg,
            BorderBrush = _pal.Border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 6, 12, 6),
            Margin = new Thickness(16, 0, 16, 8),
            Child = scroll
        };
        Grid.SetRow(listCard, 3);
        root.Children.Add(listCard);

        // 4. Live Command & Installer Log Console (shows exact command line, destination path, and live installer output!)
        var conGrid = new Grid();
        conGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        conGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var conHead = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 0, 0, 5) };
        conHead.Children.Add(VectorIcons.Create("terminal", _pal.Accent, 13));
        conHead.Children.Add(new TextBlock
        {
            Text = "Linha de Comando & Log de Instalação ao Vivo",
            Foreground = _pal.TextSecondary,
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(6, 0, 0, 0)
        });
        conGrid.Children.Add(conHead);

        _consoleBox = new TextBox
        {
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = ThemePalette.B(_pal.Kind == AppTheme.Light ? "#0F172A" : "#090C14"),
            Foreground = ThemePalette.B("#A7F3D0"),
            BorderBrush = _pal.Border,
            BorderThickness = new Thickness(1),
            FontFamily = new FontFamily("Consolas"),
            FontSize = 11,
            Padding = new Thickness(9, 7, 9, 7),
            Text = "[Ignite Pro 9.0] Pronto para iniciar a instalação.\n"
        };
        Grid.SetRow(_consoleBox, 1);
        conGrid.Children.Add(_consoleBox);

        var conWrap = new Border { Margin = new Thickness(16, 0, 16, 10), Child = conGrid };
        Grid.SetRow(conWrap, 4);
        root.Children.Add(conWrap);

        // 5. Footer
        var footer = new Border
        {
            Background = _pal.SubSurfaceBg,
            BorderBrush = _pal.Divider,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(16, 9, 16, 9)
        };
        var fGrid = new Grid();
        fGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        fGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        fGrid.Children.Add(new TextBlock
        {
            Text = "Fontes 100% oficiais (Microsoft winget, drivers.amd.com e us.download.nvidia.com).",
            Foreground = _pal.TextMuted,
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center
        });

        _cancelOrCloseBtn = MakePrimaryPillBtn("Cancelar Fila", CancelOrClose);
        Grid.SetColumn(_cancelOrCloseBtn, 1);
        fGrid.Children.Add(_cancelOrCloseBtn);
        footer.Child = fGrid;
        Grid.SetRow(footer, 5);
        root.Children.Add(footer);

        RenderRows();
    }

    private void CancelOrClose()
    {
        if (_finished || _previewOnly)
        {
            Close();
        }
        else
        {
            _cts.Cancel();
            _pendingDirChoice?.TrySetResult(null);
            _cancelOrCloseBtn.Content = "Cancelando…";
            _cancelOrCloseBtn.IsEnabled = false;
        }
    }

    private void BrowseInstallFolder()
    {
        using (var dlg = new Forms.FolderBrowserDialog())
        {
            dlg.Description = "Escolha o diretório onde o programa será instalado:";
            dlg.ShowNewFolderButton = true;
            if (!string.IsNullOrWhiteSpace(_dirPathBox.Text) && Directory.Exists(_dirPathBox.Text))
                dlg.SelectedPath = _dirPathBox.Text;
            if (dlg.ShowDialog() == Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
                _dirPathBox.Text = dlg.SelectedPath;
        }
    }

    private Button MakePrimaryPillBtn(string text, Action onClick)
    {
        var btn = new Button
        {
            Content = text,
            Height = 30,
            Foreground = Brushes.White,
            FontSize = 11.5,
            FontWeight = FontWeights.Bold,
            Cursor = Cursors.Hand
        };
        var bd = new FrameworkElementFactory(typeof(Border));
        bd.SetValue(Border.BackgroundProperty, _pal.PrimaryGrad);
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(15));
        bd.SetValue(Border.PaddingProperty, new Thickness(16, 0, 16, 0));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        bd.AppendChild(cp);
        btn.Template = new ControlTemplate(typeof(Button)) { VisualTree = bd };
        btn.Click += (s, e) => onClick();
        return btn;
    }

    private Button MakeSecondaryPillBtn(string text, Action onClick)
    {
        var btn = new Button
        {
            Content = text,
            Height = 30,
            Foreground = _pal.TextPrimary,
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Cursor = Cursors.Hand
        };
        var bd = new FrameworkElementFactory(typeof(Border));
        bd.SetValue(Border.BackgroundProperty, _pal.SubSurfaceBg);
        bd.SetValue(Border.BorderBrushProperty, _pal.Border);
        bd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        bd.SetValue(Border.PaddingProperty, new Thickness(12, 0, 12, 0));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        bd.AppendChild(cp);
        btn.Template = new ControlTemplate(typeof(Button)) { VisualTree = bd };
        btn.Click += (s, e) => onClick();
        return btn;
    }

    private void AppendConsole(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        string clean = AnsiEscapeRegex.Replace(line, "").TrimEnd('\r', '\n');
        // Filter pure spinner frames like "-", "\", "|", "/"
        string trimmed = clean.Trim();
        if (trimmed.Length <= 2 && (trimmed == "-" || trimmed == "\\" || trimmed == "|" || trimmed == "/" || trimmed == ""))
            return;

        Dispatcher.Invoke(() =>
        {
            _consoleBox.AppendText(clean + Environment.NewLine);
            _consoleBox.ScrollToEnd();
        });
    }

    private void ApplyPreviewState()
    {
        if (_rows.Count >= 1) { _rows[0].Phase = "Concluído"; _rows[0].Detail = "Instalado em C:\\Windows\\System32"; }
        if (_rows.Count >= 2) { _rows[1].Phase = "Instalando"; _rows[1].Detail = "Diretório: C:\\Program Files\\WinRAR"; }
        if (_rows.Count >= 3) { _rows[2].Phase = "Aguardando"; _rows[2].Detail = "Aguardando escolha da pasta"; }

        _headlineText.Text = "Instalando item 2 de " + _rows.Count + "…";
        _currentItemText.Text = "WinRAR";
        _stepMetaText.Text = $"1 de {_rows.Count} concluído(s)";
        _progressBar.Value = 1.45;
        _dirPromptTitle.Text = "Pasta de instalação — WinRAR (RARLab)";
        _dirPathBox.Text = @"C:\Program Files\WinRAR";
        _confirmDirBtn.IsEnabled = false;
        _skipItemBtn.IsEnabled = false;
        _browseDirBtn.IsEnabled = false;
        _consoleBox.Text =
            "[Ignite Pro 9.0] Destino escolhido: C:\\Program Files\\WinRAR\n" +
            "> winget install --exact --id \"RARLab.WinRAR\" --source winget --location \"C:\\Program Files\\WinRAR\" --silent\n" +
            "Encontrado WinRAR [RARLab.WinRAR] Versão 7.10\n" +
            "Baixando pacote oficial assinado pela RARLab…\n" +
            "Hash SHA-256 do instalador verificado com sucesso.\n" +
            "Extraindo e instalando em C:\\Program Files\\WinRAR…\n";
        _cancelOrCloseBtn.Content = "Concluir";
        RenderRows();
    }

    private void RenderRows()
    {
        _listHost.Children.Clear();
        bool first = true;
        foreach (var r in _rows)
        {
            if (!first) _listHost.Children.Add(new Border { Height = 1, Background = _pal.Divider, Margin = new Thickness(0, 4, 0, 4) });
            first = false;

            var g = new Grid { Margin = new Thickness(2, 2, 2, 2) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = new StackPanel();
            left.Children.Add(new TextBlock { Text = r.Item.Name, Foreground = _pal.TextPrimary, FontSize = 12, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            left.Children.Add(new TextBlock { Text = $"{r.Item.Vendor} • {r.Detail}", Foreground = _pal.TextMuted, FontSize = 10.5, Margin = new Thickness(0, 1, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
            g.Children.Add(left);

            Brush pillFg = r.Phase == "Concluído" || r.Phase == "Já instalado" || r.Phase == "Portal aberto" ? ThemePalette.B("#22C55E")
                         : r.Phase == "Instalando" || r.Phase == "Escolhendo pasta" ? _pal.Accent
                         : r.Phase == "Falhou" ? ThemePalette.B("#EF4444")
                         : _pal.TextMuted;

            var badge = new Border
            {
                Background = _pal.SubSurfaceBg,
                BorderBrush = pillFg,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(9, 2.5, 9, 2.5),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0),
                Child = new TextBlock { Text = r.Phase, Foreground = pillFg, FontSize = 10.5, FontWeight = FontWeights.Bold }
            };
            Grid.SetColumn(badge, 1);
            g.Children.Add(badge);
            _listHost.Children.Add(g);
        }
    }

    private async Task<string> PromptUserDirectoryForItemAsync(SoftwareInstallRowState row, int idx)
    {
        var item = row.Item;
        row.Phase = "Escolhendo pasta";
        row.Detail = "Aguardando confirmação do local de instalação";
        _headlineText.Text = $"Item {idx + 1} de {_rows.Count} — Escolha o local de instalação";
        _currentItemText.Text = item.Name;

        _dirPromptCard.Visibility = Visibility.Visible;
        _dirPromptTitle.Text = item.IsDirectVendorInstaller
            ? $"Pasta para baixar e executar: {item.Name}"
            : $"Local de instalação para: {item.Name}";
        _dirPromptHint.Text = item.IsDirectVendorInstaller
            ? "O instalador oficial será baixado diretamente nessa pasta e aberto automaticamente (sem navegador)."
            : item.SupportsCustomLocation
                ? "Escolha a pasta desejada (ex.: C:\\Program Files\\ ou D:\\Programas\\) e clique em \"Instalar Neste Local\"."
                : "Runtime de sistema do Windows (instalado na pasta padrão do sistema). Clique em \"Instalar Neste Local\" para continuar.";

        _dirPathBox.Text = row.TargetDirectory;
        _dirPathBox.IsReadOnly = !item.SupportsCustomLocation && !item.IsDirectVendorInstaller;
        _browseDirBtn.IsEnabled = item.SupportsCustomLocation || item.IsDirectVendorInstaller;
        _confirmDirBtn.IsEnabled = true;
        _skipItemBtn.IsEnabled = true;
        if (_installAllDefaultBtn != null) _installAllDefaultBtn.IsEnabled = true;
        RenderRows();

        _pendingDirChoice = new TaskCompletionSource<string>();
        string chosen = await _pendingDirChoice.Task;
        _pendingDirChoice = null;

        _confirmDirBtn.IsEnabled = false;
        _skipItemBtn.IsEnabled = false;
        _browseDirBtn.IsEnabled = false;
        if (_installAllDefaultBtn != null) _installAllDefaultBtn.IsEnabled = false;
        return chosen;
    }

    private async Task RunRealInstallAsync()
    {
        // v9.0 Fix: Configure winget to use fast WinINet downloader (prevents 60s DeliveryOptimization 0x80D02002 stalls!)
        SoftwareCatalogEngine.EnsureFastWingetDownloaderSetting();
        string wingetExe = SoftwareCatalogEngine.FindWingetExecutable();
        int done = 0;

        for (int i = 0; i < _rows.Count; i++)
        {
            if (_cts.IsCancellationRequested)
            {
                _rows[i].Phase = "Cancelado";
                _rows[i].Detail = "Cancelado pelo usuário";
                continue;
            }

            var row = _rows[i];
            var item = row.Item;

            // Step 1: Prompt destination folder unless user clicked "Instalar Todos no Padrão"
            string chosenDir = _autoUseDefaultForRemaining
                ? row.TargetDirectory
                : await PromptUserDirectoryForItemAsync(row, i);
            if (_cts.IsCancellationRequested)
            {
                row.Phase = "Cancelado";
                row.Detail = "Cancelado pelo usuário";
                break;
            }
            if (chosenDir == null)
            {
                row.Phase = "Pulado";
                row.Detail = "Ignorado pelo usuário";
                AppendConsole($"[Pulado] {item.Name}");
                done++;
                _progressBar.Value = done;
                RenderRows();
                continue;
            }

            if (!string.IsNullOrWhiteSpace(chosenDir))
                row.TargetDirectory = chosenDir;

            row.Phase = "Instalando";
            row.Detail = $"Diretório: {row.TargetDirectory}";
            _headlineText.Text = $"Instalando {i + 1} de {_rows.Count}…";
            _currentItemText.Text = item.Name;
            _stepMetaText.Text = $"{done} de {_rows.Count} concluído(s)";
            _progressBar.Value = i + 0.25;
            RenderRows();

            AppendConsole("------------------------------------------------------------");
            AppendConsole($"[Ignite Pro 8.0] Iniciando: {item.Name} ({item.Vendor})");
            AppendConsole($"[Destino] {row.TargetDirectory}");

            // Direct Official Vendor Installer Download & Launch (AMD Adrenalin / NVIDIA App)
            if (item.IsDirectVendorInstaller)
            {
                bool directOk = await RunDirectVendorInstallerAsync(row, item, i);
                if (directOk) InstalledCount++;
                done++;
                _progressBar.Value = done;
                _stepMetaText.Text = $"{done} de {_rows.Count} concluído(s)";
                RenderRows();
                continue;
            }

            if (string.IsNullOrWhiteSpace(wingetExe))
            {
                row.Phase = "Falhou";
                row.Detail = "winget não encontrado neste Windows.";
                AppendConsole("[Erro] winget.exe não encontrado neste Windows.");
                done++;
                _progressBar.Value = done;
                RenderRows();
                continue;
            }

            int okSub = 0;
            int alreadySub = 0;
            int totalSub = item.WingetIds.Length;
            string lastErr = "";

            for (int subIdx = 0; subIdx < totalSub; subIdx++)
            {
                if (_cts.IsCancellationRequested) break;
                string pkgId = item.WingetIds[subIdx];
                string customLoc = item.SupportsCustomLocation ? row.TargetDirectory : null;

                if (!string.IsNullOrWhiteSpace(customLoc))
                {
                    try { Directory.CreateDirectory(customLoc); } catch { }
                }

                string args = SoftwareCatalogEngine.BuildWingetInstallArgs(pkgId, customLoc);
                AppendConsole($"> winget {args}");

                var (rc, output) = await Task.Run(() => RunWingetInstallStreaming(wingetExe, args, row, i));

                // v9.0 Fix: Broad fallback when an installer rejects --location (covers ALL winget custom-location error codes!)
                if (rc != 0 && !string.IsNullOrWhiteSpace(customLoc) &&
                    (output.IndexOf("location", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     output.IndexOf("local", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     rc == -1978335193 || rc == -1978335215 || rc == -1978335165 || rc == -1978335212))
                {
                    AppendConsole("[Aviso] Este instalador usa diretório padrão fixo do fabricante — executando no local padrão…");
                    string fallbackArgs = SoftwareCatalogEngine.BuildWingetInstallArgs(pkgId, null);
                    AppendConsole($"> winget {fallbackArgs}");
                    (rc, output) = await Task.Run(() => RunWingetInstallStreaming(wingetExe, fallbackArgs, row, i));
                }

                if (rc == 0)
                {
                    okSub++;
                    AppendConsole($"[OK] {pkgId} instalado com sucesso (código 0).");
                }
                else if (rc == -1978335189 ||
                         output.IndexOf("already installed", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         output.IndexOf("já instalado", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         output.IndexOf("No applicable update", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    alreadySub++;
                    AppendConsole($"[OK] {pkgId} já está instalado e atualizado.");
                }
                else
                {
                    lastErr = $"Código {rc}";
                    AppendConsole($"[Falhou] {pkgId} retornou código {rc}.");
                }
            }

            if (_cts.IsCancellationRequested)
            {
                row.Phase = "Cancelado";
                row.Detail = "Interrompido antes de concluir";
            }
            else if (okSub + alreadySub == totalSub)
            {
                row.Phase = okSub > 0 ? "Concluído" : "Já instalado";
                row.Detail = okSub > 0 ? $"Instalado em {row.TargetDirectory}" : "Já estava instalado neste PC";
                InstalledCount++;
            }
            else if (okSub + alreadySub > 0)
            {
                row.Phase = "Concluído";
                row.Detail = $"{okSub + alreadySub}/{totalSub} pacote(s) concluído(s) ({lastErr})";
                InstalledCount++;
            }
            else
            {
                row.Phase = "Falhou";
                row.Detail = string.IsNullOrEmpty(lastErr) ? "Não foi possível instalar" : $"Falha na instalação ({lastErr})";
            }

            done++;
            _progressBar.Value = done;
            _stepMetaText.Text = $"{done} de {_rows.Count} concluído(s)";
            RenderRows();
        }

        _finished = true;
        _dirPromptCard.Visibility = Visibility.Collapsed;
        _headlineText.Text = _cts.IsCancellationRequested
            ? "Fila interrompida pelo usuário."
            : $"Instalação concluída — {InstalledCount} de {_rows.Count} item(ns) prontos!";
        _currentItemText.Text = "Confira o log abaixo e feche quando terminar.";
        _cancelOrCloseBtn.Content = "Concluir";
        _cancelOrCloseBtn.IsEnabled = true;
        RenderRows();
    }

    private async Task<bool> RunDirectVendorInstallerAsync(SoftwareInstallRowState row, CuratedSoftwareItem item, int rowIndex)
    {
        try
        {
            AppendConsole($"[HTTPS] Consultando link oficial mais recente em {item.Vendor}…");
            var (dlUrl, referer) = await SoftwareCatalogEngine.ResolveDirectVendorInstallerUrlAsync(item.DirectDownloadResolver);
            if (string.IsNullOrWhiteSpace(dlUrl) || !SoftwareCatalogEngine.IsTrustedVendorInstallerUrl(dlUrl))
            {
                row.Phase = "Falhou";
                row.Detail = $"Link oficial não localizado na {item.Vendor}.";
                AppendConsole($"[Erro] Não foi possível localizar o link oficial na {item.Vendor}.");
                return false;
            }

            AppendConsole($"> GET {dlUrl}");
            string dir = string.IsNullOrWhiteSpace(row.TargetDirectory)
                ? Path.Combine(Path.GetTempPath(), "IgnitePro_Installers")
                : row.TargetDirectory;
            Directory.CreateDirectory(dir);
            string fileName = Path.GetFileName(new Uri(dlUrl).AbsolutePath);
            if (string.IsNullOrWhiteSpace(fileName) || !fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                fileName = item.Id + "_official_setup.exe";
            string destPath = Path.Combine(dir, fileName);
            AppendConsole($"[Arquivo] Salvando em: {destPath}");

            try { ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)12288; }
            catch { ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12; }

            using (var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) })
            using (var req = new HttpRequestMessage(HttpMethod.Get, dlUrl))
            {
                req.Headers.TryAddWithoutValidation("User-Agent",
                    "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/126.0.0.0 Safari/537.36");
                if (!string.IsNullOrWhiteSpace(referer))
                    req.Headers.Referrer = new Uri(referer);

                using (var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, _cts.Token))
                {
                    if (!resp.IsSuccessStatusCode)
                    {
                        row.Phase = "Falhou";
                        row.Detail = $"HTTP {(int)resp.StatusCode} na {item.Vendor}.";
                        AppendConsole($"[Erro] Servidor retornou HTTP {(int)resp.StatusCode}.");
                        return false;
                    }

                    long? totalBytes = resp.Content.Headers.ContentLength;
                    long downloaded = 0;
                    var buffer = new byte[65536];
                    var lastUi = Stopwatch.StartNew();

                    using (var src = await resp.Content.ReadAsStreamAsync())
                    using (var dst = File.Create(destPath))
                    {
                        int read;
                        while ((read = await src.ReadAsync(buffer, 0, buffer.Length, _cts.Token)) > 0)
                        {
                            await dst.WriteAsync(buffer, 0, read, _cts.Token);
                            downloaded += read;
                            if (lastUi.ElapsedMilliseconds >= 220)
                            {
                                lastUi.Restart();
                                double mb = downloaded / (1024.0 * 1024.0);
                                if (totalBytes.HasValue && totalBytes.Value > 0)
                                {
                                    double totMb = totalBytes.Value / (1024.0 * 1024.0);
                                    double frac = Math.Min(0.95, (double)downloaded / totalBytes.Value);
                                    row.Detail = $"Baixando: {mb:F1} / {totMb:F1} MB em {dir}";
                                    _progressBar.Value = rowIndex + frac;
                                }
                                else
                                {
                                    row.Detail = $"Baixando: {mb:F1} MB…";
                                }
                                RenderRows();
                            }
                        }
                    }
                }
            }

            var fi = new FileInfo(destPath);
            if (!fi.Exists || fi.Length < 1024 * 256)
            {
                row.Phase = "Falhou";
                row.Detail = "Arquivo baixado incompleto.";
                AppendConsole("[Erro] Arquivo baixado incompleto.");
                return false;
            }
            using (var fs = File.OpenRead(destPath))
            {
                if (fs.ReadByte() != 'M' || fs.ReadByte() != 'Z')
                {
                    row.Phase = "Falhou";
                    row.Detail = "Assinatura PE inválida.";
                    AppendConsole("[Erro] Cabeçalho executável inválido.");
                    return false;
                }
            }

            AppendConsole($"[OK] Download concluído ({fi.Length / (1024.0 * 1024.0):F1} MB). Executando instalador oficial…");
            AppendConsole($"> \"{destPath}\"");
            Process.Start(new ProcessStartInfo(destPath) { UseShellExecute = true });
            row.Phase = "Concluído";
            row.Detail = $"Salvo e iniciado em {destPath}";
            return true;
        }
        catch (OperationCanceledException)
        {
            row.Phase = "Cancelado";
            row.Detail = "Download cancelado";
            AppendConsole("[Cancelado] Download cancelado pelo usuário.");
            return false;
        }
        catch (Exception ex)
        {
            row.Phase = "Falhou";
            row.Detail = ex.Message;
            AppendConsole("[Erro] " + ex.Message);
            return false;
        }
    }

    private static readonly Regex WingetDownloadProgressRegex =
        new Regex(@"(\d+(?:[.,]\d+)?)\s*(KB|MB|GB)\s*/\s*(\d+(?:[.,]\d+)?)\s*(KB|MB|GB)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private (int exitCode, string output) RunWingetInstallStreaming(string wingetExe, string args, SoftwareInstallRowState row, int rowIndex)
    {
        var sb = new StringBuilder();
        try
        {
            var psi = new ProcessStartInfo(wingetExe, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            using (var p = new Process { StartInfo = psi })
            {
                p.Start();
                var sw = Stopwatch.StartNew();
                var lastProgressUi = Stopwatch.StartNew();

                // v9.0 Fix: Read char-by-char so winget's \r-only progress bars update LIVE instead of freezing the UI!
                var outTask = Task.Run(() =>
                {
                    var reader = p.StandardOutput;
                    var buf = new char[256];
                    var lineBuf = new StringBuilder();
                    int n;
                    while ((n = reader.Read(buf, 0, buf.Length)) > 0)
                    {
                        for (int k = 0; k < n; k++)
                        {
                            char c = buf[k];
                            if (c == '\r' || c == '\n')
                            {
                                if (lineBuf.Length > 0)
                                {
                                    string segment = AnsiEscapeRegex.Replace(lineBuf.ToString(), "").Trim();
                                    lineBuf.Clear();
                                    if (string.IsNullOrWhiteSpace(segment)) continue;

                                    var pm = WingetDownloadProgressRegex.Match(segment);
                                    if (pm.Success)
                                    {
                                        if (lastProgressUi.ElapsedMilliseconds >= 250)
                                        {
                                            lastProgressUi.Restart();
                                            string dlTxt = $"Baixando: {pm.Value} ({sw.Elapsed.TotalSeconds:0}s)…";
                                            Dispatcher.BeginInvoke(new Action(() =>
                                            {
                                                row.Detail = dlTxt;
                                                _progressBar.Value = Math.Min(rowIndex + 0.85, _progressBar.Value + 0.04);
                                                RenderRows();
                                            }));
                                        }
                                    }
                                    else if (c == '\n')
                                    {
                                        sb.AppendLine(segment);
                                        AppendConsole(segment);
                                    }
                                }
                            }
                            else
                            {
                                lineBuf.Append(c);
                            }
                        }
                    }
                    if (lineBuf.Length > 0)
                    {
                        string tail = AnsiEscapeRegex.Replace(lineBuf.ToString(), "").Trim();
                        if (!string.IsNullOrWhiteSpace(tail)) { sb.AppendLine(tail); AppendConsole(tail); }
                    }
                });

                var errTask = Task.Run(() =>
                {
                    string line;
                    while ((line = p.StandardError.ReadLine()) != null)
                    {
                        if (!string.IsNullOrWhiteSpace(line)) { sb.AppendLine(line); AppendConsole(line); }
                    }
                });

                // Live heartbeat while downloading/installing so user always knows it is active
                while (!p.WaitForExit(1000))
                {
                    if (_cts.IsCancellationRequested)
                    {
                        try { p.Kill(); } catch { }
                        return (-3, "Cancelado pelo usuário.");
                    }
                    if (sw.ElapsedMilliseconds > 300000)
                    {
                        try { p.Kill(); } catch { }
                        return (-2, "Tempo limite excedido (5 min).");
                    }
                    if (lastProgressUi.ElapsedMilliseconds >= 2500)
                    {
                        lastProgressUi.Restart();
                        string beat = $"Baixando / instalando pacote oficial… ({sw.Elapsed.TotalSeconds:0}s)";
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            row.Detail = beat;
                            RenderRows();
                        }));
                    }
                }

                try { Task.WaitAll(new[] { outTask, errTask }, 4000); } catch { }
                return (p.ExitCode, sb.ToString());
            }
        }
        catch (Exception ex)
        {
            AppendConsole("[Erro] " + ex.Message);
            return (-1, ex.Message);
        }
    }
}
