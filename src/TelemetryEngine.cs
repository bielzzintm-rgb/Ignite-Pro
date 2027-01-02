using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

public class CoreMetric
{
    public string Name { get; set; }
    public double LoadPercent { get; set; }
    public bool? IsParked { get; set; }
    public double FrequencyMhz { get; set; }
}

public class DiskCleanupCategory
{
    public string Id { get; set; }
    public string Name { get; set; }
    public string Description { get; set; }
    public string RootPath { get; set; }
    public long BytesEstimate { get; set; }
    public int FileCount { get; set; }
    public int SkippedReparseCount { get; set; }
    public bool SafeDefault { get; set; }
    public bool Selected { get; set; }
    public string SizeFormatted => FormatSize(BytesEstimate);

    public static string FormatSize(long bytes)
    {
        if (bytes >= 1073741824L) return (bytes / 1073741824.0).ToString("0.0") + " GB";
        if (bytes >= 1048576L) return (bytes / 1048576.0).ToString("0.0") + " MB";
        if (bytes >= 1024L) return (bytes / 1024.0).ToString("0") + " KB";
        return bytes + " B";
    }
}

public class DriveSummary
{
    public string Name { get; set; }
    public string Label { get; set; }
    public string DriveTypeText { get; set; }
    public string Format { get; set; }
    public double TotalGb { get; set; }
    public double FreeGb { get; set; }
    public double UsedGb => Math.Max(0, TotalGb - FreeGb);
    public double UsedPercent => TotalGb > 0 ? 100.0 * UsedGb / TotalGb : 0;
}

public class TelemetrySnapshot
{
    public DateTime CapturedAt { get; set; } = DateTime.Now;
    public string WindowsVersion { get; set; } = "Windows x64";
    public string CpuName { get; set; } = "Processador";
    public int PhysicalCores { get; set; }
    public int LogicalProcessors { get; set; }
    public bool IsHybridCpu { get; set; }
    public double CpuBaseClockMhz { get; set; }
    public double CpuLiveClockMhz { get; set; } = double.NaN;
    public double CpuUsagePercent { get; set; } = double.NaN;
    public double CpuTempCelsius { get; set; } = double.NaN; // NaN = unavailable (never fabricated!)
    public string CpuTempSource { get; set; } = "Sensor indisponível";
    public int ParkedCoreCount { get; set; }
    public int UnparkedCoreCount { get; set; }
    public List<CoreMetric> Cores { get; set; } = new List<CoreMetric>();

    public double RamUsagePercent { get; set; } = double.NaN;
    public double RamUsedGb { get; set; } = double.NaN;
    public double RamTotalGb { get; set; } = double.NaN;
    public double RamAvailableGb { get; set; } = double.NaN;
    public double RamStandbyGb { get; set; } = double.NaN;
    public double MemoryPagesPerSec { get; set; } = double.NaN;

    public string GpuName { get; set; } = "Vídeo";
    public string GpuDriverVersion { get; set; } = "";
    public double GpuUsagePercent { get; set; } = double.NaN;
    public double GpuVramUsedGb { get; set; } = double.NaN;
    public double GpuVramTotalGb { get; set; } = double.NaN;
    public double GpuTempCelsius { get; set; } = double.NaN; // Native WDDM D3DKMTQueryAdapterInfo (zero kernel driver!)
    public int GpuFanRpm { get; set; } = -1;
    public double GpuPowerWatts { get; set; } = double.NaN;
    public List<DriveSummary> Drives { get; set; } = new List<DriveSummary>();

    public double NetDownloadMbps { get; set; } = double.NaN;
    public double NetUploadMbps { get; set; } = double.NaN;
    public string ActiveAdapterName { get; set; } = "";
    public string ActiveDnsServers { get; set; } = "";
    public double PingMs { get; set; } = double.NaN;
    public double JitterMs { get; set; } = double.NaN;
    public double PacketLossPercent { get; set; } = double.NaN;
    public string PingTarget { get; set; } = "1.1.1.1";

    public double DiskActivityPercent { get; set; } = double.NaN;
    public double DiskReadMBs { get; set; } = double.NaN;
    public double DiskWriteMBs { get; set; } = double.NaN;
    public string SystemDriveSummary { get; set; } = "SSD (C:)";
    public double SystemDriveUsedGb { get; set; }
    public double SystemDriveTotalGb { get; set; }
    public double SystemDriveFreeGb { get; set; }
    public string DiskHealthStatus { get; set; } = "Saudável";
    public double DiskTempCelsius { get; set; } = double.NaN;

    public PowerSnapshot Power { get; set; } = new PowerSnapshot();
    public int TotalProcessCount { get; set; }
    public double SelfPrivateMemoryMB { get; set; }
    public bool IsBoostActive => !double.IsNaN(CpuLiveClockMhz) && CpuBaseClockMhz > 0 && CpuLiveClockMhz > CpuBaseClockMhz * 1.015;
}

[Flags]
public enum TelemetryReadMask
{
    None = 0,
    Cpu = 1,
    Ram = 2,
    Gpu = 4,
    Net = 8,
    Disk = 16,
    Power = 32,
    Drives = 64,
    PerCore = 128,
    Ping = 256,
    All = Cpu | Ram | Gpu | Net | Disk | Power | Drives | Ping
}

public static class TelemetryEngine
{
    private static bool _staticInitDone;
    private static string _winCaption = "Windows 10/11 x64";
    private static string _cpuName = "Processador";
    private static int _physCores = Environment.ProcessorCount;
    private static int _logProcs = Environment.ProcessorCount;
    private static double _baseClockMhz = 0;
    private static bool _isHybrid = false;
    private static string _gpuName = "GPU";
    private static string _gpuDriver = "";
    private static double _dxgiVramTotalGb = double.NaN;
    private static long _gpuAdapterLuid = 0;

    // Native WDDM 2.4+ D3DKMT API (gdi32.dll — zero kernel driver, zero admin! Exact source Windows Task Manager uses for GPU Temp!)
    private const uint KMTQAITYPE_ADAPTERPERFDATA = 62;

