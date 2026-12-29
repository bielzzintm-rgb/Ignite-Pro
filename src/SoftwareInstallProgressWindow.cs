using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

public class SoftwareInstallRowState
{
    public CuratedSoftwareItem Item { get; set; }
    public string Phase { get; set; } = "Aguardando"; // Aguardando, Instalando, Concluído, Portal aberto, Já instalado, Falhou
    public string Detail { get; set; } = "Na fila";
}

/// <summary>
/// Sleek frameless modal showing live item-by-item download & installation progress for selected
/// programs and runtimes via Microsoft's official `winget` CLI (hidden, zero console windows!).
/// </summary>
public class SoftwareInstallProgressWindow : Window
{
    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private readonly ThemePalette _pal;
    private readonly List<SoftwareInstallRowState> _rows;
    private readonly bool _previewOnly;
    private readonly CancellationTokenSource _cts = new CancellationTokenSource();

    private TextBlock _headlineText;
    private TextBlock _currentItemText;
    private TextBlock _stepMetaText;
    private ProgressBar _progressBar;
    private StackPanel _listHost;
    private Button _cancelOrCloseBtn;
    private bool _finished;

    public int InstalledCount { get; private set; }

    public SoftwareInstallProgressWindow(Window owner, ThemePalette palette, List<CuratedSoftwareItem> items, bool previewOnly = false)
    {
        _pal = palette ?? ThemePalette.Create(AppTheme.Dark);
        _previewOnly = previewOnly;
        if (owner != null && owner.IsVisible) Owner = owner;

        _rows = (items ?? new List<CuratedSoftwareItem>())
            .Select(i => new SoftwareInstallRowState { Item = i, Phase = "Aguardando", Detail = "Na fila" })
            .ToList();

        Title = "Ignite Pro • Instalando Programas & Runtimes";
        Width = 650;
        Height = 500;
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
            Text = "Instalador Oficial (winget) — Progresso ao Vivo",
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
        xBtn.Click += (s, e) => { if (_finished || _previewOnly) Close(); else _cts.Cancel(); };
        Grid.SetColumn(xBtn, 1);
        hGrid.Children.Add(xBtn);
        hdr.Child = hGrid;
        Grid.SetRow(hdr, 0);
        root.Children.Add(hdr);

        // Live Current Item Card
        var statusSp = new StackPanel();
        var topRow = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _headlineText = new TextBlock
        {
            Text = "Preparando instalação silenciosa via catálogo oficial Microsoft winget…",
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
            Margin = new Thickness(0, 0, 0, 10)
        };
        statusSp.Children.Add(_currentItemText);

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
        statusSp.Children.Add(_progressBar);

        var statusCard = new Border
        {
            Background = _pal.CardBg,
            BorderBrush = _pal.Accent,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(15, 12, 15, 12),
            Margin = new Thickness(16, 14, 16, 10),
            Child = statusSp
        };
        Grid.SetRow(statusCard, 1);
        root.Children.Add(statusCard);

        // Queue List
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
            Padding = new Thickness(12, 8, 12, 8),
            Margin = new Thickness(16, 0, 16, 12),
            Child = scroll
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
            Text = "Fontes 100% oficiais (Microsoft winget e sites dos fabricantes) — sem anúncios ou extras.",
            Foreground = _pal.TextMuted,
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center
        });

        _cancelOrCloseBtn = MakeFooterBtn("Cancelar Fila", () =>
        {
            if (_finished || _previewOnly) Close();
            else
            {
                _cts.Cancel();
                _cancelOrCloseBtn.Content = "Cancelando…";
                _cancelOrCloseBtn.IsEnabled = false;
            }
        });
        Grid.SetColumn(_cancelOrCloseBtn, 1);
        fGrid.Children.Add(_cancelOrCloseBtn);
        footer.Child = fGrid;
        Grid.SetRow(footer, 3);
        root.Children.Add(footer);

        RenderRows();
    }

    private Button MakeFooterBtn(string text, Action onClick)
    {
        var btn = new Button
        {
            Content = text,
            Height = 32,
            Foreground = Brushes.White,
            FontSize = 12,
            FontWeight = FontWeights.Bold,
            Cursor = Cursors.Hand
        };
        var bd = new FrameworkElementFactory(typeof(Border));
        bd.SetValue(Border.BackgroundProperty, _pal.PrimaryGrad);
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(16));
        bd.SetValue(Border.PaddingProperty, new Thickness(18, 0, 18, 0));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        bd.AppendChild(cp);
        btn.Template = new ControlTemplate(typeof(Button)) { VisualTree = bd };
        btn.Click += (s, e) => onClick();
        return btn;
    }

    private void ApplyPreviewState()
    {
        if (_rows.Count >= 1) { _rows[0].Phase = "Concluído"; _rows[0].Detail = "Instalado com sucesso"; }
        if (_rows.Count >= 2) { _rows[1].Phase = "Instalando"; _rows[1].Detail = "Baixando e instalando pacote oficial…"; }
        if (_rows.Count >= 3) { _rows[2].Phase = "Aguardando"; _rows[2].Detail = "Próximo na fila"; }

        _headlineText.Text = "Instalando programa 2 de " + _rows.Count + "…";
        _currentItemText.Text = _rows.Count >= 2 ? _rows[1].Item.Name : (_rows.FirstOrDefault()?.Item?.Name ?? "");
        _stepMetaText.Text = $"1 de {_rows.Count} concluído(s)";
        _progressBar.Value = 1.4;
        _cancelOrCloseBtn.Content = "Concluir";
        RenderRows();
    }

    private void RenderRows()
    {
        _listHost.Children.Clear();
        bool first = true;
        foreach (var r in _rows)
        {
            if (!first) _listHost.Children.Add(new Border { Height = 1, Background = _pal.Divider, Margin = new Thickness(0, 5, 0, 5) });
            first = false;

            var g = new Grid { Margin = new Thickness(2, 3, 2, 3) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = new StackPanel();
            left.Children.Add(new TextBlock { Text = r.Item.Name, Foreground = _pal.TextPrimary, FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            left.Children.Add(new TextBlock { Text = $"{r.Item.Vendor} • {r.Detail}", Foreground = _pal.TextMuted, FontSize = 10.5, Margin = new Thickness(0, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
            g.Children.Add(left);

            Brush pillFg = r.Phase == "Concluído" || r.Phase == "Já instalado" || r.Phase == "Portal aberto" ? ThemePalette.B("#22C55E")
                         : r.Phase == "Instalando" ? _pal.Accent
                         : r.Phase == "Falhou" ? ThemePalette.B("#EF4444")
                         : _pal.TextMuted;

            var badge = new Border
            {
                Background = _pal.SubSurfaceBg,
                BorderBrush = pillFg,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(10, 3, 10, 3),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0),
                Child = new TextBlock { Text = r.Phase, Foreground = pillFg, FontSize = 10.5, FontWeight = FontWeights.Bold }
            };
            Grid.SetColumn(badge, 1);
            g.Children.Add(badge);
            _listHost.Children.Add(g);
        }
    }

    private async Task RunRealInstallAsync()
    {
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

            row.Phase = "Instalando";
            row.Detail = item.IsDirectVendorInstaller
                ? $"Localizando instalador oficial mais recente ({item.Vendor})…"
                : item.IsWebPortalOnly
                    ? "Abrindo portal oficial do fabricante…"
                    : "Baixando e instalando via Microsoft winget…";
            _headlineText.Text = $"Processando {i + 1} de {_rows.Count}…";
            _currentItemText.Text = item.Name;
            _stepMetaText.Text = $"{done} de {_rows.Count} concluído(s)";
            _progressBar.Value = i + 0.25;
            RenderRows();

            // Direct Official Vendor Installer Download & Launch (AMD Adrenalin / NVIDIA App — zero browser!)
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

            if (item.IsWebPortalOnly)
            {
                try
                {
                    Process.Start(new ProcessStartInfo(item.OfficialUrl) { UseShellExecute = true });
                    row.Phase = "Portal aberto";
                    row.Detail = "Página oficial aberta no navegador";
                    InstalledCount++;
                }
                catch (Exception ex)
                {
                    row.Phase = "Falhou";
                    row.Detail = ex.Message;
                }
                done++;
                _progressBar.Value = done;
                RenderRows();
                continue;
            }

            if (string.IsNullOrWhiteSpace(wingetExe))
            {
                if (!string.IsNullOrWhiteSpace(item.OfficialUrl))
                {
                    try { Process.Start(new ProcessStartInfo(item.OfficialUrl) { UseShellExecute = true }); } catch { }
                    row.Phase = "Portal aberto";
                    row.Detail = "winget indisponível; site oficial aberto";
                }
                else
                {
                    row.Phase = "Falhou";
                    row.Detail = "Gerenciador de pacotes 'winget' não encontrado neste Windows.";
                }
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
                if (totalSub > 1)
                {
                    row.Detail = $"Pacote {subIdx + 1}/{totalSub}: {pkgId}…";
                    RenderRows();
                }

                var (rc, output) = await Task.Run(() => RunWingetInstall(wingetExe, pkgId));
                // 0 = installed cleanly; -1978335189 (0x8A15002B) = already installed & up to date
                if (rc == 0)
                {
                    okSub++;
                }
                else if (rc == -1978335189 ||
                         output.IndexOf("already installed", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         output.IndexOf("já instalado", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         output.IndexOf("No applicable update", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    alreadySub++;
                }
                else
                {
                    lastErr = $"Código {rc}";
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
                row.Detail = okSub > 0
                    ? (totalSub > 1 ? $"{okSub} pacote(s) instalado(s), {alreadySub} já atualizado(s)" : "Instalado com sucesso via winget")
                    : "Já estava instalado e atualizado neste PC";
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
        _headlineText.Text = _cts.IsCancellationRequested
            ? "Fila interrompida pelo usuário."
            : $"Instalação concluída — {InstalledCount} de {_rows.Count} item(ns) prontos!";
        _currentItemText.Text = "Você já pode fechar esta janela.";
        _cancelOrCloseBtn.Content = "Concluir";
        _cancelOrCloseBtn.IsEnabled = true;
        RenderRows();
    }

    private async Task<bool> RunDirectVendorInstallerAsync(SoftwareInstallRowState row, CuratedSoftwareItem item, int rowIndex)
    {
        try
        {
            var (dlUrl, referer) = await SoftwareCatalogEngine.ResolveDirectVendorInstallerUrlAsync(item.DirectDownloadResolver);
            if (string.IsNullOrWhiteSpace(dlUrl) || !SoftwareCatalogEngine.IsTrustedVendorInstallerUrl(dlUrl))
            {
                row.Phase = "Falhou";
                row.Detail = $"Não foi possível localizar o link direto oficial na {item.Vendor}. Verifique sua internet.";
                return false;
            }

            string dir = Path.Combine(Path.GetTempPath(), "IgnitePro_Installers");
            Directory.CreateDirectory(dir);
            string fileName = Path.GetFileName(new Uri(dlUrl).AbsolutePath);
            if (string.IsNullOrWhiteSpace(fileName) || !fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                fileName = item.Id + "_official_setup.exe";
            string destPath = Path.Combine(dir, fileName);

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
                        row.Detail = $"Servidor {item.Vendor} retornou HTTP {(int)resp.StatusCode}.";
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
                            if (lastUi.ElapsedMilliseconds >= 180)
                            {
                                lastUi.Restart();
                                double mb = downloaded / (1024.0 * 1024.0);
                                if (totalBytes.HasValue && totalBytes.Value > 0)
                                {
                                    double totMb = totalBytes.Value / (1024.0 * 1024.0);
                                    double frac = Math.Min(0.95, (double)downloaded / totalBytes.Value);
                                    row.Detail = $"Baixando instalador oficial: {mb:F1} / {totMb:F1} MB…";
                                    _progressBar.Value = rowIndex + frac;
                                }
                                else
                                {
                                    row.Detail = $"Baixando instalador oficial: {mb:F1} MB…";
                                }
                                RenderRows();
                            }
                        }
                    }
                }
            }

            // Basic PE executable sanity check ("MZ" header + non-empty)
            var fi = new FileInfo(destPath);
            if (!fi.Exists || fi.Length < 1024 * 256)
            {
                row.Phase = "Falhou";
                row.Detail = "Arquivo baixado incompleto ou bloqueado.";
                return false;
            }
            using (var fs = File.OpenRead(destPath))
            {
                if (fs.ReadByte() != 'M' || fs.ReadByte() != 'Z')
                {
                    row.Phase = "Falhou";
                    row.Detail = "Assinatura PE inválida no download oficial.";
                    return false;
                }
            }

            row.Detail = $"Iniciando instalador oficial ({fileName})…";
            RenderRows();
            Process.Start(new ProcessStartInfo(destPath) { UseShellExecute = true });
            row.Phase = "Concluído";
            row.Detail = "Baixado e aberto automaticamente (instalador oficial)";
            return true;
        }
        catch (OperationCanceledException)
        {
            row.Phase = "Cancelado";
            row.Detail = "Download cancelado pelo usuário";
            return false;
        }
        catch (Exception ex)
        {
            row.Phase = "Falhou";
            row.Detail = ex.Message;
            return false;
        }
    }

    private static (int exitCode, string output) RunWingetInstall(string wingetExe, string pkgId)
    {
        try
        {
            string args = SoftwareCatalogEngine.BuildWingetInstallArgs(pkgId);
            var psi = new ProcessStartInfo(wingetExe, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using (var p = Process.Start(psi))
            {
                if (p == null) return (-1, "Não foi possível iniciar o winget.");
                var stdout = p.StandardOutput.ReadToEndAsync();
                var stderr = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(300000)) // 5 min per package max
                {
                    try { p.Kill(); } catch { }
                    return (-2, "Tempo limite excedido.");
                }
                return (p.ExitCode, (stdout.Result ?? "") + "\n" + (stderr.Result ?? ""));
            }
        }
        catch (Exception ex)
        {
            return (-1, ex.Message);
        }
    }
}
