using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using Microsoft.Win32;

public class CpuOverboostProfile
{
    public string ProfileName { get; set; } = "Stock"; // Stock | GamerOverboost | ExtremeC0 | Custom
    public bool AutoApplyOnStart { get; set; }
    public int PerfEpp { get; set; } = 50;             // 0..100 (0 = Max Boost CPPC)
    public int PerfBoostMode { get; set; } = 2;        // 0..6 (2 = Aggressive, 5 = Aggressive Guaranteed)
    public int PerfBoostPol { get; set; } = 100;       // 0..100
    public int PerfIncThreshold { get; set; } = 30;    // 1..100 (% load to ramp up)
    public int PerfDecThreshold { get; set; } = 15;    // 1..100 (% load to ramp down)
    public int PerfCheckMs { get; set; } = 30;         // 10..500 ms
    public int LatencyHintPerf { get; set; } = 100;    // 0..100
    public int PerfAutonomous { get; set; } = 1;       // 0 or 1
    public int CpMinCores { get; set; } = 100;         // 0..100 (100 = Core Parking OFF)
    public int IdleDisable { get; set; } = 0;          // 0 or 1 (1 = C-States OFF / C0 Always Awake)
}

public class CpuOverboostSnapshot
{
    public string CpuName { get; set; } = "Processador";
    public string Vendor { get; set; } = "Desconhecido"; // AMD | Intel | Outro
    public bool IsAmdRyzen { get; set; }
    public string Motherboard { get; set; } = "";
    public bool IsA320Chipset { get; set; }
    public int Cores { get; set; }
    public int LogicalCores { get; set; }
    public int MaxClockMhz { get; set; }
    public bool RyzenMasterInstalled { get; set; }
    public string ActivePlanName { get; set; } = "";
    public CpuOverboostProfile LiveValues { get; set; } = new CpuOverboostProfile();
    public CpuOverboostProfile SavedProfile { get; set; } = new CpuOverboostProfile();
    public bool IsOverboostActive { get; set; }
    public bool IsExtremeC0Active { get; set; }
}

/// <summary>
/// Optional CPU Overboost Pro Engine (Ryzen / Intel) — 100% Zero Kernel Driver, 100% Riot Vanguard-safe,
/// and 100% Persistent across reboots (unlike Ryzen Master, which resets profiles on restart!).
/// Unlocks and tunes Windows' hidden CPPC / HWP / Boost / Core-Parking / C-States kernel power parameters
/// via documented powrprof.dll APIs.
/// </summary>
public static class CpuOverboostEngine
{
    // Verified exact Windows 10/11 SUB_PROCESSOR hidden power setting GUIDs
    public static readonly Guid PerfEppGuid = new Guid("36687f9e-e3a5-4dbf-b1dc-15eb381c6863");
    public static readonly Guid PerfBoostPolGuid = new Guid("45bcc044-d885-43e2-8605-ee0ec6e96b59");
    public static readonly Guid PerfIncThresholdGuid = new Guid("06cadf0e-64ed-448a-8927-ce7bf90eb35d");
    public static readonly Guid PerfDecThresholdGuid = new Guid("12a0ab44-fe28-4fa9-b3bd-4b64f44960a6");
    public static readonly Guid PerfIncPolGuid = new Guid("465e1f50-b610-473a-ab58-00d1077dc418");
    public static readonly Guid PerfDecPolGuid = new Guid("40fbefc7-2e9d-4d25-a185-0cfd8574bac6");
    public static readonly Guid PerfCheckGuid = new Guid("4d2b0152-7d5c-498b-88e2-34345392a2c5");
    public static readonly Guid IdleDisableGuid = new Guid("5d76a2ca-e8c0-402f-a133-2158492d58ad");
    public static readonly Guid LatencyHintPerfGuid = new Guid("619b7505-003b-4e82-b7a6-4dd29c300971");
    public static readonly Guid PerfAutonomousGuid = new Guid("8baa4a8a-14c6-4451-8e8b-14bdbd197537");

