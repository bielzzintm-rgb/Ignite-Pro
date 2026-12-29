using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

public static class Rules
{
    public const string AppVersion = "8.0.0.0";
    public const string DisplayVersion = "8.0";
    public const string CatalogVersion = "2026.12.28-r15";
    public const string Plan = "366ba081-540b-41f0-8485-51edda278bc1";

    // Official Windows Power Plan & Subgroup GUIDs
    public static readonly Guid SubProcessorGuid = new Guid("54533251-82be-4824-96c1-47b60b740d00");
    public static readonly Guid SubPciExpressGuid = new Guid("501a4d13-42af-4429-9fd1-a8218c268e20");
    public static readonly Guid SubUsbGuid = new Guid("2a737441-1930-4402-8d77-b2bebba308a3");

    public static readonly Guid CpMinCoresGuid = new Guid("0cc5b647-c1df-4637-891a-dec35c318583");
    public static readonly Guid CpMinCores1Guid = new Guid("0cc5b647-c1df-4637-891a-dec35c318584");
    public static readonly Guid CpMaxCoresGuid = new Guid("ea062031-0e34-4ff1-9b6d-eb1059334028");
    public static readonly Guid PerfBoostModeGuid = new Guid("be337238-0d82-4146-a960-4f3749d470c7");
    public static readonly Guid ProcThrottleMinGuid = new Guid("893dee8e-2bef-41e0-89c6-b55d0929964c");
    public static readonly Guid ProcThrottleMaxGuid = new Guid("bc5038f7-23e0-4960-96da-33abaf5935ec");
    public static readonly Guid ProcFreqMaxGuid = new Guid("75b0ae3f-bce0-45a7-8c89-c9611c25e100");
    public static readonly Guid PcieAspmGuid = new Guid("ee12f906-d277-404b-b6da-e5fa1a576df5");
    public static readonly Guid UsbSuspendGuid = new Guid("48e6b7a6-50f5-4782-a5d4-53bb8f07e226");

    public static readonly Guid UltimatePerformanceGuid = new Guid("e9a42b02-d5df-448d-aa00-03f14749eb61");
    public static readonly Guid HighPerformanceGuid = new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
    public static readonly Guid BalancedSchemeGuid = new Guid("381b4222-f694-41f0-9685-ff5bb260df2e");

