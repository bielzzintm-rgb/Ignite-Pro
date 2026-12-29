using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Text;
using System.Threading.Tasks;

public class InstalledDriverItem
{
    public string DeviceName { get; set; } = "";
    public string Category { get; set; } = "Outros";
    public string DeviceClass { get; set; } = "";
    public string Provider { get; set; } = "";
    public string Version { get; set; } = "";
    public string DriverDateLabel { get; set; } = "—";
    public DateTime? DriverDate { get; set; }
    public string InfName { get; set; } = "";
    public bool HasError { get; set; }
    public int ErrorCode { get; set; }
    public bool IsOld => DriverDate.HasValue && DriverDate.Value.Year > 2006 && (DateTime.Now - DriverDate.Value).TotalDays > 730;
}

public class PendingWhqlDriverUpdate
{
    public string Title { get; set; } = "";
    public string DriverClass { get; set; } = "";
    public string DriverModel { get; set; } = "";
    public string DriverManufacturer { get; set; } = "";
    public string DriverVerDate { get; set; } = "";
    public double SizeMB { get; set; }
}

public class VendorDriverPortal
{
    public string VendorName { get; set; } = "";
    public string DetectedHardware { get; set; } = "";
    public string OfficialUrl { get; set; } = "";
}

public class DriverInventoryResult
{
    public List<InstalledDriverItem> Drivers { get; set; } = new List<InstalledDriverItem>();
    public List<VendorDriverPortal> VendorPortals { get; set; } = new List<VendorDriverPortal>();
    public int TotalCount => Drivers.Count;
    public int ErrorCount => Drivers.Count(d => d.HasError);
    public int ThirdPartyCount => Drivers.Count(d => !d.Provider.Equals("Microsoft", StringComparison.OrdinalIgnoreCase));
}

public class WhqlSearchResult
{
    public bool Success { get; set; }
    public string StatusMessage { get; set; } = "";
    public List<PendingWhqlDriverUpdate> Updates { get; set; } = new List<PendingWhqlDriverUpdate>();
}