    [StructLayout(LayoutKind.Sequential)]
    private struct LUID { public uint LowPart; public int HighPart; }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3DKMT_OPENADAPTERFROMLUID { public LUID AdapterLuid; public uint hAdapter; }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3DKMT_CLOSEADAPTER { public uint hAdapter; }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3DKMT_QUERYADAPTERINFO
    {
        public uint hAdapter;
        public uint Type;
        public IntPtr pPrivateDriverData;
        public uint PrivateDriverDataSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3DKMT_ADAPTER_PERFDATA
    {
        public uint PhysicalAdapterIndex;
        public ulong MemoryFrequency;
        public ulong MaxMemoryFrequency;
        public ulong MaxMemoryFrequencyOC;
        public ulong MemoryBandwidth;
        public ulong PCIEBandwidth;
        public uint FanRPM;
        public uint Power;       // tenths of a Watt
        public uint Temperature; // deci-Celsius (e.g., 600 = 60.0 °C)
        public byte PowerStateOverride;
    }

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern int D3DKMTOpenAdapterFromLuid(ref D3DKMT_OPENADAPTERFROMLUID pData);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern int D3DKMTCloseAdapter(ref D3DKMT_CLOSEADAPTER pData);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern int D3DKMTQueryAdapterInfo(ref D3DKMT_QUERYADAPTERINFO pData);

    [StructLayout(LayoutKind.Sequential)]
    private struct PERFORMANCE_INFORMATION
    {
        public uint cb;
        public UIntPtr CommitTotal;
        public UIntPtr CommitLimit;
        public UIntPtr CommitPeak;
        public UIntPtr PhysicalTotal;
        public UIntPtr PhysicalAvailable;
        public UIntPtr SystemCache;
        public UIntPtr KernelTotal;
        public UIntPtr KernelPaged;
        public UIntPtr KernelNonpaged;
        public UIntPtr PageSize;
        public uint HandleCount;
        public uint ProcessCount;
        public uint ThreadCount;
    }

    [DllImport("psapi.dll", SetLastError = true)]
    private static extern bool GetPerformanceInfo(out PERFORMANCE_INFORMATION pPerformanceInformation, uint cb);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageName(IntPtr hProcess, int dwFlags, System.Text.StringBuilder lpExeName, ref int lpdwSize);

    private static readonly object _wddmLock = new object();
    private static uint _cachedWddmAdapter;
    private static long _cachedWddmLuid;
    private static IntPtr _cachedWddmPerfBuf = IntPtr.Zero;
    private static int _cachedWddmPerfBufSize;

    private static int ReadFastProcessCount()
    {
        try
        {
            var pi = new PERFORMANCE_INFORMATION { cb = (uint)Marshal.SizeOf(typeof(PERFORMANCE_INFORMATION)) };
            if (GetPerformanceInfo(out pi, pi.cb))
                return (int)pi.ProcessCount;
        }
        catch { }
        return 0;
    }

    private static void ReadWddmGpuSensors(long adapterLuid, out double tempC, out int fanRpm, out double powerW)
    {
        tempC = double.NaN;
        fanRpm = -1;
        powerW = double.NaN;
        if (adapterLuid == 0) return;

        lock (_wddmLock)
        {
            if (_cachedWddmAdapter == 0 || _cachedWddmLuid != adapterLuid)
            {
                CloseCachedWddmAdapterUnlocked();
                var open = new D3DKMT_OPENADAPTERFROMLUID
                {
                    AdapterLuid = new LUID
                    {
                        LowPart = (uint)(adapterLuid & 0xFFFFFFFFL),
                        HighPart = (int)(adapterLuid >> 32)
                    }
                };
                if (D3DKMTOpenAdapterFromLuid(ref open) != 0 || open.hAdapter == 0) return;
                _cachedWddmAdapter = open.hAdapter;
                _cachedWddmLuid = adapterLuid;
            }

            int sz = Marshal.SizeOf(typeof(D3DKMT_ADAPTER_PERFDATA));
            if (_cachedWddmPerfBuf == IntPtr.Zero || _cachedWddmPerfBufSize != sz)
            {
                if (_cachedWddmPerfBuf != IntPtr.Zero) Marshal.FreeHGlobal(_cachedWddmPerfBuf);
                _cachedWddmPerfBuf = Marshal.AllocHGlobal(sz);
                _cachedWddmPerfBufSize = sz;
            }

            // Zero buffer via Int64 strides (fast)
            for (int off = 0; off < sz; off += 4)
            {
                if (off + 4 <= sz) Marshal.WriteInt32(_cachedWddmPerfBuf, off, 0);
                else Marshal.WriteByte(_cachedWddmPerfBuf, off, 0);
            }

            var q = new D3DKMT_QUERYADAPTERINFO
            {
                hAdapter = _cachedWddmAdapter,
                Type = KMTQAITYPE_ADAPTERPERFDATA,
                pPrivateDriverData = _cachedWddmPerfBuf,
                PrivateDriverDataSize = (uint)sz
            };
            int rc = D3DKMTQueryAdapterInfo(ref q);
            if (rc == 0)
            {
                var perf = Marshal.PtrToStructure<D3DKMT_ADAPTER_PERFDATA>(_cachedWddmPerfBuf);
                if (perf.Temperature >= 100 && perf.Temperature <= 1250)
                    tempC = perf.Temperature / 10.0;
                if (perf.FanRPM > 0 && perf.FanRPM < 15000)
                    fanRpm = (int)perf.FanRPM;
                if (perf.Power > 0 && perf.Power < 10000)
                    powerW = perf.Power / 10.0;
            }
            else
            {
                // Device reset / driver reload: close and re-open cleanly next tick
                CloseCachedWddmAdapterUnlocked();
            }
        }
    }

    private static void CloseCachedWddmAdapterUnlocked()
    {
        if (_cachedWddmAdapter != 0)
        {
            try
            {
                var close = new D3DKMT_CLOSEADAPTER { hAdapter = _cachedWddmAdapter };
                D3DKMTCloseAdapter(ref close);
            }
            catch { }
            _cachedWddmAdapter = 0;
            _cachedWddmLuid = 0;
        }
    }