    // P0 #5 Fix: Explicit immutable set of basic default debloat IDs (never dependent on Dictionary order!)
    public static readonly HashSet<string> BasicDefaultAppIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Clipchamp.Clipchamp",
        "Microsoft.BingNews",
        "Microsoft.MicrosoftSolitaireCollection"
    };

    public static readonly Dictionary<string, string> Apps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        {"Clipchamp.Clipchamp", "Clipchamp"},
        {"Microsoft.BingNews", "Notícias"},
        {"Microsoft.MicrosoftSolitaireCollection", "Solitaire"},
        {"Microsoft.BingWeather", "Clima"},
        {"Microsoft.Getstarted", "Dicas"},
        {"Microsoft.GetHelp", "Obter Ajuda"},
        {"Microsoft.WindowsFeedbackHub", "Hub de Comentários"},
        {"Microsoft.MicrosoftOfficeHub", "Microsoft 365 Hub"},
        {"Microsoft.ZuneMusic", "Media Player"},
        {"Microsoft.ZuneVideo", "Filmes e TV"},
        {"Microsoft.Microsoft3DViewer", "Visualizador 3D"},
        {"Microsoft.MicrosoftStickyNotes", "Notas Autoadesivas"},
        {"Microsoft.WindowsMaps", "Mapas"},
        {"Microsoft.People", "Pessoas"},
        {"Microsoft.PowerAutomateDesktop", "Power Automate"},
        {"Microsoft.549981C3F5F10", "Cortana"},
        {"Microsoft.SkypeApp", "Skype"},
        {"Microsoft.Todos", "Microsoft To Do"},
        {"Microsoft.OutlookForWindows", "Novo Outlook"},
        {"Microsoft.YourPhone", "Vincular ao Celular"},
        {"Microsoft.WindowsAlarms", "Relógio e Alarmes"},
        {"Microsoft.WindowsSoundRecorder", "Gravador de Voz"},
        {"Microsoft.BingSearch", "Pesquisa Bing"},
        {"MSTeams", "Microsoft Teams"},
        {"MicrosoftCorporationII.QuickAssist", "Assistência Rápida"},
        {"MicrosoftWindows.Client.WebExperience", "Widgets / Web Experience"},
        {"Microsoft.WidgetsPlatformRuntime", "Widgets Platform Runtime"},
        {"MicrosoftWindows.CrossDevice", "Cross Device (Celular)"},
        {"Microsoft.StartExperiencesApp", "Experiências do Menu Iniciar"},
        {"Microsoft.Copilot", "Microsoft Copilot"},
        {"Microsoft.DevHome", "Dev Home"},
        {"7EE7776C.LinkedInforWindows", "LinkedIn"},
        {"AdobeSystemsIncorporated.AdobePhotoshopExpress", "Adobe Express / Experience"},
        {"Microsoft.GamingApp", "Xbox"},
        {"Microsoft.XboxApp", "Xbox Console Companion"}
    };

    public static readonly Dictionary<string, string> AppDescriptions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        {"Clipchamp.Clipchamp", "Editor de vídeo da Microsoft"},
        {"Microsoft.BingNews", "Aplicativo de notícias MSN"},
        {"Microsoft.MicrosoftSolitaireCollection", "Coleção de jogos de cartas"},
        {"Microsoft.BingWeather", "Previsão do tempo MSN"},
        {"Microsoft.Getstarted", "Dicas iniciais do Windows"},
        {"Microsoft.GetHelp", "Assistente de suporte Microsoft"},
        {"Microsoft.WindowsFeedbackHub", "Envio de comentários à Microsoft"},
        {"Microsoft.MicrosoftOfficeHub", "Atalho web do Microsoft 365"},
        {"Microsoft.ZuneMusic", "Reprodutor de mídia nativo"},
        {"Microsoft.ZuneVideo", "Filmes e TV da Loja"},
        {"Microsoft.Microsoft3DViewer", "Visualizador de objetos 3D"},
        {"Microsoft.MicrosoftStickyNotes", "Notas pessoais — nunca pré-marcado"},
        {"Microsoft.WindowsMaps", "Mapas do Windows"},
        {"Microsoft.People", "Aplicativo de contatos"},
        {"Microsoft.PowerAutomateDesktop", "Automação de fluxo desktop"},
        {"Microsoft.549981C3F5F10", "Assistente legada Cortana"},
        {"Microsoft.SkypeApp", "Mensageiro Skype pré-instalado"},
        {"Microsoft.Todos", "Lista de tarefas Microsoft To Do"},
        {"Microsoft.OutlookForWindows", "Cliente web do Novo Outlook"},
        {"Microsoft.YourPhone", "Integração em segundo plano com celular"},
        {"Microsoft.WindowsAlarms", "App de alarmes e cronômetro"},
        {"Microsoft.WindowsSoundRecorder", "Gravador de áudio básico"},
        {"Microsoft.BingSearch", "Integração de busca web Bing"},
        {"MSTeams", "Cliente Microsoft Teams pré-instalado"},
        {"MicrosoftCorporationII.QuickAssist", "Assistência Rápida da Microsoft"},
        {"MicrosoftWindows.Client.WebExperience", "Painel de Widgets e notícias na barra de tarefas"},
        {"Microsoft.WidgetsPlatformRuntime", "Motor em segundo plano dos Widgets"},
        {"MicrosoftWindows.CrossDevice", "Serviço de integração entre dispositivos"},
        {"Microsoft.StartExperiencesApp", "Cartões e recomendações no Menu Iniciar"},
        {"Microsoft.Copilot", "Assistente Microsoft Copilot"},
        {"Microsoft.DevHome", "Painel Dev Home pré-instalado"},
        {"7EE7776C.LinkedInforWindows", "App patrocinado LinkedIn pré-instalado"},
        {"AdobeSystemsIncorporated.AdobePhotoshopExpress", "App patrocinado Adobe Express / Experience"},
        {"Microsoft.GamingApp", "Xbox / Game Pass — nunca pré-marcado"},
        {"Microsoft.XboxApp", "Xbox Console Companion — nunca pré-marcado"}
    };

    public static readonly Dictionary<string, string> Options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        {"SoftLandingEnabled", "Mostrar dicas do Windows"},
        {"SystemPaneSuggestionsEnabled", "Sugerir aplicativos no Iniciar"},
        {"SilentInstalledAppsEnabled", "Instalar aplicativos sugeridos"}
    };

    // Homologated optional services allowed for Manual <-> Disabled transition (only when stopped & no dependents)
    public static readonly Dictionary<string, string> Services = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        {"MapsBroker", "Mapas offline"},
        {"WMPNetworkSvc", "Compartilhamento de mídia do Windows"},
        {"Fax", "Envio e recebimento de fax"}
    };

    public static readonly Dictionary<string, string> ServiceImpacts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        {"MapsBroker", "Você perde o download e acesso automático a mapas offline do Windows."},
        {"WMPNetworkSvc", "Você perde o compartilhamento de bibliotecas do Windows Media Player na rede local."},
        {"Fax", "Você perde o envio e recebimento de fax pelo Windows."},
        {"Spooler", "Impressão local e virtual (incluindo PDF). Protegido contra desativação automática."},
        {"bthserv", "Conexões Bluetooth (fones, controles, teclados). Somente leitura até validação de pareamento."},
        {"XblAuthManager", "Autenticação Xbox Live / Game Pass. Protegido para preservar jogos da Loja."},
        {"XblGameSave", "Salvamento em nuvem de jogos Xbox. Protegido."},
        {"XboxGipSvc", "Suporte a controles Xbox. Protegido."},
        {"XboxNetApiSvc", "Rede multijogador Xbox. Protegido."},
        {"WSearch", "Indexação de busca do Windows e Outlook. Somente leitura por padrão."},
        {"WinDefend", "Proteção antivírus Microsoft Defender. Protegido."},
        {"mpssvc", "Firewall do Windows Defender. Protegido."},
        {"wuauserv", "Atualizações de segurança do Windows Update. Protegido."},
        {"RpcSs", "Chamada de Procedimento Remoto essencial ao sistema. Protegido."},
        {"PlugPlay", "Detecção de dispositivos e drivers. Protegido."},
        {"Audiosrv", "Serviço de áudio do Windows. Protegido."},
        {"AudioEndpointBuilder", "Dispositivos de saída e microfone. Protegido."},
        {"CryptSvc", "Serviços de criptografia e certificados. Protegido."},
        {"msiserver", "Windows Installer. Protegido."},
        {"TrustedInstaller", "Instalador de Módulos do Windows. Protegido."}
    };

    public static readonly HashSet<string> ProtectedServices = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "WinDefend", "Sense", "WdNisSvc", "SecurityHealthService", "wscsvc",
        "mpssvc", "BFE", "wuauserv", "UsoSvc", "BITS", "DoSvc",
        "RpcSs", "RpcEptMapper", "DcomLaunch", "PlugPlay", "Power",
        "EventLog", "LSM", "SamSs", "ProfSvc", "UserManager", "BrokerInfrastructure",
        "Audiosrv", "AudioEndpointBuilder", "Dhcp", "Dnscache", "nsi", "NlaSvc", "netprofm", "LanmanWorkstation",
        "CryptSvc", "KeyIso", "VaultSvc", "msiserver", "TrustedInstaller", "Appinfo",
        "vds", "VSS", "SDRSVC", "Spooler", "XblAuthManager", "XblGameSave", "XboxGipSvc", "XboxNetApiSvc",
        "vgc", "vgk", "BEService", "EasyAntiCheat", "EasyAntiCheat_EOS", "FACEITService"
    };

    public static readonly HashSet<string> ProtectedProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Idle", "Registry", "smss", "csrss", "wininit", "services", "lsass", "lsaiso",
        "winlogon", "fontdrvhost", "dwm", "svchost", "Memory Compression", "MsMpEng", "NisSrv",
        "SecurityHealthService", "SecurityHealthSystray", "SgrmBroker", "conhost", "sihost",
        "taskhostw", "explorer", "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost",
        "vgc", "vgtray", "BEService", "EasyAntiCheat", "EasyAntiCheat_EOS", "IgnitePro", "audiodg"
    };

    public static readonly HashSet<string> AllowedPowerKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "CPMINCORES", "CPMINCORES1", "CPMAXCORES", "PERFBOOSTMODE",
        "PROCTHROTTLEMIN", "PROCTHROTTLEMAX", "PROCFREQMAX",
        "PCIE_ASPM", "USB_SUSPEND"
    };

    public static readonly HashSet<string> AllowedElevationActions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "plan", "power_ac", "gamer_on", "gamer_off",
        "service_mode", "service_start", "service_stop",
        "dns_set", "dns_dhcp",
        "edge_uninstall", "edge_block_reinstall",
        "memory_clean", "debloat_tweak", "debloat_batch",
        "live_hags", "live_net_usb"
    };

    public static bool Allowed(string id) =>
        !string.IsNullOrWhiteSpace(id) &&
        (Apps.ContainsKey(id) || Options.ContainsKey(id) || Services.ContainsKey(id));

    public static bool IsProtectedService(string name) =>
        string.IsNullOrWhiteSpace(name) || ProtectedServices.Contains(name);

    public static bool IsProtectedProcess(string name) =>
        string.IsNullOrWhiteSpace(name) || ProtectedProcesses.Contains(name);

    public static bool Default(string id, int level)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        // Explicit IDs only — never depends on dictionary enumeration order, never pre-selects Notes/Xbox/Store/Services
        if (BasicDefaultAppIds.Contains(id) && Apps.ContainsKey(id)) return true;
        if (level >= 1 && Options.ContainsKey(id)) return true;
        return false;
    }

    public static bool CanUndo(string expected, string actual) =>
        expected != null && actual != null && string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase);

    public static string[] Filter(IEnumerable<string> s) =>
        s == null ? Array.Empty<string>() : s.Where(Allowed).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    public static bool GuidOK(string s) =>
        !string.IsNullOrWhiteSpace(s) && Guid.TryParseExact(s.Trim(), "D", out _);

    public static bool ValidPowerValue(string key, int val)
    {
        if (string.IsNullOrWhiteSpace(key)) return false;
        switch (key.ToUpperInvariant())
        {
            case "CPMINCORES":
            case "CPMINCORES1":
            case "CPMAXCORES":
            case "PROCTHROTTLEMIN":
            case "PROCTHROTTLEMAX":
                return val >= 0 && val <= 100;
            case "PERFBOOSTMODE":
                return val >= 0 && val <= 6;
            case "PROCFREQMAX":
                return val >= 0 && val <= 10000; // 0 = unlimited MHz
            case "PCIE_ASPM":
                return val >= 0 && val <= 2;
            case "USB_SUSPEND":
                return val == 0 || val == 1;
            default:
                return false;
        }
    }

    public static bool ValidServiceStartMode(string serviceName, string targetStart)
    {
        if (!Services.ContainsKey(serviceName) || IsProtectedService(serviceName)) return false;
        return targetStart == "3" || targetStart == "4"; // Only Manual (3) <-> Disabled (4)
    }

    public static bool ValidDnsTarget(string dnsProfile)
    {
        return dnsProfile == "cloudflare" || dnsProfile == "google" || dnsProfile == "quad9" || dnsProfile == "dhcp";
    }

    public static bool SafeAdapterName(string name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length <= 128 && Regex.IsMatch(name, @"^[a-zA-Z0-9\s\-_().#]+$");

    public static string Percent(double x) =>
        double.IsNaN(x) || double.IsInfinity(x) ? "—" : Math.Max(0, Math.Min(100, x)).ToString("0") + "%";

    public static string FormatGhz(double mhz) =>
        double.IsNaN(mhz) || mhz <= 0 ? "—" : (mhz / 1000.0).ToString("0.00") + " GHz";
}

