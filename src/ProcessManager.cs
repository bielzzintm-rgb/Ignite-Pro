using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

public struct ProcessIdentity : IEquatable<ProcessIdentity>
{
    public int Pid { get; set; }
    public long CreateTimeUtcTicks { get; set; }
    public int SessionId { get; set; }

    public bool IsValid => Pid > 0 && CreateTimeUtcTicks > 0;
    public bool Equals(ProcessIdentity other) =>
        Pid == other.Pid && CreateTimeUtcTicks == other.CreateTimeUtcTicks && SessionId == other.SessionId;
    public override bool Equals(object obj) => obj is ProcessIdentity other && Equals(other);
    public override int GetHashCode() => (Pid * 397) ^ CreateTimeUtcTicks.GetHashCode() ^ (SessionId * 17);
    public override string ToString() => $"PID:{Pid}|T:{CreateTimeUtcTicks}|S:{SessionId}";
}

public class ProcessItem
{
    public ProcessIdentity Identity { get; set; }
    public int Pid => Identity.Pid;
    public string Name { get; set; } = "";
    public string WindowTitle { get; set; } = "";
    public string ExecutablePath { get; set; } = "Acesso restrito";
    public string Publisher { get; set; } = "Não verificado";
    public int SessionId => Identity.SessionId;
    public double CpuPercent { get; set; }
    public double PrivateBytesMB { get; set; }
    public double WorkingSetMB { get; set; }
    public double IoBytesPerSec { get; set; }
    public string PriorityLabel { get; set; } = "Normal";
    public ProcessPriorityClass? PriorityClass { get; set; }
    public bool EcoQoSActive { get; set; }
    public bool IsCurrentUserSession { get; set; }
    public bool IsProtected { get; set; }
    public bool IsElevatedOrInaccessible { get; set; }
    public bool HasMainWindow { get; set; }
    public bool CanControl => Identity.IsValid && IsCurrentUserSession && !IsProtected && !IsElevatedOrInaccessible;
    public string AccessNote { get; set; } = "";
    public string StatusBadge => IsProtected ? "Protegido" : IsElevatedOrInaccessible ? "Somente leitura" : EcoQoSActive ? "EcoQoS" : PriorityLabel;
}

public class ProcessActionRecord
{
    public ProcessIdentity Identity { get; set; }
    public string ProcessName { get; set; }
    public ProcessPriorityClass? PreviousPriority { get; set; }
    public bool AppliedEcoQoS { get; set; }
    public DateTime AppliedUtc { get; set; }
}

