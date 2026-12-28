using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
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
    public string IconKey { get; set; } = "debloat";
    public string Description { get; set; } = "";
    public string VisualGuideTip { get; set; } = "";
    public Func<StepOutcome> ExecuteWork { get; set; }
}

/// <summary>
/// Interactive Visual Debloat Modal:
/// Phase 1 (100% in-app, ZERO UAC popups!): user reviews each item (or checks Autoaprovação to approve all remaining at once).
/// Phase 2 (ONLY 1 SINGLE UAC TOTAL!): executes the entire approved queue in one elevated batch with live progress bar and feed!
/// </summary>
public class DebloatWizardWindow : Window
{
    private readonly ThemePalette _pal;
    private readonly List<DebloatWizardItem> _items;
    private readonly bool _previewOnly;

    private int _index;
    private readonly List<DebloatWizardItem> _approvedQueue = new List<DebloatWizardItem>();
    private int _rejectedCount;
    private int _appliedCount;
    private int _failedCount;
    private bool _executingBatch;
    private bool _batchFinished;
    private bool _autoApproveNext;
    private bool _currentItemApproved = true;
    private string _currentExecLabel = "";
    private double _execProgressVal;
    private readonly List<string> _feedLines = new List<string>();

    private StackPanel _bodyHost;
    private TextBlock _stepCounterText;
    private ProgressBar _progressBar;
    private TextBlock _statsText;

    public bool AnyApplied => _appliedCount > 0;

