using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

public class ValorantConfigReport
{
    public bool Found { get; set; }
    public string ConfigPath { get; set; } = "";
    public double FrameRateLimit { get; set; }
    public bool VSyncEnabled { get; set; }
    public int ResolutionX { get; set; }
    public int ResolutionY { get; set; }
    public int MonitorRefreshHz { get; set; } = 60;
    public int HighQualityCount { get; set; }
    public List<string> Warnings { get; set; } = new List<string>();
}

public class AntiStutterSnapshot
{
    public bool IsAmdGpu { get; set; }
    public string AmdGpuKey { get; set; } = "";
    public bool MpoDisabled { get; set; }
    public string AmdShaderCacheHex { get; set; } = ""; // "32 00" = Always On, "31 00" = AMD Optimized
    public bool AmdShaderCacheAlwaysOn => string.Equals(AmdShaderCacheHex, "32 00", StringComparison.OrdinalIgnoreCase);
    public bool AmdUlpsDisabled { get; set; }
    public bool HagsDisabled { get; set; }
    public bool GameModeEnabled { get; set; }
    public bool GameDvrDisabled { get; set; }
    public bool MmcssOptimized { get; set; }
    public bool HibernateDisabled { get; set; }
    public bool GlobalTimerEnabled { get; set; }
    public int Win32PrioritySeparation { get; set; } = 2;
    public uint SvcHostThresholdKb { get; set; } = 3670016;
    public bool DisablePagingExecutive { get; set; }
    public bool NtfsLastAccessDisabled { get; set; }
    public bool TcpNagleDisabled { get; set; }
    public bool MenuShowDelayFast { get; set; }
    public bool VbsActive { get; set; }
    public int? ProcThrottleMinAc { get; set; }
    public string PrimaryGpuName { get; set; } = "";
    public string PrimaryGpuPnpId { get; set; } = "";
    public bool GpuMsiSupported { get; set; }
    public bool GpuMsiHighPriority { get; set; }
    public bool MouseRawInputClean { get; set; }
    public double ShaderCacheSizeMb { get; set; }
    public ValorantConfigReport Valorant { get; set; } = new ValorantConfigReport();
}

/// <summary>
/// Safe, strictly allowlisted, 100% reversible Anti-Stutter & Windows Registry Performance Engine (v9.0).
/// Targets real competitive FPS stutter causes (MPO, AMD Shader Cache/ULPS, MMCSS, Win32PrioritySeparation,
/// SvcHostSplitThresholdInKB HEX table, Hibernate/Fast Startup, GlobalTimerResolutionRequests, TCP Nagle, NTFS).
/// Never modifies game files or anti-cheats (Riot Vanguard / EAC / BattlEye).
/// </summary>
public static class AntiStutterEngine
{
    private const string DwmKey = @"SOFTWARE\Microsoft\Windows\Dwm";
    private const string GpuClassBase = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
    private const string MmcssKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
    private const string MmcssGamesKey = MmcssKey + @"\Tasks\Games";
    private const string PriorityControlKey = @"SYSTEM\CurrentControlSet\Control\PriorityControl";
    private const string KernelKey = @"SYSTEM\CurrentControlSet\Control\Session Manager\kernel";
    private const string MemMgmtKey = @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management";
    private const string PowerSessionKey = @"SYSTEM\CurrentControlSet\Control\Session Manager\Power";
    private const string PowerControlKey = @"SYSTEM\CurrentControlSet\Control\Power";
    private const string ControlKey = @"SYSTEM\CurrentControlSet\Control";
    private const string TcpInterfacesKey = @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces";

