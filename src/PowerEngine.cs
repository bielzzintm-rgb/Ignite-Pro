using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

public class PowerSnapshot
{
    public Guid ActiveScheme { get; set; }
    public string ActiveSchemeName { get; set; } = "Desconhecido";
    public bool IsOnAcPower { get; set; } = true;
    public int BatteryPercent { get; set; } = -1; // -1 = desktop / no battery
    public bool HasBattery { get; set; }
    public static readonly Guid IgnitePlanGuid = new Guid(Rules.Plan);
    public bool IsIgnitePlanActive => ActiveScheme == IgnitePlanGuid;
    public int? CpMinCoresAc { get; set; }
    public int? CpMinCoresDc { get; set; }
    public int? PerfBoostModeAc { get; set; }
    public int? PerfBoostModeDc { get; set; }
    public int? ProcThrottleMinAc { get; set; }
    public int? ProcThrottleMaxAc { get; set; }
    public int? ProcFreqMaxAc { get; set; } // 0 = Unlimited (Turbo Unlocked)
    public int? PcieAspmAc { get; set; }
    public int? UsbSuspendAc { get; set; }
    public bool IsGamerBoostFullyActive =>
        IsIgnitePlanActive &&
        (CpMinCoresAc ?? 0) == 100 &&
        (PerfBoostModeAc ?? 0) >= 2 &&
        (ProcFreqMaxAc ?? 1) == 0;
}

