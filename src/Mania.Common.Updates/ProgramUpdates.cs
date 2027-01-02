namespace Mania.Common.Updates;

/// <summary>How a look for an update that the user asked for ended.</summary>
public enum UpdateAnswer { NotInstalled, UpToDate, Available, Ready, Failed }

/// <summary>
/// A Mania program's own updates: whether to look as it starts, and the looks made by the schedule while it runs.
///
/// As it starts, the program does the look, the download and the restart itself, with its splash screen showing each step.
/// An update the schedule finds is only downloaded, and <see cref="Ready"/> is raised: the program offers to install it. Left
/// alone, Velopack puts it in place the next time the program starts. "Check now" downloads nothing until the user says so.
///
/// Once the user has chosen to install, from either, <see cref="InstallAsync"/> does the rest: the program closes, the update
/// goes in and the program opens again, with nothing more to press.
/// </summary>
public sealed class ProgramUpdates : IDisposable
{
    /// <summary>How often a running program asks itself whether a look is due. Short, because a PC that sleeps stops the clock.</summary>
    private static readonly TimeSpan LookAtClock = TimeSpan.FromMinutes(30), SoonAfterStart = TimeSpan.FromMinutes(1),
        Patience = TimeSpan.FromSeconds(30), LookAgain = TimeSpan.FromMilliseconds(500);

    /// <summary>A window on its way out needs a moment; only a longer wait is worth telling the user about.</summary>
    private const int LooksBeforeSaying = 4;

    private readonly IUpdateSource _source;
    private readonly Func<DateTime> _now;
    private readonly SemaphoreSlim _one = new(1, 1);
    private Timer? _clock;
    private bool _installing;

    public ProgramUpdates(IUpdateSource source, UpdateSettings settings, Func<DateTime>? utcNow = null)
    {
        (_source, Settings, _now) = (source, settings, utcNow ?? (() => DateTime.UtcNow));
    }

    public UpdateSettings Settings { get; }

    public bool IsInstalled => _source.IsInstalled;

    public string? CurrentVersion => _source.CurrentVersion;

    /// <summary>The version that is downloaded and waits for a restart; null when there is none.</summary>
    public string? ReadyVersion { get; private set; }

    /// <summary>The newer version <see cref="CheckNowAsync"/> found; null when there is none.</summary>
    public string? AvailableVersion { get; private set; }

    /// <summary>
    /// The schedule has downloaded an update, to be offered. Raised on a background thread, once for each version, and not for
    /// one the user is already having installed.
    /// </summary>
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

    /// <summary>At start-up, for a program that has things to put away first: call this, then close the program.</summary>
    public void ApplyAfterExit() => _source.ApplyAfterExit();

    /// <summary>
    /// The user wants the downloaded update now: closes the program, puts the update in place and opens the program again.
    /// While the program can't close, this waits and then does it, so the choice is made once. Call on the UI thread.
    /// </summary>
    /// <param name="free">Whether the program can close now: nothing is under way that closing would cut short.</param>
    /// <param name="waiting">It can't close yet, and hasn't been able to for a moment: say what it waits for.</param>
    /// <param name="close">Closes the program. False when it stays open after all: the update then waits for the next start.</param>
    public async Task InstallAsync(Func<bool> free, Action waiting, Func<bool> close)
    {
        if (ReadyVersion == null || _installing) return;
        _installing = true;
        try
        {
            for (int looks = 1; !free(); looks++)
            {
                if (looks == LooksBeforeSaying) waiting();
                await Task.Delay(LookAgain);                    // back on the UI thread: the program is asked and closed there
            }
            // Closed first: what puts the update in place may not wait for the program, and would end it halfway.
            if (close()) _source.ApplyAfterExit();
        }
        finally { _installing = false; }
    }

    /// <summary>"Check now": says whether there is an update, and downloads nothing. Never throws.</summary>
    public Task<UpdateAnswer> CheckNowAsync() => OneAtATime(async () =>
    {
        AvailableVersion = await FindAsync(Patience).ConfigureAwait(false);
        return AvailableVersion is null ? UpdateAnswer.UpToDate : AvailableVersion == ReadyVersion ? UpdateAnswer.Ready : UpdateAnswer.Available;
    });

    /// <summary>
    /// "Download and install", after <see cref="CheckNowAsync"/>: downloads that version. When the answer is Ready, go straight
    /// on with <see cref="InstallAsync"/>, also if the window the user asked in has been closed. Never throws.
    /// </summary>
    public Task<UpdateAnswer> GetAsync(Action<int>? percent = null) => OneAtATime(async () =>
    {
        if (AvailableVersion is not { } version) return UpdateAnswer.UpToDate;
        await GetReady(version, percent).ConfigureAwait(false);
        return UpdateAnswer.Ready;
    });

    /// <summary>The schedule's look: an update there is gets downloaded as well. Never throws.</summary>
    public Task<UpdateAnswer> LookAsync() => OneAtATime(async () =>
    {
        if (await FindAsync(Patience).ConfigureAwait(false) is not { } version) return UpdateAnswer.UpToDate;
        if (await GetReady(version, null).ConfigureAwait(false)) Ready?.Invoke(version);
        return UpdateAnswer.Ready;
    });

    /// <summary>True when it was downloaded just now.</summary>
    private async Task<bool> GetReady(string version, Action<int>? percent)
    {
        if (version == ReadyVersion) return false;
        await DownloadAsync(percent).ConfigureAwait(false);
        ReadyVersion = version;
        return true;
    }

    private async Task<UpdateAnswer> OneAtATime(Func<Task<UpdateAnswer>> work)
    {
        if (!IsInstalled) return UpdateAnswer.NotInstalled;
        await _one.WaitAsync().ConfigureAwait(false);
        try { return await work().ConfigureAwait(false); }
        catch (Exception) { return UpdateAnswer.Failed; }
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
