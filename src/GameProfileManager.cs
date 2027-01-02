using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

public class GameProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N").Substring(0, 10);
    public string Name { get; set; } = "";
    public string Category { get; set; } = "Competitivo / FPS";
    public string ExePath { get; set; } = "";
    public bool AutoBoost { get; set; } = true;
    public bool CpuBoostMax { get; set; } = true;
    public bool SilenceBackgroundEcoQoS { get; set; } = true;
    public bool TrimMemoryOnLaunch { get; set; } = true;
    public bool UseGamerDns { get; set; } = false;
    public string Notes { get; set; } = "";
    public int LaunchCount { get; set; }
    public string LastPlayedUtc { get; set; } = "";

    public string Encode()
    {
        var sb = new StringBuilder();
        sb.AppendLine("Id=" + San(Id));
        sb.AppendLine("Name=" + San(Name));
        sb.AppendLine("Category=" + San(Category));
        sb.AppendLine("ExePath=" + San(ExePath));
        sb.AppendLine("AutoBoost=" + (AutoBoost ? "1" : "0"));
        sb.AppendLine("CpuBoostMax=" + (CpuBoostMax ? "1" : "0"));
        sb.AppendLine("SilenceBackgroundEcoQoS=" + (SilenceBackgroundEcoQoS ? "1" : "0"));
        sb.AppendLine("TrimMemoryOnLaunch=" + (TrimMemoryOnLaunch ? "1" : "0"));
        sb.AppendLine("UseGamerDns=" + (UseGamerDns ? "1" : "0"));
        sb.AppendLine("Notes=" + San(Notes));
        sb.AppendLine("LaunchCount=" + LaunchCount);
        sb.AppendLine("LastPlayedUtc=" + San(LastPlayedUtc));
        return sb.ToString();
    }

    private static string San(string s) => (s ?? "").Replace("\r", " ").Replace("\n", " ").Trim();

    public static GameProfile Decode(string content)
    {
        var g = new GameProfile();
        if (string.IsNullOrWhiteSpace(content)) return null;
        foreach (var raw in content.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = raw.IndexOf('=');
            if (eq <= 0) continue;
            string k = raw.Substring(0, eq).Trim();
            string v = raw.Substring(eq + 1).Trim();
            switch (k)
            {
                case "Id": g.Id = v; break;
                case "Name": g.Name = v; break;
                case "Category": g.Category = v; break;
                case "ExePath": g.ExePath = v; break;
                case "AutoBoost": g.AutoBoost = v == "1"; break;
                case "CpuBoostMax": g.CpuBoostMax = v == "1"; break;
                case "SilenceBackgroundEcoQoS": g.SilenceBackgroundEcoQoS = v == "1"; break;
                case "TrimMemoryOnLaunch": g.TrimMemoryOnLaunch = v == "1"; break;
                case "UseGamerDns": g.UseGamerDns = v == "1"; break;
                case "Notes": g.Notes = v; break;
                case "LaunchCount": if (int.TryParse(v, out int n)) g.LaunchCount = n; break;
                case "LastPlayedUtc": g.LastPlayedUtc = v; break;
            }
        }
        return string.IsNullOrWhiteSpace(g.ExePath) ? null : g;
    }
}

public static class GameProfileManager
{
    public static readonly string[] DefaultCategories =
    {
        "Competitivo / FPS",
        "AAA / Mundo Aberto",
        "Simuladores / Corrida",
        "Indies / Geral"
    };

    public static string GamingRoot => Path.Combine(Engine.Root, "gaming");
    public static string ProfilesDir => Path.Combine(GamingRoot, "profiles");
    public static string CategoriesFile => Path.Combine(GamingRoot, "categories.dat");

    private static readonly object _cacheLock = new object();
    private static bool _initialized;
    private static List<GameProfile> _cachedProfiles;

    public static void InvalidateCache()
    {
        lock (_cacheLock) { _cachedProfiles = null; }
    }

