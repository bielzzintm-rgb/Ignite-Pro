using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

public class IslcConfig
{
    public bool EnableCustomTimer { get; set; } = true;
    public double WantedTimerMs { get; set; } = 0.50;
    public int StandbyThresholdMb { get; set; } = 1024;
    public int FreeMemoryThresholdMb { get; set; } = 4096;
    public int PollIntervalMs { get; set; } = 2000;
    public bool AutoStartWithGamerMode { get; set; } = true;
}

public class IslcStatusSnapshot
{
    public bool MonitorRunning { get; set; }
    public bool CustomTimerActive { get; set; }
    public double MinTimerMs { get; set; }
    public double MaxTimerMs { get; set; }
    public double CurrentTimerMs { get; set; }
    public double RequestedTimerMs { get; set; }
    public int PurgeCount { get; set; }
    public string LastPurgeTime { get; set; } = "Nunca";
    public double TotalStandbyFreedMb { get; set; }
    public double CurrentStandbyMb { get; set; }
    public double CurrentFreeMb { get; set; }
    public double TotalRamMb { get; set; }
}

/// <summary>
/// Native, 100% driver-free ISLC (Intelligent Standby List Cleaner) & High-Precision Timer Resolution Engine.
/// - Controls Windows timer resolution via ntdll.dll (NtQueryTimerResolution / NtSetTimerResolution), e.g., 0.50 ms.
/// - Monitors Standby Cache & Free RAM using lightweight Win32/PDH APIs (ZERO WMI!) and automatically purges
///   Standby List when configured thresholds are reached (with anti-thrash cooldown).
/// - Cleanly restores default timer resolution when stopped or when Ignite Pro exits.
/// </summary>
public static class IslcTimerEngine
{
    [DllImport("ntdll.dll", SetLastError = false)]
    private static extern uint NtQueryTimerResolution(out uint minimumResolution, out uint maximumResolution, out uint currentResolution);

    [DllImport("ntdll.dll", SetLastError = false)]
    private static extern uint NtSetTimerResolution(uint desiredResolution, bool setResolution, out uint currentResolution);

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

    private static readonly object _lock = new object();
    private static Timer _monitorTimer;
    private static bool _monitorRunning;
    private static bool _customTimerActive;
    private static uint _activeRequested100Ns;
    private static int _purgeCount;
    private static string _lastPurgeTime = "Nunca";
    private static double _totalStandbyFreedMb;
    private static DateTime _lastPurgeUtc = DateTime.MinValue;
    private static IslcConfig _config;
    private static PerformanceCounter _sbNormal;
    private static PerformanceCounter _sbCore;

    private static string ConfigPath => Path.Combine(Engine.Root, "islc.cfg");

    public static IslcConfig Config
    {
        get
        {
            lock (_lock)
            {
                if (_config == null) _config = LoadConfig();
                return _config;
            }
        }
    }

    public static uint MsTo100Ns(double ms)
    {
        double clamped = Math.Max(0.50, Math.Min(15.625, ms));
        return (uint)Math.Round(clamped * 10000.0);
    }

    public static double HundredNsToMs(uint units) => units / 10000.0;

    public static (double minMs, double maxMs, double currentMs) QueryTimerResolution()
    {
        try
        {
            if (NtQueryTimerResolution(out uint min, out uint max, out uint cur) == 0)
                return (HundredNsToMs(min), HundredNsToMs(max), HundredNsToMs(cur));
        }
        catch { }
        return (15.625, 0.50, 15.625);
    }

    public static bool ApplyTimerResolution(double wantedMs, out double actualCurrentMs)
    {
        actualCurrentMs = 15.625;
        try
        {
            uint desired = MsTo100Ns(wantedMs);
            uint rc = NtSetTimerResolution(desired, true, out uint cur);
            if (rc == 0)
            {
                lock (_lock)
                {
                    _customTimerActive = true;
                    _activeRequested100Ns = desired;
                }
                actualCurrentMs = HundredNsToMs(cur);
                return true;
            }
        }
        catch { }
        return false;
    }

