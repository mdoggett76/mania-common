using Mania.Common.Updates;

namespace Mania.Common.Updates.Tests;

public sealed class ProgramUpdatesTests : IDisposable
{
    private sealed class FakeSource : IUpdateSource
    {
        public bool IsInstalled { get; set; } = true;
        public string? CurrentVersion => "1.0.0";
        public string? Newer { get; set; }
        public bool Offline { get; set; }
        public int Looks, Downloads, Applied;

        public Task<string?> FindAsync()
        {
            Looks++;
            return Offline ? Task.FromException<string?>(new HttpRequestException("offline")) : Task.FromResult(Newer);
        }

        public Task DownloadAsync(Action<int>? percent)
        {
            Downloads++;
            return Task.CompletedTask;
        }

        public void ApplyAndRestart() { }
        public void ApplyAfterExit() => Applied++;
    }

    private readonly TempShared _shared = new();
    private readonly FakeSource _source = new();
    private DateTime _now = new(2027, 1, 31, 12, 0, 0, DateTimeKind.Utc);

    private UpdateSettings Settings(string program = "retro-mania") => new(_shared.Folder, program);

    private ProgramUpdates Updates() => new(_source, Settings(), () => _now);

    public void Dispose() => _shared.Dispose();

    [Fact]
    public void Until_someone_chooses_it_looks_at_start_up_only()
    {
        Assert.Equal(new UpdateChoices(true, UpdateSchedule.Never), Settings().Choices);
        Assert.Null(Settings().LastChecked);
        Assert.False(Settings().IsDue(_now));
        Assert.True(Updates().WantedAtStart);
        Assert.False(File.Exists(_shared.Folder.UpdatesFile));
    }

    [Fact]
    public void Each_program_keeps_its_own_choices_beside_what_this_version_does_not_know()
    {
        _shared.Write(_shared.Folder.UpdatesFile, """{"format":1,"later":1,"programs":{"retro-mania":{"extra":true}}}""");
        Assert.True(Settings().Save(new(false, UpdateSchedule.Monthly)));
        Assert.True(Settings("theme-mania").Save(new(true, UpdateSchedule.Daily)));

        Assert.Equal(new UpdateChoices(false, UpdateSchedule.Monthly), Settings().Choices);
        Assert.Equal(new UpdateChoices(true, UpdateSchedule.Daily), Settings("theme-mania").Choices);
        Assert.Equal(UpdateChoices.Usual, Settings("system-mania").Choices);
        var text = File.ReadAllText(_shared.Folder.UpdatesFile);
        Assert.Contains("\"later\"", text);
        Assert.Contains("\"extra\"", text);
    }

    [Theory]
    [InlineData(UpdateSchedule.Daily, "2027-02-01T12:00:00Z")]
    [InlineData(UpdateSchedule.Weekly, "2027-02-07T12:00:00Z")]
    [InlineData(UpdateSchedule.Monthly, "2027-02-28T12:00:00Z")]
    public void The_schedule_counts_from_the_last_look(UpdateSchedule schedule, string due)
    {
        var settings = Settings();
        settings.Save(new(false, schedule));
        Assert.True(settings.IsDue(_now));
        settings.Checked(_now);

        var at = DateTime.Parse(due).ToUniversalTime();
        Assert.False(Settings().IsDue(at.AddMinutes(-1)));
        Assert.True(Settings().IsDue(at));
        Assert.True(Settings().IsDue(_now.AddDays(-3)));      // the clock was wrong at the last look
    }

    [Theory]
    [InlineData(true, UpdateSchedule.Never, false, true)]
    [InlineData(true, UpdateSchedule.Weekly, false, true)]
    [InlineData(false, UpdateSchedule.Weekly, false, false)]
    [InlineData(false, UpdateSchedule.Weekly, true, true)]
    [InlineData(false, UpdateSchedule.Never, true, false)]
    public void At_start_up_either_setting_can_ask_for_a_look(bool onStartup, UpdateSchedule schedule, bool longAgo, bool wanted)
    {
        Settings().Save(new(onStartup, schedule));
        Settings().Checked(_now.AddDays(longAgo ? -40 : -1));
        Assert.Equal(wanted, Updates().WantedAtStart);
        _source.IsInstalled = false;
        Assert.False(Updates().WantedAtStart);
    }

    [Fact]
    public async Task A_running_program_downloads_an_update_and_says_so_once()
    {
        Settings().Save(new(false, UpdateSchedule.Daily));
        var updates = Updates();
        var said = new List<string>();
        updates.Ready += said.Add;

        await updates.LookIfDueAsync();
        await updates.LookIfDueAsync();                       // not due again yet
        Assert.Equal((1, 0), (_source.Looks, _source.Downloads));

        _source.Newer = "1.1.0";
        for (int day = 0; day < 2; day++)
        {
            _now = _now.AddDays(1);
            await updates.LookIfDueAsync();
        }
        Assert.Equal((3, 1), (_source.Looks, _source.Downloads));
        Assert.Equal(["1.1.0"], said);
        Assert.Equal("1.1.0", updates.ReadyVersion);

        _now = _now.AddDays(1);
        _source.Newer = "1.2.0";
        await updates.LookIfDueAsync();
        Assert.Equal(["1.1.0", "1.2.0"], said);
    }

