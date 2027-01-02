using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http.Json;
using System.Text.Json;

namespace Mania.Common.Ai;

/// <summary>
/// The one Ollama the Mania programs share, in a folder of its own: downloaded from Ollama's releases as its portable build,
/// unpacked, and started by whichever program needs it first. It runs until the last program using it has closed, in whatever
/// order they close (see <see cref="OllamaHold"/>). Its models are kept in the same folder, so everything
/// the AI takes up is in one place and nothing is installed into Windows. An Ollama the user installed
/// themselves is used as it is whenever it is running, and never stopped.
/// </summary>
public sealed class OllamaLocal(HttpClient http, string folder, string downloadsFolder, string baseUrl = "http://localhost:11434") : IDisposable
{
    /// <summary>
    /// Said when a model gave no answer in the time allowed. On a PC that normally answers in seconds the usual
    /// cause is another program (a 3D render, a game) keeping the graphics card busy.
    /// </summary>
    public const string TooSlow = "Ollama took too long to answer. Another program may be using the graphics card: try again when it has finished, or pick a smaller model in Settings > AI Engine.";

    /// <summary>Ollama's portable build for 64-bit Windows, in each release.</summary>
    public const string Asset = "ollama-windows-amd64.zip";

    /// <summary>Roughly what the program is to download and what it takes up unpacked, for telling the user before they start.</summary>
    public const string DownloadSize = "about 1.8 GB";
    public const string InstalledSize = "about 3.6 GB";

    private readonly Lock _life = new();
    private OllamaHold? _hold;
    private Process? _started;
    private bool _closed;

    /// <summary>True when the one started here is under the hold, so that it is for the last program to stop.</summary>
    private bool _shared;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public string Folder => folder;

    public string ExePath => Path.Combine(folder, "ollama.exe");

    /// <summary>Where the shared copy keeps its models.</summary>
    public string ModelsFolder => Path.Combine(folder, "models");

    /// <summary>True when the Mania programs have a copy.</summary>
    public bool IsInstalled => File.Exists(ExePath);