    public static void ReleaseTimerResolution()
    {
        lock (_lock)
        {
            if (!_customTimerActive) return;
            try
            {
                NtSetTimerResolution(_activeRequested100Ns, false, out _);
            }
            catch { }
            _customTimerActive = false;
            _activeRequested100Ns = 0;
        }
    }

    public static double GetRecommendedHalfRamMb()
    {
        try
        {
            var ms = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
            if (GlobalMemoryStatusEx(ref ms))
                return Math.Round((ms.ullTotalPhys / 1048576.0) / 2.0);
        }
        catch { }
        return 8192;
    }

    private static (double totalMb, double freeMb, double standbyMb) ReadLightweightMemoryMb()
    {
        double totalMb = 0, freeMb = 0, standbyMb = 0;
        try
        {
            var ms = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
            if (GlobalMemoryStatusEx(ref ms))
            {
                totalMb = ms.ullTotalPhys / 1048576.0;
                freeMb = ms.ullAvailPhys / 1048576.0;
            }
            if (_sbNormal == null) { try { _sbNormal = new PerformanceCounter("Memory", "Standby Cache Normal Priority Bytes"); _sbNormal.NextValue(); } catch { } }
            if (_sbCore == null) { try { _sbCore = new PerformanceCounter("Memory", "Standby Cache Core Bytes"); _sbCore.NextValue(); } catch { } }
            double sb = 0;
            if (_sbNormal != null) sb += _sbNormal.NextValue();
            if (_sbCore != null) sb += _sbCore.NextValue();
            standbyMb = sb / 1048576.0;
        }
        catch { }
        return (totalMb, freeMb, standbyMb);
    }

    public static bool ShouldPurgeStandby(double currentStandbyMb, double currentFreeMb, int standbyThresholdMb, int freeThresholdMb)
    {
        if (standbyThresholdMb < 64) standbyThresholdMb = 64;
        if (currentStandbyMb < standbyThresholdMb) return false;
        if (freeThresholdMb <= 0) return true; // 0 = purge whenever Standby exceeds threshold
        return currentFreeMb < freeThresholdMb;
    }

    public static IslcStatusSnapshot GetStatus()
    {
        var (minMs, maxMs, curMs) = QueryTimerResolution();
        var (tot, free, sb) = ReadLightweightMemoryMb();
        lock (_lock)
        {
            return new IslcStatusSnapshot
            {
                MonitorRunning = _monitorRunning,
                CustomTimerActive = _customTimerActive,
                MinTimerMs = minMs,
                MaxTimerMs = maxMs,
                CurrentTimerMs = curMs,
                RequestedTimerMs = _customTimerActive ? HundredNsToMs(_activeRequested100Ns) : Config.WantedTimerMs,
                PurgeCount = _purgeCount,
                LastPurgeTime = _lastPurgeTime,
                TotalStandbyFreedMb = _totalStandbyFreedMb,
                CurrentStandbyMb = sb,
                CurrentFreeMb = free,
                TotalRamMb = tot
            };
        }
    }

    public static void StartMonitor(IslcConfig cfg = null)
    {
        lock (_lock)
        {
            if (cfg != null)
            {
                _config = cfg;
                SaveConfig(cfg);
            }
            var activeCfg = Config;
            if (activeCfg.EnableCustomTimer)
                ApplyTimerResolution(activeCfg.WantedTimerMs, out _);
            else
                ReleaseTimerResolution();

            _monitorTimer?.Dispose();
            int poll = Math.Max(1000, Math.Min(10000, activeCfg.PollIntervalMs));
            _monitorRunning = true;
            _monitorTimer = new Timer(OnMonitorTick, null, poll, poll);
        }
    }

    public static void StopMonitor()
    {
        lock (_lock)
        {
            _monitorRunning = false;
            _monitorTimer?.Dispose();
            _monitorTimer = null;
        }
        ReleaseTimerResolution();
    }