    [Fact]
    public async Task Check_now_downloads_nothing_until_the_user_says_so()
    {
        var updates = Updates();
        var said = new List<string>();
        updates.Ready += said.Add;
        Assert.Equal(UpdateAnswer.UpToDate, await updates.CheckNowAsync());
        Assert.Equal(UpdateAnswer.UpToDate, await updates.GetAsync());

        _source.Newer = "1.1.0";
        Assert.Equal(UpdateAnswer.Available, await updates.CheckNowAsync());
        Assert.Equal(("1.1.0", null, 0), (updates.AvailableVersion, updates.ReadyVersion, _source.Downloads));
        Assert.Empty(said);

        Assert.Equal(UpdateAnswer.Ready, await updates.GetAsync());
        Assert.Equal(("1.1.0", 1), (updates.ReadyVersion, _source.Downloads));
        Assert.Empty(said);                                   // it is being installed, so it is not offered as well
        Assert.Equal(UpdateAnswer.Ready, await updates.CheckNowAsync());
        Assert.Equal(UpdateAnswer.Ready, await updates.GetAsync());
        Assert.Equal(1, _source.Downloads);
    }

    [Fact]
    public async Task An_update_the_user_chose_goes_in_once_the_program_is_free_to_close()
    {
        var updates = Updates();
        int asked = 0, told = 0, closed = 0;
        Task Install(int freeAfter, bool closes = true) => updates.InstallAsync(() => ++asked > freeAfter, () => told++, () => { closed++; return closes; });

        await Install(0);
        Assert.Equal((0, 0), (closed, _source.Applied));      // nothing is downloaded yet

        _source.Newer = "1.1.0";
        await updates.CheckNowAsync();
        await updates.GetAsync();
        await Install(0, closes: false);
        Assert.Equal((1, 0), (closed, _source.Applied));      // it stayed open: nothing may pull it down

        asked = 0;
        await Install(1);                                     // a window that is still closing
        Assert.Equal((2, 1, 0), (closed, _source.Applied, told));

        asked = 0;
        var waiting = Install(5);
        await Install(0);                                     // pressed again while it waits
        Assert.Equal(2, closed);
        await waiting;
        Assert.Equal((3, 2, 1), (closed, _source.Applied, told));
    }

    [Fact]
    public async Task A_look_that_fails_is_tried_again()
    {
        Settings().Save(new(false, UpdateSchedule.Monthly));
        var updates = Updates();
        _source.Offline = true;
        Assert.Equal(UpdateAnswer.Failed, await updates.LookAsync());
        Assert.Equal(UpdateAnswer.Failed, await updates.CheckNowAsync());
        Assert.Null(Settings().LastChecked);
        Assert.True(Settings().IsDue(_now));

        _source.Offline = false;
        Assert.Equal(UpdateAnswer.UpToDate, await updates.LookAsync());
        Assert.Equal(_now, Settings().LastChecked);
    }

    [Fact]
    public async Task A_file_that_cannot_be_used_is_left_alone_and_the_schedule_does_not_run_wild()
    {
        const string newer = """{"format":9,"programs":{"retro-mania":{"schedule":"daily"}}}""";
        _shared.Write(_shared.Folder.UpdatesFile, newer);
        Assert.Equal(UpdateChoices.Usual, Settings().Choices);
        Assert.False(Settings().Save(new(false, UpdateSchedule.Daily)));
        var settings = Settings();
        await new ProgramUpdates(_source, settings, () => _now).LookAsync();
        Assert.Equal(_now, settings.LastChecked);
        Assert.Equal(newer, File.ReadAllText(_shared.Folder.UpdatesFile));
    }

    [Fact]
    public async Task A_development_copy_never_looks()
    {
        _source.IsInstalled = false;
        Assert.Equal(UpdateAnswer.NotInstalled, await Updates().LookAsync());
        Assert.Null(await Updates().FindAsync(TimeSpan.FromSeconds(1)));
        Assert.Equal(0, _source.Looks);
    }

    [Fact]
    public void The_settings_can_be_used_where_Velopack_has_not_been_started()
    {
        using var updates = new ProgramUpdates(new GitHubUpdates("https://github.com/mdoggett76/retro-mania"), Settings());
        Assert.Equal(UpdateChoices.Usual, updates.Settings.Choices);
    }
}