public static class PowerEngine
{
    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;       // 0 = Battery, 1 = AC, 255 = Unknown
        public byte BatteryFlag;        // 128 = No system battery
        public byte BatteryLifePercent; // 0..100, 255 = Unknown
        public byte SystemStatusFlag;
        public uint BatteryLifeTime;
        public uint BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS lpSystemPowerStatus);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr hMem);

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern uint PowerGetActiveScheme(IntPtr UserRootPowerKey, out IntPtr ActivePolicyGuid);

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern uint PowerSetActiveScheme(IntPtr UserRootPowerKey, ref Guid SchemeGuid);

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern uint PowerDuplicateScheme(IntPtr RootPowerKey, ref Guid SourceSchemeGuid, ref IntPtr DestinationSchemeGuid);

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern uint PowerDeleteScheme(IntPtr RootPowerKey, ref Guid SchemeGuid);

    [DllImport("powrprof.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint PowerReadFriendlyName(
        IntPtr RootPowerKey,
        ref Guid SchemeGuid,
        IntPtr SubGroupOfPowerSettingsGuid,
        IntPtr PowerSettingGuid,
        byte[] Buffer,
        ref uint BufferSize);

    [DllImport("powrprof.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint PowerWriteFriendlyName(
        IntPtr RootPowerKey,
        ref Guid SchemeGuid,
        IntPtr SubGroupOfPowerSettingsGuid,
        IntPtr PowerSettingGuid,
        byte[] Buffer,
        uint BufferSize);

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern uint PowerReadACValueIndex(
        IntPtr RootPowerKey,
        ref Guid SchemeGuid,
        ref Guid SubGroupOfPowerSettingsGuid,
        ref Guid PowerSettingGuid,
        out uint AcValueIndex);

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern uint PowerWriteACValueIndex(
        IntPtr RootPowerKey,
        ref Guid SchemeGuid,
        ref Guid SubGroupOfPowerSettingsGuid,
        ref Guid PowerSettingGuid,
        uint AcValueIndex);

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern uint PowerReadDCValueIndex(
        IntPtr RootPowerKey,
        ref Guid SchemeGuid,
        ref Guid SubGroupOfPowerSettingsGuid,
        ref Guid PowerSettingGuid,
        out uint DcValueIndex);

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern uint PowerWriteDCValueIndex(
        IntPtr RootPowerKey,
        ref Guid SchemeGuid,
        ref Guid SubGroupOfPowerSettingsGuid,
        ref Guid PowerSettingGuid,
        uint DcValueIndex);

    public static Guid GetActiveSchemeGuid()
    {
        uint rc = PowerGetActiveScheme(IntPtr.Zero, out IntPtr ptr);
        if (rc != 0 || ptr == IntPtr.Zero)
            throw new InvalidOperationException("Não foi possível consultar o plano de energia ativo (powrprof.dll).");
        try
        {
            return Marshal.PtrToStructure<Guid>(ptr);
        }
        finally
        {
            LocalFree(ptr);
        }
    }

    public static string GetSchemeFriendlyName(Guid scheme)
    {
        uint size = 0;
        PowerReadFriendlyName(IntPtr.Zero, ref scheme, IntPtr.Zero, IntPtr.Zero, null, ref size);
        if (size == 0 || size > 4096) return scheme.ToString("D");
        var buf = new byte[size];
        if (PowerReadFriendlyName(IntPtr.Zero, ref scheme, IntPtr.Zero, IntPtr.Zero, buf, ref size) != 0)
            return scheme.ToString("D");
        return Encoding.Unicode.GetString(buf).TrimEnd('\0');
    }

    public static bool SchemeExists(Guid scheme)
    {
        uint size = 0;
        uint rc = PowerReadFriendlyName(IntPtr.Zero, ref scheme, IntPtr.Zero, IntPtr.Zero, null, ref size);
        return rc == 0 || rc == 234; // ERROR_SUCCESS or ERROR_MORE_DATA
    }

    public static bool IsIgniteOwnedPlan(Guid scheme)
    {
        if (!SchemeExists(scheme)) return false;
        string name = GetSchemeFriendlyName(scheme);
        return name.IndexOf("Ignite", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    public static int? ReadAcValue(Guid scheme, Guid subgroup, Guid setting)
    {
        uint rc = PowerReadACValueIndex(IntPtr.Zero, ref scheme, ref subgroup, ref setting, out uint val);
        return rc == 0 ? (int?)val : null;
    }

    public static int? ReadDcValue(Guid scheme, Guid subgroup, Guid setting)
    {
        uint rc = PowerReadDCValueIndex(IntPtr.Zero, ref scheme, ref subgroup, ref setting, out uint val);
        return rc == 0 ? (int?)val : null;
    }

    public static bool WriteAcRaw(Guid scheme, Guid subgroup, Guid setting, uint value)
    {
        bool ok = PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref subgroup, ref setting, value) == 0;
        if (ok) InvalidateCache();
        return ok;
    }

    public static bool WriteAcValue(Guid scheme, Guid subgroup, Guid setting, uint value)
    {
        uint rc = PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref subgroup, ref setting, value);
        if (rc != 0) return false;
        bool ok = PowerSetActiveScheme(IntPtr.Zero, ref scheme) == 0;
        InvalidateCache();
        return ok;
    }

    public static bool ActivateScheme(Guid scheme)
    {
        bool ok = PowerSetActiveScheme(IntPtr.Zero, ref scheme) == 0;
        InvalidateCache();
        return ok;
    }

    public static (Guid subgroup, Guid setting) ResolvePowerKey(string key)
    {
        switch (key.ToUpperInvariant())
        {
            case "CPMINCORES": return (Rules.SubProcessorGuid, Rules.CpMinCoresGuid);
            case "CPMINCORES1": return (Rules.SubProcessorGuid, Rules.CpMinCores1Guid);
            case "CPMAXCORES": return (Rules.SubProcessorGuid, Rules.CpMaxCoresGuid);
            case "PERFBOOSTMODE": return (Rules.SubProcessorGuid, Rules.PerfBoostModeGuid);
            case "PROCTHROTTLEMIN": return (Rules.SubProcessorGuid, Rules.ProcThrottleMinGuid);
            case "PROCTHROTTLEMAX": return (Rules.SubProcessorGuid, Rules.ProcThrottleMaxGuid);
            case "PROCFREQMAX": return (Rules.SubProcessorGuid, Rules.ProcFreqMaxGuid);
            case "PCIE_ASPM": return (Rules.SubPciExpressGuid, Rules.PcieAspmGuid);
            case "USB_SUSPEND": return (Rules.SubUsbGuid, Rules.UsbSuspendGuid);
            default: throw new ArgumentException("Chave de energia não permitida: " + key);
        }
    }

    private static readonly object _cacheLock = new object();
    private static PowerSnapshot _cachedSnap;
    private static DateTime _cachedSnapUtc = DateTime.MinValue;
    private static bool _powerEventHooked;

    public static void InvalidateCache()
    {
        lock (_cacheLock) { _cachedSnapUtc = DateTime.MinValue; }
    }

    public static PowerSnapshot ReadSnapshot(bool forceRefresh = false)
    {
        if (!_powerEventHooked)
        {
            _powerEventHooked = true;
            try { Microsoft.Win32.SystemEvents.PowerModeChanged += (s, e) => InvalidateCache(); } catch { }
        }

        lock (_cacheLock)
        {
            if (!forceRefresh && _cachedSnap != null && (DateTime.UtcNow - _cachedSnapUtc).TotalSeconds < 15)
                return _cachedSnap;
        }

        var snap = new PowerSnapshot();
        try
        {
            if (GetSystemPowerStatus(out var st))
            {
                snap.IsOnAcPower = st.ACLineStatus != 0;
                snap.HasBattery = (st.BatteryFlag & 128) == 0 && st.BatteryFlag != 255;
                snap.BatteryPercent = st.BatteryLifePercent <= 100 ? st.BatteryLifePercent : -1;
            }
        }
        catch { }

        try
        {
            snap.ActiveScheme = GetActiveSchemeGuid();
            snap.ActiveSchemeName = GetSchemeFriendlyName(snap.ActiveScheme);
            snap.CpMinCoresAc = ReadAcValue(snap.ActiveScheme, Rules.SubProcessorGuid, Rules.CpMinCoresGuid);
            snap.CpMinCoresDc = ReadDcValue(snap.ActiveScheme, Rules.SubProcessorGuid, Rules.CpMinCoresGuid);
            snap.PerfBoostModeAc = ReadAcValue(snap.ActiveScheme, Rules.SubProcessorGuid, Rules.PerfBoostModeGuid);
            snap.PerfBoostModeDc = ReadDcValue(snap.ActiveScheme, Rules.SubProcessorGuid, Rules.PerfBoostModeGuid);
            snap.ProcThrottleMinAc = ReadAcValue(snap.ActiveScheme, Rules.SubProcessorGuid, Rules.ProcThrottleMinGuid);
            snap.ProcThrottleMaxAc = ReadAcValue(snap.ActiveScheme, Rules.SubProcessorGuid, Rules.ProcThrottleMaxGuid);
            snap.ProcFreqMaxAc = ReadAcValue(snap.ActiveScheme, Rules.SubProcessorGuid, Rules.ProcFreqMaxGuid);
            snap.PcieAspmAc = ReadAcValue(snap.ActiveScheme, Rules.SubPciExpressGuid, Rules.PcieAspmGuid);
            snap.UsbSuspendAc = ReadAcValue(snap.ActiveScheme, Rules.SubUsbGuid, Rules.UsbSuspendGuid);
        }
        catch { }

        lock (_cacheLock)
        {
            _cachedSnap = snap;
            _cachedSnapUtc = DateTime.UtcNow;
        }
        return snap;
    }

    // Elevated broker operation: ensure Ignite Maximo scheme exists (checking ownership to prevent fixed-GUID collision),
    // activate it, and optionally apply full Gamer Extreme Performance unlocks on AC (preserving DC/Battery policy!)
    public static bool ApplyIgnitePlanElevated(Guid expectedCurrent, bool applyFullGamerBoost)
    {
        Guid active = GetActiveSchemeGuid();
        if (active != expectedCurrent) return false;

        Guid igniteGuid = new Guid(Rules.Plan);
        if (SchemeExists(igniteGuid))
        {
            // Verify ownership to avoid clobbering an unrelated scheme with same GUID
            if (!IsIgniteOwnedPlan(igniteGuid)) return false;
        }
        else
        {
            // Prefer duplicating Ultimate Performance or High Performance if available, otherwise current scheme
            Guid source = SchemeExists(Rules.UltimatePerformanceGuid) ? Rules.UltimatePerformanceGuid
                        : SchemeExists(Rules.HighPerformanceGuid) ? Rules.HighPerformanceGuid
                        : active;

            IntPtr dstPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(Guid)));
            try
            {
                Marshal.StructureToPtr(igniteGuid, dstPtr, false);
                uint dupRc = PowerDuplicateScheme(IntPtr.Zero, ref source, ref dstPtr);
                if (dupRc != 0)
                {
                    // Fallback via powercfg /duplicatescheme with exact GUID
                    Engine.Cmd("powercfg.exe", $"/duplicatescheme {source:D} {igniteGuid:D}");
                }
                var nameBytes = Encoding.Unicode.GetBytes("Ignite Pro Máximo (Modo Gamer)\0");
                PowerWriteFriendlyName(IntPtr.Zero, ref igniteGuid, IntPtr.Zero, IntPtr.Zero, nameBytes, (uint)nameBytes.Length);
            }
            finally
            {
                Marshal.FreeHGlobal(dstPtr);
            }
        }

        if (applyFullGamerBoost)
        {
            // 1. Unpark 100% CPU cores (AC only — never alters DC/battery policy silently)
            WriteAcRaw(igniteGuid, Rules.SubProcessorGuid, Rules.CpMinCoresGuid, 100);
            WriteAcRaw(igniteGuid, Rules.SubProcessorGuid, Rules.CpMinCores1Guid, 100); // Hybrid P/E class 1 if present
            WriteAcRaw(igniteGuid, Rules.SubProcessorGuid, Rules.CpMaxCoresGuid, 100);

            // 2. Unlock CPU frequency & Aggressive Turbo Boost while keeping PROCTHROTTLEMIN at 5%
            // (prevents VRM thermal throttling on A320/B450/Ryzen & preserves Precision Boost 2 single-core headroom!)
            WriteAcRaw(igniteGuid, Rules.SubProcessorGuid, Rules.PerfBoostModeGuid, 2); // 2 = Aggressive
            WriteAcRaw(igniteGuid, Rules.SubProcessorGuid, Rules.ProcThrottleMinGuid, 5);
            WriteAcRaw(igniteGuid, Rules.SubProcessorGuid, Rules.ProcThrottleMaxGuid, 100);
            WriteAcRaw(igniteGuid, Rules.SubProcessorGuid, Rules.ProcFreqMaxGuid, 0); // 0 MHz = Unlimited

            // 3. Disable PCIe ASPM & USB Selective Suspend on AC for lowest frame-time jitter & peripheral latency
            WriteAcRaw(igniteGuid, Rules.SubPciExpressGuid, Rules.PcieAspmGuid, 0);
            WriteAcRaw(igniteGuid, Rules.SubUsbGuid, Rules.UsbSuspendGuid, 0);
        }

        uint setRc = PowerSetActiveScheme(IntPtr.Zero, ref igniteGuid);
        return setRc == 0 && GetActiveSchemeGuid() == igniteGuid;
    }

    public static bool RestorePlanElevated(Guid expectedCurrent, Guid targetPlan)
    {
        Guid active = GetActiveSchemeGuid();
        if (active != expectedCurrent) return false;
        if (!SchemeExists(targetPlan)) return false;
        return PowerSetActiveScheme(IntPtr.Zero, ref targetPlan) == 0 && GetActiveSchemeGuid() == targetPlan;
    }

    public static string BoostModeLabel(int? mode)
    {
        if (!mode.HasValue) return "Indisponível";
        switch (mode.Value)
        {
            case 0: return "Desligado (0)";
            case 1: return "Habilitado (1)";
            case 2: return "Agressivo — Boost Máximo (2)";
            case 3: return "Eficiente Habilitado (3)";
            case 4: return "Eficiente Agressivo (4)";
            case 5: return "Agressivo Garantido (5)";
            case 6: return "Eficiente Agressivo Garantido (6)";
            default: return $"Personalizado ({mode.Value})";
        }
    }
}
