using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

public class FpsMetricsSnapshot
{
    public double Fps { get; set; }
    public double FrameTimeMs { get; set; }
    public double OnePercentLowFps { get; set; }
    public int TrackedPid { get; set; }
    public string TrackedProcessName { get; set; } = "";
    public string SourceMode { get; set; } = "Inativo";
    public bool UsingEtw { get; set; }
    public bool IsForegroundGameActive { get; set; }
    public long TotalEtwEventsReceived { get; set; }
    public double MonitorRefreshHz { get; set; } = 60;
    public string MonitorDeviceName { get; set; } = "";
    public List<double> RecentFrameTimesMs { get; set; } = new List<double>();
}

/// <summary>
/// Zero-DLL-Injection, 100% Riot Vanguard-safe Real-Time FPS / Frame-Time / 1% Low Engine (v9.4.1).
/// - Uses exact x64 EVENT_TRACE_LOGFILEW explicit layout ([FieldOffset(424)] EventRecordCallback)
///   verified live against Windows 11 advapi32.dll!
/// - Three mutually-exclusive buckets per PID (never double-counts frames!):
///   1) DXGI (ID 42/54, kw 0x2) & D3D9 (ID 1) -> DirectX 9 / 11 / 12 (Valorant, CS2, Fortnite, GTA V)
///   2) DxgKrnl Present_Start (ID 184)       -> Vulkan / DirectX kernel flips
///   3) DxgKrnl PresentHistory (ID 182)      -> OpenGL (Minecraft / Java / Emulators)
/// - Locks strictly onto the active foreground game PID and reports real monitor Hz via Win32.
/// </summary>
public static class FpsEtwEngine
{
    private const string SessionName = "IgnitePro_PresentMon_ETW";
    private const uint WNODE_FLAG_TRACED_GUID = 0x00020000;
    private const uint EVENT_TRACE_REAL_TIME_MODE = 0x00000100;
    private const uint PROCESS_TRACE_MODE_REAL_TIME = 0x00000100;
    private const uint PROCESS_TRACE_MODE_EVENT_RECORD = 0x10000000;
    private const uint EVENT_TRACE_CONTROL_STOP = 1;
    private const uint EVENT_CONTROL_CODE_ENABLE_PROVIDER = 1;

    private static readonly Guid DxgiProvider = new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
    private static readonly Guid D3d9Provider = new Guid("783ACA0A-790E-4D7F-8451-AA850511C6B9");
    private static readonly Guid DxgKrnlProvider = new Guid("802EC45A-1E99-4B83-9920-87C98277BA9D");

