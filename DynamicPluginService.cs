using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace CrispDock;

internal sealed class DockPluginDefinition
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string TargetApp { get; set; } = "";
    public string Version { get; set; } = "";
    public string EntryType { get; set; } = "";
    public string ScriptOrPayload { get; set; } = "";
    public string Category { get; set; } = "";
    public string Description { get; set; } = "";
    public bool Enabled { get; set; } = true;
}

internal sealed class DockPluginRunResult
{
    public bool Success { get; init; }
    public string Message { get; init; } = "";

    public static DockPluginRunResult Ok(string message = "") => new() { Success = true, Message = message };
    public static DockPluginRunResult Fail(string message) => new() { Success = false, Message = message };
}

/// <summary>
/// Ultra-slim, JSON-driven plugin host for CrispDock.
/// Watches %AppData%\CrispSuite\active-plugins.json with a debounced FileSystemWatcher
/// and executes "workflow"/"action" plugins without any polling or idle CPU cost.
/// </summary>
internal sealed class DynamicPluginService : IDisposable
{
    private static readonly Lazy<DynamicPluginService> LazyInstance =
        new(() => new DynamicPluginService(), LazyThreadSafetyMode.ExecutionAndPublication);

    public static DynamicPluginService Instance => LazyInstance.Value;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly object _gate = new();
    private readonly string _suiteDir;
    private readonly string _pluginsDir;
    private readonly string _activePluginsPath;
    private readonly SynchronizationContext? _sync;

    private List<DockPluginDefinition> _plugins = new();
    private FileSystemWatcher? _watcher;
    private System.Threading.Timer? _debounce;
    private volatile bool _started;

    public event Action? Changed;

