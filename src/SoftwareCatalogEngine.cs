using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

public class CuratedSoftwareItem
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Vendor { get; set; } = "";
    public string Category { get; set; } = "";
    public string Description { get; set; } = "";
    public string IconKey { get; set; } = "apps";
    public string[] WingetIds { get; set; } = Array.Empty<string>();
    public string DirectDownloadResolver { get; set; } = ""; // "amd_adrenalin" | "nvidia_app"
    public string OfficialUrl { get; set; } = "";
    public string[] DetectKeywords { get; set; } = Array.Empty<string>();
    public string GpuVendorHint { get; set; } = ""; // "AMD", "NVIDIA", "Intel", or ""
    public bool RecommendedPostFormat { get; set; }
    public bool SupportsCustomLocation { get; set; } = true;
    public bool IsDirectVendorInstaller => !string.IsNullOrWhiteSpace(DirectDownloadResolver);
    public bool IsWebPortalOnly => (WingetIds == null || WingetIds.Length == 0) && !IsDirectVendorInstaller && !string.IsNullOrWhiteSpace(OfficialUrl);
}

/// <summary>
/// Curated, strictly allowlisted catalog of official drivers, runtimes (Visual C++, DirectX, .NET, WebView2),
/// GPU suites (AMD Adrenalin, NVIDIA App, Intel DSA), browsers, archivers, and gaming essentials.
/// Installs exclusively via Microsoft's official `winget` source or verified manufacturer HTTPS portals.
/// </summary>
public static class SoftwareCatalogEngine
{
    private static readonly Regex SafeWingetIdRegex =
        new Regex(@"^[A-Za-z0-9][A-Za-z0-9.\-+_]{2,80}$", RegexOptions.Compiled);

