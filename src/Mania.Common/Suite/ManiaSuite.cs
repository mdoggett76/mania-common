using System.Globalization;
using System.Text.Json.Nodes;

namespace Mania.Common.Suite;

/// <summary>A Mania program on this PC, as it registered itself the last time it started.</summary>
public sealed record ManiaProgram(string Id, string Name, string Version, string Exe)
{
    /// <summary>False once the program has been uninstalled or moved.</summary>
    public bool IsThere => File.Exists(Exe);
}

/// <summary>What the Mania programs know about each other: which are installed, and the theme they share.</summary>
public sealed class ManiaSuite(SharedFolder folder)
{
    public const int CurrentFormat = 1;

    /// <summary>What a program stores as its own theme when it follows the suite theme.</summary>
    public const string FollowId = "suite";

    private JsonObject? Read() => SharedJson.Read(folder.SuiteFile) is { } root && SharedJson.Format(root) <= CurrentFormat ? root : null;

    /// <summary>The id of the theme last applied to the whole suite, such as "reactor"; null until there is one.</summary>
    public string? Theme => SharedJson.Text(Read(), "theme") is { Length: > 0 } id ? id : null;

    public IReadOnlyList<ManiaProgram> Programs =>
        Read()?["programs"] is JsonObject programs
            ? programs.Select(p => new ManiaProgram(p.Key, SharedJson.Text(p.Value, "name") ?? p.Key,
                SharedJson.Text(p.Value, "version") ?? "", SharedJson.Text(p.Value, "exe") ?? "")).ToList()
            : [];

    /// <summary>Sets the suite theme. False when it couldn't be saved.</summary>
    public bool SetTheme(string id) => Change(root => root["theme"] = id);

    /// <summary>Records that a program is installed. Called at each start; a failure is no reason to stop.</summary>
    public bool Register(string id, string name, string version, string exe) => Change(root =>
    {
        if (root["programs"] is not JsonObject programs)
            root["programs"] = programs = [];
        if (programs[id] is not JsonObject entry)
            programs[id] = entry = [];
        entry["name"] = name;
        entry["version"] = version;
        entry["exe"] = exe;
        entry["lastStarted"] = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
    });

    private bool Change(Action<JsonObject> change)
    {
        // A file from a newer suite is read-only to this version.
        if (SharedJson.Read(folder.SuiteFile) is { } now && SharedJson.Format(now) > CurrentFormat)
            return false;
        return SharedJson.Change(folder.SuiteFile, root =>
        {
            root["format"] = CurrentFormat;
            change(root);
        });
    }
}
