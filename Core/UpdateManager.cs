using System.Diagnostics;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;

namespace CrispDock.Core;

internal sealed class UpdateManager : IDisposable
{
    internal sealed record UpdateInfo(string Version, string TagName, string DownloadUrl, string ReleasePageUrl, string? Notes);

    private static readonly HttpClient Http = CreateClient();
    private readonly string _owner;
    private readonly string _repo;
    private readonly Version _currentVersion;

    public UpdateInfo? AvailableUpdate { get; private set; }

    public UpdateManager(string owner, string repo)
    {
        _owner = owner;
        _repo = repo;
        _currentVersion = GetCurrentVersion();
    }

    public static Version GetCurrentVersion()
    {
        try
        {
            var asm = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();
            var info = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (!string.IsNullOrWhiteSpace(info))
            {
                // InformationalVersion may contain +commitsha; strip it.
                int plus = info.IndexOf('+');
                string clean = plus >= 0 ? info[..plus] : info;
                // may also contain -suffix
                int dash = clean.IndexOf('-');
                if (dash >= 0) clean = clean[..dash];
                if (Version.TryParse(clean, out var v)) return Normalize(v);
            }

            var v2 = asm.GetName().Version;
            if (v2 != null) return Normalize(v2);
        }
        catch { }

        return new Version(0, 0, 0, 0);
    }

    private static Version Normalize(Version v)
    {
        // Ensure 4 parts for comparison stability
        return new Version(
            Math.Max(0, v.Major),
            Math.Max(0, v.Minor),
            Math.Max(0, v.Build >= 0 ? v.Build : 0),
            Math.Max(0, v.Revision >= 0 ? v.Revision : 0));
    }

    private static HttpClient CreateClient()
    {
        var c = new HttpClient();
        c.Timeout = TimeSpan.FromSeconds(20);
        c.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("CrispDock", GetCurrentVersion().ToString()));
        c.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return c;
    }

    public async Task<UpdateInfo?> CheckForUpdatesAsync(CancellationToken cancellationToken = default)
    {
        string url = $"https://api.github.com/repos/{_owner}/{_repo}/releases/latest";
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();

        await using var stream = await resp.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
        var root = doc.RootElement;

        string tag = root.TryGetProperty("tag_name", out var tagEl) ? (tagEl.GetString() ?? "") : "";
        string name = root.TryGetProperty("name", out var nameEl) ? (nameEl.GetString() ?? "") : "";
        string htmlUrl = root.TryGetProperty("html_url", out var htmlEl) ? (htmlEl.GetString() ?? "") : $"https://github.com/{_owner}/{_repo}/releases/latest";
        string? body = root.TryGetProperty("body", out var bodyEl) ? bodyEl.GetString() : null;
        bool prerelease = root.TryGetProperty("prerelease", out var preEl) && preEl.GetBoolean();
        bool draft = root.TryGetProperty("draft", out var draftEl) && draftEl.GetBoolean();
        if (draft || prerelease) return null;

        Version? remote = ParseVersion(tag);
        if (remote == null) remote = ParseVersion(name);
        if (remote == null) return null;

        string? downloadUrl = null;
        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assets.EnumerateArray())
            {
                string? assetName = asset.TryGetProperty("name", out var n) ? n.GetString() : null;
                string? browserUrl = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;
                if (string.IsNullOrWhiteSpace(assetName) || string.IsNullOrWhiteSpace(browserUrl)) continue;
                if (assetName.Equals("CrispDock.exe", StringComparison.OrdinalIgnoreCase))
                {
                    downloadUrl = browserUrl;
                    break;
                }
                // fallback: any .exe
                if (downloadUrl == null && assetName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    downloadUrl = browserUrl;
            }
        }

        // If no asset, we can still point to release page but cannot auto-install.
        if (remote > _currentVersion)
        {
            var info = new UpdateInfo(remote.ToString(3), tag, downloadUrl ?? "", htmlUrl, body);
            AvailableUpdate = info;
            return info;
        }

        AvailableUpdate = null;
        return null;
    }

    private static Version? ParseVersion(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        text = text.Trim();
        if (text.StartsWith('v') || text.StartsWith('V')) text = text[1..];
        // take leading numeric/dot part
        int end = 0;
        while (end < text.Length && (char.IsDigit(text[end]) || text[end] == '.')) end++;
        if (end == 0) return null;
        if (Version.TryParse(text[..end], out var v)) return Normalize(v);
        return null;
    }

    public async Task<string> DownloadUpdateAsync(UpdateInfo update, IProgress<int>? progress = null, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(update.DownloadUrl))
            throw new InvalidOperationException("Für dieses Release wurde keine Download-Datei gefunden.");

        string tempDir = Path.Combine(Path.GetTempPath(), "CrispDock.Update");
        Directory.CreateDirectory(tempDir);
        string target = Path.Combine(tempDir, "CrispDock.exe");

        using var resp = await Http.GetAsync(update.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();

        long? total = resp.Content.Headers.ContentLength;
        await using var source = await resp.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using var dest = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None);
        var buffer = new byte[81920];
        long readTotal = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            await dest.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            readTotal += read;
            if (total.HasValue && total.Value > 0)
            {
                int pct = (int)Math.Clamp((readTotal * 100) / total.Value, 0, 100);
                progress?.Report(pct);
            }
        }

        return target;
    }

    public static void ApplyUpdateAndRestart(string downloadedExePath)
    {
        string? currentExe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(currentExe) || !File.Exists(currentExe))
            throw new InvalidOperationException("Der aktuelle Anwendungs-Pfad konnte nicht ermittelt werden.");

        if (!File.Exists(downloadedExePath))
            throw new FileNotFoundException("Die heruntergeladene Update-Datei wurde nicht gefunden.", downloadedExePath);

        string scriptPath = Path.Combine(Path.GetTempPath(), "CrispDock-update.cmd");
        int pid = Environment.ProcessId;
        // Wait for process exit, replace file, restart, delete script.
        string script = $"""
@echo off
setlocal
set "PID={pid}"
set "SRC={downloadedExePath}"
set "DST={currentExe}"
:waitloop
tasklist /fi "PID eq %PID%" | findstr /i "%PID%" >nul
if not errorlevel 1 (
  timeout /t 1 /nobreak >nul
  goto waitloop
)
copy /y "%SRC%" "%DST%" >nul
start "" "%DST%"
del "%SRC%" >nul 2>&1
del "%~f0" >nul 2>&1
""";
        File.WriteAllText(scriptPath, script, System.Text.Encoding.ASCII);

        var psi = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = "/C \"" + scriptPath + "\"",
            CreateNoWindow = true,
            UseShellExecute = false,
            WindowStyle = ProcessWindowStyle.Hidden
        };
        Process.Start(psi);
    }

    public void Dispose()
    {
        // Static HttpClient is shared; nothing to dispose.
    }
}
