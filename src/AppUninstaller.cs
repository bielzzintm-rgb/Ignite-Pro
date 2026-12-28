using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

public class InstalledAppItem
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Publisher { get; set; } = "";
    public string Version { get; set; } = "";
    public string Kind { get; set; } = "Desktop"; // "Edge", "UWP", "Desktop"
    public string Scope { get; set; } = "Computador";
    public string UninstallCommand { get; set; } = "";
    public string SizeLabel { get; set; } = "";
    public bool IsProtected { get; set; }
    public string ProtectionReason { get; set; } = "";
    public bool IsMicrosoftEdge => Kind == "Edge";
}

public class EdgeStatusInfo
{
    public bool IsInstalled { get; set; }
    public string Version { get; set; } = "Não instalado";
    public string SetupExePath { get; set; } = "";
    public bool WebView2Present { get; set; }
    public bool ReinstallBlocked { get; set; }
}

public static class AppUninstaller
{
    private static readonly HashSet<string> ProtectedUwpPrefixes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Microsoft.WindowsStore",
        "Microsoft.DesktopAppInstaller",
        "Microsoft.StorePurchaseApp",
        "Microsoft.VCLibs",
        "Microsoft.UI.Xaml",
        "Microsoft.NET.",
        "Microsoft.WindowsAppRuntime",
        "Microsoft.SecHealthUI",
        "Microsoft.Windows.ShellExperienceHost",
        "Microsoft.Windows.StartMenuExperienceHost",
        "Microsoft.Windows.Search",
        "Microsoft.AAD.BrokerPlugin",
        "Microsoft.AccountsControl",
        "Microsoft.Win32WebViewHost",
        "Microsoft.MicrosoftEdgeDevToolsClient",
        "Windows.CBSPreview",
        "windows.immersivecontrolpanel"
    };

    private static readonly string[] ProtectedDesktopKeywords =
    {
        "WebView2", "Visual C++", ".NET", "Ignite Pro", "AMD Software", "AMD Chipset",
        "NVIDIA Graphics", "Intel Graphics", "Realtek Audio", "Windows SDK", "DirectX"
    };

    public static bool IsProtectedUwpPackage(string pkgName)
    {
        if (string.IsNullOrWhiteSpace(pkgName)) return true;
        foreach (var p in ProtectedUwpPrefixes)
        {
            if (pkgName.StartsWith(p, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    public static bool IsProtectedDesktopApp(string displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName)) return true;
        foreach (var kw in ProtectedDesktopKeywords)
        {
            if (displayName.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        }
        return false;
    }

    public static EdgeStatusInfo InspectMicrosoftEdge()
    {
        var info = new EdgeStatusInfo();
        string[] roots =
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\Edge\Application"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Microsoft\Edge\Application")
        };

        foreach (var root in roots)
        {
            if (!Directory.Exists(root)) continue;
            try
            {
                foreach (var dir in Directory.GetDirectories(root).OrderByDescending(d => d))
                {
                    string folder = Path.GetFileName(dir);
                    if (!Regex.IsMatch(folder, @"^\d+\.\d+\.\d+\.\d+$")) continue;
                    string setup = Path.Combine(dir, @"Installer\setup.exe");
                    if (File.Exists(setup))
                    {
                        info.IsInstalled = true;
                        info.Version = folder;
                        info.SetupExePath = setup;
                        break;
                    }
                }
            }
            catch { }
            if (info.IsInstalled) break;
        }

        // Check WebView2 Runtime presence (always preserved!)
        try
        {
            string wvPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\EdgeWebView\Application");
            info.WebView2Present = Directory.Exists(wvPath);
        }
        catch { }

        // Check EdgeUpdate reinstall block policy
        try
        {
            using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\EdgeUpdate"))
            {
                if (k != null && Convert.ToInt32(k.GetValue("InstallDefault", 1)) == 0)
                    info.ReinstallBlocked = true;
            }
        }
        catch { }

        return info;
    }

    // Strict validation ensuring ONLY official Microsoft Edge setup.exe can ever be invoked by elevated broker!
    public static bool IsValidOfficialEdgeSetupPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return false;
        string full = Path.GetFullPath(path);
        string pf86 = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
        string pf64 = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
        bool underOfficial =
            full.StartsWith(Path.Combine(pf86, @"Microsoft\Edge\Application\"), StringComparison.OrdinalIgnoreCase) ||
            full.StartsWith(Path.Combine(pf64, @"Microsoft\Edge\Application\"), StringComparison.OrdinalIgnoreCase);
        return underOfficial && full.EndsWith(@"\Installer\setup.exe", StringComparison.OrdinalIgnoreCase);
    }

    public static List<InstalledAppItem> DiscoverAllApps()
    {
        var list = new List<InstalledAppItem>();

        // 1. Microsoft Edge dedicated item
        var edge = InspectMicrosoftEdge();
        if (edge.IsInstalled)
        {
            list.Add(new InstalledAppItem
            {
                Id = "Microsoft.Edge.Browser",
                Name = "Microsoft Edge",
                Publisher = "Microsoft Corporation",
                Version = edge.Version,
                Kind = "Edge",
                Scope = "Sistema (WebView2 preservado)",
                UninstallCommand = edge.SetupExePath,
                SizeLabel = "Navegador",
                IsProtected = false
            });
        }

        // 2. Win32 / Desktop Applications (HKLM 64, HKLM WOW6432, HKCU)
        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hives = new[]
        {
            (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", "Computador (x64)"),
            (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall", "Computador (x86)"),
            (Registry.CurrentUser,  @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", "Minha conta")
        };

        foreach (var (hive, subPath, scope) in hives)
        {
            try
            {
                using (var root = hive.OpenSubKey(subPath))
                {
                    if (root == null) continue;
                    foreach (var subName in root.GetSubKeyNames())
                    {
                        try
                        {
                            using (var k = root.OpenSubKey(subName))
                            {
                                if (k == null) continue;
                                if (Convert.ToInt32(k.GetValue("SystemComponent", 0)) == 1) continue;
                                string name = Convert.ToString(k.GetValue("DisplayName"))?.Trim();
                                if (string.IsNullOrWhiteSpace(name)) continue;
                                if (name.Equals("Microsoft Edge", StringComparison.OrdinalIgnoreCase)) continue; // handled above
                                if (name.StartsWith("KB", StringComparison.OrdinalIgnoreCase) && name.Length < 12) continue;

                                string uninst = Convert.ToString(k.GetValue("UninstallString"))?.Trim();
                                if (string.IsNullOrWhiteSpace(uninst)) continue;

                                if (!seenNames.Add(name + "|" + scope)) continue;

                                long sizeKb = 0;
                                try { sizeKb = Convert.ToInt64(k.GetValue("EstimatedSize", 0)); } catch { }
                                bool prot = IsProtectedDesktopApp(name);
                                list.Add(new InstalledAppItem
                                {
                                    Id = "win32:" + subName,
                                    Name = name,
                                    Publisher = Convert.ToString(k.GetValue("Publisher"))?.Trim() ?? "",
                                    Version = Convert.ToString(k.GetValue("DisplayVersion"))?.Trim() ?? "",
                                    Kind = "Desktop",
                                    Scope = scope,
                                    UninstallCommand = uninst,
                                    SizeLabel = sizeKb > 1024 ? $"{sizeKb / 1024.0:F0} MB" : sizeKb > 0 ? $"{sizeKb} KB" : "",
                                    IsProtected = prot,
                                    ProtectionReason = prot ? "Componente essencial/runtime ou driver protegido." : ""
                                });
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        // 3. UWP / Microsoft Store Applications
        try
        {
            string raw = Engine.PS("Get-AppxPackage | Where-Object { (-not $_.IsFramework) -and (-not $_.NonRemovable) } | ForEach-Object { $_.Name + '|' + $_.Version + '|' + $_.Publisher }", 30000);
            foreach (var line in raw.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = line.Split('|');
                if (parts.Length < 2) continue;
                string pkg = parts[0].Trim();
                if (string.IsNullOrWhiteSpace(pkg)) continue;
                bool prot = IsProtectedUwpPackage(pkg);
                string friendly = Rules.Apps.TryGetValue(pkg, out var f) ? $"{f} ({pkg})" : pkg;
                list.Add(new InstalledAppItem
                {
                    Id = pkg,
                    Name = friendly,
                    Publisher = parts.Length >= 3 ? ShortenPublisher(parts[2]) : "Microsoft Store",
                    Version = parts[1].Trim(),
                    Kind = "UWP",
                    Scope = "Microsoft Store (UWP)",
                    UninstallCommand = pkg,
                    SizeLabel = "App UWP",
                    IsProtected = prot,
                    ProtectionReason = prot ? "Pacote essencial da Loja/Sistema protegido." : ""
                });
            }
        }
        catch { }

        return list
            .OrderBy(a => a.Kind == "Edge" ? 0 : a.IsProtected ? 2 : 1)
            .ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string ShortenPublisher(string pub)
    {
        if (string.IsNullOrWhiteSpace(pub)) return "";
        var m = Regex.Match(pub, @"CN=([^,]+)");
        return m.Success ? m.Groups[1].Value.Trim() : pub;
    }

    // Elevated broker action: Official Microsoft Edge uninstall preserving WebView2 Runtime!
    public static bool ExecuteElevatedEdgeUninstall()
    {
        var edge = InspectMicrosoftEdge();
        if (!edge.IsInstalled || !IsValidOfficialEdgeSetupPath(edge.SetupExePath))
            return false;

        // Gracefully close running Edge processes so setup.exe isn't file-locked
        foreach (var pname in new[] { "msedge", "msedgewebview2_skip_no", "MicrosoftEdgeUpdate" })
        {
            if (pname == "msedgewebview2_skip_no") continue; // Explicitly NEVER touch WebView2!
            foreach (var p in Process.GetProcessesByName(pname))
            {
                try { p.Kill(); p.WaitForExit(3000); } catch { }
                finally { p.Dispose(); }
            }
        }

        // Run official Edge Installer with force-uninstall (preserves independent WebView2 Runtime)
        var pi = new ProcessStartInfo(edge.SetupExePath, "--uninstall --system-level --verbose-logging --force-uninstall")
        {
            UseShellExecute = false,
            CreateNoWindow = true
        };
        using (var p = Process.Start(pi))
        {
            if (p != null) p.WaitForExit(60000);
        }

        // Also remove Microsoft.MicrosoftEdge.Stable Appx wrapper if present on Windows 11 24H2+/EEA
        try
        {
            Engine.PS("Get-AppxPackage -Name 'Microsoft.MicrosoftEdge.Stable' -ErrorAction SilentlyContinue | Remove-AppxPackage -ErrorAction SilentlyContinue", 30000);
        }
        catch { }

        // Re-verify Edge browser executable removal
        var after = InspectMicrosoftEdge();
        return !after.IsInstalled;
    }

    public static bool ExecuteElevatedEdgeBlockReinstall(bool block)
    {
        try
        {
            using (var k = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Policies\Microsoft\EdgeUpdate"))
            {
                if (k == null) return false;
                if (block) k.SetValue("InstallDefault", 0, RegistryValueKind.DWord);
                else k.DeleteValue("InstallDefault", false);
                return true;
            }
        }
        catch { return false; }
    }

    // Safe Win32 uninstaller launcher (parses executable + args cleanly, never passes arbitrary cmd.exe shell strings)
    public static (bool ok, string message) LaunchWin32Uninstaller(InstalledAppItem app)
    {
        if (app == null || app.IsProtected || string.IsNullOrWhiteSpace(app.UninstallCommand))
            return (false, "Aplicativo protegido ou sem desinstalador oficial registrado.");

        string cmd = app.UninstallCommand.Trim();
        try
        {
            string exe, args;
            if (cmd.StartsWith("\""))
            {
                int close = cmd.IndexOf('"', 1);
                if (close < 0) return (false, "Comando de desinstalação malformado.");
                exe = cmd.Substring(1, close - 1);
                args = cmd.Substring(close + 1).Trim();
            }
            else
            {
                int sp = cmd.IndexOf(' ');
                if (sp < 0) { exe = cmd; args = ""; }
                else { exe = cmd.Substring(0, sp); args = cmd.Substring(sp + 1).Trim(); }
            }

            // Convert MsiExec /I to /X for uninstall if registered with /I
            if (exe.IndexOf("msiexec", StringComparison.OrdinalIgnoreCase) >= 0)
                args = Regex.Replace(args, @"/I\b", "/X", RegexOptions.IgnoreCase);

            Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true });
            return (true, $"Desinstalador oficial de '{app.Name}' iniciado. Conclua as instruções na tela do programa e atualize a lista.");
        }
        catch (Exception ex)
        {
            return (false, "Não foi possível iniciar o desinstalador oficial: " + ex.Message);
        }
    }

    public static (bool ok, string message) UninstallUwpPackage(InstalledAppItem app)
    {
        if (app == null || app.IsProtected || IsProtectedUwpPackage(app.Id))
            return (false, "Pacote protegido do Windows. Desinstalação bloqueada.");

        if (!Regex.IsMatch(app.Id, @"^[A-Za-z0-9._\-]+$"))
            return (false, "Identificador de pacote inválido.");

        try
        {
            Engine.PS($"Get-AppxPackage -Name '{app.Id}' | Remove-AppxPackage", 60000);
            var entry = Engine.Journal.RecordIntent("app:" + app.Id, "uninstall_uwp", "Remover App UWP • " + app.Name, "String", "1", "0", "User", "", 0, irreversible: false);
            Engine.Journal.Complete(entry, "0", "Aplicado");
            return (true, $"Aplicativo '{app.Name}' removido da sua conta.");
        }
        catch (Exception ex)
        {
            return (false, "Falha ao remover aplicativo UWP: " + ex.Message);
        }
    }
}
