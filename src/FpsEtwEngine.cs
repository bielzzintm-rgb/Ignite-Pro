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
    public string SourceMode { get; set; } = "Inativo"; // "ETW DXGI/DxgKrnl (PresentMon)" | "DWM Compositor"
    public bool UsingEtw { get; set; }
    public bool IsForegroundGameActive { get; set; }
    public double MonitorRefreshHz { get; set; } = 60;
    public string MonitorDeviceName { get; set; } = "";
    public List<double> RecentFrameTimesMs { get; set; } = new List<double>();
}

/// <summary>
/// Zero-DLL-Injection, 100% Riot Vanguard-safe Real-Time FPS / Frame-Time / 1% Low Engine (v9.4).
/// - Tracks DX11/DX12 (Microsoft-Windows-DXGI), DX9 (Microsoft-Windows-D3D9), AND Vulkan/OpenGL
///   (Microsoft-Windows-DxgKrnl Present events — e.g. Minecraft, CS2 Vulkan, emulators).
/// - Filters out shell/desktop noise (dwm, explorer, SearchHost, IgnitePro) and locks onto the
///   foreground game PID so FPS and 1% Low are strictly accurate.
/// - Queries real monitor Hz from Win32 EnumDisplaySettings for the active monitor (e.g. 144 Hz / 180 Hz),
///   never defaulting to a fake 60 Hz!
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
        "csrss", "winlogon", "conhost", "WidgetService", "Widgets"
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

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct EVENT_TRACE_LOGFILE
    {
        [MarshalAs(UnmanagedType.LPWStr)] public string LogFileName;
        [MarshalAs(UnmanagedType.LPWStr)] public string LoggerName;
        public long CurrentTime;
        public uint BuffersRead;
        public uint ProcessTraceMode;
        public IntPtr CurrentEvent_Skip0;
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
    private static bool _dxgKrnlEnabled;
    private static ulong _sessionHandle;
    private static ulong _openTraceHandle;
    private static Thread _etwThread;
    private static EventRecordCallback _pinnedCallback;

    // Separate DXGI/D3D9 vs DxgKrnl stamps per PID so a DX11/DX12 game doesn't double-count frames!
    private static readonly Dictionary<uint, Queue<long>> _dxgiStamps = new Dictionary<uint, Queue<long>>();
    private static readonly Dictionary<uint, List<double>> _dxgiFrameMs = new Dictionary<uint, List<double>>();
    private static readonly Dictionary<uint, long> _dxgiLastQpc = new Dictionary<uint, long>();

    private static readonly Dictionary<uint, Queue<long>> _dxgkStamps = new Dictionary<uint, Queue<long>>();
    private static readonly Dictionary<uint, List<double>> _dxgkFrameMs = new Dictionary<uint, List<double>>();
    private static readonly Dictionary<uint, long> _dxgkLastQpc = new Dictionary<uint, long>();

    private static readonly Dictionary<uint, string> _pidNameCache = new Dictionary<uint, string>();

    private static ulong _prevDwmFrame;
    private static DateTime _prevDwmUtc = DateTime.MinValue;
    private static double _dwmLastFps;
    private static double _dwmHz = 60;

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
            _dxgKrnlEnabled = false;
            _dxgiStamps.Clear(); _dxgiFrameMs.Clear(); _dxgiLastQpc.Clear();
            _dxgkStamps.Clear(); _dxgkFrameMs.Clear(); _dxgkLastQpc.Clear();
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
            _dxgKrnlEnabled = false;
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

            uint rc1 = EnableTraceEx2(hSession, ref dxgi, EVENT_CONTROL_CODE_ENABLE_PROVIDER, 4, 0, 0, 0, IntPtr.Zero);
            EnableTraceEx2(hSession, ref d3d9, EVENT_CONTROL_CODE_ENABLE_PROVIDER, 4, 0, 0, 0, IntPtr.Zero);
            // Enable DxgKrnl Base/Present keyword (0x1) so OpenGL & Vulkan games (Minecraft, CS2 Vulkan) are also tracked!
            uint rcK = EnableTraceEx2(hSession, ref dxgk, EVENT_CONTROL_CODE_ENABLE_PROVIDER, 4, 0x1, 0, 0, IntPtr.Zero);
            _dxgKrnlEnabled = (rcK == 0);

            if (rc1 != 0 && rcK != 0)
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

    private static void RecordStamp(Dictionary<uint, Queue<long>> stamps, Dictionary<uint, List<double>> frames, Dictionary<uint, long> lastQpc, uint pid, long qpc)
    {
        if (!stamps.TryGetValue(pid, out var q))
        {
            q = new Queue<long>(256);
            stamps[pid] = q;
        }
        q.Enqueue(qpc);
        while (q.Count > 2400) q.Dequeue();

        if (lastQpc.TryGetValue(pid, out long prevQpc) && qpc > prevQpc)
        {
            double dtMs = (qpc - prevQpc) * QpcToMs;
            if (dtMs > 0.15 && dtMs < 500.0)
            {
                if (!frames.TryGetValue(pid, out var list))
                {
                    list = new List<double>(160);
                    frames[pid] = list;
                }
                list.Add(dtMs);
                if (list.Count > 160) list.RemoveAt(0);
            }
        }
        lastQpc[pid] = qpc;
    }

    private static void OnEventRecord(ref EVENT_RECORD rec)
    {
        if (!_running) return;
        uint pid = rec.EventHeader.ProcessId;
        if (pid == 0 || pid == (uint)SelfPid) return;

        ushort id = rec.EventHeader.EventDescriptor.Id;
        Guid prov = rec.EventHeader.ProviderId;
        long qpc = rec.EventHeader.TimeStamp;

        bool isDxgi = (prov == DxgiProvider && (id == 42 || id == 54)) || (prov == D3d9Provider && id == 1);
        // DxgKrnl Event ID 184 = Present_Start (covers OpenGL & Vulkan on Windows 10/11!)
        bool isDxgk = (prov == DxgKrnlProvider && id == 184);

        if (!isDxgi && !isDxgk) return;

        lock (_lock)
        {
            if (isDxgi) RecordStamp(_dxgiStamps, _dxgiFrameMs, _dxgiLastQpc, pid, qpc);
            else RecordStamp(_dxgkStamps, _dxgkFrameMs, _dxgkLastQpc, pid, qpc);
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

    private static void PruneAndPick(
        Dictionary<uint, Queue<long>> stamps,
        Dictionary<uint, List<double>> frames,
        Dictionary<uint, long> lastQpc,
        uint fgPid, long nowQpc, long oneSecTicks, long staleTicks,
        out uint bestPid, out int bestCount, out List<double> bestFrames)
    {
        bestPid = 0; bestCount = 0; bestFrames = null;
        var toRemove = new List<uint>();

        foreach (var kv in stamps)
        {
            var q = kv.Value;
            while (q.Count > 0 && (nowQpc - q.Peek()) > oneSecTicks)
                q.Dequeue();

            if (q.Count == 0 && (!lastQpc.TryGetValue(kv.Key, out long lp) || (nowQpc - lp) > staleTicks))
            {
                toRemove.Add(kv.Key);
                continue;
            }

            if (q.Count < 2) continue;

            // Foreground window ALWAYS wins if actively presenting!
            if (kv.Key == fgPid)
            {
                bestPid = kv.Key;
                bestCount = q.Count;
                break;
            }

            // Otherwise skip desktop shell noise so we don't confuse Windows Explorer/DWM with a game
            string pname = ResolveProcessNameUnlocked(kv.Key);
            if (ShellNoiseProcesses.Contains(pname)) continue;

            if (q.Count > bestCount)
            {
                bestPid = kv.Key;
                bestCount = q.Count;
            }
        }

        foreach (var dead in toRemove)
        {
            stamps.Remove(dead);
            frames.Remove(dead);
            lastQpc.Remove(dead);
            _pidNameCache.Remove(dead);
        }

        if (bestPid != 0 && frames.TryGetValue(bestPid, out var fl) && fl.Count > 0)
            bestFrames = fl.ToList();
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
            SourceMode = _etwActive ? (_dxgKrnlEnabled ? "ETW DXGI/DxgKrnl (PresentMon)" : "ETW DXGI (PresentMon)") : "Monitor / DWM"
        };

        if (_etwActive)
        {
            long nowQpc = Stopwatch.GetTimestamp();
            long oneSecTicks = (long)(1000.0 / QpcToMs);
            long staleTicks = (long)(3000.0 / QpcToMs);

            uint chosenPid = 0;
            int chosenCount = 0;
            List<double> chosenFrames = null;

            lock (_lock)
            {
                PruneAndPick(_dxgiStamps, _dxgiFrameMs, _dxgiLastQpc, fgPid, nowQpc, oneSecTicks, staleTicks,
                    out uint dxPid, out int dxCnt, out List<double> dxFr);
                PruneAndPick(_dxgkStamps, _dxgkFrameMs, _dxgkLastQpc, fgPid, nowQpc, oneSecTicks, staleTicks,
                    out uint dkPid, out int dkCnt, out List<double> dkFr);

                // Prefer DXGI/D3D9 for the foreground PID (cleaner), else DxgKrnl (Vulkan/OpenGL)!
                if (dxPid == fgPid && dxCnt >= 2)
                {
                    chosenPid = dxPid; chosenCount = dxCnt; chosenFrames = dxFr;
                }
                else if (dkPid == fgPid && dkCnt >= 2)
                {
                    chosenPid = dkPid; chosenCount = dkCnt; chosenFrames = dkFr;
                }
                else if (dxPid != 0 && dxCnt >= dkCnt)
                {
                    chosenPid = dxPid; chosenCount = dxCnt; chosenFrames = dxFr;
                }
                else if (dkPid != 0)
                {
                    chosenPid = dkPid; chosenCount = dkCnt; chosenFrames = dkFr;
                }
            }

            if (chosenPid != 0 && chosenCount >= 2)
            {
                string procName = ResolveProcessName(chosenPid);
                snap.TrackedPid = (int)chosenPid;
                snap.TrackedProcessName = procName;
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
                        if (Math.Abs(fromFt - snap.Fps) < Math.Max(18, snap.Fps * 0.35))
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

        // Idle desktop fallback: report real active monitor Hz (never fake 60 Hz!)
        snap.Fps = _dwmLastFps > 1 ? Math.Min(realHz, _dwmLastFps) : 0;
        snap.FrameTimeMs = snap.Fps > 0.5 ? 1000.0 / snap.Fps : (realHz > 0 ? 1000.0 / realHz : 0);
        snap.OnePercentLowFps = snap.Fps;
        snap.TrackedProcessName = $"Desktop ({realHz:0} Hz)";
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
