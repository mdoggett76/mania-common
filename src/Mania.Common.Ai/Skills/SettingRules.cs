using System.Text.RegularExpressions;

namespace Mania.Common.Ai.Skills;

/// <summary>
/// What a setting a user adds to a skill may be. It is never one that holds a path, an account, a password, a network
/// setting, a button assignment, where or how games are saved, or a command, whatever the user or the AI says. The settings that ship don't go by this:
/// each was chosen by hand.
/// </summary>
public static partial class SettingRules
{
    public const int MostChoices = 20, LongestValue = 40, LongestKey = 80;

    /// <summary>Anywhere in a name.</summary>
    private static readonly string[] Parts =
    [
        "path", "folder", "director", "filename", "password", "passwd", "username", "user_name", "user-name", "user name", "userid", "user_id", "user-id", "account", "token", "secret", "login", "cheevo", "achievement",
        "netplay", "network", "server", "address", "hotkey", "shortcut", "binding", "button", "joypad", "gamepad", "keyboard", "command", "script", "plugin",
        "webhook", "discord", "telemetry", "record", "playback", "remap", "autoboot", "config", "analytic",
        "savestate", "savefile", "sort_save", "sram", "memcard", "memorycard", "slota", "slotb", "sidevice", "camera", "microphone", "location", "bluetooth", "streaming_mode", "kiosk",
    ];

    /// <summary>As a word of its own in a name: "port" is refused, "support" is not.</summary>
    private static readonly HashSet<string> Words = new(StringComparer.Ordinal)
    {
        "dir", "file", "files", "nick", "nickname", "email", "host", "port", "ports", "ip", "url", "uri", "http", "https", "dns", "wifi", "lan",
        "wan", "eth", "net", "online", "psn", "web", "comm", "bind", "binds", "btn", "axis", "key", "keys", "pad", "pads", "input", "inputs", "controls", "exec", "cmd", "log", "logs",
        "logging", "debug", "debugger", "lib", "library", "dll", "cheat", "cheats", "cloud", "pin", "mac", "serial", "bios", "write", "wavwrite", "aviwrite", "mngwrite", "mapping", "profile",
    };

    /// <summary>Whether an emulator's setting is one a user could add, going by its name, where it is and what it is now.</summary>
    public static bool CanBeAdded(string key, string section, string now) => NameProblem(key, section) is null && IsPlain(now);

    /// <summary>What is wrong with a setting, in words for the user; null when it may be added.</summary>
    public static string? Problem(SkillSetting setting)
    {
        if (NameProblem(setting.Key, setting.Section) is { } name)
            return name;
        if (setting.File.Length > 0 && !FileName().IsMatch(setting.File))
            return "That isn't the name of a settings file.";
        if (setting.Choices.Count > 0)
        {
            if (setting.Choices.Count < 2)
                return "Give at least two values it can be.";
            if (setting.Choices.Count > MostChoices)
                return $"That is more than {MostChoices} values.";
            if (setting.Choices.FirstOrDefault(c => !IsPlain(c)) is { } odd)
                return $"“{odd}” can't be a value: use up to {LongestValue} letters, numbers, spaces and simple signs, and no paths.";
            return setting.Choices.Distinct(StringComparer.OrdinalIgnoreCase).Count() < setting.Choices.Count ? "The same value is there twice." : null;
        }
        return setting.Most <= setting.Least ? "The highest number must be above the lowest." : null;
    }

    private static string? NameProblem(string key, string section)
    {
        if (key.Length is 0 or > LongestKey || section.Length > LongestKey || !Name().IsMatch(key) || (section.Length > 0 && !Name().IsMatch(section)))
            return "That isn't the name of a setting.";
        return new[] { key, section }.Any(IsPrivate) ? "Settings for folders, accounts, networks, controls, saved games or commands can't be added." : null;
    }

    private static bool IsPrivate(string name)
    {
        var lower = name.ToLowerInvariant();
        return Parts.Any(p => lower.Contains(p, StringComparison.Ordinal))
            || Word().Matches(name).Any(w => Words.Contains(w.Value.ToLowerInvariant()));
    }

    /// <summary>A value that can't be a path, a command or a second line of a file.</summary>
    private static bool IsPlain(string value) => value.Length <= LongestValue && Value().IsMatch(value) && !value.Contains("..", StringComparison.Ordinal) && !Extension().IsMatch(value);

    [GeneratedRegex(@"^[A-Za-z0-9_](?:[A-Za-z0-9 _.\-/&()+]*[A-Za-z0-9_)+])?\z")]
    private static partial Regex Name();

    [GeneratedRegex(@"^[A-Za-z0-9_][A-Za-z0-9_\-. ]*\.[A-Za-z0-9]{2,5}\z")]
    private static partial Regex FileName();

    /// <summary>Starts with a letter or digit, or is a number below zero. A colon or slash only between digits, as in 16:9.</summary>
    [GeneratedRegex(@"^(?:-[0-9]+(?:\.[0-9]+)?|[A-Za-z0-9](?:[A-Za-z0-9 _.+()\-]|(?<=[0-9])[:/](?=[0-9]))*)\z")]
    private static partial Regex Value();

    /// <summary>The end of a file's name, such as ".png".</summary>
    [GeneratedRegex(@"\.[A-Za-z][A-Za-z0-9]*\z")]
    private static partial Regex Extension();

    /// <summary>The words of a name: split at signs, and where small letters turn to capitals.</summary>
    [GeneratedRegex(@"[A-Z]+(?![a-z])|[A-Z]?[a-z]+")]
    private static partial Regex Word();
}
