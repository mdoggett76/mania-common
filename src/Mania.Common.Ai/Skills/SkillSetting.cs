using System.Globalization;

namespace Mania.Common.Ai.Skills;

/// <summary>
/// A setting of another program that a skill may change, and what it may be: one of some choices, or a number
/// within limits. Never free text, so a skill can't be talked into writing a path, an account or a command.
/// </summary>
/// <param name="Key">The setting's own name, which is also what the AI calls it.</param>
/// <param name="Default">What it is when nobody has changed it, where the skill says.</param>
/// <param name="File">Which of the program's files holds it, where there are several.</param>
/// <param name="Section">The section of that file it is under; empty at the top.</param>
public sealed record SkillSetting(string Key, string Meaning, string? Default = null, string File = "", string Section = "")
{
    /// <summary>The values it may take; empty for a number within limits.</summary>
    public IReadOnlyList<string> Choices { get; init; } = [];

    public decimal Least { get; init; }

    public decimal Most { get; init; }

    /// <summary>A number with a fraction will do, not only a whole one.</summary>
    public bool Decimals { get; init; }

    /// <summary>What it may be, in words: "true, false" or "0 to 12".</summary>
    public string Values => Choices.Count > 0 ? string.Join(", ", Choices) : string.Create(CultureInfo.InvariantCulture, $"{Least} to {Most}");

    public bool Accepts(string value)
    {
        if (Choices.Count > 0)
            return Choices.Contains(value, StringComparer.Ordinal);
        var style = NumberStyles.AllowLeadingSign | (Decimals ? NumberStyles.AllowDecimalPoint : NumberStyles.None);
        return !value.StartsWith('+') && decimal.TryParse(value, style, CultureInfo.InvariantCulture, out var number) && number >= Least && number <= Most;
    }

    /// <summary>The settings as the AI is given them, one to a line.</summary>
    public static string List(IEnumerable<SkillSetting> settings) => string.Join("\n", settings.Select(s => $"- {s.Key}: {s.Meaning}; {s.Values}"));
}