    /// <summary>The space the shared copy and its models take up.</summary>
    public long UsedBytes()
    {
        try
        {
            return Directory.Exists(folder)
                ? new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length)
                : 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    /// <summary>True when an Ollama answers on this PC, whoever started it.</summary>
    public async Task<bool> IsRunningAsync(CancellationToken ct)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(3));
            using var response = await http.GetAsync(baseUrl.TrimEnd('/') + "/api/version", timeout.Token).ConfigureAwait(false);
            return response.IsSuccessStatusCode;
        }
        catch (Exception e) when (e is HttpRequestException || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            return false;
        }
    }

    /// <summary>
    /// Makes sure an Ollama is answering: one already running is left alone, otherwise the shared
    /// copy is started. False when there is none to start, or it didn't come up. Either way the shared copy then keeps
    /// running at least until this is disposed of, also when another program started it.
    /// </summary>
    public async Task<bool> EnsureRunningAsync(CancellationToken ct)
    {
        Hold();
        if (await IsRunningAsync(ct).ConfigureAwait(false))
            return true;
        if (!IsInstalled)
            return false;
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (await IsRunningAsync(ct).ConfigureAwait(false))
                return true;
            if (!StartIfStopped())
                return false;
            // It takes a moment to open its port.
            for (var i = 0; i < 40; i++)
            {
                if (await IsRunningAsync(ct).ConfigureAwait(false))
                    return true;
                // Two programs may start one at the same moment. The second finds the port taken and ends, and the first one's is used.
                if (HasStopped())
                    return false;
                await Task.Delay(500, ct).ConfigureAwait(false);
            }
            return false;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Takes a share in the shared copy, so that it isn't stopped while this program is open.</summary>
    private void Hold()
    {
        lock (_life)
        {
            if (!_closed)
                _hold ??= OllamaHold.Take(folder);
        }
    }

    private bool HasStopped()
    {
        lock (_life)
            return _closed || (_started is null or { HasExited: true } && _hold is not { InUse: true });
    }

    /// <summary>Starts the shared copy unless the one started here is still going. False when it can't be started.</summary>
    private bool StartIfStopped()
    {
        lock (_life)
        {
            // Closing waits for this, so nothing is started that nobody would stop.
            if (_closed)
                return false;
            if (_started is { HasExited: false })
                return true;
            _started?.Dispose();
            _started = null;
            var start = new ProcessStartInfo(ExePath, "serve")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = folder,
            };
            start.Environment["OLLAMA_MODELS"] = ModelsFolder;
            try
            {
                Directory.CreateDirectory(ModelsFolder);
                _started = Process.Start(start);
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException)
            {
                return false;
            }
            _shared = _started is not null && _hold is not null && _hold.Add(_started);
            return _started is not null;
        }
    }

    /// <summary>Where the newest release's Windows build is, with its version and size.</summary>
    public async Task<(string Url, string Version, long Size)> FindLatestAsync(CancellationToken ct)
    {
        using var doc = JsonDocument.Parse(await http.GetStringAsync("https://api.github.com/repos/ollama/ollama/releases/latest", ct).ConfigureAwait(false));
        return ParseRelease(doc.RootElement) ?? throw new AiChatException("Ollama's latest release has no Windows download. Use Get Ollama to install it yourself.");
    }

    internal static (string Url, string Version, long Size)? ParseRelease(JsonElement release)
    {
        if (release.ValueKind != JsonValueKind.Object || !release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
            return null;
        var version = release.TryGetProperty("tag_name", out var tag) ? (tag.GetString() ?? "").TrimStart('v') : "";
        foreach (var asset in assets.EnumerateArray())
        {
            if (asset.TryGetProperty("name", out var name) && name.GetString() == Asset
                && asset.TryGetProperty("browser_download_url", out var url) && url.GetString() is { } address
                // Only Ollama's own releases on GitHub are ever downloaded and run.
                && address.StartsWith("https://github.com/ollama/ollama/releases/download/", StringComparison.Ordinal))
                return (address, version, asset.TryGetProperty("size", out var size) && size.TryGetInt64(out var bytes) ? bytes : 0);
        }
        return null;
    }

    /// <summary>Downloads Ollama into the folder and starts it. Reports a stage and how far along it is (0 to 1).</summary>
    public async Task<string> InstallAsync(IProgress<(string Status, double Fraction)> progress, CancellationToken ct)
    {
        progress.Report(("Finding the newest Ollama…", 0));
        string url, version;
        try
        {
            (url, version, _) = await FindLatestAsync(ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException)
        {
            throw new AiChatException("Couldn't reach Ollama's download page. Check your connection and try again.", e);
        }
        Directory.CreateDirectory(downloadsFolder);
        var zip = Path.Combine(downloadsFolder, Asset);
        try
        {
            using (var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                var total = response.Content.Headers.ContentLength ?? 0;
                await using var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                await using var file = File.Create(zip + ".part");
                var buffer = new byte[1 << 17];
                long read = 0, reported = 0;
                int n;
                while ((n = await source.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    await file.WriteAsync(buffer.AsMemory(0, n), ct).ConfigureAwait(false);
                    read += n;
                    if (read - reported > 4 << 20)
                    {
                        reported = read;
                        progress.Report(total > 0
                            ? ($"Downloading Ollama {version}: {read / 1048576.0:N0} of {total / 1048576.0:N0} MB", 0.85 * read / total)
                            : ($"Downloading Ollama {version}: {read / 1048576.0:N0} MB", 0.4));
                    }
                }
            }
            File.Move(zip + ".part", zip, overwrite: true);
            progress.Report(("Unpacking Ollama…", 0.88));
            await _gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                // It must not be running while its files are replaced.
                StopForEveryone();
                await Task.Run(() => Unpack(zip, folder), ct).ConfigureAwait(false);
            }
            finally
            {
                _gate.Release();
            }
        }
        catch (HttpRequestException e)
        {
            throw new AiChatException("The download of Ollama stopped: " + e.Message, e);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            throw new AiChatException("Ollama couldn't be unpacked: " + e.Message, e);
        }
        finally
        {
            foreach (var leftover in new[] { zip, zip + ".part" })
            {
                try
                {
                    File.Delete(leftover);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                }
            }
        }
        if (!IsInstalled)
            throw new AiChatException("Ollama's download didn't hold the program. Use Get Ollama to install it yourself.");
        progress.Report(("Starting Ollama…", 0.97));
        if (!await EnsureRunningAsync(ct).ConfigureAwait(false))
            throw new AiChatException("Ollama was installed but didn't start. Press Check again.");
        return version;
    }

    /// <summary>
    /// Unpacks Ollama with its program last. The other Mania programs start it as soon as they see that file, and must not
    /// do so while what it needs is still missing.
    /// </summary>
    internal static void Unpack(string zip, string folder)
    {
        Directory.CreateDirectory(folder);
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
        var exe = Path.Combine(root, "ollama.exe");
        File.Delete(exe);
        using var archive = ZipFile.OpenRead(zip);
        var ready = false;
        foreach (var entry in archive.Entries)
        {
            var target = Path.GetFullPath(Path.Combine(root, entry.FullName));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The download holds a file that would land outside Ollama's folder.");
            if (entry.Name.Length == 0)
            {
                Directory.CreateDirectory(target);
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            var program = string.Equals(target, exe, StringComparison.OrdinalIgnoreCase);
            entry.ExtractToFile(program ? exe + ".new" : target, overwrite: true);
            ready |= program;
        }
        if (ready)
            File.Move(exe + ".new", exe, overwrite: true);
    }

    /// <summary>Stops the shared copy whichever Mania program started it. One the user installed is left alone.</summary>
    private void StopForEveryone()
    {
        Hold();
        lock (_life)
        {
            _hold?.StopAll();
            StopStarted();
        }
    }

    private void StopStarted()
    {
        try
        {
            if (_started is { HasExited: false })
            {
                _started.Kill(entireProcessTree: true);
                _started.WaitForExit(5000);
            }
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException or AggregateException)
        {
        }
        _started?.Dispose();
        _started = null;
    }

    /// <summary>
    /// Lets go of the shared copy as the program closes. It is stopped only when no other Mania program is using it; one
    /// the user runs themselves is left alone.
    /// </summary>
    public void Dispose()
    {
        lock (_life)
        {
            _closed = true;
            if (!_shared)
                StopStarted();
            _started?.Dispose();
            _started = null;
            _hold?.Dispose();
            _hold = null;
        }
    }

    /// <summary>Downloads a model into Ollama, reporting how far it has got (0 to 1, or -1 while it isn't known).</summary>
    public static async Task PullAsync(HttpClient http, string model, IProgress<(string Status, double Fraction)> progress, CancellationToken ct,
                                       string baseUrl = "http://localhost:11434")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, baseUrl.TrimEnd('/') + "/api/pull")
        {
            Content = JsonContent.Create(new { model, stream = true }),
        };
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        }
        catch (HttpRequestException e)
        {
            throw new AiChatException("Ollama isn't running. Install it, or start it from the Start menu.", e);
        }
        using (response)
        {
            if (!response.IsSuccessStatusCode)
                throw new AiChatException($"Ollama couldn't download {model} ({(int)response.StatusCode}).");
            using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false));
            while (await reader.ReadLineAsync(ct).ConfigureAwait(false) is { } line)
            {
                if (line.Length == 0)
                    continue;
                using var doc = JsonDocument.Parse(line);
                var root = doc.RootElement;
                if (root.TryGetProperty("error", out var error))
                    throw new AiChatException("Ollama couldn't download the model: " + error.GetString());
                var status = root.TryGetProperty("status", out var s) ? s.GetString() ?? "" : "";
                var fraction = root.TryGetProperty("total", out var t) && t.TryGetInt64(out var total) && total > 0
                               && root.TryGetProperty("completed", out var c) && c.TryGetInt64(out var done)
                    ? (double)done / total
                    : -1;
                progress.Report((status, fraction));
            }
        }
    }

    /// <summary>The models Ollama has downloaded, or null when Ollama isn't running.</summary>
    public static async Task<IReadOnlyList<string>?> ModelsAsync(HttpClient http, CancellationToken ct, string baseUrl = "http://localhost:11434")
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(4));
            using var doc = JsonDocument.Parse(await http.GetStringAsync(baseUrl.TrimEnd('/') + "/api/tags", timeout.Token).ConfigureAwait(false));
            return doc.RootElement.GetProperty("models").EnumerateArray()
                .Select(m => m.GetProperty("name").GetString()).OfType<string>().ToList();
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException)
        {
            return null;
        }
    }
}