public class BatchStep
{
    public string Id { get; set; }
    public string Name { get; set; }
    public string TargetId { get; set; }
    public string DependsOnId { get; set; }
    public Func<StepOutcome> Work { get; set; }
}

public enum StepStatus
{
    Applied,
    AlreadySet,
    Skipped,
    Refused,
    Failed,
    Indeterminate
}

public class StepOutcome
{
    public StepStatus Status { get; set; }
    public string Message { get; set; }
}

public class BatchResultItem
{
    public string StepId { get; set; }
    public string Name { get; set; }
    public StepStatus Status { get; set; }
    public string Message { get; set; }
}

public static class DependencyBatchExecutor
{
    public static List<BatchResultItem> Execute(
        IList<BatchStep> steps,
        Func<bool> isCancelled = null,
        Action<int, int, string> onProgress = null)
    {
        var results = new List<BatchResultItem>();
        var statusMap = new Dictionary<string, StepStatus>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            if (isCancelled != null && isCancelled())
            {
                results.Add(new BatchResultItem
                {
                    StepId = step.Id,
                    Name = step.Name,
                    Status = StepStatus.Skipped,
                    Message = "Cancelado antes de iniciar."
                });
                statusMap[step.Id] = StepStatus.Skipped;
                continue;
            }

            if (!string.IsNullOrEmpty(step.DependsOnId) &&
                statusMap.TryGetValue(step.DependsOnId, out var depStatus) &&
                depStatus != StepStatus.Applied && depStatus != StepStatus.AlreadySet)
            {
                var skipped = new BatchResultItem
                {
                    StepId = step.Id,
                    Name = step.Name,
                    Status = StepStatus.Skipped,
                    Message = "Ignorado porque a etapa dependente falhou ou foi recusada."
                };
                results.Add(skipped);
                statusMap[step.Id] = StepStatus.Skipped;
                continue;
            }

            onProgress?.Invoke(i + 1, steps.Count, step.Name);
            try
            {
                var outcome = step.Work();
                results.Add(new BatchResultItem
                {
                    StepId = step.Id,
                    Name = step.Name,
                    Status = outcome.Status,
                    Message = outcome.Message
                });
                statusMap[step.Id] = outcome.Status;
            }
            catch (OperationCanceledException)
            {
                results.Add(new BatchResultItem
                {
                    StepId = step.Id,
                    Name = step.Name,
                    Status = StepStatus.Skipped,
                    Message = "Cancelado pelo usuário."
                });
                statusMap[step.Id] = StepStatus.Skipped;
            }
            catch (TimeoutException ex)
            {
                results.Add(new BatchResultItem
                {
                    StepId = step.Id,
                    Name = step.Name,
                    Status = StepStatus.Indeterminate,
                    Message = ex.Message
                });
                statusMap[step.Id] = StepStatus.Indeterminate;
            }
            catch (UnauthorizedAccessException ex)
            {
                results.Add(new BatchResultItem
                {
                    StepId = step.Id,
                    Name = step.Name,
                    Status = StepStatus.Refused,
                    Message = ex.Message
                });
                statusMap[step.Id] = StepStatus.Refused;
            }
            catch (Exception ex)
            {
                results.Add(new BatchResultItem
                {
                    StepId = step.Id,
                    Name = step.Name,
                    Status = StepStatus.Failed,
                    Message = ex.Message
                });
                statusMap[step.Id] = StepStatus.Failed;
            }
        }

        return results;
    }
}
