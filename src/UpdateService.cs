using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

public class UpdateCheckResult
{
    public bool Success { get; set; }
    public bool UpdateAvailable { get; set; }
    public string CurrentVersion { get; set; } = Rules.AppVersion;
    public string LatestVersion { get; set; } = "";
    public string ReleaseName { get; set; } = "";
    public string ReleaseNotes { get; set; } = "";
    public string ReleasePageUrl { get; set; } = "";
    public string InstallerFileName { get; set; } = "";
    public string InstallerDownloadUrl { get; set; } = "";
    public string AppBinaryFileName { get; set; } = "";
    public string AppBinaryDownloadUrl { get; set; } = "";
    public string ChecksumDownloadUrl { get; set; } = "";
    public string StatusMessage { get; set; } = "";
    public bool CanDirectUpdate => !string.IsNullOrEmpty(AppBinaryDownloadUrl) && !string.IsNullOrEmpty(ChecksumDownloadUrl);
}

public static class UpdateService
{
    public const string DefaultRepoSlug = "bielzzintm-rgb/Ignite-Pro";

    private static readonly HashSet<string> AllowedHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "api.github.com",
        "github.com",
        "objects.githubusercontent.com",
        "release-assets.githubusercontent.com"
    };

    public static bool IsValidRepoSlug(string slug) =>
        !string.IsNullOrWhiteSpace(slug) &&
        slug.Length <= 100 &&
        Regex.IsMatch(slug.Trim(), @"^[A-Za-z0-9_.\-]+/[A-Za-z0-9_.\-]+$");

    // OWASP / D36: Strict HTTPS + Domain Allowlist only!
    public static bool IsTrustedUpdateUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)) return false;
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
        return AllowedHosts.Contains(uri.Host);
    }

    public static Version ParseSemVer(string tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return null;
        var m = Regex.Match(tag, @"(\d+)\.(\d+)(?:\.(\d+))?(?:\.(\d+))?");
        if (!m.Success) return null;
        int major = int.Parse(m.Groups[1].Value);
        int minor = int.Parse(m.Groups[2].Value);
        int build = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0;
        int rev = m.Groups[4].Success ? int.Parse(m.Groups[4].Value) : 0;
        return new Version(major, minor, build, rev);
    }

    public static bool IsNewerVersion(string currentTag, string remoteTag)
    {
        var cur = ParseSemVer(currentTag);
        var rem = ParseSemVer(remoteTag);
        return cur != null && rem != null && rem > cur;
    }

    public static string ExtractExpectedHash(string sha256Text, string targetFileName)
    {
        if (string.IsNullOrWhiteSpace(sha256Text) || string.IsNullOrWhiteSpace(targetFileName)) return null;
        foreach (var raw in sha256Text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var m = Regex.Match(raw.Trim(), @"^([a-fA-F0-9]{64})\s+\*?(.+)$");
            if (m.Success)
            {
                string file = Path.GetFileName(m.Groups[2].Value.Trim());
                if (string.Equals(file, targetFileName, StringComparison.OrdinalIgnoreCase))
                    return m.Groups[1].Value.ToUpperInvariant();
            }
        }
        return null;
    }

    public static string ComputeFileSha256(string filePath)
    {
        using (var sha = SHA256.Create())
        using (var fs = File.OpenRead(filePath))
        {
            var hash = sha.ComputeHash(fs);
            return BitConverter.ToString(hash).Replace("-", "").ToUpperInvariant();
        }
    }

    public static bool VerifySha256File(string filePath, string expectedHex)
    {
        if (!File.Exists(filePath) || string.IsNullOrWhiteSpace(expectedHex) || expectedHex.Trim().Length != 64)
            return false;
        string actual = ComputeFileSha256(filePath);
        return string.Equals(actual, expectedHex.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    public static string LoadConfiguredRepo(string rootDir)
    {
        try
        {
            string f = Path.Combine(rootDir, "github_repo.dat");
            if (File.Exists(f))
            {
                string s = File.ReadAllText(f).Trim();
                if (IsValidRepoSlug(s)) return s;
            }
        }
        catch { }
        return DefaultRepoSlug;
    }

    public static void SaveConfiguredRepo(string rootDir, string slug)
    {
        if (!IsValidRepoSlug(slug)) throw new ArgumentException("Formato inválido. Use Usuario/Repositorio (ex.: IgnitePro-PC/Ignite-Pro).");
        File.WriteAllText(Path.Combine(rootDir, "github_repo.dat"), slug.Trim());
    }

    private static HttpClient CreateClient()
    {
#if NETFRAMEWORK
        // Enforce TLS 1.2+ (and TLS 1.3 where OS supports it)
        try { ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)12288; }
        catch { ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12; }
#endif
        var handler = new HttpClientHandler { AllowAutoRedirect = true, MaxAutomaticRedirections = 3 };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(25) };
        // LGPD: Generic anonymous User-Agent with zero personal/machine identifiers!
        client.DefaultRequestHeaders.UserAgent.Clear();
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("IgnitePro-Updater", "8.0"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    // 100% Opt-in GitHub Releases check (NEVER runs automatically in background!)
    public static async Task<UpdateCheckResult> CheckLatestReleaseAsync(string repoSlug)
    {
        var result = new UpdateCheckResult { CurrentVersion = Rules.AppVersion };
        if (!IsValidRepoSlug(repoSlug))
        {
            result.StatusMessage = "Repositório GitHub inválido. Configure no formato Usuario/Repositorio.";
            return result;
        }

        string apiUrl = $"https://api.github.com/repos/{repoSlug.Trim()}/releases/latest";
        if (!IsTrustedUpdateUrl(apiUrl))
        {
            result.StatusMessage = "URL bloqueada pela allowlist de segurança.";
            return result;
        }

        try
        {
            using (var client = CreateClient())
            using (var resp = await client.GetAsync(apiUrl))
            {
                if (resp.StatusCode == HttpStatusCode.NotFound)
                {
                    result.StatusMessage = "Nenhuma atualização publicada no canal oficial ainda.";
                    return result;
                }
                if (!resp.IsSuccessStatusCode)
                {
                    result.StatusMessage = $"Servidor de atualizações retornou HTTP {(int)resp.StatusCode}. Tente novamente mais tarde.";
                    return result;
                }

                string json = await resp.Content.ReadAsStringAsync();
                string tag = ExtractJsonString(json, "tag_name");
                string name = ExtractJsonString(json, "name");
                string htmlUrl = ExtractJsonString(json, "html_url");
                string body = ExtractJsonString(json, "body");

                result.Success = true;
                result.LatestVersion = string.IsNullOrWhiteSpace(tag) ? Rules.AppVersion : tag.TrimStart('v', 'V');
                result.ReleaseName = string.IsNullOrWhiteSpace(name) ? tag : name;
                result.ReleasePageUrl = IsTrustedUpdateUrl(htmlUrl) ? htmlUrl : $"https://github.com/{repoSlug.Trim()}/releases";
                result.ReleaseNotes = string.IsNullOrWhiteSpace(body) ? "Sem notas adicionais na release." : body.Replace("\\r\\n", "\n").Replace("\\n", "\n");
                result.UpdateAvailable = IsNewerVersion(Rules.AppVersion, result.LatestVersion);

                // Extract setup .exe & SHA256.txt asset download URLs (validated against strict allowlist!)
                var urls = Regex.Matches(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]+)\"")
                    .Cast<Match>()
                    .Select(m => m.Groups[1].Value.Replace("\\/", "/"))
                    .Where(IsTrustedUpdateUrl)
                    .ToList();

                foreach (var u in urls)
                {
                    string fname = Path.GetFileName(new Uri(u).AbsolutePath);
                    if (fname.Equals("IgnitePro.exe", StringComparison.OrdinalIgnoreCase))
                    {
                        result.AppBinaryFileName = fname;
                        result.AppBinaryDownloadUrl = u;
                    }
                    else if (fname.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && fname.IndexOf("Setup", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        result.InstallerFileName = fname;
                        result.InstallerDownloadUrl = u;
                    }
                    else if (fname.Equals("SHA256.txt", StringComparison.OrdinalIgnoreCase))
                    {
                        result.ChecksumDownloadUrl = u;
                    }
                }

                result.StatusMessage = result.UpdateAvailable
                    ? $"Nova versão disponível: v{result.LatestVersion} (atual: v{Rules.AppVersion})."
                    : $"Você já está na versão mais recente (v{Rules.AppVersion}).";
                return result;
            }
        }
        catch (Exception ex)
        {
            result.StatusMessage = "Não foi possível consultar o GitHub: " + ex.Message;
            return result;
        }
    }

    // D36: Downloads installer + SHA256.txt over HTTPS allowlist, verifies SHA-256 BEFORE allowing execution!
    public static async Task<(bool ok, string localInstallerPath, string message)> DownloadAndVerifyInstallerAsync(UpdateCheckResult info)
    {
        if (info == null || !IsTrustedUpdateUrl(info.InstallerDownloadUrl))
            return (false, null, "URL do instalador ausente ou fora da allowlist confiável do GitHub.");

        if (!IsTrustedUpdateUrl(info.ChecksumDownloadUrl))
            return (false, null, "Arquivo SHA256.txt obrigatório ausente na Release. Atualização bloqueada por segurança (D36).");

        string safeName = Path.GetFileName(info.InstallerFileName ?? "");
        if (string.IsNullOrWhiteSpace(safeName) || !Regex.IsMatch(safeName, @"^[A-Za-z0-9._\-]+\.exe$"))
            return (false, null, "Nome de arquivo de atualização inválido.");

        string stageDir = Path.Combine(Path.GetTempPath(), "IgniteProUpdate_" + Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(stageDir);
        string destPath = Path.Combine(stageDir, safeName);

        try
        {
            using (var client = CreateClient())
            {
                // 1. Download SHA256.txt and verify final redirected URI host
                using (var hashResp = await client.GetAsync(info.ChecksumDownloadUrl))
                {
                    if (!hashResp.IsSuccessStatusCode || !IsTrustedUpdateUrl(hashResp.RequestMessage.RequestUri.ToString()))
                        return (false, null, "Falha ou redirecionamento não confiável ao baixar SHA256.txt.");
                    string shaText = await hashResp.Content.ReadAsStringAsync();
                    string expectedHash = ExtractExpectedHash(shaText, safeName);
                    if (string.IsNullOrEmpty(expectedHash))
                        return (false, null, $"Hash SHA-256 para '{safeName}' não encontrado em SHA256.txt. Pacote rejeitado.");

                    // 2. Download installer binary and verify final redirected host
                    using (var exeResp = await client.GetAsync(info.InstallerDownloadUrl, HttpCompletionOption.ResponseHeadersRead))
                    {
                        if (!exeResp.IsSuccessStatusCode || !IsTrustedUpdateUrl(exeResp.RequestMessage.RequestUri.ToString()))
                            return (false, null, "Falha ou redirecionamento não confiável ao baixar o instalador.");

                        using (var netStream = await exeResp.Content.ReadAsStreamAsync())
                        using (var fs = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            await netStream.CopyToAsync(fs);
                        }
                    }

                    // 3. Mandatory cryptographic SHA-256 verification!
                    if (!VerifySha256File(destPath, expectedHash))
                    {
                        try { File.Delete(destPath); } catch { }
                        return (false, null, "ALERTA DE SEGURANÇA (D36): O hash SHA-256 do instalador baixado NÃO confere com o publicado. O arquivo foi descartado e sua instalação permanece intacta.");
                    }

                    return (true, destPath, $"Pacote '{safeName}' verificado com sucesso (SHA-256: {expectedHash.Substring(0, 16)}…). Pronto para atualizar!");
                }
            }
        }
        catch (Exception ex)
        {
            try { if (File.Exists(destPath)) File.Delete(destPath); } catch { }
            return (false, null, "Erro durante o download/verificação segura: " + ex.Message);
        }
    }

    /// <summary>
    /// Downloads ONLY the updated IgnitePro.exe binary (not the full installer) and verifies its SHA-256 against SHA256.txt.
    /// Used for fast, direct in-place updates without reopening any installation wizard!
    /// </summary>
    public static async Task<(bool ok, string localExePath, string message)> DownloadAndVerifyAppBinaryAsync(UpdateCheckResult info)
    {
        if (info == null || !IsTrustedUpdateUrl(info.AppBinaryDownloadUrl))
            return (false, null, "URL do binário IgnitePro.exe ausente ou fora da allowlist confiável.");

        if (!IsTrustedUpdateUrl(info.ChecksumDownloadUrl))
            return (false, null, "Arquivo SHA256.txt obrigatório ausente na Release. Atualização bloqueada por segurança (D36).");

        string safeName = Path.GetFileName(info.AppBinaryFileName ?? "IgnitePro.exe");
        if (!string.Equals(safeName, "IgnitePro.exe", StringComparison.OrdinalIgnoreCase))
            return (false, null, "Nome de binário de atualização inválido.");

        string stageDir = Path.Combine(Path.GetTempPath(), "IgniteProUpdate_" + Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(stageDir);
        string destPath = Path.Combine(stageDir, safeName);

        try
        {
            using (var client = CreateClient())
            {
                using (var hashResp = await client.GetAsync(info.ChecksumDownloadUrl))
                {
                    if (!hashResp.IsSuccessStatusCode || !IsTrustedUpdateUrl(hashResp.RequestMessage.RequestUri.ToString()))
                        return (false, null, "Falha ou redirecionamento não confiável ao baixar SHA256.txt.");
                    string shaText = await hashResp.Content.ReadAsStringAsync();
                    string expectedHash = ExtractExpectedHash(shaText, safeName);
                    if (string.IsNullOrEmpty(expectedHash))
                        return (false, null, $"Hash SHA-256 para '{safeName}' não encontrado em SHA256.txt. Pacote rejeitado.");

                    using (var exeResp = await client.GetAsync(info.AppBinaryDownloadUrl, HttpCompletionOption.ResponseHeadersRead))
                    {
                        if (!exeResp.IsSuccessStatusCode || !IsTrustedUpdateUrl(exeResp.RequestMessage.RequestUri.ToString()))
                            return (false, null, "Falha ou redirecionamento não confiável ao baixar IgnitePro.exe.");

                        using (var netStream = await exeResp.Content.ReadAsStreamAsync())
                        using (var fs = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            await netStream.CopyToAsync(fs);
                        }
                    }

                    if (!VerifySha256File(destPath, expectedHash))
                    {
                        try { File.Delete(destPath); } catch { }
                        return (false, null, "ALERTA DE SEGURANÇA (D36): O hash SHA-256 do IgnitePro.exe baixado NÃO confere com o publicado. A atualização foi cancelada.");
                    }

                    return (true, destPath, $"Atualização v{info.LatestVersion} verificada (SHA-256 OK). Aplicando arquivos e reiniciando…");
                }
            }
        }
        catch (Exception ex)
        {
            try { if (File.Exists(destPath)) File.Delete(destPath); } catch { }
            return (false, null, "Erro durante o download/verificação segura: " + ex.Message);
        }
    }

    private static bool IsDirectoryWritableWithoutElevation(string dir)
    {
        try
        {
            string probe = Path.Combine(dir, ".ignite_write_probe_" + Guid.NewGuid().ToString("N").Substring(0, 6));
            File.WriteAllText(probe, "1");
            File.Delete(probe);
            return true;
        }
        catch { return false; }
    }

    /// <summary>
    /// Replaces ONLY the existing IgnitePro.exe in-place (preserving install folder, shortcuts, settings, profiles, and history),
    /// updates Windows Add/Remove Programs DisplayVersion, cleans up temp files, and automatically relaunches Ignite Pro!
    /// Never opens an installation wizard!
    /// </summary>
    public static void LaunchInPlaceUpdateAndRestart(string verifiedNewExePath, string targetRunningExePath, string newVersion, int currentPid)
    {
        if (string.IsNullOrWhiteSpace(verifiedNewExePath) || !File.Exists(verifiedNewExePath))
            throw new FileNotFoundException("Arquivo de atualização verificado não encontrado.");
        if (string.IsNullOrWhiteSpace(targetRunningExePath))
            throw new ArgumentException("Caminho de destino inválido.");

        string stageDir = Path.GetDirectoryName(verifiedNewExePath);
        string installDir = Path.GetDirectoryName(targetRunningExePath);
        bool needsElevation = !IsDirectoryWritableWithoutElevation(installDir);
        string safeVer = Regex.Replace(newVersion ?? "", @"[^0-9.]", "");

        string scriptPath = Path.Combine(stageDir, "apply_update.ps1");
        string ps1 = $@"
$ErrorActionPreference = 'SilentlyContinue'
$pidToWait = {currentPid}
$newExe = '{verifiedNewExePath.Replace("'", "''")}'
$targetExe = '{targetRunningExePath.Replace("'", "''")}'
$stageDir = '{stageDir.Replace("'", "''")}'
$newVer = '{safeVer}'

for ($i = 0; $i -lt 40; $i++) {{
    if (-not (Get-Process -Id $pidToWait -ErrorAction SilentlyContinue)) {{ break }}
    Start-Sleep -Milliseconds 250
}}

$copied = $false
for ($try = 0; $try -lt 16; $try++) {{
    try {{
        Copy-Item -LiteralPath $newExe -Destination $targetExe -Force -ErrorAction Stop
        $copied = $true
        break
    }} catch {{
        Start-Sleep -Milliseconds 300
    }}
}}

if ($copied -and -not [string]::IsNullOrWhiteSpace($newVer)) {{
    try {{
        $unKey = 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\IgnitePro7'
        if (Test-Path $unKey) {{
            Set-ItemProperty -Path $unKey -Name 'DisplayVersion' -Value $newVer -ErrorAction SilentlyContinue
        }}
    }} catch {{}}
}}

if (Test-Path $targetExe) {{
    Start-Process -FilePath ""$env:WINDIR\explorer.exe"" -ArgumentList ""`""$targetExe`""""
}}

Start-Sleep -Milliseconds 500
Remove-Item -LiteralPath $stageDir -Recurse -Force -ErrorAction SilentlyContinue
";
        File.WriteAllText(scriptPath, ps1, new System.Text.UTF8Encoding(true));

        string psFull = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        var psi = new System.Diagnostics.ProcessStartInfo
        {
            FileName = psFull,
            Arguments = $"-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File \"{scriptPath}\"",
            UseShellExecute = true,
            WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden
        };
        if (needsElevation) psi.Verb = "runas";
        System.Diagnostics.Process.Start(psi);
    }

    private static string ExtractJsonString(string json, string key)
    {
        var m = Regex.Match(json, $"\"{Regex.Escape(key)}\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
        return m.Success ? m.Groups[1].Value : "";
    }
}