    private static List<PerformanceCounter> _cachedGpuVramCounters;
    private static bool _gpuVramCountersInit;
    private static readonly Dictionary<string, PerformanceCounter> _gpu3dCounterMap = new Dictionary<string, PerformanceCounter>(StringComparer.OrdinalIgnoreCase);
    private static DateTime _lastGpuCountersRefreshUtc = DateTime.MinValue;
    private static DateTime _lastGpuSampleUtc = DateTime.MinValue;
    private static double _cachedGpuUsagePct = double.NaN;
    private static DateTime _lastAcpiTempUtc = DateTime.MinValue;
    private static bool? _acpiTempSupported; // Probed once; never retries WMI forever on desktops without ACPI thermal zones!
    private static double _cachedCpuTempC = double.NaN;
    private static string _cachedCpuTempSource = "Sensor indisponível";
    private static List<DriveSummary> _cachedDrives = new List<DriveSummary>();
    private static DateTime _lastDrivesScanUtc = DateTime.MinValue;
    private static double _cachedSysDriveTotalGb, _cachedSysDriveFreeGb, _cachedSysDriveUsedGb;
    private static string _cachedSysDriveSummary = "SSD (C:)";
    private static int _pingInFlight;
    private static Ping _reusablePing;

    // Native Win32 GetSystemTimes (zero overhead, 100% accurate CPU% on AMD Ryzen Zen/Zen+ where % Processor Utility gets stuck!)
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out ulong idleTime, out ulong kernelTime, out ulong userTime);

    private static ulong _prevSysIdle, _prevSysKernel, _prevSysUser;
    private static bool _hasPrevSysTimes;
    private static double _lastRealCpuPct = double.NaN;

    private static double ReadAccurateSystemCpuPercent()
    {
        try
        {
            if (GetSystemTimes(out ulong idle, out ulong kernel, out ulong user))
            {
                if (_hasPrevSysTimes)
                {
                    ulong dIdle = idle >= _prevSysIdle ? idle - _prevSysIdle : 0;
                    ulong dKernel = kernel >= _prevSysKernel ? kernel - _prevSysKernel : 0;
                    ulong dUser = user >= _prevSysUser ? user - _prevSysUser : 0;
                    ulong total = dKernel + dUser;
                    if (total > 50000) // >= 5ms elapsed
                    {
                        double busy = total >= dIdle ? (double)(total - dIdle) : 0.0;
                        _lastRealCpuPct = Math.Max(0.0, Math.Min(100.0, 100.0 * busy / total));
                        _prevSysIdle = idle;
                        _prevSysKernel = kernel;
                        _prevSysUser = user;
                    }
                }
                else
                {
                    _prevSysIdle = idle;
                    _prevSysKernel = kernel;
                    _prevSysUser = user;
                    _hasPrevSysTimes = true;
                }
            }
        }
        catch { }
        return _lastRealCpuPct;
    }

    private static string FormatAdapterLuidToken(long luid)
    {
        if (luid == 0) return "";
        uint lo = (uint)(luid & 0xFFFFFFFFL);
        uint hi = (uint)((ulong)luid >> 32);
        return $"luid_0x{hi:X8}_0x{lo:X8}";
    }

