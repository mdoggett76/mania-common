namespace Mania.Common.Updates;

/// <summary>How a look for an update that the user asked for ended.</summary>
public enum UpdateAnswer { NotInstalled, UpToDate, Ready, Failed }

/// <summary>
/// A Mania program's own updates: whether to look as it starts, and the looks made by the schedule while it runs.
///
/// As it starts, the program does the look, the download and the restart itself, with its splash screen showing each step.
/// An update found while it runs is only downloaded, and <see cref="Ready"/> is raised: the program offers a restart. Left
/// alone, Velopack puts it in place the next time the program starts.
/// </summary>
public sealed class ProgramUpdates : IDisposable
{
    /// <summary>How often a running program asks itself whether a look is due. Short, because a PC that sleeps stops the clock.</summary>
    private static readonly TimeSpan LookAtClock = TimeSpan.FromMinutes(30), SoonAfterStart = TimeSpan.FromMinutes(1);

    private readonly IUpdateSource _source;
    private readonly Func<DateTime> _now;
    private readonly SemaphoreSlim _one = new(1, 1);
    private Timer? _clock;

    public ProgramUpdates(IUpdateSource source, UpdateSettings settings, Func<DateTime>? utcNow = null)
    {
        (_source, Settings, _now) = (source, settings, utcNow ?? (() => DateTime.UtcNow));
    }

    public UpdateSettings Settings { get; }

    public bool IsInstalled => _source.IsInstalled;

    public string? CurrentVersion => _source.CurrentVersion;

    /// <summary>The version that is downloaded and waits for a restart; null when there is none.</summary>
    public string? ReadyVersion { get; private set; }

    /// <summary>An update has been downloaded while the program runs. Raised on a background thread, once for each version.</summary>
    public event Action<string>? Ready;

    /// <summary>Whether to look as the program starts: the user wants that, or a scheduled look fell due while it was closed.</summary>
    public bool WantedAtStart => IsInstalled && (Settings.Choices.OnStartup || Settings.IsDue(_now()));

    /// <summary>
    /// The newer version there is, or null. Throws when there is no answer, and <see cref="TimeoutException"/> when it takes
    /// longer than <paramref name="patience"/>.
    /// </summary>
    public async Task<string?> FindAsync(TimeSpan patience)
    {
        if (!IsInstalled) return null;
        var version = await _source.FindAsync().WaitAsync(patience).ConfigureAwait(false);
        Settings.Checked(_now());
        return version;
    }

    /// <summary>Downloads what <see cref="FindAsync"/> found, reporting 0 to 100.</summary>
    public Task DownloadAsync(Action<int>? percent = null) => _source.DownloadAsync(percent);

    public void ApplyAndRestart() => _source.ApplyAndRestart();

    /// <summary>For a program that has things to put away first: call this, then close the program.</summary>
    public void ApplyAfterExit() => _source.ApplyAfterExit();

    /// <summary>Looks and downloads, for "Check now" and the schedule. Never throws.</summary>
    public async Task<UpdateAnswer> LookAsync()
    {
        if (!IsInstalled) return UpdateAnswer.NotInstalled;
        await _one.WaitAsync().ConfigureAwait(false);
        try
        {
            if (await FindAsync(TimeSpan.FromSeconds(30)).ConfigureAwait(false) is not { } version) return UpdateAnswer.UpToDate;
            if (version != ReadyVersion)
            {
                await DownloadAsync().ConfigureAwait(false);
                ReadyVersion = version;
                Ready?.Invoke(version);
            }
            return UpdateAnswer.Ready;
        }
        catch (Exception)
        {
            return UpdateAnswer.Failed;
        }
        finally { _one.Release(); }
    }

    /// <summary>One look at the clock: looks for an update if the schedule wants it now.</summary>
    public async Task LookIfDueAsync()
    {
        if (IsInstalled && Settings.IsDue(_now())) await LookAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Keeps to the schedule from now on. Call once, when the main window is up. The choices are read each time, so a
    /// change in the settings counts straight away.
    /// </summary>
    /// <param name="startedHidden">The program started without a splash screen, so the look at start-up is made here.</param>
    public void Watch(bool startedHidden = false)
    {
        if (!IsInstalled || _clock != null) return;
        bool first = startedHidden && Settings.Choices.OnStartup;
        _clock = new Timer(_ =>
        {
            var look = first ? LookAsync() : LookIfDueAsync();
            first = false;
            _ = look;
        }, null, SoonAfterStart, LookAtClock);
    }

    public void Dispose() => _clock?.Dispose();
}
