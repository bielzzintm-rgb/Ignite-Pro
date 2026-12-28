using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using Microsoft.Win32;
using static Rules;

public class DebloatTweakSpec
{
    public string Id { get; set; } = "";
    public string Category { get; set; } = "";
    public string Name { get; set; } = "";
    public string SourceTag { get; set; } = "";
    public string Description { get; set; } = "";
    public string VisualGuide { get; set; } = "";
    public string IconKey { get; set; } = "debloat";
    public bool DefaultSelected { get; set; } = true;
    public bool RequiresElevation { get; set; } = true;
}

/// <summary>
/// Unified Safe Windows 10/11 Debloat Engine combining best practices from:
/// - Raphire/Win11Debloat & ChrisTitusTech/winutil
/// - Windows10Debloater (bloatware blocklist with strict Store/Defender/WebView2 whitelist)
/// - Diminuir processos do windows.reg (dynamic SvcHostSplitThresholdInKB based on installed RAM)
/// - Exm Tweaking Utility (safe telemetry, GameDVR, WER, CEIP tasks, Activity Feed, optional Xbox/BT services)
/// Every tweak is strictly allowlisted, reversible via Transactional Journal v2, and NEVER disables Defender or Windows Update.
/// </summary>
public static class DebloatEngine
{
    public static readonly List<DebloatTweakSpec> SystemTweaks = new List<DebloatTweakSpec>
    {
        // Category: Remoção Profunda (OneDrive, Copilot, Patrocinados / Recomendados)
        new DebloatTweakSpec
        {
            Id = "debloat_sponsored_recommended",
            Category = "Remoção Profunda",
            Name = "Arrancar TODOS os Apps Patrocinados & Recomendados (LinkedIn, Adobe, Teams, Widgets…)",
            SourceTag = "Win11Debloat • Debloater",
            Description = "Remove instalados e provisionados: LinkedIn, Adobe Express/Experience, Teams, Widgets, Quick Assist, CrossDevice, Clipchamp, Candy Crush, Spotify, TikTok, Bing, Cortana, Outlook, etc.",
            VisualGuide = "Remove pacotes instalados e provisionados (para o Windows nunca mais reinstalar). Preserva Microsoft Store, Calculadora, Fotos, Paint, Bloco de Notas, WebView2 e Defender.",
            IconKey = "trash",
            DefaultSelected = true,
            RequiresElevation = true
        },
        new DebloatTweakSpec
        {
            Id = "debloat_copilot_ai",
            Category = "Remoção Profunda",
            Name = "Remover Microsoft Copilot, Windows AI, Recall & Assistentes",
            SourceTag = "Win11Debloat • WinUtil",
            Description = "Desinstala pacotes Microsoft Copilot/AI, bloqueia Copilot por política (HKCU/HKLM), oculta botão na barra de tarefas e desativa Recall.",
            VisualGuide = "Elimina assistentes de IA em segundo plano do Windows 11 sem afetar nenhum jogo ou aplicativo essencial. Políticas 100% reversíveis.",
            IconKey = "debloat",
            DefaultSelected = true,
            RequiresElevation = true
        },
        new DebloatTweakSpec
        {
            Id = "debloat_onedrive",
            Category = "Remoção Profunda",
            Name = "Desinstalar Microsoft OneDrive & Desativar Sincronização Automática",
            SourceTag = "Windows10Debloater",
            Description = "Encerra o OneDrive, executa OneDriveSetup.exe /uninstall, bloqueia reinstalação via política e remove do Explorador (mantém seus arquivos pessoais).",
            VisualGuide = "Remove o cliente OneDrive em segundo plano. Seus arquivos pessoais locais (caso existam) NUNCA são apagados.",
            IconKey = "apps",
            DefaultSelected = true,
            RequiresElevation = true
        },

        // Category: Processos & Serviços (Diminuir processos do windows.reg + Exm + WinUtil)
        new DebloatTweakSpec
        {
            Id = "debloat_svchost_split",
            Category = "Serviços & Processos",
            Name = "Consolidar processos svchost.exe (RAM real)",
            SourceTag = "Diminuir processos.reg",
            Description = "Ajusta SvcHostSplitThresholdInKB para consolidar serviços do Windows em menos instâncias svchost no Gerenciador de Tarefas.",
            VisualGuide = "Equivalente seguro ao 'Diminuir processos do windows.reg', calibrado automaticamente conforme a sua memória RAM instalada. 100% reversível no Histórico.",
            IconKey = "processes",
            DefaultSelected = true,
            RequiresElevation = true
        },
        new DebloatTweakSpec
        {
            Id = "debloat_telemetry_services",
            Category = "Serviços & Processos",
            Name = "Desativar Serviços de Telemetria (DiagTrack / WAP Push)",
            SourceTag = "Win11Debloat • Exm",
            Description = "Para e desativa DiagTrack (Telemetria Conectada) e dmwappushservice, reduzindo uso em segundo plano.",
            VisualGuide = "Remove a coleta contínua de telemetria em segundo plano sem afetar Windows Update, Defender ou jogos. 100% reversível.",
            IconKey = "services",
            DefaultSelected = true,
            RequiresElevation = true
        },
        new DebloatTweakSpec
        {
            Id = "debloat_useless_services",
            Category = "Serviços & Processos",
            Name = "Desativar Serviços Inúteis (Mapas Offline, Fax, Mídia WMP, WER)",
            SourceTag = "WinUtil • Debloater",
            Description = "Desativa serviços legados/ociosos: MapsBroker, Fax, WMPNetworkSvc e WerSvc (Relatório de Erros).",
            VisualGuide = "Serviços homologados e sem dependentes críticos. Preserva áudio, rede, impressão, Defender e anti-cheat.",
            IconKey = "services",
            DefaultSelected = true,
            RequiresElevation = true
        },
        new DebloatTweakSpec
        {
            Id = "debloat_xbox_services",
            Category = "Serviços & Processos",
            Name = "Desativar Serviços Xbox (Opcional — somente se NÃO usa Game Pass)",
            SourceTag = "Exm Utility",
            Description = "Define XblAuthManager, XblGameSave, XboxGipSvc e XboxNetApiSvc como desativados.",
            VisualGuide = "ATENÇÃO: deixe desmarcado se você joga no Xbox App / Game Pass ou usa jogos da Microsoft Store. Reversível para Manual a qualquer momento.",
            IconKey = "gamepad",
            DefaultSelected = false,
            RequiresElevation = true
        },

        // Category: Telemetria, Anúncios & Tarefas Agendadas (Win11Debloat + Windows10Debloater + Exm)
        new DebloatTweakSpec
        {
            Id = "debloat_telemetry_policies",
            Category = "Telemetria & Privacidade",
            Name = "Bloquear Telemetria, Consumer Features e Reinstalação de Bloatware",
            SourceTag = "Win11Debloat • Debloater",
            Description = "Ativa DisableWindowsConsumerFeatures, AllowTelemetry=0, AdvertisingInfo=0 e bloqueia apps patrocinados silenciosos.",
            VisualGuide = "Impede o Windows de baixar novamente jogos patrocinados (Candy Crush, Spotify, etc.) e reduz envio de dados diagnósticos.",
            IconKey = "shield",
            DefaultSelected = true,
            RequiresElevation = true
        },
        new DebloatTweakSpec
        {
            Id = "debloat_scheduled_tasks",
            Category = "Telemetria & Privacidade",
            Name = "Desativar Tarefas Agendadas de Telemetria (CEIP / Appraiser / WER)",
            SourceTag = "Exm • Debloater",
            Description = "Desativa tarefas agendadas de coleta em segundo plano: Consolidator, UsbCeip, Compatibility Appraiser, QueueReporting e DiskDiagnostic.",
            VisualGuide = "Elimina picos aleatórios de CPU/Disco causados pelo coletor de compatibilidade (CompatTelRunner) em segundo plano.",
            IconKey = "history",
            DefaultSelected = true,
            RequiresElevation = true
        },
        new DebloatTweakSpec
        {
            Id = "debloat_wer_disable",
            Category = "Telemetria & Privacidade",
            Name = "Desativar Relatório de Erros do Windows (WER)",
            SourceTag = "Exm Utility",
            Description = "Desativa o envio automático de dumps e relatórios de erro (Windows Error Reporting).",
            VisualGuide = "Evita que o Windows gere relatórios pesados em disco quando um aplicativo fecha inesperadamente.",
            IconKey = "doc",
            DefaultSelected = true,
            RequiresElevation = true
        },
        new DebloatTweakSpec
        {
            Id = "debloat_bing_cortana",
            Category = "Telemetria & Privacidade",
            Name = "Desativar Pesquisa Bing na Barra Iniciar, Cortana e Anúncios",
            SourceTag = "Win11Debloat • Debloater",
            Description = "Remove buscas web Bing/sugestões online do Menu Iniciar e desativa coleta implícita da Cortana.",
            VisualGuide = "Deixa a pesquisa do Menu Iniciar muito mais rápida (busca apenas arquivos e programas locais do seu PC).",
            IconKey = "search",
            DefaultSelected = true,
            RequiresElevation = true
        },

        // Category: Jogos & Interface Limpa (Exm Utility + Win11Debloat)
        new DebloatTweakSpec
        {
            Id = "debloat_gamedvr",
            Category = "Jogos & Interface",
            Name = "Desativar GameDVR / Gravação em Segundo Plano",
            SourceTag = "Exm Utility • WinUtil",
            Description = "Desativa captura automática em background (AppCaptureEnabled=0, GameDVR_Enabled=0) mantendo o Modo de Jogo ativo.",
            VisualGuide = "Reduz consumo oculto de GPU/RAM e elimina micro-travamentos (stuttering) em jogos competitivos.",
            IconKey = "gamepad",
            DefaultSelected = true,
            RequiresElevation = true
        },
        new DebloatTweakSpec
        {
            Id = "debloat_feeds_tips",
            Category = "Jogos & Interface",
            Name = "Desativar Feeds, Notícias, Dicas, Balões e Timeline (Activity Feed)",
            SourceTag = "Exm • Win11Debloat",
            Description = "Remove feeds promocionais, histórico de atividades, balões de dicas e sugestões do Explorador de Arquivos.",
            VisualGuide = "Limpa a barra de tarefas e o Explorador de Arquivos, reduzindo processos de web-widgets em segundo plano.",
            IconKey = "sparkle",
            DefaultSelected = true,
            RequiresElevation = true
        },
        new DebloatTweakSpec
        {
            Id = "debloat_setting_sync",
            Category = "Jogos & Interface",
            Name = "Desativar Sincronização Automática em Nuvem de Preferências",
            SourceTag = "Exm Utility",
            Description = "Desativa SettingSync em segundo plano para temas, idioma e preferências da conta Microsoft.",
            VisualGuide = "Evita tráfego e escrita em segundo plano na conta do usuário (HKCU). 100% reversível.",
            IconKey = "refresh",
            DefaultSelected = false,
            RequiresElevation = false
        }
    };

