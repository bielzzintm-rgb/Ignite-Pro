using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

public class SavedStreamProcessState
{
    public int Pid { get; set; }
    public string Name { get; set; } = "";
    public IntPtr OriginalAffinity { get; set; }
    public ProcessPriorityClass OriginalPriority { get; set; }
    public bool AppliedEcoQoS { get; set; }
    public bool IsAuxiliary { get; set; }
}

/// <summary>
/// Safe, 100% anti-cheat compliant Live Streaming Optimizer ("Modo Live / Stream").
/// - NEVER touches game executables or anti-cheats (Riot Vanguard, EAC, BattlEye, FACEIT).
/// - Dynamically isolates heavy streaming auxiliary processes (AISDK_server, TikTok LIVE Studio helpers,
///   obs-browser-page, Streamlabs helpers) to the last logical CPU cores with controlled priority/EcoQoS,
///   leaving primary physical cores completely free for competitive games (Valorant, CS2, Fortnite).
/// - Manages HAGS (HwSchMode), Anti-Double-Encoder (GameDVR OFF + Game Mode ON), and QoS DSCP + USB/PCIe stability.
/// </summary>
public static class LiveStreamEngine
{
    private const string GraphicsDriversReg = @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers";
    private const string QosPolicyBaseReg = @"SOFTWARE\Policies\Microsoft\Windows\QoS";
    private const string QosLiveTikTokKey = QosPolicyBaseReg + @"\IgnitePro_Live_TikTok";
    private const string QosLiveObsKey = QosPolicyBaseReg + @"\IgnitePro_Live_OBS";
    private const string QosLiveValorantKey = QosPolicyBaseReg + @"\IgnitePro_Live_Valorant";

    public static HashSet<string> HeavyAuxiliaryStreamProcesses => LiveStreamRules.HeavyAuxiliaryStreamProcesses;
    public static HashSet<string> KnownStreamingApps => LiveStreamRules.KnownStreamingApps;
    public static HashSet<string> NeverTouchGamesAndAntiCheat => LiveStreamRules.NeverTouchGamesAndAntiCheat;

    private static readonly object _lock = new object();
    private static readonly Dictionary<int, SavedStreamProcessState> _tamed = new Dictionary<int, SavedStreamProcessState>();

    public static bool LiveModeActive { get; private set; }
    public static int TamedStreamProcessCount { get { lock (_lock) return _tamed.Count; } }
    public static int SilencedOthersCount { get; private set; }

    public static bool IsProcessProtectedFromLiveTweaks(string processName) =>
        LiveStreamRules.IsProcessProtectedFromLiveTweaks(processName);

    public static StreamCoreSplit ComputeCoreSplit(int totalLogicalCores) =>
        LiveStreamRules.ComputeCoreSplit(totalLogicalCores);

    public static LiveStreamRecommendations BuildRecommendations(string gpuName, int logicalCores, double ramGb) =>
        LiveStreamRules.BuildRecommendations(gpuName, logicalCores, ramGb);

    // ==================== HAGS (Hardware-Accelerated GPU Scheduling) ====================
    public static string ReadHagsState()
    {
        try
        {
            using (var k = Registry.LocalMachine.OpenSubKey(GraphicsDriversReg))
            {
                var v = k?.GetValue("HwSchMode");
                if (v == null) return "-";
                return Convert.ToString(v) ?? "-";
            }
        }
        catch { return "-"; }
    }

    public static bool IsHagsDisabled() => ReadHagsState() == "1";

    public static bool ExecuteElevatedHags(bool disableHags)
    {
        try
        {
            using (var k = Registry.LocalMachine.CreateSubKey(GraphicsDriversReg))
            {
                // 1 = Disabled (OBS official recommendation when stuttering), 2 = Enabled
                k.SetValue("HwSchMode", disableHags ? 1 : 2, RegistryValueKind.DWord);
            }
            return true;
        }
        catch { return false; }
    }

    // ==================== NETWORK QoS DSCP + USB/PCIe STABILITY ====================
    public static bool IsLiveQosActive()
    {
        try
        {
            using (var k = Registry.LocalMachine.OpenSubKey(QosLiveTikTokKey))
                return k != null && Convert.ToString(k.GetValue("DSCP Value")) == "46";
        }
        catch { return false; }
    }

