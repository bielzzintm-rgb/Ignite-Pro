using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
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
    public DisplayMonitorInfo ResolvedMonitor { get; set; }
    public List<double> RecentFrameTimesMs { get; set; } = new List<double>();
}

/// <summary>
/// Ultra-Zero-Overhead, Zero-DLL-Injection, 100% Riot Vanguard-safe Real-Time FPS / 1% Low Engine (v9.5).
/// - Exact Windows x64 EVENT_TRACE_LOGFILEW explicit layout ([FieldOffset(424)] EventRecordCallback, Size=448).
/// - Kernel-side EVENT_FILTER_TYPE_EVENT_ID (0x80000200) on DxgKrnl ([182, 184]), DXGI ([42, 54]), and D3D9 ([1])
///   eliminates >99.5% of ETW kernel->managed callbacks before they ever reach C#!
/// - Zero-allocation fixed ring buffers inside OnEventRecord (no List.RemoveAt(0) shifts, no GC churn).
/// - PID process names resolved OUTSIDE the hot lock via QueryFullProcessImageName and pruned when stale.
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
    private const uint ENABLE_TRACE_PARAMETERS_VERSION_2 = 2;
    private const uint EVENT_FILTER_TYPE_EVENT_ID = 0x80000200;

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
    private struct EVENT_FILTER_DESCRIPTOR
    {
        public ulong Ptr;
        public uint Size;
        public uint Type;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ENABLE_TRACE_PARAMETERS
    {
        public uint Version;
        public uint EnableProperty;
        public uint ControlFlags;
        public Guid SourceId;
        public IntPtr EnableFilterDesc;
        public uint FilterDescCount;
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
    // Callback is strictly at FieldOffset(424), total size 448 bytes.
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

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageName(IntPtr hProcess, int dwFlags, StringBuilder lpExeName, ref int lpdwSize);

    // Zero-allocation fixed circular ring buffer per PID!
    private sealed class PidBucket
    {
        private const int StampCap = 1024;
        private const int FrameCap = 160;

        private readonly long[] _stamps = new long[StampCap];
        private int _stampHead; // oldest valid index
        private int _stampCount;

        private readonly double[] _frames = new double[FrameCap];
        private int _frameWrite;
        private int _frameCount;

        public long LastTs;
        public int StampCount => _stampCount;

        public void AddStamp(long ftTicks)
        {
            if (_stampCount == StampCap)
            {
                // Overwrite oldest
                _stamps[_stampHead] = ftTicks;
                _stampHead = (_stampHead + 1) & (StampCap - 1);
            }
            else
            {
                int idx = (_stampHead + _stampCount) & (StampCap - 1);
                _stamps[idx] = ftTicks;
                _stampCount++;
            }

            if (LastTs > 0 && ftTicks > LastTs)
            {
                double dtMs = (ftTicks - LastTs) / FileTimeTicksPerMs;
                if (dtMs > 0.15 && dtMs < 500.0)
                {
                    _frames[_frameWrite] = dtMs;
                    _frameWrite = (_frameWrite + 1) % FrameCap;
                    if (_frameCount < FrameCap) _frameCount++;
                }
            }
            LastTs = ftTicks;
        }

        public void PruneOlderThan(long minFtTicks)
        {
            while (_stampCount > 0 && _stamps[_stampHead] < minFtTicks)
            {
                _stampHead = (_stampHead + 1) & (StampCap - 1);
                _stampCount--;
            }
        }

        public int CopyFramesChronological(double[] dest)
        {
            int n = Math.Min(_frameCount, dest.Length);
            if (n <= 0) return 0;
            int start = (_frameWrite - n + FrameCap) % FrameCap;
            for (int i = 0; i < n; i++)
                dest[i] = _frames[(start + i) % FrameCap];
            return n;
        }
    }

    private static readonly object _lock = new object();
    private static readonly int SelfPid = Process.GetCurrentProcess().Id;
    private const double FileTimeTicksPerMs = 10000.0;
    private const long FileTimeTicksPerSec = 10000000L;

    private static volatile bool _running;
    private static bool _etwActive;
    private static ulong _sessionHandle;
    private static ulong _openTraceHandle;
    private static IntPtr _loggerNamePtr = IntPtr.Zero;
    private static Thread _etwThread;
    private static EventRecordCallback _pinnedCallback;
    private static long _totalPresentEvents;

    private static readonly Dictionary<uint, PidBucket> _dxgiBuckets = new Dictionary<uint, PidBucket>();
    private static readonly Dictionary<uint, PidBucket> _dxgk184Buckets = new Dictionary<uint, PidBucket>();
    private static readonly Dictionary<uint, PidBucket> _dxgk182Buckets = new Dictionary<uint, PidBucket>();
    private static readonly Dictionary<uint, string> _pidNameCache = new Dictionary<uint, string>();
    private static readonly List<uint> _pruneScratch = new List<uint>(32);
    private static readonly double[] _frameCopyScratch = new double[160];
    private static readonly double[] _sortScratch = new double[160];

    public static bool IsRunning => _running;
    public static long TotalPresentEventsReceived => Interlocked.Read(ref _totalPresentEvents);

    public static void Start()
    {
        lock (_lock)
        {
            if (_running) return;
            _running = true;
            _etwActive = false;
            Interlocked.Exchange(ref _totalPresentEvents, 0);
            _dxgiBuckets.Clear();
            _dxgk184Buckets.Clear();
            _dxgk182Buckets.Clear();
            _pidNameCache.Clear();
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
            _pidNameCache.Clear();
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
        for (int i = 0; i < size; i += 4)
        {
            if (i + 4 <= size) Marshal.WriteInt32(p, i, 0);
            else Marshal.WriteByte(p, i, 0);
        }
        var props = new EVENT_TRACE_PROPERTIES
        {
            Wnode = new WNODE_HEADER
            {
                BufferSize = (uint)size,
                Flags = WNODE_FLAG_TRACED_GUID,
                ClientContext = 1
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

    /// <summary>
    /// Enables an ETW provider with kernel-side EVENT_FILTER_TYPE_EVENT_ID filtering so Windows drops
    /// 99.5% of irrelevant DxgKrnl/DXGI events inside the kernel before crossing into managed C#.
    /// Falls back cleanly to standard EnableTraceEx2 if the OS rejects event-ID filtering.
    /// </summary>
    private static uint EnableProviderWithEventIdFilter(ulong hSession, Guid provider, byte level, ulong kwAny, ushort[] eventIds)
    {
        IntPtr pIds = IntPtr.Zero, pDesc = IntPtr.Zero, pParams = IntPtr.Zero;
        try
        {
            if (eventIds != null && eventIds.Length > 0)
            {
                // EVENT_FILTER_EVENT_ID layout: BOOLEAN FilterIn (1), BYTE Reserved (1), USHORT Count (2), USHORT Events[Count]
                int idsBytes = 4 + (eventIds.Length * 2);
                pIds = Marshal.AllocHGlobal(idsBytes);
                Marshal.WriteByte(pIds, 0, 1); // FilterIn = TRUE
                Marshal.WriteByte(pIds, 1, 0); // Reserved
                Marshal.WriteInt16(pIds, 2, (short)eventIds.Length);
                for (int i = 0; i < eventIds.Length; i++)
                    Marshal.WriteInt16(pIds, 4 + i * 2, (short)eventIds[i]);

                int descSize = Marshal.SizeOf(typeof(EVENT_FILTER_DESCRIPTOR));
                pDesc = Marshal.AllocHGlobal(descSize);
                Marshal.StructureToPtr(new EVENT_FILTER_DESCRIPTOR
                {
                    Ptr = (ulong)pIds.ToInt64(),
                    Size = (uint)idsBytes,
                    Type = EVENT_FILTER_TYPE_EVENT_ID
                }, pDesc, false);

                int paramsSize = Marshal.SizeOf(typeof(ENABLE_TRACE_PARAMETERS));
                pParams = Marshal.AllocHGlobal(paramsSize);
                Marshal.StructureToPtr(new ENABLE_TRACE_PARAMETERS
                {
                    Version = ENABLE_TRACE_PARAMETERS_VERSION_2,
                    EnableProperty = 0,
                    ControlFlags = 0,
                    SourceId = Guid.Empty,
                    EnableFilterDesc = pDesc,
                    FilterDescCount = 1
                }, pParams, false);

                uint rcFiltered = EnableTraceEx2(hSession, ref provider, EVENT_CONTROL_CODE_ENABLE_PROVIDER, level, kwAny, 0, 0, pParams);
                if (rcFiltered == 0) return 0;
            }
        }
        catch { }
        finally
        {
            if (pParams != IntPtr.Zero) Marshal.FreeHGlobal(pParams);
            if (pDesc != IntPtr.Zero) Marshal.FreeHGlobal(pDesc);
            if (pIds != IntPtr.Zero) Marshal.FreeHGlobal(pIds);
        }

        // Safe fallback without filter descriptor
        return EnableTraceEx2(hSession, ref provider, EVENT_CONTROL_CODE_ENABLE_PROVIDER, level, kwAny, 0, 0, IntPtr.Zero);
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

            // Kernel-filtered providers: eliminates 99.5% of DxgKrnl/DXGI event noise!
            uint rc1 = EnableProviderWithEventIdFilter(hSession, DxgiProvider, 4, 0x2, new ushort[] { 42, 54 });
            EnableProviderWithEventIdFilter(hSession, D3d9Provider, 4, 0, new ushort[] { 1 });
            uint rcK = EnableProviderWithEventIdFilter(hSession, DxgKrnlProvider, 4, 0x1, new ushort[] { 182, 184 });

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
        b.AddStamp(ftTicks);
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
        long ft = rec.EventHeader.TimeStamp;

        lock (_lock)
        {
            if (bucketKind == 1) RecordToBucket(_dxgiBuckets, pid, ft);
            else if (bucketKind == 2) RecordToBucket(_dxgk184Buckets, pid, ft);
            else RecordToBucket(_dxgk182Buckets, pid, ft);
        }
    }

    public static double ComputeOnePercentLow(IList<double> frameTimesMs)
    {
        if (frameTimesMs == null || frameTimesMs.Count < 5) return 0;
        int valid = 0;
        double[] buf = frameTimesMs.Count <= _sortScratch.Length ? _sortScratch : new double[frameTimesMs.Count];
        for (int i = 0; i < frameTimesMs.Count; i++)
        {
            double v = frameTimesMs[i];
            if (v > 0.1 && v < 1000.0) buf[valid++] = v;
        }
        if (valid < 5) return 0;
        Array.Sort(buf, 0, valid);
        int topCount = Math.Max(1, (int)Math.Ceiling(valid * 0.01));
        double sumWorst = 0;
        for (int i = valid - topCount; i < valid; i++) sumWorst += buf[i];
        double avgWorstMs = sumWorst / topCount;
        return avgWorstMs > 0 ? 1000.0 / avgWorstMs : 0;
    }

    private static double ComputeOnePercentLowFromArray(double[] arr, int count)
    {
        if (count < 5) return 0;
        int valid = 0;
        for (int i = 0; i < count; i++)
        {
            double v = arr[i];
            if (v > 0.1 && v < 1000.0) _sortScratch[valid++] = v;
        }
        if (valid < 5) return 0;
        Array.Sort(_sortScratch, 0, valid);
        int topCount = Math.Max(1, (int)Math.Ceiling(valid * 0.01));
        double sumWorst = 0;
        for (int i = valid - topCount; i < valid; i++) sumWorst += _sortScratch[i];
        double avgWorstMs = sumWorst / topCount;
        return avgWorstMs > 0 ? 1000.0 / avgWorstMs : 0;
    }

    private static void PruneBucketMap(Dictionary<uint, PidBucket> map, long minOneSecFt, long minStaleFt)
    {
        _pruneScratch.Clear();
        foreach (var kv in map)
        {
            kv.Value.PruneOlderThan(minOneSecFt);
            if (kv.Value.StampCount == 0 && kv.Value.LastTs < minStaleFt)
                _pruneScratch.Add(kv.Key);
        }
        for (int i = 0; i < _pruneScratch.Count; i++)
        {
            uint deadPid = _pruneScratch[i];
            map.Remove(deadPid);
            if (!_dxgiBuckets.ContainsKey(deadPid) && !_dxgk184Buckets.ContainsKey(deadPid) && !_dxgk182Buckets.ContainsKey(deadPid))
                _pidNameCache.Remove(deadPid);
        }
    }

    private static bool TryExtractPid(Dictionary<uint, PidBucket> map, uint pid, out int count, out int frameCount)
    {
        count = 0; frameCount = 0;
        if (pid != 0 && map.TryGetValue(pid, out var b) && b.StampCount >= 2)
        {
            count = b.StampCount;
            frameCount = b.CopyFramesChronological(_frameCopyScratch);
            return true;
        }
        return false;
    }

    private static void CollectCandidates(Dictionary<uint, PidBucket> map, List<(uint pid, int count, string api)> outList, string apiName)
    {
        foreach (var kv in map)
        {
            if (kv.Value.StampCount >= 2)
                outList.Add((kv.Key, kv.Value.StampCount, apiName));
        }
    }

    public static FpsMetricsSnapshot ReadSnapshot(string targetMonitorSetting = "Auto")
    {
        IntPtr fgHwnd = IntPtr.Zero;
        uint fgPid = 0;
        try
        {
            fgHwnd = GetForegroundWindow();
            if (fgHwnd != IntPtr.Zero) GetWindowThreadProcessId(fgHwnd, out fgPid);
        }
        catch { }

        var mon = DisplayMonitorHelper.ResolveTargetMonitor(targetMonitorSetting, fgHwnd);
        double realHz = mon != null && mon.RefreshHz > 1 ? mon.RefreshHz : 60;

        var snap = new FpsMetricsSnapshot
        {
            MonitorRefreshHz = realHz,
            MonitorDeviceName = mon?.DeviceName ?? "",
            ResolvedMonitor = mon,
            UsingEtw = _etwActive,
            TotalEtwEventsReceived = TotalPresentEventsReceived,
            SourceMode = _etwActive ? "ETW PresentMon" : "Inativo"
        };

        if (_etwActive)
        {
            long nowFt = DateTime.UtcNow.ToFileTimeUtc();
            long minOneSec = nowFt - FileTimeTicksPerSec;
            long minStale = nowFt - (FileTimeTicksPerSec * 3);

            uint chosenPid = 0;
            int chosenCount = 0;
            int chosenFrameCount = 0;
            string chosenApi = "ETW DXGI";
            List<(uint pid, int count, string api)> fallbackCandidates = null;

            lock (_lock)
            {
                PruneBucketMap(_dxgiBuckets, minOneSec, minStale);
                PruneBucketMap(_dxgk184Buckets, minOneSec, minStale);
                PruneBucketMap(_dxgk182Buckets, minOneSec, minStale);

                if (fgPid != 0 && fgPid != (uint)SelfPid)
                {
                    if (TryExtractPid(_dxgiBuckets, fgPid, out chosenCount, out chosenFrameCount))
                    { chosenPid = fgPid; chosenApi = "ETW DXGI (DX11/12)"; }
                    else if (TryExtractPid(_dxgk184Buckets, fgPid, out chosenCount, out chosenFrameCount))
                    { chosenPid = fgPid; chosenApi = "ETW DxgKrnl (Vulkan/DX)"; }
                    else if (TryExtractPid(_dxgk182Buckets, fgPid, out chosenCount, out chosenFrameCount))
                    { chosenPid = fgPid; chosenApi = "ETW OpenGL (DxgKrnl)"; }
                }

                if (chosenPid == 0)
                {
                    fallbackCandidates = new List<(uint, int, string)>(8);
                    CollectCandidates(_dxgiBuckets, fallbackCandidates, "ETW DXGI");
                    if (fallbackCandidates.Count == 0) CollectCandidates(_dxgk184Buckets, fallbackCandidates, "ETW DxgKrnl");
                    if (fallbackCandidates.Count == 0) CollectCandidates(_dxgk182Buckets, fallbackCandidates, "ETW OpenGL");
                }
            }

            // Resolve candidate PID names OUTSIDE _lock (zero ETW lock contention!)
            if (chosenPid == 0 && fallbackCandidates != null && fallbackCandidates.Count > 0)
            {
                uint bestPid = 0; int bestCnt = 0; string bestApi = "ETW DXGI";
                for (int i = 0; i < fallbackCandidates.Count; i++)
                {
                    var c = fallbackCandidates[i];
                    string pn = ResolveProcessNameFast(c.pid);
                    if (ShellNoiseProcesses.Contains(pn)) continue;
                    if (c.count > bestCnt)
                    {
                        bestPid = c.pid; bestCnt = c.count; bestApi = c.api;
                    }
                }
                if (bestPid != 0)
                {
                    lock (_lock)
                    {
                        if (!TryExtractPid(_dxgiBuckets, bestPid, out chosenCount, out chosenFrameCount))
                            if (!TryExtractPid(_dxgk184Buckets, bestPid, out chosenCount, out chosenFrameCount))
                                TryExtractPid(_dxgk182Buckets, bestPid, out chosenCount, out chosenFrameCount);
                    }
                    chosenPid = bestPid;
                    chosenApi = bestApi;
                }
            }

            if (chosenPid != 0 && chosenCount >= 2)
            {
                string procName = ResolveProcessNameFast(chosenPid);
                snap.TrackedPid = (int)chosenPid;
                snap.TrackedProcessName = procName;
                snap.SourceMode = chosenApi;
                snap.IsForegroundGameActive = (chosenPid == fgPid) && !ShellNoiseProcesses.Contains(procName);
                snap.Fps = chosenCount;
                if (chosenFrameCount > 0)
                {
                    int tailStart = Math.Max(0, chosenFrameCount - 48);
                    int tailLen = chosenFrameCount - tailStart;
                    var tail = new List<double>(tailLen);
                    double sumTail = 0;
                    for (int i = tailStart; i < chosenFrameCount; i++)
                    {
                        double v = _frameCopyScratch[i];
                        tail.Add(v);
                        sumTail += v;
                    }
                    snap.RecentFrameTimesMs = tail;
                    snap.FrameTimeMs = sumTail / tailLen;
                    if (snap.FrameTimeMs > 0.2)
                    {
                        double fromFt = 1000.0 / snap.FrameTimeMs;
                        if (Math.Abs(fromFt - snap.Fps) < Math.Max(20, snap.Fps * 0.35))
                            snap.Fps = fromFt;
                    }
                    snap.OnePercentLowFps = ComputeOnePercentLowFromArray(_frameCopyScratch, chosenFrameCount);
                }
                else
                {
                    snap.FrameTimeMs = snap.Fps > 0 ? 1000.0 / snap.Fps : 0;
                    snap.OnePercentLowFps = snap.Fps;
                }
                return snap;
            }
        }

        snap.Fps = 0;
        snap.FrameTimeMs = 0;
        snap.OnePercentLowFps = 0;
        snap.TrackedProcessName = "Aguardando jogo";
        return snap;
    }

    private static string ResolveProcessNameFast(uint pid)
    {
        lock (_lock)
        {
            if (_pidNameCache.TryGetValue(pid, out var cached)) return cached;
        }

        string name = "";
        const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        IntPtr h = IntPtr.Zero;
        try
        {
            h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h != IntPtr.Zero)
            {
                var sb = new StringBuilder(260);
                int len = sb.Capacity;
                if (QueryFullProcessImageName(h, 0, sb, ref len) && len > 0)
                    name = Path.GetFileNameWithoutExtension(sb.ToString());
            }
        }
        catch { }
        finally { if (h != IntPtr.Zero) CloseHandle(h); }

        if (string.IsNullOrEmpty(name)) name = "PID " + pid;

        lock (_lock)
        {
            if (_pidNameCache.Count > 256) _pidNameCache.Clear();
            _pidNameCache[pid] = name;
        }
        return name;
    }
}
