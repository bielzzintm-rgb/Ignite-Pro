using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

public enum IgniteDialogKind
{
    Info,
    Success,
    Warning,
    Error,
    Confirm
}

/// <summary>
/// Native themed in-app modal pop-up replacing Windows MessageBox.Show across the entire app.
/// Automatically adapts to Escuro, Claro, and Modo Gamer (Vermelho) palettes.
/// </summary>
public class IgniteDialog : Window
{
    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private readonly ThemePalette _pal;
    public bool Confirmed { get; private set; }

    public IgniteDialog(
        Window owner,
        ThemePalette palette,
        IgniteDialogKind kind,
        string title,
        string message,
        string primaryButtonText = "Entendi",
        string secondaryButtonText = null,
        bool dangerPrimary = false)
    {
        _pal = palette ?? ThemePalette.Create(AppTheme.Dark);
        if (owner != null && owner.IsVisible) Owner = owner;

        Title = string.IsNullOrWhiteSpace(title) ? "Ignite Pro" : title;
        Width = 490;
        SizeToContent = SizeToContent.Height;
        MaxHeight = 520;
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
                int pref = 2; // DWMWCP_ROUND
                DwmSetWindowAttribute(hwnd, 33, ref pref, sizeof(int));
            }
            catch { }
        };

        KeyDown += (s, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Confirmed = false;
                Close();
            }
            else if (e.Key == Key.Enter && string.IsNullOrEmpty(secondaryButtonText))
            {
                Confirmed = true;
                Close();
            }
        };

        BuildDialogUi(kind, Title, message, primaryButtonText, secondaryButtonText, dangerPrimary);
    }

    private void BuildDialogUi(
        IgniteDialogKind kind,
        string title,
        string message,
        string primaryText,
        string secondaryText,
        bool dangerPrimary)
    {
        Brush toneBrush;
        Brush toneBg;
        string iconKey;

        switch (kind)
        {
            case IgniteDialogKind.Success:
                toneBrush = ThemePalette.B("#22C55E");
                toneBg = ThemePalette.B("#1F22C55E");
                iconKey = "check";
                break;
            case IgniteDialogKind.Warning:
                toneBrush = ThemePalette.B("#F59E0B");
                toneBg = ThemePalette.B("#1FF59E0B");
                iconKey = "warning";
                break;
            case IgniteDialogKind.Error:
                toneBrush = ThemePalette.B("#EF4444");
                toneBg = ThemePalette.B("#1FEF4444");
                iconKey = "error";
                break;
            case IgniteDialogKind.Confirm:
                toneBrush = dangerPrimary ? ThemePalette.B("#EF4444") : _pal.Accent;
                toneBg = dangerPrimary ? ThemePalette.B("#1FEF4444") : _pal.NavActiveBg;
                iconKey = dangerPrimary ? "warning" : "question";
                break;
            default:
                toneBrush = _pal.Accent;
                toneBg = _pal.NavActiveBg;
                iconKey = "info";
                break;
        }

        var frame = new Border
        {
            Background = _pal.WindowBg,
            BorderBrush = toneBrush,
            BorderThickness = new Thickness(1.3)
        };
        Content = frame;

        var root = new StackPanel();
        frame.Child = root;

        // Custom Draggable Header
        var hdr = new Border
        {
            Background = _pal.TitleBarBg,
            BorderBrush = _pal.Divider,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(14, 9, 10, 9)
        };
        hdr.MouseLeftButtonDown += (s, e) => { try { DragMove(); } catch { } };

        var hdrGrid = new Grid();
        hdrGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        hdrGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var hdrLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        hdrLeft.Children.Add(VectorIcons.CreateLogo(17));
        hdrLeft.Children.Add(new TextBlock
        {
            Text = title,
            Foreground = _pal.TextPrimary,
            FontSize = 12.5,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
        hdrGrid.Children.Add(hdrLeft);

        var closeBtn = new Button
        {
            Content = "✕",
            Width = 26,
            Height = 24,
            Background = Brushes.Transparent,
            Foreground = _pal.TextMuted,
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
            FontSize = 11.5
        };
        var closeTpl = new ControlTemplate(typeof(Button));
        var closeBd = new FrameworkElementFactory(typeof(Border));
        closeBd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(BackgroundProperty));
        closeBd.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
        var closeCp = new FrameworkElementFactory(typeof(ContentPresenter));
        closeCp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        closeCp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        closeBd.AppendChild(closeCp);
        closeTpl.VisualTree = closeBd;
        closeBtn.Template = closeTpl;
        closeBtn.MouseEnter += (s, e) => { closeBtn.Background = ThemePalette.B("#E81123"); closeBtn.Foreground = Brushes.White; };
        closeBtn.MouseLeave += (s, e) => { closeBtn.Background = Brushes.Transparent; closeBtn.Foreground = _pal.TextMuted; };
        closeBtn.Click += (s, e) => { Confirmed = false; Close(); };
        Grid.SetColumn(closeBtn, 1);
        hdrGrid.Children.Add(closeBtn);
        hdr.Child = hdrGrid;
        root.Children.Add(hdr);

        // Main Message Body
        var bodyGrid = new Grid { Margin = new Thickness(18, 16, 18, 14) };
        bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var badge = new Border
        {
            Width = 42,
            Height = 42,
            CornerRadius = new CornerRadius(21),
            Background = toneBg,
            BorderBrush = toneBrush,
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 2, 14, 0),
            Child = VectorIcons.Create(iconKey, toneBrush, 20)
        };
        bodyGrid.Children.Add(badge);

        var msgScroll = new ScrollViewer
        {
            MaxHeight = 320,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = new TextBlock
            {
                Text = message ?? "",
                Foreground = _pal.TextPrimary,
                FontSize = 12.5,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 18.5
            }
        };
        Grid.SetColumn(msgScroll, 1);
        bodyGrid.Children.Add(msgScroll);
        root.Children.Add(bodyGrid);

        // Footer Action Bar
        var footer = new Border
        {
            Background = _pal.SubSurfaceBg,
            BorderBrush = _pal.Divider,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(16, 10, 16, 10)
        };
        var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };

        if (!string.IsNullOrEmpty(secondaryText))
        {
            var cancelBtn = MakeBtn(secondaryText, _pal.CardBg, _pal.Border, _pal.TextPrimary, false, () => { Confirmed = false; Close(); });
            cancelBtn.Margin = new Thickness(0, 0, 8, 0);
            btnRow.Children.Add(cancelBtn);
        }

        Brush primBg = dangerPrimary ? ThemePalette.B("#DC2626") : _pal.PrimaryGrad;
        var okBtn = MakeBtn(primaryText ?? "OK", primBg, Brushes.Transparent, Brushes.White, true, () => { Confirmed = true; Close(); });
        btnRow.Children.Add(okBtn);

        footer.Child = btnRow;
        root.Children.Add(footer);
    }

    private static Button MakeBtn(string text, Brush bg, Brush border, Brush fg, bool primary, Action onClick)
    {
        var btn = new Button
        {
            Content = text,
            Height = 32,
            MinWidth = 92,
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
        bd.SetValue(Border.PaddingProperty, new Thickness(16, 0, 16, 0));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        bd.AppendChild(cp);
        btn.Template = new ControlTemplate(typeof(Button)) { VisualTree = bd };
        btn.Click += (s, e) => onClick();
        return btn;
    }

    public static void ShowInfo(Window owner, ThemePalette pal, string message, string title = "Ignite Pro")
    {
        var d = new IgniteDialog(owner, pal, IgniteDialogKind.Info, title, message, "Entendi");
        d.ShowDialog();
    }

    public static void ShowSuccess(Window owner, ThemePalette pal, string message, string title = "Ignite Pro • Concluído")
    {
        var d = new IgniteDialog(owner, pal, IgniteDialogKind.Success, title, message, "Perfeito");
        d.ShowDialog();
    }

    public static void ShowWarning(Window owner, ThemePalette pal, string message, string title = "Ignite Pro • Atenção")
    {
        var d = new IgniteDialog(owner, pal, IgniteDialogKind.Warning, title, message, "Entendi");
        d.ShowDialog();
    }

    public static void ShowError(Window owner, ThemePalette pal, string message, string title = "Ignite Pro • Aviso")
    {
        var d = new IgniteDialog(owner, pal, IgniteDialogKind.Error, title, message, "Fechar");
        d.ShowDialog();
    }

    public static bool AskConfirm(Window owner, ThemePalette pal, string message, string title = "Ignite Pro • Confirmar", string confirmLabel = "Confirmar", string cancelLabel = "Cancelar", bool danger = false)
    {
        var d = new IgniteDialog(owner, pal, IgniteDialogKind.Confirm, title, message, confirmLabel, cancelLabel, danger);
        d.ShowDialog();
        return d.Confirmed;
    }
}
