namespace Mania.Common.Ai.Skills;

/// <summary>Something a user added to a skill. What ships with the skill is never changed by it.</summary>
/// <param name="Skill">The skill it belongs to.</param>
/// <param name="Title">What the user calls it.</param>
/// <param name="Text">What the AI is told, in the user's words.</param>
public sealed record SkillAddition(string Skill, SkillPartKind Kind, string Title, string Text)
{
    public const int LongestTitle = 60, LongestText = 1500;

    public string Id { get; init; } = Guid.NewGuid().ToString("N")[..12];

    /// <summary>The one program it is for; null for every program that has the skill.</summary>
    public string? Program { get; init; }

    /// <summary>What must be so for it to be sent, such as "emulator-mame"; null for always.</summary>
    public string? OnlyFor { get; init; }

    /// <summary><see cref="OnlyFor"/> as the user saw it, for a program that doesn't know it.</summary>
    public string? OnlyForName { get; init; }

    /// <summary>The shipped part it puts right; null when it is an addition of its own.</summary>
    public string? Corrects { get; init; }

    /// <summary>
    /// The versions of that part the user has seen it beside. Two programs can be of different ages, so there can be more than one.
    /// </summary>
    public IReadOnlyList<string> Seen { get; init; } = [];

    /// <summary>
    /// The shipped action this adds a setting to, such as "dolphin-settings", and the setting. <see cref="Text"/> says what it
    /// does. Both are null for anything that is not a setting.
    /// </summary>
    public string? SettingOf { get; init; }

    public SkillSetting? Setting { get; init; }

    /// <summary>The setting as the AI is told of it; null when this is not one.</summary>
    public SkillSetting? Offered => Setting is { } s ? s with { Meaning = string.Join(' ', Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) } : null;

    /// <summary>The user switched it off.</summary>
    public bool Off { get; init; }

    /// <summary>How much of the room for additions it takes, in characters.</summary>
    public int Length => Offered is { } setting ? SkillSetting.List([setting]).Length : Title.Length + Text.Length;
}

/// <summary>What becomes of an addition in this program.</summary>
public enum SkillAdditionState
{
    On,
    Off,

    /// <summary>The part it corrects has changed since the user last looked, so it waits for them and is not used.</summary>
    PartChanged,

    /// <summary>The part it corrects no longer ships. It is not used.</summary>
    PartGone,

    /// <summary>The setting ships now, so the shipped one is used in place of the user's.</summary>
    BuiltIn,
}

/// <summary>Something an addition can be limited to.</summary>
/// <param name="Picture">
/// It is describing a picture to be painted. Such a description is not a question, so only what is limited to it goes with it,
/// in plain sentences: a picture service would take anything else for something to paint.
/// </param>
public sealed record SkillChoice(string Id, string Name, bool Picture = false)
{
    /// <summary>How the ids of the kinds of work a skill does begin, such as "work-journey".</summary>
    public const string Work = "work-";
}
