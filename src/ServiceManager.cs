using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using Microsoft.Win32;

public class ServiceInfoItem
{
    public string ServiceName { get; set; }
    public string DisplayName { get; set; }
    public string Description { get; set; } = "";
    public string StatusText { get; set; } = "Desconhecido";
    public ServiceControllerStatus? Status { get; set; }
    public string StartTypeCode { get; set; } = "-"; // 2=Auto, 3=Manual, 4=Disabled
    public string StartTypeLabel { get; set; } = "Desconhecido";
    public bool DelayedAutoStart { get; set; }
    public int TriggerCount { get; set; }
    public bool IsPerUser { get; set; }
    public string BinaryPath { get; set; } = "";
    public List<string> DependsOn { get; set; } = new List<string>();
    public List<string> Dependents { get; set; } = new List<string>();
    public bool HasActiveDependents { get; set; }
    public bool QueryFailed { get; set; }
    public string QueryError { get; set; } = "";
    public bool IsProtected { get; set; }
    public bool IsHomologated { get; set; }
    public bool CanModifyStartMode { get; set; }
    public bool CanStart { get; set; }
    public bool CanStop { get; set; }
    public string ImpactText { get; set; } = "";
    public string BlockReason { get; set; } = "";
    public string Category { get; set; } = "Sistema";
}

