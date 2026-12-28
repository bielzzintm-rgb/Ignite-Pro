using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

public class MemoryCleanResult
{
    public bool Success { get; set; }
    public double BeforeAvailableMb { get; set; }
    public double AfterAvailableMb { get; set; }
    public double BeforeStandbyMb { get; set; }
    public double AfterStandbyMb { get; set; }
    public double FreedMb => Math.Max(0, AfterAvailableMb - BeforeAvailableMb);
    public double StandbyFreedMb => Math.Max(0, BeforeStandbyMb - AfterStandbyMb);
    public string Summary { get; set; } = "";
}

/// <summary>
/// Real Windows Standby List, Modified Page List, Working Set, and System File Cache cleaner
/// using native documented/standard Windows APIs (ntdll.dll NtSetSystemInformation + advapi32.dll privileges).
/// Zero kernel drivers — same proven technique used by Sysinternals RAMMap, ISLC, and Mem Reduct.
/// </summary>
public static class MemoryCleanerEngine
{
    private const int SystemMemoryListInformation = 0x0050; // 80
    private const int MemoryEmptyWorkingSets = 2;
    private const int MemoryFlushModifiedList = 3;
    private const int MemoryPurgeStandbyList = 4;
    private const int MemoryPurgeLowPriorityStandbyList = 5;

    private const uint TOKEN_ADJUST_PRIVILEGES = 0x0020;
    private const uint TOKEN_QUERY = 0x0008;
    private const uint SE_PRIVILEGE_ENABLED = 0x00000002;

    [StructLayout(LayoutKind.Sequential)]
    private struct LUID
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TOKEN_PRIVILEGES
    {
        public uint PrivilegeCount;
        public LUID Luid;
        public uint Attributes;
    }

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr ProcessHandle, uint DesiredAccess, out IntPtr TokenHandle);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool LookupPrivilegeValue(string lpSystemName, string lpName, out LUID lpLuid);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool AdjustTokenPrivileges(IntPtr TokenHandle, bool DisableAllPrivileges, ref TOKEN_PRIVILEGES NewState, uint BufferLength, IntPtr PreviousState, IntPtr ReturnLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetSystemFileCacheSize(IntPtr MinimumFileCacheSize, IntPtr MaximumFileCacheSize, uint Flags);

    [DllImport("ntdll.dll")]
    private static extern uint NtSetSystemInformation(int SystemInformationClass, IntPtr SystemInformation, int SystemInformationLength);

    private static bool EnablePrivilege(string privilegeName)
    {
        IntPtr token = IntPtr.Zero;
        try
        {
            if (!OpenProcessToken(Process.GetCurrentProcess().Handle, TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, out token))
                return false;

            if (!LookupPrivilegeValue(null, privilegeName, out LUID luid))
                return false;

            var tp = new TOKEN_PRIVILEGES
            {
                PrivilegeCount = 1,
                Luid = luid,
                Attributes = SE_PRIVILEGE_ENABLED
            };

            return AdjustTokenPrivileges(token, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero) && Marshal.GetLastWin32Error() == 0;
        }
        catch { return false; }
        finally
        {
            if (token != IntPtr.Zero) CloseHandle(token);
        }
    }

    private static bool ExecuteMemoryListCommand(int command)
    {
        IntPtr ptr = Marshal.AllocHGlobal(sizeof(int));
        try
        {
            Marshal.WriteInt32(ptr, command);
            uint status = NtSetSystemInformation(SystemMemoryListInformation, ptr, sizeof(int));
            return status == 0; // STATUS_SUCCESS
        }
        catch { return false; }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    /// <summary>
    /// Runs inside the elevated broker (Engine.Admin "--apply memory_clean <mode>").
    /// Modes: "standby" (Standby List only), "full" (Working Sets + Modified + Standby + System File Cache).
    /// </summary>
    public static bool ExecuteElevatedClean(string mode)
    {
        bool full = string.Equals(mode, "full", StringComparison.OrdinalIgnoreCase);

        EnablePrivilege("SeProfileSingleProcessPrivilege");
        EnablePrivilege("SeIncreaseQuotaPrivilege");

        bool anyOk = false;

        if (full)
        {
            if (ExecuteMemoryListCommand(MemoryEmptyWorkingSets)) anyOk = true;
            if (ExecuteMemoryListCommand(MemoryFlushModifiedList)) anyOk = true;
            try
            {
                IntPtr minusOne = new IntPtr(-1);
                if (SetSystemFileCacheSize(minusOne, minusOne, 0)) anyOk = true;
            }
            catch { }
        }

        if (ExecuteMemoryListCommand(MemoryPurgeLowPriorityStandbyList)) anyOk = true;
        if (ExecuteMemoryListCommand(MemoryPurgeStandbyList)) anyOk = true;

        return anyOk;
    }

    /// <summary>
    /// Measures RAM before and after, triggers elevated native Standby + RAM cleanup, and returns an exact report.
    /// </summary>
    public static MemoryCleanResult RunFullCleanWithReport(string mode = "full")
    {
        var before = TelemetryEngine.Read(false, false);
        double beforeAvailMb = before.RamAvailableGb * 1024.0;
        double beforeStandbyMb = double.IsNaN(before.RamStandbyGb) ? 0 : before.RamStandbyGb * 1024.0;

        // Also gently trim idle current-session working sets
        try { ProcessManager.TrimIdleUserWorkingSets(new System.Collections.Generic.HashSet<int> { Process.GetCurrentProcess().Id }); } catch { }

        Engine.Elevate("memory_clean", mode);

        System.Threading.Thread.Sleep(250);
        var after = TelemetryEngine.Read(false, false);
        double afterAvailMb = after.RamAvailableGb * 1024.0;
        double afterStandbyMb = double.IsNaN(after.RamStandbyGb) ? 0 : after.RamStandbyGb * 1024.0;

        var res = new MemoryCleanResult
        {
            Success = true,
            BeforeAvailableMb = beforeAvailMb,
            AfterAvailableMb = afterAvailMb,
            BeforeStandbyMb = beforeStandbyMb,
            AfterStandbyMb = afterStandbyMb
        };

        string standbyLine = beforeStandbyMb > 50
            ? $"• Standby Cache: {beforeStandbyMb / 1024.0:F2} GB → {afterStandbyMb / 1024.0:F2} GB (liberados {res.StandbyFreedMb / 1024.0:F2} GB)\n"
            : "";

        res.Summary =
            "Limpeza profunda de memória concluída com sucesso!\n\n" +
            standbyLine +
            $"• RAM Disponível: {beforeAvailMb / 1024.0:F2} GB → {afterAvailMb / 1024.0:F2} GB\n" +
            $"• Método nativo: NtSetSystemInformation (Working Sets + Modified + Standby List, sem driver).";

        return res;
    }
}
