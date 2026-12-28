using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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
    public string IconSourcePath { get; set; } = "";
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
    public string BrowserExePath { get; set; } = "";
    public bool WebView2Present { get; set; }
    public bool ReinstallBlocked { get; set; }
}

// Native Windows App Logo Extractor (Win32 DisplayIcon/EXE/ICO + UWP AppxManifest PNG) with zero GDI leaks!
public static class AppIconExtractor
{
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ExtractIconEx(string lpszFile, int nIconIndex, IntPtr[] phiconLarge, IntPtr[] phiconSmall, uint nIcons);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private static readonly ConcurrentDictionary<string, ImageSource> Cache = new ConcurrentDictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
    private static readonly ImageSource MissingSentinel = new DrawingImage();

    static AppIconExtractor() { MissingSentinel.Freeze(); }

    public static ImageSource GetIcon(string iconSpec)
    {
        if (string.IsNullOrWhiteSpace(iconSpec)) return null;
        string key = iconSpec.Trim();
        var cached = Cache.GetOrAdd(key, LoadIconUncached);
        return ReferenceEquals(cached, MissingSentinel) ? null : cached;
    }

    private static ImageSource LoadIconUncached(string spec)
    {
        try
        {
            ParseIconSpec(spec, out string filePath, out int index);
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return MissingSentinel;

            string ext = Path.GetExtension(filePath).ToLowerInvariant();

            // 1. Direct PNG / BMP / JPG (UWP Appx logos & modern assets)
            if (ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".bmp")
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 40;
                bmp.UriSource = new Uri(filePath, UriKind.Absolute);
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }

            // 2. Direct .ICO file
            if (ext == ".ico")
            {
                try
                {
                    using (var ico = new System.Drawing.Icon(filePath, 32, 32))
                    {
                        var src = Imaging.CreateBitmapSourceFromHIcon(ico.Handle, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(32, 32));
                        src.Freeze();
                        return src;
                    }
                }
                catch { }
            }

            // 3. EXE / DLL icon resource via shell32 ExtractIconEx (respects exact ,index!)
            IntPtr[] large = new IntPtr[1];
            IntPtr[] small = new IntPtr[1];
            uint count = ExtractIconEx(filePath, index, large, small, 1);
            IntPtr hIcon = large[0] != IntPtr.Zero ? large[0] : small[0];
            try
            {
                if (count > 0 && hIcon != IntPtr.Zero)
                {
                    var src = Imaging.CreateBitmapSourceFromHIcon(hIcon, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(32, 32));
                    src.Freeze();
                    return src;
                }
            }
            finally
            {
                if (large[0] != IntPtr.Zero) DestroyIcon(large[0]);
                if (small[0] != IntPtr.Zero) DestroyIcon(small[0]);
            }

            // 4. Fallback: System.Drawing.Icon.ExtractAssociatedIcon
            using (var assoc = System.Drawing.Icon.ExtractAssociatedIcon(filePath))
            {
                if (assoc != null)
                {
                    var src = Imaging.CreateBitmapSourceFromHIcon(assoc.Handle, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(32, 32));
                    src.Freeze();
                    return src;
                }
            }
        }
        catch { }
        return MissingSentinel;
    }

    private static void ParseIconSpec(string raw, out string path, out int index)
    {
        path = "";
        index = 0;
        if (string.IsNullOrWhiteSpace(raw)) return;
        string s = Environment.ExpandEnvironmentVariables(raw.Trim());

        // Handle quoted path with optional ,index: "C:\Path\App.exe",0
        if (s.StartsWith("\""))
        {
            int endQ = s.IndexOf('"', 1);
            if (endQ > 1)
            {
                path = s.Substring(1, endQ - 1).Trim();
                string rest = s.Substring(endQ + 1).Trim().TrimStart(',').Trim();
                int.TryParse(rest, out index);
                return;
            }
        }

        // Handle unquoted path with trailing ,index: C:\Path\App.exe,-101
        int comma = s.LastIndexOf(',');
        if (comma > 2 && int.TryParse(s.Substring(comma + 1).Trim(), out int parsedIdx))
        {
            path = s.Substring(0, comma).Trim().Trim('"');
            index = parsedIdx;
            return;
        }

        path = s.Trim('"');
    }

    public static string ResolveUwpLogoPath(string installLocation)
    {
        if (string.IsNullOrWhiteSpace(installLocation) || !Directory.Exists(installLocation)) return "";
        try
        {
            string manifest = Path.Combine(installLocation, "AppxManifest.xml");
            if (!File.Exists(manifest)) return "";
            string xml = File.ReadAllText(manifest);

            // Prefer Square44x44Logo -> Square150x150Logo -> <Logo>
            string relLogo = null;
            foreach (var rx in new[]
            {
                @"Square44x44Logo\s*=\s*""([^""]+)""",
                @"Square150x150Logo\s*=\s*""([^""]+)""",
                @"<Logo>([^<]+)</Logo>"
            })
            {
                var m = Regex.Match(xml, rx, RegexOptions.IgnoreCase);
                if (m.Success) { relLogo = m.Groups[1].Value.Trim(); break; }
            }
            if (string.IsNullOrWhiteSpace(relLogo)) return "";

            string exact = Path.Combine(installLocation, relLogo.Replace('/', '\\'));
            if (File.Exists(exact)) return exact;

            // Resolve MRT scale / targetsize variants (e.g. AppList.targetsize-48.png, Square44x44Logo.scale-200.png)
            string dir = Path.GetDirectoryName(exact);
            string stem = Path.GetFileNameWithoutExtension(exact);
            string ext = Path.GetExtension(exact);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return "";

            var candidates = Directory.GetFiles(dir, stem + "*" + ext)
                .Where(f => f.IndexOf("contrast", StringComparison.OrdinalIgnoreCase) < 0)
                .ToList();
            if (candidates.Count == 0) return "";

            // Prefer unplated targetsize-48/32/24 or scale-200/150/125/100
            foreach (var pref in new[] { "targetsize-48_altform-unplated", "targetsize-48", "scale-200", "scale-150", "scale-125", "scale-100", "targetsize-32", "targetsize-24" })
            {
                var hit = candidates.FirstOrDefault(c => Path.GetFileName(c).IndexOf(pref, StringComparison.OrdinalIgnoreCase) >= 0);
                if (hit != null) return hit;
            }
            return candidates[0];
        }
        catch { return ""; }
    }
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

    private const string EdgeBrowserAppGuid = "{56EB18F8-B008-4CBD-B6D2-8C97FE7E9062}";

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
            string msedgeExe = Path.Combine(root, "msedge.exe");
            if (!File.Exists(msedgeExe)) continue;

            info.IsInstalled = true;
            info.BrowserExePath = msedgeExe;
            try
            {
                var fvi = FileVersionInfo.GetVersionInfo(msedgeExe);
                if (!string.IsNullOrWhiteSpace(fvi.ProductVersion)) info.Version = fvi.ProductVersion;
            }
            catch { }

            try
            {
                foreach (var dir in Directory.GetDirectories(root).OrderByDescending(d => d))
                {
                    string folder = Path.GetFileName(dir);
                    if (!Regex.IsMatch(folder, @"^\d+\.\d+\.\d+\.\d+$")) continue;
                    string setup = Path.Combine(dir, @"Installer\setup.exe");
                    if (File.Exists(setup))
                    {
                        info.Version = folder;
                        info.SetupExePath = setup;
                        break;
                    }
                }
            }
            catch { }
            break;
        }

        // Check WebView2 Runtime presence (always preserved!)
        try
        {
            string wvPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\EdgeWebView\Application");
            info.WebView2Present = Directory.Exists(wvPath);
        }
        catch { }

        // Check browser-only EdgeUpdate reinstall block policy (preserves WebView2 updates!)
        try
        {
            using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\EdgeUpdate"))
            {
                if (k != null)
                {
                    var perBrowser = k.GetValue("Install" + EdgeBrowserAppGuid);
                    var legacyDef = k.GetValue("InstallDefault");
                    if ((perBrowser != null && Convert.ToInt32(perBrowser) == 0) ||
                        (legacyDef != null && Convert.ToInt32(legacyDef) == 0))
                        info.ReinstallBlocked = true;
                }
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
                IconSourcePath = edge.BrowserExePath,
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
                                string iconSpec = Convert.ToString(k.GetValue("DisplayIcon"))?.Trim() ?? "";
                                if (string.IsNullOrWhiteSpace(iconSpec))
                                {
                                    string instLoc = Convert.ToString(k.GetValue("InstallLocation"))?.Trim().Trim('"') ?? "";
                                    iconSpec = GuessFallbackExeIcon(instLoc, uninst);
                                }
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
                                    IconSourcePath = iconSpec,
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
            string raw = Engine.PS("Get-AppxPackage | Where-Object { (-not $_.IsFramework) -and (-not $_.NonRemovable) } | ForEach-Object { $_.Name + '|' + $_.Version + '|' + $_.Publisher + '|' + $_.InstallLocation }", 30000);
            foreach (var line in raw.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = line.Split('|');
                if (parts.Length < 2) continue;
                string pkg = parts[0].Trim();
                if (string.IsNullOrWhiteSpace(pkg)) continue;
                bool prot = IsProtectedUwpPackage(pkg);
                string friendly = Rules.Apps.TryGetValue(pkg, out var f) ? $"{f} ({pkg})" : pkg;
                string installLoc = parts.Length >= 4 ? parts[3].Trim() : "";
                string uwpLogo = AppIconExtractor.ResolveUwpLogoPath(installLoc);
                list.Add(new InstalledAppItem
                {
                    Id = pkg,
                    Name = friendly,
                    Publisher = parts.Length >= 3 ? ShortenPublisher(parts[2]) : "Microsoft Store",
                    Version = parts[1].Trim(),
                    Kind = "UWP",
                    Scope = "Microsoft Store (UWP)",
                    UninstallCommand = pkg,
                    IconSourcePath = uwpLogo,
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

    private static string GuessFallbackExeIcon(string installLocation, string uninstallString)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(installLocation) && Directory.Exists(installLocation))
            {
                var exe = Directory.GetFiles(installLocation, "*.exe", SearchOption.TopDirectoryOnly)
                    .FirstOrDefault(f => Path.GetFileName(f).IndexOf("unins", StringComparison.OrdinalIgnoreCase) < 0);
                if (!string.IsNullOrEmpty(exe)) return exe;
            }
            if (!string.IsNullOrWhiteSpace(uninstallString) && uninstallString.IndexOf("msiexec", StringComparison.OrdinalIgnoreCase) < 0)
            {
                string s = uninstallString.Trim();
                if (s.StartsWith("\""))
                {
                    int q = s.IndexOf('"', 1);
                    if (q > 1)
                    {
                        string cand = s.Substring(1, q - 1);
                        if (File.Exists(cand)) return cand;
                    }
                }
                else
                {
                    int idx = s.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                    if (idx > 0)
                    {
                        string cand = s.Substring(0, idx + 4);
                        if (File.Exists(cand)) return cand;
                    }
                }
            }
        }
        catch { }
        return "";
    }

    private static string ShortenPublisher(string pub)
    {
        if (string.IsNullOrWhiteSpace(pub)) return "";
        var m = Regex.Match(pub, @"CN=([^,]+)");
        return m.Success ? m.Groups[1].Value.Trim() : pub;
    }

    // Elevated broker action: Browser-only Microsoft Edge removal preserving 100% of WebView2 Runtime, EdgeCore & EdgeUpdate!
    public static bool ExecuteElevatedEdgeUninstall()
    {
        var edge = InspectMicrosoftEdge();
        if (!edge.IsInstalled) return true;

        // 1. Prepare official Edge browser uninstall flags (NEVER touches WebView2 {F3017226-...}!)
        try
        {
            using (var dev32 = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\WOW6432Node\Microsoft\EdgeUpdateDev"))
                dev32?.SetValue("AllowUninstall", "", RegistryValueKind.String);
            using (var dev64 = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Microsoft\EdgeUpdateDev"))
                dev64?.SetValue("AllowUninstall", "", RegistryValueKind.String);
        }
        catch { }

        try
        {
            using (var un = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Microsoft Edge", true))
                un?.DeleteValue("NoRemove", false);
        }
        catch { }

        try
        {
            using (var cs = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\ClientState\" + EdgeBrowserAppGuid, true))
                cs?.DeleteValue("experiment_control_labels", false);
        }
        catch { }

        // Stop ONLY Edge browser processes (explicitly NEVER touches msedgewebview2!)
        StopEdgeBrowserOnlyProcesses();

        // 2. Run official Edge Browser uninstaller with exact browser-only arguments (--msedge --channel=stable)
        if (IsValidOfficialEdgeSetupPath(edge.SetupExePath))
        {
            try
            {
                var pi = new ProcessStartInfo(edge.SetupExePath, "--uninstall --msedge --channel=stable --system-level --verbose-logging --force-uninstall")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using (var p = Process.Start(pi))
                {
                    if (p != null) p.WaitForExit(60000);
                }
            }
            catch { }
        }

        // Remove only Microsoft.MicrosoftEdge.Stable Appx wrapper if present (NEVER Win32WebViewHost or WebView2)
        try
        {
            Engine.PS("Get-AppxPackage -Name 'Microsoft.MicrosoftEdge.Stable' -ErrorAction SilentlyContinue | Remove-AppxPackage -ErrorAction SilentlyContinue", 25000);
        }
        catch { }

        // 3. Windows 11 24H2/25H2 non-EEA fallback: if Microsoft's regional lock left msedge.exe behind,
        // surgically remove ONLY the Edge browser directory, shortcuts & browser-only registry entries
        // while keeping EdgeWebView, EdgeCore, and EdgeUpdate 100% intact!
        if (InspectMicrosoftEdge().IsInstalled)
        {
            StopEdgeBrowserOnlyProcesses();

            string[] browserOnlyDirs =
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\Edge"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Microsoft\Edge")
            };
            foreach (var dir in browserOnlyDirs)
            {
                if (!Directory.Exists(dir)) continue;
                // Safety guard: NEVER touch EdgeWebView, EdgeCore, or EdgeUpdate!
                string leaf = Path.GetFileName(dir.TrimEnd('\\'));
                if (!string.Equals(leaf, "Edge", StringComparison.OrdinalIgnoreCase)) continue;
                try { Directory.Delete(dir, true); } catch { TryDeleteBrowserFilesBestEffort(dir); }
            }

            // Clean ONLY Edge browser shortcuts
            string[] lnks =
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), @"Programs\Microsoft Edge.lnk"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), "Microsoft Edge.lnk"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Microsoft Edge.lnk"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar\Microsoft Edge.lnk")
            };
            foreach (var lnk in lnks)
            {
                try { if (File.Exists(lnk)) File.Delete(lnk); } catch { }
            }

            // Clean ONLY Edge browser registrations (NEVER WebView2 GUID {F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}!)
            string[] browserOnlyRegKeys =
            {
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Microsoft Edge",
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Microsoft Edge",
                @"SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\" + EdgeBrowserAppGuid,
                @"SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\ClientState\" + EdgeBrowserAppGuid,
                @"SOFTWARE\Clients\StartMenuInternet\Microsoft Edge"
            };
            foreach (var rk in browserOnlyRegKeys)
            {
                try { Registry.LocalMachine.DeleteSubKeyTree(rk, false); } catch { }
            }
        }

        // 4. Final verification: Edge browser (msedge.exe) is gone!
        return !InspectMicrosoftEdge().IsInstalled;
    }

    private static void StopEdgeBrowserOnlyProcesses()
    {
        foreach (var pname in new[] { "msedge", "msedge_proxy", "pwahelper" })
        {
            foreach (var p in Process.GetProcessesByName(pname))
            {
                try { p.Kill(); p.WaitForExit(3000); } catch { }
                finally { p.Dispose(); }
            }
        }
    }

    private static void TryDeleteBrowserFilesBestEffort(string dir)
    {
        try
        {
            foreach (var file in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
            {
                try
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                    File.Delete(file);
                }
                catch { }
            }
            Directory.Delete(dir, true);
        }
        catch { }
    }

    // Blocks ONLY the Edge Browser GUID ({56EB18F8-...}) from reinstalling while letting WebView2 Runtime update normally!
    public static bool ExecuteElevatedEdgeBlockReinstall(bool block)
    {
        try
        {
            using (var k = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Policies\Microsoft\EdgeUpdate"))
            {
                if (k == null) return false;
                if (block)
                {
                    k.SetValue("Install" + EdgeBrowserAppGuid, 0, RegistryValueKind.DWord);
                    k.SetValue("Update" + EdgeBrowserAppGuid, 0, RegistryValueKind.DWord);
                    k.DeleteValue("InstallDefault", false);
                }
                else
                {
                    k.DeleteValue("Install" + EdgeBrowserAppGuid, false);
                    k.DeleteValue("Update" + EdgeBrowserAppGuid, false);
                    k.DeleteValue("InstallDefault", false);
                }
            }
            using (var k2 = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Microsoft\EdgeUpdate"))
            {
                if (k2 != null)
                {
                    if (block) k2.SetValue("DoNotUpdateToEdgeWithChromium", 1, RegistryValueKind.DWord);
                    else k2.DeleteValue("DoNotUpdateToEdgeWithChromium", false);
                }
            }
            return true;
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