    public static bool ExecuteElevatedLiveNetUsb(bool enable)
    {
        try
        {
            if (enable)
            {
                // Create native Windows QoS DSCP (EF=46) policies for TikTok LIVE Studio, OBS & Valorant packets
                WriteQosPolicy(QosLiveTikTokKey, "TikTok LIVE Studio.exe", "46");
                WriteQosPolicy(QosLiveObsKey, "obs64.exe", "46");
                WriteQosPolicy(QosLiveValorantKey, "VALORANT-Win64-Shipping.exe", "46");

                // Disable USB Selective Suspend & PCIe ASPM on active AC scheme (prevents mic/cam dropouts & NIC micro-stutter)
                var active = PowerEngine.GetActiveSchemeGuid();
                PowerEngine.WriteAcValue(active, Rules.SubUsbGuid, Rules.UsbSuspendGuid, 0);
                PowerEngine.WriteAcValue(active, Rules.SubPciExpressGuid, Rules.PcieAspmGuid, 0);
            }
            else
            {
                try { Registry.LocalMachine.DeleteSubKeyTree(QosLiveTikTokKey, false); } catch { }
                try { Registry.LocalMachine.DeleteSubKeyTree(QosLiveObsKey, false); } catch { }
                try { Registry.LocalMachine.DeleteSubKeyTree(QosLiveValorantKey, false); } catch { }
            }
            return true;
        }
        catch { return false; }
    }

    private static void WriteQosPolicy(string subKey, string appExeName, string dscp)
    {
        using (var k = Registry.LocalMachine.CreateSubKey(subKey))
        {
            k.SetValue("Version", "1.0", RegistryValueKind.String);
            k.SetValue("Application Name", appExeName, RegistryValueKind.String);
            k.SetValue("Protocol", "*", RegistryValueKind.String);
            k.SetValue("Local Port", "*", RegistryValueKind.String);
            k.SetValue("Local IP", "*", RegistryValueKind.String);
            k.SetValue("Local IP Prefix Length", "*", RegistryValueKind.String);
            k.SetValue("Remote Port", "*", RegistryValueKind.String);
            k.SetValue("Remote IP", "*", RegistryValueKind.String);
            k.SetValue("Remote IP Prefix Length", "*", RegistryValueKind.String);
            k.SetValue("DSCP Value", dscp, RegistryValueKind.String);
            k.SetValue("Throttle Rate", "-1", RegistryValueKind.String);
        }
    }