public static class ProcessManager
{
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    private const uint PROCESS_SET_INFORMATION = 0x0200;
    private const uint PROCESS_SET_QUOTA = 0x0100;
    private const int ProcessPowerThrottling = 4;
    private const uint PROCESS_POWER_THROTTLING_CURRENT_VERSION = 1;
    private const uint PROCESS_POWER_THROTTLING_EXECUTION_SPEED = 0x1;

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_POWER_THROTTLING_STATE
    {
        public uint Version;
        public uint ControlMask;
        public uint StateMask;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IO_COUNTERS
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_MEMORY_COUNTERS_EX
    {
        public uint cb;
        public uint PageFaultCount;
        public UIntPtr PeakWorkingSetSize;
        public UIntPtr WorkingSetSize;
        public UIntPtr QuotaPeakPagedPoolUsage;
        public UIntPtr QuotaPagedPoolUsage;
        public UIntPtr QuotaPeakNonPagedPoolUsage;
        public UIntPtr QuotaNonPagedPoolUsage;
        public UIntPtr PagefileUsage;
        public UIntPtr PeakPagefileUsage;
        public UIntPtr PrivateUsage;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetProcessTimes(IntPtr hProcess, out long lpCreationTime, out long lpExitTime, out long lpKernelTime, out long lpUserTime);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetProcessIoCounters(IntPtr hProcess, out IO_COUNTERS lpIoCounters);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageName(IntPtr hProcess, int dwFlags, StringBuilder lpExeName, ref int lpdwSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessInformation(IntPtr hProcess, int processInformationClass, ref PROCESS_POWER_THROTTLING_STATE info, uint infoSize);

    [DllImport("psapi.dll", SetLastError = true)]
    private static extern bool GetProcessMemoryInfo(IntPtr hProcess, out PROCESS_MEMORY_COUNTERS_EX counters, uint size);

    [DllImport("psapi.dll", SetLastError = true)]
    private static extern bool EmptyWorkingSet(IntPtr hProcess);

    private class PrevSample
    {
        public long CpuTicks;
        public ulong IoBytes;
        public DateTime SampleUtc;
    }

    private static readonly object _lock = new object();
    private static readonly Dictionary<ProcessIdentity, PrevSample> _prev = new Dictionary<ProcessIdentity, PrevSample>();
    private static readonly Dictionary<string, string> _publisherCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    public static readonly Dictionary<ProcessIdentity, ProcessActionRecord> ModifiedProcesses = new Dictionary<ProcessIdentity, ProcessActionRecord>();
    private static readonly int CurrentSessionId = Process.GetCurrentProcess().SessionId;
    private static readonly int SelfPid = Process.GetCurrentProcess().Id;

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    public static Task<List<ProcessItem>> CollectAsync(CancellationToken ct = default)
    {
        return Task.Run(() => Collect(ct, includeWindowAndPublisher: true), ct);
    }

    public static List<ProcessItem> Collect(CancellationToken ct = default, bool includeWindowAndPublisher = true)
    {
        var list = new List<ProcessItem>();
        var nowUtc = DateTime.UtcNow;
        var seen = new HashSet<ProcessIdentity>();
        int logicalProcs = Math.Max(1, Environment.ProcessorCount);

        Process[] all = Process.GetProcesses();
        try
        {
            foreach (var p in all)
            {
                if (ct.IsCancellationRequested) break;
                try
                {
                    var item = ReadProcessSafe(p, nowUtc, logicalProcs, seen, includeWindowAndPublisher);
                    if (item != null) list.Add(item);
                }
                catch { }
            }
        }
        finally
        {
            foreach (var p in all) { try { p.Dispose(); } catch { } }
        }

        // Prune exited processes from delta & modified caches to prevent unbounded memory growth
        if (!ct.IsCancellationRequested)
        {
            lock (_lock)
            {
                var stale = _prev.Keys.Where(k => !seen.Contains(k)).ToList();
                foreach (var k in stale) _prev.Remove(k);
                var staleMod = ModifiedProcesses.Keys.Where(k => !seen.Contains(k)).ToList();
                foreach (var k in staleMod) ModifiedProcesses.Remove(k);
            }
        }

        return list;
    }

    private static ProcessItem ReadProcessSafe(Process p, DateTime nowUtc, int logicalProcs, HashSet<ProcessIdentity> seen, bool includeWindowAndPublisher)
    {
        int pid = p.Id;
        if (pid == 0 || pid == 4)
        {
            return new ProcessItem
            {
                Identity = new ProcessIdentity { Pid = pid, CreateTimeUtcTicks = 1, SessionId = 0 },
                Name = pid == 0 ? "System Idle Process" : "System",
                IsProtected = true,
                IsElevatedOrInaccessible = true,
                AccessNote = "Processo crítico do kernel (somente leitura)."
            };
        }

        int session = -1;
        try { session = p.SessionId; } catch { }

        string name = "";
        try { name = p.ProcessName ?? ""; } catch { }

        bool isProtected = pid == SelfPid || Rules.IsProtectedProcess(name) || session == 0;
        bool sameSession = session == CurrentSessionId;

        // Least-privilege & Antivirus Self-Defense respect:
        // NEVER open handles (especially PROCESS_SET_INFORMATION) on protected system/security/antivirus processes
        // or Session 0 services. Read only safe managed memory properties for display.
        if (isProtected || !sameSession)
        {
            double safeWsMB = 0, safePrivMB = 0;
            try { safeWsMB = p.WorkingSet64 / 1048576.0; safePrivMB = p.PrivateMemorySize64 / 1048576.0; } catch { }
            return new ProcessItem
            {
                Identity = new ProcessIdentity { Pid = pid, CreateTimeUtcTicks = 0, SessionId = session },
                Name = name,
                WorkingSetMB = safeWsMB,
                PrivateBytesMB = safePrivMB,
                IsCurrentUserSession = sameSession,
                IsProtected = isProtected,
                IsElevatedOrInaccessible = true,
                AccessNote = pid == SelfPid
                    ? "Processo do próprio Ignite Pro (protegido)."
                    : isProtected
                        ? "Processo essencial do Windows, segurança/antivírus ou anti-cheat (somente leitura)."
                        : "Pertence a outra sessão/usuário (somente leitura)."
            };
        }

        IntPtr hQuery = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        long createTicks = 0, totalCpuTicks = 0;
        ulong ioBytes = 0;
        double privMB = 0, wsMB = 0;
        string exePath = "";

        if (hQuery != IntPtr.Zero)
        {
            try
            {
                if (GetProcessTimes(hQuery, out long ct, out _, out long kt, out long ut))
                {
                    createTicks = ct;
                    totalCpuTicks = kt + ut;
                }
                var mem = new PROCESS_MEMORY_COUNTERS_EX { cb = (uint)Marshal.SizeOf(typeof(PROCESS_MEMORY_COUNTERS_EX)) };
                if (GetProcessMemoryInfo(hQuery, out mem, mem.cb))
                {
                    privMB = mem.PrivateUsage.ToUInt64() / 1048576.0;
                    wsMB = mem.WorkingSetSize.ToUInt64() / 1048576.0;
                }
                if (GetProcessIoCounters(hQuery, out var io))
                {
                    ioBytes = io.ReadTransferCount + io.WriteTransferCount;
                }
                int len = 1024;
                var sb = new StringBuilder(len);
                if (QueryFullProcessImageName(hQuery, 0, sb, ref len))
                    exePath = sb.ToString();
            }
            finally
            {
                CloseHandle(hQuery);
            }
        }
        else
        {
            try { wsMB = p.WorkingSet64 / 1048576.0; privMB = p.PrivateMemorySize64 / 1048576.0; } catch { }
        }

        var id = new ProcessIdentity { Pid = pid, CreateTimeUtcTicks = createTicks, SessionId = session };
        if (id.IsValid) seen.Add(id);

        double cpuPct = 0, ioPerSec = 0;
        if (id.IsValid)
        {
            lock (_lock)
            {
                if (_prev.TryGetValue(id, out var prev))
                {
                    double dtSec = (nowUtc - prev.SampleUtc).TotalSeconds;
                    if (dtSec > 0.1)
                    {
                        double cpuDeltaSec = (totalCpuTicks - prev.CpuTicks) / 10000000.0;
                        cpuPct = Math.Max(0, Math.Min(100, (cpuDeltaSec / (dtSec * logicalProcs)) * 100.0));
                        if (ioBytes >= prev.IoBytes)
                            ioPerSec = (ioBytes - prev.IoBytes) / dtSec;
                    }
                }
                _prev[id] = new PrevSample { CpuTicks = totalCpuTicks, IoBytes = ioBytes, SampleUtc = nowUtc };
            }
        }

        // Only check control eligibility for non-protected user-session apps without probing protected/system processes
        bool canSet = id.IsValid && !string.IsNullOrEmpty(exePath);

        ProcessPriorityClass? prio = null;
        try { prio = p.PriorityClass; } catch { }

        string winTitle = "";
        bool hasWindow = false;
        if (includeWindowAndPublisher)
        {
            try
            {
                hasWindow = p.MainWindowHandle != IntPtr.Zero;
                winTitle = p.MainWindowTitle ?? "";
            }
            catch { }
        }

        bool ecoActive;
        lock (_lock)
        {
            ecoActive = ModifiedProcesses.TryGetValue(id, out var rec) && rec.AppliedEcoQoS;
        }

        string note = !canSet || !id.IsValid
            ? "Processo elevado ou sem permissão de controle (somente leitura)."
            : "Aplicativo da sessão atual elegível para controle seguro.";

        return new ProcessItem
        {
            Identity = id,
            Name = name,
            WindowTitle = winTitle,
            ExecutablePath = string.IsNullOrEmpty(exePath) ? "Acesso restrito" : exePath,
            Publisher = includeWindowAndPublisher ? ResolvePublisherCached(exePath) : "",
            CpuPercent = cpuPct,
            PrivateBytesMB = privMB,
            WorkingSetMB = wsMB,
            IoBytesPerSec = ioPerSec,
            PriorityClass = prio,
            PriorityLabel = TranslatePriority(prio),
            EcoQoSActive = ecoActive,
            IsCurrentUserSession = sameSession,
            IsProtected = isProtected,
            IsElevatedOrInaccessible = !canSet || !id.IsValid,
            HasMainWindow = hasWindow,
            AccessNote = note
        };
    }

    // Re-verify composite identity (PID + CreateTime + SessionId) on the SAME open handle to reject recycled PIDs (P0 #10)
    public static bool VerifyIdentity(IntPtr hProcess, ProcessIdentity expected, out string reason)
    {
        reason = null;
        if (!expected.IsValid)
        {
            reason = "Identidade do processo não verificável.";
            return false;
        }
        if (expected.Pid == SelfPid)
        {
            reason = "O próprio Ignite Pro é protegido.";
            return false;
        }
        if (!GetProcessTimes(hProcess, out long actualCreate, out _, out _, out _))
        {
            reason = "Não foi possível confirmar a hora de criação do processo.";
            return false;
        }
        if (actualCreate != expected.CreateTimeUtcTicks)
        {
            reason = "PID reaproveitado por outro processo. Operação recusada por segurança.";
            return false;
        }
        try
        {
            using (var p = Process.GetProcessById(expected.Pid))
            {
                if (p.SessionId != expected.SessionId || p.SessionId != CurrentSessionId)
                {
                    reason = "Sessão do processo diverge da sessão atual.";
                    return false;
                }
                if (Rules.IsProtectedProcess(p.ProcessName))
                {
                    reason = "Processo protegido do sistema/segurança.";
                    return false;
                }
            }
        }
        catch
        {
            reason = "O processo foi encerrado antes da operação.";
            return false;
        }
        return true;
    }

    // P0 #3: Only Normal and BelowNormal priority allowed for common user apps, with exact restore!
    public static (bool ok, string message) SetPrioritySafe(ProcessIdentity id, ProcessPriorityClass target)
    {
        if (target != ProcessPriorityClass.Normal && target != ProcessPriorityClass.BelowNormal)
            return (false, "Apenas prioridades Normal e Abaixo do Normal são permitidas.");

        IntPtr h = OpenProcess(PROCESS_SET_INFORMATION | PROCESS_QUERY_LIMITED_INFORMATION, false, id.Pid);
        if (h == IntPtr.Zero) return (false, "Acesso negado ou processo encerrado.");
        try
        {
            if (!VerifyIdentity(h, id, out string err)) return (false, err);
            using (var p = Process.GetProcessById(id.Pid))
            {
                var prev = p.PriorityClass;
                if (prev == target) return (true, "A prioridade já estava configurada assim.");
                p.PriorityClass = target;
                lock (_lock)
                {
                    if (!ModifiedProcesses.TryGetValue(id, out var rec))
                    {
                        rec = new ProcessActionRecord { Identity = id, ProcessName = p.ProcessName, PreviousPriority = prev, AppliedUtc = DateTime.UtcNow };
                        ModifiedProcesses[id] = rec;
                    }
                    else if (!rec.PreviousPriority.HasValue)
                    {
                        rec.PreviousPriority = prev;
                    }
                }
                return (true, $"Prioridade alterada de {TranslatePriority(prev)} para {TranslatePriority(target)}.");
            }
        }
        catch (Exception ex) { return (false, ex.Message); }
        finally { CloseHandle(h); }
    }

    // P0 #3 & Gaming Mode Background Silencer: EcoQoS (Windows Efficiency Mode) via SetProcessInformation
    public static (bool ok, string message) SetEcoQoSSafe(ProcessIdentity id, bool enable)
    {
        IntPtr h = OpenProcess(PROCESS_SET_INFORMATION | PROCESS_QUERY_LIMITED_INFORMATION, false, id.Pid);
        if (h == IntPtr.Zero) return (false, "Acesso negado ou processo encerrado.");
        try
        {
            if (!VerifyIdentity(h, id, out string err)) return (false, err);
            var state = new PROCESS_POWER_THROTTLING_STATE
            {
                Version = PROCESS_POWER_THROTTLING_CURRENT_VERSION,
                ControlMask = PROCESS_POWER_THROTTLING_EXECUTION_SPEED,
                StateMask = enable ? PROCESS_POWER_THROTTLING_EXECUTION_SPEED : 0
            };
            bool ok = SetProcessInformation(h, ProcessPowerThrottling, ref state, (uint)Marshal.SizeOf(typeof(PROCESS_POWER_THROTTLING_STATE)));
            if (!ok)
            {
                int winErr = Marshal.GetLastWin32Error();
                return (false, $"EcoQoS indisponível ou recusado pelo Windows (código {winErr}). Nenhum fallback agressivo aplicado.");
            }

            lock (_lock)
            {
                string pname = "";
                try { using (var p = Process.GetProcessById(id.Pid)) pname = p.ProcessName; } catch { }
                if (!ModifiedProcesses.TryGetValue(id, out var rec))
                {
                    rec = new ProcessActionRecord { Identity = id, ProcessName = pname, AppliedEcoQoS = enable, AppliedUtc = DateTime.UtcNow };
                    ModifiedProcesses[id] = rec;
                }
                else
                {
                    rec.AppliedEcoQoS = enable;
                }
            }
            return (true, enable ? "EcoQoS (Modo Eficiência) ativado para esta instância." : "EcoQoS desativado e restaurado.");
        }
        catch (Exception ex) { return (false, ex.Message); }
        finally { CloseHandle(h); }
    }

    public static (bool ok, string message) RestoreProcess(ProcessIdentity id)
    {
        ProcessActionRecord rec;
        lock (_lock)
        {
            if (!ModifiedProcesses.TryGetValue(id, out rec))
                return (false, "Nenhuma alteração registrada para esta instância.");
        }

        IntPtr h = OpenProcess(PROCESS_SET_INFORMATION | PROCESS_QUERY_LIMITED_INFORMATION, false, id.Pid);
        if (h == IntPtr.Zero)
        {
            lock (_lock) ModifiedProcesses.Remove(id);
            return (false, "Processo já encerrado; nada a restaurar.");
        }

        try
        {
            if (!VerifyIdentity(h, id, out string err))
            {
                lock (_lock) ModifiedProcesses.Remove(id);
                return (false, err);
            }

            if (rec.AppliedEcoQoS) SetEcoQoSSafe(id, false);
            if (rec.PreviousPriority.HasValue)
            {
                using (var p = Process.GetProcessById(id.Pid))
                    p.PriorityClass = rec.PreviousPriority.Value;
            }
            lock (_lock) ModifiedProcesses.Remove(id);
            return (true, "Estado original da instância restaurado com sucesso.");
        }
        catch (Exception ex) { return (false, ex.Message); }
        finally { CloseHandle(h); }
    }

    private static HashSet<string> BuildSavedGameProcessNames()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var gp in GameProfileManager.LoadAllProfiles())
            {
                if (!string.IsNullOrWhiteSpace(gp.ExePath))
                    names.Add(Path.GetFileNameWithoutExtension(gp.ExePath));
            }
        }
        catch { }
        return names;
    }