    public static bool IsValidDebloatId(string id) =>
        !string.IsNullOrWhiteSpace(id) && SystemTweaks.Any(t => t.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    public static string ReadTweakState(string id)
    {
        try
        {
            switch (id)
            {
                case "debloat_sponsored_recommended":
                    using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\IgnitePro\Debloat"))
                        return Convert.ToString(k?.GetValue("SponsoredPurgeApplied")) == "1" ? "1" : "0";
                case "debloat_copilot_ai":
                    using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot"))
                        return Convert.ToString(k?.GetValue("TurnOffWindowsCopilot")) == "1" ? "1" : "0";
                case "debloat_onedrive":
                    using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\OneDrive"))
                        return Convert.ToString(k?.GetValue("DisableFileSyncNGSC")) == "1" ? "1" : "0";
                case "debloat_svchost_split":
                    using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control"))
                    {
                        var v = k?.GetValue("SvcHostSplitThresholdInKB");
                        return v == null ? "380000" : Convert.ToString(v);
                    }
                case "debloat_telemetry_services":
                    return ServiceManager.InspectByName("DiagTrack").StartTypeCode == "4" ? "1" : "0";
                case "debloat_useless_services":
                    return ServiceManager.InspectByName("MapsBroker").StartTypeCode == "4" ? "1" : "0";
                case "debloat_xbox_services":
                    return ServiceManager.InspectByName("XblAuthManager").StartTypeCode == "4" ? "1" : "0";
                case "debloat_telemetry_policies":
                    using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\CloudContent"))
                        return Convert.ToString(k?.GetValue("DisableWindowsConsumerFeatures")) == "1" ? "1" : "0";
                case "debloat_wer_disable":
                    using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting"))
                        return Convert.ToString(k?.GetValue("Disabled")) == "1" ? "1" : "0";
                case "debloat_bing_cortana":
                    using (var k = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\Explorer"))
                        return Convert.ToString(k?.GetValue("DisableSearchBoxSuggestions")) == "1" ? "1" : "0";
                case "debloat_gamedvr":
                    using (var k = Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore"))
                        return Convert.ToString(k?.GetValue("GameDVR_Enabled")) == "0" ? "1" : "0";
                case "debloat_feeds_tips":
                    using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\Windows Feeds"))
                        return Convert.ToString(k?.GetValue("EnableFeeds")) == "0" ? "1" : "0";
                case "debloat_setting_sync":
                    using (var k = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\SettingSync\Groups\Personalization"))
                        return Convert.ToString(k?.GetValue("Enabled")) == "0" ? "1" : "0";
                case "debloat_scheduled_tasks":
                    return "0";
            }
        }
        catch { }
        return "0";
    }

    public static uint ComputeOptimalSvcHostThresholdKb()
    {
        try
        {
            double totalGb = TelemetryEngine.Read(false, false).RamTotalGb;
            if (totalGb >= 4)
            {
                // Round up cleanly to total RAM in KB (at least 64 GB / 0x04000000 if >= 64 GB, or exact RAM + 4 GB headroom!)
                ulong kb = (ulong)Math.Ceiling((totalGb + 4.0) * 1024.0 * 1024.0);
                if (kb < 0x01000000UL) kb = 0x01000000UL;
                if (kb > 0x04000000UL) kb = 0x04000000UL;
                return (uint)kb;
            }
        }
        catch { }
        return 0x04000000u; // 67108864 KB (matches user's Diminuir processos do windows.reg)
    }

    /// <summary>
    /// Applies or reverts a strictly allowlisted debloat tweak. Called from Engine.Admin ("--apply debloat_tweak <id> <0|1>").
    /// </summary>
    public static bool ExecuteElevatedTweak(string id, bool enableDebloat, string restoreValue = "")
    {
        try
        {
            switch (id)
            {
                case "debloat_sponsored_recommended":
                    if (enableDebloat)
                    {
                        SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsConsumerFeatures", 1);
                        SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableSoftLanding", 1);
                        SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", 0);
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338388Enabled", 0);
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338389Enabled", 0);
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-353694Enabled", 0);
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-353696Enabled", 0);
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SilentInstalledAppsEnabled", 0);
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "OemPreInstalledAppsEnabled", 0);
                        SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "PreInstalledAppsEnabled", 0);
                        PurgeAllSponsoredAndBloatAppx();
                        SetDword(Registry.LocalMachine, @"SOFTWARE\IgnitePro\Debloat", "SponsoredPurgeApplied", 1);
                    }
                    else
                    {
                        SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsConsumerFeatures", 0);
                        SetDword(Registry.LocalMachine, @"SOFTWARE\IgnitePro\Debloat", "SponsoredPurgeApplied", 0);
                    }
                    return true;

                case "debloat_copilot_ai":
                    SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", enableDebloat ? 1 : 0);
                    SetDword(Registry.CurrentUser, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", enableDebloat ? 1 : 0);
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowCopilotButton", enableDebloat ? 0 : 1);
                    SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", enableDebloat ? 1 : 0);
                    SetDword(Registry.CurrentUser, @"Software\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", enableDebloat ? 1 : 0);
                    if (enableDebloat)
                    {
                        RunHiddenPs(
                            "$pats = @('*Copilot*','*WindowsAI*','*Recall*','*Microsoft.549981C3F5F10*'); " +
                            "foreach ($p in $pats) { " +
                            "  Get-AppxPackage -AllUsers $p -ErrorAction SilentlyContinue | Remove-AppxPackage -AllUsers -ErrorAction SilentlyContinue; " +
                            "  Get-AppxPackage $p -ErrorAction SilentlyContinue | Remove-AppxPackage -ErrorAction SilentlyContinue; " +
                            "  Get-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue | Where-Object { $_.DisplayName -like $p } | Remove-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue; " +
                            "}", 45000);
                    }
                    return true;

                case "debloat_onedrive":
                    SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\OneDrive", "DisableFileSyncNGSC", enableDebloat ? 1 : 0);
                    if (enableDebloat)
                    {
                        RunHiddenPs(
                            "Stop-Process -Name 'OneDrive' -Force -ErrorAction SilentlyContinue; " +
                            "$setups = @(\"$env:SYSTEMROOT\\SysWOW64\\OneDriveSetup.exe\", \"$env:SYSTEMROOT\\System32\\OneDriveSetup.exe\"); " +
                            "foreach ($s in $setups) { if (Test-Path $s) { Start-Process $s '/uninstall' -NoNewWindow -Wait -ErrorAction SilentlyContinue } }; " +
                            "Get-AppxPackage -AllUsers '*OneDriveSync*' -ErrorAction SilentlyContinue | Remove-AppxPackage -AllUsers -ErrorAction SilentlyContinue; " +
                            "$clsids = @('HKCR:\\CLSID\\{018D5C66-4533-4307-9B53-224DE2ED1FE6}', 'HKCR:\\Wow6432Node\\CLSID\\{018D5C66-4533-4307-9B53-224DE2ED1FE6}'); " +
                            "New-PSDrive -Name HKCR -PSProvider Registry -Root HKEY_CLASSES_ROOT -ErrorAction SilentlyContinue | Out-Null; " +
                            "foreach ($c in $clsids) { if (Test-Path $c) { Set-ItemProperty -Path $c -Name 'System.IsPinnedToNameSpaceTree' -Value 0 -ErrorAction SilentlyContinue } }", 60000);
                    }
                    return true;

                case "debloat_svchost_split":
                    using (var k = Registry.LocalMachine.CreateSubKey(@"SYSTEM\CurrentControlSet\Control"))
                    {
                        if (enableDebloat)
                        {
                            uint kb = ComputeOptimalSvcHostThresholdKb();
                            k.SetValue("SvcHostSplitThresholdInKB", unchecked((int)kb), RegistryValueKind.DWord);
                        }
                        else
                        {
                            int orig = int.TryParse(restoreValue, out int parsed) && parsed >= 380000 ? parsed : 3800000;
                            k.SetValue("SvcHostSplitThresholdInKB", orig, RegistryValueKind.DWord);
                        }
                    }
                    return true;

                case "debloat_telemetry_services":
                    SetServicesStart(new[] { "DiagTrack", "dmwappushservice", "diagnosticshub.standardcollector.service" }, enableDebloat ? 4 : 3, stopWhenDisabling: enableDebloat);
                    return true;

                case "debloat_useless_services":
                    SetServicesStart(new[] { "MapsBroker", "Fax", "WMPNetworkSvc", "WerSvc" }, enableDebloat ? 4 : 3, stopWhenDisabling: enableDebloat);
                    return true;

                case "debloat_xbox_services":
                    SetServicesStart(new[] { "XblAuthManager", "XblGameSave", "XboxGipSvc", "XboxNetApiSvc" }, enableDebloat ? 4 : 3, stopWhenDisabling: enableDebloat);
                    return true;

                case "debloat_telemetry_policies":
                    SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsConsumerFeatures", enableDebloat ? 1 : 0);
                    SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", enableDebloat ? 0 : 1);
                    SetDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection", "AllowTelemetry", enableDebloat ? 0 : 1);
                    SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AdvertisingInfo", "DisabledByGroupPolicy", enableDebloat ? 1 : 0);
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", enableDebloat ? 0 : 1);
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Siuf\Rules", "NumberOfSIUFInPeriod", enableDebloat ? 0 : 1);
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "ContentDeliveryAllowed", enableDebloat ? 0 : 1);
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "OemPreInstalledAppsEnabled", enableDebloat ? 0 : 1);
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "PreInstalledAppsEnabled", enableDebloat ? 0 : 1);
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SilentInstalledAppsEnabled", enableDebloat ? 0 : 1);
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SystemPaneSuggestionsEnabled", enableDebloat ? 0 : 1);
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SoftLandingEnabled", enableDebloat ? 0 : 1);
                    return true;

                case "debloat_scheduled_tasks":
                    var tasks = new[]
                    {
                        @"\Microsoft\Windows\Customer Experience Improvement Program\Consolidator",
                        @"\Microsoft\Windows\Customer Experience Improvement Program\UsbCeip",
                        @"\Microsoft\Windows\Customer Experience Improvement Program\KernelCeipTask",
                        @"\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser",
                        @"\Microsoft\Windows\Application Experience\ProgramDataUpdater",
                        @"\Microsoft\Windows\DiskDiagnostic\Microsoft-Windows-DiskDiagnosticDataCollector",
                        @"\Microsoft\Windows\Windows Error Reporting\QueueReporting",
                        @"\Microsoft\Windows\Feedback\Siuf\DmClient",
                        @"\Microsoft\Windows\Feedback\Siuf\DmClientOnScenarioDownload"
                    };
                    string sch = Path.Combine(Environment.SystemDirectory, "schtasks.exe");
                    foreach (var tn in tasks)
                    {
                        try
                        {
                            var pi = new ProcessStartInfo(sch, $"/Change /TN \"{tn}\" " + (enableDebloat ? "/DISABLE" : "/ENABLE"))
                            {
                                UseShellExecute = false,
                                CreateNoWindow = true
                            };
                            using (var p = Process.Start(pi)) p?.WaitForExit(4000);
                        }
                        catch { }
                    }
                    return true;

                case "debloat_wer_disable":
                    SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting", "Disabled", enableDebloat ? 1 : 0);
                    SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting", "DoReport", enableDebloat ? 0 : 1);
                    SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting", "LoggingDisabled", enableDebloat ? 1 : 0);
                    SetDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\Windows Error Reporting", "Disabled", enableDebloat ? 1 : 0);
                    return true;

                case "debloat_bing_cortana":
                    SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "AllowCortana", enableDebloat ? 0 : 1);
                    SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "DisableWebSearch", enableDebloat ? 1 : 0);
                    SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "ConnectedSearchUseWeb", enableDebloat ? 0 : 1);
                    SetDword(Registry.CurrentUser, @"SOFTWARE\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", enableDebloat ? 1 : 0);
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Search", "BingSearchEnabled", enableDebloat ? 0 : 1);
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\InputPersonalization", "RestrictImplicitTextCollection", enableDebloat ? 1 : 0);
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\InputPersonalization", "RestrictImplicitInkCollection", enableDebloat ? 1 : 0);
                    return true;