    // ==================== LIVE PROCESS DETECTION & SAFE CPU ISOLATION ====================
    public static List<string> DetectActiveStreamingApps()
    {
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (KnownStreamingApps.Contains(p.ProcessName))
                        found.Add(p.ProcessName);
                }
                catch { }
                finally { p.Dispose(); }
            }
        }
        catch { }
        return found.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_POWER_THROTTLING_STATE
    {
        public uint Version;
        public uint ControlMask;
        public uint StateMask;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessInformation(IntPtr hProcess, int ProcessInformationClass, ref PROCESS_POWER_THROTTLING_STATE ProcessInformation, uint ProcessInformationSize);

    private const int ProcessPowerThrottling = 4;
    private const uint PROCESS_POWER_THROTTLING_EXECUTION_SPEED = 0x1;

    private static bool TrySetEcoQoS(IntPtr handle, bool enable)
    {
        try
        {
            var st = new PROCESS_POWER_THROTTLING_STATE
            {
                Version = 1,
                ControlMask = PROCESS_POWER_THROTTLING_EXECUTION_SPEED,
                StateMask = enable ? PROCESS_POWER_THROTTLING_EXECUTION_SPEED : 0
            };
            return SetProcessInformation(handle, ProcessPowerThrottling, ref st, (uint)Marshal.SizeOf(typeof(PROCESS_POWER_THROTTLING_STATE)));
        }
        catch { return false; }
    }

    /// <summary>
    /// Isolates heavy streaming auxiliary processes (AISDK_server, TikTok LIVE Studio, obs-browser-page, etc.)
    /// to the last logical CPU cores and caps their priority so they never starve the game.
    /// 100% reversible when exiting Live Mode!
    /// </summary>
    public static int ApplyLiveCoreIsolation(bool tameAuxiliaries)
    {
        if (!tameAuxiliaries) return 0;
        var split = ComputeCoreSplit(Environment.ProcessorCount);
        IntPtr targetMask = new IntPtr(split.StreamAffinityMask);
        int newlyTamed = 0;

        try
        {
            var alivePids = new HashSet<int>();
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    alivePids.Add(p.Id);
                    string name = p.ProcessName;
                    if (IsProcessProtectedFromLiveTweaks(name)) continue;
                    if (!HeavyAuxiliaryStreamProcesses.Contains(name)) continue;

                    lock (_lock)
                    {
                        if (_tamed.ContainsKey(p.Id)) continue;
                    }

                    IntPtr origAff = p.ProcessorAffinity;
                    ProcessPriorityClass origPrio = p.PriorityClass;

                    // Pin to last logical cores
                    p.ProcessorAffinity = targetMask;

                    // Lower priority on AI/CEF helpers so they always yield to Valorant/game frames
                    bool lowerPrio = name.IndexOf("AISDK", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     name.IndexOf("browser", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     name.IndexOf("TikTok", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     name.IndexOf("Helper", StringComparison.OrdinalIgnoreCase) >= 0;

                    bool appliedEco = false;
                    if (lowerPrio)
                    {
                        p.PriorityClass = ProcessPriorityClass.BelowNormal;
                        if (name.IndexOf("AISDK", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            name.IndexOf("browser", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            appliedEco = TrySetEcoQoS(p.Handle, true);
                        }
                    }

                    lock (_lock)
                    {
                        _tamed[p.Id] = new SavedStreamProcessState
                        {
                            Pid = p.Id,
                            Name = name,
                            OriginalAffinity = origAff,
                            OriginalPriority = origPrio,
                            AppliedEcoQoS = appliedEco,
                            IsAuxiliary = true
                        };
                    }
                    newlyTamed++;
                }
                catch { }
                finally { p.Dispose(); }
            }

            // Prune exited processes from _tamed to prevent unbounded growth & PID reuse collisions
            lock (_lock)
            {
                var dead = _tamed.Keys.Where(id => !alivePids.Contains(id)).ToList();
                foreach (var id in dead) _tamed.Remove(id);
            }
        }
        catch { }

        return newlyTamed;
    }

    public static int RestoreAllStreamProcesses()
    {
        List<SavedStreamProcessState> snapshot;
        lock (_lock)
        {
            snapshot = _tamed.Values.ToList();
            _tamed.Clear();
        }

        int restored = 0;
        foreach (var st in snapshot)
        {
            try
            {
                using (var p = Process.GetProcessById(st.Pid))
                {
                    if (!string.Equals(p.ProcessName, st.Name, StringComparison.OrdinalIgnoreCase)) continue;
                    try { p.ProcessorAffinity = st.OriginalAffinity; } catch { }
                    try { p.PriorityClass = st.OriginalPriority; } catch { }
                    if (st.AppliedEcoQoS) TrySetEcoQoS(p.Handle, false);
                    restored++;
                }
            }
            catch { }
        }
        return restored;
    }

    /// <summary>
    /// Activates "Modo No Ar": applies safe CPU core isolation to streaming helpers, enables Game Mode,
    /// disables GameDVR (anti-double-encoder), silences unrelated background apps, and optionally trims RAM.
    /// </summary>
    public static (bool ok, string summary) ActivateLiveMode(bool tameAuxiliaries, bool silenceBackgroundAndRam, bool disableGameDvr)
    {
        int tamed = ApplyLiveCoreIsolation(tameAuxiliaries);

        // Keep Windows Game Mode ON (OBS official recommendation!)
        try { Engine.Change("gamemode_win", "1", "Modo Live: Modo de Jogo do Windows (Ativado)"); } catch { }

        // Disable GameDVR so Windows doesn't run a second background encoder
        if (disableGameDvr)
        {
            try { Engine.Change("debloat_gamedvr", "1", "Modo Live: Desativar GameDVR (Anti-Duplo Encoder)"); } catch { }
        }

        // Silence unrelated background apps (strictly excluding IgnitePro + games + anti-cheats + streaming apps!)
        int silenced = 0;
        if (silenceBackgroundAndRam)
        {
            var excludePids = new HashSet<int> { Process.GetCurrentProcess().Id };
            try
            {
                foreach (var p in Process.GetProcesses())
                {
                    try
                    {
                        if (KnownStreamingApps.Contains(p.ProcessName) || NeverTouchGamesAndAntiCheat.Contains(p.ProcessName))
                            excludePids.Add(p.Id);
                    }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
            catch { }

            silenced = ProcessManager.SilenceBackgroundAppsForGaming(excludePids);
            SilencedOthersCount = silenced;
            try { ProcessManager.TrimIdleUserWorkingSets(excludePids); } catch { }
        }

        LiveModeActive = true;
        var split = ComputeCoreSplit(Environment.ProcessorCount);
        string summary =
            $"Modo No Ar ativado! Núcleos 1–{split.GameCoreCount} preservados para o jogo e núcleos {split.GameCoreCount + 1}–{split.TotalLogicalCores} reservados para auxiliares da live.\n\n" +
            $"• Auxiliares de live isolados agora: {tamed} (monitoramento automático ativo para apps que abrirem depois)\n" +
            $"• Apps paralelos silenciados (EcoQoS): {silenced}\n" +
            "• 100% seguro com Riot Vanguard e anti-cheats (nenhum arquivo de jogo alterado).";
        return (true, summary);
    }

    public static (bool ok, string summary) DeactivateLiveMode()
    {
        int restoredStream = RestoreAllStreamProcesses();
        int restoredOthers = ProcessManager.RestoreAllModifiedProcesses();
        SilencedOthersCount = 0;
        LiveModeActive = false;
        return (true, $"Modo No Ar encerrado! Afinidade e prioridade restauradas em {restoredStream} processo(s) de live e {restoredOthers} app(s) em segundo plano.");
    }
}