    public static readonly CuratedSoftwareItem[] Catalog =
    {
        // ==================== GPU & DRIVERS OFICIAIS ====================
        new CuratedSoftwareItem
        {
            Id = "gpu_amd_adrenalin",
            Name = "AMD Software: Adrenalin Edition",
            Vendor = "AMD",
            Category = "GPU & Drivers Oficiais",
            Description = "Baixa e executa o instalador oficial WHQL da AMD direto no app (Radeon Anti-Lag, FSR, curvas de fan e chipset).",
            IconKey = "gpu",
            DirectDownloadResolver = "amd_adrenalin",
            OfficialUrl = "https://www.amd.com/en/support/download/drivers.html",
            DetectKeywords = new[] { "AMD Software", "Adrenalin" },
            GpuVendorHint = "AMD"
        },
        new CuratedSoftwareItem
        {
            Id = "gpu_nvidia_app",
            Name = "NVIDIA App & GeForce Game Ready",
            Vendor = "NVIDIA",
            Category = "GPU & Drivers Oficiais",
            Description = "Baixa e executa o instalador oficial da NVIDIA direto no app (Game Ready, DLSS, Reflex e ShadowPlay).",
            IconKey = "gpu",
            DirectDownloadResolver = "nvidia_app",
            OfficialUrl = "https://www.nvidia.com/pt-br/software/nvidia-app/",
            DetectKeywords = new[] { "NVIDIA App", "NVIDIA GeForce Experience", "NVIDIA Graphics Driver" },
            GpuVendorHint = "NVIDIA"
        },
        new CuratedSoftwareItem
        {
            Id = "gpu_intel_dsa",
            Name = "Intel Driver & Support Assistant",
            Vendor = "Intel",
            Category = "GPU & Drivers Oficiais",
            Description = "Atualizador oficial da Intel para placas Arc, gráficos integrados UHD/Iris, Wi-Fi e Bluetooth.",
            IconKey = "driver",
            WingetIds = new[] { "Intel.IntelDriverAndSupportAssistant" },
            OfficialUrl = "https://www.intel.com.br/content/www/br/pt/support/detect.html",
            DetectKeywords = new[] { "Intel Driver & Support Assistant" },
            GpuVendorHint = "Intel"
        },

        // ==================== RUNTIMES (C++ / DIRECTX / .NET) ====================
        new CuratedSoftwareItem
        {
            Id = "rt_vcredist_all",
            Name = "Pacote Completo Visual C++ (2010–2022 x64 & x86)",
            Vendor = "Microsoft",
            Category = "Runtimes (C++ / DirectX)",
            Description = "Instala todas as bibliotecas oficiais Microsoft Visual C++ (2010, 2012, 2013 e 2015–2022) para evitar erros de DLL em jogos.",
            IconKey = "wrench",
            WingetIds = new[]
            {
                "Microsoft.VCRedist.2015+.x64",
                "Microsoft.VCRedist.2015+.x86",
                "Microsoft.VCRedist.2013.x64",
                "Microsoft.VCRedist.2013.x86",
                "Microsoft.VCRedist.2012.x64",
                "Microsoft.VCRedist.2012.x86",
                "Microsoft.VCRedist.2010.x64",
                "Microsoft.VCRedist.2010.x86"
            },
            DetectKeywords = new[] { "Microsoft Visual C++ 2015-2022 Redistributable" },
            RecommendedPostFormat = true,
            SupportsCustomLocation = false
        },
        new CuratedSoftwareItem
        {
            Id = "rt_directx",
            Name = "DirectX End-User Runtime (DX9 / DX10 / DX11)",
            Vendor = "Microsoft",
            Category = "Runtimes (C++ / DirectX)",
            Description = "Bibliotecas legadas oficiais do DirectX (d3dx9, xinput, xaudio) exigidas por jogos clássicos e competitivos.",
            IconKey = "gamepad",
            WingetIds = new[] { "Microsoft.DirectX" },
            DetectKeywords = new[] { "DirectX End-User", "DirectXRuntime", "Microsoft.DirectX" },
            RecommendedPostFormat = true,
            SupportsCustomLocation = false
        },
        new CuratedSoftwareItem
        {
            Id = "rt_dotnet8",
            Name = ".NET Desktop Runtime 8 (LTS)",
            Vendor = "Microsoft",
            Category = "Runtimes (C++ / DirectX)",
            Description = "Runtime moderno da Microsoft exigido por aplicativos e ferramentas atuais do Windows.",
            IconKey = "terminal",
            WingetIds = new[] { "Microsoft.DotNet.DesktopRuntime.8" },
            DetectKeywords = new[] { "Microsoft Windows Desktop Runtime - 8." },
            RecommendedPostFormat = true,
            SupportsCustomLocation = false
        },
        new CuratedSoftwareItem
        {
            Id = "rt_webview2",
            Name = "Microsoft Edge WebView2 Runtime",
            Vendor = "Microsoft",
            Category = "Runtimes (C++ / DirectX)",
            Description = "Motor web leve usado por launchers, apps modernos e widgets (sem instalar o navegador Edge).",
            IconKey = "shield",
            WingetIds = new[] { "Microsoft.EdgeWebView2Runtime" },
            DetectKeywords = new[] { "Microsoft Edge WebView2 Runtime" },
            SupportsCustomLocation = false
        },
        new CuratedSoftwareItem
        {
            Id = "rt_java21",
            Name = "Java Runtime (Eclipse Temurin JRE 21)",
            Vendor = "Eclipse Adoptium",
            Category = "Runtimes (C++ / DirectX)",
            Description = "Runtime Java oficial open-source (ideal para Minecraft, mods e apps em Java sem adware).",
            IconKey = "terminal",
            WingetIds = new[] { "EclipseAdoptium.Temurin.21.JRE" },
            DetectKeywords = new[] { "Eclipse Temurin JRE", "Java" }
        },

        // ==================== NAVEGADORES ====================
        new CuratedSoftwareItem
        {
            Id = "br_chrome",
            Name = "Google Chrome",
            Vendor = "Google",
            Category = "Navegadores",
            Description = "Navegador rápido e compatível com sincronização de conta Google e extensões.",
            IconKey = "network",
            WingetIds = new[] { "Google.Chrome" },
            DetectKeywords = new[] { "Google Chrome" },
            SupportsCustomLocation = false
        },
        new CuratedSoftwareItem
        {
            Id = "br_brave",
            Name = "Brave Browser",
            Vendor = "Brave",
            Category = "Navegadores",
            Description = "Navegador focado em privacidade e velocidade com bloqueador nativo de anúncios e rastreadores.",
            IconKey = "shield",
            WingetIds = new[] { "Brave.Brave" },
            DetectKeywords = new[] { "Brave" },
            SupportsCustomLocation = false
        },
        new CuratedSoftwareItem
        {
            Id = "br_firefox",
            Name = "Mozilla Firefox",
            Vendor = "Mozilla",
            Category = "Navegadores",
            Description = "Navegador open-source independente, leve e altamente personalizável.",
            IconKey = "network",
            WingetIds = new[] { "Mozilla.Firefox" },
            DetectKeywords = new[] { "Mozilla Firefox" }
        },
        new CuratedSoftwareItem
        {
            Id = "br_operagx",
            Name = "Opera GX",
            Vendor = "Opera",
            Category = "Navegadores",
            Description = "Navegador gamer com limitadores integrados de RAM, CPU e banda de rede.",
            IconKey = "gamepad",
            WingetIds = new[] { "Opera.OperaGX" },
            DetectKeywords = new[] { "Opera GX" }
        },

        // ==================== COMPACTADORES & UTILITÁRIOS ====================
        new CuratedSoftwareItem
        {
            Id = "ut_winrar",
            Name = "WinRAR",
            Vendor = "RARLab",
            Category = "Utilitários Essenciais",
            Description = "Compactador clássico e completo com suporte nativo a arquivos .RAR, .ZIP, .7Z e .ISO.",
            IconKey = "disk",
            WingetIds = new[] { "RARLab.WinRAR" },
            DetectKeywords = new[] { "WinRAR" },
            RecommendedPostFormat = true
        },
        new CuratedSoftwareItem
        {
            Id = "ut_7zip",
            Name = "7-Zip",
            Vendor = "Igor Pavlov",
            Category = "Utilitários Essenciais",
            Description = "Compactador 100% gratuito, ultraleve e open-source com altíssima taxa de compressão.",
            IconKey = "disk",
            WingetIds = new[] { "7zip.7zip" },
            DetectKeywords = new[] { "7-Zip" }
        },
        new CuratedSoftwareItem
        {
            Id = "ut_everything",
            Name = "Everything (Busca Instantânea)",
            Vendor = "voidtools",
            Category = "Utilitários Essenciais",
            Description = "Encontra qualquer arquivo ou pasta no PC instantaneamente, muito mais rápido que a busca do Windows.",
            IconKey = "search",
            WingetIds = new[] { "voidtools.Everything" },
            DetectKeywords = new[] { "Everything" }
        },
        new CuratedSoftwareItem
        {
            Id = "ut_notepadpp",
            Name = "Notepad++",
            Vendor = "Notepad++ Team",
            Category = "Utilitários Essenciais",
            Description = "Editor de texto e código ultraleve para editar configs, logs, .ini, .bat e scripts.",
            IconKey = "terminal",
            WingetIds = new[] { "Notepad++.Notepad++" },
            DetectKeywords = new[] { "Notepad++" }
        },
        new CuratedSoftwareItem
        {
            Id = "ut_powertoys",
            Name = "Microsoft PowerToys",
            Vendor = "Microsoft",
            Category = "Utilitários Essenciais",
            Description = "Conjunto oficial de superpoderes do Windows (FancyZones, Color Picker, Text Extractor, Awake).",
            IconKey = "settings",
            WingetIds = new[] { "Microsoft.PowerToys" },
            DetectKeywords = new[] { "PowerToys" }
        },
        new CuratedSoftwareItem
        {
            Id = "ut_qbittorrent",
            Name = "qBittorrent",
            Vendor = "qBittorrent",
            Category = "Utilitários Essenciais",
            Description = "Cliente torrent leve, open-source e 100% livre de propagandas.",
            IconKey = "download",
            WingetIds = new[] { "qBittorrent.qBittorrent" },
            DetectKeywords = new[] { "qBittorrent" }
        },

        // ==================== COMUNICAÇÃO & JOGOS ====================
        new CuratedSoftwareItem
        {
            Id = "gm_discord",
            Name = "Discord",
            Vendor = "Discord Inc.",
            Category = "Comunicação & Jogos",
            Description = "Chat de voz, vídeo e comunidades essencial para jogos e trabalho em equipe.",
            IconKey = "gamepad",
            WingetIds = new[] { "Discord.Discord" },
            DetectKeywords = new[] { "Discord" },
            RecommendedPostFormat = true,
            SupportsCustomLocation = false
        },
        new CuratedSoftwareItem
        {
            Id = "gm_steam",
            Name = "Steam",
            Vendor = "Valve",
            Category = "Comunicação & Jogos",
            Description = "Maior plataforma de jogos de PC do mundo.",
            IconKey = "gamepad",
            WingetIds = new[] { "Valve.Steam" },
            DetectKeywords = new[] { "Steam" }
        },
        new CuratedSoftwareItem
        {
            Id = "gm_epic",
            Name = "Epic Games Launcher",
            Vendor = "Epic Games",
            Category = "Comunicação & Jogos",
            Description = "Launcher oficial de Fortnite, Unreal Engine e jogos gratuitos semanais.",
            IconKey = "gamepad",
            WingetIds = new[] { "EpicGames.EpicGamesLauncher" },
            DetectKeywords = new[] { "Epic Games Launcher" }
        },
        new CuratedSoftwareItem
        {
            Id = "gm_afterburner",
            Name = "MSI Afterburner",
            Vendor = "MSI / Guru3D",
            Category = "Comunicação & Jogos",
            Description = "Overlay de FPS/temperaturas em tempo real (RivaTuner), curva de ventoinha e ajuste fino de GPU.",
            IconKey = "cpu",
            WingetIds = new[] { "Guru3D.Afterburner" },
            DetectKeywords = new[] { "MSI Afterburner" }
        },
        new CuratedSoftwareItem
        {
            Id = "gm_hwinfo",
            Name = "HWiNFO",
            Vendor = "REALiX",
            Category = "Comunicação & Jogos",
            Description = "Monitoramento profissional de sensores de CPU, GPU, VRM, SSD e voltagens.",
            IconKey = "cpu",
            WingetIds = new[] { "REALiX.HWiNFO" },
            DetectKeywords = new[] { "HWiNFO" }
        },
        new CuratedSoftwareItem
        {
            Id = "gm_cpuz",
            Name = "CPU-Z",
            Vendor = "CPUID",
            Category = "Comunicação & Jogos",
            Description = "Identificação rápida de processador, placa-mãe, memórias RAM e clocks reais.",
            IconKey = "cpu",
            WingetIds = new[] { "CPUID.CPU-Z" },
            DetectKeywords = new[] { "CPUID CPU-Z", "CPU-Z" }
        },

        // ==================== MÍDIA & CAPTURA ====================
        new CuratedSoftwareItem
        {
            Id = "md_vlc",
            Name = "VLC Media Player",
            Vendor = "VideoLAN",
            Category = "Mídia & Captura",
            Description = "Reprodutor universal gratuito que abre praticamente qualquer formato de vídeo ou áudio.",
            IconKey = "play",
            WingetIds = new[] { "VideoLAN.VLC" },
            DetectKeywords = new[] { "VLC media player" }
        },
        new CuratedSoftwareItem
        {
            Id = "md_obs",
            Name = "OBS Studio",
            Vendor = "OBS Project",
            Category = "Mídia & Captura",
            Description = "Software padrão ouro open-source para gravar gameplay e fazer transmissões ao vivo.",
            IconKey = "play",
            WingetIds = new[] { "OBSProject.OBSStudio" },
            DetectKeywords = new[] { "OBS Studio" }
        },
        new CuratedSoftwareItem
        {
            Id = "md_spotify",
            Name = "Spotify",
            Vendor = "Spotify",
            Category = "Mídia & Captura",
            Description = "Streaming de música e podcasts para desktop.",
            IconKey = "play",
            WingetIds = new[] { "Spotify.Spotify" },
            DetectKeywords = new[] { "Spotify" },
            SupportsCustomLocation = false
        },
        new CuratedSoftwareItem
        {
            Id = "md_sharex",
            Name = "ShareX",
            Vendor = "ShareX Team",
            Category = "Mídia & Captura",
            Description = "Ferramenta leve e open-source para capturas de tela, anotações rápidas e gravação de GIFs.",
            IconKey = "apps",
            WingetIds = new[] { "ShareX.ShareX" },
            DetectKeywords = new[] { "ShareX" }
        }
    };