public static class ServiceManager
{
    private const uint SC_MANAGER_CONNECT = 0x0001;
    private const uint SERVICE_QUERY_CONFIG = 0x0001;
    private const uint SERVICE_CONFIG_DESCRIPTION = 1;
    private const uint SERVICE_CONFIG_DELAYED_AUTO_START_INFO = 3;
    private const uint SERVICE_CONFIG_TRIGGER_INFO = 8;

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr OpenSCManager(string machineName, string databaseName, uint dwAccess);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr OpenService(IntPtr hSCManager, string lpServiceName, uint dwDesiredAccess);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool CloseServiceHandle(IntPtr hSCObject);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryServiceConfig(IntPtr hService, IntPtr lpServiceConfig, uint cbBufSize, out uint pcbBytesNeeded);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryServiceConfig2(IntPtr hService, uint dwInfoLevel, IntPtr lpBuffer, uint cbBufSize, out uint pcbBytesNeeded);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct QUERY_SERVICE_CONFIG
    {
        public uint dwServiceType;
        public uint dwStartType;
        public uint dwErrorControl;
        public IntPtr lpBinaryPathName;
        public IntPtr lpLoadOrderGroup;
        public uint dwTagId;
        public IntPtr lpDependencies;
        public IntPtr lpServiceStartName;
        public IntPtr lpDisplayName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SERVICE_DELAYED_AUTO_START_INFO
    {
        [MarshalAs(UnmanagedType.Bool)]
        public bool fDelayedAutostart;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SERVICE_TRIGGER_INFO
    {
        public uint cTriggers;
        public IntPtr pTriggers;
        public IntPtr pReserved;
    }

    public static List<ServiceInfoItem> DiscoverAll()
    {
        var list = new List<ServiceInfoItem>();
        IntPtr scm = OpenSCManager(null, null, SC_MANAGER_CONNECT);

        try
        {
            ServiceController[] all;
            try
            {
                all = ServiceController.GetServices();
            }
            catch (Exception ex)
            {
                list.Add(new ServiceInfoItem
                {
                    ServiceName = "SCM",
                    DisplayName = "Gerenciador de Controle de Serviços indisponível",
                    QueryFailed = true,
                    QueryError = ex.Message,
                    IsProtected = true,
                    BlockReason = "Erro ao consultar SCM: " + ex.Message
                });
                return list;
            }

            foreach (var sc in all.OrderByDescending(s => Rules.Services.ContainsKey(s.ServiceName)).ThenBy(s => s.DisplayName))
            {
                var item = InspectSingle(scm, sc);
                list.Add(item);
                sc.Dispose();
            }
        }
        finally
        {
            if (scm != IntPtr.Zero) CloseServiceHandle(scm);
        }

        return list;
    }

    public static ServiceInfoItem InspectByName(string serviceName)
    {
        IntPtr scm = OpenSCManager(null, null, SC_MANAGER_CONNECT);
        try
        {
            using (var sc = new ServiceController(serviceName))
            {
                return InspectSingle(scm, sc);
            }
        }
        catch (Exception ex)
        {
            return new ServiceInfoItem
            {
                ServiceName = serviceName,
                DisplayName = Rules.Services.TryGetValue(serviceName, out var lbl) ? lbl : serviceName,
                QueryFailed = true,
                QueryError = ex.Message,
                IsProtected = true,
                BlockReason = "Serviço ausente ou sem permissão de leitura: " + ex.Message
            };
        }
        finally
        {
            if (scm != IntPtr.Zero) CloseServiceHandle(scm);
        }
    }

    private static ServiceInfoItem InspectSingle(IntPtr scm, ServiceController sc)
    {
        var item = new ServiceInfoItem
        {
            ServiceName = sc.ServiceName,
            DisplayName = sc.DisplayName,
            IsProtected = Rules.IsProtectedService(sc.ServiceName),
            IsHomologated = Rules.Services.ContainsKey(sc.ServiceName),
            Category = Categorize(sc.ServiceName, sc.DisplayName)
        };

        if (Rules.ServiceImpacts.TryGetValue(sc.ServiceName, out var knownImpact))
            item.ImpactText = knownImpact;
        else
            item.ImpactText = "Serviço do sistema ou de terceiros em modo somente leitura até homologação.";

        try
        {
            item.Status = sc.Status;
            item.StatusText = TranslateStatus(sc.Status);
            var depsOn = sc.ServicesDependedOn;
            if (depsOn != null)
            {
                foreach (var dep in depsOn)
                {
                    try { item.DependsOn.Add(dep.ServiceName); }
                    finally { try { dep.Dispose(); } catch { } }
                }
            }
            var depSvcs = sc.DependentServices;
            if (depSvcs != null)
            {
                foreach (var d in depSvcs)
                {
                    try
                    {
                        item.Dependents.Add(d.ServiceName);
                        try
                        {
                            if (d.Status != ServiceControllerStatus.Stopped) item.HasActiveDependents = true;
                        }
                        catch { item.HasActiveDependents = true; }
                    }
                    finally { try { d.Dispose(); } catch { } }
                }
            }
        }
        catch (Exception ex)
        {
            item.QueryFailed = true;
            item.QueryError = ex.Message;
        }

        // Read detailed SCM config (StartType, DelayedAutoStart, Triggers, Per-User, Description)
        if (scm != IntPtr.Zero)
        {
            IntPtr hSvc = OpenService(scm, sc.ServiceName, SERVICE_QUERY_CONFIG);
            if (hSvc != IntPtr.Zero)
            {
                try
                {
                    QueryConfigDetails(hSvc, item);
                }
                finally
                {
                    CloseServiceHandle(hSvc);
                }
            }
            else
            {
                int err = Marshal.GetLastWin32Error();
                if (err == 5) // Access Denied
                {
                    item.QueryFailed = true;
                    item.QueryError = "Acesso negado ao consultar configuração detalhada (SCM).";
                }
            }
        }

        // Fallback to Registry Start value if SCM didn't populate StartTypeCode
        if (item.StartTypeCode == "-")
        {
            try
            {
                using (var reg = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + sc.ServiceName))
                {
                    if (reg != null)
                    {
                        item.StartTypeCode = Convert.ToString(reg.GetValue("Start")) ?? "-";
                        if (reg.GetValue("DelayedAutostart") is int d && d == 1) item.DelayedAutoStart = true;
                    }
                }
            }
            catch { item.QueryFailed = true; }
        }

        item.StartTypeLabel = TranslateStartType(item.StartTypeCode, item.DelayedAutoStart);
        EvaluatePermissions(item);
        return item;
    }

    private static void QueryConfigDetails(IntPtr hSvc, ServiceInfoItem item)
    {
        uint needed = 0;
        QueryServiceConfig(hSvc, IntPtr.Zero, 0, out needed);
        if (needed > 0 && needed < 65536)
        {
            IntPtr buf = Marshal.AllocHGlobal((int)needed);
            try
            {
                if (QueryServiceConfig(hSvc, buf, needed, out _))
                {
                    var cfg = Marshal.PtrToStructure<QUERY_SERVICE_CONFIG>(buf);
                    item.StartTypeCode = cfg.dwStartType.ToString();
                    item.BinaryPath = cfg.lpBinaryPathName != IntPtr.Zero ? Marshal.PtrToStringUni(cfg.lpBinaryPathName) : "";
                    // 0x50 = SERVICE_USER_OWN_PROCESS | SERVICE_USER_SHARE_PROCESS
                    item.IsPerUser = (cfg.dwServiceType & 0x50) != 0;
                }
            }
            finally { Marshal.FreeHGlobal(buf); }
        }

        // Delayed Auto-Start
        needed = 0;
        QueryServiceConfig2(hSvc, SERVICE_CONFIG_DELAYED_AUTO_START_INFO, IntPtr.Zero, 0, out needed);
        if (needed > 0 && needed < 4096)
        {
            IntPtr buf = Marshal.AllocHGlobal((int)needed);
            try
            {
                if (QueryServiceConfig2(hSvc, SERVICE_CONFIG_DELAYED_AUTO_START_INFO, buf, needed, out _))
                {
                    var info = Marshal.PtrToStructure<SERVICE_DELAYED_AUTO_START_INFO>(buf);
                    item.DelayedAutoStart = info.fDelayedAutostart;
                }
            }
            finally { Marshal.FreeHGlobal(buf); }
        }

        // Trigger info
        needed = 0;
        QueryServiceConfig2(hSvc, SERVICE_CONFIG_TRIGGER_INFO, IntPtr.Zero, 0, out needed);
        if (needed > 0 && needed < 65536)
        {
            IntPtr buf = Marshal.AllocHGlobal((int)needed);
            try
            {
                if (QueryServiceConfig2(hSvc, SERVICE_CONFIG_TRIGGER_INFO, buf, needed, out _))
                {
                    var trg = Marshal.PtrToStructure<SERVICE_TRIGGER_INFO>(buf);
                    item.TriggerCount = (int)trg.cTriggers;
                }
            }
            finally { Marshal.FreeHGlobal(buf); }
        }

        // Description
        needed = 0;
        QueryServiceConfig2(hSvc, SERVICE_CONFIG_DESCRIPTION, IntPtr.Zero, 0, out needed);
        if (needed > 0 && needed < 32768)
        {
            IntPtr buf = Marshal.AllocHGlobal((int)needed);
            try
            {
                if (QueryServiceConfig2(hSvc, SERVICE_CONFIG_DESCRIPTION, buf, needed, out _))
                {
                    IntPtr strPtr = Marshal.ReadIntPtr(buf);
                    if (strPtr != IntPtr.Zero) item.Description = Marshal.PtrToStringUni(strPtr) ?? "";
                }
            }
            finally { Marshal.FreeHGlobal(buf); }
        }
    }

    private static void EvaluatePermissions(ServiceInfoItem item)
    {
        if (item.QueryFailed)
        {
            item.BlockReason = "Consulta incompleta ou sem permissão. Escrita bloqueada por segurança.";
            return;
        }
        if (item.IsProtected)
        {
            item.BlockReason = "Serviço essencial ou protegido do Windows/segurança/anti-cheat.";
            return;
        }
        if (!item.IsHomologated)
        {
            item.BlockReason = "Somente leitura — serviço não homologado para alteração automática.";
            return;
        }
        if (item.IsPerUser)
        {
            item.BlockReason = "Serviço por usuário (per-user). Escrita bloqueada.";
            return;
        }
        if (item.Dependents.Count > 0)
        {
            item.BlockReason = $"Possui {item.Dependents.Count} dependente(s): {string.Join(", ", item.Dependents)}.";
            return;
        }
        if (item.Status == ServiceControllerStatus.StartPending || item.Status == ServiceControllerStatus.StopPending)
        {
            item.BlockReason = "Serviço em estado transitório. Aguarde concluir e releia.";
            return;
        }

        // Homologated, not protected, no active dependents, clean query
        item.CanStart = item.Status == ServiceControllerStatus.Stopped && item.StartTypeCode != "4";
        item.CanStop = item.Status == ServiceControllerStatus.Running && !item.HasActiveDependents;
        // v9.0: Allow 1-click Disable/Manual even if Running (stops gracefully first when no active dependents!)
        item.CanModifyStartMode = !item.HasActiveDependents && (item.StartTypeCode == "2" || item.StartTypeCode == "3" || item.StartTypeCode == "4");

        if (!item.CanModifyStartMode && item.HasActiveDependents)
            item.BlockReason = "Possui serviços dependentes ativos no momento.";
    }

    public static bool ExecuteElevatedServiceMode(string serviceName, string targetStartMode, bool preserveDelayedAutoStart = false)
    {
        if (!Rules.ValidServiceStartMode(serviceName, targetStartMode)) return false;
        var current = InspectByName(serviceName);
        if (current.QueryFailed || current.IsProtected || current.HasActiveDependents) return false;

        // If stopping/disabling a currently running optional service, stop it gracefully first!
        if (targetStartMode == "4" && current.Status == ServiceControllerStatus.Running)
        {
            try { ExecuteElevatedServiceControl(serviceName, false); } catch { }
        }

        string scMode = targetStartMode == "3" ? "demand" : targetStartMode == "4" ? "disabled" : (preserveDelayedAutoStart ? "delayed-auto" : "auto");
        Engine.Cmd("sc.exe", $"config \"{serviceName}\" start= {scMode}");

        var after = InspectByName(serviceName);
        return !after.QueryFailed && after.StartTypeCode == targetStartMode;
    }

    public static bool ExecuteElevatedServiceControl(string serviceName, bool start)
    {
        if (!Rules.Services.ContainsKey(serviceName) || Rules.IsProtectedService(serviceName)) return false;
        var current = InspectByName(serviceName);
        if (current.QueryFailed || current.IsProtected) return false;

        using (var sc = new ServiceController(serviceName))
        {
            if (start)
            {
                if (sc.Status == ServiceControllerStatus.Running) return true;
                sc.Start();
                sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(15));
                sc.Refresh();
                return sc.Status == ServiceControllerStatus.Running;
            }
            else
            {
                if (current.Dependents.Count > 0) return false; // Never cascade stop
                if (sc.Status == ServiceControllerStatus.Stopped) return true;
                if (!sc.CanStop) return false;
                sc.Stop();
                sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15));
                sc.Refresh();
                return sc.Status == ServiceControllerStatus.Stopped;
            }
        }
    }

    private static string TranslateStatus(ServiceControllerStatus st)
    {
        switch (st)
        {
            case ServiceControllerStatus.Running: return "Em execução";
            case ServiceControllerStatus.Stopped: return "Parado";
            case ServiceControllerStatus.Paused: return "Pausado";
            case ServiceControllerStatus.StartPending: return "Iniciando…";
            case ServiceControllerStatus.StopPending: return "Parando…";
            default: return st.ToString();
        }
    }

    private static string TranslateStartType(string code, bool delayed)
    {
        switch (code)
        {
            case "2": return delayed ? "Automático (Atrasado)" : "Automático";
            case "3": return "Manual";
            case "4": return "Desativado";
            default: return "Indisponível";
        }
    }

    private static string Categorize(string name, string display)
    {
        string s = (name + " " + display).ToLowerInvariant();
        if (s.Contains("xbox") || s.Contains("gaming")) return "Xbox / Jogos";
        if (s.Contains("spool") || s.Contains("print") || s.Contains("fax")) return "Impressão / Fax";
        if (s.Contains("bth") || s.Contains("bluetooth")) return "Bluetooth";
        if (s.Contains("defend") || s.Contains("security") || s.Contains("firewall") || s.Contains("mpssvc")) return "Segurança";
        if (s.Contains("audio") || s.Contains("media") || s.Contains("wmp")) return "Mídia / Áudio";
        if (s.Contains("map")) return "Mapas";
        if (s.Contains("net") || s.Contains("dhcp") || s.Contains("dns") || s.Contains("wlan")) return "Rede";
        if (s.Contains("search") || s.Contains("index")) return "Busca";
        return "Sistema";
    }
}
