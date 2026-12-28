using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using static Rules;

public class DebloatWizardItem
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string KindLabel { get; set; } = "App Opcional";
    public string IconKey { get; set; } = "broom";
    public string Description { get; set; } = "";
    public string VisualGuideTip { get; set; } = "";
    public Func<StepOutcome> ExecuteWork { get; set; }
}

public class DebloatWizardWindow : Window
{
    private readonly ThemePalette _pal;
    private readonly List<DebloatWizardItem> _items;
    private readonly bool _previewOnly;

    private int _index;
    private int _approvedCount;
    private int _rejectedCount;
    private int _failedCount;
    private bool _runningStep;
    private bool _autoApproveNext;
    private bool _currentItemApproved = true;
    private readonly List<string> _feedLines = new List<string>();

    private StackPanel _bodyHost;
    private TextBlock _stepCounterText;
    private ProgressBar _progressBar;
    private TextBlock _statsText;

    public bool AnyApplied => _approvedCount > 0;

    public DebloatWizardWindow(Window owner, ThemePalette palette, List<DebloatWizardItem> items, bool previewOnly = false)
    {
        Owner = owner;
        _pal = palette;
        _items = items ?? new List<DebloatWizardItem>();
        _previewOnly = previewOnly;

        Title = "Ignite Pro — Assistente Interativo de Debloat";
        Width = 660;
        Height = 520;
        WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = false;
        Background = _pal.WindowBg;
        FontFamily = new FontFamily("Segoe UI");
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;

        BuildShell();
        RenderCurrentStep();
    }