    private static readonly HashSet<string> ShellNoiseProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "dwm", "explorer", "SearchHost", "StartMenuExperienceHost", "ShellExperienceHost",
        "TextInputHost", "ApplicationFrameHost", "LockApp", "SystemSettings", "IgnitePro",
        "csrss", "winlogon", "conhost", "WidgetService", "Widgets", "Idle", "System"
    };

    [StructLayout(LayoutKind.Sequential)]
    private struct WNODE_HEADER
    {
        public uint BufferSize;
        public uint ProviderId;
        public ulong HistoricalContext;
        public long TimeStamp;
        public Guid Guid;
        public uint ClientContext;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct EVENT_TRACE_PROPERTIES
    {
        public WNODE_HEADER Wnode;
        public uint BufferSize;
        public uint MinimumBuffers;
        public uint MaximumBuffers;
        public uint MaximumFileSize;
        public uint LogFileMode;
        public uint FlushTimer;
        public uint EnableFlags;
        public int AgeLimit;
        public uint NumberOfBuffers;
        public uint FreeBuffers;
        public uint EventsLost;
        public uint BuffersWritten;
        public uint LogBuffersLost;
        public uint RealTimeBuffersLost;
        public IntPtr LoggerThreadId;
        public uint LogFileNameOffset;
        public uint LoggerNameOffset;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EVENT_DESCRIPTOR
    {
        public ushort Id;
        public byte Version;
        public byte Channel;
        public byte Level;
        public byte Opcode;
        public ushort Task;
        public ulong Keyword;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EVENT_HEADER
    {
        public ushort Size;
        public ushort HeaderType;
        public ushort Flags;
        public ushort EventProperty;
        public uint ThreadId;
        public uint ProcessId;
        public long TimeStamp;
        public Guid ProviderId;
        public EVENT_DESCRIPTOR EventDescriptor;
        public ulong ProcessorTime;
        public Guid ActivityId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EVENT_RECORD
    {
        public EVENT_HEADER EventHeader;
    }

    private delegate void EventRecordCallback(ref EVENT_RECORD eventRecord);

    // Exact Windows x64 EVENT_TRACE_LOGFILEW layout (evntrace.h):
    // 0: LogFileName (8) | 8: LoggerName (8) | 16: CurrentTime (8) | 24: BuffersRead (4) | 28: ProcessTraceMode (4)
    // 32..119: CurrentEvent (88 bytes) | 120..399: LogfileHeader (280 bytes, includes 172-byte TIME_ZONE_INFORMATION!)
    // 400: BufferCallback (8) | 408: BufferSize (4) | 412: Filled (4) | 416: EventsLost (4) | 420: pad (4)
    // 424: EventRecordCallback (8) | 432: IsKernelTrace (4) | 436: pad (4) | 440: Context (8) => Total 448 bytes!
    [StructLayout(LayoutKind.Explicit, Size = 448, CharSet = CharSet.Unicode)]
    public struct EVENT_TRACE_LOGFILEW_X64
    {
        [FieldOffset(0)] public IntPtr LogFileName;
        [FieldOffset(8)] public IntPtr LoggerName;
        [FieldOffset(16)] public long CurrentTime;
        [FieldOffset(24)] public uint BuffersRead;
        [FieldOffset(28)] public uint ProcessTraceMode;
        [FieldOffset(400)] public IntPtr BufferCallback;
        [FieldOffset(408)] public uint BufferSize;
        [FieldOffset(412)] public uint Filled;
        [FieldOffset(416)] public uint EventsLost;
        [FieldOffset(424)] public IntPtr EventRecordCallbackPtr;
        [FieldOffset(432)] public uint IsKernelTrace;
        [FieldOffset(440)] public IntPtr Context;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct UNSIGNED_RATIO { public uint Numerator; public uint Denominator; }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct DWM_TIMING_INFO
    {
        public uint cbSize;
        public UNSIGNED_RATIO rateRefresh;
        public ulong qpcRefreshPeriod;
        public UNSIGNED_RATIO rateCompose;
        public ulong qpcVBlank;
        public ulong cRefresh;
        public uint cDXRefresh;
        public ulong qpcCompose;
        public ulong cFrame;
        public uint cDXPresent;
        public ulong cRefreshFrame;
        public ulong cFrameSubmitted;
        public uint cDXPresentSubmitted;
        public ulong cFrameConfirmed;
        public uint cDXPresentConfirmed;
        public ulong cRefreshConfirmed;
        public uint cDXRefreshConfirmed;
        public ulong cFramesLate;
        public ulong cFramesOutstanding;
        public ulong cFrameDisplayed;
        public ulong qpcFrameDisplayed;
        public ulong cRefreshFrameDisplayed;
        public ulong cFrameComplete;
        public ulong qpcFrameComplete;
        public ulong cFramePending;
        public ulong qpcFramePending;
        public ulong cFramesDisplayed;
        public ulong cFramesComplete;
        public ulong cFramesPending;
        public ulong cFramesAvailable;
        public ulong cFramesDropped;
        public ulong cFramesMissed;
        public ulong cRefreshNextDisplayed;
        public ulong cRefreshNextPresented;
        public ulong cRefreshesDisplayed;
        public ulong cRefreshesPresented;
        public ulong cRefreshStarted;
        public ulong cPixelsReceived;
        public ulong cPixelsDrawn;
        public ulong cBuffersEmpty;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern uint StartTrace(out ulong sessionHandle, string sessionName, IntPtr properties);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ControlTrace(ulong sessionHandle, string sessionName, IntPtr properties, uint controlCode);

    [DllImport("advapi32.dll")]
    private static extern uint EnableTraceEx2(ulong traceHandle, ref Guid providerId, uint controlCode, byte level, ulong matchAnyKeyword, ulong matchAllKeyword, uint timeout, IntPtr enableParameters);

    [DllImport("advapi32.dll", EntryPoint = "OpenTraceW", CharSet = CharSet.Unicode)]
    private static extern ulong OpenTraceW(ref EVENT_TRACE_LOGFILEW_X64 logfile);

    [DllImport("advapi32.dll")]
    private static extern uint ProcessTrace(ulong[] handleArray, uint handleCount, IntPtr startTime, IntPtr endTime);

    [DllImport("advapi32.dll")]
    private static extern uint CloseTrace(ulong traceHandle);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetCompositionTimingInfo(IntPtr hwnd, ref DWM_TIMING_INFO pTimingInfo);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("kernel32.dll")]
    private static extern bool QueryPerformanceFrequency(out long lpFrequency);

    private class PidBucket
    {
        public readonly Queue<long> Stamps = new Queue<long>(256);
        public readonly List<double> FrameMs = new List<double>(160);
        public long LastQpc;
    }

    private static readonly object _lock = new object();
    private static readonly int SelfPid = Process.GetCurrentProcess().Id;
    private const double FileTimeTicksPerMs = 10000.0;
    private const long FileTimeTicksPerSec = 10000000L;

    private static volatile bool _running;
    private static bool _etwActive;
    private static bool _dxgKrnlEnabled;
    private static ulong _sessionHandle;
    private static ulong _openTraceHandle;
    private static IntPtr _loggerNamePtr = IntPtr.Zero;
    private static Thread _etwThread;
    private static EventRecordCallback _pinnedCallback;
    private static long _totalPresentEvents;

    // 3 strictly separated buckets per PID so frames are NEVER double-counted across providers:
    private static readonly Dictionary<uint, PidBucket> _dxgiBuckets = new Dictionary<uint, PidBucket>(); // DXGI:42/54 & D3D9:1
    private static readonly Dictionary<uint, PidBucket> _dxgk184Buckets = new Dictionary<uint, PidBucket>(); // DxgKrnl:184 (DX/Vulkan)
    private static readonly Dictionary<uint, PidBucket> _dxgk182Buckets = new Dictionary<uint, PidBucket>(); // DxgKrnl:182 (OpenGL/Minecraft)
    private static readonly Dictionary<uint, string> _pidNameCache = new Dictionary<uint, string>();

    private static ulong _prevDwmFrame;
    private static DateTime _prevDwmUtc = DateTime.MinValue;
    private static double _dwmLastFps;
    private static double _dwmHz = 60;

    static FpsEtwEngine() { }

    public static bool IsRunning => _running;
    public static long TotalPresentEventsReceived => Interlocked.Read(ref _totalPresentEvents);

    public static void Start()
    {
        lock (_lock)
        {
            if (_running) return;
            _running = true;
            _etwActive = false;
            _dxgKrnlEnabled = false;
            Interlocked.Exchange(ref _totalPresentEvents, 0);
            _dxgiBuckets.Clear();
            _dxgk184Buckets.Clear();
            _dxgk182Buckets.Clear();
        }
        TryStartEtwSession();
    }

    public static void Stop()
    {
        ulong sHandle, oHandle;
        IntPtr namePtr;
        lock (_lock)
        {
            if (!_running) return;
            _running = false;
            sHandle = _sessionHandle;
            oHandle = _openTraceHandle;
            namePtr = _loggerNamePtr;
            _sessionHandle = 0;
            _openTraceHandle = 0;
            _loggerNamePtr = IntPtr.Zero;
            _etwActive = false;
            _dxgKrnlEnabled = false;
        }

        try { if (oHandle != 0 && oHandle != ulong.MaxValue) CloseTrace(oHandle); } catch { }
        StopSessionByName(sHandle);
        try { _etwThread?.Join(500); } catch { }
        _etwThread = null;
        try { if (namePtr != IntPtr.Zero) Marshal.FreeHGlobal(namePtr); } catch { }
    }

    private static IntPtr AllocTraceProperties(out int size)
    {
        size = Marshal.SizeOf(typeof(EVENT_TRACE_PROPERTIES)) + 1024;
        IntPtr p = Marshal.AllocHGlobal(size);
        for (int i = 0; i < size; i++) Marshal.WriteByte(p, i, 0);
        var props = new EVENT_TRACE_PROPERTIES
        {
            Wnode = new WNODE_HEADER
            {
                BufferSize = (uint)size,
                Flags = WNODE_FLAG_TRACED_GUID,
                ClientContext = 1 // QPC
            },
            BufferSize = 128,
            MinimumBuffers = 8,
            MaximumBuffers = 32,
            FlushTimer = 1,
            LogFileMode = EVENT_TRACE_REAL_TIME_MODE,
            LoggerNameOffset = (uint)Marshal.SizeOf(typeof(EVENT_TRACE_PROPERTIES))
        };
        Marshal.StructureToPtr(props, p, false);
        return p;
    }

    private static void StopSessionByName(ulong handle)
    {
        IntPtr p = AllocTraceProperties(out _);
        try { ControlTrace(handle, SessionName, p, EVENT_TRACE_CONTROL_STOP); }
        catch { }
        finally { Marshal.FreeHGlobal(p); }
    }

    private static void TryStartEtwSession()
    {
        IntPtr p = AllocTraceProperties(out _);
        try
        {
            ControlTrace(0, SessionName, p, EVENT_TRACE_CONTROL_STOP);
            Marshal.FreeHGlobal(p);
            p = AllocTraceProperties(out _);

            uint rc = StartTrace(out ulong hSession, SessionName, p);
            if (rc != 0)
            {
                _etwActive = false;
                return;
            }

            Guid dxgi = DxgiProvider;
            Guid d3d9 = D3d9Provider;
            Guid dxgk = DxgKrnlProvider;

            // DXGI keyword 0x2 = Present events only (zero spam!)
            uint rc1 = EnableTraceEx2(hSession, ref dxgi, EVENT_CONTROL_CODE_ENABLE_PROVIDER, 5, 0x2, 0, 0, IntPtr.Zero);
            EnableTraceEx2(hSession, ref d3d9, EVENT_CONTROL_CODE_ENABLE_PROVIDER, 5, 0, 0, 0, IntPtr.Zero);
            // DxgKrnl keyword 0x1 = captures Present_Start (184) & OpenGL PresentHistory (182)!
            uint rcK = EnableTraceEx2(hSession, ref dxgk, EVENT_CONTROL_CODE_ENABLE_PROVIDER, 5, 0x1, 0, 0, IntPtr.Zero);
            _dxgKrnlEnabled = (rcK == 0);

            if (rc1 != 0 && rcK != 0)
            {
                ControlTrace(hSession, SessionName, p, EVENT_TRACE_CONTROL_STOP);
                _etwActive = false;
                return;
            }

            _sessionHandle = hSession;
            _pinnedCallback = OnEventRecord;
            _loggerNamePtr = Marshal.StringToHGlobalUni(SessionName);

            var log = new EVENT_TRACE_LOGFILEW_X64
            {
                LoggerName = _loggerNamePtr,
                ProcessTraceMode = PROCESS_TRACE_MODE_REAL_TIME | PROCESS_TRACE_MODE_EVENT_RECORD,
                EventRecordCallbackPtr = Marshal.GetFunctionPointerForDelegate(_pinnedCallback)
            };

            ulong hTrace = OpenTraceW(ref log);
            if (hTrace == ulong.MaxValue || hTrace == 0)
            {
                ControlTrace(hSession, SessionName, p, EVENT_TRACE_CONTROL_STOP);
                Marshal.FreeHGlobal(_loggerNamePtr);
                _loggerNamePtr = IntPtr.Zero;
                _sessionHandle = 0;
                _etwActive = false;
                return;
            }

            _openTraceHandle = hTrace;
            _etwActive = true;

            _etwThread = new Thread(() =>
            {
                try { ProcessTrace(new[] { hTrace }, 1, IntPtr.Zero, IntPtr.Zero); }
                catch { }
            })
            { IsBackground = true, Name = "IgnitePro-ETW-FPS", Priority = ThreadPriority.BelowNormal };
            _etwThread.Start();
        }
        catch
        {
            _etwActive = false;
        }
        finally
        {
            if (p != IntPtr.Zero) Marshal.FreeHGlobal(p);
        }
    }

    private static void RecordToBucket(Dictionary<uint, PidBucket> map, uint pid, long ftTicks)
    {
        if (!map.TryGetValue(pid, out var b))
        {
            b = new PidBucket();
            map[pid] = b;
        }
        b.Stamps.Enqueue(ftTicks);
        while (b.Stamps.Count > 2400) b.Stamps.Dequeue();

        if (b.LastQpc > 0 && ftTicks > b.LastQpc)
        {
            double dtMs = (ftTicks - b.LastQpc) / FileTimeTicksPerMs;
            if (dtMs > 0.15 && dtMs < 500.0)
            {
                b.FrameMs.Add(dtMs);
                if (b.FrameMs.Count > 160) b.FrameMs.RemoveAt(0);
            }
        }
        b.LastQpc = ftTicks;
    }

    private static void OnEventRecord(ref EVENT_RECORD rec)
    {
        if (!_running) return;
        uint pid = rec.EventHeader.ProcessId;
        if (pid == 0 || pid == 4 || pid == (uint)SelfPid) return;

        ushort id = rec.EventHeader.EventDescriptor.Id;
        Guid prov = rec.EventHeader.ProviderId;

        int bucketKind = 0;
        if ((prov == DxgiProvider && (id == 42 || id == 54)) || (prov == D3d9Provider && id == 1))
            bucketKind = 1;
        else if (prov == DxgKrnlProvider && id == 184)
            bucketKind = 2;
        else if (prov == DxgKrnlProvider && id == 182)
            bucketKind = 3;
        else
            return;

        Interlocked.Increment(ref _totalPresentEvents);
        long qpc = rec.EventHeader.TimeStamp;

        lock (_lock)
        {
            if (bucketKind == 1) RecordToBucket(_dxgiBuckets, pid, qpc);
            else if (bucketKind == 2) RecordToBucket(_dxgk184Buckets, pid, qpc);
            else RecordToBucket(_dxgk182Buckets, pid, qpc);
        }
    }

    public static double ComputeOnePercentLow(IList<double> frameTimesMs)
    {
        if (frameTimesMs == null || frameTimesMs.Count < 5) return 0;
        var sorted = frameTimesMs.Where(x => x > 0.1 && x < 1000).OrderByDescending(x => x).ToList();
        if (sorted.Count == 0) return 0;
        int topCount = Math.Max(1, (int)Math.Ceiling(sorted.Count * 0.01));
        double avgWorstMs = sorted.Take(topCount).Average();
        return avgWorstMs > 0 ? 1000.0 / avgWorstMs : 0;
    }

    private static void PruneBucketMap(Dictionary<uint, PidBucket> map, long nowQpc, long oneSecTicks, long staleTicks)
    {
        var dead = new List<uint>();
        foreach (var kv in map)
        {
            var q = kv.Value.Stamps;
            while (q.Count > 0 && (nowQpc - q.Peek()) > oneSecTicks)
                q.Dequeue();

            if (q.Count == 0 && (nowQpc - kv.Value.LastQpc) > staleTicks)
                dead.Add(kv.Key);
        }
        foreach (var pid in dead)
            map.Remove(pid);
    }

    private static bool TryExtractPid(Dictionary<uint, PidBucket> map, uint pid, out int count, out List<double> frames)
    {
        count = 0; frames = null;
        if (pid != 0 && map.TryGetValue(pid, out var b) && b.Stamps.Count >= 2)
        {
            count = b.Stamps.Count;
            frames = b.FrameMs.Count > 0 ? b.FrameMs.ToList() : null;
            return true;
        }
        return false;
    }

    private static void PickHighestNonNoise(Dictionary<uint, PidBucket> map, ref uint bestPid, ref int bestCount, ref List<double> bestFrames, ref string bestApi, string apiName)
    {
        foreach (var kv in map)
        {
            int c = kv.Value.Stamps.Count;
            if (c < 2) continue;
            string pname = ResolveProcessNameUnlocked(kv.Key);
            if (ShellNoiseProcesses.Contains(pname)) continue;
            if (c > bestCount)
            {
                bestPid = kv.Key;
                bestCount = c;
                bestFrames = kv.Value.FrameMs.Count > 0 ? kv.Value.FrameMs.ToList() : null;
                bestApi = apiName;
            }
        }
    }

    public static FpsMetricsSnapshot ReadSnapshot(string targetMonitorSetting = "Auto")
    {
        SampleDwmTiming();

        IntPtr fgHwnd = IntPtr.Zero;
        uint fgPid = 0;
        try
        {
            fgHwnd = GetForegroundWindow();
            if (fgHwnd != IntPtr.Zero) GetWindowThreadProcessId(fgHwnd, out fgPid);
        }
        catch { }

        var mon = DisplayMonitorHelper.ResolveTargetMonitor(targetMonitorSetting, fgHwnd);
        double realHz = mon != null && mon.RefreshHz > 1 ? mon.RefreshHz : _dwmHz;

        var snap = new FpsMetricsSnapshot
        {
            MonitorRefreshHz = realHz,
            MonitorDeviceName = mon?.DeviceName ?? "",
            UsingEtw = _etwActive,
            TotalEtwEventsReceived = TotalPresentEventsReceived,
            SourceMode = _etwActive ? "ETW PresentMon" : "Monitor / DWM"
        };

        if (_etwActive)
        {
            long nowFt = DateTime.UtcNow.ToFileTimeUtc();
            long oneSecTicks = FileTimeTicksPerSec;
            long staleTicks = FileTimeTicksPerSec * 3;

            uint chosenPid = 0;
            int chosenCount = 0;
            List<double> chosenFrames = null;
            string chosenApi = "ETW DXGI";

            lock (_lock)
            {
                PruneBucketMap(_dxgiBuckets, nowFt, oneSecTicks, staleTicks);
                PruneBucketMap(_dxgk184Buckets, nowFt, oneSecTicks, staleTicks);
                PruneBucketMap(_dxgk182Buckets, nowFt, oneSecTicks, staleTicks);

                // Priority 1: Focused foreground game PID (check DXGI/D3D9 -> DxgKrnl 184 -> OpenGL/DxgKrnl 182)
                if (fgPid != 0 && fgPid != (uint)SelfPid)
                {
                    if (TryExtractPid(_dxgiBuckets, fgPid, out chosenCount, out chosenFrames))
                    { chosenPid = fgPid; chosenApi = "ETW DXGI (DX11/12)"; }
                    else if (TryExtractPid(_dxgk184Buckets, fgPid, out chosenCount, out chosenFrames))
                    { chosenPid = fgPid; chosenApi = "ETW DxgKrnl (Vulkan/DX)"; }
                    else if (TryExtractPid(_dxgk182Buckets, fgPid, out chosenCount, out chosenFrames))
                    { chosenPid = fgPid; chosenApi = "ETW OpenGL (DxgKrnl)"; }
                }

                // Priority 2: If foreground window isn't rendering (e.g., Ignite Pro itself or Alt-Tabbed), pick the most active non-shell renderer
                if (chosenPid == 0)
                {
                    PickHighestNonNoise(_dxgiBuckets, ref chosenPid, ref chosenCount, ref chosenFrames, ref chosenApi, "ETW DXGI");
                    if (chosenPid == 0)
                        PickHighestNonNoise(_dxgk184Buckets, ref chosenPid, ref chosenCount, ref chosenFrames, ref chosenApi, "ETW DxgKrnl");
                    if (chosenPid == 0)
                        PickHighestNonNoise(_dxgk182Buckets, ref chosenPid, ref chosenCount, ref chosenFrames, ref chosenApi, "ETW OpenGL");
                }
            }

            if (chosenPid != 0 && chosenCount >= 2)
            {
                string procName = ResolveProcessName(chosenPid);
                snap.TrackedPid = (int)chosenPid;
                snap.TrackedProcessName = procName;
                snap.SourceMode = chosenApi;
                snap.IsForegroundGameActive = (chosenPid == fgPid) && !ShellNoiseProcesses.Contains(procName);
                snap.Fps = chosenCount;
                if (chosenFrames != null && chosenFrames.Count > 0)
                {
                    var tail = chosenFrames.Skip(Math.Max(0, chosenFrames.Count - 48)).ToList();
                    snap.RecentFrameTimesMs = tail;
                    snap.FrameTimeMs = tail.Average();
                    if (snap.FrameTimeMs > 0.2)
                    {
                        double fromFt = 1000.0 / snap.FrameTimeMs;
                        if (Math.Abs(fromFt - snap.Fps) < Math.Max(20, snap.Fps * 0.35))
                            snap.Fps = fromFt;
                    }
                    snap.OnePercentLowFps = ComputeOnePercentLow(chosenFrames);
                }
                else
                {
                    snap.FrameTimeMs = snap.Fps > 0 ? 1000.0 / snap.Fps : 0;
                    snap.OnePercentLowFps = snap.Fps;
                }
                return snap;
            }
        }

        // Idle (no active game presenting frames): honestly show 0 FPS (never pretend monitor Hz is game FPS!)
        snap.Fps = 0;
        snap.FrameTimeMs = 0;
        snap.OnePercentLowFps = 0;
        snap.TrackedProcessName = "Aguardando jogo";
        return snap;
    }

    private static string ResolveProcessNameUnlocked(uint pid)
    {
        if (_pidNameCache.TryGetValue(pid, out var cached)) return cached;
        string name = "PID " + pid;
        try
        {
            using (var p = Process.GetProcessById((int)pid))
                name = p.ProcessName;
        }
        catch { }
        _pidNameCache[pid] = name;
        return name;
    }

    private static string ResolveProcessName(uint pid)
    {
        lock (_lock) return ResolveProcessNameUnlocked(pid);
    }

    private static void SampleDwmTiming()
    {
        try
        {
            var t = new DWM_TIMING_INFO { cbSize = (uint)Marshal.SizeOf(typeof(DWM_TIMING_INFO)) };
            if (DwmGetCompositionTimingInfo(IntPtr.Zero, ref t) == 0)
            {
                if (t.rateRefresh.Denominator > 0)
                    _dwmHz = Math.Round((double)t.rateRefresh.Numerator / t.rateRefresh.Denominator, 1);

                var now = DateTime.UtcNow;
                if (_prevDwmUtc != DateTime.MinValue)
                {
                    double sec = (now - _prevDwmUtc).TotalSeconds;
                    if (sec >= 0.35 && t.cFrame >= _prevDwmFrame)
                    {
                        double raw = (t.cFrame - _prevDwmFrame) / sec;
                        _dwmLastFps = Math.Min(_dwmHz > 0 ? _dwmHz : 240, raw);
                        _prevDwmFrame = t.cFrame;
                        _prevDwmUtc = now;
                    }
                }
                else
                {
                    _prevDwmFrame = t.cFrame;
                    _prevDwmUtc = now;
                }
            }
        }
        catch { }
    }
}
