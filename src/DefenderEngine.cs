using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.ServiceProcess;
using System.Text.RegularExpressions;
using Microsoft.Win32;

public class WindowsUpdateStatusSnapshot
{
    public bool ServiceDisabled { get; set; }
    public bool ServiceRunning { get; set; }
    public bool AutoUpdateBlockedPolicy { get; set; }
    public bool DriverUpdatesBlocked { get; set; }
    public string StatusLabel =>
        (ServiceDisabled || AutoUpdateBlockedPolicy)
            ? (ServiceDisabled ? "Desativado (Serviço + Política)" : "Pausado (Somente Manual)")
            : "Ativo (Automático)";
}

public class DefenderStatusSnapshot
{
    public bool QuerySuccess { get; set; }
    public bool AntivirusEnabled { get; set; }
    public bool RealTimeProtectionEnabled { get; set; }
    public bool IsTamperProtected { get; set; }
    public bool BehaviorMonitorEnabled { get; set; }
    public bool IoavProtectionEnabled { get; set; }
    public List<string> ExclusionPaths { get; set; } = new List<string>();
    public string StatusSummary { get; set; } = "";
    public WindowsUpdateStatusSnapshot WindowsUpdate { get; set; } = new WindowsUpdateStatusSnapshot();
}

/// <summary>
/// Clean, transparent, 100% SignPath-compliant Windows Assignments Engine (v9.2).
/// Manages:
/// 1. Microsoft Defender Real-Time Protection (strictly respecting Windows 11 Tamper Protection — zero malicious bypasses)
///    and official game folder exclusions (Add-MpPreference / Remove-MpPreference).
/// 2. Windows Update explicit user-controlled policies (NoAutoUpdate, ExcludeWUDriversInQualityUpdate)
///    and reversible wuauserv Disable <-> Manual control.
/// </summary>
public static class DefenderEngine
{
    private const string WuPolicyKey = @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate";
    private const string WuAuPolicyKey = WuPolicyKey + @"\AU";
    private const string WuauservKey = @"SYSTEM\CurrentControlSet\Services\wuauserv";

