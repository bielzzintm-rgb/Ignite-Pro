using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

public class DriverInstallRowState
{
    public string Title { get; set; } = "";
    public string Meta { get; set; } = "";
    public string Phase { get; set; } = "Aguardando"; // Aguardando, Baixando, Instalando, Concluído, Falhou
    public string Detail { get; set; } = "Na fila";
}

/// <summary>
/// Themed in-app modal showing real-time, driver-by-driver download and installation progress
/// (exact driver currently being installed, progress bar X/Y, and per-driver live status).
/// </summary>
public class DriverInstallProgressWindow : Window
{
    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private readonly ThemePalette _pal;
    private readonly List<DriverInstallRowState> _rows;
    private readonly bool _previewOnly;

    private TextBlock _headlineText;
    private TextBlock _currentDriverText;
    private TextBlock _stepMetaText;
    private ProgressBar _progressBar;
    private StackPanel _listHost;
    private Button _closeBtnFooter;
    private bool _finished;

    public bool CompletedAny { get; private set; }

    public DriverInstallProgressWindow(Window owner, ThemePalette palette, List<PendingWhqlDriverUpdate> updates, bool previewOnly = false)
    {
        _pal = palette ?? ThemePalette.Create(AppTheme.Dark);
        _previewOnly = previewOnly;
        if (owner != null && owner.IsVisible) Owner = owner;

        _rows = (updates ?? new List<PendingWhqlDriverUpdate>())
            .Select(u => new DriverInstallRowState
            {
                Title = u.Title,
                Meta = $"{u.DriverManufacturer} • {u.DriverClass} • {u.SizeMB:F1} MB",
                Phase = "Aguardando",
                Detail = "Na fila"
            }).ToList();

        Title = "Ignite Pro • Instalando Drivers (WHQL)";
        Width = 640;
        Height = 490;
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

        BuildUi();
        if (_previewOnly)
        {
            ApplyPreviewState();
        }
        else
        {
            Loaded += async (s, e) => await RunRealInstallAsync();
        }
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
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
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

        var hGrid = new Grid();
        hGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        hGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var hl = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        hl.Children.Add(VectorIcons.CreateLogo(17));
        hl.Children.Add(new TextBlock
        {
            Text = "Instalador Oficial de Drivers WHQL — Progresso ao Vivo",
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
        xBtn.Click += (s, e) => { if (_finished || _previewOnly) Close(); };
        Grid.SetColumn(xBtn, 1);
        hGrid.Children.Add(xBtn);
        hdr.Child = hGrid;
        Grid.SetRow(hdr, 0);
        root.Children.Add(hdr);

        // Live Current-Driver Status Card
        var statusCardSp = new StackPanel();
        var topRow = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _headlineText = new TextBlock
        {
            Text = "Preparando instalação dos drivers pendentes…",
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
        statusCardSp.Children.Add(topRow);

        _currentDriverText = new TextBlock
        {
            Text = _rows.FirstOrDefault()?.Title ?? "Aguardando autorização UAC…",
            Foreground = _pal.TextPrimary,
            FontSize = 15,
            FontWeight = FontWeights.Bold,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 0, 0, 10)
        };
        statusCardSp.Children.Add(_currentDriverText);

        _progressBar = new ProgressBar
        {
            Height = 8,
            Minimum = 0,
            Maximum = Math.Max(1, _rows.Count),
            Value = 0,
            Foreground = _pal.PrimaryGrad,
            Background = _pal.TrackBg,
            BorderThickness = new Thickness(0)
        };
        statusCardSp.Children.Add(_progressBar);

        var statusCard = new Border
        {
            Background = _pal.CardBg,
            BorderBrush = _pal.Accent,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(15, 12, 15, 12),
            Margin = new Thickness(16, 14, 16, 10),
            Child = statusCardSp
        };
        Grid.SetRow(statusCard, 1);
        root.Children.Add(statusCard);

        // Per-Driver Live Queue List
        _listHost = new StackPanel();
        var listScroll = new ScrollViewer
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
            Padding = new Thickness(12, 8, 12, 8),
            Margin = new Thickness(16, 0, 16, 12),
            Child = listScroll
        };
        Grid.SetRow(listCard, 2);
        root.Children.Add(listCard);

        // Footer
        var footer = new Border
        {
            Background = _pal.SubSurfaceBg,
            BorderBrush = _pal.Divider,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(16, 10, 16, 10)
        };
        var fGrid = new Grid();
        fGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        fGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        fGrid.Children.Add(new TextBlock
        {
            Text = "Drivers assinados WHQL via Microsoft Windows Update Agent.",
            Foreground = _pal.TextMuted,
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center
        });

        _closeBtnFooter = new Button
        {
            Content = "Instalando…",
            Height = 32,
            MinWidth = 116,
            Foreground = Brushes.White,
            FontSize = 12,
            FontWeight = FontWeights.Bold,
            IsEnabled = false,
            Cursor = Cursors.Arrow
        };
        var bd = new FrameworkElementFactory(typeof(Border));
        bd.SetValue(Border.BackgroundProperty, _pal.PrimaryGrad);
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(16));
        bd.SetValue(Border.PaddingProperty, new Thickness(16, 0, 16, 0));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        bd.AppendChild(cp);
        _closeBtnFooter.Template = new ControlTemplate(typeof(Button)) { VisualTree = bd };
        _closeBtnFooter.Click += (s, e) => Close();
        Grid.SetColumn(_closeBtnFooter, 1);
        fGrid.Children.Add(_closeBtnFooter);
        footer.Child = fGrid;
        Grid.SetRow(footer, 3);
        root.Children.Add(footer);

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

            var g = new Grid { Margin = new Thickness(2, 4, 2, 4) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            string iconKey = r.Phase == "Concluído" ? "check"
                           : r.Phase == "Falhou" ? "error"
                           : (r.Phase == "Baixando" || r.Phase == "Instalando") ? "download"
                           : "driver";
            Brush iconBrush = r.Phase == "Concluído" ? ThemePalette.B("#22C55E")
                            : r.Phase == "Falhou" ? ThemePalette.B("#EF4444")
                            : (r.Phase == "Baixando" || r.Phase == "Instalando") ? _pal.Accent
                            : _pal.TextMuted;

            var ico = VectorIcons.Create(iconKey, iconBrush, 16);
            ico.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            g.Children.Add(ico);

            var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 10, 0) };
            mid.Children.Add(new TextBlock { Text = r.Title, Foreground = _pal.TextPrimary, FontSize = 12, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            mid.Children.Add(new TextBlock { Text = r.Meta, Foreground = _pal.TextMuted, FontSize = 10.5, TextTrimming = TextTrimming.CharacterEllipsis });
            Grid.SetColumn(mid, 1);
            g.Children.Add(mid);

            var statusPill = new Border
            {
                Background = _pal.SubSurfaceBg,
                BorderBrush = iconBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(9, 3, 9, 3),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = r.Detail, Foreground = iconBrush, FontSize = 10.5, FontWeight = FontWeights.SemiBold }
            };
            Grid.SetColumn(statusPill, 2);
            g.Children.Add(statusPill);

            _listHost.Children.Add(g);
        }
    }

    private void ApplyPreviewState()
    {
        if (_rows.Count >= 3)
        {
            _rows[0].Phase = "Concluído"; _rows[0].Detail = "Instalado ✓";
            _rows[1].Phase = "Instalando"; _rows[1].Detail = "Instalando agora…";
            _rows[2].Phase = "Aguardando"; _rows[2].Detail = "Na fila";
        }
        _headlineText.Text = "INSTALANDO AGORA (2 de 3) • Aplicando pacote oficial WHQL…";
        _currentDriverText.Text = _rows.Count > 1 ? _rows[1].Title : "Driver WHQL";
        _stepMetaText.Text = "1 concluído • 2 de 3";
        _progressBar.Maximum = Math.Max(1, _rows.Count);
        _progressBar.Value = 1.6;
        RenderRows();
    }

    private async Task RunRealInstallAsync()
    {
        string logPath = Path.Combine(Path.GetTempPath(), "IgnitePro_WHQL_Prog_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".log");
        Process proc;
        try
        {
            _headlineText.Text = "Aguardando autorização UAC do Windows…";
            _progressBar.IsIndeterminate = true;
            proc = DriverManager.LaunchTrackedWhqlInstallElevated(logPath);
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            _progressBar.IsIndeterminate = false;
            _headlineText.Text = "Autorização UAC cancelada.";
            _currentDriverText.Text = "Nenhum driver foi alterado.";
            FinishModal();
            return;
        }
        catch (Exception ex)
        {
            _progressBar.IsIndeterminate = false;
            _headlineText.Text = "Erro ao iniciar instalador WHQL";
            _currentDriverText.Text = ex.Message;
            FinishModal();
            return;
        }

        int processedLines = 0;
        while (proc != null && !proc.HasExited)
        {
            ProcessLogLines(logPath, ref processedLines);
            await Task.Delay(300);
        }
        await Task.Delay(250);
        ProcessLogLines(logPath, ref processedLines);

        try { if (File.Exists(logPath)) File.Delete(logPath); } catch { }

        _progressBar.IsIndeterminate = false;
        _progressBar.Value = _progressBar.Maximum;
        if (!_finished)
        {
            _headlineText.Text = "Instalação de drivers WHQL finalizada!";
            _currentDriverText.Text = "Todos os drivers da fila foram processados.";
            FinishModal();
        }
    }

    private void ProcessLogLines(string logPath, ref int seenCount)
    {
        if (!File.Exists(logPath)) return;
        string[] lines;
        try { lines = File.ReadAllLines(logPath, Encoding.UTF8); }
        catch { return; }

        if (lines.Length <= seenCount) return;
        for (int i = seenCount; i < lines.Length; i++)
        {
            string line = lines[i]?.Trim() ?? "";
            if (string.IsNullOrEmpty(line)) continue;
            var parts = line.Split('|');
            if (parts.Length < 2) continue;

            if (parts[0] == "STAGE" && parts.Length >= 3)
            {
                _headlineText.Text = parts[2];
                _progressBar.IsIndeterminate = true;
            }
            else if (parts[0] == "ITEM" && parts.Length >= 6 && int.TryParse(parts[1], out int idx) && int.TryParse(parts[2], out int tot))
            {
                _progressBar.IsIndeterminate = false;
                _progressBar.Maximum = Math.Max(1, tot);
                string phase = parts[3];
                string title = parts[4];
                string detail = parts[5];

                var targetRow = _rows.FirstOrDefault(r => string.Equals(r.Title, title, StringComparison.OrdinalIgnoreCase))
                                ?? (idx - 1 >= 0 && idx - 1 < _rows.Count ? _rows[idx - 1] : null);

                if (phase == "DOWNLOAD")
                {
                    _headlineText.Text = $"BAIXANDO DRIVER ({idx} de {tot})";
                    _currentDriverText.Text = title;
                    _stepMetaText.Text = $"Baixando {idx} de {tot}";
                    _progressBar.Value = Math.Max(0, idx - 0.7);
                    if (targetRow != null) { targetRow.Phase = "Baixando"; targetRow.Detail = "Baixando…"; }
                }
                else if (phase == "INSTALL")
                {
                    _headlineText.Text = $"INSTALANDO AGORA ({idx} de {tot})";
                    _currentDriverText.Text = title;
                    _stepMetaText.Text = $"Instalando {idx} de {tot}";
                    _progressBar.Value = Math.Max(0, idx - 0.35);
                    if (targetRow != null) { targetRow.Phase = "Instalando"; targetRow.Detail = "Instalando agora…"; }
                }
                else if (phase == "DONE")
                {
                    CompletedAny = true;
                    _progressBar.Value = idx;
                    _stepMetaText.Text = $"{idx} de {tot} concluído(s)";
                    if (targetRow != null) { targetRow.Phase = "Concluído"; targetRow.Detail = "Instalado ✓"; }
                }
                else if (phase == "FAIL")
                {
                    _progressBar.Value = idx;
                    if (targetRow != null) { targetRow.Phase = "Falhou"; targetRow.Detail = detail; }
                }
                RenderRows();
            }
            else if (parts[0] == "FINISH" && parts.Length >= 3)
            {
                _progressBar.IsIndeterminate = false;
                _progressBar.Value = _progressBar.Maximum;
                _headlineText.Text = parts[1] == "OK" ? "CONCLUÍDO COM SUCESSO" : "FINALIZADO COM OBSERVAÇÕES";
                _currentDriverText.Text = parts[2];
                FinishModal();
            }
        }
        seenCount = lines.Length;
    }

    private void FinishModal()
    {
        _finished = true;
        _closeBtnFooter.Content = "Concluir e Fechar";
        _closeBtnFooter.IsEnabled = true;
        _closeBtnFooter.Cursor = Cursors.Hand;
    }
}