    private static double ReadFastGpu3dUtilizationPercent()
    {
        try
        {
            var now = DateTime.UtcNow;
            // Incremental diff every 30s (only adds new GPU PIDs and disposes gone PIDs — eliminates 12s PDH rebuild spikes!)
            if (_gpu3dCounterMap.Count == 0 || (now - _lastGpuCountersRefreshUtc).TotalSeconds >= 30)
            {
                _lastGpuCountersRefreshUtc = now;
                string luidTok = FormatAdapterLuidToken(_gpuAdapterLuid);
                var cat = new PerformanceCounterCategory("GPU Engine");
                var names = cat.GetInstanceNames();
                var alive = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var inst in names)
                {
                    if (inst.IndexOf("engtype_3D", StringComparison.OrdinalIgnoreCase) < 0 &&
                        inst.IndexOf("engtype_Compute", StringComparison.OrdinalIgnoreCase) < 0 &&
                        inst.IndexOf("engtype_VideoDecode", StringComparison.OrdinalIgnoreCase) < 0)
                        continue;
                    if (!string.IsNullOrEmpty(luidTok) && inst.IndexOf(luidTok, StringComparison.OrdinalIgnoreCase) < 0)
                        continue;
                    alive.Add(inst);
                    if (!_gpu3dCounterMap.ContainsKey(inst))
                    {
                        try
                        {
                            var c = new PerformanceCounter("GPU Engine", "Utilization Percentage", inst, true);
                            c.NextValue();
                            _gpu3dCounterMap[inst] = c;
                        }
                        catch { }
                    }
                }

                var dead = _gpu3dCounterMap.Keys.Where(k => !alive.Contains(k)).ToList();
                foreach (var dk in dead)
                {
                    try { _gpu3dCounterMap[dk].Dispose(); } catch { }
                    _gpu3dCounterMap.Remove(dk);
                }

                if (!double.IsNaN(_cachedGpuUsagePct)) return _cachedGpuUsagePct;
            }

            if ((now - _lastGpuSampleUtc).TotalMilliseconds < 800 && !double.IsNaN(_cachedGpuUsagePct))
                return _cachedGpuUsagePct;

            _lastGpuSampleUtc = now;
            if (_gpu3dCounterMap.Count > 0)
            {
                double sum3d = 0, sumCompute = 0, sumVideo = 0;
                List<string> staleKeys = null;
                foreach (var kv in _gpu3dCounterMap)
                {
                    try
                    {
                        float v = kv.Value.NextValue();
                        if (v <= 0) continue;
                        string n = kv.Key;
                        if (n.IndexOf("engtype_3D", StringComparison.OrdinalIgnoreCase) >= 0) sum3d += v;
                        else if (n.IndexOf("engtype_Compute", StringComparison.OrdinalIgnoreCase) >= 0) sumCompute += v;
                        else sumVideo += v;
                    }
                    catch
                    {
                        if (staleKeys == null) staleKeys = new List<string>();
                        staleKeys.Add(kv.Key);
                    }
                }
                if (staleKeys != null)
                {
                    foreach (var sk in staleKeys)
                    {
                        try { _gpu3dCounterMap[sk].Dispose(); } catch { }
                        _gpu3dCounterMap.Remove(sk);
                    }
                }
                _cachedGpuUsagePct = Math.Max(0.0, Math.Min(100.0, Math.Max(sum3d, Math.Max(sumCompute, sumVideo))));
            }
        }
        catch { }
        return _cachedGpuUsagePct;
    }

    private static readonly HashSet<string> KnownGameExeNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "VALORANT-Win64-Shipping", "VALORANT", "cs2", "FortniteClient-Win64-Shipping",
        "r5apex", "RainbowSix", "Overwatch", "cod", "League of Legends", "GTA5", "Cyberpunk2077", "ForzaHorizon5"
    };

    /// <summary>
    /// Ultra-lightweight O(1) check (<0.05ms, zero Process.GetProcesses() snapshot, zero WMI!)
    /// inspects only the foreground window's executable name against competitive games & saved profiles.
    /// </summary>
    public static bool IsActiveGameRunning(out string detectedGameName)
    {
        detectedGameName = "";
        try
        {
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero) return false;
            GetWindowThreadProcessId(fg, out uint pid);
            if (pid == 0 || pid == 4) return false;
            string name = QueryProcessShortNameFast(pid);
            if (string.IsNullOrEmpty(name)) return false;
            if (KnownGameExeNames.Contains(name))
            {
                detectedGameName = name;
                return true;
            }
            foreach (var gp in GameProfileManager.LoadAllProfiles())
            {
                if (!string.IsNullOrWhiteSpace(gp.ExePath) &&
                    string.Equals(Path.GetFileNameWithoutExtension(gp.ExePath), name, StringComparison.OrdinalIgnoreCase))
                {
                    detectedGameName = name;
                    return true;
                }
            }
        }
        catch { }
        return false;
    }

    public static string QueryProcessShortNameFast(uint pid)
    {
        const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        IntPtr h = IntPtr.Zero;
        try
        {
            h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return "";
            var sb = new System.Text.StringBuilder(260);
            int len = sb.Capacity;
            if (QueryFullProcessImageName(h, 0, sb, ref len) && len > 0)
                return Path.GetFileNameWithoutExtension(sb.ToString());
        }
        catch { }
        finally { if (h != IntPtr.Zero) CloseHandle(h); }
        return "";
    }

    public static void Shutdown()
    {
        try
        {
            lock (_wddmLock)
            {
                CloseCachedWddmAdapterUnlocked();
                if (_cachedWddmPerfBuf != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(_cachedWddmPerfBuf);
                    _cachedWddmPerfBuf = IntPtr.Zero;
                }
            }
            foreach (var kv in _gpu3dCounterMap) { try { kv.Value.Dispose(); } catch { } }
            _gpu3dCounterMap.Clear();
            if (_cachedGpuVramCounters != null)
            {
                foreach (var c in _cachedGpuVramCounters) { try { c.Dispose(); } catch { } }
                _cachedGpuVramCounters.Clear();
            }
            try { _cpuPerfCounter?.Dispose(); } catch { }
            try { _standbyNormalCounter?.Dispose(); } catch { }
            try { _standbyCoreCounter?.Dispose(); } catch { }
            try { _pagesPerSecCounter?.Dispose(); } catch { }
            try { _diskTimeCounter?.Dispose(); } catch { }
            try { _diskReadCounter?.Dispose(); } catch { }
            try { _diskWriteCounter?.Dispose(); } catch { }
            try { _reusablePing?.Dispose(); } catch { }
        }
        catch { }
    }

    private static double ReadSystemWideGpuDedicatedVramGb()
    {
        try
        {
            if (!_gpuVramCountersInit)
            {
                _gpuVramCountersInit = true;
                _cachedGpuVramCounters = new List<PerformanceCounter>();
                string luidTok = FormatAdapterLuidToken(_gpuAdapterLuid);
                var cat = new PerformanceCounterCategory("GPU Adapter Memory");
                var allInst = cat.GetInstanceNames();
                var matched = !string.IsNullOrEmpty(luidTok)
                    ? allInst.Where(n => n.IndexOf(luidTok, StringComparison.OrdinalIgnoreCase) >= 0).ToArray()
                    : allInst;
                if (matched.Length == 0) matched = allInst;
                foreach (var inst in matched)
                {
                    try
                    {
                        var c = new PerformanceCounter("GPU Adapter Memory", "Dedicated Usage", inst, true);
                        c.NextValue();
                        _cachedGpuVramCounters.Add(c);
                    }
                    catch { }
                }
            }
            if (_cachedGpuVramCounters == null || _cachedGpuVramCounters.Count == 0) return double.NaN;
            double maxGb = double.NaN;
            foreach (var c in _cachedGpuVramCounters)
            {
                try
                {
                    double gb = c.NextValue() / 1073741824.0;
                    if (double.IsNaN(maxGb) || gb > maxGb) maxGb = gb;
                }
                catch { }
            }
            return maxGb;
        }
        catch { return double.NaN; }
    }

    private static PerformanceCounter _cpuPerfCounter;
    private static PerformanceCounter _standbyNormalCounter;
    private static PerformanceCounter _standbyCoreCounter;
    private static PerformanceCounter _pagesPerSecCounter;
    private static PerformanceCounter _diskTimeCounter;
    private static PerformanceCounter _diskReadCounter;
    private static PerformanceCounter _diskWriteCounter;
    private static bool _countersInit;

    private static long _prevNetRecv, _prevNetSent;
    private static DateTime _prevNetTime = DateTime.MinValue;
    private static readonly Queue<double> _pingHistory = new Queue<double>();
    private static int _pingTotalSent, _pingLost;
    public static string PingTargetHost { get; set; } = "1.1.1.1";
    private static DateTime _lastPingUtc = DateTime.MinValue;
    private static double _lastPingMs = double.NaN, _lastJitterMs = double.NaN;

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    // Driver-free DXGI COM Interop for true >4GB VRAM total & live VRAM usage!
    [DllImport("dxgi.dll", PreserveSig = true)]
    private static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr ppFactory);

    [ComImport, Guid("770aae78-f26f-4dba-a829-253c83d1b387"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDXGIFactory1
    {
        int SetPrivateData(); int SetPrivateDataInterface(); int GetPrivateData(); int GetParent();
        int EnumAdapters(); int MakeWindowAssociation(); int GetWindowAssociation(); int CreateSwapChain(); int CreateSoftwareAdapter();
        [PreserveSig] int EnumAdapters1(uint adapter, out IntPtr ppAdapter);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DXGI_ADAPTER_DESC1
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Description;
        public uint VendorId;
        public uint DeviceId;
        public uint SubSysId;
        public uint Revision;
        public UIntPtr DedicatedVideoMemory;
        public UIntPtr DedicatedSystemMemory;
        public UIntPtr SharedSystemMemory;
        public long AdapterLuid;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DXGI_QUERY_VIDEO_MEMORY_INFO
    {
        public ulong Budget;
        public ulong CurrentUsage;
        public ulong AvailableForReservation;
        public ulong CurrentReservation;
    }

    [ComImport, Guid("29038f61-3839-4626-91fd-086879011a05"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDXGIAdapter1
    {
        int SetPrivateData(); int SetPrivateDataInterface(); int GetPrivateData(); int GetParent();
        int EnumOutputs(); int GetDesc(); int CheckInterfaceSupport();
        [PreserveSig] int GetDesc1(out DXGI_ADAPTER_DESC1 pDesc);
    }

    [ComImport, Guid("645967A4-1392-4310-A798-8053CE3E93FD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDXGIAdapter3
    {
        int SetPrivateData(); int SetPrivateDataInterface(); int GetPrivateData(); int GetParent();
        int EnumOutputs(); int GetDesc(); int CheckInterfaceSupport();
        int GetDesc1(); int GetDesc2(); int RegisterHardwareContentProtectionTeardownStatusEvent();
        int UnregisterHardwareContentProtectionTeardownStatus();
        [PreserveSig] int QueryVideoMemoryInfo(uint nodeIndex, uint memorySegmentGroup, out DXGI_QUERY_VIDEO_MEMORY_INFO pVideoMemoryInfo);
    }

    private static void EnsureStaticHardwareInfo()
    {
        if (_staticInitDone) return;
        _staticInitDone = true;

        try
        {
            using (var s = new ManagementObjectSearcher("SELECT Caption, BuildNumber FROM Win32_OperatingSystem"))
            using (var col = s.Get())
            foreach (ManagementObject o in col)
            {
                using (o)
                {
                    _winCaption = $"{o["Caption"]} (Build {o["BuildNumber"]})".Trim();
                    break;
                }
            }
        }
        catch { }

        try
        {
            using (var s = new ManagementObjectSearcher("SELECT Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed FROM Win32_Processor"))
            using (var col = s.Get())
            foreach (ManagementObject o in col)
            {
                using (o)
                {
                    _cpuName = (o["Name"]?.ToString() ?? "Processador").Trim();
                    _physCores = Convert.ToInt32(o["NumberOfCores"]);
                    _logProcs = Convert.ToInt32(o["NumberOfLogicalProcessors"]);
                    _baseClockMhz = Convert.ToDouble(o["MaxClockSpeed"]);
                    break;
                }
            }
        }
        catch { }

        // Detect Intel/ARM hybrid efficiency classes safely via registry/CPU model heuristic fallback
        try
        {
            if (_logProcs > _physCores && _logProcs != _physCores * 2) _isHybrid = true;
        }
        catch { }

        try
        {
            using (var s = new ManagementObjectSearcher("SELECT Name, DriverVersion FROM Win32_VideoController"))
            using (var col = s.Get())
            foreach (ManagementObject o in col)
            {
                using (o)
                {
                    string n = o["Name"]?.ToString() ?? "";
                    if (!n.Contains("Basic Display") && !string.IsNullOrEmpty(n))
                    {
                        _gpuName = n.Trim();
                        _gpuDriver = o["DriverVersion"]?.ToString() ?? "";
                        break;
                    }
                }
            }
        }
        catch { }

        ReadDxgiVram(out _dxgiVramTotalGb, out _);
    }

    private static void EnsureCounters()
    {
        if (_countersInit) return;
        _countersInit = true;
        // Prime GetSystemTimes immediately so we never even need heavy % Processor Utility counter!
        ReadAccurateSystemCpuPercent();
        try { _cpuPerfCounter = new PerformanceCounter("Processor Information", "% Processor Performance", "_Total"); _cpuPerfCounter.NextValue(); } catch { }
        try { _standbyNormalCounter = new PerformanceCounter("Memory", "Standby Cache Normal Priority Bytes"); _standbyNormalCounter.NextValue(); } catch { }
        try { _standbyCoreCounter = new PerformanceCounter("Memory", "Standby Cache Core Bytes"); _standbyCoreCounter.NextValue(); } catch { }
        try { _pagesPerSecCounter = new PerformanceCounter("Memory", "Pages/sec"); _pagesPerSecCounter.NextValue(); } catch { }
        try { _diskTimeCounter = new PerformanceCounter("PhysicalDisk", "% Disk Time", "_Total"); _diskTimeCounter.NextValue(); } catch { }
        try { _diskReadCounter = new PerformanceCounter("PhysicalDisk", "Disk Read Bytes/sec", "_Total"); _diskReadCounter.NextValue(); } catch { }
        try { _diskWriteCounter = new PerformanceCounter("PhysicalDisk", "Disk Write Bytes/sec", "_Total"); _diskWriteCounter.NextValue(); } catch { }
    }

    private static void ReadDxgiVram(out double totalGb, out double usedGb)
    {
        totalGb = _dxgiVramTotalGb;
        usedGb = double.NaN;
        IntPtr factoryPtr = IntPtr.Zero;
        IDXGIFactory1 factory = null;
        try
        {
            Guid iid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
            if (CreateDXGIFactory1(ref iid, out factoryPtr) != 0 || factoryPtr == IntPtr.Zero) return;
            factory = (IDXGIFactory1)Marshal.GetObjectForIUnknown(factoryPtr);
            uint idx = 0;
            ulong bestMem = 0;
            while (factory.EnumAdapters1(idx, out IntPtr adapterPtr) == 0 && adapterPtr != IntPtr.Zero)
            {
                IDXGIAdapter1 a1 = null;
                try
                {
                    a1 = (IDXGIAdapter1)Marshal.GetObjectForIUnknown(adapterPtr);
                    if (a1.GetDesc1(out var desc) == 0 && (desc.Flags & 2) == 0) // skip software adapter
                    {
                        ulong mem = desc.DedicatedVideoMemory.ToUInt64();
                        if (mem > bestMem)
                        {
                            bestMem = mem;
                            totalGb = mem / 1073741824.0;
                            _gpuAdapterLuid = desc.AdapterLuid;
                            if (!string.IsNullOrWhiteSpace(desc.Description)) _gpuName = desc.Description.Trim();
                            try
                            {
                                var a3 = a1 as IDXGIAdapter3;
                                if (a3 != null && a3.QueryVideoMemoryInfo(0, 0, out var vmi) == 0)
                                    usedGb = vmi.CurrentUsage / 1073741824.0;
                            }
                            catch { }
                        }
                    }
                }
                finally
                {
                    if (a1 != null) { try { Marshal.FinalReleaseComObject(a1); } catch { } }
                    Marshal.Release(adapterPtr);
                }
                idx++;
            }
        }
        catch { }
        finally
        {
            if (factory != null) { try { Marshal.FinalReleaseComObject(factory); } catch { } }
            if (factoryPtr != IntPtr.Zero) Marshal.Release(factoryPtr);
        }
    }

    public static double ReadStandbyMbLightweight()
    {
        EnsureCounters();
        try
        {
            double sb = 0;
            if (_standbyNormalCounter != null) sb += _standbyNormalCounter.NextValue();
            if (_standbyCoreCounter != null) sb += _standbyCoreCounter.NextValue();
            return sb / 1048576.0;
        }
        catch { return 0; }
    }

    public static TelemetrySnapshot Read(bool includePerCore = false, bool includePing = true, TelemetryReadMask mask = TelemetryReadMask.All)
    {
        EnsureStaticHardwareInfo();
        EnsureCounters();
        if (includePerCore) mask |= TelemetryReadMask.PerCore;
        if (!includePing) mask &= ~TelemetryReadMask.Ping;

        var snap = new TelemetrySnapshot
        {
            CapturedAt = DateTime.Now,
            WindowsVersion = _winCaption,
            CpuName = _cpuName,
            PhysicalCores = _physCores,
            LogicalProcessors = _logProcs,
            IsHybridCpu = _isHybrid,
            CpuBaseClockMhz = _baseClockMhz,
            GpuName = _gpuName,
            GpuDriverVersion = _gpuDriver,
            GpuVramTotalGb = _dxgiVramTotalGb,
            PingTarget = PingTargetHost,
            Power = (mask & TelemetryReadMask.Power) != 0 ? PowerEngine.ReadSnapshot() : PowerEngine.ReadSnapshot(false),
            TotalProcessCount = (mask & TelemetryReadMask.Power) != 0 ? ReadFastProcessCount() : 0
        };

        if ((mask & TelemetryReadMask.Power) != 0)
        {
            try
            {
                using (var self = Process.GetCurrentProcess())
                    snap.SelfPrivateMemoryMB = self.PrivateMemorySize64 / 1048576.0;
            }
            catch { }
        }

        // 1. CPU Usage (Native Win32 GetSystemTimes — exact on Ryzen & Intel!) & Real Dynamic Boost Clock
        if ((mask & TelemetryReadMask.Cpu) != 0)
        {
            try
            {
                double sysCpu = ReadAccurateSystemCpuPercent();
                if (!double.IsNaN(sysCpu))
                    snap.CpuUsagePercent = sysCpu;

                if (_cpuPerfCounter != null && _baseClockMhz > 0)
                {
                    float perfPct = _cpuPerfCounter.NextValue();
                    if (perfPct > 5) snap.CpuLiveClockMhz = _baseClockMhz * (perfPct / 100.0);
                }
            }
            catch { }
        }

        // Per-core load & parking status via WMI ProcessorInformation ONLY when EnergyCpu page is visible
        if ((mask & TelemetryReadMask.PerCore) != 0)
        {
            try
            {
                int parked = 0, unparked = 0;
                using (var s = new ManagementObjectSearcher("SELECT Name, PercentProcessorTime, ParkingStatus, ProcessorFrequency, PercentProcessorPerformance FROM Win32_PerfFormattedData_Counters_ProcessorInformation"))
                using (var col = s.Get())
                foreach (ManagementObject o in col)
                {
                    using (o)
                    {
                        string name = o["Name"]?.ToString() ?? "";
                        if (name == "_Total")
                        {
                            if (double.IsNaN(snap.CpuUsagePercent)) snap.CpuUsagePercent = Convert.ToDouble(o["PercentProcessorTime"]);
                            continue;
                        }
                        if (name.Contains("_")) continue;
                        double load = Convert.ToDouble(o["PercentProcessorTime"]);
                        double pVal = o["ParkingStatus"] != null ? Convert.ToDouble(o["ParkingStatus"]) : double.NaN;
                        double pPerf = o["PercentProcessorPerformance"] != null ? Convert.ToDouble(o["PercentProcessorPerformance"]) : 0;
                        double freq = pPerf > 0 && _baseClockMhz > 0 ? _baseClockMhz * (pPerf / 100.0) : Convert.ToDouble(o["ProcessorFrequency"]);

                        bool? isParked = double.IsNaN(pVal) ? (bool?)null : (pVal >= 1.0);
                        if (isParked == true) parked++;
                        else if (isParked == false) unparked++;

                        snap.Cores.Add(new CoreMetric { Name = name, LoadPercent = Math.Min(100, load), IsParked = isParked, FrequencyMhz = freq });
                    }
                }
                snap.ParkedCoreCount = parked;
                snap.UnparkedCoreCount = unparked;
            }
            catch { }
        }
        else
        {
            snap.UnparkedCoreCount = _logProcs;
        }

        // Honest thermal sensor check: probe ONCE; if unsupported on this desktop motherboard, stop waking WmiPrvSE forever!
        if ((mask & TelemetryReadMask.Power) != 0 && _acpiTempSupported != false && (DateTime.UtcNow - _lastAcpiTempUtc).TotalSeconds >= 15)
        {
            _lastAcpiTempUtc = DateTime.UtcNow;
            bool found = false;
            try
            {
                using (var s = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature"))
                using (var col = s.Get())
                foreach (ManagementObject o in col)
                {
                    using (o)
                    {
                        double c = (Convert.ToDouble(o["CurrentTemperature"]) / 10.0) - 273.15;
                        if (c >= 15 && c <= 115)
                        {
                            _cachedCpuTempC = c;
                            _cachedCpuTempSource = "ACPI ThermalZone";
                            found = true;
                            break;
                        }
                    }
                }
            }
            catch { }
            if (_acpiTempSupported == null) _acpiTempSupported = found;
        }
        snap.CpuTempCelsius = _cachedCpuTempC;
        snap.CpuTempSource = _cachedCpuTempSource;

        // 2. RAM + Standby Cache + Memory Pressure
        if ((mask & TelemetryReadMask.Ram) != 0)
        {
            try
            {
                var ms = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
                if (GlobalMemoryStatusEx(ref ms))
                {
                    snap.RamTotalGb = ms.ullTotalPhys / 1073741824.0;
                    snap.RamAvailableGb = ms.ullAvailPhys / 1073741824.0;
                    snap.RamUsedGb = snap.RamTotalGb - snap.RamAvailableGb;
                    snap.RamUsagePercent = 100.0 * snap.RamUsedGb / Math.Max(0.1, snap.RamTotalGb);
                }
                double sbBytes = 0;
                if (_standbyNormalCounter != null) sbBytes += _standbyNormalCounter.NextValue();
                if (_standbyCoreCounter != null) sbBytes += _standbyCoreCounter.NextValue();
                if (sbBytes > 0) snap.RamStandbyGb = sbBytes / 1073741824.0;
                if ((mask & TelemetryReadMask.Power) != 0 && _pagesPerSecCounter != null)
                    snap.MemoryPagesPerSec = _pagesPerSecCounter.NextValue();
            }
            catch { }
        }

        // 3. GPU Utilization, System-Wide Dedicated VRAM (PDH) & Cached WDDM GPU Temp/Fan/Power (ZERO DXGI recreation per tick!)
        if ((mask & TelemetryReadMask.Gpu) != 0)
        {
            try
            {
                double sysVram = ReadSystemWideGpuDedicatedVramGb();
                if (!double.IsNaN(sysVram))
                    snap.GpuVramUsedGb = sysVram;
                else
                {
                    ReadDxgiVram(out _, out double vUsedProcess);
                    snap.GpuVramUsedGb = vUsedProcess;
                }

                ReadWddmGpuSensors(_gpuAdapterLuid, out double gTemp, out int gFan, out double gPower);
                snap.GpuTempCelsius = gTemp;
                snap.GpuFanRpm = gFan;
                snap.GpuPowerWatts = gPower;

                snap.GpuUsagePercent = ReadFastGpu3dUtilizationPercent();
            }
            catch { }
        }

        // 4. Network Throughput + Active Adapter + Non-Blocking Async Ping/Jitter
        if ((mask & TelemetryReadMask.Net) != 0)
        {
            try
            {
                long totalRecv = 0, totalSent = 0;
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    var stats = ni.GetIPv4Statistics();
                    totalRecv += stats.BytesReceived;
                    totalSent += stats.BytesSent;
                    if (string.IsNullOrEmpty(snap.ActiveAdapterName))
                    {
                        snap.ActiveAdapterName = ni.Name;
                        var dns = ni.GetIPProperties().DnsAddresses.Select(ip => ip.ToString()).Take(2).ToArray();
                        snap.ActiveDnsServers = dns.Length > 0 ? string.Join(", ", dns) : "DHCP";
                    }
                }
                var now = DateTime.UtcNow;
                if (_prevNetTime != DateTime.MinValue)
                {
                    double dt = (now - _prevNetTime).TotalSeconds;
                    if (dt > 0.2 && totalRecv >= _prevNetRecv && totalSent >= _prevNetSent)
                    {
                        snap.NetDownloadMbps = ((totalRecv - _prevNetRecv) * 8.0 / 1e6) / dt;
                        snap.NetUploadMbps = ((totalSent - _prevNetSent) * 8.0 / 1e6) / dt;
                    }
                }
                _prevNetRecv = totalRecv;
                _prevNetSent = totalSent;
                _prevNetTime = now;
            }
            catch { }
        }

        if ((mask & TelemetryReadMask.Ping) != 0 && (DateTime.UtcNow - _lastPingUtc).TotalSeconds >= 2.5)
        {
            _lastPingUtc = DateTime.UtcNow;
            TriggerAsyncPingNonBlocking();
        }
        snap.PingMs = _lastPingMs;
        snap.JitterMs = _lastJitterMs;
        if (_pingTotalSent > 0) snap.PacketLossPercent = 100.0 * _pingLost / _pingTotalSent;

        // 5. Storage Activity + Cached Single-Pass DriveInfo (refreshed every 30s — never wakes sleeping HDDs every 1s!)
        if ((mask & TelemetryReadMask.Disk) != 0)
        {
            try
            {
                if (_diskTimeCounter != null) snap.DiskActivityPercent = Math.Min(100, _diskTimeCounter.NextValue());
                if (_diskReadCounter != null) snap.DiskReadMBs = _diskReadCounter.NextValue() / 1e6;
                if (_diskWriteCounter != null) snap.DiskWriteMBs = _diskWriteCounter.NextValue() / 1e6;
            }
            catch { }
        }

        if ((mask & TelemetryReadMask.Drives) != 0)
        {
            try
            {
                if (_cachedDrives.Count == 0 || (DateTime.UtcNow - _lastDrivesScanUtc).TotalSeconds >= 30)
                {
                    _lastDrivesScanUtc = DateTime.UtcNow;
                    var fresh = new List<DriveSummary>();
                    DriveSummary sysSummary = null;
                    foreach (var drv in DriveInfo.GetDrives())
                    {
                        if (!drv.IsReady || (drv.DriveType != DriveType.Fixed && drv.DriveType != DriveType.Removable)) continue;
                        var ds = new DriveSummary
                        {
                            Name = drv.Name.TrimEnd('\\'),
                            Label = string.IsNullOrWhiteSpace(drv.VolumeLabel) ? (drv.DriveType == DriveType.Removable ? "Removível" : "Disco Local") : drv.VolumeLabel,
                            DriveTypeText = drv.DriveType == DriveType.Removable ? "USB / Removível" : "Disco Fixo",
                            Format = drv.DriveFormat,
                            TotalGb = drv.TotalSize / 1073741824.0,
                            FreeGb = drv.AvailableFreeSpace / 1073741824.0
                        };
                        fresh.Add(ds);
                        if (drv.DriveType == DriveType.Fixed && (sysSummary == null || drv.Name.StartsWith("C", StringComparison.OrdinalIgnoreCase)))
                            sysSummary = ds;
                    }
                    _cachedDrives = fresh;
                    if (sysSummary != null)
                    {
                        _cachedSysDriveTotalGb = sysSummary.TotalGb;
                        _cachedSysDriveFreeGb = sysSummary.FreeGb;
                        _cachedSysDriveUsedGb = sysSummary.UsedGb;
                        _cachedSysDriveSummary = $"Disco ({sysSummary.Name}) • {sysSummary.FreeGb:0} GB livres";
                    }
                }
                snap.Drives = _cachedDrives.ToList();
                snap.SystemDriveTotalGb = _cachedSysDriveTotalGb;
                snap.SystemDriveFreeGb = _cachedSysDriveFreeGb;
                snap.SystemDriveUsedGb = _cachedSysDriveUsedGb;
                snap.SystemDriveSummary = _cachedSysDriveSummary;
            }
            catch { }
        }

        return snap;
    }

    private static void TriggerAsyncPingNonBlocking()
    {
        if (Interlocked.CompareExchange(ref _pingInFlight, 1, 0) != 0) return;
        string host = PingTargetHost;
        Task.Run(async () =>
        {
            try
            {
                if (_reusablePing == null) _reusablePing = new Ping();
                var reply = await _reusablePing.SendPingAsync(host, 1200).ConfigureAwait(false);
                _pingTotalSent++;
                if (reply != null && reply.Status == IPStatus.Success)
                {
                    _lastPingMs = reply.RoundtripTime;
                    lock (_pingHistory)
                    {
                        _pingHistory.Enqueue(_lastPingMs);
                        if (_pingHistory.Count > 12) _pingHistory.Dequeue();
                        if (_pingHistory.Count >= 2)
                        {
                            var arr = _pingHistory.ToArray();
                            double sumDiff = 0;
                            for (int i = 1; i < arr.Length; i++) sumDiff += Math.Abs(arr[i] - arr[i - 1]);
                            _lastJitterMs = sumDiff / (arr.Length - 1);
                        }
                        else _lastJitterMs = 0;
                    }
                }
                else
                {
                    _pingLost++;
                }
            }
            catch { _pingTotalSent++; _pingLost++; }
            finally { Interlocked.Exchange(ref _pingInFlight, 0); }
        });
    }

    // Safe Disk Cleanup Scanner (D33: strictly rejects junctions, symlinks, reparse points, and personal user folders!)
    public static List<DiskCleanupCategory> ScanCleanupCategories()
    {
        var cats = new List<DiskCleanupCategory>
        {
            new DiskCleanupCategory
            {
                Id = "user_temp",
                Name = "Arquivos Temporários do Usuário",
                Description = "Cache temporário em %TEMP% (links simbólicos ignorados)",
                RootPath = Path.GetTempPath(),
                SafeDefault = true,
                Selected = true
            },
            new DiskCleanupCategory
            {
                Id = "win_temp",
                Name = "Temporários do Windows",
                Description = @"C:\Windows\Temp (itens em uso são preservados)",
                RootPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp"),
                SafeDefault = true,
                Selected = false
            },
            new DiskCleanupCategory
            {
                Id = "thumbnails",
                Name = "Cache de Miniaturas",
                Description = "Miniaturas do Explorador (recriadas automaticamente)",
                RootPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\Explorer"),
                SafeDefault = true,
                Selected = false
            },
            new DiskCleanupCategory
            {
                Id = "shader_cache",
                Name = "Cache de Shaders DirectX (Cuidado: pode causar stutter temporário em jogos!)",
                Description = "Só marque se tiver travamentos gráficos/crash. Limpar obriga Valorant/jogos AMD a recompilar shaders.",
                RootPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "D3DSCache"),
                SafeDefault = false,
                Selected = false
            }
        };

        foreach (var cat in cats)
        {
            ScanDirectorySafe(cat.RootPath, cat);
        }
        return cats;
    }

    public static bool IsSafeCleanupTarget(string rootPath, string candidatePath)
    {
        try
        {
            string fullRoot = Path.GetFullPath(rootPath).TrimEnd('\\') + "\\";
            string fullCand = Path.GetFullPath(candidatePath);
            if (!fullCand.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase)) return false;

            // Block personal user directories even if somehow reached
            string[] forbidden = {
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
                Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)
            };
            foreach (var f in forbidden)
            {
                if (!string.IsNullOrEmpty(f) && fullCand.StartsWith(Path.GetFullPath(f), StringComparison.OrdinalIgnoreCase))
                    return false;
            }

            // Reject symlinks / junctions / mount points
            var attr = File.GetAttributes(fullCand);
            if ((attr & FileAttributes.ReparsePoint) != 0) return false;
            return true;
        }
        catch { return false; }
    }

    private static void ScanDirectorySafe(string root, DiskCleanupCategory cat)
    {
        if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return;
        try
        {
            if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
            {
                cat.SkippedReparseCount++;
                return;
            }
            var stack = new Stack<string>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                string dir = stack.Pop();
                try
                {
                    foreach (var sub in Directory.GetDirectories(dir))
                    {
                        if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) != 0)
                        {
                            cat.SkippedReparseCount++;
                            continue;
                        }
                        stack.Push(sub);
                    }
                    foreach (var file in Directory.GetFiles(dir))
                    {
                        if (cat.Id == "thumbnails" && !Path.GetFileName(file).StartsWith("thumbcache_", StringComparison.OrdinalIgnoreCase))
                            continue;
                        if (!IsSafeCleanupTarget(root, file))
                        {
                            cat.SkippedReparseCount++;
                            continue;
                        }
                        try
                        {
                            var fi = new FileInfo(file);
                            cat.BytesEstimate += fi.Length;
                            cat.FileCount++;
                        }
                        catch { }
                    }
                }
                catch { }
            }
        }
        catch { }
    }

    public static (int deletedFiles, long freedBytes, int skippedFiles) CleanCategorySafe(DiskCleanupCategory cat)
    {
        int deleted = 0, skipped = 0;
        long freed = 0;
        if (string.IsNullOrEmpty(cat.RootPath) || !Directory.Exists(cat.RootPath)) return (0, 0, 0);
        if ((File.GetAttributes(cat.RootPath) & FileAttributes.ReparsePoint) != 0) return (0, 0, 1);

        var stack = new Stack<string>();
        stack.Push(cat.RootPath);
        while (stack.Count > 0)
        {
            string dir = stack.Pop();
            try
            {
                foreach (var sub in Directory.GetDirectories(dir))
                {
                    if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) != 0) { skipped++; continue; }
                    stack.Push(sub);
                }
                foreach (var file in Directory.GetFiles(dir))
                {
                    if (cat.Id == "thumbnails" && !Path.GetFileName(file).StartsWith("thumbcache_", StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (!IsSafeCleanupTarget(cat.RootPath, file)) { skipped++; continue; }
                    try
                    {
                        var fi = new FileInfo(file);
                        long sz = fi.Length;
                        File.Delete(file);
                        deleted++;
                        freed += sz;
                    }
                    catch { skipped++; }
                }
            }
            catch { skipped++; }
        }
        return (deleted, freed, skipped);
    }
}