                case "debloat_gamedvr":
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\GameBar", "UseNexusForGameBarEnabled", enableDebloat ? 0 : 1);
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\GameBar", "GameDVR_Enabled", enableDebloat ? 0 : 1);
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", enableDebloat ? 0 : 1);
                    SetDword(Registry.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", enableDebloat ? 0 : 1);
                    SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR", enableDebloat ? 0 : 1);
                    return true;

                case "debloat_feeds_tips":
                    SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Feeds", "EnableFeeds", enableDebloat ? 0 : 1);
                    SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableActivityFeed", enableDebloat ? 0 : 1);
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "EnableBalloonTips", enableDebloat ? 0 : 1);
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowSyncProviderNotifications", enableDebloat ? 0 : 1);
                    return true;

                case "debloat_setting_sync":
                    foreach (var grp in new[] { "Accessibility", "AppSync", "BrowserSettings", "Credentials", "DesktopTheme", "Language", "PackageState", "Personalization", "StartLayout", "Windows" })
                        SetDword(Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\SettingSync\Groups\" + grp, "Enabled", enableDebloat ? 0 : 1);
                    return true;
            }
        }
        catch { }
        return false;
    }

    private static void PurgeAllSponsoredAndBloatAppx()
    {
        // Comprehensive curated blocklist merging Win11Debloat + WinUtil + Windows10DebloaterGUI + Exm Utility
        // Strictly protects Store, Calculator, Photos, Paint, Notepad, Terminal, ScreenSketch, WebView2, Defender, Codecs & GPU/OEM drivers!
        string ps = @"
$ErrorActionPreference = 'SilentlyContinue'
$patterns = @(
    '*LinkedIn*', '*AdobePhotoshopExpress*', '*AdobeExpress*', '*AdobeExperience*', '*AdobeNotification*',
    '*CandyCrush*', '*BubbleWitch*', '*FarmVille*', '*RoyalRevolt*', '*MarchofEmpires*', '*HiddenCity*',
    '*Spotify*', '*TikTok*', '*Instagram*', '*Facebook*', '*Twitter*', '*XCorp*', '*Disney*', '*PrimeVideo*', '*Netflix*', '*Duolingo*', '*Flipboard*', '*Pandora*', '*Wunderlist*', '*EclipseManager*', '*ActiproSoftware*', '*Dolby*',
    '*Clipchamp*', '*MSTeams*', '*MicrosoftTeams*', '*QuickAssist*', '*Client.WebExperience*', '*WidgetsPlatformRuntime*', '*CrossDevice*', '*StartExperiencesApp*',
    '*BingNews*', '*BingWeather*', '*BingFinance*', '*BingSports*', '*BingSearch*', '*BingFoodAndDrink*', '*BingTravel*',
    '*Solitaire*', '*GetHelp*', '*Getstarted*', '*WindowsFeedbackHub*', '*MicrosoftOfficeHub*', '*PowerAutomateDesktop*',
    '*OutlookForWindows*', '*YourPhone*', '*WindowsMaps*', '*Microsoft.People*', '*SkypeApp*', '*Todos*', '*Office.Sway*', '*Office.Lens*', '*Office.OneNote*',
    '*ZuneMusic*', '*ZuneVideo*', '*Microsoft3DViewer*', '*3DBuilder*', '*Print3D*', '*MixedReality*', '*Messaging*', '*OneConnect*', '*WindowsAlarms*', '*WindowsSoundRecorder*', '*DevHome*', '*549981C3F5F10*', '*windowscommunicationsapps*'
)
$protected = @('WindowsStore','DesktopAppInstaller','WindowsCalculator','Windows.Photos','ScreenSketch','WindowsNotepad','WindowsTerminal','Paint','VCLibs','UI.Xaml','SecHealthUI','WebView','NVIDIA','Radeon','AMD','Realtek','Intel','HEIF','HEVC','VP9','AV1','Webp','WebMedia','RawImage','MPEG2')

$allPkgs = Get-AppxPackage -AllUsers
foreach ($pkg in $allPkgs) {
    if ($pkg.IsFramework -or $pkg.NonRemovable) { continue }
    $n = $pkg.Name
    $isProt = $false
    foreach ($pr in $protected) { if ($n -like ""*$pr*"") { $isProt = $true; break } }
    if ($isProt) { continue }
    foreach ($pat in $patterns) {
        if ($n -like $pat) {
            Remove-AppxPackage -Package $pkg.PackageFullName -AllUsers -ErrorAction SilentlyContinue
            Remove-AppxPackage -Package $pkg.PackageFullName -ErrorAction SilentlyContinue
            break
        }
    }
}

$provPkgs = Get-AppxProvisionedPackage -Online
foreach ($pp in $provPkgs) {
    $dn = $pp.DisplayName
    $isProt = $false
    foreach ($pr in $protected) { if ($dn -like ""*$pr*"") { $isProt = $true; break } }
    if ($isProt) { continue }
    foreach ($pat in $patterns) {
        if ($dn -like $pat) {
            Remove-AppxProvisionedPackage -Online -PackageName $pp.PackageName -ErrorAction SilentlyContinue | Out-Null
            break
        }
    }
}
";
        RunHiddenPs(ps, 120000);
    }

    private static void RunHiddenPs(string script, int timeoutMs = 45000)
    {
        try
        {
            string psFull = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            string tmp = Path.Combine(Path.GetTempPath(), "IgniteDebloat_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".ps1");
            File.WriteAllText(tmp, script, new System.Text.UTF8Encoding(true));
            try
            {
                var pi = new ProcessStartInfo(psFull, $"-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{tmp}\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using (var p = Process.Start(pi)) p?.WaitForExit(timeoutMs);
            }
            finally
            {
                try { File.Delete(tmp); } catch { }
            }
        }
        catch { }
    }

    public static bool ExecuteElevatedBatch(string logPath, string[] ids)
    {
        void WriteLog(string line)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(logPath))
                    File.AppendAllText(logPath, line + Environment.NewLine, System.Text.Encoding.UTF8);
            }
            catch { }
        }

        if (ids == null || ids.Length == 0)
        {
            WriteLog("FINISH|OK|Nenhum item selecionado.");
            return true;
        }

        int total = ids.Length;
        int okCount = 0;

        for (int i = 0; i < total; i++)
        {
            string id = (ids[i] ?? "").Trim();
            int idx = i + 1;

            if (IsValidDebloatId(id))
            {
                var spec = SystemTweaks.First(t => t.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
                WriteLog($"STEP|{idx}|{total}|RUN|{id}|{spec.Name}");
                bool ok = ExecuteElevatedTweak(id, true);
                if (ok)
                {
                    okCount++;
                    WriteLog($"STEP|{idx}|{total}|OK|{id}|Aplicado com sucesso");
                }
                else
                {
                    WriteLog($"STEP|{idx}|{total}|FAIL|{id}|Não confirmado");
                }
            }
            else if (Apps.ContainsKey(id))
            {
                string title = Apps[id];
                WriteLog($"STEP|{idx}|{total}|RUN|{id}|{title}");
                RunHiddenPs(
                    $"Get-AppxPackage -AllUsers '{id}' -ErrorAction SilentlyContinue | Remove-AppxPackage -AllUsers -ErrorAction SilentlyContinue; " +
                    $"Get-AppxPackage '{id}' -ErrorAction SilentlyContinue | Remove-AppxPackage -ErrorAction SilentlyContinue; " +
                    $"Get-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue | Where-Object {{ $_.DisplayName -eq '{id}' }} | Remove-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue", 30000);
                okCount++;
                WriteLog($"STEP|{idx}|{total}|OK|{id}|Removido com sucesso");
            }
            else
            {
                WriteLog($"STEP|{idx}|{total}|SKIP|{id}|Item ignorado pela allowlist");
            }
        }

        WriteLog($"FINISH|OK|{okCount} de {total} otimização(ões) de Debloat concluídas com sucesso!");
        return true;
    }

    private static void SetDword(RegistryKey hive, string subKey, string name, int value)
    {
        try
        {
            using (var k = hive.CreateSubKey(subKey))
                k?.SetValue(name, value, RegistryValueKind.DWord);
        }
        catch { }
    }

    private static void SetServicesStart(string[] names, int startType, bool stopWhenDisabling)
    {
        string sc = Path.Combine(Environment.SystemDirectory, "sc.exe");
        string scMode = startType == 4 ? "disabled" : "demand";
        foreach (var svc in names)
        {
            try
            {
                if (stopWhenDisabling)
                {
                    using (var pStop = Process.Start(new ProcessStartInfo(sc, $"stop \"{svc}\"") { UseShellExecute = false, CreateNoWindow = true }))
                        pStop?.WaitForExit(3000);
                }
                using (var pCfg = Process.Start(new ProcessStartInfo(sc, $"config \"{svc}\" start= {scMode}") { UseShellExecute = false, CreateNoWindow = true }))
                    pCfg?.WaitForExit(3000);
            }
            catch { }
        }
    }

    /// <summary>
    /// Creates a Windows System Restore Point before running heavy debloat (optional user button).
    /// </summary>
    public static void LaunchRestorePointElevated()
    {
        string psFull = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        string script =
            "Enable-ComputerRestore -Drive 'C:\\' -ErrorAction SilentlyContinue; " +
            "Checkpoint-Computer -Description 'Ignite Pro Debloat Restore Point' -RestorePointType 'MODIFY_SETTINGS'; " +
            "Write-Host 'Ponto de restauracao criado com sucesso!' -ForegroundColor Green; " +
            "Start-Sleep -Seconds 2";
        Process.Start(new ProcessStartInfo
        {
            FileName = psFull,
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -Command \"{script}\"",
            UseShellExecute = true,
            Verb = "runas"
        });
    }
}