    // Gaming Mode Background Silencer: applies EcoQoS to non-protected, non-game user background processes
    public static int SilenceBackgroundAppsForGaming(HashSet<int> excludePids)
    {
        int count = 0;
        var savedGames = BuildSavedGameProcessNames();
        uint fgPid = 0;
        try { IntPtr fg = GetForegroundWindow(); if (fg != IntPtr.Zero) GetWindowThreadProcessId(fg, out fgPid); } catch { }
        var items = Collect(default, includeWindowAndPublisher: false);
        foreach (var item in items)
        {
            if (!item.CanControl) continue;
            if (item.Pid == (int)fgPid) continue;
            if (excludePids != null && excludePids.Contains(item.Pid)) continue;
            if (savedGames.Contains(item.Name) || LiveStreamRules.IsProcessProtectedFromLiveTweaks(item.Name)) continue;
            if (item.PrivateBytesMB < 20 && item.CpuPercent < 0.5) continue;
            var res = SetEcoQoSSafe(item.Identity, true);
            if (res.ok) count++;
        }
        return count;
    }

    public static int RestoreAllModifiedProcesses()
    {
        List<ProcessIdentity> keys;
        lock (_lock) keys = ModifiedProcesses.Keys.ToList();
        int restored = 0;
        foreach (var id in keys)
        {
            if (RestoreProcess(id).ok) restored++;
        }
        return restored;
    }

