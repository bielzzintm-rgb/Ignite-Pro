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
    public string SourceMode { get; set; } = "Inativo"; // "ETW DXGI (PresentMon)" | "DWM Compositor"
    public bool UsingEtw { get; set; }
    public double MonitorRefreshHz { get; set; } = 60;
    public List<double> RecentFrameTimesMs { get; set; } = new List<double>();
}

/// <summary>
/// Zero-DLL-Injection, 100% Riot Vanguard-safe Real-Time FPS / Frame-Time / 1% Low Engine.
/// - Primary mode: Native Windows ETW (Microsoft-Windows-DXGI & Microsoft-Windows-D3D9 Present events),
///   identical to Microsoft/Intel PresentMon — measures true uncapped game FPS (e.g. 200-500+ FPS),
///   Frame Time (ms), and 1% Low FPS with ZERO hooks into game processes.
/// - Automatic fallback: Native dwmapi.dll DwmGetCompositionTimingInfo (Pack=1) if ETW session
///   permissions are unavailable on the current account.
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
        // Remaining fields not needed for present timing
    }

    private delegate void EventRecordCallback(ref EVENT_RECORD eventRecord);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct EVENT_TRACE_LOGFILE
    {
        [MarshalAs(UnmanagedType.LPWStr)] public string LogFileName;
        [MarshalAs(UnmanagedType.LPWStr)] public string LoggerName;
        public long CurrentTime;
        public uint BuffersRead;
        public uint ProcessTraceMode;
        public IntPtr CurrentEvent_Skip0; // Placeholder padding for EVENT_TRACE (88 bytes on x64)
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 80)] public byte[] CurrentEventPad;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 176)] public byte[] LogfileHeaderPad;
        public IntPtr BufferCallback;
        public uint BufferSize;
        public uint Filled;
        public uint EventsLost;
        public EventRecordCallback EventRecordCallback;
        public uint IsKernelTrace;
        public IntPtr Context;
    }

    // DWM Fallback (exact Pack = 1 -> 292 bytes!)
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

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern ulong OpenTrace(ref EVENT_TRACE_LOGFILE logfile);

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

    private static readonly object _lock = new object();
    private static readonly int SelfPid = Process.GetCurrentProcess().Id;
    private static readonly double QpcToMs;

    private static volatile bool _running;
    private static bool _etwActive;
    private static ulong _sessionHandle;
    private static ulong _openTraceHandle;
    private static Thread _etwThread;
    private static EventRecordCallback _pinnedCallback;

    // Per-PID recent present QPC timestamps (keep lean, prune stale PIDs every 2s)
    private static readonly Dictionary<uint, Queue<long>> _pidStamps = new Dictionary<uint, Queue<long>>();
    private static readonly Dictionary<uint, List<double>> _pidFrameMs = new Dictionary<uint, List<double>>();
    private static readonly Dictionary<uint, long> _pidLastQpc = new Dictionary<uint, long>();
    private static readonly Dictionary<uint, string> _pidNameCache = new Dictionary<uint, string>();

    // DWM fallback state
    private static ulong _prevDwmFrame;
    private static DateTime _prevDwmUtc = DateTime.MinValue;
    private static double _dwmLastFps;
    private static double _monitorHz = 60;

    static FpsEtwEngine()
    {
        if (QueryPerformanceFrequency(out long freq) && freq > 0)
            QpcToMs = 1000.0 / freq;
        else
            QpcToMs = 1.0 / 10000.0;
    }

    public static bool IsRunning => _running;

    public static void Start()
    {
        lock (_lock)
        {
            if (_running) return;
            _running = true;
            _etwActive = false;
            _pidStamps.Clear();
            _pidFrameMs.Clear();
            _pidLastQpc.Clear();
        }

        TryStartEtwSession();
    }

    public static void Stop()
    {
        ulong sHandle, oHandle;
        lock (_lock)
        {
            if (!_running) return;
            _running = false;
            sHandle = _sessionHandle;
            oHandle = _openTraceHandle;
            _sessionHandle = 0;
            _openTraceHandle = 0;
            _etwActive = false;
        }

        try { if (oHandle != 0 && oHandle != ulong.MaxValue) CloseTrace(oHandle); } catch { }
        StopSessionByName(sHandle);
        try { _etwThread?.Join(400); } catch { }
        _etwThread = null;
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
            BufferSize = 64,
            MinimumBuffers = 4,
            MaximumBuffers = 16,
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
            // Stop any stale session left over from a crash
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
            uint rc1 = EnableTraceEx2(hSession, ref dxgi, EVENT_CONTROL_CODE_ENABLE_PROVIDER, 4, 0, 0, 0, IntPtr.Zero);
            EnableTraceEx2(hSession, ref d3d9, EVENT_CONTROL_CODE_ENABLE_PROVIDER, 4, 0, 0, 0, IntPtr.Zero);

            if (rc1 != 0)
            {
                ControlTrace(hSession, SessionName, p, EVENT_TRACE_CONTROL_STOP);
                _etwActive = false;
                return;
            }

            _sessionHandle = hSession;
            _pinnedCallback = OnEventRecord;

            var log = new EVENT_TRACE_LOGFILE
            {
                LoggerName = SessionName,
                ProcessTraceMode = PROCESS_TRACE_MODE_REAL_TIME | PROCESS_TRACE_MODE_EVENT_RECORD,
                CurrentEventPad = new byte[80],
                LogfileHeaderPad = new byte[176],
                EventRecordCallback = _pinnedCallback
            };

            ulong hTrace = OpenTrace(ref log);
            if (hTrace == ulong.MaxValue || hTrace == 0)
            {
                ControlTrace(hSession, SessionName, p, EVENT_TRACE_CONTROL_STOP);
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

    private static void OnEventRecord(ref EVENT_RECORD rec)
    {
        if (!_running) return;
        uint pid = rec.EventHeader.ProcessId;
        if (pid == 0 || pid == (uint)SelfPid) return;

        ushort id = rec.EventHeader.EventDescriptor.Id;
        Guid prov = rec.EventHeader.ProviderId;

        bool isPresent = (prov == DxgiProvider && (id == 42 || id == 54)) ||
                         (prov == D3d9Provider && id == 1);
        if (!isPresent) return;

        long qpc = rec.EventHeader.TimeStamp;
        lock (_lock)
        {
            if (!_pidStamps.TryGetValue(pid, out var q))
            {
                q = new Queue<long>(256);
                _pidStamps[pid] = q;
            }
            q.Enqueue(qpc);
            // Keep roughly 1.5s of stamps max (cap 2000 for 1000+ FPS menus)
            while (q.Count > 2000) q.Dequeue();

            if (_pidLastQpc.TryGetValue(pid, out long prevQpc) && qpc > prevQpc)
            {
                double dtMs = (qpc - prevQpc) * QpcToMs;
                if (dtMs > 0.2 && dtMs < 500.0)
                {
                    if (!_pidFrameMs.TryGetValue(pid, out var list))
                    {
                        list = new List<double>(140);
                        _pidFrameMs[pid] = list;
                    }
                    list.Add(dtMs);
                    if (list.Count > 140) list.RemoveAt(0);
                }
            }
            _pidLastQpc[pid] = qpc;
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

    public static FpsMetricsSnapshot ReadSnapshot()
    {
        // Always update monitor refresh & DWM fallback sample
        SampleDwmTiming();

        var snap = new FpsMetricsSnapshot
        {
            MonitorRefreshHz = _monitorHz,
            UsingEtw = _etwActive,
            SourceMode = _etwActive ? "ETW DXGI (PresentMon)" : "DWM Compositor"
        };

        if (_etwActive)
        {
            uint fgPid = 0;
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg != IntPtr.Zero) GetWindowThreadProcessId(fg, out fgPid);
            }
            catch { }

            long nowQpc = Stopwatch.GetTimestamp();
            long oneSecTicks = (long)(1000.0 / QpcToMs);
            long staleTicks = (long)(3000.0 / QpcToMs);

            uint chosenPid = 0;
            int chosenCount = 0;
            List<double> chosenFrames = null;

            lock (_lock)
            {
                var toRemove = new List<uint>();
                foreach (var kv in _pidStamps)
                {
                    var q = kv.Value;
                    while (q.Count > 0 && (nowQpc - q.Peek()) > oneSecTicks)
                        q.Dequeue();

                    if (q.Count == 0 && (!_pidLastQpc.TryGetValue(kv.Key, out long lp) || (nowQpc - lp) > staleTicks))
                    {
                        toRemove.Add(kv.Key);
                        continue;
                    }

                    // Prefer focused foreground window if it's actively presenting frames!
                    if (kv.Key == fgPid && q.Count >= 2)
                    {
                        chosenPid = kv.Key;
                        chosenCount = q.Count;
                        break;
                    }
                    if (q.Count > chosenCount)
                    {
                        chosenPid = kv.Key;
                        chosenCount = q.Count;
                    }
                }
                foreach (var dead in toRemove)
                {
                    _pidStamps.Remove(dead);
                    _pidFrameMs.Remove(dead);
                    _pidLastQpc.Remove(dead);
                    _pidNameCache.Remove(dead);
                }

                if (chosenPid != 0 && _pidFrameMs.TryGetValue(chosenPid, out var fl) && fl.Count > 0)
                    chosenFrames = fl.ToList();
            }

            if (chosenPid != 0 && chosenCount > 0)
            {
                snap.TrackedPid = (int)chosenPid;
                snap.TrackedProcessName = ResolveProcessName(chosenPid);
                snap.Fps = chosenCount;
                if (chosenFrames != null && chosenFrames.Count > 0)
                {
                    var tail = chosenFrames.Skip(Math.Max(0, chosenFrames.Count - 48)).ToList();
                    snap.RecentFrameTimesMs = tail;
                    snap.FrameTimeMs = tail.Average();
                    // Refine FPS from exact QPC frame delta when stable
                    if (snap.FrameTimeMs > 0.2)
                    {
                        double fromFt = 1000.0 / snap.FrameTimeMs;
                        if (Math.Abs(fromFt - snap.Fps) < Math.Max(15, snap.Fps * 0.35))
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

        // Fallback when desktop is idle or ETW unavailable: show DWM compositor present rate cleanly
        snap.Fps = _dwmLastFps;
        snap.FrameTimeMs = _dwmLastFps > 0.5 ? 1000.0 / _dwmLastFps : 0;
        snap.OnePercentLowFps = _dwmLastFps;
        snap.TrackedProcessName = "Desktop / DWM";
        return snap;
    }

    private static string ResolveProcessName(uint pid)
    {
        lock (_lock)
        {
            if (_pidNameCache.TryGetValue(pid, out var cached)) return cached;
        }
        string name = "PID " + pid;
        try
        {
            using (var p = Process.GetProcessById((int)pid))
                name = p.ProcessName;
        }
        catch { }
        lock (_lock) _pidNameCache[pid] = name;
        return name;
    }

    private static void SampleDwmTiming()
    {
        try
        {
            var t = new DWM_TIMING_INFO { cbSize = (uint)Marshal.SizeOf(typeof(DWM_TIMING_INFO)) };
            if (DwmGetCompositionTimingInfo(IntPtr.Zero, ref t) == 0)
            {
                if (t.rateRefresh.Denominator > 0)
                    _monitorHz = Math.Round((double)t.rateRefresh.Numerator / t.rateRefresh.Denominator, 1);

                var now = DateTime.UtcNow;
                if (_prevDwmUtc != DateTime.MinValue)
                {
                    double sec = (now - _prevDwmUtc).TotalSeconds;
                    if (sec >= 0.35 && t.cFrame >= _prevDwmFrame)
                    {
                        double raw = (t.cFrame - _prevDwmFrame) / sec;
                        _dwmLastFps = Math.Min(_monitorHz > 0 ? _monitorHz : 240, raw);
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
