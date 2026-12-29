using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;

/// <summary>
/// Manages "Segundo Plano (Pré-aberto)" vs "Janela Aberta (Normal)" startup launch modes for ANY Windows app.
/// - Background mode wraps the command with `IgnitePro.exe --launch-bg "<exe>" [args]` (zero UAC, exits right after launch).
/// - On Windows login, `--launch-bg` appends known native silent flags when supported AND softly minimizes any
///   newly created visible window (SW_SHOWMINNOACTIVE) so the app stays pre-opened in the background without popping up.
/// </summary>
public static class StartupModeHelper
{
    public const string BgLaunchArg = "--launch-bg";

    private static readonly string[] KnownBackgroundTokens =
    {
        "--launch-bg",
        "--tray",
        "--start-minimized",
        "--minimized",
        "--minimize-to-tray",
        "--background",
        "--launch-background",
        "--no-startup-window",
        "-silent",
        "-startintray",
        "-minimized",
        "-background",
        "/minimized",
        "/background",
        "/silent"
    };

    private static readonly Dictionary<string, string> NativeSilentFlagsByExe =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["steam.exe"] = "-silent",
            ["discord.exe"] = "--start-minimized",
            ["spotify.exe"] = "--minimized",
            ["obs64.exe"] = "--minimize-to-tray",
            ["obs32.exe"] = "--minimize-to-tray",
            ["telegram.exe"] = "-startintray",
            ["epicgameslauncher.exe"] = "-silent",
            ["lghub.exe"] = "--background",
            ["lghub_system_tray.exe"] = "--background",
            ["chrome.exe"] = "--no-startup-window",
            ["brave.exe"] = "--no-startup-window",
            ["msedge.exe"] = "--no-startup-window",
            ["opera.exe"] = "--no-startup-window",
            ["riotclientservices.exe"] = "--launch-background",
            ["battle.net.exe"] = "--exec=\"minimize\"",
            ["ignitepro.exe"] = "--tray"
        };

    private static readonly Regex WrapperRegex = new Regex(
        @"^\s*(?:""[^""]*""|\S+)\s+--launch-bg\s+(?<inner>.+)$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex StripSilentFlagsRegex = new Regex(
        @"(?i)(?:^|\s)(?:--tray|--start-minimized|--minimized|--minimize-to-tray|--background|--launch-background|--no-startup-window|-silent|-startintray|-minimized|-background|/minimized|/background|/silent)(?=\s|$)",
        RegexOptions.Compiled);

    public static bool IsWrappedWithIgniteBg(string commandLine) =>
        !string.IsNullOrWhiteSpace(commandLine) && WrapperRegex.IsMatch(commandLine);

    public static bool IsBackgroundMode(string commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine)) return false;
        if (IsWrappedWithIgniteBg(commandLine)) return true;

        foreach (var tok in KnownBackgroundTokens)
        {
            if (Regex.IsMatch(commandLine, @"(?i)(?:^|\s)" + Regex.Escape(tok) + @"(?=\s|$)"))
                return true;
        }
        return false;
    }

    public static string UnwrapCommand(string commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine)) return "";
        string current = commandLine.Trim();
        // Defensively unwrap even if accidentally nested
        for (int i = 0; i < 3; i++)
        {
            var m = WrapperRegex.Match(current);
            if (!m.Success) break;
            current = m.Groups["inner"].Value.Trim();
        }
        return current;
    }

    public static string ToBackgroundCommand(string commandLine, string igniteExePath)
    {
        string inner = UnwrapCommand(commandLine);
        if (string.IsNullOrWhiteSpace(inner)) return "";
        string self = (igniteExePath ?? "").Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(self)) return inner;
        return $"\"{self}\" {BgLaunchArg} {inner}";
    }

    public static string ToNormalWindowCommand(string commandLine)
    {
        string inner = UnwrapCommand(commandLine);
        if (string.IsNullOrWhiteSpace(inner)) return "";
        string cleaned = StripSilentFlagsRegex.Replace(inner, " ");
        cleaned = Regex.Replace(cleaned, @"\s{2,}", " ").Trim();
        return cleaned;
    }

    /// <summary>
    /// Extracts the real target .exe path (unwrapping --launch-bg first so icons and labels always match the real app).
    /// </summary>
    public static string ExtractExecutablePath(string commandLine)
    {
        string inner = UnwrapCommand(commandLine);
        if (string.IsNullOrWhiteSpace(inner)) return "";

        if (inner.StartsWith("\""))
        {
            int endQuote = inner.IndexOf('"', 1);
            if (endQuote > 1) return inner.Substring(1, endQuote - 1).Trim();
        }

        int exeIdx = inner.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exeIdx > 0)
            return inner.Substring(0, exeIdx + 4).Trim().Trim('"');

        int sp = inner.IndexOf(' ');
        return (sp > 0 ? inner.Substring(0, sp) : inner).Trim().Trim('"');
    }

    public static (string exePath, string args) SplitExecutableAndArgs(string commandLine)
    {
        string inner = UnwrapCommand(commandLine);
        if (string.IsNullOrWhiteSpace(inner)) return ("", "");

        if (inner.StartsWith("\""))
        {
            int endQuote = inner.IndexOf('"', 1);
            if (endQuote > 1)
                return (inner.Substring(1, endQuote - 1).Trim(), inner.Substring(endQuote + 1).Trim());
        }

        int exeIdx = inner.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exeIdx > 0)
            return (inner.Substring(0, exeIdx + 4).Trim().Trim('"'), inner.Substring(exeIdx + 4).Trim());

        int sp = inner.IndexOf(' ');
        if (sp > 0)
            return (inner.Substring(0, sp).Trim().Trim('"'), inner.Substring(sp + 1).Trim());

        return (inner.Trim().Trim('"'), "");
    }

    public static string AppendNativeSilentFlag(string exePath, string existingArgs)
    {
        string args = (existingArgs ?? "").Trim();
        if (string.IsNullOrWhiteSpace(exePath)) return args;
        string fileName = Path.GetFileName(exePath);
        if (NativeSilentFlagsByExe.TryGetValue(fileName, out string nativeFlag) &&
            args.IndexOf(nativeFlag, StringComparison.OrdinalIgnoreCase) < 0)
        {
            return string.IsNullOrWhiteSpace(args) ? nativeFlag : (args + " " + nativeFlag);
        }
        return args;
    }

    public static string StartupFolderPath => Environment.GetFolderPath(Environment.SpecialFolder.Startup);

    public static string SanitizeShortcutName(string name)
    {
        string s = Regex.Replace((name ?? "App").Trim(), @"[\\/:*?""<>|]", "").Trim();
        return string.IsNullOrWhiteSpace(s) ? "AppInicializacao" : s;
    }

    public static string GetStartupShortcutPath(string name) =>
        Path.Combine(StartupFolderPath, SanitizeShortcutName(name) + ".lnk");

    /// <summary>
    /// Creates a native Windows Startup folder .lnk pointing DIRECTLY to the real app .exe with
    /// WindowStyle = 7 (SW_SHOWMINNOACTIVE / Minimized) + native silent flag if supported.
    /// Windows Task Manager displays the REAL app name, icon, and publisher — NEVER Ignite Pro!
    /// </summary>
    public static bool CreateBackgroundStartupShortcut(string name, string commandLine)
    {
        var (exePath, rawArgs) = SplitExecutableAndArgs(commandLine);
        if (string.IsNullOrWhiteSpace(exePath)) return false;

        string finalArgs = AppendNativeSilentFlag(exePath, rawArgs);
        string lnkPath = GetStartupShortcutPath(name);
        Directory.CreateDirectory(StartupFolderPath);

        Type shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType == null) return false;
        dynamic shell = null;
        try
        {
            shell = Activator.CreateInstance(shellType);
            dynamic sc = shell.CreateShortcut(lnkPath);
            sc.TargetPath = exePath;
            sc.Arguments = finalArgs;
            sc.WorkingDirectory = Path.GetDirectoryName(exePath) ?? "";
            sc.WindowStyle = 7; // SW_SHOWMINNOACTIVE (starts minimized in background natively!)
            sc.Description = name;
            sc.Save();
            return true;
        }
        catch { return false; }
        finally
        {
            if (shell != null) { try { Marshal.ReleaseComObject(shell); } catch { } }
        }
    }

    public static void DeleteStartupShortcut(string name)
    {
        try
        {
            string lnkPath = GetStartupShortcutPath(name);
            if (File.Exists(lnkPath)) File.Delete(lnkPath);
        }
        catch { }
    }

    public class StartupShortcutInfo
    {
        public string Name { get; set; } = "";
        public string ExePath { get; set; } = "";
        public string Arguments { get; set; } = "";
        public int WindowStyle { get; set; } = 1;
        public string FullCommand => string.IsNullOrWhiteSpace(Arguments) ? $"\"{ExePath}\"" : $"\"{ExePath}\" {Arguments}";
        public bool StartsInBackground => WindowStyle == 7 || IsBackgroundMode(FullCommand);
    }

    public static List<StartupShortcutInfo> ReadStartupFolderShortcuts()
    {
        var list = new List<StartupShortcutInfo>();
        try
        {
            string dir = StartupFolderPath;
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return list;
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return list;

            dynamic shell = Activator.CreateInstance(shellType);
            try
            {
                foreach (var lnk in Directory.GetFiles(dir, "*.lnk"))
                {
                    try
                    {
                        dynamic sc = shell.CreateShortcut(lnk);
                        string target = Convert.ToString(sc.TargetPath) ?? "";
                        string args = Convert.ToString(sc.Arguments) ?? "";
                        int ws = 1;
                        try { ws = Convert.ToInt32(sc.WindowStyle); } catch { }
                        if (string.IsNullOrWhiteSpace(target)) continue;

                        list.Add(new StartupShortcutInfo
                        {
                            Name = Path.GetFileNameWithoutExtension(lnk),
                            ExePath = target,
                            Arguments = args.Trim(),
                            WindowStyle = ws
                        });
                    }
                    catch { }
                }
            }
            finally
            {
                if (shell != null) { try { Marshal.ReleaseComObject(shell); } catch { } }
            }
        }
        catch { }
        return list;
    }

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    private static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);

    private const int SW_SHOWMINNOACTIVE = 7;

    /// <summary>
    /// Executes `IgnitePro.exe --launch-bg "<exe>" [args...]` to launch an app pre-opened in the background
    /// without popping up its main window on screen. Exits automatically in seconds.
    /// </summary>
    public static int RunBackgroundLauncher(string[] args)
    {
        try
        {
            if (args == null || args.Length < 2) return 0;

            string targetExe = (args[1] ?? "").Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(targetExe) || !File.Exists(targetExe))
                return 0;

            var extraArgs = new List<string>();
            for (int i = 2; i < args.Length; i++)
            {
                string a = args[i] ?? "";
                if (string.IsNullOrWhiteSpace(a)) continue;
                extraArgs.Add(a.Contains(" ") && !a.StartsWith("\"") ? $"\"{a}\"" : a);
            }

            string fileName = Path.GetFileName(targetExe);
            string joinedArgs = string.Join(" ", extraArgs);

            // Inject native silent flag if known for this app and not already supplied
            if (NativeSilentFlagsByExe.TryGetValue(fileName, out string nativeFlag) &&
                joinedArgs.IndexOf(nativeFlag, StringComparison.OrdinalIgnoreCase) < 0)
            {
                joinedArgs = string.IsNullOrWhiteSpace(joinedArgs) ? nativeFlag : (joinedArgs + " " + nativeFlag);
            }

            // Record existing PIDs for the same process name so we only minimize newly spawned windows
            string procNameNoExt = Path.GetFileNameWithoutExtension(targetExe);
            var preExistingPids = new HashSet<int>();
            try
            {
                foreach (var p in Process.GetProcessesByName(procNameNoExt))
                {
                    try { preExistingPids.Add(p.Id); } catch { }
                    finally { p.Dispose(); }
                }
            }
            catch { }

            var psi = new ProcessStartInfo
            {
                FileName = targetExe,
                Arguments = joinedArgs,
                WorkingDirectory = Path.GetDirectoryName(targetExe) ?? "",
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Minimized
            };

            Process launched = null;
            try { launched = Process.Start(psi); }
            catch { return 0; }

            int rootPid = 0;
            try { if (launched != null) rootPid = launched.Id; } catch { }

            // Watch up to 7 seconds for the initial window to appear and softly minimize it (without stealing focus)
            bool minimizedAtLeastOnce = false;
            int quietTicksAfterMinimize = 0;
            var sw = Stopwatch.StartNew();

            while (sw.ElapsedMilliseconds < 7000)
            {
                Thread.Sleep(150);

                var targetPids = new HashSet<int>();
                if (rootPid > 0) targetPids.Add(rootPid);

                try
                {
                    foreach (var p in Process.GetProcessesByName(procNameNoExt))
                    {
                        try
                        {
                            if (!preExistingPids.Contains(p.Id))
                                targetPids.Add(p.Id);
                        }
                        catch { }
                        finally { p.Dispose(); }
                    }
                }
                catch { }

                bool foundVisibleThisTick = false;
                if (targetPids.Count > 0)
                {
                    EnumWindows((hWnd, lParam) =>
                    {
                        try
                        {
                            if (!IsWindowVisible(hWnd) || IsIconic(hWnd)) return true;
                            GetWindowThreadProcessId(hWnd, out uint pid);
                            if (targetPids.Contains((int)pid))
                            {
                                ShowWindowAsync(hWnd, SW_SHOWMINNOACTIVE);
                                foundVisibleThisTick = true;
                                minimizedAtLeastOnce = true;
                            }
                        }
                        catch { }
                        return true;
                    }, IntPtr.Zero);
                }

                if (minimizedAtLeastOnce)
                {
                    if (foundVisibleThisTick) quietTicksAfterMinimize = 0;
                    else quietTicksAfterMinimize++;
                    // Wait 1.2s after minimizing in case a splash screen hands off to a main window, then exit cleanly
                    if (quietTicksAfterMinimize >= 8) break;
                }
            }

            try { launched?.Dispose(); } catch { }
            return 0;
        }
        catch
        {
            return 0;
        }
    }
}