    private static void OnMonitorTick(object state)
    {
        IslcConfig cfg;
        lock (_lock)
        {
            if (!_monitorRunning) return;
            cfg = _config;
        }
        if (cfg == null) return;

        try
        {
            var (_, freeMb, standbyMb) = ReadLightweightMemoryMb();
            if (!ShouldPurgeStandby(standbyMb, freeMb, cfg.StandbyThresholdMb, cfg.FreeMemoryThresholdMb))
                return;

            // Cooldown of 30s prevents thrashing / purge-induced stutter
            if ((DateTime.UtcNow - _lastPurgeUtc).TotalSeconds < 30) return;
            _lastPurgeUtc = DateTime.UtcNow;

            bool purged = false;
            if (Engine.IsCurrentProcessAdmin())
            {
                purged = MemoryCleanerEngine.ExecuteElevatedClean("standby");
            }
            else
            {
                // Non-elevated safe fallback: trim idle non-game working sets without interrupting fullscreen games with UAC
                var (cnt, _) = ProcessManager.TrimIdleUserWorkingSets(new System.Collections.Generic.HashSet<int> { Process.GetCurrentProcess().Id });
                purged = cnt > 0;
            }

            if (purged)
            {
                Thread.Sleep(150);
                var (_, _, afterSb) = ReadLightweightMemoryMb();
                double freed = Math.Max(0, standbyMb - afterSb);
                lock (_lock)
                {
                    _purgeCount++;
                    _totalStandbyFreedMb += freed;
                    _lastPurgeTime = DateTime.Now.ToString("HH:mm:ss");
                }
            }
        }
        catch { }
    }

    public static IslcConfig LoadConfig()
    {
        var def = new IslcConfig
        {
            EnableCustomTimer = true,
            WantedTimerMs = 0.50,
            StandbyThresholdMb = 1024,
            FreeMemoryThresholdMb = (int)GetRecommendedHalfRamMb(),
            PollIntervalMs = 2000,
            AutoStartWithGamerMode = true
        };
        try
        {
            if (!File.Exists(ConfigPath)) return def;
            foreach (var raw in File.ReadAllLines(ConfigPath, Encoding.UTF8))
            {
                int eq = raw.IndexOf('=');
                if (eq <= 0) continue;
                string k = raw.Substring(0, eq).Trim();
                string v = raw.Substring(eq + 1).Trim();
                switch (k)
                {
                    case "EnableCustomTimer": def.EnableCustomTimer = v == "1"; break;
                    case "WantedTimerMs": if (double.TryParse(v, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double d)) def.WantedTimerMs = Math.Max(0.50, Math.Min(15.625, d)); break;
                    case "StandbyThresholdMb": if (int.TryParse(v, out int sb)) def.StandbyThresholdMb = Math.Max(64, sb); break;
                    case "FreeMemoryThresholdMb": if (int.TryParse(v, out int fr)) def.FreeMemoryThresholdMb = Math.Max(0, fr); break;
                    case "PollIntervalMs": if (int.TryParse(v, out int pl)) def.PollIntervalMs = Math.Max(1000, Math.Min(10000, pl)); break;
                    case "AutoStartWithGamerMode": def.AutoStartWithGamerMode = v == "1"; break;
                }
            }
        }
        catch { }
        return def;
    }

    public static void SaveConfig(IslcConfig cfg)
    {
        if (cfg == null) return;
        try
        {
            Directory.CreateDirectory(Engine.Root);
            var sb = new StringBuilder();
            sb.AppendLine("EnableCustomTimer=" + (cfg.EnableCustomTimer ? "1" : "0"));
            sb.AppendLine("WantedTimerMs=" + cfg.WantedTimerMs.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture));
            sb.AppendLine("StandbyThresholdMb=" + cfg.StandbyThresholdMb);
            sb.AppendLine("FreeMemoryThresholdMb=" + cfg.FreeMemoryThresholdMb);
            sb.AppendLine("PollIntervalMs=" + cfg.PollIntervalMs);
            sb.AppendLine("AutoStartWithGamerMode=" + (cfg.AutoStartWithGamerMode ? "1" : "0"));
            File.WriteAllText(ConfigPath, sb.ToString(), Encoding.UTF8);
        }
        catch { }
    }
}