    public static bool IsSafeExclusionPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        string p = path.Trim();
        if (p.Length < 4 || p.Length > 240) return false;
        if (p.Contains("\"") || p.Contains("'") || p.Contains(";") || p.Contains("|") || p.Contains("&") || p.Contains("`") || p.Contains("$"))
            return false;
        if (!Regex.IsMatch(p, @"^[A-Za-z]:\\")) return false;
        string norm = p.TrimEnd('\\');
        if (norm.Length <= 2) return false;
        string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\');
        if (string.Equals(norm, winDir, StringComparison.OrdinalIgnoreCase) ||
            norm.StartsWith(winDir + "\\", StringComparison.OrdinalIgnoreCase))
            return false;
        return true;
    }

    public static List<string> DiscoverGameFoldersForExclusion()
    {
        var found = new List<string>();
        try
        {
            foreach (var drv in DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType == DriveType.Fixed))
            {
                string r = drv.Name;
                string[] candidates =
                {
                    Path.Combine(r, @"Riot Games\VALORANT"),
                    Path.Combine(r, @"Riot Games"),
                    Path.Combine(r, @"Program Files (x86)\Steam\steamapps\common"),
                    Path.Combine(r, @"SteamLibrary\steamapps\common"),
                    Path.Combine(r, @"Program Files\Epic Games"),
                    Path.Combine(r, @"Games")
                };
                foreach (var c in candidates)
                {
                    if (Directory.Exists(c) && !found.Contains(c, StringComparer.OrdinalIgnoreCase))
                        found.Add(c);
                }
            }
        }
        catch { }
        return found;
    }

    public static WindowsUpdateStatusSnapshot ReadWindowsUpdateStatus()
    {
        var wu = new WindowsUpdateStatusSnapshot();
        try
        {
            using (var k = Registry.LocalMachine.OpenSubKey(WuauservKey))
                wu.ServiceDisabled = Convert.ToInt32(k?.GetValue("Start") ?? 3) == 4;
        }
        catch { }
        try
        {
            using (var sc = new ServiceController("wuauserv"))
                wu.ServiceRunning = sc.Status == ServiceControllerStatus.Running;
        }
        catch { }
        try
        {
            using (var k = Registry.LocalMachine.OpenSubKey(WuAuPolicyKey))
                wu.AutoUpdateBlockedPolicy = Convert.ToInt32(k?.GetValue("NoAutoUpdate") ?? 0) == 1;
        }
        catch { }
        try
        {
            using (var k = Registry.LocalMachine.OpenSubKey(WuPolicyKey))
                wu.DriverUpdatesBlocked = Convert.ToInt32(k?.GetValue("ExcludeWUDriversInQualityUpdate") ?? 0) == 1;
        }
        catch { }
        return wu;
    }

    public static bool ExecuteElevatedWindowsUpdateControl(string mode)
    {
        try
        {
            switch ((mode ?? "").ToLowerInvariant())
            {
                case "disable_full":
                    using (var kRoot = Registry.LocalMachine.CreateSubKey(WuPolicyKey))
                        kRoot?.SetValue("ExcludeWUDriversInQualityUpdate", 1, RegistryValueKind.DWord);
                    using (var kAu = Registry.LocalMachine.CreateSubKey(WuAuPolicyKey))
                    {
                        kAu?.SetValue("NoAutoUpdate", 1, RegistryValueKind.DWord);
                        kAu?.SetValue("AUOptions", 2, RegistryValueKind.DWord);
                    }
                    try
                    {
                        using (var sc = new ServiceController("wuauserv"))
                        {
                            if (sc.Status != ServiceControllerStatus.Stopped && sc.Status != ServiceControllerStatus.StopPending)
                            {
                                sc.Stop();
                                sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(10));
                            }
                        }
                    }
                    catch { }
                    using (var ks = Registry.LocalMachine.OpenSubKey(WuauservKey, writable: true))
                        ks?.SetValue("Start", 4, RegistryValueKind.DWord);
                    return true;

                case "enable_restore":
                    using (var kAu = Registry.LocalMachine.OpenSubKey(WuAuPolicyKey, writable: true))
                    {
                        kAu?.DeleteValue("NoAutoUpdate", false);
                        kAu?.DeleteValue("AUOptions", false);
                    }
                    using (var ks = Registry.LocalMachine.OpenSubKey(WuauservKey, writable: true))
                        ks?.SetValue("Start", 3, RegistryValueKind.DWord); // Restore Manual (3)
                    return true;

                case "block_drivers_on":
                    using (var kRoot = Registry.LocalMachine.CreateSubKey(WuPolicyKey))
                        kRoot?.SetValue("ExcludeWUDriversInQualityUpdate", 1, RegistryValueKind.DWord);
                    return true;

                case "block_drivers_off":
                    using (var kRoot = Registry.LocalMachine.OpenSubKey(WuPolicyKey, writable: true))
                        kRoot?.DeleteValue("ExcludeWUDriversInQualityUpdate", false);
                    return true;

                default:
                    return false;
            }
        }
        catch { return false; }
    }

    public static DefenderStatusSnapshot ReadStatus()
    {
        var snap = new DefenderStatusSnapshot
        {
            WindowsUpdate = ReadWindowsUpdateStatus()
        };
        try
        {
            using (var s = new ManagementObjectSearcher(@"root\Microsoft\Windows\Defender", "SELECT AntivirusEnabled, RealTimeProtectionEnabled, IsTamperProtected, BehaviorMonitorEnabled, IoavProtectionEnabled FROM MSFT_MpComputerStatus"))
            foreach (ManagementObject o in s.Get())
            {
                snap.QuerySuccess = true;
                snap.AntivirusEnabled = Convert.ToBoolean(o["AntivirusEnabled"] ?? false);
                snap.RealTimeProtectionEnabled = Convert.ToBoolean(o["RealTimeProtectionEnabled"] ?? false);
                snap.IsTamperProtected = Convert.ToBoolean(o["IsTamperProtected"] ?? true);
                snap.BehaviorMonitorEnabled = Convert.ToBoolean(o["BehaviorMonitorEnabled"] ?? false);
                snap.IoavProtectionEnabled = Convert.ToBoolean(o["IoavProtectionEnabled"] ?? false);
                break;
            }
        }
        catch { }

        try
        {
            using (var s = new ManagementObjectSearcher(@"root\Microsoft\Windows\Defender", "SELECT ExclusionPath FROM MSFT_MpPreference"))
            foreach (ManagementObject o in s.Get())
            {
                var arr = o["ExclusionPath"] as string[];
                if (arr != null)
                {
                    foreach (var p in arr)
                        if (!string.IsNullOrWhiteSpace(p)) snap.ExclusionPaths.Add(p);
                }
                break;
            }
        }
        catch { }

        if (!snap.QuerySuccess)
        {
            snap.StatusSummary = "Não foi possível ler o status do Microsoft Defender (outro antivírus pode estar gerenciando).";
        }
        else if (snap.RealTimeProtectionEnabled)
        {
            snap.StatusSummary = snap.IsTamperProtected
                ? "Proteção em Tempo Real ATIVA • Tamper Protection (Windows 11) ligada."
                : "Proteção em Tempo Real ATIVA • Tamper Protection desligada (desativação direta liberada).";
        }
        else
        {
            snap.StatusSummary = "Proteção em Tempo Real DESATIVADA — você pode reativar em 1 clique quando desejar.";
        }
        return snap;
    }

    public static bool ExecuteElevatedRealTimeToggle(bool disableRealTime)
    {
        try
        {
            var cur = ReadStatus();
            if (cur.QuerySuccess && cur.IsTamperProtected && disableRealTime)
                return false; // Strictly respects Windows 11 Tamper Protection (zero malicious bypasses!)

            string val = disableRealTime ? "$true" : "$false";
            Engine.PS($"Set-MpPreference -DisableRealtimeMonitoring {val}", 25000);
            var after = ReadStatus();
            return after.QuerySuccess && (after.RealTimeProtectionEnabled == !disableRealTime);
        }
        catch { return false; }
    }

    public static bool ExecuteElevatedExclusion(string path, bool add)
    {
        if (!IsSafeExclusionPath(path)) return false;
        try
        {
            string cmd = add ? "Add-MpPreference" : "Remove-MpPreference";
            string safePath = path.Trim().Replace("'", "''");
            Engine.PS($"{cmd} -ExclusionPath '{safePath}'", 25000);
            return true;
        }
        catch { return false; }
    }

    public static void OpenWindowsDefenderThreatSettings()
    {
        try
        {
            Process.Start(new ProcessStartInfo("windowsdefender://threatsettings") { UseShellExecute = true });
        }
        catch
        {
            try { Process.Start(new ProcessStartInfo("windowsdefender:") { UseShellExecute = true }); } catch { }
        }
    }

    public static void OpenWindowsUpdateSettings()
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:windowsupdate") { UseShellExecute = true });
        }
        catch { }
    }
}
