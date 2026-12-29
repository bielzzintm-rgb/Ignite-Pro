using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

public partial class MainWindow
{
    // =========================================================================
    // CPU OVERBOOST PRO (RYZEN / INTEL — OPCIONAL NA ABA CONTROLE)
    // =========================================================================
    private void BuildCpuOverboostPage()
    {
        var snap = CpuOverboostEngine.ReadSnapshot();
        var live = snap.LiveValues;
        var saved = snap.SavedProfile;

        var hdrBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var bReset = MakeSecondaryButton("Restaurar Padrão", () =>
        {
            if (AskConfirm("Restaurar todos os parâmetros ocultos de boost/CPPC da CPU para o padrão seguro do Windows?", "CPU Overboost • Restaurar"))
            {
                var st = CpuOverboostEngine.BuildPreset("stock");
                st.AutoApplyOnStart = false;
                CpuOverboostEngine.SaveProfile(st);
                RunSingleTask("Restaurar CPU Overboost (Padrão)", () =>
                {
                    Engine.Elevate("cpu_overboost", "stock", "");
                    return new StepOutcome { Status = StepStatus.Applied, Message = "Parâmetros da CPU restaurados para o padrão seguro." };
                });
            }
        }, 36, 12, iconKey: "refresh");
        bReset.Margin = new Thickness(0, 0, 8, 0);
        hdrBtns.Children.Add(bReset);
        hdrBtns.Children.Add(MakePrimaryButton("zap", "Aplicar Gamer Overboost", () =>
        {
            if (AskConfirm(
                "Ativar perfil 'Gamer Overboost' (CPPC EPP = 0%, Boost Rocket, Limiar 10%, Checagem 15ms, Core Parking OFF)?\n\n" +
                "• 100% nativo via powrprof.dll (ZERO driver de kernel — 100% seguro com Riot Vanguard).\n" +
                "• Salvo permanentemente no plano de energia (não reseta ao reiniciar o PC como o Ryzen Master!).",
                "Ignite Pro • CPU Overboost Pro", "Aplicar Overboost"))
            {
                var p = CpuOverboostEngine.BuildPreset("gamer_boost");
                p.AutoApplyOnStart = saved.AutoApplyOnStart;
                CpuOverboostEngine.SaveProfile(p);
                RunSingleTask("Aplicar CPU Gamer Overboost", () =>
                {
                    Engine.Elevate("cpu_overboost", "gamer_boost", "");
                    return new StepOutcome { Status = StepStatus.Applied, Message = "Perfil Gamer Overboost aplicado e salvo!" };
                });
            }
        }, capsule: true, height: 36, fontSize: 12.5));

        _body.Children.Add(MakePageHeader(
            "Ignite Pro / Controle / CPU Overboost (Opcional)",
            "CPU Overboost Pro (Ryzen & Intel)",
            "Destrave parâmetros ocultos de Boost, CPPC/EPP, Política Rocket e C-States sem precisar do Ryzen Master e com perfil salvo permanentemente — 100% opcional e seguro com Riot Vanguard.",
            hdrBtns));

        // 1. Hardware Identity Banner + Live Status
        var hwGrid = MakeResponsiveUniformGrid(4, 2, 1);
        hwGrid.Margin = new Thickness(-4, 0, -4, 10);

        Border MakeMiniStat(string k, string v, string sub, string accentHex = null)
        {
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = k, Foreground = _pal.TextMuted, FontSize = 10, FontWeight = FontWeights.SemiBold });
            sp.Children.Add(new TextBlock
            {
                Text = v,
                Foreground = string.IsNullOrEmpty(accentHex) ? _pal.TextPrimary : ThemePalette.B(accentHex),
                FontSize = 14,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 3, 0, 2),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            sp.Children.Add(new TextBlock { Text = sub, Foreground = _pal.TextMuted, FontSize = 10.5, TextTrimming = TextTrimming.CharacterEllipsis });
            var c = MakeCard(sp, new Thickness(12, 10, 12, 10));
            c.Margin = new Thickness(4);
            return c;
        }