    public static bool ValidateWingetPackageId(string id) =>
        !string.IsNullOrWhiteSpace(id) && SafeWingetIdRegex.IsMatch(id);

    public static string BuildWingetInstallArgs(string wingetId, string customLocation = null)
    {
        if (!ValidateWingetPackageId(wingetId))
            throw new InvalidOperationException("Identificador de pacote winget inválido: " + wingetId);

        string locPart = "";
        if (!string.IsNullOrWhiteSpace(customLocation))
        {
            string cleanLoc = customLocation.Trim().Replace("\"", "").TrimEnd('\\');
            if (!string.IsNullOrWhiteSpace(cleanLoc) && cleanLoc.Length >= 3 && cleanLoc[1] == ':')
                locPart = $" --location \"{cleanLoc}\"";
        }

        return $"install --exact --id \"{wingetId}\" --source winget{locPart} --silent --accept-package-agreements --accept-source-agreements --disable-interactivity";
    }

    public static string GetDefaultInstallFolder(CuratedSoftwareItem item)
    {
        if (item == null) return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "App");
        if (item.IsDirectVendorInstaller)
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "IgnitePro_Drivers");
        if (!item.SupportsCustomLocation)
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32");

        string folderName = Regex.Replace(item.Name ?? "App", @"[^A-Za-z0-9\s\-+.]", "").Trim();
        int paren = folderName.IndexOf('(');
        if (paren > 2) folderName = folderName.Substring(0, paren).Trim();
        if (string.IsNullOrWhiteSpace(folderName)) folderName = item.Id;
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), folderName);
    }

    public static string FindWingetExecutable()
    {
        try
        {
            string local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\winget.exe");
            if (File.Exists(local)) return local;

            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (var dir in pathEnv.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string cand = Path.Combine(dir.Trim(), "winget.exe");
                if (File.Exists(cand)) return cand;
            }
        }
        catch { }
        return null;
    }

    public static bool IsWingetAvailable() => !string.IsNullOrWhiteSpace(FindWingetExecutable());

    public static string DetectGpuVendor(string gpuName)
    {
        if (string.IsNullOrWhiteSpace(gpuName)) return "";
        string g = gpuName.ToUpperInvariant();
        if (g.Contains("NVIDIA") || g.Contains("GEFORCE") || g.Contains("RTX") || g.Contains("GTX")) return "NVIDIA";
        if (g.Contains("AMD") || g.Contains("RADEON") || g.Contains("RX ")) return "AMD";
        if (g.Contains("INTEL") || g.Contains("ARC ") || g.Contains("IRIS") || g.Contains("UHD")) return "Intel";
        return "";
    }

    /// <summary>
    /// Ensures WinGet uses WinINet downloader (avoiding DeliveryOptimization 60s 0x80D02002 stalls).
    /// Non-destructive: only writes if settings.json does not exist or has no downloader preference.
    /// </summary>
    public static void EnsureFastWingetDownloaderSetting()
    {
        try
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                @"Packages\Microsoft.DesktopAppInstaller_8wekyb3d8bbwe\LocalState");
            if (!Directory.Exists(dir)) return;
            string cfg = Path.Combine(dir, "settings.json");
            if (!File.Exists(cfg))
            {
                File.WriteAllText(cfg, "{\"$schema\":\"https://aka.ms/winget-settings.schema.json\",\"network\":{\"downloader\":\"wininet\"}}\n");
                return;
            }
            string txt = File.ReadAllText(cfg);
            if (txt.IndexOf("\"downloader\"", StringComparison.OrdinalIgnoreCase) < 0 && txt.TrimEnd().EndsWith("}"))
            {
                int idx = txt.LastIndexOf('}');
                string prefix = txt.Substring(0, idx).TrimEnd();
                string comma = prefix.EndsWith("{") ? "" : ",";
                string updated = prefix + comma + "\n  \"network\": { \"downloader\": \"wininet\" }\n}";
                File.WriteAllText(cfg, updated);
            }
        }
        catch { }
    }

    public static HashSet<string> DetectInstalledItemIds(IEnumerable<string> installedAppNames)
    {
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var names = (installedAppNames ?? Array.Empty<string>()).Where(n => !string.IsNullOrWhiteSpace(n)).ToList();

        // DirectX End-User Runtime fallback check via System32 d3dx9_43.dll (since winget installs UAP runtime)
        try
        {
            if (File.Exists(Path.Combine(Environment.SystemDirectory, "d3dx9_43.dll")))
                found.Add("rt_directx");
        }
        catch { }

        if (names.Count == 0) return found;

        foreach (var item in Catalog)
        {
            if (item.DetectKeywords == null || item.DetectKeywords.Length == 0) continue;
            bool match = names.Any(appName =>
                item.DetectKeywords.Any(kw => appName.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0));
            if (match) found.Add(item.Id);
        }
        return found;
    }

    private static readonly HashSet<string> TrustedDirectVendorHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "drivers.amd.com",
        "us.download.nvidia.com",
        "download.nvidia.com"
    };

    public static bool IsTrustedVendorInstallerUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)) return false;
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
        if (!TrustedDirectVendorHosts.Contains(uri.Host)) return false;
        return uri.AbsolutePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Dynamically resolves the latest official direct .exe installer URL from AMD or NVIDIA's official HTTPS page.
    /// Zero third-party mirrors — strictly allowlisted to drivers.amd.com / us.download.nvidia.com!
    /// </summary>
    public static async Task<(string downloadUrl, string referer)> ResolveDirectVendorInstallerUrlAsync(string resolverKey)
    {
#if NETFRAMEWORK
        try { ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)12288; }
        catch { ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12; }