    // Safe Working Set Trim for idle user apps (explicitly protects foreground window, saved games & anti-cheats!)
    public static (int trimmedCount, double reclaimedMB) TrimIdleUserWorkingSets(HashSet<int> excludePids = null)
    {
        int count = 0;
        double reclaimed = 0;
        var savedGames = BuildSavedGameProcessNames();
        uint fgPid = 0;
        try { IntPtr fg = GetForegroundWindow(); if (fg != IntPtr.Zero) GetWindowThreadProcessId(fg, out fgPid); } catch { }
        var items = Collect(default, includeWindowAndPublisher: false);
        foreach (var item in items)
        {
            if (!item.CanControl) continue;
            if (item.Pid == (int)fgPid) continue;
            if (excludePids != null && excludePids.Contains(item.Pid)) continue;
            if (savedGames.Contains(item.Name) || LiveStreamRules.IsProcessProtectedFromLiveTweaks(item.Name)) continue;
            if (item.WorkingSetMB < 40) continue;

            IntPtr h = OpenProcess(PROCESS_SET_QUOTA | PROCESS_QUERY_LIMITED_INFORMATION, false, item.Pid);
            if (h == IntPtr.Zero) continue;
            try
            {
                if (!VerifyIdentity(h, item.Identity, out _)) continue;
                double before = item.WorkingSetMB;
                if (EmptyWorkingSet(h))
                {
                    var mem = new PROCESS_MEMORY_COUNTERS_EX { cb = (uint)Marshal.SizeOf(typeof(PROCESS_MEMORY_COUNTERS_EX)) };
                    if (GetProcessMemoryInfo(h, out mem, mem.cb))
                    {
                        double after = mem.WorkingSetSize.ToUInt64() / 1048576.0;
                        if (before > after) reclaimed += (before - after);
                    }
                    count++;
                }
            }
            catch { }
            finally { CloseHandle(h); }
        }
        return (count, reclaimed);
    }