    private void BuildShell()
    {
        var frame = new Border
        {
            Background = _pal.WindowBg,
            BorderBrush = _pal.Accent,
            BorderThickness = new Thickness(1.5)
        };
        Content = frame;

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(42) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        frame.Child = root;

        // Custom Draggable Titlebar
        var tb = new Border
        {
            Background = _pal.TitleBarBg,
            BorderBrush = _pal.Divider,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(14, 0, 10, 0)
        };
        tb.MouseLeftButtonDown += (s, e) => { try { DragMove(); } catch { } };

        var tbGrid = new Grid();
        tbGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        tbGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var leftTitle = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        leftTitle.Children.Add(VectorIcons.CreateLogo(18));
        leftTitle.Children.Add(new TextBlock
        {
            Text = "Assistente Visual de Debloat • Revisão Passo a Passo",
            Foreground = _pal.TextPrimary,
            FontSize = 12.5,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(8, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
        _stepCounterText = new TextBlock
        {
            Foreground = _pal.Accent,
            FontSize = 11.5,
            FontWeight = FontWeights.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        leftTitle.Children.Add(_stepCounterText);
        tbGrid.Children.Add(leftTitle);

        var closeBtn = new Button
        {
            Content = "✕",
            Width = 30,
            Height = 28,
            Background = Brushes.Transparent,
            Foreground = _pal.TextMuted,
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
            FontSize = 12
        };
        closeBtn.Click += (s, e) => { if (!_runningStep) Close(); };
        Grid.SetColumn(closeBtn, 1);
        tbGrid.Children.Add(closeBtn);
        tb.Child = tbGrid;
        Grid.SetRow(tb, 0);
        root.Children.Add(tb);

        // Progress Header Strip
        var progWrap = new StackPanel { Margin = new Thickness(18, 12, 18, 0) };
        var progInfo = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        progInfo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        progInfo.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        progInfo.Children.Add(new TextBlock
        {
            Text = "Você decide o que desativar ou manter em cada etapa.",
            Foreground = _pal.TextMuted,
            FontSize = 11.5
        });
        _statsText = new TextBlock
        {
            Foreground = _pal.TextSecondary,
            FontSize = 11,
            FontWeight = FontWeights.SemiBold
        };
        Grid.SetColumn(_statsText, 1);
        progInfo.Children.Add(_statsText);
        progWrap.Children.Add(progInfo);

        _progressBar = new ProgressBar
        {
            Height = 6,
            Minimum = 0,
            Maximum = Math.Max(1, _items.Count),
            Foreground = _pal.PrimaryGrad,
            Background = _pal.TrackBg,
            BorderThickness = new Thickness(0)
        };
        progWrap.Children.Add(_progressBar);
        Grid.SetRow(progWrap, 1);
        root.Children.Add(progWrap);

        // Dynamic Body Host
        _bodyHost = new StackPanel { Margin = new Thickness(18, 12, 18, 14) };
        Grid.SetRow(_bodyHost, 2);
        root.Children.Add(_bodyHost);
    }

    private void RenderCurrentStep()
    {
        _bodyHost.Children.Clear();
        int total = _items.Count;
        int done = _index;
        _progressBar.Value = done;
        _statsText.Text = $"✓ Aprovados: {_approvedCount}   •   ⊘ Mantidos: {_rejectedCount}   •   Restantes: {Math.Max(0, total - done)}";

        // Finished State
        if (_index >= total)
        {
            _stepCounterText.Text = "Concluído";
            var doneSp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 26, 0, 16) };
            var icoWrap = new Border
            {
                Width = 52,
                Height = 52,
                CornerRadius = new CornerRadius(26),
                Background = _pal.StatusPillBg,
                BorderBrush = _pal.StatusPillBorder,
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                Child = VectorIcons.Create("check", _pal.StatusPillFg, 26)
            };
            doneSp.Children.Add(icoWrap);
            doneSp.Children.Add(new TextBlock
            {
                Text = "Debloat Interativo Concluído!",
                Foreground = _pal.TextPrimary,
                FontSize = 18,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 12, 0, 4)
            });
            doneSp.Children.Add(new TextBlock
            {
                Text = $"Resumo: {_approvedCount} aplicado(s) • {_rejectedCount} mantido(s) por você • {_failedCount} pendente(s)/erro(s).\nTodas as alterações reversíveis foram registradas no Histórico do Ignite Pro.",
                Foreground = _pal.TextSecondary,
                FontSize = 12,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 16)
            });

            var okBtn = MakeDialogPrimaryButton("Concluir e Voltar", () => Close());
            okBtn.HorizontalAlignment = HorizontalAlignment.Center;
            doneSp.Children.Add(okBtn);
            _bodyHost.Children.Add(WrapCard(doneSp, new Thickness(18, 14, 18, 14)));

            if (_feedLines.Count > 0) _bodyHost.Children.Add(BuildMiniFeed());
            return;
        }

        // Active Question Card for Current Item
        var item = _items[_index];
        _stepCounterText.Text = $"Item {_index + 1} de {total}";
        _currentItemApproved = true;

        var cardSp = new StackPanel();

        // Top row: Icon + Title + Badges
        var head = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var iconBox = new Border
        {
            Width = 40,
            Height = 40,
            CornerRadius = new CornerRadius(9),
            Background = _pal.SubSurfaceBg,
            BorderBrush = _pal.Border,
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 12, 0),
            Child = VectorIcons.Create(item.IconKey, _pal.Accent, 20)
        };
        head.Children.Add(iconBox);

