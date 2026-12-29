using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

public class LaunchableAppShortcut
{
    public string Name { get; set; } = "";
    public string ExePath { get; set; } = "";
    public string Arguments { get; set; } = "";
    public string IconPath { get; set; } = "";
}

/// <summary>
/// Sleek themed modal allowing the user to pick ANY installed app from the Start Menu / Desktop
/// (with real logos + instant search) OR browse any .exe file and add it to Windows Startup in 1 click!
/// </summary>
public class AddStartupAppDialog : Window
{
    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private readonly ThemePalette _pal;
    private List<LaunchableAppShortcut> _allApps = new List<LaunchableAppShortcut>();
    private ListBox _listBox;
    private TextBox _searchBox;
    private TextBox _nameBox;
    private TextBox _exeBox;
    private TextBox _argsBox;
    private TextBlock _statusLbl;
    private bool _startInBackground = true;
    private Border _modeBgCard;
    private Border _modeVisCard;
    private TextBlock _modeBgTitle;
    private TextBlock _modeVisTitle;
    private TextBlock _modeHintLbl;

    public bool Confirmed { get; private set; }
    public string SelectedEntryName { get; private set; } = "";
    public string SelectedCommandLine { get; private set; } = "";
    public bool StartInBackground => _startInBackground;

    public AddStartupAppDialog(Window owner, ThemePalette palette)
    {
        _pal = palette ?? ThemePalette.Create(AppTheme.Dark);
        if (owner != null && owner.IsVisible) Owner = owner;

        Title = "Ignite Pro • Adicionar App na Inicialização";
        Width = 635;
        Height = 625;
        WindowStartupLocation = owner != null && owner.IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Background = _pal.WindowBg;
        FontFamily = new FontFamily("Segoe UI");
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;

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

        KeyDown += (s, e) =>
        {
            if (e.Key == Key.Escape) { Confirmed = false; Close(); }
        };

        BuildUi();
        Loaded += async (s, e) => await LoadShortcutsAsync();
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
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(42) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        frame.Child = root;

        // Header
        var hdr = new Border
        {
            Background = _pal.TitleBarBg,
            BorderBrush = _pal.Divider,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(14, 0, 10, 0)
        };
        hdr.MouseLeftButtonDown += (s, e) => { try { DragMove(); } catch { } };

        var hdrGrid = new Grid();
        hdrGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        hdrGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var hl = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        hl.Children.Add(VectorIcons.CreateLogo(17));
        hl.Children.Add(new TextBlock
        {
            Text = "Adicionar Aplicativo na Inicialização do Windows",
            Foreground = _pal.TextPrimary,
            FontSize = 12.5,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
        hdrGrid.Children.Add(hl);

        var closeBtn = new Button
        {
            Content = "✕",
            Width = 28,
            Height = 26,
            Background = Brushes.Transparent,
            Foreground = _pal.TextMuted,
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand
        };
        closeBtn.Click += (s, e) => { Confirmed = false; Close(); };
        Grid.SetColumn(closeBtn, 1);
        hdrGrid.Children.Add(closeBtn);
        hdr.Child = hdrGrid;
        Grid.SetRow(hdr, 0);
        root.Children.Add(hdr);

        // Body
        var body = new StackPanel { Margin = new Thickness(16, 12, 16, 10) };
        body.Children.Add(new TextBlock
        {
            Text = "Escolha um aplicativo instalado abaixo ou clique em \"Procurar .exe\" para qualquer programa do seu PC:",
            Foreground = _pal.TextSecondary,
            FontSize = 11.5,
            Margin = new Thickness(0, 0, 0, 8)
        });

        // Search + Browse .exe toolbar
        var bar = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var searchWrap = new Grid();
        _searchBox = new TextBox
        {
            Background = _pal.CardBg,
            Foreground = _pal.TextPrimary,
            CaretBrush = _pal.TextPrimary,
            BorderBrush = _pal.Border,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8, 5, 8, 5),
            FontSize = 12
        };
        var ph = new TextBlock
        {
            Text = "Pesquisar aplicativo (ex.: Discord, Steam, Spotify, Chrome)…",
            Foreground = _pal.TextMuted,
            FontSize = 11.5,
            Margin = new Thickness(10, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        _searchBox.TextChanged += (s, e) =>
        {
            ph.Visibility = string.IsNullOrEmpty(_searchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
            RenderList();
        };
        searchWrap.Children.Add(_searchBox);
        searchWrap.Children.Add(ph);
        bar.Children.Add(searchWrap);

        var browseBtn = MakeFlatBtn("Procurar .exe…", _pal.SubSurfaceBg, _pal.Border, _pal.TextPrimary, false, BrowseExeFile);
        browseBtn.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(browseBtn, 1);
        bar.Children.Add(browseBtn);
        body.Children.Add(bar);

        _statusLbl = new TextBlock { Text = "Carregando aplicativos do Menu Iniciar e Área de Trabalho…", Foreground = _pal.TextMuted, FontSize = 10.5, Margin = new Thickness(2, 0, 0, 4) };
        body.Children.Add(_statusLbl);

        _listBox = new ListBox
        {
            Height = 180,
            Background = _pal.CardBg,
            Foreground = _pal.TextPrimary,
            BorderBrush = _pal.Border,
            BorderThickness = new Thickness(1),
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        _listBox.Resources[SystemColors.HighlightBrushKey] = _pal.NavActiveBg;
        _listBox.Resources[SystemColors.InactiveSelectionHighlightBrushKey] = _pal.NavActiveBg;
        _listBox.Resources[SystemColors.HighlightTextBrushKey] = _pal.TextPrimary;
        _listBox.Resources[SystemColors.InactiveSelectionHighlightTextBrushKey] = _pal.TextPrimary;
        _listBox.SelectionChanged += (s, e) =>
        {
            if (_listBox.SelectedItem is ListBoxItem li && li.Tag is LaunchableAppShortcut app)
            {
                _nameBox.Text = app.Name;
                _exeBox.Text = app.ExePath;
                _argsBox.Text = app.Arguments;
            }
        };
        body.Children.Add(_listBox);

        // Selected App Fields Card
        var fieldsCard = new Border
        {
            Background = _pal.CardBg,
            BorderBrush = _pal.Border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(12, 10, 12, 10),
            Margin = new Thickness(0, 10, 0, 0)
        };
        var fGrid = new Grid();
        fGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        fGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        fGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        fGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var namePanel = new StackPanel { Margin = new Thickness(0, 0, 6, 8) };
        namePanel.Children.Add(new TextBlock { Text = "Nome na Inicialização", Foreground = _pal.TextMuted, FontSize = 10.5, Margin = new Thickness(0, 0, 0, 3) });
        _nameBox = MakeFieldBox();
        namePanel.Children.Add(_nameBox);
        Grid.SetRow(namePanel, 0); Grid.SetColumn(namePanel, 0);
        fGrid.Children.Add(namePanel);

        var argsPanel = new StackPanel { Margin = new Thickness(6, 0, 0, 8) };
        argsPanel.Children.Add(new TextBlock { Text = "Argumentos Opcionais (ex.: --minimized)", Foreground = _pal.TextMuted, FontSize = 10.5, Margin = new Thickness(0, 0, 0, 3) });
        _argsBox = MakeFieldBox();
        argsPanel.Children.Add(_argsBox);
        Grid.SetRow(argsPanel, 0); Grid.SetColumn(argsPanel, 1);
        fGrid.Children.Add(argsPanel);

        var exePanel = new StackPanel();
        exePanel.Children.Add(new TextBlock { Text = "Caminho do Executável (.exe)", Foreground = _pal.TextMuted, FontSize = 10.5, Margin = new Thickness(0, 0, 0, 3) });
        _exeBox = MakeFieldBox();
        exePanel.Children.Add(_exeBox);
        Grid.SetRow(exePanel, 1); Grid.SetColumn(exePanel, 0); Grid.SetColumnSpan(exePanel, 2);
        fGrid.Children.Add(exePanel);

        fieldsCard.Child = fGrid;
        body.Children.Add(fieldsCard);

        // Launch Mode Selector: Segundo Plano (Pré-aberto) vs Janela Aberta (Visível)
        var modeCard = new Border
        {
            Background = _pal.CardBg,
            BorderBrush = _pal.Border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(12, 9, 12, 9),
            Margin = new Thickness(0, 9, 0, 0)
        };
        var modeSp = new StackPanel();
        modeSp.Children.Add(new TextBlock
        {
            Text = "Modo de Abertura ao Ligar o Windows",
            Foreground = _pal.TextPrimary,
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 6)
        });

        var modeGrid = new Grid();
        modeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        modeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        _modeBgCard = MakeModeOptionCard("Segundo Plano (Pré-aberto)", "Inicia minimizado sem abrir tela na sua frente", out _modeBgTitle, () => { _startInBackground = true; RefreshModeCards(); });
        _modeBgCard.Margin = new Thickness(0, 0, 5, 0);
        Grid.SetColumn(_modeBgCard, 0);
        modeGrid.Children.Add(_modeBgCard);

        _modeVisCard = MakeModeOptionCard("Janela Aberta (Visível)", "Abre a janela principal logo na 1ª tela", out _modeVisTitle, () => { _startInBackground = false; RefreshModeCards(); });
        _modeVisCard.Margin = new Thickness(5, 0, 0, 0);
        Grid.SetColumn(_modeVisCard, 1);
        modeGrid.Children.Add(_modeVisCard);
        modeSp.Children.Add(modeGrid);

        _modeHintLbl = new TextBlock
        {
            Foreground = _pal.TextMuted,
            FontSize = 10.5,
            Margin = new Thickness(2, 6, 0, 0),
            TextWrapping = TextWrapping.Wrap
        };
        modeSp.Children.Add(_modeHintLbl);
        modeCard.Child = modeSp;
        body.Children.Add(modeCard);
        RefreshModeCards();

        Grid.SetRow(body, 1);
        root.Children.Add(body);

        // Footer
        var footer = new Border
        {
            Background = _pal.SubSurfaceBg,
            BorderBrush = _pal.Divider,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(16, 10, 16, 10)
        };
        var fBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancelBtn = MakeFlatBtn("Cancelar", _pal.CardBg, _pal.Border, _pal.TextPrimary, false, () => { Confirmed = false; Close(); });
        cancelBtn.Margin = new Thickness(0, 0, 8, 0);
        fBtns.Children.Add(cancelBtn);
        fBtns.Children.Add(MakeFlatBtn("Adicionar à Inicialização", _pal.PrimaryGrad, Brushes.Transparent, Brushes.White, true, ConfirmSelection));
        footer.Child = fBtns;
        Grid.SetRow(footer, 2);
        root.Children.Add(footer);
    }

    private Border MakeModeOptionCard(string title, string sub, out TextBlock titleTb, Action onClick)
    {
        var sp = new StackPanel();
        titleTb = new TextBlock { Text = title, Foreground = _pal.TextPrimary, FontSize = 11.5, FontWeight = FontWeights.Bold };
        sp.Children.Add(titleTb);
        sp.Children.Add(new TextBlock { Text = sub, Foreground = _pal.TextMuted, FontSize = 10, Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap });
        var bd = new Border
        {
            Background = _pal.SubSurfaceBg,
            BorderBrush = _pal.Border,
            BorderThickness = new Thickness(1.2),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 7, 10, 7),
            Cursor = Cursors.Hand,
            Child = sp
        };
        bd.MouseLeftButtonUp += (s, e) => onClick();
        return bd;
    }

    private void RefreshModeCards()
    {
        if (_modeBgCard == null || _modeVisCard == null) return;
        _modeBgCard.BorderBrush = _startInBackground ? _pal.Accent : _pal.Border;
        _modeBgCard.Background = _startInBackground ? _pal.NavActiveBg : _pal.SubSurfaceBg;
        _modeBgTitle.Foreground = _startInBackground ? _pal.Accent : _pal.TextPrimary;

        _modeVisCard.BorderBrush = !_startInBackground ? _pal.Accent : _pal.Border;
        _modeVisCard.Background = !_startInBackground ? _pal.NavActiveBg : _pal.SubSurfaceBg;
        _modeVisTitle.Foreground = !_startInBackground ? _pal.Accent : _pal.TextPrimary;

        _modeHintLbl.Text = _startInBackground
            ? "Modo Segundo Plano ativo: o app inicia pré-aberto/minimizado em segundo plano sem jogar a janela na sua frente."
            : "Modo Janela Aberta ativo: o app abre normalmente com a interface visível assim que você entra no Windows.";
    }

    private TextBox MakeFieldBox() => new TextBox
    {
        Background = _pal.SubSurfaceBg,
        Foreground = _pal.TextPrimary,
        CaretBrush = _pal.TextPrimary,
        BorderBrush = _pal.Border,
        BorderThickness = new Thickness(1),
        Padding = new Thickness(7, 4, 7, 4),
        FontSize = 11.5
    };

    private Button MakeFlatBtn(string text, Brush bg, Brush border, Brush fg, bool primary, Action onClick)
    {
        var btn = new Button
        {
            Content = text,
            Height = 32,
            Foreground = fg,
            FontSize = 12,
            FontWeight = primary ? FontWeights.Bold : FontWeights.SemiBold,
            Cursor = Cursors.Hand
        };
        var bd = new FrameworkElementFactory(typeof(Border));
        bd.SetValue(Border.BackgroundProperty, bg);
        bd.SetValue(Border.BorderBrushProperty, border);
        bd.SetValue(Border.BorderThicknessProperty, new Thickness(primary ? 0 : 1));
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(primary ? 16 : 8));
        bd.SetValue(Border.PaddingProperty, new Thickness(15, 0, 15, 0));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        bd.AppendChild(cp);
        btn.Template = new ControlTemplate(typeof(Button)) { VisualTree = bd };
        btn.Click += (s, e) => onClick();
        return btn;
    }

    private void BrowseExeFile()
    {
        var dlg = new OpenFileDialog
        {
            Title = "Selecionar aplicativo para iniciar com o Windows",
            Filter = "Executáveis e Atalhos (*.exe;*.lnk)|*.exe;*.lnk|Todos os arquivos (*.*)|*.*",
            DereferenceLinks = true
        };
        if (dlg.ShowDialog(this) != true) return;

        string path = dlg.FileName;
        if (!string.IsNullOrWhiteSpace(path))
        {
            _exeBox.Text = path;
            if (string.IsNullOrWhiteSpace(_nameBox.Text))
                _nameBox.Text = Path.GetFileNameWithoutExtension(path);
        }
    }

    private void ConfirmSelection()
    {
        string rawName = (_nameBox.Text ?? "").Trim();
        string rawExe = (_exeBox.Text ?? "").Trim().Trim('"');
        string rawArgs = (_argsBox.Text ?? "").Trim();

        if (string.IsNullOrWhiteSpace(rawExe) || !File.Exists(rawExe))
        {
            IgniteDialog.ShowWarning(this, _pal, "Selecione um aplicativo da lista ou informe um arquivo executável (.exe) existente.", "Ignite Pro • Inicialização");
            return;
        }
        if (string.IsNullOrWhiteSpace(rawName))
            rawName = Path.GetFileNameWithoutExtension(rawExe);

        string safeName = Regex.Replace(rawName, @"[^\w\s\-().]", "").Trim();
        if (string.IsNullOrWhiteSpace(safeName)) safeName = "AppInicializacao";

        SelectedEntryName = safeName;
        string baseCmd = string.IsNullOrWhiteSpace(rawArgs) ? $"\"{rawExe}\"" : $"\"{rawExe}\" {rawArgs}";
        // Always return the clean real-app command line; Engine.SetStartupAppEntry creates a native
        // Windows .lnk (WindowStyle=7) for Segundo Plano so Task Manager ALWAYS shows the real app!
        SelectedCommandLine = StartupModeHelper.ToNormalWindowCommand(baseCmd);
        Confirmed = true;
        Close();
    }

    private async Task LoadShortcutsAsync()
    {
        try
        {
            _allApps = await Task.Run(() => DiscoverLaunchableShortcuts());
            _statusLbl.Text = _allApps.Count > 0
                ? $"{_allApps.Count} aplicativo(s) prontos para adicionar com 1 clique"
                : "Nenhum atalho encontrado no Menu Iniciar. Use \"Procurar .exe…\" acima.";
            RenderList();
        }
        catch (Exception ex)
        {
            _statusLbl.Text = "Use \"Procurar .exe…\" acima (" + ex.Message + ")";
        }
    }

    private void RenderList()
    {
        if (_listBox == null) return;
        _listBox.Items.Clear();
        string q = (_searchBox?.Text ?? "").Trim();
        var filtered = _allApps.Where(a => string.IsNullOrEmpty(q) || a.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 || a.ExePath.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0).Take(60).ToList();

        foreach (var app in filtered)
        {
            var row = new Grid { Margin = new Thickness(4, 3, 4, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var ico = AppIconExtractor.GetIcon(string.IsNullOrEmpty(app.IconPath) ? app.ExePath : app.IconPath);
            UIElement iconEl = ico != null
                ? (UIElement)new Image { Source = ico, Width = 20, Height = 20, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left }
                : VectorIcons.Create("apps", _pal.Accent, 16);
            row.Children.Add(iconEl);

            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(new TextBlock { Text = app.Name, Foreground = _pal.TextPrimary, FontSize = 12, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            sp.Children.Add(new TextBlock { Text = app.ExePath, Foreground = _pal.TextMuted, FontSize = 10, TextTrimming = TextTrimming.CharacterEllipsis });
            Grid.SetColumn(sp, 1);
            row.Children.Add(sp);

            _listBox.Items.Add(new ListBoxItem { Content = row, Tag = app, Padding = new Thickness(4, 3, 4, 3) });
        }
    }

    private static IEnumerable<string> SafeEnumerateLnkFiles(string root)
    {
        var stack = new Stack<string>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            string dir = stack.Pop();
            string[] files = null;
            try { files = Directory.GetFiles(dir, "*.lnk"); } catch { }
            if (files != null)
            {
                foreach (var f in files) yield return f;
            }
            string[] subdirs = null;
            try { subdirs = Directory.GetDirectories(dir); } catch { }
            if (subdirs != null)
            {
                foreach (var sd in subdirs)
                {
                    try
                    {
                        if ((File.GetAttributes(sd) & FileAttributes.ReparsePoint) == 0)
                            stack.Push(sd);
                    }
                    catch { }
                }
            }
        }
    }

    public static List<LaunchableAppShortcut> DiscoverLaunchableShortcuts()
    {
        var results = new List<LaunchableAppShortcut>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var roots = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Programs"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs"),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
        };

        Type shellType = Type.GetTypeFromProgID("WScript.Shell");
        dynamic shell = null;
        if (shellType != null)
        {
            try { shell = Activator.CreateInstance(shellType); } catch { }
        }

        if (shell != null)
        {
            foreach (var root in roots.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) continue;

                foreach (var lnk in SafeEnumerateLnkFiles(root))
                {
                    try
                    {
                        string name = Path.GetFileNameWithoutExtension(lnk);
                        if (string.IsNullOrWhiteSpace(name)) continue;
                        string nl = name.ToLowerInvariant();
                        if (nl.Contains("desinstalar") || nl.Contains("uninstall") || nl.Contains("readme") || nl.Contains("leia-me") || nl.Contains("help") || nl.Contains("manual") || nl.Contains("ignite pro"))
                            continue;

                        dynamic sc = shell.CreateShortcut(lnk);
                        string target = Convert.ToString(sc.TargetPath) ?? "";
                        string args = Convert.ToString(sc.Arguments) ?? "";
                        string iconLoc = Convert.ToString(sc.IconLocation) ?? "";

                        if (string.IsNullOrWhiteSpace(target) || !target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(target))
                            continue;

                        string exeLow = Path.GetFileName(target).ToLowerInvariant();
                        if (exeLow.StartsWith("unins") || exeLow == "msiexec.exe" || exeLow == "cmd.exe" || exeLow == "powershell.exe" || exeLow == "rundll32.exe")
                            continue;

                        if (!seen.Add(name)) continue;

                        string resolvedIcon = (!string.IsNullOrWhiteSpace(iconLoc) && !iconLoc.StartsWith(",")) ? iconLoc : target;
                        results.Add(new LaunchableAppShortcut
                        {
                            Name = name,
                            ExePath = target,
                            Arguments = args.Trim(),
                            IconPath = resolvedIcon
                        });
                    }
                    catch { }
                }
            }
            try { Marshal.ReleaseComObject(shell); } catch { }
        }

        // Also enrich with installed Desktop apps that expose a direct .exe path
        try
        {
            foreach (var app in AppUninstaller.DiscoverAllApps())
            {
                if (app.Kind != "Desktop" || app.IsProtected || string.IsNullOrWhiteSpace(app.IconSourcePath)) continue;
                string cleanExe = app.IconSourcePath.Trim().Trim('"');
                int comma = cleanExe.LastIndexOf(',');
                if (comma > 2) cleanExe = cleanExe.Substring(0, comma).Trim().Trim('"');
                if (!cleanExe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(cleanExe)) continue;
                string exeLow = Path.GetFileName(cleanExe).ToLowerInvariant();
                if (exeLow.StartsWith("unins") || exeLow == "msiexec.exe" || exeLow.Contains("setup")) continue;
                if (!seen.Add(app.Name)) continue;

                results.Add(new LaunchableAppShortcut
                {
                    Name = app.Name,
                    ExePath = cleanExe,
                    Arguments = "",
                    IconPath = cleanExe
                });
            }
        }
        catch { }

        return results.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
