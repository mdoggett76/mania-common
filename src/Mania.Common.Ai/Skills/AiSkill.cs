using System.Text.RegularExpressions;

namespace Mania.Common.Ai.Skills;

/// <summary>What a part of a skill is: its scope and guidelines, what the agent can do, or how it does it.</summary>
public enum SkillPartKind
{
    Instruction,
    Topic,
    Action,
}

/// <summary>One part of a skill, as it ships.</summary>
/// <param name="Id">Never changes once released.</param>
/// <param name="Title">What the user sees it called.</param>
/// <param name="Text">What the AI is told, with {{placeholders}} for what only the program knows.</param>
/// <param name="Task">The one piece of work it belongs to, when the skill does more than one; null for the skill's main work.</param>
/// <param name="When">What must be so for it to be sent, such as "big-screen"; empty for always.</param>
/// <param name="Settings">The settings this action may change; they take the place of {{settings}} in the text.</param>
public sealed record SkillPart(
    string Id, SkillPartKind Kind, string Title, string Text, string? Task, IReadOnlyList<string> When, IReadOnlyList<SkillSetting> Settings);

/// <summary>An AI skill as one program has it: only the parts meant for that program.</summary>
public sealed partial record AiSkill(string Id, string Name, string About, IReadOnlyList<SkillPart> Parts)
{
    /// <summary>A part by its id, whether or not it is for this moment. Throws when there is none: the program and its skill don't match.</summary>
    public SkillPart Part(string id) =>
        Parts.FirstOrDefault(p => p.Id == id) ?? throw new KeyNotFoundException($"The skill {Id} has no part {id}.");

    /// <summary>
    /// What the AI is told: the parts for a piece of work that apply now, in the skill's order, one under the other.
    /// </summary>
    /// <param name="values">What goes in place of each {{placeholder}}. A line that is only a placeholder goes when its value is empty.</param>
    /// <param name="now">What is so at this moment; see <see cref="SkillPart.When"/>.</param>
    public string Prompt(IReadOnlyDictionary<string, string>? values = null, IReadOnlyCollection<string>? now = null, string? task = null) =>
        string.Join("\n", Parts.Where(p => p.Task == task && p.When.All(w => now?.Contains(w) == true))
            .Select(p => Fill(p, values)).OfType<string>());

    /// <summary>One part's text with its placeholders filled. Null when nothing is left of it.</summary>
    private string? Fill(SkillPart part, IReadOnlyDictionary<string, string>? values)
    {
        string Value(string name) => name == "settings" ? SkillSetting.List(part.Settings)
            : values is not null && values.TryGetValue(name, out var value) ? value.ReplaceLineEndings("\n").TrimEnd('\n')
            : throw new KeyNotFoundException($"The skill {Id} needs a value for {name} in {part.Id}.");
        var lines = new List<string>();
        foreach (var line in part.Text.Split('\n'))
        {
            // Filled in one go, so that what a value says is never taken for a placeholder.
            var filled = Placeholder().Replace(line, m => Value(m.Groups[1].Value));
            if (filled.Length > 0 || line.Length == 0)
                lines.Add(filled);
        }
        return lines.Count == 0 ? null : string.Join("\n", lines);
    }

    [GeneratedRegex(@"\{\{([a-z\-]+)\}\}")]
    private static partial Regex Placeholder();
}