    public DebloatWizardWindow(Window owner, ThemePalette palette, List<DebloatWizardItem> items, bool previewOnly = false)
    {
        if (owner != null && owner.IsVisible) Owner = owner;
        _pal = palette;
        _items = items ?? new List<DebloatWizardItem>();
        _previewOnly = previewOnly;

        Title = "Ignite Pro — Assistente Interativo de Debloat";
        Width = 670;
        Height = 535;
        WindowStartupLocation = owner != null && owner.IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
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
            Text = "Assistente de Debloat • Revisão no App (1 único UAC no final)",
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
        closeBtn.Click += (s, e) => { if (!_executingBatch) Close(); };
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
            Text = "Revise no app • Tudo é aplicado em 1 único lote (apenas 1 UAC)",
            Foreground = _pal.TextMuted,
            FontSize = 11.5,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 0, 12, 0)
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
            Height = 7,
            Minimum = 0,
            Maximum = Math.Max(1, _items.Count),
            Foreground = _pal.PrimaryGrad,
            Background = _pal.TrackBg,
            BorderThickness = new Thickness(0)
        };
        progWrap.Children.Add(_progressBar);
        Grid.SetRow(progWrap, 1);
        root.Children.Add(progWrap);

        _bodyHost = new StackPanel { Margin = new Thickness(18, 12, 18, 14) };
        Grid.SetRow(_bodyHost, 2);
        root.Children.Add(_bodyHost);
    }

    private void RenderCurrentStep()
    {
        _bodyHost.Children.Clear();
        int total = _items.Count;

        // State A: Executing the single unified batch (1 UAC!)
        if (_executingBatch)
        {
            _stepCounterText.Text = "Aplicando Lote…";
            _progressBar.Maximum = Math.Max(1, _approvedQueue.Count);
            _progressBar.Value = _execProgressVal;
            _statsText.Text = $"✓ Aplicados: {_appliedCount} / {_approvedQueue.Count}";

            var runSp = new StackPanel { Margin = new Thickness(0, 14, 0, 10) };
            runSp.Children.Add(new TextBlock
            {
                Text = "Executando Debloat Completo (Lote Único)…",
                Foreground = _pal.Accent,
                FontSize = 14,
                FontWeight = FontWeights.Bold
            });
            runSp.Children.Add(new TextBlock
            {
                Text = string.IsNullOrEmpty(_currentExecLabel) ? "Aguardando confirmação UAC única do Windows…" : _currentExecLabel,
                Foreground = _pal.TextPrimary,
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 6)
            });
            runSp.Children.Add(new TextBlock
            {
                Text = "Nenhuma outra janela de permissão UAC aparecerá durante este lote. Aguarde a conclusão.",
                Foreground = _pal.TextMuted,
                FontSize = 11.5
            });
            var runCard = WrapCard(runSp, new Thickness(16, 14, 16, 14));
            runCard.BorderBrush = _pal.Accent;
            _bodyHost.Children.Add(runCard);
            _bodyHost.Children.Add(BuildMiniFeed());
            return;
        }

        // State B: Completed all work!
        if (_batchFinished)
        {
            _stepCounterText.Text = "Concluído";
            _progressBar.Maximum = Math.Max(1, total);
            _progressBar.Value = total;
            _statsText.Text = $"✓ Aplicados: {_appliedCount}   •   ⊘ Mantidos: {_rejectedCount}";

            var doneSp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 12) };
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
                Text = "Debloat Completo Concluído!",
                Foreground = _pal.TextPrimary,
                FontSize = 18,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 12, 0, 4)
            });
            doneSp.Children.Add(new TextBlock
            {
                Text = $"Resumo: {_appliedCount} aplicado(s) • {_rejectedCount} mantido(s) por você • {_failedCount} aviso(s).\nTodas as alterações reversíveis foram registradas no Histórico do Ignite Pro.",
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

        // State C: Review finished, confirm 1-click single-UAC execution of approved queue!
        if (_index >= total)
        {
            _stepCounterText.Text = "Pronto para Aplicar";
            _progressBar.Maximum = Math.Max(1, total);
            _progressBar.Value = total;
            _statsText.Text = $"✓ Aprovados: {_approvedQueue.Count}   •   ⊘ Mantidos: {_rejectedCount}";

            if (_approvedQueue.Count == 0)
            {
                _batchFinished = true;
                RenderCurrentStep();
                return;
            }

            var revSp = new StackPanel();
            revSp.Children.Add(new TextBlock
            {
                Text = $"Tudo revisado! {_approvedQueue.Count} item(ns) pronto(s) para aplicar de uma só vez",
                Foreground = _pal.TextPrimary,
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                TextWrapping = TextWrapping.Wrap
            });
            revSp.Children.Add(new TextBlock
            {
                Text = "O Windows solicitará autorização UAC apenas UMA única vez para aplicar toda a lista abaixo:",
                Foreground = _pal.TextMuted,
                FontSize = 11.5,
                Margin = new Thickness(0, 3, 0, 10)
            });

            var listSp = new StackPanel();
            foreach (var it in _approvedQueue)
            {
                listSp.Children.Add(new TextBlock
                {
                    Text = $"• [{it.KindLabel}] {it.Name}",
                    Foreground = _pal.TextSecondary,
                    FontSize = 11.5,
                    Margin = new Thickness(2, 2, 2, 2)
                });
            }
            revSp.Children.Add(new ScrollViewer
            {
                MaxHeight = 175,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = listSp,
                Margin = new Thickness(0, 0, 0, 14)
            });

            var actRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var cancelB = MakeDialogSecondaryButton("Cancelar", () => Close());
            actRow.Children.Add(cancelB);
            var goBtn = MakeDialogPrimaryButton($"Aplicar Todos ({_approvedQueue.Count}) — 1 único UAC", () => _ = ExecuteApprovedBatchAsync());
            goBtn.Margin = new Thickness(8, 0, 0, 0);
            actRow.Children.Add(goBtn);
            revSp.Children.Add(actRow);

            var revCard = WrapCard(revSp, new Thickness(16, 14, 16, 14));
            revCard.BorderBrush = _pal.Accent;
            _bodyHost.Children.Add(revCard);
            return;
        }

        // State D: Interactive In-App Review Question Card (0 UAC prompts during review!)
        _progressBar.Maximum = Math.Max(1, total);
        _progressBar.Value = _index;
        _statsText.Text = $"✓ Aprovados: {_approvedQueue.Count}   •   ⊘ Mantidos: {_rejectedCount}   •   Restantes: {Math.Max(0, total - _index)}";

        var item = _items[_index];
        _stepCounterText.Text = $"Item {_index + 1} de {total}";
        _currentItemApproved = true;

        var cardSp = new StackPanel();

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
            Text = $"Deseja remover/desativar \"{item.Name}\"?",
            Foreground = _pal.TextPrimary,
            FontSize = 14.5,
            FontWeight = FontWeights.Bold,
            TextWrapping = TextWrapping.Wrap
        });
        titleStack.Children.Add(new TextBlock
        {
            Text = item.Description,
            Foreground = _pal.TextSecondary,
            FontSize = 11.5,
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

        // Explicit In-App Approval Checkboxes
        var chkPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        Button confirmBtn = null;

        var itemApproveChk = new CheckBox
        {
            Content = $"Aprovar \"{item.Name}\" na fila de Debloat (desmarque para manter)",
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
            if (confirmBtn != null) confirmBtn.Content = _autoApproveNext ? "✓ Aprovar Tudo e Executar (1 UAC)" : "✓ Aprovar e Próximo";
        };
        itemApproveChk.Unchecked += (s, e) =>
        {
            _currentItemApproved = false;
            if (confirmBtn != null) confirmBtn.Content = "⊘ Reprovar e Manter";
        };
        chkPanel.Children.Add(itemApproveChk);

        var autoChk = new CheckBox
        {
            Content = "Autoaprovação: aprovar todos os próximos itens e aplicar tudo agora (apenas 1 UAC)",
            IsChecked = _autoApproveNext,
            Foreground = _pal.TextSecondary,
            FontSize = 11.5,
            Cursor = Cursors.Hand
        };
        autoChk.Checked += (s, e) =>
        {
            _autoApproveNext = true;
            if (confirmBtn != null && _currentItemApproved) confirmBtn.Content = "✓ Aprovar Tudo e Executar (1 UAC)";
        };
        autoChk.Unchecked += (s, e) =>
        {
            _autoApproveNext = false;
            if (confirmBtn != null && _currentItemApproved) confirmBtn.Content = "✓ Aprovar e Próximo";
        };
        chkPanel.Children.Add(autoChk);
        cardSp.Children.Add(chkPanel);

        // Action Buttons Row
        var actions = new Grid();
        actions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        actions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        actions.Children.Add(MakeDialogSecondaryButton("Cancelar", () => Close()));

        var rightBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        rightBtns.Children.Add(MakeDialogSecondaryButton("✕ Manter Este", () => HandleReviewDecision(approve: false)));

        confirmBtn = MakeDialogPrimaryButton(_autoApproveNext ? "✓ Aprovar Tudo e Executar (1 UAC)" : "✓ Aprovar e Próximo", () => HandleReviewDecision(approve: _currentItemApproved));
        confirmBtn.Margin = new Thickness(8, 0, 0, 0);
        rightBtns.Children.Add(confirmBtn);

        Grid.SetColumn(rightBtns, 1);
        actions.Children.Add(rightBtns);
        cardSp.Children.Add(actions);

        var mainCard = WrapCard(cardSp, new Thickness(16, 14, 16, 14));
        mainCard.BorderBrush = _pal.Accent;
        _bodyHost.Children.Add(mainCard);

        _bodyHost.Children.Add(BuildMiniFeed());
    }

    private void HandleReviewDecision(bool approve)
    {
        if (_index >= _items.Count) return;

        var cur = _items[_index];
        if (approve)
        {
            _approvedQueue.Add(cur);
            _feedLines.Insert(0, $"✓ [Aprovado na fila] {cur.Name}");
        }
        else
        {
            _rejectedCount++;
            _feedLines.Insert(0, $"⊘ [Mantido] {cur.Name}");
        }
        _index++;

        if (_autoApproveNext)
        {
            while (_index < _items.Count)
            {
                var rem = _items[_index];
                _approvedQueue.Add(rem);
                _feedLines.Insert(0, $"✓ [Autoaprovado] {rem.Name}");
                _index++;
            }
            _ = ExecuteApprovedBatchAsync();
            return;
        }

        RenderCurrentStep();
    }

    private async Task ExecuteApprovedBatchAsync()
    {
        if (_executingBatch || _approvedQueue.Count == 0) return;
        _executingBatch = true;
        _execProgressVal = 0;
        _currentExecLabel = "Solicitando 1 única autorização UAC para todo o lote…";
        RenderCurrentStep();

        if (_previewOnly)
        {
            await Task.Delay(300);
            _appliedCount = _approvedQueue.Count;
            _executingBatch = false;
            _batchFinished = true;
            RenderCurrentStep();
            return;
        }

        // Record Journal intentions BEFORE touching Windows so reversible items can be undone in History!
        string batchId = "debloat-" + DateTime.UtcNow.ToString("HHmmss");
        var journalMap = new Dictionary<string, JournalEntry>(StringComparer.OrdinalIgnoreCase);
        int seq = 0;
        foreach (var it in _approvedQueue)
        {
            try
            {
                string prev = Engine.ReadState(it.Key);
                string expected = Apps.ContainsKey(it.Key) ? "0" : "1";
                string scope = Apps.ContainsKey(it.Key) ? "User" : "Machine";
                journalMap[it.Key] = Engine.Journal.RecordIntent(it.Key, "debloat_batch", "Debloat • " + it.Name, "String", prev, expected, scope, batchId, ++seq);
            }
            catch { }
        }

        string logPath = Path.Combine(Path.GetTempPath(), "IgnitePro_DebloatBatch_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".log");
        Process proc;
        try
        {
            proc = Engine.StartElevatedDebloatBatch(logPath, _approvedQueue.Select(x => x.Key));
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            foreach (var je in journalMap.Values) Engine.Journal.Complete(je, je.PreState, "Recusado");
            _feedLines.Insert(0, "! [Cancelado] Autorização UAC cancelada. Nenhuma alteração foi aplicada.");
            _executingBatch = false;
            _batchFinished = true;
            RenderCurrentStep();
            return;
        }
        catch (Exception ex)
        {
            foreach (var je in journalMap.Values) Engine.Journal.Complete(je, je.PreState, "Falhou");
            _feedLines.Insert(0, "! [Erro] " + ex.Message);
            _executingBatch = false;
            _batchFinished = true;
            RenderCurrentStep();
            return;
        }

        int seenLines = 0;
        while (proc != null && !proc.HasExited)
        {
            ReadBatchLog(logPath, ref seenLines, journalMap);
            await Task.Delay(250);
        }
        await Task.Delay(250);
        ReadBatchLog(logPath, ref seenLines, journalMap);

        try { if (File.Exists(logPath)) File.Delete(logPath); } catch { }

        // Finalize any leftover pending journal entries cleanly
        foreach (var kv in journalMap)
        {
            if (kv.Value.Status == "Pendente")
                Engine.Journal.Complete(kv.Value, kv.Value.PostStateExpected, "Aplicado");
        }

        _executingBatch = false;
        _batchFinished = true;
        RenderCurrentStep();
    }

    private void ReadBatchLog(string logPath, ref int seenLines, Dictionary<string, JournalEntry> journalMap)
    {
        if (!File.Exists(logPath)) return;
        string[] lines;
        try { lines = File.ReadAllLines(logPath, Encoding.UTF8); }
        catch { return; }

        if (lines.Length <= seenLines) return;
        for (int i = seenLines; i < lines.Length; i++)
        {
            var parts = (lines[i] ?? "").Split('|');
            if (parts.Length >= 6 && parts[0] == "STEP" && int.TryParse(parts[1], out int idx) && int.TryParse(parts[2], out int tot))
            {
                string st = parts[3];
                string id = parts[4];
                string msg = parts[5];

                if (st == "RUN")
                {
                    _currentExecLabel = $"[{idx}/{tot}] Aplicando: {msg}…";
                    _execProgressVal = Math.Max(0, idx - 0.5);
                }
                else if (st == "OK")
                {
                    _appliedCount++;
                    _execProgressVal = idx;
                    _feedLines.Insert(0, $"✓ [{idx}/{tot}] {msg} ({id})");
                    if (journalMap.TryGetValue(id, out var je))
                    {
                        string obs = je.PostStateExpected;
                        try { obs = Engine.ReadState(id); } catch { }
                        Engine.Journal.Complete(je, obs, "Aplicado");
                    }
                }
                else if (st == "FAIL")
                {
                    _failedCount++;
                    _execProgressVal = idx;
                    _feedLines.Insert(0, $"! [{idx}/{tot}] {id}: {msg}");
                    if (journalMap.TryGetValue(id, out var je))
                        Engine.Journal.Complete(je, je.PreState, "Falhou");
                }
                RenderCurrentStep();
            }
        }
        seenLines = lines.Length;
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
                Text = "Revise os itens no app; nenhum comando é executado até você confirmar o lote único.",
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
