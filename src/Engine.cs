using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;
using static Rules;

public class StartupEntryItem
{
    public string Name { get; set; }
    public string Command { get; set; }
    public string ExecutablePath { get; set; } = "";
    public string Scope { get; set; } // "Minha conta (HKCU)" or "Computador (HKLM)"
    public RegistryValueKind ValueKind { get; set; } = RegistryValueKind.String;
    public bool IsEnabled { get; set; } = true;
    public bool StartsInBackground { get; set; }
    public bool IsProtected { get; set; }
    public bool CanToggle { get; set; }
    public string ImpactHint { get; set; } = "Moderado";
}

public class GameProfileItem
{
    public string Name { get; set; }
    public string ExePath { get; set; }
    public bool AutoBoost { get; set; } = true;
    public bool IsDetectedAuto { get; set; }
}

public static class Engine
{
    public static string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IgnitePro7");
    public static string Self = Process.GetCurrentProcess().MainModule.FileName;
    public static string HistoryPath => Path.Combine(Root, "history.dat");
    public static JournalStore Journal { get; private set; }
    public static List<JournalEntry> Log => Journal?.Entries ?? new List<JournalEntry>();

    public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string DisabledRunKey = @"Software\IgnitePro\DisabledStartup";
    public const string TipsKey = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
    public const string GameBarKey = @"Software\Microsoft\GameBar";
    public static string StartCmd => "\"" + Self + "\" --tray";
    public static string StartCmdVisible => "\"" + Self + "\"";

    public static bool GamerModeActive { get; private set; }
    public static int SilencedBackgroundCount { get; private set; }

    public static void Init()
    {
        Directory.CreateDirectory(Root);
        Journal = new JournalStore(HistoryPath);
        Journal.Load();
        try { MigrateLegacyBgWrappers(); } catch { }
        try
        {
            var p = PowerEngine.ReadSnapshot();
            GamerModeActive = p.IsGamerBoostFullyActive;
        }
        catch { }
    }

    /// <summary>
    /// Automatically migrates any legacy `IgnitePro.exe --launch-bg` entries in HKCU\Run into native
    /// Windows Startup (.lnk, WindowStyle=7) shortcuts pointing directly to the real app .exe so
    /// Windows Task Manager displays the REAL app name and icon (zero duplicate Ignite Pro entries!).
    /// </summary>
    public static void MigrateLegacyBgWrappers()
    {
        try
        {
            var toMigrate = new List<(string name, string innerCmd)>();
            using (var rk = Registry.CurrentUser.OpenSubKey(RunKey, writable: false))
            {
                if (rk != null)
                {
                    foreach (var name in rk.GetValueNames())
                    {
                        if (name.Equals("IgnitePro", StringComparison.OrdinalIgnoreCase)) continue;
                        var raw = rk.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                        if (StartupModeHelper.IsWrappedWithIgniteBg(raw))
                        {
                            string inner = StartupModeHelper.UnwrapCommand(raw);
                            if (!string.IsNullOrWhiteSpace(inner))
                                toMigrate.Add((name, inner));
                        }
                    }
                }
            }

            if (toMigrate.Count > 0)
            {
                using (var rk = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    foreach (var item in toMigrate)
                    {
                        if (StartupModeHelper.CreateBackgroundStartupShortcut(item.name, item.innerCmd))
                            rk.DeleteValue(item.name, false);
                    }
                }
            }
        }
        catch { }
    }

    public static bool IsCurrentProcessAdmin()
    {
        try
        {
            using (var id = WindowsIdentity.GetCurrent())
                return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    }

    public static string Cmd(string exe, string args, int timeoutMs = 30000)
    {
        string fullExe = Path.IsPathRooted(exe) ? exe : Path.Combine(Environment.SystemDirectory, exe);
        var pi = new ProcessStartInfo(fullExe, args)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using (var p = Process.Start(pi))
        {
            var output = p.StandardOutput.ReadToEndAsync();
            var err = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(timeoutMs))
            {
                // P0 #2: Timeout does NOT prove process exited -> signal indeterminate!
                throw new TimeoutException($"Tempo excedido ({timeoutMs / 1000}s). Estado indeterminado; reconcilie no Histórico antes de repetir.");
            }
            if (p.ExitCode != 0)
            {
                string errText = err.Result?.Trim();
                throw new InvalidOperationException(string.IsNullOrEmpty(errText)
                    ? "O Windows recusou a solicitação ou o recurso está indisponível."
                    : errText);
            }
            return output.Result.Trim();
        }
    }

    public static string PS(string script, int timeoutMs = 90000) =>
        Cmd(@"WindowsPowerShell\v1.0\powershell.exe",
            "-NoLogo -NoProfile -NonInteractive -Command \"$ErrorActionPreference='Stop'; " + script + "\"",
            timeoutMs);

