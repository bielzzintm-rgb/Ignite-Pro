using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shell;

public partial class MainWindow
{
    // Always-visible Top Titlebar Update Button (Fluent 2 Rounded Rectangle, 30px height inside 42px titlebar):
    // - Neutral refined dark/light rounded rectangle when up to date
    // - Glowing / pulsing gradient rounded rectangle when a newer release is available!
    private UIElement MakeTitleBarUpdateButton()
    {
        bool hasUpdate = _lastUpdateCheck != null && _lastUpdateCheck.UpdateAvailable;

        // Mathematical 2-column Grid for razor-sharp optical centering (never off-axis / "fora de esquadro"!)
        var content = new Grid
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = VectorIcons.Create("download", hasUpdate ? Brushes.White : _pal.TextSecondary, 14);
        if (icon is FrameworkElement iconFe)
        {
            iconFe.VerticalAlignment = VerticalAlignment.Center;
            iconFe.Margin = new Thickness(0, 0, 7, 0);
        }
        Grid.SetColumn(icon, 0);
        content.Children.Add(icon);

        var label = new TextBlock
        {
            Text = hasUpdate
                ? (IsUltraCompactViewport ? $"v{_lastUpdateCheck.LatestVersion}" : $"Atualizar • v{_lastUpdateCheck.LatestVersion}")
                : (_checkingUpdates ? "Verificando…" : "Atualizar"),
            Foreground = hasUpdate ? Brushes.White : _pal.TextPrimary,
            FontSize = IsUltraCompactViewport ? 11.5 : 12,
            FontWeight = hasUpdate ? FontWeights.Bold : FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 0.5)
        };
        Grid.SetColumn(label, 1);
        content.Children.Add(label);

        var box = new Border
        {
            Height = 30,
            MinWidth = IsUltraCompactViewport ? 88 : 108,
            Background = hasUpdate ? _pal.PrimaryGrad : _pal.SubSurfaceBg,
            BorderBrush = hasUpdate ? Brushes.Transparent : _pal.Border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(IsUltraCompactViewport ? 9 : 13, 0, IsUltraCompactViewport ? 10 : 14, 0),
            Margin = new Thickness(0, 6, IsUltraCompactViewport ? 4 : 8, 6),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.Hand,
            ToolTip = hasUpdate
                ? $"Nova versão disponível: v{_lastUpdateCheck.LatestVersion} (atual: v{Rules.AppVersion}). Clique para atualizar."
                : $"Versão atual: v{Rules.AppVersion}. Clique para verificar atualizações no canal oficial.",
            Child = content
        };

        // Smooth pulsing glow ONLY when an update is available!
        if (hasUpdate)
        {
            var glow = new DropShadowEffect
            {
                Color = Color.FromRgb(0xFF, 0x2A, 0x54),
                BlurRadius = 14,
                ShadowDepth = 0,
                Opacity = 0.85
            };
            box.Effect = glow;

            var glowAnim = new DoubleAnimation(8, 18, TimeSpan.FromMilliseconds(1100))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            glow.BeginAnimation(DropShadowEffect.BlurRadiusProperty, glowAnim);

            var opAnim = new DoubleAnimation(0.88, 1.0, TimeSpan.FromMilliseconds(1100))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            box.BeginAnimation(UIElement.OpacityProperty, opAnim);
        }
        else
        {
            box.MouseEnter += (s, e) => { box.BorderBrush = _pal.Accent; box.Background = _pal.CardHoverBg; };
            box.MouseLeave += (s, e) => { box.BorderBrush = _pal.Border; box.Background = _pal.SubSurfaceBg; };
        }