    public static void EnsureInitialized()
    {
        lock (_cacheLock)
        {
            if (_initialized) return;
            _initialized = true;
        }
        Directory.CreateDirectory(ProfilesDir);
        if (!File.Exists(CategoriesFile))
        {
            File.WriteAllLines(CategoriesFile, DefaultCategories, Encoding.UTF8);
        }
        // Migrate legacy games.dat into individual profile files ONCE safely (no infinite recursion!)
        MigrateLegacyGames();
    }

    private static List<GameProfile> LoadAllProfilesCore()
    {
        var list = new List<GameProfile>();
        try
        {
            foreach (var file in Directory.GetFiles(ProfilesDir, "*.cfg"))
            {
                var p = GameProfile.Decode(File.ReadAllText(file, Encoding.UTF8));
                if (p != null) list.Add(p);
            }
        }
        catch { }
        return list.OrderByDescending(p => p.LaunchCount).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static void MigrateLegacyGames()
    {
        string legacy = Path.Combine(Engine.Root, "games.dat");
        if (!File.Exists(legacy)) return;
        try
        {
            var existing = LoadAllProfilesCore();
            foreach (var path in File.ReadAllLines(legacy))
            {
                if (!path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) continue;
                if (existing.Any(p => string.Equals(p.ExePath, path, StringComparison.OrdinalIgnoreCase))) continue;
                var gp = new GameProfile
                {
                    Name = Path.GetFileNameWithoutExtension(path),
                    ExePath = path,
                    Category = GuessCategory(path)
                };
                SaveProfile(gp);
            }
            string migrated = legacy + ".migrated";
            if (File.Exists(migrated)) File.Delete(migrated);
            File.Move(legacy, migrated);
        }
        catch { }
    }

    public static List<string> LoadCategories()
    {
        EnsureInitialized();
        var cats = new List<string>();
        try
        {
            foreach (var line in File.ReadAllLines(CategoriesFile, Encoding.UTF8))
            {
                string t = line.Trim();
                if (!string.IsNullOrEmpty(t) && !cats.Contains(t, StringComparer.OrdinalIgnoreCase))
                    cats.Add(t);
            }
        }
        catch { }
        if (cats.Count == 0) cats.AddRange(DefaultCategories);
        return cats;
    }

    public static bool AddCategory(string categoryName)
    {
        if (string.IsNullOrWhiteSpace(categoryName)) return false;
        string clean = categoryName.Trim();
        if (clean.Length > 36) clean = clean.Substring(0, 36);
        var cats = LoadCategories();
        if (cats.Contains(clean, StringComparer.OrdinalIgnoreCase)) return false;
        cats.Add(clean);
        File.WriteAllLines(CategoriesFile, cats, Encoding.UTF8);
        return true;
    }

    public static List<GameProfile> LoadAllProfiles(bool forceDisk = false)
    {
        EnsureInitialized();
        lock (_cacheLock)
        {
            if (!forceDisk && _cachedProfiles != null)
                return _cachedProfiles.ToList();
        }
        var loaded = LoadAllProfilesCore();
        lock (_cacheLock) { _cachedProfiles = loaded; }
        return loaded.ToList();
    }

    public static string ProfileFilePath(GameProfile p)
    {
        string slug = Regex.Replace((p.Name ?? p.Id).ToLowerInvariant(), @"[^a-z0-9]+", "_").Trim('_');
        if (string.IsNullOrEmpty(slug)) slug = p.Id;
        return Path.Combine(ProfilesDir, $"{slug}_{p.Id}.cfg");
    }

    public static void SaveProfile(GameProfile profile)
    {
        EnsureInitialized();
        if (string.IsNullOrWhiteSpace(profile.Id)) profile.Id = Guid.NewGuid().ToString("N").Substring(0, 10);
        if (string.IsNullOrWhiteSpace(profile.Name) && !string.IsNullOrEmpty(profile.ExePath))
            profile.Name = Path.GetFileNameWithoutExtension(profile.ExePath);
        if (string.IsNullOrWhiteSpace(profile.Category))
            profile.Category = DefaultCategories[0];

        // Remove any old filename with same Id if renamed
        foreach (var f in Directory.GetFiles(ProfilesDir, $"*_{profile.Id}.cfg"))
        {
            try { File.Delete(f); } catch { }
        }
        File.WriteAllText(ProfileFilePath(profile), profile.Encode(), Encoding.UTF8);
        InvalidateCache();
    }

    public static void DeleteProfile(GameProfile profile)
    {
        EnsureInitialized();
        foreach (var f in Directory.GetFiles(ProfilesDir, $"*_{profile.Id}.cfg"))
        {
            try { File.Delete(f); } catch { }
        }
        InvalidateCache();
    }

    // Read-only auto-scanner for common Steam / Epic / Riot game directories across local drives
    public static List<GameProfile> ScanInstalledGamesReadOnly()
    {
        var found = new List<GameProfile>();
        var existingPaths = new HashSet<string>(LoadAllProfiles().Select(p => p.ExePath), StringComparer.OrdinalIgnoreCase);

        var candidateRoots = new List<string>();
        foreach (var drv in DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType == DriveType.Fixed))
        {
            string r = drv.Name;
            candidateRoots.Add(Path.Combine(r, @"Program Files (x86)\Steam\steamapps\common"));
            candidateRoots.Add(Path.Combine(r, @"SteamLibrary\steamapps\common"));
            candidateRoots.Add(Path.Combine(r, @"Program Files\Epic Games"));
            candidateRoots.Add(Path.Combine(r, @"Riot Games"));
            candidateRoots.Add(Path.Combine(r, @"Games"));
        }

        foreach (var root in candidateRoots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(root)) continue;
            try
            {
                foreach (var gameDir in Directory.GetDirectories(root).Take(40))
                {
                    string folderName = Path.GetFileName(gameDir);
                    if (folderName.StartsWith("Steamworks", StringComparison.OrdinalIgnoreCase) ||
                        folderName.IndexOf("Redist", StringComparison.OrdinalIgnoreCase) >= 0) continue;

                    string bestExe = FindMainGameExecutable(gameDir);
                    if (string.IsNullOrEmpty(bestExe) || existingPaths.Contains(bestExe)) continue;
                    existingPaths.Add(bestExe);
                    found.Add(new GameProfile
                    {
                        Name = folderName,
                        ExePath = bestExe,
                        Category = GuessCategory(folderName)
                    });
                }
            }
            catch { }
        }
        return found;
    }

    private static string FindMainGameExecutable(string gameDir)
    {
        try
        {
            var exes = Directory.GetFiles(gameDir, "*.exe", SearchOption.TopDirectoryOnly)
                .Where(f =>
                {
                    string n = Path.GetFileName(f).ToLowerInvariant();
                    return !n.Contains("unins") && !n.Contains("crash") && !n.Contains("setup") &&
                           !n.Contains("redist") && !n.Contains("helper") && !n.Contains("unitycrash");
                })
                .Select(f => new FileInfo(f))
                .OrderByDescending(fi => fi.Length)
                .FirstOrDefault();
            return exes?.FullName;
        }
        catch { return null; }
    }

    public static string GuessCategory(string nameOrPath)
    {
        string s = (nameOrPath ?? "").ToLowerInvariant();
        if (s.Contains("cs2") || s.Contains("counter") || s.Contains("valorant") || s.Contains("fortnite") ||
            s.Contains("apex") || s.Contains("cod") || s.Contains("warzone") || s.Contains("rainbow") || s.Contains("overwatch"))
            return "Competitivo / FPS";
        if (s.Contains("forza") || s.Contains("assetto") || s.Contains("f1") || s.Contains("euro truck") || s.Contains("flight"))
            return "Simuladores / Corrida";
        if (s.Contains("cyberpunk") || s.Contains("witcher") || s.Contains("gta") || s.Contains("red dead") ||
            s.Contains("elden") || s.Contains("god of war") || s.Contains("horizon"))
            return "AAA / Mundo Aberto";
        return "Indies / Geral";
    }
}