    // P0 #4: Graceful close via main window ONLY — warns about unsaved documents, never force-kills!
    public static async Task<(string status, string message)> RequestGracefulCloseAsync(ProcessIdentity id, int waitMs = 3500)
    {
        IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, id.Pid);
        if (h == IntPtr.Zero) return ("Recusada", "Processo inacessível ou já encerrado.");
        try
        {
            if (!VerifyIdentity(h, id, out string err)) return ("Recusada", err);
        }
        finally { CloseHandle(h); }

        try
        {
            using (var p = Process.GetProcessById(id.Pid))
            {
                if (p.MainWindowHandle == IntPtr.Zero)
                    return ("Recusada", "Este processo não possui janela principal para fechamento gracioso. Se for serviço, use a aba Serviços.");

                bool sent = p.CloseMainWindow();
                if (!sent) return ("Recusada", "A janela não aceitou a solicitação de fechamento.");

                bool exited = await Task.Run(() => p.WaitForExit(waitMs));
                if (exited) return ("Encerrada", "Programa encerrado graciosamente. (Ação irreversível.)");
                return ("Aguardando usuário", "Solicitação enviada. O programa pode estar aguardando confirmação de documentos não salvos ou sem resposta. Nenhum encerramento forçado foi aplicado.");
            }
        }
        catch (Exception ex)
        {
            return ("Recusada", ex.Message);
        }
    }

    private static string ResolvePublisherCached(string path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return "Não verificado";
        lock (_lock)
        {
            if (_publisherCache.TryGetValue(path, out var cached)) return cached;
        }
        string pub = "Não assinado";
        try
        {
            using (var cert = X509Certificate.CreateFromSignedFile(path))
            {
                if (cert != null)
                {
                    using (var x2 = new X509Certificate2(cert))
                    {
                        string cn = x2.GetNameInfo(X509NameType.SimpleName, false);
                        if (!string.IsNullOrEmpty(cn)) pub = cn;
                    }
                }
            }
        }
        catch
        {
            try
            {
                var vi = FileVersionInfo.GetVersionInfo(path);
                if (!string.IsNullOrWhiteSpace(vi.CompanyName)) pub = vi.CompanyName.Trim();
            }
            catch { }
        }
        lock (_lock)
        {
            if (_publisherCache.Count > 500) _publisherCache.Clear();
            _publisherCache[path] = pub;
        }
        return pub;
    }

    public static string TranslatePriority(ProcessPriorityClass? p)
    {
        if (!p.HasValue) return "Indisponível";
        switch (p.Value)
        {
            case ProcessPriorityClass.Idle: return "Baixa";
            case ProcessPriorityClass.BelowNormal: return "Abaixo do normal";
            case ProcessPriorityClass.Normal: return "Normal";
            case ProcessPriorityClass.AboveNormal: return "Acima do normal";
            case ProcessPriorityClass.High: return "Alta";
            case ProcessPriorityClass.RealTime: return "Tempo real";
            default: return p.Value.ToString();
        }
    }
}