#endif
        using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) })
        {
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/126.0.0.0 Safari/537.36");

            if (string.Equals(resolverKey, "amd_adrenalin", StringComparison.OrdinalIgnoreCase))
            {
                string html = await client.GetStringAsync("https://www.amd.com/en/support/download/drivers.html");
                var m = Regex.Match(html, @"https://drivers\.amd\.com/drivers/installer/[^""'\s<>]+\.exe", RegexOptions.IgnoreCase);
                if (m.Success && IsTrustedVendorInstallerUrl(m.Value))
                    return (m.Value, "https://www.amd.com/");
            }
            else if (string.Equals(resolverKey, "nvidia_app", StringComparison.OrdinalIgnoreCase))
            {
                string html = await client.GetStringAsync("https://www.nvidia.com/en-us/software/nvidia-app/");
                var m = Regex.Match(html, @"https://us\.download\.nvidia\.com/nvapp/client/[^""'\s<>]*x64[^""'\s<>]*\.exe", RegexOptions.IgnoreCase);
                if (!m.Success)
                    m = Regex.Match(html, @"https://us\.download\.nvidia\.com/nvapp/client/[^""'\s<>]+\.exe", RegexOptions.IgnoreCase);
                if (m.Success && IsTrustedVendorInstallerUrl(m.Value))
                    return (m.Value, "https://www.nvidia.com/");
            }
        }
        return (null, null);
    }
}
