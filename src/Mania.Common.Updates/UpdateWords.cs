using System.Globalization;

namespace Mania.Common.Updates;

/// <summary>A choice of schedule with its words, for a list.</summary>
public sealed record ScheduleChoice(UpdateSchedule Schedule, string Words)
{
    public override string ToString() => Words;
}

/// <summary>What the update settings say, the same in every program.</summary>
public static class UpdateWords
{
    public static IReadOnlyList<ScheduleChoice> Schedules { get; } =
    [
        new(UpdateSchedule.Never, "Never"), new(UpdateSchedule.Daily, "Every day"),
        new(UpdateSchedule.Weekly, "Every week"), new(UpdateSchedule.Monthly, "Every month"),
    ];

    public static ScheduleChoice For(UpdateSchedule schedule) => Schedules.First(s => s.Schedule == schedule);

    public static string OnStartup(string program) => $"Check for updates when {program} starts";

    public static string WhileRunning => "Also check on a schedule";

    public static string About(string program) =>
        $"The two can be used together. An update found as {program} starts is installed straight away. The schedule is for when {program} is left running: " +
        $"an update it finds is downloaded and offered, and you can install it then or leave it to go in the next time {program} starts.";

    public static string LastChecked(DateTime? utc) =>
        utc is { } when ? string.Format(CultureInfo.CurrentCulture, "Last checked {0:d MMMM yyyy, HH:mm}.", when.ToLocalTime()) : "Not checked yet.";

    public static string Answer(string program, UpdateAnswer answer, string? version) => answer switch
    {
        UpdateAnswer.UpToDate => $"You have the latest version of {program}.",
        UpdateAnswer.Available => $"Version {version} is available. {program} closes, installs it and opens again by itself.",
        UpdateAnswer.Ready => $"Version {version} is downloaded. {program} closes, installs it and opens again by itself.",
        UpdateAnswer.NotInstalled => $"This copy of {program} was not installed by its Setup, so it has no updates.",
        _ => "Couldn't get an answer from the update server. Try again later.",
    };

    /// <summary>The button beside the answer, when there is something to install.</summary>
    public static string Install(UpdateAnswer answer) => answer == UpdateAnswer.Ready ? "Install now" : "Download and install";

    /// <summary>The offer in the main window when the schedule has found an update. Pressing it installs the update.</summary>
    public static string Offer(string version) => $"Version {version} is ready: install now";

    public static string Downloading(string? version, int percent) => $"Downloading version {version}… {percent}%";

    public static string Installing(string program, string? version) => $"Installing version {version}. {program} opens again by itself.";

    /// <param name="until">What it waits for, such as "the theme has been applied".</param>
    public static string Waiting(string? version, string until) => $"Version {version} is installed as soon as {until}.";

    public const string NotDownloaded = "The update could not be downloaded. Try again later.";

    public const string NotSaved = "The update settings could not be saved. Another program may be using them: try again.";
}