        hwGrid.Children.Add(MakeMiniStat("PROCESSADOR DETECTADO", snap.CpuName, $"{snap.Cores} Núcleos / {snap.LogicalCores} Threads • {snap.Vendor}", snap.IsAmdRyzen ? "#F43F5E" : "#38BDF8"));
        hwGrid.Children.Add(MakeMiniStat("CLOCK MÁXIMO / PLANO", snap.MaxClockMhz > 0 ? $"{snap.MaxClockMhz / 1000.0:0.00} GHz" : "Automático", snap.ActivePlanName));
        hwGrid.Children.Add(MakeMiniStat("PLACA-MÃE / CHIPSET", string.IsNullOrEmpty(snap.Motherboard) ? "Detectando…" : snap.Motherboard, snap.IsA320Chipset ? "Chipset A320/A520 (OC via BIOS limitado)" : "Suporte completo UEFI/CPPC"));
        hwGrid.Children.Add(MakeMiniStat("STATUS OVERBOOST", snap.IsExtremeC0Active ? "Extremo C0 Ativo" : (snap.IsOverboostActive ? "Gamer Overboost Ativo" : "Padrão Windows"),
            $"EPP: {live.PerfEpp}% • Limiar: {live.PerfIncThreshold}% • Check: {live.PerfCheckMs}ms",
            snap.IsExtremeC0Active ? "#F59E0B" : (snap.IsOverboostActive ? "#22C55E" : null)));
        _body.Children.Add(hwGrid);

        // 2. Three One-Click Persistent Profiles (Solves Ryzen Master reset frustration!)
        var profGrid = MakeResponsiveUniformGrid(3, 3, 1);
        profGrid.Margin = new Thickness(-4, 0, -4, 12);