        WindowChrome.SetIsHitTestVisibleInChrome(box, true);
        box.MouseLeftButtonUp += (s, e) =>
        {
            e.Handled = true;
            if (hasUpdate) _ = TriggerQuickUpdateDownloadAsync();
            else _ = CheckForUpdatesSilentlyAsync(userInitiated: true);
        };
        return box;
    }

    // In-App Notification Banner (never uses Windows system/toast notifications!)
    private Border MakeInAppUpdateBanner()
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var dot = new Border
        {
            Width = 9,
            Height = 9,
            CornerRadius = new CornerRadius(999),
            Background = _pal.Accent,
            Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        dot.Effect = new DropShadowEffect { Color = Color.FromRgb(0xFF, 0x2A, 0x54), BlurRadius = 10, ShadowDepth = 0, Opacity = 0.9 };
        left.Children.Add(dot);

        var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        txt.Children.Add(new TextBlock
        {
            Text = $"Nova atualização disponível: Ignite Pro v{_lastUpdateCheck.LatestVersion}",
            Foreground = _pal.TextPrimary,
            FontSize = 13,
            FontWeight = FontWeights.Bold
        });
        txt.Children.Add(new TextBlock
        {
            Text = $"Versão atual: v{Rules.AppVersion} • Download direto com verificação SHA-256 automática (suas configurações são mantidas).",
            Foreground = _pal.TextSecondary,
            FontSize = 11
        });
        left.Children.Add(txt);
        g.Children.Add(left);

        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        right.Children.Add(MakePrimaryButton("download", "Atualizar Agora", () => _ = TriggerQuickUpdateDownloadAsync(), capsule: true, height: 29, fontSize: 11.5));

        var detailsBtn = MakeSecondaryButton("Detalhes", () =>
        {
            _settingsTab = 1;
            Navigate(AppPage.Settings);
        }, 29, 11.5, iconKey: "info");
        detailsBtn.Margin = new Thickness(6, 0, 0, 0);
        right.Children.Add(detailsBtn);

        var dismissBtn = MakeSecondaryButton("✕", () =>
        {
            _updateBannerDismissed = true;
            BuildShellAndDraw();
        }, 29, 11.5);
        dismissBtn.Margin = new Thickness(6, 0, 0, 0);
        dismissBtn.ToolTip = "Ocultar aviso nesta sessão (o botão no topo continua brilhando)";
        right.Children.Add(dismissBtn);

        Grid.SetColumn(right, 1);
        g.Children.Add(right);

        var card = MakeCard(g, new Thickness(14, 9, 14, 9));
        card.BorderBrush = _pal.Accent;
        card.Margin = new Thickness(0, 0, 0, 12);
        return card;
    }

    private async Task CheckForUpdatesSilentlyAsync(bool userInitiated)
    {
        if (_checkingUpdates) return;
        _checkingUpdates = true;
        if (userInitiated)
        {
            _footerBar.Visibility = Visibility.Visible;
            _footerStatus.Text = "Verificando atualizações no canal oficial (HTTPS TLS 1.2+)…";
            _footerProgress.IsIndeterminate = true;
            BuildShellAndDraw();
        }

        string repo = UpdateService.LoadConfiguredRepo(Engine.Root);
        var res = await UpdateService.CheckLatestReleaseAsync(repo);

        _checkingUpdates = false;
        _lastUpdateCheck = res;

        if (userInitiated)
        {
            _footerProgress.IsIndeterminate = false;
            _footerStatus.Text = res.StatusMessage;
            if (res.UpdateAvailable) _updateBannerDismissed = false;
            BuildShellAndDraw();
            if (!res.UpdateAvailable)
            {
                if (res.Success) NotifySuccess(res.StatusMessage, "Ignite Pro • Atualizações");
                else NotifyWarning(res.StatusMessage, "Ignite Pro • Atualizações");
            }
        }
        else if (res.UpdateAvailable)
        {
            // Quietly light up the glowing topbar button + in-app banner ONLY (never Windows OS notification!)
            _updateBannerDismissed = false;
            BuildShellAndDraw();
        }
    }

    private async Task TriggerQuickUpdateDownloadAsync()
    {
        if (_lastUpdateCheck == null || !_lastUpdateCheck.UpdateAvailable) return;
        if (!_lastUpdateCheck.CanDirectUpdate && string.IsNullOrEmpty(_lastUpdateCheck.InstallerDownloadUrl))
        {
            _settingsTab = 1;
            Navigate(AppPage.Settings);
            return;
        }

        if (!AskConfirm(
            $"Atualizar o Ignite Pro diretamente para a versão v{_lastUpdateCheck.LatestVersion}?\n\n" +
            "• Atualiza apenas os arquivos do aplicativo na pasta atual (sem reinstalar e sem abrir assistente de instalação).\n" +
            "• Integridade verificada automaticamente via SHA-256 antes de substituir.\n" +
            "• O aplicativo fecha por 2 segundos e reabre já atualizado mantendo todas as suas configurações.",
            "Ignite Pro • Atualização Direta",
            "Atualizar Agora")) return;

        _footerBar.Visibility = Visibility.Visible;
        _footerStatus.Text = $"Baixando atualização v{_lastUpdateCheck.LatestVersion} e verificando hash SHA-256…";
        _footerProgress.IsIndeterminate = true;

        // Primary path: Direct In-Place Binary Update (replaces ONLY IgnitePro.exe — zero installer wizard!)
        if (_lastUpdateCheck.CanDirectUpdate)
        {
            var (ok, exePath, msg) = await UpdateService.DownloadAndVerifyAppBinaryAsync(_lastUpdateCheck);
            _footerProgress.IsIndeterminate = false;
            _footerStatus.Text = msg;

            if (!ok)
            {
                NotifyWarning(msg, "Ignite Pro • Verificação de Segurança");
                return;
            }

            try
            {
                UpdateService.LaunchInPlaceUpdateAndRestart(exePath, Engine.Self, _lastUpdateCheck.LatestVersion, Process.GetCurrentProcess().Id);
                Close();
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                _footerStatus.Text = "Atualização cancelada no UAC pelo usuário.";
            }
            catch (Exception ex)
            {
                NotifyError("Não foi possível aplicar a atualização direta:\n" + ex.Message, "Ignite Pro • Atualização");
            }
            return;
        }

        // Fallback if a release only ships the Setup installer: run NSIS silently (/S) with zero install UI!
        var (okSetup, setupPath, setupMsg) = await UpdateService.DownloadAndVerifyInstallerAsync(_lastUpdateCheck);
        _footerProgress.IsIndeterminate = false;
        _footerStatus.Text = setupMsg;

        if (!okSetup)
        {
            NotifyWarning(setupMsg, "Ignite Pro • Verificação de Segurança");
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(setupPath, "/S") { UseShellExecute = true, Verb = "runas" });
            Close();
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            _footerStatus.Text = "Atualização cancelada no UAC pelo usuário.";
        }
        catch (Exception ex)
        {
            NotifyError("Não foi possível aplicar a atualização:\n" + ex.Message, "Ignite Pro • Atualização");
        }
    }
}
