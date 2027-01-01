using System.Globalization;
using System.Text.Json.Nodes;
using Mania.Common.Suite;

namespace Mania.Common.Updates;

/// <summary>How often a program looks for an update while it is running.</summary>
public enum UpdateSchedule { Never, Daily, Weekly, Monthly }

/// <summary>When a program looks for its updates. The two go together: either, both or neither can be on.</summary>
public sealed record UpdateChoices(bool OnStartup, UpdateSchedule Schedule)
{
    /// <summary>What the programs did before there was a choice.</summary>
    public static UpdateChoices Usual { get; } = new(true, UpdateSchedule.Never);
}

/// <summary>
/// One program's update settings, and when it last looked. Every program has its own entry in updates.json in the shared
/// folder, which can be read before the program has opened anything of its own. See docs/suite-contract.md.
/// </summary>
public sealed class UpdateSettings(SharedFolder folder, string program)
{
    public const int CurrentFormat = 1;

    /// <summary>The last look made by this run, for when the file can't be written.</summary>
    private DateTime? _looked;

    private JsonObject? Entry() =>
        SharedJson.Read(folder.UpdatesFile) is { } root && SharedJson.Format(root) <= CurrentFormat && root["programs"] is JsonObject programs
            ? programs[program] as JsonObject : null;

    public UpdateChoices Choices
    {
        get
        {
            var entry = Entry();
            var onStartup = entry?["onStartup"] is JsonValue v && v.TryGetValue<bool>(out var on) ? on : UpdateChoices.Usual.OnStartup;
            return new(onStartup, SharedJson.Text(entry, "schedule") switch
            {
                "daily" => UpdateSchedule.Daily,
                "weekly" => UpdateSchedule.Weekly,
                "monthly" => UpdateSchedule.Monthly,
                _ => UpdateSchedule.Never,
            });
        }
    }

    /// <summary>When the program last got an answer about updates, in UTC; null when it never has.</summary>
    public DateTime? LastChecked
    {
        get
        {
            DateTime? saved = DateTime.TryParse(SharedJson.Text(Entry(), "lastChecked"), CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var when) ? when : null;
            return saved is null || _looked > saved ? _looked : saved;
        }
    }

    /// <summary>False when the choices couldn't be saved.</summary>
    public bool Save(UpdateChoices choices) => Change(entry =>
    {
        entry["onStartup"] = choices.OnStartup;
        entry["schedule"] = choices.Schedule.ToString().ToLowerInvariant();
    });

    /// <summary>Records a look that got an answer. One that failed is not recorded, so the schedule tries again.</summary>
    public void Checked(DateTime utc)
    {
        _looked = utc;
        Change(entry => entry["lastChecked"] = utc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
    }

    /// <summary>Whether the schedule wants a look now: the time since the last one is up, or there has never been one.</summary>
    public bool IsDue(DateTime utc)
    {
        var schedule = Choices.Schedule;
        if (schedule == UpdateSchedule.Never) return false;
        // A last look in the future comes from a clock that has since been put right.
        if (LastChecked is not { } last || last > utc.AddMinutes(5)) return true;
        return utc >= schedule switch
        {
            UpdateSchedule.Daily => last.AddDays(1),
            UpdateSchedule.Weekly => last.AddDays(7),
            _ => last.AddMonths(1),
        };
    }

    private bool Change(Action<JsonObject> change)
    {
        // A file from a newer suite is read-only to this version.
        if (SharedJson.Read(folder.UpdatesFile) is { } now && SharedJson.Format(now) > CurrentFormat) return false;
        return SharedJson.Change(folder.UpdatesFile, root =>
        {
            root["format"] = CurrentFormat;
            if (root["programs"] is not JsonObject programs) root["programs"] = programs = [];
            if (programs[program] is not JsonObject entry) programs[program] = entry = [];
            change(entry);
        });
    }
}
