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

    /// <summary>The user switched it off.</summary>
    public bool Off { get; init; }

    /// <summary>How much of the room for additions it takes, in characters.</summary>
    public int Length => Title.Length + Text.Length;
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
}

/// <summary>Something an addition can be limited to.</summary>
public sealed record SkillChoice(string Id, string Name);