        var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titleStack.Children.Add(new TextBlock
        {
            Text = $"Deseja desativar/remover \"{item.Name}\"?",
            Foreground = _pal.TextPrimary,
            FontSize = 15,
            FontWeight = FontWeights.Bold,
            TextWrapping = TextWrapping.Wrap
        });
        titleStack.Children.Add(new TextBlock
        {
            Text = item.Description,
            Foreground = _pal.TextSecondary,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 2, 0, 0)
        });
        Grid.SetColumn(titleStack, 1);
        head.Children.Add(titleStack);

        var kindPill = new Border
        {
            Background = _pal.SubSurfaceBg,
            BorderBrush = _pal.Border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(9, 3, 9, 3),
            VerticalAlignment = VerticalAlignment.Top,
            Child = new TextBlock { Text = item.KindLabel, Foreground = _pal.TextSecondary, FontSize = 10.5, FontWeight = FontWeights.SemiBold }
        };
        Grid.SetColumn(kindPill, 2);
        head.Children.Add(kindPill);
        cardSp.Children.Add(head);

        // Visual Guide Box
        var guideSp = new StackPanel();
        var gHead = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 3) };
        gHead.Children.Add(VectorIcons.Create("info", _pal.Accent, 13));
        gHead.Children.Add(new TextBlock
        {
            Text = "GUIA VISUAL — O QUE VOCÊ ESTÁ PERMITINDO",
            Foreground = _pal.Accent,
            FontSize = 10.5,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(6, 0, 0, 0)
        });
        guideSp.Children.Add(gHead);
        guideSp.Children.Add(new TextBlock
        {
            Text = item.VisualGuideTip,
            Foreground = _pal.TextSecondary,
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 16
        });
        cardSp.Children.Add(new Border
        {
            Background = _pal.GuideBg,
            BorderBrush = _pal.GuideBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(11, 8, 11, 8),
            Margin = new Thickness(0, 4, 0, 12),
            Child = guideSp
        });

        // Explicit Approval Checkboxes (Current Item Approval + Auto-Approve Remaining!)
        var chkPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };

        Button confirmBtn = null;
        var itemApproveChk = new CheckBox
        {
            Content = $"Aprovar a desativação/remoção de \"{item.Name}\" (desmarque para reprovar e manter)",
            IsChecked = true,
            Foreground = _pal.TextPrimary,
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Cursor = Cursors.Hand,
            Margin = new Thickness(0, 0, 0, 7)
        };
        itemApproveChk.Checked += (s, e) =>
        {
            _currentItemApproved = true;
            if (confirmBtn != null) confirmBtn.Content = "✓ Aprovar e Executar Este Item";
        };
        itemApproveChk.Unchecked += (s, e) =>
        {
            _currentItemApproved = false;
            if (confirmBtn != null) confirmBtn.Content = "⊘ Reprovar e Manter Este Item";
        };
        chkPanel.Children.Add(itemApproveChk);

        var autoChk = new CheckBox
        {
            Content = "Autoaprovação: aprovar e executar automaticamente os próximos itens da fila sem perguntar",
            IsChecked = _autoApproveNext,
            Foreground = _pal.TextSecondary,
            FontSize = 11.5,
            Cursor = Cursors.Hand
        };
        autoChk.Checked += (s, e) => _autoApproveNext = true;
        autoChk.Unchecked += (s, e) => _autoApproveNext = false;
        chkPanel.Children.Add(autoChk);
        cardSp.Children.Add(chkPanel);

        // Action Buttons Row
        var actions = new Grid();
        actions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        actions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var cancelBtn = MakeDialogSecondaryButton("Cancelar Fila", () => Close());
        cancelBtn.IsEnabled = !_runningStep;
        actions.Children.Add(cancelBtn);

        var rightBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var skipBtn = MakeDialogSecondaryButton("✕ Reprovar (Manter)", () => _ = HandleDecisionAsync(approve: false));
        skipBtn.IsEnabled = !_runningStep;
        rightBtns.Children.Add(skipBtn);

        confirmBtn = MakeDialogPrimaryButton(_runningStep ? "Executando…" : "✓ Aprovar e Executar Este Item", () => _ = HandleDecisionAsync(approve: _currentItemApproved));
        confirmBtn.Margin = new Thickness(8, 0, 0, 0);
        confirmBtn.IsEnabled = !_runningStep;
        rightBtns.Children.Add(confirmBtn);

        Grid.SetColumn(rightBtns, 1);
        actions.Children.Add(rightBtns);
        cardSp.Children.Add(actions);

        var mainCard = WrapCard(cardSp, new Thickness(16, 14, 16, 14));
        mainCard.BorderBrush = _pal.Accent;
        _bodyHost.Children.Add(mainCard);

        // Live Mini Log of Previous Decisions
        _bodyHost.Children.Add(BuildMiniFeed());
    }

    private Border BuildMiniFeed()
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock
        {
            Text = "Registro ao Vivo do Debloat",
            Foreground = _pal.TextMuted,
            FontSize = 11,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 0, 0, 4)
        });
        if (_feedLines.Count == 0)
        {
            sp.Children.Add(new TextBlock
            {
                Text = "Aguardando sua primeira aprovação… Nenhuma alteração foi feita ainda.",
                Foreground = _pal.TextMuted,
                FontSize = 11
            });
        }
        else
        {
            foreach (var l in _feedLines.Take(4))
            {
                sp.Children.Add(new TextBlock
                {
                    Text = l,
                    Foreground = _pal.TextSecondary,
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 10.5,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 1, 0, 1)
                });
            }
        }
        var b = WrapCard(sp, new Thickness(12, 8, 12, 8));
        b.Margin = new Thickness(0, 10, 0, 0);
        return b;
    }

    private async Task HandleDecisionAsync(bool approve)
    {
        if (_runningStep || _index >= _items.Count) return;

        do
        {
            var item = _items[_index];
            bool doApprove = approve || _autoApproveNext;

            if (!doApprove)
            {
                _rejectedCount++;
                _feedLines.Insert(0, $"⊘ [Mantido] {item.Name} — preservado por sua escolha.");
                _index++;
                RenderCurrentStep();
                return;
            }

            _runningStep = true;
            _feedLines.Insert(0, $"… [Executando] {item.Name}…");
            RenderCurrentStep();

            StepOutcome outcome;
            if (_previewOnly || item.ExecuteWork == null)
            {
                await Task.Delay(150);
                outcome = new StepOutcome { Status = StepStatus.Applied, Message = "Simulação OK" };
            }
            else
            {
                try
                {
                    outcome = await Task.Run(() => item.ExecuteWork());
                }
                catch (Exception ex)
                {
                    outcome = new StepOutcome { Status = StepStatus.Failed, Message = ex.Message };
                }
            }

            _feedLines.RemoveAt(0);
            if (outcome.Status == StepStatus.Applied || outcome.Status == StepStatus.AlreadySet)
            {
                _approvedCount++;
                _feedLines.Insert(0, $"✓ [Aprovado] {item.Name} — {outcome.Message}");
            }
            else
            {
                _failedCount++;
                _feedLines.Insert(0, $"! [{outcome.Status}] {item.Name} — {outcome.Message}");
            }

            _runningStep = false;
            _index++;
            RenderCurrentStep();
            await Task.Delay(120);
        }
        while (_autoApproveNext && _index < _items.Count);
    }

    private Border WrapCard(UIElement child, Thickness pad) => new Border
    {
        Background = _pal.CardBg,
        BorderBrush = _pal.Border,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(10),
        Padding = pad,
        Child = child
    };

    private Button MakeDialogPrimaryButton(string text, Action onClick)
    {
        var btn = new Button
        {
            Content = text,
            Height = 34,
            Padding = new Thickness(16, 0, 16, 0),
            Foreground = Brushes.White,
            FontWeight = FontWeights.Bold,
            FontSize = 12,
            Cursor = Cursors.Hand
        };
        var bd = new FrameworkElementFactory(typeof(Border));
        bd.SetValue(Border.BackgroundProperty, _pal.PrimaryGrad);
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(17));
        bd.SetValue(Border.PaddingProperty, new Thickness(16, 0, 16, 0));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        bd.AppendChild(cp);
        btn.Template = new ControlTemplate(typeof(Button)) { VisualTree = bd };
        btn.Click += (s, e) => onClick();
        return btn;
    }

    private Button MakeDialogSecondaryButton(string text, Action onClick)
    {
        var btn = new Button
        {
            Content = text,
            Height = 34,
            Padding = new Thickness(14, 0, 14, 0),
            Foreground = _pal.TextPrimary,
            FontWeight = FontWeights.SemiBold,
            FontSize = 12,
            Cursor = Cursors.Hand
        };
        var bd = new FrameworkElementFactory(typeof(Border));
        bd.SetValue(Border.BackgroundProperty, _pal.SubSurfaceBg);
        bd.SetValue(Border.BorderBrushProperty, _pal.Border);
        bd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        bd.SetValue(Border.PaddingProperty, new Thickness(14, 0, 14, 0));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        bd.AppendChild(cp);
        btn.Template = new ControlTemplate(typeof(Button)) { VisualTree = bd };
        btn.Click += (s, e) => onClick();
        return btn;
    }
}