public static class DriverManager
{
    public static DriverInventoryResult DiscoverDrivers()
    {
        var result = new DriverInventoryResult();
        var errorByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        // 1. Check for devices with errors or missing drivers (ConfigManagerErrorCode != 0)
        try
        {
            using (var s = new ManagementObjectSearcher("SELECT Name, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0"))
            {
                foreach (ManagementObject o in s.Get())
                {
                    string n = o["Name"]?.ToString()?.Trim();
                    int code = 0;
                    try { code = Convert.ToInt32(o["ConfigManagerErrorCode"]); } catch { }
                    if (!string.IsNullOrWhiteSpace(n) && code != 0)
                        errorByName[n] = code;
                }
            }
        }
        catch { }

        // 2. Collect real signed drivers via native WMI (Win32_PnPSignedDriver)
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using (var s = new ManagementObjectSearcher("SELECT DeviceName, DeviceClass, DriverProviderName, DriverVersion, DriverDate, InfName FROM Win32_PnPSignedDriver"))
            {
                foreach (ManagementObject o in s.Get())
                {
                    string name = o["DeviceName"]?.ToString()?.Trim();
                    string ver = o["DriverVersion"]?.ToString()?.Trim();
                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(ver)) continue;

                    string cls = (o["DeviceClass"]?.ToString() ?? "").Trim().ToUpperInvariant();
                    string prov = (o["DriverProviderName"]?.ToString() ?? "Microsoft").Trim();
                    string inf = (o["InfName"]?.ToString() ?? "").Trim();

                    if (!seen.Add($"{name}|{ver}|{prov}")) continue;

                    DateTime? parsedDate = ParseWmiDate(o["DriverDate"]?.ToString());
                    bool hasErr = errorByName.TryGetValue(name, out int errCode);

                    result.Drivers.Add(new InstalledDriverItem
                    {
                        DeviceName = name,
                        DeviceClass = cls,
                        Category = MapDriverCategory(cls, name),
                        Provider = prov,
                        Version = ver,
                        DriverDate = parsedDate,
                        DriverDateLabel = parsedDate.HasValue ? parsedDate.Value.ToString("dd/MM/yyyy") : "—",
                        InfName = inf,
                        HasError = hasErr,
                        ErrorCode = errCode
                    });
                }
            }
        }
        catch { }

        // Also include any errored devices that had no signed driver at all!
        foreach (var kv in errorByName)
        {
            if (!result.Drivers.Any(d => string.Equals(d.DeviceName, kv.Key, StringComparison.OrdinalIgnoreCase)))
            {
                result.Drivers.Add(new InstalledDriverItem
                {
                    DeviceName = kv.Key,
                    Category = "Com Erro",
                    DeviceClass = "UNKNOWN",
                    Provider = "Sem driver instalado",
                    Version = "—",
                    DriverDateLabel = "—",
                    HasError = true,
                    ErrorCode = kv.Value
                });
            }
        }

        // Order: Errored first -> Key hardware categories (GPU, Rede, Áudio, Bluetooth, Armazenamento) -> Third-party before generic Microsoft -> Name
        result.Drivers = result.Drivers
            .OrderByDescending(d => d.HasError)
            .ThenBy(d => CategorySortRank(d.Category))
            .ThenBy(d => d.Provider.Equals("Microsoft", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
            .ThenBy(d => d.DeviceName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        // 3. Detect official OEM portals matching THIS PC's actual hardware!
        DetectVendorPortals(result);
        return result;
    }

    private static void DetectVendorPortals(DriverInventoryResult res)
    {
        var all = res.Drivers;
        var amdGpu = all.FirstOrDefault(d => d.Category == "Vídeo / GPU" && (d.DeviceName.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0 || d.DeviceName.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0));
        if (amdGpu != null || all.Any(d => d.Provider.IndexOf("Advanced Micro Devices", StringComparison.OrdinalIgnoreCase) >= 0))
        {
            res.VendorPortals.Add(new VendorDriverPortal
            {
                VendorName = "AMD Oficial (Adrenalin & Chipset)",
                DetectedHardware = amdGpu?.DeviceName ?? "Hardware AMD detectado",
                OfficialUrl = "https://www.amd.com/pt/support/download/drivers.html"
            });
        }

        var nvGpu = all.FirstOrDefault(d => d.Category == "Vídeo / GPU" && (d.DeviceName.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0 || d.DeviceName.IndexOf("GeForce", StringComparison.OrdinalIgnoreCase) >= 0));
        if (nvGpu != null)
        {
            res.VendorPortals.Add(new VendorDriverPortal
            {
                VendorName = "NVIDIA Oficial (GeForce Drivers)",
                DetectedHardware = nvGpu.DeviceName,
                OfficialUrl = "https://www.nvidia.com/pt-br/drivers/"
            });
        }

        var intelDev = all.FirstOrDefault(d => d.Provider.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0 || d.DeviceName.IndexOf("Intel(", StringComparison.OrdinalIgnoreCase) >= 0);
        if (intelDev != null)
        {
            res.VendorPortals.Add(new VendorDriverPortal
            {
                VendorName = "Intel Oficial (Wi-Fi, Bluetooth & Chipset)",
                DetectedHardware = intelDev.DeviceName,
                OfficialUrl = "https://www.intel.com.br/content/www/br/pt/download-center/home.html"
            });
        }

        var rtkDev = all.FirstOrDefault(d => d.Provider.IndexOf("Realtek", StringComparison.OrdinalIgnoreCase) >= 0 || d.DeviceName.IndexOf("Realtek", StringComparison.OrdinalIgnoreCase) >= 0);
        if (rtkDev != null)
        {
            res.VendorPortals.Add(new VendorDriverPortal
            {
                VendorName = "Realtek Oficial (Rede & Áudio)",
                DetectedHardware = rtkDev.DeviceName,
                OfficialUrl = "https://www.realtek.com/Download/Index?cate_id=584"
            });
        }
    }

    // 100% Opt-in Official Microsoft Windows Update Agent (WUA) COM API query for WHQL Drivers!
    public static Task<WhqlSearchResult> SearchOfficialWhqlUpdatesAsync()
    {
        return Task.Run(() =>
        {
            var res = new WhqlSearchResult();
            try
            {
                Type sessionType = Type.GetTypeFromProgID("Microsoft.Update.Session");
                if (sessionType == null)
                {
                    res.StatusMessage = "Serviço Windows Update Agent indisponível neste sistema.";
                    return res;
                }

                dynamic session = Activator.CreateInstance(sessionType);
                dynamic searcher = session.CreateUpdateSearcher();
                dynamic searchResult = searcher.Search("IsInstalled=0 and Type='Driver' and IsHidden=0");
                int count = (int)searchResult.Updates.Count;

                for (int i = 0; i < count; i++)
                {
                    dynamic u = searchResult.Updates.Item(i);
                    string title = "";
                    string dClass = "";
                    string dModel = "";
                    string dManuf = "";
                    string dDate = "";
                    double sizeMb = 0;

                    try { title = Convert.ToString(u.Title) ?? ""; } catch { }
                    try { dClass = Convert.ToString(u.DriverClass) ?? ""; } catch { }
                    try { dModel = Convert.ToString(u.DriverModel) ?? ""; } catch { }
                    try { dManuf = Convert.ToString(u.DriverManufacturer) ?? ""; } catch { }
                    try
                    {
                        DateTime dt = Convert.ToDateTime(u.DriverVerDate);
                        dDate = dt.ToString("dd/MM/yyyy");
                    }
                    catch { }
                    try { sizeMb = Math.Round(Convert.ToDouble(u.MaxDownloadSize) / (1024.0 * 1024.0), 1); } catch { }

                    res.Updates.Add(new PendingWhqlDriverUpdate
                    {
                        Title = title,
                        DriverClass = dClass,
                        DriverModel = dModel,
                        DriverManufacturer = dManuf,
                        DriverVerDate = dDate,
                        SizeMB = sizeMb
                    });
                }

                res.Success = true;
                res.StatusMessage = res.Updates.Count == 0
                    ? "Catálogo oficial Microsoft WHQL verificado: todos os drivers disponíveis pelo Windows Update estão em dia!"
                    : $"{res.Updates.Count} atualização(ões) oficial(is) de driver WHQL encontrada(s) no catálogo da Microsoft!";
                return res;
            }
            catch (Exception ex)
            {
                res.StatusMessage = "Não foi possível consultar o Windows Update Agent: " + ex.Message;
                return res;
            }
        });
    }

    // Launches hidden elevated PowerShell WUA Driver Installer that downloads ALL pending drivers FIRST
    // (avoiding network adapter resets dropping subsequent downloads with 0x80240034 / 0x80246007 Code 4!),
    // installs network drivers LAST, retries downloads up to 3x, accepts EULA, and translates HRESULTs!
    public static Process LaunchTrackedWhqlInstallElevated(string progressLogPath)
    {
        string psFull = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        string tempScript = Path.Combine(Path.GetTempPath(), "IgnitePro_WHQL_Tracked_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".ps1");
        string escapedLog = (progressLogPath ?? "").Replace("'", "''");
        string script = $@"
$ErrorActionPreference = 'SilentlyContinue'
$log = '{escapedLog}'
function Write-Prog([string]$line) {{
    try {{ [System.IO.File]::AppendAllText($log, $line + [Environment]::NewLine, [System.Text.Encoding]::UTF8) }} catch {{}}
}}
function Translate-WuaHr([int]$hrInt, [int]$rc) {{
    $hex = ('0x{{0:X8}}' -f ($hrInt -band 0xFFFFFFFF))
    switch ($hex) {{
        '0x80240034' {{ return 'Falha de rede no download (0x80240034)' }}
        '0x80246007' {{ return 'Pacote não baixado (0x80246007)' }}
        '0x80070103' {{ return 'Já instalado / versão mais recente ativa' }}
        '0x8024001E' {{ return 'Serviço Windows Update ocupado (0x8024001E)' }}
        '0x80240022' {{ return 'Acesso recusado / reinício pendente (0x80240022)' }}
        '0x800F020B' {{ return 'Dispositivo desconectado ou inativo (0x800F020B)' }}
        default      {{ return ""Falha (RC=$rc • $hex)"" }}
    }}
}}
Write-Prog 'STAGE|SEARCH|Consultando catálogo oficial Microsoft WHQL...'
try {{
    $session = New-Object -ComObject Microsoft.Update.Session
    $searcher = $session.CreateUpdateSearcher()
    $res = $searcher.Search(""IsInstalled=0 and Type='Driver' and IsHidden=0"")
    $total = $res.Updates.Count
    if ($total -eq 0) {{
        Write-Prog 'FINISH|OK|Nenhum driver pendente encontrado no catálogo oficial.'
        exit 0
    }}

    # Build ordered list: non-network drivers first, Networking/Net/Wi-Fi drivers LAST!
    $nonNet = @()
    $netOnly = @()
    for ($i = 0; $i -lt $total; $i++) {{
        $u = $res.Updates.Item($i)
        $t = '' + $u.Title
        $c = '' + $u.DriverClass
        if ($c -match 'Net|Wi-Fi|Ethernet|Wireless' -or $t -match ' - Net -| - net -|Ethernet|Wi-Fi|Wireless') {{
            $netOnly += $u
        }} else {{
            $nonNet += $u
        }}
    }}
    $ordered = @($nonNet + $netOnly)

    # PHASE 1: Download ALL pending drivers while network is 100% stable (up to 3 retries each + EULA)
    for ($i = 0; $i -lt $ordered.Count; $i++) {{
        $u = $ordered[$i]
        $idx = $i + 1
        $title = ($u.Title -replace '\|', ' - ')
        try {{ if (-not $u.EulaAccepted) {{ $u.AcceptEula() }} }} catch {{}}
        Write-Prog ""ITEM|$idx|$total|DOWNLOAD|$title|Baixando pacote WHQL...""

        $dlOk = $u.IsDownloaded
        for ($try = 1; (-not $dlOk) -and ($try -le 3); $try++) {{
            if ($try -gt 1) {{
                Write-Prog ""ITEM|$idx|$total|DOWNLOAD|$title|Tentativa $try de 3...""
                Start-Sleep -Seconds ($try * 3)
            }}
            $single = New-Object -ComObject Microsoft.Update.UpdateColl
            [void]$single.Add($u)
            $dl = $session.CreateUpdateDownloader()
            $dl.Updates = $single
            $dlRes = $dl.Download()
            if ($u.IsDownloaded -or $dlRes.ResultCode -eq 2 -or $dlRes.ResultCode -eq 3) {{ $dlOk = $true }}
        }}
    }}

    # PHASE 2: Install drivers one-by-one (network drivers run last so adapter reset never breaks downloads!)
    $okCount = 0
    $reboot = $false
    for ($i = 0; $i -lt $ordered.Count; $i++) {{
        $u = $ordered[$i]
        $idx = $i + 1
        $title = ($u.Title -replace '\|', ' - ')
        if (-not $u.IsDownloaded) {{
            Write-Prog ""ITEM|$idx|$total|FAIL|$title|Falha de rede no download (tente novamente)""
            continue
        }}
        $single = New-Object -ComObject Microsoft.Update.UpdateColl
        [void]$single.Add($u)
        Write-Prog ""ITEM|$idx|$total|INSTALL|$title|Instalando agora...""
        $inst = $session.CreateUpdateInstaller()
        $inst.Updates = $single
        try {{ $inst.ForceQuiet = $true }} catch {{}}
        $instRes = $inst.Install()
        if ($instRes.RebootRequired) {{ $reboot = $true }}

        $uHr = 0
        try {{ $uHr = [int]$instRes.GetUpdateResult(0).HResult }} catch {{}}
        if ($instRes.ResultCode -eq 2 -or $instRes.ResultCode -eq 3 -or ($uHr -band 0xFFFFFFFF) -eq 0x80070103) {{
            $okCount++
            $doneMsg = if (($uHr -band 0xFFFFFFFF) -eq 0x80070103) {{ 'Já atualizado / versão mais recente' }} else {{ 'Instalado com sucesso' }}
            Write-Prog ""ITEM|$idx|$total|DONE|$title|$doneMsg""
        }} else {{
            $reason = Translate-WuaHr $uHr ([int]$instRes.ResultCode)
            Write-Prog ""ITEM|$idx|$total|FAIL|$title|$reason""
        }}
    }}
    $rbText = if ($reboot) {{ ' (reinício recomendado)' }} else {{ '' }}
    Write-Prog ""FINISH|OK|$okCount de $total driver(s) instalado(s) com sucesso$rbText.""
}} catch {{
    Write-Prog ""FINISH|ERR|Erro durante a instalação: $($_.Exception.Message)""
}}
Remove-Item -LiteralPath $MyInvocation.MyCommand.Path -Force -ErrorAction SilentlyContinue
";
        File.WriteAllText(tempScript, script, new UTF8Encoding(true));
        return Process.Start(new ProcessStartInfo
        {
            FileName = psFull,
            Arguments = $"-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File \"{tempScript}\"",
            UseShellExecute = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            Verb = "runas"
        });
    }

    // Legacy interactive fallback (kept for compatibility)
    public static void LaunchOfficialWhqlDriverInstallElevated()
    {
        string psFull = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        string tempScript = Path.Combine(Path.GetTempPath(), "IgnitePro_WHQL_Drivers_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".ps1");
        string script = @"
$Host.UI.RawUI.WindowTitle = 'Ignite Pro — Instalador Oficial de Drivers WHQL (Microsoft Update)'
Write-Host '================================================================' -ForegroundColor Cyan
Write-Host ' Ignite Pro — Busca e Instalacao Oficial de Drivers WHQL' -ForegroundColor Cyan
Write-Host '================================================================' -ForegroundColor Cyan
$session = New-Object -ComObject Microsoft.Update.Session
$searcher = $session.CreateUpdateSearcher()
Write-Host 'Consultando catalogo oficial Microsoft WHQL...' -ForegroundColor Yellow
$res = $searcher.Search(""IsInstalled=0 and Type='Driver' and IsHidden=0"")
if ($res.Updates.Count -eq 0) {
    Write-Host 'Nenhum driver pendente encontrado no catalogo oficial.' -ForegroundColor Green
    Read-Host 'Pressione Enter para fechar'
    exit 0
}
$toInstall = New-Object -ComObject Microsoft.Update.UpdateColl
foreach ($u in $res.Updates) {
    Write-Host ""  [+] $($u.Title)"" -ForegroundColor White
    [void]$toInstall.Add($u)
}
Write-Host ""`nBaixando $($toInstall.Count) driver(s) oficial(is) WHQL..."" -ForegroundColor Cyan
$dl = $session.CreateUpdateDownloader()
$dl.Updates = $toInstall
$dlRes = $dl.Download()
Write-Host ""Download concluido (Resultado: $($dlRes.ResultCode)). Instalando..."" -ForegroundColor Cyan
$inst = $session.CreateUpdateInstaller()
$inst.Updates = $toInstall
$instRes = $inst.Install()
Write-Host ""`nInstalacao concluida! Codigo: $($instRes.ResultCode) | Reinicio necessario: $($instRes.RebootRequired)"" -ForegroundColor Green
Read-Host 'Pressione Enter para fechar'
";
        File.WriteAllText(tempScript, script, new UTF8Encoding(true));
        Process.Start(new ProcessStartInfo
        {
            FileName = psFull,
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -File \"{tempScript}\"",
            UseShellExecute = true,
            Verb = "runas"
        });
    }

    // Official Windows pnputil.exe driver backup (CWE-427 safe System32 path!)
    public static string LaunchDriverBackupElevated()
    {
        string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        string backupDir = Path.Combine(docs, "IgnitePro-Backup-Drivers-" + DateTime.Now.ToString("yyyy-MM-dd_HHmm"));
        Directory.CreateDirectory(backupDir);

        string cmdFull = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        string pnpFull = Path.Combine(Environment.SystemDirectory, "pnputil.exe");
        string chain =
            $"title Ignite Pro — Backup Seguro de Drivers (pnputil) && " +
            $"echo Exportando todos os drivers instalados de terceiros para: && echo {backupDir} && " +
            $"echo ============================================================ && " +
            $"\"{pnpFull}\" /export-driver * \"{backupDir}\" && " +
            $"echo. && echo [CONCLUIDO] Backup de drivers finalizado com sucesso!";

        Process.Start(new ProcessStartInfo
        {
            FileName = cmdFull,
            Arguments = $"/k \"{chain}\"",
            UseShellExecute = true,
            Verb = "runas"
        });
        return backupDir;
    }

    private static DateTime? ParseWmiDate(string dmtf)
    {
        if (string.IsNullOrWhiteSpace(dmtf) || dmtf.Length < 8) return null;
        try { return ManagementDateTimeConverter.ToDateTime(dmtf); }
        catch { return null; }
    }

    private static string MapDriverCategory(string cls, string name)
    {
        switch (cls)
        {
            case "DISPLAY": return "Vídeo / GPU";
            case "NET": return "Rede";
            case "MEDIA":
            case "AUDIOENDPOINT": return "Áudio";
            case "BLUETOOTH": return "Bluetooth";
            case "DISKDRIVE":
            case "SCSIADAPTER":
            case "HDC":
            case "VOLUME": return "Armazenamento";
            case "USB":
            case "HIDCLASS":
            case "KEYBOARD":
            case "MOUSE":
            case "CAMERA":
            case "IMAGE": return "USB & Periféricos";
            case "SYSTEM":
            case "PROCESSOR":
            case "FIRMWARE": return "Chipset / Sistema";
            default:
                if (name.IndexOf("Audio", StringComparison.OrdinalIgnoreCase) >= 0) return "Áudio";
                if (name.IndexOf("Ethernet", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("Wi-Fi", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("Wireless", StringComparison.OrdinalIgnoreCase) >= 0) return "Rede";
                return "Outros";
        }
    }

    private static int CategorySortRank(string cat)
    {
        switch (cat)
        {
            case "Com Erro": return 0;
            case "Vídeo / GPU": return 1;
            case "Rede": return 2;
            case "Áudio": return 3;
            case "Bluetooth": return 4;
            case "Armazenamento": return 5;
            case "Chipset / Sistema": return 6;
            case "USB & Periféricos": return 7;
            default: return 8;
        }
    }
}