    private DynamicPluginService()
    {
        _suiteDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "CrispSuite");
        _pluginsDir = Path.Combine(_suiteDir, "plugins");
        _activePluginsPath = Path.Combine(_suiteDir, "active-plugins.json");
        _sync = SynchronizationContext.Current;
    }

    /// <summary>Loads plugins and starts the watcher once. Safe to call repeatedly.</summary>
    public void EnsureStarted()
    {
        if (_started) return;
        lock (_gate)
        {
            if (_started) return;
            _started = true;
        }

        Reload();
        TryStartWatcher();
    }

    public int Count { get { lock (_gate) return _plugins.Count; } }

    public List<DockPluginDefinition> Snapshot()
    {
        lock (_gate) return _plugins.ToList();
    }

    public void Reload()
    {
        var next = new List<DockPluginDefinition>();
        try
        {
            if (File.Exists(_activePluginsPath))
            {
                var json = File.ReadAllText(_activePluginsPath);
                var entries = JsonSerializer.Deserialize<List<DockPluginDefinition>>(json, JsonOptions)
                              ?? new List<DockPluginDefinition>();

                next = entries
                    .Where(p => string.Equals(p.TargetApp, "CrispDock", StringComparison.OrdinalIgnoreCase))
                    .Where(p => p.Enabled)
                    .Where(p => IsSupportedEntryType(p.EntryType))
                    .Where(p => !string.IsNullOrWhiteSpace(p.Id))
                    .GroupBy(p => p.Id, StringComparer.OrdinalIgnoreCase)
                    .Select(g => g.First())
                    .ToList();
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine("DynamicPluginService.Reload failed: " + ex);
            next = new List<DockPluginDefinition>();
        }

        lock (_gate) _plugins = next;
    }

    private static bool IsSupportedEntryType(string? entryType)
    {
        var value = (entryType ?? string.Empty).Trim();
        return value.Equals("workflow", StringComparison.OrdinalIgnoreCase)
            || value.Equals("action", StringComparison.OrdinalIgnoreCase);
    }

    private void TryStartWatcher()
    {
        try
        {
            Directory.CreateDirectory(_suiteDir);
            _watcher = new FileSystemWatcher(_suiteDir, "active-plugins.json")
            {
                NotifyFilter = NotifyFilters.FileName
                             | NotifyFilters.LastWrite
                             | NotifyFilters.Size
                             | NotifyFilters.CreationTime,
                IncludeSubdirectories = false,
                EnableRaisingEvents = true
            };
            _watcher.Changed += OnFileChanged;
            _watcher.Created += OnFileChanged;
            _watcher.Renamed += OnFileChanged;
            _watcher.Deleted += OnFileChanged;
        }
        catch (Exception ex)
        {
            Debug.WriteLine("DynamicPluginService watcher failed: " + ex);
            try { _watcher?.Dispose(); } catch { }
            _watcher = null;
        }
    }

    private void OnFileChanged(object sender, FileSystemEventArgs e)
    {
        try { _debounce?.Dispose(); } catch { }
        _debounce = new System.Threading.Timer(_ =>
        {
            try
            {
                Reload();
                var handler = Changed;
                if (handler == null) return;
                if (_sync != null) _sync.Post(__ => handler(), null);
                else handler();
            }
            catch (Exception ex)
            {
                Debug.WriteLine("DynamicPluginService change handling failed: " + ex);
            }
        }, null, 250, Timeout.Infinite);
    }

    public DockPluginRunResult Execute(DockPluginDefinition plugin, IReadOnlyList<string> files)
    {
        if (plugin == null) return DockPluginRunResult.Fail("Plugin fehlt.");

        var paths = NormalizeFiles(files);
        var payload = (plugin.ScriptOrPayload ?? string.Empty).Trim();
        if (payload.Length == 0)
            return DockPluginRunResult.Fail("Plugin hat kein Script/Payload.");

        var pluginDir = Path.Combine(_pluginsDir, plugin.Id ?? string.Empty);
        try { Directory.CreateDirectory(pluginDir); } catch { }

        if (payload.StartsWith("{", StringComparison.Ordinal))
        {
            try
            {
                using var doc = JsonDocument.Parse(payload);
                if (doc.RootElement.ValueKind == JsonValueKind.Object)
                {
                    var root = doc.RootElement;
                    var action = FirstNonEmpty(
                        GetString(root, "action"),
                        GetString(root, "type")).Trim().ToLowerInvariant();

                    switch (action)
                    {
                        case "powershell":
                        case "ps1":
                        case "script":
                            return RunPowerShellAction(root, pluginDir, paths);

                        case "process":
                        case "run":
                        case "exec":
                        case "execute":
                            return RunProcessAction(root, pluginDir, paths);

                        case "openurl":
                        case "url":
                        case "open":
                            return RunOpenUrlAction(root, paths);

                        case "copytext":
                        case "copy":
                            return RunCopyTextAction(root, paths);
                    }
                }
            }
            catch (JsonException ex)
            {
                return DockPluginRunResult.Fail("Ungültiges Plugin-JSON: " + ex.Message);
            }
            catch (Exception ex)
            {
                Debug.WriteLine("DynamicPluginService.Execute failed: " + ex);
                return DockPluginRunResult.Fail(ex.Message);
            }
        }

        // Direct URL payload.
        if (payload.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || payload.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            OpenUrl(SubstituteText(payload, paths));
            return DockPluginRunResult.Ok();
        }

        // Direct .ps1 payload path.
        if (payload.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase))
        {
            return RunPowerShellFile(pluginDir, payload, "", paths);
        }

        // Fallback: treat plain text payload as copyText.
        CopyToClipboard(SubstituteText(payload, paths));
        return DockPluginRunResult.Ok("In Zwischenablage kopiert");
    }

    private DockPluginRunResult RunPowerShellAction(JsonElement root, string pluginDir, IReadOnlyList<string> paths)
    {
        var scriptValue = FirstNonEmpty(
            GetString(root, "scriptFile"),
            GetString(root, "file"),
            GetString(root, "path"),
            GetString(root, "script"));
        var argsTemplate = FirstNonEmpty(GetString(root, "args"), GetString(root, "arguments"));

        var scriptPath = ResolvePluginFile(pluginDir, scriptValue);
        if (scriptPath == null && string.IsNullOrWhiteSpace(scriptValue))
            scriptPath = FindFirstPowerShellScript(pluginDir);

        if (scriptPath != null)
            return RunPowerShellFile(pluginDir, scriptPath, argsTemplate, paths);

        // Inline command fallback, e.g. { "action":"powershell", "command":"..." }
        var inline = FirstNonEmpty(
            GetString(root, "command"),
            GetString(root, "code"),
            scriptValue);

        if (string.IsNullOrWhiteSpace(inline))
            return DockPluginRunResult.Fail("powershell: scriptFile/.ps1 fehlt.");

        inline = SubstituteCommand(inline, paths, pluginDir);
        var arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -Command {Quote(inline)}";
        StartHidden("powershell.exe", arguments, pluginDir);
        return DockPluginRunResult.Ok();
    }

    private DockPluginRunResult RunPowerShellFile(string pluginDir, string script, string argsTemplate, IReadOnlyList<string> paths)
    {
        var fullPath = ResolvePluginFile(pluginDir, script) ?? script;
        if (string.IsNullOrWhiteSpace(fullPath) || !File.Exists(fullPath))
            return DockPluginRunResult.Fail($"Script nicht gefunden: {script}");

        var args = BuildArguments(argsTemplate, paths, pluginDir);
        var arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File {Quote(fullPath)}";
        if (!string.IsNullOrWhiteSpace(args)) arguments += " " + args;

        StartHidden("powershell.exe", arguments, pluginDir);
        return DockPluginRunResult.Ok();
    }

    private DockPluginRunResult RunProcessAction(JsonElement root, string pluginDir, IReadOnlyList<string> paths)
    {
        var file = FirstNonEmpty(
            GetString(root, "file"),
            GetString(root, "path"),
            GetString(root, "exe"),
            GetString(root, "target"),
            GetString(root, "command"));

        file = SubstituteText(file, paths);
        if (string.IsNullOrWhiteSpace(file))
            return DockPluginRunResult.Fail("process: file/exe fehlt.");

        var resolved = ResolveProcessTarget(pluginDir, file);
        var args = BuildArguments(
            FirstNonEmpty(GetString(root, "args"), GetString(root, "arguments")),
            paths,
            pluginDir);
        var workingDir = GetString(root, "workingDirectory");
        if (string.IsNullOrWhiteSpace(workingDir)) workingDir = pluginDir;

        var extension = Path.GetExtension(resolved);
        try
        {
            if (extension.Equals(".ps1", StringComparison.OrdinalIgnoreCase))
                return RunPowerShellFile(pluginDir, resolved, args, paths);

            if (extension.Equals(".bat", StringComparison.OrdinalIgnoreCase)
                || extension.Equals(".cmd", StringComparison.OrdinalIgnoreCase))
            {
                var cmdArgs = $"/d /s /c \"{Quote(resolved)} {args}\"".TrimEnd();
                StartHidden("cmd.exe", cmdArgs, workingDir);
                return DockPluginRunResult.Ok();
            }

            StartHidden(resolved, args, workingDir);
            return DockPluginRunResult.Ok();
        }
        catch (Exception ex)
        {
            Debug.WriteLine("DynamicPluginService process failed: " + ex);
            return DockPluginRunResult.Fail(ex.Message);
        }
    }

    private static DockPluginRunResult RunOpenUrlAction(JsonElement root, IReadOnlyList<string> paths)
    {
        var url = FirstNonEmpty(
            GetString(root, "url"),
            GetString(root, "target"),
            GetString(root, "file"));

        if (string.IsNullOrWhiteSpace(url))
        {
            if (paths.Count > 0) url = paths[0];
            else return DockPluginRunResult.Fail("openUrl: url fehlt.");
        }

        OpenUrl(SubstituteText(url, paths));
        return DockPluginRunResult.Ok();
    }

    private static DockPluginRunResult RunCopyTextAction(JsonElement root, IReadOnlyList<string> paths)
    {
        var text = FirstNonEmpty(GetString(root, "text"), GetString(root, "value"));
        if (string.IsNullOrWhiteSpace(text))
            text = string.Join(Environment.NewLine, paths);

        CopyToClipboard(SubstituteText(text, paths));
        return DockPluginRunResult.Ok("In Zwischenablage kopiert");
    }

    private static List<string> NormalizeFiles(IReadOnlyList<string>? files)
    {
        if (files == null || files.Count == 0) return new List<string>();
        return files
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p.Trim())
            .Where(p => File.Exists(p) || Directory.Exists(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string ResolvePluginFile(string pluginDir, string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        try
        {
            var candidate = Path.IsPathRooted(value)
                ? value
                : Path.Combine(pluginDir, value);
            candidate = Path.GetFullPath(candidate);
            return File.Exists(candidate) ? candidate : "";
        }
        catch
        {
            return "";
        }
    }

    private static string FindFirstPowerShellScript(string pluginDir)
    {
        try
        {
            if (!Directory.Exists(pluginDir)) return "";
            return Directory.EnumerateFiles(pluginDir, "*.ps1", SearchOption.TopDirectoryOnly)
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault() ?? "";
        }
        catch
        {
            return "";
        }
    }

    private static string ResolveProcessTarget(string pluginDir, string file)
    {
        try
        {
            if (File.Exists(file)) return Path.GetFullPath(file);
            var combined = Path.Combine(pluginDir, file);
            if (File.Exists(combined)) return Path.GetFullPath(combined);
        }
        catch { }
        return file;
    }

    private static string BuildArguments(string? template, IReadOnlyList<string> paths, string pluginDir)
    {
        var fileArgs = string.Join(" ", paths.Select(Quote));
        var firstQuoted = paths.Count > 0 ? Quote(paths[0]) : "";
        var filesRaw = string.Join(" ", paths);
        var firstRaw = paths.Count > 0 ? paths[0] : "";

        var result = template ?? string.Empty;
        var hasFilesPlaceholder = result.Contains("{files}", StringComparison.OrdinalIgnoreCase)
                               || result.Contains("{file}", StringComparison.OrdinalIgnoreCase);

        result = result
            .Replace("{files:raw}", filesRaw, StringComparison.OrdinalIgnoreCase)
            .Replace("{file:raw}", firstRaw, StringComparison.OrdinalIgnoreCase)
            .Replace("{files}", fileArgs, StringComparison.OrdinalIgnoreCase)
            .Replace("{file}", firstQuoted, StringComparison.OrdinalIgnoreCase)
            .Replace("{pluginDir}", Quote(pluginDir), StringComparison.OrdinalIgnoreCase);

        if (!hasFilesPlaceholder && !string.IsNullOrWhiteSpace(fileArgs))
            result = string.IsNullOrWhiteSpace(result) ? fileArgs : result + " " + fileArgs;

        return result.Trim();
    }

    private static string SubstituteCommand(string template, IReadOnlyList<string> paths, string pluginDir)
    {
        var fileArgs = string.Join(" ", paths.Select(Quote));
        var firstQuoted = paths.Count > 0 ? Quote(paths[0]) : "";
        return (template ?? string.Empty)
            .Replace("{files:raw}", string.Join(" ", paths), StringComparison.OrdinalIgnoreCase)
            .Replace("{file:raw}", paths.Count > 0 ? paths[0] : "", StringComparison.OrdinalIgnoreCase)
            .Replace("{files}", fileArgs, StringComparison.OrdinalIgnoreCase)
            .Replace("{file}", firstQuoted, StringComparison.OrdinalIgnoreCase)
            .Replace("{pluginDir}", pluginDir, StringComparison.OrdinalIgnoreCase);
    }

    private static string SubstituteText(string template, IReadOnlyList<string> paths)
    {
        var filesText = string.Join(Environment.NewLine, paths);
        var first = paths.Count > 0 ? paths[0] : "";
        var filesUri = string.Join("%0A", paths.Select(Uri.EscapeDataString));
        var firstUri = paths.Count > 0 ? Uri.EscapeDataString(first) : "";

        return (template ?? string.Empty)
            .Replace("{files:uri}", filesUri, StringComparison.OrdinalIgnoreCase)
            .Replace("{file:uri}", firstUri, StringComparison.OrdinalIgnoreCase)
            .Replace("{files}", filesText, StringComparison.OrdinalIgnoreCase)
            .Replace("{file}", first, StringComparison.OrdinalIgnoreCase);
    }

    private static string GetString(JsonElement root, string name)
    {
        foreach (var property in root.EnumerateObject())
        {
            if (property.Name.Equals(name, StringComparison.OrdinalIgnoreCase)
                && property.Value.ValueKind == JsonValueKind.String)
            {
                return property.Value.GetString() ?? "";
            }
        }
        return "";
    }

    private static string FirstNonEmpty(params string[] values)
        => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? "";

    /// <summary>Quotes a single Windows command-line argument.</summary>
    private static string Quote(string value)
    {
        if (string.IsNullOrEmpty(value)) return "\"\"";
        if (value.IndexOfAny(new[] { ' ', '\t', '\n', '\v', '"' }) < 0) return value;

        var builder = new StringBuilder();
        builder.Append('"');
        var backslashes = 0;
        foreach (var c in value)
        {
            if (c == '\\')
            {
                backslashes++;
                continue;
            }

            if (c == '"')
            {
                builder.Append('\\', backslashes * 2 + 1);
                builder.Append('"');
                backslashes = 0;
                continue;
            }

            if (backslashes > 0)
            {
                builder.Append('\\', backslashes);
                backslashes = 0;
            }
            builder.Append(c);
        }

        if (backslashes > 0) builder.Append('\\', backslashes * 2);
        builder.Append('"');
        return builder.ToString();
    }

    private static void StartHidden(string fileName, string arguments, string workingDirectory)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            WorkingDirectory = string.IsNullOrWhiteSpace(workingDirectory)
                ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
                : workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        };

        using var process = Process.Start(psi);
    }

    private static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { Debug.WriteLine("DynamicPluginService.OpenUrl failed: " + ex); }
    }

    private static void CopyToClipboard(string text)
    {
        try
        {
            if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
            {
                Clipboard.SetText(text ?? string.Empty);
                return;
            }

            var thread = new Thread(() =>
            {
                try { Clipboard.SetText(text ?? string.Empty); }
                catch (Exception ex) { Debug.WriteLine("DynamicPluginService clipboard failed: " + ex); }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
            thread.Join(1500);
        }
        catch (Exception ex)
        {
            Debug.WriteLine("DynamicPluginService.CopyToClipboard failed: " + ex);
        }
    }

    public void Dispose()
    {
        try { _watcher?.Dispose(); } catch { }
        _watcher = null;

        try { _debounce?.Dispose(); } catch { }
        _debounce = null;

        _started = false;
    }
}