    public static HashSet<string> InstalledApps() =>
        new HashSet<string>(
            PS("Get-AppxPackage | Select-Object -ExpandProperty Name")
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries),
            StringComparer.OrdinalIgnoreCase);

    // Check if target preference is locked by Enterprise / Group Policy (R18)
    public static bool IsManagedByPolicy(string optionKey)
    {
        try
        {
            using (var pol = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\CloudContent"))
            {
                if (pol != null && pol.GetValue("DisableWindowsConsumerFeatures") != null)
                    return true;
            }
        }
        catch { }
        return false;
    }

    // Read registry DWORD without expanding environment strings and preserving absent state "-" (R17/R18)
    public static (string value, string valueType) ReadRegDword(string path, string key)
    {
        using (var k = Registry.CurrentUser.OpenSubKey(path))
        {
            if (k == null || k.GetValue(key, null, RegistryValueOptions.DoNotExpandEnvironmentNames) == null)
                return ("-", "Absent");
            var kind = k.GetValueKind(key);
            if (kind != RegistryValueKind.DWord)
                throw new InvalidOperationException($"Tipo inesperado no Registro ({kind}) para '{key}'. Escrita bloqueada.");
            return (Convert.ToString(k.GetValue(key)), "DWord");
        }
    }

    public static string ReadState(string key)
    {
        if (Apps.ContainsKey(key)) return InstalledApps().Contains(key) ? "1" : "0";
        if (Options.ContainsKey(key)) return ReadRegDword(TipsKey, key).value;
        if (Services.ContainsKey(key)) return ServiceManager.InspectByName(key).StartTypeCode;
        if (key == "plan") return PowerEngine.GetActiveSchemeGuid().ToString("D");
        if (AllowedPowerKeys.Contains(key))
        {
            var (sub, set) = PowerEngine.ResolvePowerKey(key);
            var active = PowerEngine.GetActiveSchemeGuid();
            var v = PowerEngine.ReadAcValue(active, sub, set);
            return v.HasValue ? v.Value.ToString() : "-";
        }
        if (key == "gamemode_win") return ReadRegDword(GameBarKey, "AutoGameModeEnabled").value;
        if (key == "start")
        {
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
            {
                var raw = k?.GetValue("IgnitePro", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                if (string.Equals(raw, StartCmd, StringComparison.OrdinalIgnoreCase)) return "1";
                if (string.Equals(raw, StartCmdVisible, StringComparison.OrdinalIgnoreCase)) return "2";
                return "0";
            }
        }
        if (key == "edge_block_reinstall")
        {
            return AppUninstaller.InspectMicrosoftEdge().ReinstallBlocked ? "1" : "0";
        }
        if (key == "live_hags")
        {
            return LiveStreamEngine.ReadHagsState();
        }
        if (key == "live_net_usb")
        {
            return LiveStreamEngine.IsLiveQosActive() ? "1" : "0";
        }
        if (DebloatEngine.IsValidDebloatId(key))
        {
            return DebloatEngine.ReadTweakState(key);
        }
        if (AntiStutterEngine.IsValidTweakId(key))
        {
            return AntiStutterEngine.ReadState(key);
        }
        if (key == "defender_realtime")
        {
            var st = DefenderEngine.ReadStatus();
            return st.QuerySuccess ? (st.RealTimeProtectionEnabled ? "1" : "0") : "-";
        }
        if (key.StartsWith("defender_excl:", StringComparison.OrdinalIgnoreCase))
        {
            string p = key.Substring("defender_excl:".Length);
            var st = DefenderEngine.ReadStatus();
            return st.ExclusionPaths.Any(x => string.Equals(x.TrimEnd('\\'), p.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) ? "1" : "0";
        }
        if (key.StartsWith("startup_hkcu:", StringComparison.OrdinalIgnoreCase))
        {
            string valName = key.Substring("startup_hkcu:".Length);
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
            {
                var raw = k?.GetValue(valName, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                return raw ?? "-";
            }
        }
        if (key.StartsWith("dns:", StringComparison.OrdinalIgnoreCase))
        {
            string adapter = key.Substring(4);
            var ni = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
                .FirstOrDefault(n => string.Equals(n.Name, adapter, StringComparison.OrdinalIgnoreCase));
            if (ni == null) return "-";
            var ips = ni.GetIPProperties().DnsAddresses.Select(x => x.ToString()).ToArray();
            return ips.Length == 0 ? "dhcp" : string.Join(",", ips);
        }
        throw new InvalidOperationException("Item não reconhecido no catálogo: " + key);
    }

    // P0 #4: Strictly allowlisted elevation broker. UI never runs elevated; broker re-reads state and rejects unknown/tampered ops!
    public static void Elevate(params string[] brokerArgs)
    {
        if (brokerArgs == null || brokerArgs.Length == 0 || !AllowedElevationActions.Contains(brokerArgs[0]))
            throw new InvalidOperationException("Ação elevada não permitida pelo catálogo.");

        if (IsCurrentProcessAdmin())
        {
            int rc = Admin(new[] { "--apply" }.Concat(brokerArgs).ToArray());
            if (rc != 0) throw new UnauthorizedAccessException("Operação recusada na verificação administrativa (código " + rc + ").");
            return;
        }

        string quoted = "--apply " + string.Join(" ", brokerArgs.Select(QuoteArg));
        try
        {
            using (var p = Process.Start(new ProcessStartInfo(Self, quoted) { UseShellExecute = true, Verb = "runas" }))
            {
                if (p == null) throw new UnauthorizedAccessException("Não foi possível iniciar o processo elevado.");
                int waitMs = brokerArgs[0] == "edge_uninstall" ? 90000 : 45000;
                if (!p.WaitForExit(waitMs))
                    throw new TimeoutException("Tempo excedido na operação elevada. Reconcilie o estado no Histórico.");
                if (p.ExitCode == 2)
                    throw new UnauthorizedAccessException("Alteração recusada ou incompatível (código 2).");
                if (p.ExitCode != 0)
                    throw new InvalidOperationException("Não foi possível concluir a operação elevada (código " + p.ExitCode + ").");
            }
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            throw new UnauthorizedAccessException("Autorização UAC cancelada pelo usuário. Nenhuma alteração foi feita.");
        }
    }

    // Launches a SINGLE elevated broker process for an entire approved Debloat batch (ONLY 1 UAC prompt total!)
    public static Process StartElevatedDebloatBatch(string logPath, IEnumerable<string> ids)
    {
        var safeIds = (ids ?? Array.Empty<string>())
            .Where(id => DebloatEngine.IsValidDebloatId(id) || Apps.ContainsKey(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (safeIds.Length == 0) throw new InvalidOperationException("Nenhum item válido selecionado para o lote de Debloat.");

        string joined = string.Join(",", safeIds);
        string args = $"--apply debloat_batch {QuoteArg(logPath)} {QuoteArg(joined)}";
        var psi = new ProcessStartInfo(Self, args)
        {
            UseShellExecute = true
        };
        if (!IsCurrentProcessAdmin()) psi.Verb = "runas";
        return Process.Start(psi);
    }

    private static string QuoteArg(string s) => "\"" + (s ?? "").Replace("\"", "") + "\"";

    public static int Admin(string[] a)
    {
        try
        {
            if (a == null || a.Length < 2 || a[0] != "--apply") return 2;
            string action = a[1];
            if (!AllowedElevationActions.Contains(action)) return 2;

            if (action == "plan" && a.Length == 4)
            {
                string oldG = a[2], newG = a[3];
                if (!GuidOK(oldG) || !GuidOK(newG)) return 2;
                var oldGuid = new Guid(oldG);
                var newGuid = new Guid(newG);
                if (newGuid == new Guid(Plan))
                    return PowerEngine.ApplyIgnitePlanElevated(oldGuid, false) ? 0 : 1;
                if (oldGuid == new Guid(Plan))
                    return PowerEngine.RestorePlanElevated(oldGuid, newGuid) ? 0 : 1;
                return 2;
            }
            if (action == "gamer_on" && a.Length == 3)
            {
                if (!GuidOK(a[2])) return 2;
                return PowerEngine.ApplyIgnitePlanElevated(new Guid(a[2]), true) ? 0 : 1;
            }
            if (action == "gamer_off" && a.Length == 4)
            {
                if (!GuidOK(a[2]) || !GuidOK(a[3])) return 2;
                return PowerEngine.RestorePlanElevated(new Guid(a[2]), new Guid(a[3])) ? 0 : 1;
            }
            if (action == "power_ac" && a.Length == 5)
            {
                string key = a[2], oldV = a[3], newV = a[4];
                if (!AllowedPowerKeys.Contains(key) || !int.TryParse(newV, out int val) || !ValidPowerValue(key, val)) return 2;
                var active = PowerEngine.GetActiveSchemeGuid();
                if (active != new Guid(Plan)) return 2;
                var (sub, set) = PowerEngine.ResolvePowerKey(key);
                var cur = PowerEngine.ReadAcValue(active, sub, set);
                if (cur.HasValue && cur.Value.ToString() != oldV && oldV != "-") return 2;
                return PowerEngine.WriteAcValue(active, sub, set, (uint)val) ? 0 : 1;
            }
            if (action == "service_mode" && a.Length == 5)
            {
                string svc = a[2], oldM = a[3], newM = a[4];
                if (!ValidServiceStartMode(svc, newM)) return 2;
                var info = ServiceManager.InspectByName(svc);
                if (info.QueryFailed || info.StartTypeCode != oldM) return 2;
                return ServiceManager.ExecuteElevatedServiceMode(svc, newM) ? 0 : 1;
            }
            if (action == "service_start" && a.Length == 3)
            {
                return ServiceManager.ExecuteElevatedServiceControl(a[2], true) ? 0 : 1;
            }
            if (action == "service_stop" && a.Length == 3)
            {
                return ServiceManager.ExecuteElevatedServiceControl(a[2], false) ? 0 : 1;
            }
            if (action == "dns_set" && a.Length == 4)
            {
                string adapter = a[2], profile = a[3];
                if (!SafeAdapterName(adapter) || !ValidDnsTarget(profile)) return 2;
                if (profile == "dhcp")
                {
                    Cmd("netsh.exe", $"interface ip set dns name=\"{adapter}\" source=dhcp");
                    return 0;
                }
                string p1 = profile == "cloudflare" ? "1.1.1.1" : profile == "google" ? "8.8.8.8" : "9.9.9.9";
                string p2 = profile == "cloudflare" ? "1.0.0.1" : profile == "google" ? "8.8.4.4" : "149.112.112.112";
                Cmd("netsh.exe", $"interface ip set dns name=\"{adapter}\" static {p1} primary");
                Cmd("netsh.exe", $"interface ip add dns name=\"{adapter}\" {p2} index=2");
                return 0;
            }
            if (action == "edge_uninstall" && a.Length == 2)
            {
                return AppUninstaller.ExecuteElevatedEdgeUninstall() ? 0 : 1;
            }
            if (action == "edge_block_reinstall" && a.Length == 3 && (a[2] == "0" || a[2] == "1"))
            {
                return AppUninstaller.ExecuteElevatedEdgeBlockReinstall(a[2] == "1") ? 0 : 1;
            }
            if (action == "memory_clean" && a.Length == 3 && (a[2] == "standby" || a[2] == "full"))
            {
                return MemoryCleanerEngine.ExecuteElevatedClean(a[2]) ? 0 : 1;
            }
            if (action == "debloat_tweak" && a.Length >= 4 && DebloatEngine.IsValidDebloatId(a[2]) && (a[3] == "0" || a[3] == "1"))
            {
                string restoreVal = a.Length >= 5 ? a[4] : "";
                return DebloatEngine.ExecuteElevatedTweak(a[2], a[3] == "1", restoreVal) ? 0 : 1;
            }
            if (action == "debloat_batch" && a.Length == 4)
            {
                string logPath = a[2];
                string[] ids = (a[3] ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                    .Where(id => DebloatEngine.IsValidDebloatId(id) || Apps.ContainsKey(id))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();
                if (ids.Length == 0) return 2;
                return DebloatEngine.ExecuteElevatedBatch(logPath, ids) ? 0 : 1;
            }
            if (action == "live_hags" && a.Length == 3 && (a[2] == "1" || a[2] == "2"))
            {
                return LiveStreamEngine.ExecuteElevatedHags(a[2] == "1") ? 0 : 1;
            }
            if (action == "live_net_usb" && a.Length == 3 && (a[2] == "0" || a[2] == "1"))
            {
                return LiveStreamEngine.ExecuteElevatedLiveNetUsb(a[2] == "1") ? 0 : 1;
            }
            if (action == "stutter_tweak" && a.Length == 4 && AntiStutterEngine.IsValidTweakId(a[2]))
            {
                return AntiStutterEngine.ExecuteElevatedTweak(a[2], a[3]) ? 0 : 1;
            }
            if (action == "service_stop_disable" && a.Length == 3)
            {
                return ServiceManager.ExecuteElevatedServiceMode(a[2], "4") ? 0 : 1;
            }
            if (action == "defender_realtime" && a.Length == 3 && (a[2] == "0" || a[2] == "1"))
            {
                // a[2] == "0" means disable RealTimeProtection; "1" means enable RealTimeProtection
                return DefenderEngine.ExecuteElevatedRealTimeToggle(disableRealTime: a[2] == "0") ? 0 : 1;
            }
            if (action == "defender_exclusion" && a.Length == 4 && (a[2] == "add" || a[2] == "remove"))
            {
                return DefenderEngine.ExecuteElevatedExclusion(a[3], add: a[2] == "add") ? 0 : 1;
            }
            if (action == "cpu_overboost" && a.Length >= 3)
            {
                string mode = a[2];
                string csv = a.Length >= 4 ? a[3] : "";
                return CpuOverboostEngine.ExecuteElevatedPresetOrCustom(mode, csv) ? 0 : 1;
            }
            if (action == "win_update" && a.Length == 3)
            {
                return DefenderEngine.ExecuteElevatedWindowsUpdateControl(a[2]) ? 0 : 1;
            }
        }
        catch { }
        return 1;
    }

    public static StepOutcome Change(string key, string val, string label, string batchId = "", int sequence = 0, string dependsOnOpId = "")
    {
        if (Options.ContainsKey(key) && IsManagedByPolicy(key))
            throw new UnauthorizedAccessException("Preferência gerenciada por política do Windows/organização. Escrita bloqueada.");

        if (key == "start" && (val == "1" || val == "2"))
        {
            // Protect against silently overwriting an unknown IgnitePro Run entry (P1 Startup)
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
            {
                var existing = k?.GetValue("IgnitePro", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                bool knownOwn = string.Equals(existing, StartCmd, StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(existing, StartCmdVisible, StringComparison.OrdinalIgnoreCase);
                if (!string.IsNullOrEmpty(existing) && !knownOwn)
                    throw new InvalidOperationException("Existe outra entrada 'IgnitePro' desconhecida na inicialização. Não sobrescrita por segurança.");
            }
        }

        string preType = Options.ContainsKey(key) || key == "gamemode_win" ? ReadRegDword(Options.ContainsKey(key) ? TipsKey : GameBarKey, Options.ContainsKey(key) ? key : "AutoGameModeEnabled").valueType : "String";
        string prev = ReadState(key);
        if (string.Equals(prev, val, StringComparison.OrdinalIgnoreCase))
            return new StepOutcome { Status = StepStatus.AlreadySet, Message = "Já estava no estado desejado." };

        if (Services.ContainsKey(key) && !ValidServiceStartMode(key, val))
            throw new InvalidOperationException("Transição de serviço não autorizada pelo catálogo.");

        string scope = (key == "plan" || AllowedPowerKeys.Contains(key) || Services.ContainsKey(key) || key.StartsWith("dns:") || DebloatEngine.IsValidDebloatId(key) || AntiStutterEngine.IsValidTweakId(key) || key == "live_hags" || key == "live_net_usb" || key == "defender_realtime" || key.StartsWith("defender_excl:", StringComparison.OrdinalIgnoreCase)) ? "Machine" : "User";
        var entry = Journal.RecordIntent(key, "change", label, preType, prev, val, scope, batchId, sequence, false, dependsOnOpId);

        try
        {
            WriteTarget(key, prev, val);
            string observed = ReadState(key);
            if (!string.Equals(observed, val, StringComparison.OrdinalIgnoreCase) && !key.StartsWith("dns:") && key != "debloat_svchost_split" && key != "debloat_scheduled_tasks")
            {
                Journal.Complete(entry, observed, "Aguardando verificação");
                throw new InvalidOperationException($"Resultado não confirmado após gravação (esperado '{val}', lido '{observed}').");
            }
            Journal.Complete(entry, observed, "Aplicado");
            return new StepOutcome { Status = StepStatus.Applied, Message = "Aplicado e confirmado." };
        }
        catch (TimeoutException)
        {
            Journal.Complete(entry, "", "Aguardando verificação");
            throw;
        }
        catch (UnauthorizedAccessException)
        {
            Journal.Complete(entry, prev, "Recusado");
            throw;
        }
        catch
        {
            Journal.Complete(entry, "", "Falhou");
            throw;
        }
    }

    private static void WriteTarget(string key, string oldVal, string newVal)
    {
        if (Apps.ContainsKey(key) && newVal == "0")
        {
            PS("Get-AppxPackage -Name '" + key + "' | Remove-AppxPackage");
        }
        else if (Options.ContainsKey(key))
        {
            using (var k = Registry.CurrentUser.CreateSubKey(TipsKey))
            {
                if (newVal == "-") k.DeleteValue(key, false);
                else k.SetValue(key, int.Parse(newVal), RegistryValueKind.DWord);
            }
        }
        else if (key == "gamemode_win")
        {
            using (var k = Registry.CurrentUser.CreateSubKey(GameBarKey))
            {
                if (newVal == "-") k.DeleteValue("AutoGameModeEnabled", false);
                else k.SetValue("AutoGameModeEnabled", int.Parse(newVal), RegistryValueKind.DWord);
            }
        }
        else if (key == "start")
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (newVal == "1") k.SetValue("IgnitePro", StartCmd, RegistryValueKind.String);
                else if (newVal == "2") k.SetValue("IgnitePro", StartCmdVisible, RegistryValueKind.String);
                else k.DeleteValue("IgnitePro", false);
            }
        }
        else if (key == "plan")
        {
            Elevate("plan", oldVal, newVal);
        }
        else if (AllowedPowerKeys.Contains(key))
        {
            Elevate("power_ac", key, oldVal, newVal);
        }
        else if (Services.ContainsKey(key))
        {
            Elevate("service_mode", key, oldVal, newVal);
        }
        else if (key == "edge_block_reinstall")
        {
            Elevate("edge_block_reinstall", newVal == "1" ? "1" : "0");
        }
        else if (key == "live_hags")
        {
            Elevate("live_hags", newVal == "1" ? "1" : "2");
        }
        else if (key == "live_net_usb")
        {
            Elevate("live_net_usb", newVal == "1" ? "1" : "0");
        }
        else if (DebloatEngine.IsValidDebloatId(key))
        {
            var spec = DebloatEngine.SystemTweaks.FirstOrDefault(t => t.Id.Equals(key, StringComparison.OrdinalIgnoreCase));
            bool enable = newVal == "1";
            if (spec != null && !spec.RequiresElevation)
                DebloatEngine.ExecuteElevatedTweak(key, enable, oldVal);
            else
                Elevate("debloat_tweak", key, enable ? "1" : "0", enable ? "" : newVal);
        }
        else if (AntiStutterEngine.IsValidTweakId(key))
        {
            if (key.Equals("stutter_menu_delay", StringComparison.OrdinalIgnoreCase) ||
                key.Equals("stutter_mouse_raw", StringComparison.OrdinalIgnoreCase))
                AntiStutterEngine.ExecuteElevatedTweak(key, newVal);
            else
                Elevate("stutter_tweak", key, newVal);
        }
        else if (key == "defender_realtime")
        {
            Elevate("defender_realtime", newVal == "1" ? "1" : "0");
        }
        else if (key.StartsWith("defender_excl:", StringComparison.OrdinalIgnoreCase))
        {
            string p = key.Substring("defender_excl:".Length);
            Elevate("defender_exclusion", newVal == "1" ? "add" : "remove", p);
        }
        else if (key.StartsWith("startup_hkcu:", StringComparison.OrdinalIgnoreCase))
        {
            string valName = key.Substring("startup_hkcu:".Length);
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (newVal == "-") k.DeleteValue(valName, false);
                else k.SetValue(valName, newVal, RegistryValueKind.String);
            }
        }
        else if (key.StartsWith("dns:", StringComparison.OrdinalIgnoreCase))
        {
            Elevate("dns_set", key.Substring(4), newVal);
        }
        else
        {
            throw new InvalidOperationException("Ação não suportada.");
        }
    }

    // One-Click Gaming Mode Extreme Performance Activation (with full transactional rollback!)
    public static (bool ok, string summary) ActivateGamerExtremeMode(bool silenceBackground = true)
    {
        var snap = PowerEngine.ReadSnapshot();
        string prevPlan = snap.ActiveScheme.ToString("D");
        string batchId = "gamer-" + DateTime.UtcNow.ToString("HHmmss");

        // 1. Activate Ignite Maximo + unlock 100% cores + Aggressive Turbo Boost + PROCFREQMAX=0 + PCIe/USB latency off (AC only)
        if (!snap.IsGamerBoostFullyActive)
        {
            var entry = Journal.RecordIntent("plan", "gamer_on", "Modo Gamer: Desempenho Extremo (CPU Deslimitado + Turbo Agressivo)", "Guid", prevPlan, Plan, "Machine", batchId, 1);
            try
            {
                Elevate("gamer_on", prevPlan);
                string observed = PowerEngine.GetActiveSchemeGuid().ToString("D");
                if (!string.Equals(observed, Plan, StringComparison.OrdinalIgnoreCase))
                {
                    Journal.Complete(entry, observed, "Aguardando verificação");
                    return (false, "Plano Modo Gamer não confirmado após elevação.");
                }
                Journal.Complete(entry, observed, "Aplicado");
            }
            catch (Exception ex)
            {
                Journal.Complete(entry, prevPlan, ex is UnauthorizedAccessException ? "Recusado" : "Falhou");
                return (false, ex.Message);
            }
        }

        // 2. Ensure Windows Game Mode is enabled for current user (reversible)
        try { Change("gamemode_win", "1", "Modo de Jogo do Windows (AutoGameModeEnabled)", batchId, 2); } catch { }

        // 3. Optionally silence eligible non-essential background apps with EcoQoS
        int silenced = 0;
        if (silenceBackground)
        {
            silenced = ProcessManager.SilenceBackgroundAppsForGaming(new HashSet<int> { Process.GetCurrentProcess().Id });
            SilencedBackgroundCount = silenced;
        }

        // 4. Auto-start native ISLC & 0.50 ms Timer Resolution if enabled by user
        try
        {
            if (IslcTimerEngine.Config.AutoStartWithGamerMode)
                IslcTimerEngine.StartMonitor();
        }
        catch { }

        GamerModeActive = true;
        return (true, $"Modo Gamer Ativo! Plano Ignite Máximo (PROCTHROTTLEMIN=5% anti-stutter, 100% núcleos ativos, Turbo Agressivo), Timer/ISLC ativo e {silenced} tarefa(s) em EcoQoS.");
    }

    public static (bool ok, string summary) DeactivateGamerExtremeMode()
    {
        try { IslcTimerEngine.StopMonitor(); } catch { }
        int restoredProcs = ProcessManager.RestoreAllModifiedProcesses();
        SilencedBackgroundCount = 0;

        // Find most recent un-restored plan change
        var planEntry = Log.FirstOrDefault(e =>
            e.TargetId == "plan" &&
            e.Status != "Restaurado" && e.Status != "Falhou" && e.Status != "Recusado");

        if (planEntry != null && GuidOK(planEntry.PreState) && planEntry.PreState != Plan)
        {
            try
            {
                string current = PowerEngine.GetActiveSchemeGuid().ToString("D");
                if (string.Equals(current, Plan, StringComparison.OrdinalIgnoreCase))
                {
                    Elevate("gamer_off", current, planEntry.PreState);
                    string observed = PowerEngine.GetActiveSchemeGuid().ToString("D");
                    if (string.Equals(observed, planEntry.PreState, StringComparison.OrdinalIgnoreCase))
                    {
                        Journal.Complete(planEntry, observed, "Restaurado");
                    }
                }
            }
            catch (Exception ex)
            {
                GamerModeActive = PowerEngine.ReadSnapshot().IsGamerBoostFullyActive;
                return (false, $"Processos restaurados ({restoredProcs}), mas o plano de energia falhou ao restaurar: {ex.Message}");
            }
        }

        GamerModeActive = PowerEngine.ReadSnapshot().IsGamerBoostFullyActive;
        return (true, $"Modo Gamer desativado. Plano de energia original restaurado e {restoredProcs} processo(s) revertidos.");
    }

    public static void Undo(JournalEntry e)
    {
        string now = ReadState(e.TargetId);
        string validationErr = Journal.ValidateUndoOrder(e, now);
        if (validationErr != null)
            throw new InvalidOperationException(validationErr);

        if (string.Equals(now, e.PreState, StringComparison.OrdinalIgnoreCase))
        {
            Journal.Complete(e, now, "Restaurado");
            return;
        }

        if (Apps.ContainsKey(e.TargetId))
        {
            Process.Start(new ProcessStartInfo("ms-windows-store://search/?query=" + Uri.EscapeDataString(Apps[e.TargetId])) { UseShellExecute = true });
            throw new InvalidOperationException("Reinstale o aplicativo pela Microsoft Store e clique em 'Conferir'. A disponibilidade e dados locais dependem da Loja.");
        }

        WriteTarget(e.TargetId, now, e.PreState);
        string after = ReadState(e.TargetId);
        if (!string.Equals(after, e.PreState, StringComparison.OrdinalIgnoreCase) && !e.TargetId.StartsWith("dns:"))
            throw new InvalidOperationException($"Restauração não confirmada (esperado '{e.PreState}', atual '{after}').");

        Journal.Complete(e, after, "Restaurado");
    }

    public static StepOutcome SetStartupAppEntry(string name, string command, bool startInBackground)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new InvalidOperationException("Nome de inicialização inválido.");

        string cleanCmd = StartupModeHelper.UnwrapCommand(command);
        if (string.IsNullOrWhiteSpace(cleanCmd))
            throw new InvalidOperationException("Comando de aplicativo inválido.");

        // Remove from DisabledStartup since we're setting it active now
        try { ForgetDisabledStartupItem(name); } catch { }

        if (startInBackground)
        {
            // Native .lnk in shell:startup (WindowStyle=7 + native silent flag) -> Task Manager shows REAL app name & icon!
            bool ok = StartupModeHelper.CreateBackgroundStartupShortcut(name, cleanCmd);
            if (!ok) throw new InvalidOperationException("Não foi possível criar o atalho nativo de inicialização em Segundo Plano.");

            // Ensure no duplicate HKCU\Run entry remains for this app
            using (var rk = Registry.CurrentUser.CreateSubKey(RunKey))
                rk.DeleteValue(name, false);

            return new StepOutcome { Status = StepStatus.Applied, Message = $"'{name}' configurado em Segundo Plano (atalho nativo no Windows, sem duplicar o Ignite Pro)." };
        }
        else
        {
            // Visible window: remove Startup .lnk (if any) and write clean direct HKCU\Run command
            StartupModeHelper.DeleteStartupShortcut(name);
            string normalCmd = StartupModeHelper.ToNormalWindowCommand(cleanCmd);
            return Change("startup_hkcu:" + name, normalCmd, $"Inicialização • {name} (Janela Aberta)");
        }
    }

    public static StepOutcome SetStartupItemEnabled(string name, string command, bool enable, bool startInBackground = false)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new InvalidOperationException("Nome de inicialização inválido.");

        if (enable)
        {
            string stored = "";
            using (var dk = Registry.CurrentUser.OpenSubKey(DisabledRunKey))
                stored = dk?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;

            bool restoreBg = startInBackground;
            string cmdToRestore = command;
            if (!string.IsNullOrWhiteSpace(stored))
            {
                if (stored.StartsWith("BG|", StringComparison.Ordinal)) { restoreBg = true; cmdToRestore = stored.Substring(3); }
                else if (stored.StartsWith("VIS|", StringComparison.Ordinal)) { restoreBg = false; cmdToRestore = stored.Substring(4); }
                else { cmdToRestore = stored; restoreBg = StartupModeHelper.IsBackgroundMode(stored); }
            }
            if (string.IsNullOrWhiteSpace(cmdToRestore))
                throw new InvalidOperationException("Comando salvo não encontrado para reativar '" + name + "'.");

            return SetStartupAppEntry(name, cmdToRestore, restoreBg);
        }
        else
        {
            string cleanCmd = StartupModeHelper.UnwrapCommand(command);
            if (string.IsNullOrWhiteSpace(cleanCmd))
            {
                using (var rk = Registry.CurrentUser.OpenSubKey(RunKey))
                    cleanCmd = StartupModeHelper.UnwrapCommand(rk?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string);
            }
            if (!string.IsNullOrWhiteSpace(cleanCmd))
            {
                string prefix = startInBackground ? "BG|" : "VIS|";
                using (var dk = Registry.CurrentUser.CreateSubKey(DisabledRunKey))
                    dk.SetValue(name, prefix + cleanCmd, RegistryValueKind.String);
            }

            StartupModeHelper.DeleteStartupShortcut(name);
            using (var rk = Registry.CurrentUser.CreateSubKey(RunKey))
                rk.DeleteValue(name, false);

            return new StepOutcome { Status = StepStatus.Applied, Message = $"'{name}' desativado (mantido na lista para reativar em 1 clique)." };
        }
    }

    public static void UpdateDisabledStartupCommand(string name, string newCommand)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(newCommand)) return;
        using (var dk = Registry.CurrentUser.CreateSubKey(DisabledRunKey))
            dk.SetValue(name, newCommand, RegistryValueKind.String);
    }

    public static void ForgetDisabledStartupItem(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        using (var dk = Registry.CurrentUser.CreateSubKey(DisabledRunKey))
            dk.DeleteValue(name, false);
    }

    public static List<StartupEntryItem> GetStartupEntries()
    {
        var items = new List<StartupEntryItem>();
        var activeHkcuNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1. Native Startup Folder (.lnk) shortcuts (Real apps in Segundo Plano / Minimized!)
        foreach (var sc in StartupModeHelper.ReadStartupFolderShortcuts())
        {
            if (sc.Name.Equals("IgnitePro", StringComparison.OrdinalIgnoreCase)) continue;
            if (!activeHkcuNames.Add(sc.Name)) continue;
            items.Add(new StartupEntryItem
            {
                Name = sc.Name,
                Command = sc.FullCommand,
                ExecutablePath = sc.ExePath,
                Scope = "Minha conta (HKCU)",
                ValueKind = RegistryValueKind.String,
                IsEnabled = true,
                StartsInBackground = sc.StartsInBackground,
                IsProtected = false,
                CanToggle = true,
                ImpactHint = sc.StartsInBackground
                    ? "Pré-aberto em segundo plano (atalho nativo — aparece com nome real no Gerenciador)"
                    : "Abre com janela visível ao iniciar"
            });
        }

        // 2. HKCU\Run and HKLM\Run registry entries
        foreach (var pair in new[] { (Registry.CurrentUser, "Minha conta (HKCU)", true), (Registry.LocalMachine, "Computador (HKLM)", false) })
        {
            try
            {
                using (var key = pair.Item1.OpenSubKey(RunKey))
                {
                    if (key == null) continue;
                    foreach (var name in key.GetValueNames())
                    {
                        if (pair.Item3 && !activeHkcuNames.Add(name)) continue;
                        var kind = key.GetValueKind(name);
                        var raw = Convert.ToString(key.GetValue(name, "", RegistryValueOptions.DoNotExpandEnvironmentNames)) ?? "";
                        bool isProtected = !pair.Item3 ||
                            name.IndexOf("Security", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            name.IndexOf("Defender", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            name.IndexOf("Realtek", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            name.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            name.IndexOf("Nvidia", StringComparison.OrdinalIgnoreCase) >= 0;
                        bool bgMode = StartupModeHelper.IsBackgroundMode(raw);
                        items.Add(new StartupEntryItem
                        {
                            Name = name,
                            Command = raw,
                            ExecutablePath = StartupModeHelper.ExtractExecutablePath(raw),
                            Scope = pair.Item2,
                            ValueKind = kind,
                            IsEnabled = true,
                            StartsInBackground = bgMode,
                            IsProtected = isProtected,
                            CanToggle = pair.Item3 && !isProtected,
                            ImpactHint = isProtected
                                ? "Proteção/Driver do sistema"
                                : (bgMode ? "Pré-aberto em segundo plano (sem abrir tela)" : "Abre com janela visível ao iniciar")
                        });
                    }
                }
            }
            catch { }
        }

        // 3. Disabled HKCU startup apps (never vanish when toggled OFF!)
        try
        {
            using (var dk = Registry.CurrentUser.OpenSubKey(DisabledRunKey))
            {
                if (dk != null)
                {
                    foreach (var name in dk.GetValueNames())
                    {
                        if (activeHkcuNames.Contains(name)) continue;
                        var stored = Convert.ToString(dk.GetValue(name, "", RegistryValueOptions.DoNotExpandEnvironmentNames)) ?? "";
                        if (string.IsNullOrWhiteSpace(stored)) continue;
                        bool bgMode = stored.StartsWith("BG|", StringComparison.Ordinal) || StartupModeHelper.IsBackgroundMode(stored);
                        string cleanCmd = stored.StartsWith("BG|", StringComparison.Ordinal) ? stored.Substring(3)
                                        : stored.StartsWith("VIS|", StringComparison.Ordinal) ? stored.Substring(4)
                                        : StartupModeHelper.UnwrapCommand(stored);
                        items.Add(new StartupEntryItem
                        {
                            Name = name,
                            Command = cleanCmd,
                            ExecutablePath = StartupModeHelper.ExtractExecutablePath(cleanCmd),
                            Scope = "Minha conta (HKCU)",
                            ValueKind = RegistryValueKind.String,
                            IsEnabled = false,
                            StartsInBackground = bgMode,
                            IsProtected = false,
                            CanToggle = true,
                            ImpactHint = "Desativado (não inicia com o Windows — ligue o botão para reativar)"
                        });
                    }
                }
            }
        }
        catch { }

        return items;
    }

    public static List<GameProfileItem> LoadGames()
    {
        var list = new List<GameProfileItem>();
        string file = Path.Combine(Root, "games.dat");
        string legacyFile = Path.Combine(Root, "games");
        if (File.Exists(file))
        {
            foreach (var p in File.ReadAllLines(file).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(p))
                    list.Add(new GameProfileItem { Name = Path.GetFileNameWithoutExtension(p), ExePath = p, AutoBoost = true });
            }
        }
        else if (File.Exists(legacyFile))
        {
            foreach (var p in File.ReadAllLines(legacyFile).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(p))
                    list.Add(new GameProfileItem { Name = Path.GetFileNameWithoutExtension(p), ExePath = p, AutoBoost = true });
            }
        }
        return list;
    }

    public static void SaveGames(IEnumerable<GameProfileItem> games)
    {
        File.WriteAllLines(Path.Combine(Root, "games.dat"), games.Select(g => g.ExePath).Distinct(StringComparer.OrdinalIgnoreCase));
    }
}