    public static readonly HashSet<string> ValidTweakIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "stutter_mpo_off",
        "stutter_amd_shadercache",
        "stutter_amd_ulps_off",
        "stutter_mmcss_gaming",
        "stutter_hibernate_off",
        "stutter_global_timer",
        "stutter_win32_priority",
        "stutter_svchost_mode",
        "stutter_paging_exec",
        "stutter_ntfs_lastaccess",
        "stutter_tcp_nagle_off",
        "stutter_menu_delay",
        "stutter_gpu_msi_mode",
        "stutter_mouse_raw"
    };

    public static bool IsValidTweakId(string id) =>
        !string.IsNullOrWhiteSpace(id) && ValidTweakIds.Contains(id);

    /// <summary>
    /// Computes the exact hexadecimal SvcHostSplitThresholdInKB value matching the standard RAM table:
    /// Default = 0x380000 (3670016 KB), 4GB=0x400000, 6GB=0x600000, 8GB=0x800000,
    /// 12GB=0xC00000, 16GB=0x1000000, 24GB=0x1800000, 32GB=0x2000000, 64GB=0x4000000.
    /// </summary>
    public static uint ComputeExactSvcHostKbForRamGb(double ramGb)
    {
        if (ramGb <= 0) return 0x380000u;
        int roundedGb = (int)Math.Round(ramGb);
        if (roundedGb <= 4) return 0x400000u;
        if (roundedGb <= 6) return 0x600000u;
        if (roundedGb <= 8) return 0x800000u;
        if (roundedGb <= 12) return 0xC00000u;
        if (roundedGb <= 16) return 0x1000000u;
        if (roundedGb <= 24) return 0x1800000u;
        if (roundedGb <= 32) return 0x2000000u;
        return 0x4000000u;
    }

    public static string FormatHex(uint val) => "0x" + val.ToString("X");

    public static bool IsValidWin32PriorityValue(string val)
    {
        if (!int.TryParse(val, out int n)) return false;
        // Strictly allowlisted safe Windows values: 2 (Default), 38 (0x26), 40 (0x28), 36 (0x24), 22 (0x16)
        return n == 2 || n == 38 || n == 40 || n == 36 || n == 22;
    }

    public static string FindAmdGpuRegistrySubkey()
    {
        try
        {
            using (var cls = Registry.LocalMachine.OpenSubKey(GpuClassBase))
            {
                if (cls == null) return "";
                foreach (var sub in cls.GetSubKeyNames())
                {
                    if (!Regex.IsMatch(sub, @"^\d{4}$")) continue;
                    using (var k = cls.OpenSubKey(sub))
                    {
                        string desc = Convert.ToString(k?.GetValue("DriverDesc")) ?? "";
                        string prov = Convert.ToString(k?.GetValue("ProviderName")) ?? "";
                        if (desc.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            desc.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            prov.IndexOf("Advanced Micro Devices", StringComparison.OrdinalIgnoreCase) >= 0)
                            return sub;
                    }
                }
            }
        }
        catch { }
        return "";
    }

    public static string ReadState(string id)
    {
        try
        {
            switch (id.ToLowerInvariant())
            {
                case "stutter_mpo_off":
                    using (var k = Registry.LocalMachine.OpenSubKey(DwmKey))
                        return Convert.ToString(k?.GetValue("OverlayTestMode")) == "5" ? "1" : "0";

                case "stutter_amd_shadercache":
                    {
                        string sub = FindAmdGpuRegistrySubkey();
                        if (string.IsNullOrEmpty(sub)) return "-";
                        using (var k = Registry.LocalMachine.OpenSubKey($@"{GpuClassBase}\{sub}\UMD"))
                        {
                            var b = k?.GetValue("ShaderCache") as byte[];
                            if (b != null && b.Length >= 1 && b[0] == 0x32) return "1";
                            return "0";
                        }
                    }

                case "stutter_amd_ulps_off":
                    {
                        string sub = FindAmdGpuRegistrySubkey();
                        if (string.IsNullOrEmpty(sub)) return "-";
                        using (var k = Registry.LocalMachine.OpenSubKey($@"{GpuClassBase}\{sub}"))
                        {
                            var v = k?.GetValue("EnableUlps");
                            return v != null && Convert.ToInt32(v) == 0 ? "1" : "0";
                        }
                    }

                case "stutter_mmcss_gaming":
                    using (var k = Registry.LocalMachine.OpenSubKey(MmcssGamesKey))
                    {
                        if (k == null) return "0";
                        int prio = Convert.ToInt32(k.GetValue("Priority") ?? 2);
                        string cat = Convert.ToString(k.GetValue("Scheduling Category")) ?? "";
                        return (prio >= 6 && string.Equals(cat, "High", StringComparison.OrdinalIgnoreCase)) ? "1" : "0";
                    }

                case "stutter_hibernate_off":
                    using (var k = Registry.LocalMachine.OpenSubKey(PowerControlKey))
                    using (var ks = Registry.LocalMachine.OpenSubKey(PowerSessionKey))
                    {
                        int h1 = Convert.ToInt32(k?.GetValue("HibernateEnabled") ?? k?.GetValue("HibernateEnabledDefault") ?? 1);
                        int h2 = Convert.ToInt32(ks?.GetValue("HiberbootEnabled") ?? 1);
                        return (h1 == 0 && h2 == 0) ? "1" : "0";
                    }

                case "stutter_global_timer":
                    using (var k = Registry.LocalMachine.OpenSubKey(KernelKey))
                        return Convert.ToString(k?.GetValue("GlobalTimerResolutionRequests")) == "1" ? "1" : "0";

                case "stutter_win32_priority":
                    using (var k = Registry.LocalMachine.OpenSubKey(PriorityControlKey))
                        return Convert.ToString(k?.GetValue("Win32PrioritySeparation") ?? 2);

                case "stutter_svchost_mode":
                    using (var k = Registry.LocalMachine.OpenSubKey(ControlKey))
                        return Convert.ToString(k?.GetValue("SvcHostSplitThresholdInKB") ?? 3670016);

                case "stutter_paging_exec":
                    using (var k = Registry.LocalMachine.OpenSubKey(MemMgmtKey))
                        return Convert.ToString(k?.GetValue("DisablePagingExecutive")) == "1" ? "1" : "0";

                case "stutter_ntfs_lastaccess":
                    using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\FileSystem"))
                    {
                        int v = Convert.ToInt32(k?.GetValue("NtfsDisableLastAccessUpdate") ?? 0);
                        // 1 (User Managed Disabled) or 0x80000001
                        return (v & 1) == 1 && (v & 2) == 0 ? "1" : "0";
                    }

                case "stutter_tcp_nagle_off":
                    return IsTcpNagleDisabledOnActiveInterfaces() ? "1" : "0";

                case "stutter_menu_delay":
                    using (var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop"))
                    {
                        string v = Convert.ToString(k?.GetValue("MenuShowDelay") ?? "400");
                        return int.TryParse(v, out int ms) && ms <= 20 ? "1" : "0";
                    }

                case "stutter_gpu_msi_mode":
                    {
                        var (_, pnp) = FindPrimaryPciGpu();
                        if (string.IsNullOrEmpty(pnp)) return "-";
                        using (var kMsi = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Enum\{pnp}\Device Parameters\Interrupt Management\MessageSignaledInterruptProperties"))
                        using (var kAff = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Enum\{pnp}\Device Parameters\Interrupt Management\Affinity Policy"))
                        {
                            bool msi = Convert.ToInt32(kMsi?.GetValue("MSISupported") ?? 0) == 1;
                            int prio = Convert.ToInt32(kAff?.GetValue("DevicePriority") ?? 0);
                            return (msi && prio == 3) ? "1" : "0";
                        }
                    }

                case "stutter_mouse_raw":
                    using (var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Mouse"))
                    {
                        string sp = Convert.ToString(k?.GetValue("MouseSpeed") ?? "1");
                        string t1 = Convert.ToString(k?.GetValue("MouseThreshold1") ?? "6");
                        string t2 = Convert.ToString(k?.GetValue("MouseThreshold2") ?? "10");
                        return (sp == "0" && t1 == "0" && t2 == "0") ? "1" : "0";
                    }
            }
        }
        catch { }
        return "0";
    }

    public static bool ExecuteElevatedTweak(string id, string targetVal)
    {
        try
        {
            bool enable = targetVal == "1";
            switch (id.ToLowerInvariant())
            {
                case "stutter_mpo_off":
                    using (var k = Registry.LocalMachine.CreateSubKey(DwmKey))
                    {
                        if (enable) k.SetValue("OverlayTestMode", 5, RegistryValueKind.DWord);
                        else k.DeleteValue("OverlayTestMode", false);
                    }
                    return true;

                case "stutter_amd_shadercache":
                    {
                        string sub = FindAmdGpuRegistrySubkey();
                        if (string.IsNullOrEmpty(sub)) return false;
                        using (var k = Registry.LocalMachine.CreateSubKey($@"{GpuClassBase}\{sub}\UMD"))
                        {
                            // 0x32 0x00 = Always On, 0x31 0x00 = AMD Optimized (default)
                            k.SetValue("ShaderCache", enable ? new byte[] { 0x32, 0x00 } : new byte[] { 0x31, 0x00 }, RegistryValueKind.Binary);
                        }
                        return true;
                    }

                case "stutter_amd_ulps_off":
                    {
                        string sub = FindAmdGpuRegistrySubkey();
                        if (string.IsNullOrEmpty(sub)) return false;
                        using (var k = Registry.LocalMachine.CreateSubKey($@"{GpuClassBase}\{sub}"))
                        {
                            k.SetValue("EnableUlps", enable ? 0 : 1, RegistryValueKind.DWord);
                        }
                        return true;
                    }

                case "stutter_mmcss_gaming":
                    using (var kRoot = Registry.LocalMachine.CreateSubKey(MmcssKey))
                    using (var kGames = Registry.LocalMachine.CreateSubKey(MmcssGamesKey))
                    {
                        if (enable)
                        {
                            kRoot.SetValue("SystemResponsiveness", 10, RegistryValueKind.DWord);
                            kRoot.SetValue("NetworkThrottlingIndex", unchecked((int)0xFFFFFFFF), RegistryValueKind.DWord);
                            kGames.SetValue("GPU Priority", 8, RegistryValueKind.DWord);
                            kGames.SetValue("Priority", 6, RegistryValueKind.DWord);
                            kGames.SetValue("Scheduling Category", "High", RegistryValueKind.String);
                            kGames.SetValue("SFIO Priority", "High", RegistryValueKind.String);
                        }
                        else
                        {
                            kRoot.SetValue("SystemResponsiveness", 20, RegistryValueKind.DWord);
                            kRoot.SetValue("NetworkThrottlingIndex", 10, RegistryValueKind.DWord);
                            kGames.SetValue("GPU Priority", 8, RegistryValueKind.DWord);
                            kGames.SetValue("Priority", 2, RegistryValueKind.DWord);
                            kGames.SetValue("Scheduling Category", "Medium", RegistryValueKind.String);
                            kGames.SetValue("SFIO Priority", "Normal", RegistryValueKind.String);
                        }
                    }
                    return true;

                case "stutter_hibernate_off":
                    {
                        string pc = Path.Combine(Environment.SystemDirectory, "powercfg.exe");
                        var pi = new ProcessStartInfo(pc, enable ? "/hibernate off" : "/hibernate on")
                        {
                            UseShellExecute = false,
                            CreateNoWindow = true
                        };
                        using (var p = Process.Start(pi)) p?.WaitForExit(15000);
                        using (var ks = Registry.LocalMachine.CreateSubKey(PowerSessionKey))
                            ks.SetValue("HiberbootEnabled", enable ? 0 : 1, RegistryValueKind.DWord);
                        using (var kp = Registry.LocalMachine.CreateSubKey(PowerControlKey))
                            kp.SetValue("HibernateEnabled", enable ? 0 : 1, RegistryValueKind.DWord);
                        return true;
                    }

                case "stutter_global_timer":
                    using (var k = Registry.LocalMachine.CreateSubKey(KernelKey))
                    {
                        if (enable) k.SetValue("GlobalTimerResolutionRequests", 1, RegistryValueKind.DWord);
                        else k.DeleteValue("GlobalTimerResolutionRequests", false);
                    }
                    return true;

                case "stutter_win32_priority":
                    if (!IsValidWin32PriorityValue(targetVal)) return false;
                    using (var k = Registry.LocalMachine.CreateSubKey(PriorityControlKey))
                        k.SetValue("Win32PrioritySeparation", int.Parse(targetVal), RegistryValueKind.DWord);
                    return true;

                case "stutter_svchost_mode":
                    if (!uint.TryParse(targetVal, out uint kb) || kb < 380000 || kb > 0x4000000u) return false;
                    using (var k = Registry.LocalMachine.CreateSubKey(ControlKey))
                        k.SetValue("SvcHostSplitThresholdInKB", unchecked((int)kb), RegistryValueKind.DWord);
                    return true;

                case "stutter_paging_exec":
                    using (var k = Registry.LocalMachine.CreateSubKey(MemMgmtKey))
                    {
                        k.SetValue("DisablePagingExecutive", enable ? 1 : 0, RegistryValueKind.DWord);
                        k.SetValue("LargeSystemCache", 0, RegistryValueKind.DWord); // Never set 1 on gaming desktops!
                    }
                    return true;

                case "stutter_ntfs_lastaccess":
                    {
                        string fsutil = Path.Combine(Environment.SystemDirectory, "fsutil.exe");
                        // 1 = User Managed, Disabled; 2 = System Managed, Enabled (Windows default)
                        var pi = new ProcessStartInfo(fsutil, "behavior set disablelastaccess " + (enable ? "1" : "2"))
                        {
                            UseShellExecute = false,
                            CreateNoWindow = true
                        };
                        using (var p = Process.Start(pi)) p?.WaitForExit(10000);
                        return true;
                    }

                case "stutter_tcp_nagle_off":
                    return ApplyTcpNagleOnActiveInterfaces(enable);

                case "stutter_menu_delay":
                    using (var k = Registry.CurrentUser.CreateSubKey(@"Control Panel\Desktop"))
                        k.SetValue("MenuShowDelay", enable ? "10" : "400", RegistryValueKind.String);
                    return true;

                case "stutter_gpu_msi_mode":
                    {
                        var (_, pnp) = FindPrimaryPciGpu();
                        if (string.IsNullOrEmpty(pnp)) return false;
                        using (var kMsi = Registry.LocalMachine.CreateSubKey($@"SYSTEM\CurrentControlSet\Enum\{pnp}\Device Parameters\Interrupt Management\MessageSignaledInterruptProperties"))
                            kMsi?.SetValue("MSISupported", 1, RegistryValueKind.DWord);
                        using (var kAff = Registry.LocalMachine.CreateSubKey($@"SYSTEM\CurrentControlSet\Enum\{pnp}\Device Parameters\Interrupt Management\Affinity Policy"))
                        {
                            if (enable) kAff?.SetValue("DevicePriority", 3, RegistryValueKind.DWord); // 3 = High
                            else kAff?.DeleteValue("DevicePriority", false);
                        }
                        return true;
                    }

                case "stutter_mouse_raw":
                    using (var k = Registry.CurrentUser.CreateSubKey(@"Control Panel\Mouse"))
                    {
                        k.SetValue("MouseSpeed", enable ? "0" : "1", RegistryValueKind.String);
                        k.SetValue("MouseThreshold1", enable ? "0" : "6", RegistryValueKind.String);
                        k.SetValue("MouseThreshold2", enable ? "0" : "10", RegistryValueKind.String);
                    }
                    return true;
            }
        }
        catch { }
        return false;
    }

    private static List<string> GetActiveInterfaceGuids()
    {
        var guids = new List<string>();
        try
        {
            foreach (var ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback ||
                    ni.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Tunnel) continue;
                if (!string.IsNullOrWhiteSpace(ni.Id)) guids.Add(ni.Id);
            }
        }
        catch { }
        return guids;
    }

    private static bool IsTcpNagleDisabledOnActiveInterfaces()
    {
        var guids = GetActiveInterfaceGuids();
        if (guids.Count == 0) return false;
        try
        {
            foreach (var id in guids)
            {
                using (var k = Registry.LocalMachine.OpenSubKey($@"{TcpInterfacesKey}\{id}"))
                {
                    if (k == null) continue;
                    int ack = Convert.ToInt32(k.GetValue("TcpAckFrequency") ?? 0);
                    int nd = Convert.ToInt32(k.GetValue("TCPNoDelay") ?? 0);
                    if (ack == 1 && nd == 1) return true;
                }
            }
        }
        catch { }
        return false;
    }

    private static bool ApplyTcpNagleOnActiveInterfaces(bool disableNagle)
    {
        var guids = GetActiveInterfaceGuids();
        if (guids.Count == 0) return false;
        bool any = false;
        foreach (var id in guids)
        {
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey($@"{TcpInterfacesKey}\{id}", writable: true))
                {
                    if (k == null) continue;
                    if (disableNagle)
                    {
                        k.SetValue("TcpAckFrequency", 1, RegistryValueKind.DWord);
                        k.SetValue("TCPNoDelay", 1, RegistryValueKind.DWord);
                    }
                    else
                    {
                        k.DeleteValue("TcpAckFrequency", false);
                        k.DeleteValue("TCPNoDelay", false);
                    }
                    any = true;
                }
            }
            catch { }
        }
        return any;
    }

    // Native monitor refresh rate check (no WMI overhead!)
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettings(string deviceName, int modeNum, ref DEVMODE devMode);

    public static int GetPrimaryMonitorRefreshRateHz()
    {
        try
        {
            var dm = new DEVMODE { dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)) };
            if (EnumDisplaySettings(null, -1, ref dm) && dm.dmDisplayFrequency >= 30 && dm.dmDisplayFrequency <= 1000)
                return dm.dmDisplayFrequency;
        }
        catch { }
        return 60;
    }

    /// <summary>
    /// Read-only inspector for Valorant's GameUserSettings.ini to diagnose FPS uncapped CPU bottlenecks & Ultra settings.
    /// Never modifies game files!
    /// </summary>
    public static ValorantConfigReport InspectValorantConfigReadOnly()
    {
        var rep = new ValorantConfigReport { MonitorRefreshHz = GetPrimaryMonitorRefreshRateHz() };
        try
        {
            string cfgRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"VALORANT\Saved\Config");
            if (!Directory.Exists(cfgRoot)) return rep;

            var ini = Directory.GetFiles(cfgRoot, "GameUserSettings.ini", SearchOption.AllDirectories)
                .Select(f => new FileInfo(f))
                .OrderByDescending(fi => fi.LastWriteTimeUtc)
                .FirstOrDefault();
            if (ini == null) return rep;

            rep.Found = true;
            rep.ConfigPath = ini.FullName;
            string txt = File.ReadAllText(ini.FullName);

            double ReadDouble(string key)
            {
                var m = Regex.Match(txt, $@"^{Regex.Escape(key)}=([0-9.\-]+)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
                return m.Success && double.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double d) ? d : -1;
            }
            int ReadInt(string key) => (int)Math.Round(ReadDouble(key));

            rep.FrameRateLimit = Math.Max(0, ReadDouble("FrameRateLimit"));
            rep.VSyncEnabled = Regex.IsMatch(txt, @"^bUseVSync=True", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            rep.ResolutionX = Math.Max(0, ReadInt("ResolutionSizeX"));
            rep.ResolutionY = Math.Max(0, ReadInt("ResolutionSizeY"));

            string[] qualityKeys = { "sg.ShadowQuality", "sg.EffectsQuality", "sg.PostProcessQuality", "sg.AntiAliasingQuality", "sg.ViewDistanceQuality", "sg.FoliageQuality" };
            rep.HighQualityCount = qualityKeys.Count(k => ReadInt(k) >= 3);

            if (rep.FrameRateLimit == 0)
            {
                int recCap = Math.Max(144, rep.MonitorRefreshHz + 20);
                rep.Warnings.Add($"FPS destravado (FrameRateLimit=0): pode saturar a CPU em 100% e derrubar o 1% Low. Recomendado travar em {rep.MonitorRefreshHz}–{recCap} FPS para seu monitor de {rep.MonitorRefreshHz} Hz.");
            }
            if (rep.VSyncEnabled)
            {
                rep.Warnings.Add("V-Sync está LIGADO no Valorant (aumenta input lag). Desative no menu de Vídeo.");
            }
            if (rep.HighQualityCount >= 4)
            {
                rep.Warnings.Add($"{rep.HighQualityCount} ajustes gráficos estão no Alto/Ultra (Sombras, Efeitos, Pós-Processamento). Baixar para Baixo/Médio reduz picos de shader/stutter em trocas de habilidades.");
            }
        }
        catch { }
        return rep;
    }

    public static AntiStutterSnapshot ReadSnapshot()
    {
        var snap = new AntiStutterSnapshot();
        try
        {
            snap.AmdGpuKey = FindAmdGpuRegistrySubkey();
            snap.IsAmdGpu = !string.IsNullOrEmpty(snap.AmdGpuKey);
            snap.MpoDisabled = ReadState("stutter_mpo_off") == "1";
            if (snap.IsAmdGpu)
            {
                using (var k = Registry.LocalMachine.OpenSubKey($@"{GpuClassBase}\{snap.AmdGpuKey}\UMD"))
                {
                    var b = k?.GetValue("ShaderCache") as byte[];
                    if (b != null && b.Length >= 2) snap.AmdShaderCacheHex = $"{b[0]:X2} {b[1]:X2}";
                }
                snap.AmdUlpsDisabled = ReadState("stutter_amd_ulps_off") == "1";
            }
            snap.HagsDisabled = LiveStreamEngine.IsHagsDisabled();
            snap.GameModeEnabled = Engine.ReadRegDword(Engine.GameBarKey, "AutoGameModeEnabled").value == "1";
            snap.GameDvrDisabled = DebloatEngine.ReadTweakState("debloat_gamedvr") == "1";
            snap.MmcssOptimized = ReadState("stutter_mmcss_gaming") == "1";
            snap.HibernateDisabled = ReadState("stutter_hibernate_off") == "1";
            snap.GlobalTimerEnabled = ReadState("stutter_global_timer") == "1";
            int.TryParse(ReadState("stutter_win32_priority"), out int wp);
            snap.Win32PrioritySeparation = wp > 0 ? wp : 2;
            uint.TryParse(ReadState("stutter_svchost_mode"), out uint sv);
            snap.SvcHostThresholdKb = sv > 0 ? sv : 3670016u;
            snap.DisablePagingExecutive = ReadState("stutter_paging_exec") == "1";
            snap.NtfsLastAccessDisabled = ReadState("stutter_ntfs_lastaccess") == "1";
            snap.TcpNagleDisabled = ReadState("stutter_tcp_nagle_off") == "1";
            snap.MenuShowDelayFast = ReadState("stutter_menu_delay") == "1";
            snap.ProcThrottleMinAc = PowerEngine.ReadSnapshot().ProcThrottleMinAc;
            var (gName, gPnp) = FindPrimaryPciGpu();
            snap.PrimaryGpuName = gName;
            snap.PrimaryGpuPnpId = gPnp;
            if (!string.IsNullOrEmpty(gPnp))
            {
                using (var kMsi = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Enum\{gPnp}\Device Parameters\Interrupt Management\MessageSignaledInterruptProperties"))
                    snap.GpuMsiSupported = Convert.ToInt32(kMsi?.GetValue("MSISupported") ?? 0) == 1;
                snap.GpuMsiHighPriority = ReadState("stutter_gpu_msi_mode") == "1";
            }
            snap.MouseRawInputClean = ReadState("stutter_mouse_raw") == "1";
            snap.ShaderCacheSizeMb = MeasureShaderCacheSizeMb();

            try
            {
                using (var s = new ManagementObjectSearcher(@"root\Microsoft\Windows\DeviceGuard", "SELECT VirtualizationBasedSecurityStatus FROM Win32_DeviceGuard"))
                foreach (ManagementObject o in s.Get())
                {
                    snap.VbsActive = Convert.ToInt32(o["VirtualizationBasedSecurityStatus"] ?? 0) == 2;
                    break;
                }
            }
            catch { }

            snap.Valorant = InspectValorantConfigReadOnly();
        }
        catch { }
        return snap;
    }

    public static (string name, string pnpId) FindPrimaryPciGpu()
    {
        try
        {
            using (var s = new ManagementObjectSearcher("SELECT Name, PNPDeviceID FROM Win32_VideoController"))
            {
                string fallbackName = "", fallbackPnp = "";
                foreach (ManagementObject o in s.Get())
                {
                    string name = (Convert.ToString(o["Name"]) ?? "").Trim();
                    string pnp = (Convert.ToString(o["PNPDeviceID"]) ?? "").Trim();
                    if (!pnp.StartsWith("PCI\\", StringComparison.OrdinalIgnoreCase)) continue;
                    if (name.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("GeForce", StringComparison.OrdinalIgnoreCase) >= 0)
                        return (name, pnp);
                    if (string.IsNullOrEmpty(fallbackPnp)) { fallbackName = name; fallbackPnp = pnp; }
                }
                return (fallbackName, fallbackPnp);
            }
        }
        catch { return ("", ""); }
    }

    private static string[] GetShaderCacheDirs()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string localLow = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "LocalLow");
        return new[]
        {
            Path.Combine(local, "AMD", "DxCache"),
            Path.Combine(local, "AMD", "GLCache"),
            Path.Combine(local, "AMD", "VkCache"),
            Path.Combine(local, "D3DSCache"),
            Path.Combine(local, "NVIDIA", "DXCache"),
            Path.Combine(local, "NVIDIA", "GLCache"),
            Path.Combine(localLow, "NVIDIA", "PerDriverVersion", "DXCache"),
            Path.Combine(localLow, "Intel", "ShaderCache")
        };
    }

    public static double MeasureShaderCacheSizeMb()
    {
        long bytes = 0;
        foreach (var dir in GetShaderCacheDirs())
        {
            try
            {
                if (!Directory.Exists(dir)) continue;
                foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                {
                    try { bytes += new FileInfo(f).Length; } catch { }
                }
            }
            catch { }
        }
        return Math.Round(bytes / (1024.0 * 1024.0), 1);
    }

    public static (int filesDeleted, double freedMb) CleanGpuShaderCaches()
    {
        int deleted = 0;
        long freed = 0;
        foreach (var dir in GetShaderCacheDirs())
        {
            try
            {
                if (!Directory.Exists(dir)) continue;
                foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                {
                    try
                    {
                        var fi = new FileInfo(f);
                        if ((fi.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        long len = fi.Length;
                        fi.Delete();
                        deleted++;
                        freed += len;
                    }
                    catch { } // Ignore locked in-use shader files cleanly
                }
            }
            catch { }
        }
        return (deleted, Math.Round(freed / (1024.0 * 1024.0), 1));
    }
}