        Border MakeProfileCard(string title, string badge, string desc, string presetId, bool isActive, bool dangerWarn = false)
        {
            var sp = new StackPanel();
            var top = new WrapPanel { Orientation = Orientation.Horizontal };
            top.Children.Add(new TextBlock { Text = title, Foreground = _pal.TextPrimary, FontSize = 13.5, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 8, 2) });
            top.Children.Add(MakeBadge(badge, accentStyle: isActive));
            sp.Children.Add(top);
            sp.Children.Add(new TextBlock { Text = desc, Foreground = _pal.TextMuted, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 10) });

            UIElement btn = isActive
                ? MakeSecondaryButton("Perfil Ativo", () => { }, 32, 11.5, iconKey: "check", variant: "success")
                : MakePrimaryButton("zap", dangerWarn ? "Ativar Extremo C0" : "Aplicar & Salvar", () =>
                {
                    if (dangerWarn && !AskConfirm(
                        "ATENÇÃO — MODO EXTREMO C0 (IDLEDISABLE = 1):\n\n" +
                        "Desativa os estados de descanso (C-States) dos núcleos para eliminar totalmente a latência de despertar em jogos.\n" +
                        "• A temperatura em repouso e o consumo elétrico (Watts) vão subir.\n" +
                        "• Recomendado apenas com bom cooler e na tomada (desktop).\n\nDeseja continuar?",
                        "CPU Overboost • Aviso de Temperatura", "Ativar Modo Extremo"))
                        return;

                    var target = CpuOverboostEngine.BuildPreset(presetId);
                    target.AutoApplyOnStart = saved.AutoApplyOnStart;
                    CpuOverboostEngine.SaveProfile(target);
                    RunSingleTask($"CPU Overboost → {title}", () =>
                    {
                        Engine.Elevate("cpu_overboost", presetId, "");
                        return new StepOutcome { Status = StepStatus.Applied, Message = $"Perfil '{title}' aplicado e salvo com sucesso!" };
                    });
                }, capsule: false, height: 32, fontSize: 11.5);
            sp.Children.Add(btn);
            var card = MakeCard(sp, new Thickness(14, 12, 14, 12));
            card.BorderBrush = isActive ? _pal.Accent : (dangerWarn ? ThemePalette.B("#F59E0B") : _pal.Border);
            card.Margin = new Thickness(4);
            return card;
        }

        profGrid.Children.Add(MakeProfileCard(
            "1. Padrão Seguro (Stock)",
            "Equilibrado",
            "EPP 50%, limiar de subida 30%, C-States ativos. Ideal para uso diário silencioso e frio.",
            "stock", !snap.IsOverboostActive && !snap.IsExtremeC0Active));

        profGrid.Children.Add(MakeProfileCard(
            "2. Gamer Overboost (Recomendado)",
            snap.IsAmdRyzen ? "Estilo Ryzen Boost" : "Turbo Máximo",
            "CPPC EPP = 0%, Política Rocket (sobe boost com 10% de carga em 15ms), Core Parking OFF e C-States preservados.",
            "gamer_boost", snap.IsOverboostActive && !snap.IsExtremeC0Active));

        profGrid.Children.Add(MakeProfileCard(
            "3. Overboost Extremo (C0 Lock)",
            "Latência Zero",
            "Tudo do Gamer Overboost + IDLEDISABLE=1 (desativa C-States) e Boost Garantido (5). Máxima responsividade em FPS; aquece mais.",
            "extreme_c0", snap.IsExtremeC0Active, dangerWarn: true));

        _body.Children.Add(profGrid);

        // 3. Persistence Toggle + Unlock Hidden Windows Control Panel Settings + Fine Tuning Controls
        var customSp = new StackPanel();
        var customHead = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        customHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        customHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        customHead.Children.Add(new TextBlock
        {
            Text = "Ajuste Fino de Parâmetros Ocultos do Processador (CPPC / Boost / Kernel)",
            Foreground = _pal.TextPrimary,
            FontSize = 14,
            FontWeight = FontWeights.Bold,
            TextWrapping = TextWrapping.Wrap
        });
        var unhideBtn = MakeSecondaryButton("Destravar no Painel do Windows", () =>
        {
            RunSingleTask("Destravar parâmetros ocultos da CPU no Windows", () =>
            {
                Engine.Elevate("cpu_overboost", "unhide_all", "");
                return new StepOutcome { Status = StepStatus.Applied, Message = "11 parâmetros ocultos de CPU destravados nas Opções de Energia do Windows!" };
            });
        }, 30, 11, iconKey: "lock");
        Grid.SetColumn(unhideBtn, 1);
        customHead.Children.Add(unhideBtn);
        customSp.Children.Add(customHead);

        // Persistent Auto-Apply toggle (solves Ryzen Master losing profile on reboot!)
        var autoGrid = new Grid { Margin = new Thickness(0, 2, 0, 10) };
        autoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        autoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var autoTxt = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
        autoTxt.Children.Add(new TextBlock { Text = "Manter perfil salvo automaticamente ao iniciar o Ignite Pro", Foreground = _pal.TextPrimary, FontSize = 12.5, FontWeight = FontWeights.SemiBold });
        autoTxt.Children.Add(new TextBlock
        {
            Text = "Diferente do Ryzen Master (que reseta ao reiniciar o PC), o Ignite Pro grava seu perfil no plano de energia do Windows e reaplica sempre que necessário.",
            Foreground = _pal.TextMuted,
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap
        });
        autoGrid.Children.Add(autoTxt);
        var autoSw = Gauges.CreateToggleSwitch(_pal, saved.AutoApplyOnStart, on =>
        {
            saved.AutoApplyOnStart = on;
            CpuOverboostEngine.SaveProfile(saved);
            NotifySuccess(on ? "Auto-aplicação de perfil de CPU ativada!" : "Auto-aplicação desativada.");
        }, "Auto-aplicar perfil CPU");
        Grid.SetColumn(autoSw, 1);
        autoGrid.Children.Add(autoSw);
        customSp.Children.Add(autoGrid);

        // Live Parameter Readout + Fine Controls
        int editEpp = live.PerfEpp;
        int editInc = live.PerfIncThreshold;
        int editCheck = live.PerfCheckMs;
        int editBoostMode = live.PerfBoostMode;
        bool editIdleOff = live.IdleDisable == 1;

        var slidersGrid = MakeResponsiveUniformGrid(2, 2, 1);
        slidersGrid.Margin = new Thickness(-4, 0, -4, 8);

        Border MakeSliderBox(string lbl, string hint, int min, int max, int cur, string suffix, Action<int> onChanged)
        {
            var sp = new StackPanel();
            var top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.Children.Add(new TextBlock { Text = lbl, Foreground = _pal.TextPrimary, FontSize = 12, FontWeight = FontWeights.SemiBold });
            var valTb = new TextBlock { Text = cur + suffix, Foreground = _pal.Accent, FontSize = 12, FontWeight = FontWeights.Bold };
            Grid.SetColumn(valTb, 1);
            top.Children.Add(valTb);
            sp.Children.Add(top);
            sp.Children.Add(new TextBlock { Text = hint, Foreground = _pal.TextMuted, FontSize = 10.5, Margin = new Thickness(0, 1, 0, 6), TextWrapping = TextWrapping.Wrap });
            var sl = new Slider { Minimum = min, Maximum = max, Value = Math.Max(min, Math.Min(max, cur)), IsSnapToTickEnabled = true, TickFrequency = 1 };
            sl.ValueChanged += (s, e) =>
            {
                int nv = (int)Math.Round(sl.Value);
                valTb.Text = nv + suffix;
                onChanged(nv);
            };
            sp.Children.Add(sl);
            var b = new Border { Background = _pal.SubSurfaceBg, BorderBrush = _pal.Border, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(4), Child = sp };
            return b;
        }

        slidersGrid.Children.Add(MakeSliderBox("CPPC / EPP (Preferência de Desempenho)", "0% = Boost máximo instantâneo no Ryzen/Intel • 50% = Equilibrado", 0, 100, editEpp, "%", v => editEpp = v));
        slidersGrid.Children.Add(MakeSliderBox("Limiar de Subida de Clock (PERFINCTHRESHOLD)", "10% = Dispara para turbo máximo com carga mínima (menos microstutter)", 5, 80, editInc, "%", v => editInc = v));
        slidersGrid.Children.Add(MakeSliderBox("Tempo de Resposta do Boost (PERFCHECK)", "15 ms = Reação imediata em troca de tiro/picos de FPS", 10, 100, editCheck, " ms", v => editCheck = v));
        slidersGrid.Children.Add(MakeSliderBox("Modo Turbo Boost (PERFBOOSTMODE)", "0=Off • 1=On • 2=Agressivo • 4=Eficiente Agressivo • 5=Agressivo Garantido", 0, 6, editBoostMode, "", v => editBoostMode = v));
        customSp.Children.Add(slidersGrid);

        var applyCustomRow = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        var bApplyCustom = MakePrimaryButton("save", "Aplicar & Salvar Ajuste Personalizado", () =>
        {
            var custom = new CpuOverboostProfile
            {
                ProfileName = "Custom",
                AutoApplyOnStart = saved.AutoApplyOnStart,
                PerfEpp = editEpp,
                PerfBoostMode = editBoostMode,
                PerfBoostPol = 100,
                PerfIncThreshold = editInc,
                PerfDecThreshold = Math.Max(5, editInc - 3),
                PerfCheckMs = editCheck,
                LatencyHintPerf = 100,
                PerfAutonomous = 1,
                CpMinCores = 100,
                IdleDisable = editIdleOff ? 1 : 0
            };
            CpuOverboostEngine.SaveProfile(custom);
            string csv = CpuOverboostEngine.EncodeCustomPayload(custom);
            RunSingleTask("Aplicar Ajuste Personalizado de CPU Overboost", () =>
            {
                Engine.Elevate("cpu_overboost", "custom", csv);
                return new StepOutcome { Status = StepStatus.Applied, Message = "Ajustes personalizados de CPU aplicados e salvos!" };
            });
        }, capsule: true, height: 34, fontSize: 12);
        applyCustomRow.Children.Add(bApplyCustom);
        customSp.Children.Add(applyCustomRow);

        var customCard = MakeCard(customSp, new Thickness(15, 13, 15, 13));
        customCard.Margin = new Thickness(0, 0, 0, 12);
        _body.Children.Add(customCard);

        // 4. Honest Hardware / Ryzen Master / Vanguard / BIOS Technical Guide
        string hwExplain = snap.IsAmdRyzen
            ? $"Detectado {snap.CpuName} em {snap.Motherboard}. " +
              "Sobre overclock de multiplicador/voltagem (estilo Ryzen Master): o Ryzen Master grava direto na SMU usando um driver de kernel Ring-0. " +
              "Drivers de terceiros como WinRing0/PawnIO são bloqueados pelo Riot Vanguard (erros VAN no Valorant) e sinalizados por antivírus. " +
              "Por isso, o Ignite Pro destrava 100% dos controles nativos de Boost/CPPC/EPP/C-States sem driver (zero risco ao Vanguard e sem resetar no boot). " +
              (snap.IsA320Chipset
                  ? "Nota do seu chipset A320: placas A320 não suportam PBO (PPT/TDC/EDC) via Windows — para ajustar clock/RAM (XMP/DOCP) acima do padrão, faça direto na UEFI/BIOS."
                  : "Para overclock de multiplicador/Curve Optimizer/PBO fixo e permanente, configure direto na UEFI/BIOS (PBO + XMP/DOCP) e combine com o Gamer Overboost aqui.")
            : $"Detectado {snap.CpuName}. Todos os controles ocultos de CPPC/HWP, EPP, Limiar de Turbo, Core Parking e C-States funcionam nativamente via powrprof.dll sem instalar nenhum driver de kernel (100% seguro com anti-cheats).";

        var guideBox = MakeVisualGuideBox(hwExplain, false, forceMandatory: true);
        _body.Children.Add(guideBox);
    }
}