    public static readonly HashSet<string> ValidPresets = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "stock", "gamer_boost", "extreme_c0", "unhide_all"
    };

    private static string ConfigPath => Path.Combine(Engine.Root, "cpu_overboost.cfg");
    private static string _cachedCpuName, _cachedBoard;
    private static int _cachedCores, _cachedMaxMhz;

    public static bool IsValidPreset(string preset) =>
        !string.IsNullOrWhiteSpace(preset) && ValidPresets.Contains(preset);

    public static CpuOverboostProfile BuildPreset(string preset)
    {
        switch ((preset ?? "").ToLowerInvariant())
        {
            case "gamer_boost":
                return new CpuOverboostProfile
                {
                    ProfileName = "GamerOverboost",
                    PerfEpp = 0,
                    PerfBoostMode = 2,      // Aggressive
                    PerfBoostPol = 100,     // 100% turbo budget
                    PerfIncThreshold = 10,  // Instant ramp-up (AMD Ryzen High Perf signature!)
                    PerfDecThreshold = 8,   // Hold boost longer
                    PerfCheckMs = 15,       // 15ms ultra-fast boost response
                    LatencyHintPerf = 100,  // Max performance on frame latency spikes
                    PerfAutonomous = 1,     // CPPC / HWP hardware autonomous
                    CpMinCores = 100,       // Core Parking OFF
                    IdleDisable = 0         // Safe C-states kept enabled (cool idle)
                };
            case "extreme_c0":
                return new CpuOverboostProfile
                {
                    ProfileName = "ExtremeC0",
                    PerfEpp = 0,
                    PerfBoostMode = 5,      // Aggressive Guaranteed
                    PerfBoostPol = 100,
                    PerfIncThreshold = 5,
                    PerfDecThreshold = 5,
                    PerfCheckMs = 10,
                    LatencyHintPerf = 100,
                    PerfAutonomous = 1,
                    CpMinCores = 100,
                    IdleDisable = 1         // C-States OFF -> zero wake latency (higher temps/power!)
                };
            default: // stock
                return new CpuOverboostProfile
                {
                    ProfileName = "Stock",
                    PerfEpp = 50,
                    PerfBoostMode = 2,
                    PerfBoostPol = 60,
                    PerfIncThreshold = 30,
                    PerfDecThreshold = 15,
                    PerfCheckMs = 30,
                    LatencyHintPerf = 100,
                    PerfAutonomous = 1,
                    CpMinCores = 100,
                    IdleDisable = 0
                };
        }
    }

    public static CpuOverboostProfile LoadSavedProfile()
    {
        var p = BuildPreset("stock");
        try
        {
            if (!File.Exists(ConfigPath)) return p;
            foreach (var raw in File.ReadAllLines(ConfigPath))
            {
                int eq = raw.IndexOf('=');
                if (eq <= 0) continue;
                string k = raw.Substring(0, eq).Trim();
                string v = raw.Substring(eq + 1).Trim();
                if (k == "ProfileName") p.ProfileName = v;
                else if (k == "AutoApplyOnStart" && bool.TryParse(v, out bool b)) p.AutoApplyOnStart = b;
                else if (k == "PerfEpp" && int.TryParse(v, out int i1)) p.PerfEpp = Clamp(i1, 0, 100);
                else if (k == "PerfBoostMode" && int.TryParse(v, out int i2)) p.PerfBoostMode = Clamp(i2, 0, 6);
                else if (k == "PerfBoostPol" && int.TryParse(v, out int i3)) p.PerfBoostPol = Clamp(i3, 0, 100);
                else if (k == "PerfIncThreshold" && int.TryParse(v, out int i4)) p.PerfIncThreshold = Clamp(i4, 1, 100);
                else if (k == "PerfDecThreshold" && int.TryParse(v, out int i5)) p.PerfDecThreshold = Clamp(i5, 1, 100);
                else if (k == "PerfCheckMs" && int.TryParse(v, out int i6)) p.PerfCheckMs = Clamp(i6, 10, 500);
                else if (k == "LatencyHintPerf" && int.TryParse(v, out int i7)) p.LatencyHintPerf = Clamp(i7, 0, 100);
                else if (k == "PerfAutonomous" && int.TryParse(v, out int i8)) p.PerfAutonomous = Clamp(i8, 0, 1);
                else if (k == "CpMinCores" && int.TryParse(v, out int i9)) p.CpMinCores = Clamp(i9, 0, 100);
                else if (k == "IdleDisable" && int.TryParse(v, out int i10)) p.IdleDisable = Clamp(i10, 0, 1);
            }
        }
        catch { }
        return p;
    }

    public static void SaveProfile(CpuOverboostProfile p)
    {
        if (p == null) return;
        try
        {
            Directory.CreateDirectory(Engine.Root);
            File.WriteAllLines(ConfigPath, new[]
            {
                $"ProfileName={p.ProfileName}",
                $"AutoApplyOnStart={p.AutoApplyOnStart}",
                $"PerfEpp={Clamp(p.PerfEpp, 0, 100)}",
                $"PerfBoostMode={Clamp(p.PerfBoostMode, 0, 6)}",
                $"PerfBoostPol={Clamp(p.PerfBoostPol, 0, 100)}",
                $"PerfIncThreshold={Clamp(p.PerfIncThreshold, 1, 100)}",
                $"PerfDecThreshold={Clamp(p.PerfDecThreshold, 1, 100)}",
                $"PerfCheckMs={Clamp(p.PerfCheckMs, 10, 500)}",
                $"LatencyHintPerf={Clamp(p.LatencyHintPerf, 0, 100)}",
                $"PerfAutonomous={Clamp(p.PerfAutonomous, 0, 1)}",
                $"CpMinCores={Clamp(p.CpMinCores, 0, 100)}",
                $"IdleDisable={Clamp(p.IdleDisable, 0, 1)}"
            });
        }
        catch { }
    }

    private static int Clamp(int v, int min, int max) => Math.Max(min, Math.Min(max, v));

    public static CpuOverboostSnapshot ReadSnapshot()
    {
        if (string.IsNullOrEmpty(_cachedCpuName))
        {
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Name, NumberOfCores, MaxClockSpeed FROM Win32_Processor"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        _cachedCpuName = (Convert.ToString(o["Name"]) ?? "Processador").Trim();
                        _cachedCores = Convert.ToInt32(o["NumberOfCores"] ?? Environment.ProcessorCount / 2);
                        _cachedMaxMhz = Convert.ToInt32(o["MaxClockSpeed"] ?? 0);
                        break;
                    }
                }
            }
            catch { _cachedCpuName = "Processador x64"; }
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Manufacturer, Product FROM Win32_BaseBoard"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        _cachedBoard = $"{Convert.ToString(o["Manufacturer"])?.Trim()} {Convert.ToString(o["Product"])?.Trim()}".Trim();
                        break;
                    }
                }
            }
            catch { _cachedBoard = ""; }
        }

        var snap = new CpuOverboostSnapshot
        {
            CpuName = _cachedCpuName ?? "Processador",
            Motherboard = _cachedBoard ?? "",
            Cores = Math.Max(1, _cachedCores),
            LogicalCores = Environment.ProcessorCount,
            MaxClockMhz = _cachedMaxMhz,
            SavedProfile = LoadSavedProfile(),
            RyzenMasterInstalled = Directory.Exists(@"C:\Program Files\AMD\RyzenMaster")
        };

        snap.IsAmdRyzen = snap.CpuName.IndexOf("Ryzen", StringComparison.OrdinalIgnoreCase) >= 0 ||
                          snap.CpuName.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0;
        snap.Vendor = snap.IsAmdRyzen ? "AMD" : (snap.CpuName.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0 ? "Intel" : "Outro");
        snap.IsA320Chipset = snap.Motherboard.IndexOf("A320", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             snap.Motherboard.IndexOf("A520", StringComparison.OrdinalIgnoreCase) >= 0;

        var active = PowerEngine.GetActiveSchemeGuid();
        snap.ActivePlanName = PowerEngine.GetSchemeFriendlyName(active);

        var live = new CpuOverboostProfile
        {
            PerfEpp = PowerEngine.ReadAcValue(active, Rules.SubProcessorGuid, PerfEppGuid) ?? 50,
            PerfBoostMode = PowerEngine.ReadAcValue(active, Rules.SubProcessorGuid, Rules.PerfBoostModeGuid) ?? 2,
            PerfBoostPol = PowerEngine.ReadAcValue(active, Rules.SubProcessorGuid, PerfBoostPolGuid) ?? 60,
            PerfIncThreshold = PowerEngine.ReadAcValue(active, Rules.SubProcessorGuid, PerfIncThresholdGuid) ?? 30,
            PerfDecThreshold = PowerEngine.ReadAcValue(active, Rules.SubProcessorGuid, PerfDecThresholdGuid) ?? 15,
            PerfCheckMs = PowerEngine.ReadAcValue(active, Rules.SubProcessorGuid, PerfCheckGuid) ?? 30,
            LatencyHintPerf = PowerEngine.ReadAcValue(active, Rules.SubProcessorGuid, LatencyHintPerfGuid) ?? 100,
            PerfAutonomous = PowerEngine.ReadAcValue(active, Rules.SubProcessorGuid, PerfAutonomousGuid) ?? 1,
            CpMinCores = PowerEngine.ReadAcValue(active, Rules.SubProcessorGuid, Rules.CpMinCoresGuid) ?? 100,
            IdleDisable = PowerEngine.ReadAcValue(active, Rules.SubProcessorGuid, IdleDisableGuid) ?? 0
        };
        snap.LiveValues = live;
        snap.IsExtremeC0Active = live.IdleDisable == 1;
        snap.IsOverboostActive = live.PerfEpp <= 10 && live.PerfIncThreshold <= 15 && live.CpMinCores >= 100 && live.PerfBoostPol >= 95;
        return snap;
    }

    public static string EncodeCustomPayload(CpuOverboostProfile p) =>
        $"{Clamp(p.PerfEpp, 0, 100)},{Clamp(p.PerfBoostMode, 0, 6)},{Clamp(p.PerfBoostPol, 0, 100)},{Clamp(p.PerfIncThreshold, 1, 100)},{Clamp(p.PerfDecThreshold, 1, 100)},{Clamp(p.PerfCheckMs, 10, 500)},{Clamp(p.LatencyHintPerf, 0, 100)},{Clamp(p.PerfAutonomous, 0, 1)},{Clamp(p.CpMinCores, 0, 100)},{Clamp(p.IdleDisable, 0, 1)}";

    public static bool TryDecodeCustomPayload(string csv, out CpuOverboostProfile p)
    {
        p = null;
        if (string.IsNullOrWhiteSpace(csv)) return false;
        var parts = csv.Split(',');
        if (parts.Length != 10) return false;
        var vals = new int[10];
        for (int i = 0; i < 10; i++)
            if (!int.TryParse(parts[i].Trim(), out vals[i])) return false;

        p = new CpuOverboostProfile
        {
            ProfileName = "Custom",
            PerfEpp = Clamp(vals[0], 0, 100),
            PerfBoostMode = Clamp(vals[1], 0, 6),
            PerfBoostPol = Clamp(vals[2], 0, 100),
            PerfIncThreshold = Clamp(vals[3], 1, 100),
            PerfDecThreshold = Clamp(vals[4], 1, 100),
            PerfCheckMs = Clamp(vals[5], 10, 500),
            LatencyHintPerf = Clamp(vals[6], 0, 100),
            PerfAutonomous = Clamp(vals[7], 0, 1),
            CpMinCores = Clamp(vals[8], 0, 100),
            IdleDisable = Clamp(vals[9], 0, 1)
        };
        return true;
    }

    public static bool ExecuteElevatedPresetOrCustom(string mode, string customCsv = "")
    {
        try
        {
            if (string.Equals(mode, "unhide_all", StringComparison.OrdinalIgnoreCase))
            {
                Guid[] hidden =
                {
                    PerfEppGuid, Rules.PerfBoostModeGuid, PerfBoostPolGuid,
                    PerfIncThresholdGuid, PerfDecThresholdGuid, PerfCheckGuid,
                    IdleDisableGuid, LatencyHintPerfGuid, PerfAutonomousGuid,
                    Rules.CpMinCoresGuid, Rules.ProcFreqMaxGuid
                };
                foreach (var g in hidden)
                {
                    try
                    {
                        string regPath = $@"SYSTEM\CurrentControlSet\Control\Power\PowerSettings\{Rules.SubProcessorGuid:D}\{g:D}";
                        using (var k = Registry.LocalMachine.OpenSubKey(regPath, writable: true))
                            k?.SetValue("Attributes", 2, RegistryValueKind.DWord);
                    }
                    catch { }
                }
                return true;
            }

            CpuOverboostProfile target;
            if (string.Equals(mode, "custom", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryDecodeCustomPayload(customCsv, out target)) return false;
            }
            else if (IsValidPreset(mode))
            {
                target = BuildPreset(mode);
            }
            else return false;

            var active = PowerEngine.GetActiveSchemeGuid();
            // Batch all 16 AC writes with WriteAcRaw and commit once with ActivateScheme (1 kernel power broadcast instead of 16!)
            PowerEngine.WriteAcRaw(active, Rules.SubProcessorGuid, PerfEppGuid, (uint)target.PerfEpp);
            PowerEngine.WriteAcRaw(active, Rules.SubProcessorGuid, Rules.PerfBoostModeGuid, (uint)target.PerfBoostMode);
            PowerEngine.WriteAcRaw(active, Rules.SubProcessorGuid, PerfBoostPolGuid, (uint)target.PerfBoostPol);
            PowerEngine.WriteAcRaw(active, Rules.SubProcessorGuid, PerfIncThresholdGuid, (uint)target.PerfIncThreshold);
            PowerEngine.WriteAcRaw(active, Rules.SubProcessorGuid, PerfDecThresholdGuid, (uint)target.PerfDecThreshold);
            PowerEngine.WriteAcRaw(active, Rules.SubProcessorGuid, PerfIncPolGuid, target.PerfIncThreshold <= 15 ? 2u : 1u);
            PowerEngine.WriteAcRaw(active, Rules.SubProcessorGuid, PerfDecPolGuid, 1u);
            PowerEngine.WriteAcRaw(active, Rules.SubProcessorGuid, PerfCheckGuid, (uint)target.PerfCheckMs);
            PowerEngine.WriteAcRaw(active, Rules.SubProcessorGuid, LatencyHintPerfGuid, (uint)target.LatencyHintPerf);
            PowerEngine.WriteAcRaw(active, Rules.SubProcessorGuid, PerfAutonomousGuid, (uint)target.PerfAutonomous);
            PowerEngine.WriteAcRaw(active, Rules.SubProcessorGuid, Rules.CpMinCoresGuid, (uint)target.CpMinCores);
            PowerEngine.WriteAcRaw(active, Rules.SubProcessorGuid, Rules.CpMinCores1Guid, (uint)target.CpMinCores);
            PowerEngine.WriteAcRaw(active, Rules.SubProcessorGuid, IdleDisableGuid, (uint)target.IdleDisable);
            PowerEngine.WriteAcRaw(active, Rules.SubProcessorGuid, Rules.ProcFreqMaxGuid, 0u);
            PowerEngine.WriteAcRaw(active, Rules.SubProcessorGuid, Rules.ProcThrottleMinGuid, target.IdleDisable == 1 ? 100u : 5u);
            PowerEngine.WriteAcRaw(active, Rules.SubProcessorGuid, Rules.ProcThrottleMaxGuid, 100u);
            PowerEngine.ActivateScheme(active);
            return true;
        }
        catch { return false; }
    }
}
