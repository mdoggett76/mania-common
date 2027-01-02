using System.Security.Cryptography;
using System.Text;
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
    string Id, SkillPartKind Kind, string Title, string Text, string? Task, IReadOnlyList<string> When, IReadOnlyList<SkillSetting> Settings)
{
    /// <summary>A mark of this version of the part: it changes when what the AI is told does.</summary>
    public string Version { get; } = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Text + "\n" + SkillSetting.List(Settings))))[..12];

    /// <summary>The text for a person to read: the settings are listed, and what the program fills in is shown in brackets.</summary>
    public string ForReading => AiSkill.InBrackets(Text.Replace("{{settings}}", SkillSetting.List(Settings), StringComparison.Ordinal)).Trim('\n');

    /// <summary>A user can correct it. What only the program fills in, and work other than the skill's main one, can't be.</summary>
    public bool CanBeCorrected => Task is null && !AiSkill.OnlyPlaceholder(Text);
}

/// <summary>An AI skill as one program has it: only the parts meant for that program, and what the user added.</summary>
/// <param name="Programs">Every program the skill is assigned to.</param>
/// <param name="Choices">What an addition can be limited to, such as Big Screen.</param>
public sealed partial record AiSkill(
    string Program, string Id, string Name, string About, IReadOnlyList<string> Programs, IReadOnlyList<SkillPart> Parts, IReadOnlyList<SkillChoice> Choices)
{
    /// <summary>The most characters of the user's own that go with one question: a model on the user's PC reads only so much at once.</summary>
    public const int Room = 4000;

    /// <summary>What the user added that concerns this program.</summary>
    public IReadOnlyList<SkillAddition> Additions { get; init; } = [];

    /// <summary>The addition being tried on the AI Skills page, both for the answer with it and the one without it; otherwise null.</summary>
    public SkillAddition? Trying { get; init; }

    /// <summary>
    /// Which of the skill's kinds of work shows what the addition being tried does, such as "work-journey"; null when any would.
    /// </summary>
    public string? WorkToTry => Trying is not { } a ? null
        : new[] { a.OnlyFor }.Concat(Parts.FirstOrDefault(p => p.Id == a.Corrects)?.When ?? [])
            .FirstOrDefault(w => w?.StartsWith(SkillChoice.Work, StringComparison.Ordinal) == true);

    /// <summary>A part by its id, whether or not it is for this moment. Throws when there is none: the program and its skill don't match.</summary>
    public SkillPart Part(string id) =>
        Parts.FirstOrDefault(p => p.Id == id) ?? throw new KeyNotFoundException($"The skill {Id} has no part {id}.");

    public SkillAdditionState State(SkillAddition addition) =>
        addition.Corrects is { } corrects && Parts.FirstOrDefault(p => p.Id == corrects) is var part && part is null ? SkillAdditionState.PartGone
        : addition.Setting is not null && Parts.FirstOrDefault(p => p.Id == addition.SettingOf) is var action && action is null ? SkillAdditionState.PartGone
        : addition.Setting is { } setting && Part(addition.SettingOf!).Settings.Any(s => Same(s, setting)) ? SkillAdditionState.BuiltIn
        : addition.Off ? SkillAdditionState.Off
        : addition.Corrects is { } id && !addition.Seen.Contains(Part(id).Version) ? SkillAdditionState.PartChanged
        : SkillAdditionState.On;

    private static bool Same(SkillSetting one, SkillSetting other) => one.Key.Equals(other.Key, StringComparison.OrdinalIgnoreCase);

    /// <summary>The settings an action may change: the ones that ship, then the user's own.</summary>
    public IReadOnlyList<SkillSetting> Settings(string part)
    {
        var all = Part(part).Settings.ToList();
        foreach (var addition in InRoom(Additions.Where(a => a.Setting is not null && State(a) == SkillAdditionState.On)))
        {
            // Two of one name: the first is used, as an answer names a setting by its key alone.
            if (addition.SettingOf == part && !all.Any(s => Same(s, addition.Setting!)))
                all.Add(addition.Offered!);
        }
        return all;
    }

    /// <summary>
    /// What the AI is told: the parts for a piece of work that apply now, in the skill's order, one under the other. A
    /// user's correction follows the part it corrects, and the user's own parts come last.
    /// </summary>
    /// <param name="values">What goes in place of each {{placeholder}}. A line that is only a placeholder goes when its value is empty.</param>
    /// <param name="now">What is so at this moment; see <see cref="SkillPart.When"/>.</param>
    public string Prompt(IReadOnlyDictionary<string, string>? values = null, IReadOnlyCollection<string>? now = null, string? task = null)
    {
        var told = new List<string>();
        foreach (var part in Parts.Where(p => p.Task == task && p.When.All(w => now?.Contains(w) == true)))
        {
            if (Fill(part, values) is { } text)
                told.Add(text);
            if (Correction(part.Id, now) is { } correction)
                told.Add(correction);
        }
        if (task is null && Own(now) is { } own)
            told.Add(own);
        return string.Join("\n", told);
    }

    /// <summary>The user's corrections to a part, as the AI is given them; null when there are none.</summary>
    public string? Correction(string part, IReadOnlyCollection<string>? now = null)
    {
        var lead = ForPicture(now) ? "In place of that, where they differ: " : "CORRECTION FROM THE USER to what is said just above. Where they differ, follow this: ";
        var all = Sent(now).Where(a => a.Corrects == part).Select(a => lead + Plain(a.Text)).ToList();
        return all.Count == 0 ? null : string.Join("\n", all);
    }

    private string? Own(IReadOnlyCollection<string>? now)
    {
        var all = Sent(now).Where(a => a.Corrects is null && a.Setting is null).ToList();
        if (all.Count == 0)
            return null;
        if (ForPicture(now))
            return string.Join("\n", all.Select(a => Plain(a.Text)));
        var text = new StringBuilder("\nADDED BY THE USER. Follow these as well; where one differs from the guidance above, follow the user's. The form of your answer stays as described above.");
        foreach (var (kind, heading) in new[]
                 {
                     (SkillPartKind.Instruction, "Guidelines:"), (SkillPartKind.Topic, "What else you can help with, and what to know about it:"),
                     (SkillPartKind.Action, "How to do it:"),
                 })
        {
            var some = all.Where(a => a.Kind == kind).ToList();
            if (some.Count == 0)
                continue;
            text.Append('\n').Append(heading);
            foreach (var a in some)
                text.Append("\n- ").Append(a.Title.Length > 0 ? a.Title + ": " : "").Append(Plain(a.Text).Replace("\n", "\n  "));
        }
        return text.ToString();
    }

    private bool ForPicture(IReadOnlyCollection<string>? now) => Choices.Any(c => c.Picture && now?.Contains(c.Id) == true);

    private static string Plain(string text) => text.ReplaceLineEndings("\n").Trim();

    /// <summary>The additions in use that apply now, for as long as there is room.</summary>
    private IEnumerable<SkillAddition> Sent(IReadOnlyCollection<string>? now) => InRoom(Additions.Where(a =>
        State(a) == SkillAdditionState.On && (a.OnlyFor is null ? a.Corrects is not null || !ForPicture(now) : now?.Contains(a.OnlyFor) == true)).OrderBy(a => a.Setting is null));

    private static IEnumerable<SkillAddition> InRoom(IEnumerable<SkillAddition> additions)
    {
        var used = 0;
        foreach (var addition in additions)
        {
            used += addition.Length;
            if (used > Room)
                yield break;
            yield return addition;
        }
    }

    /// <summary>
    /// The most of <see cref="Room"/> that one question can use: what is always sent, and the most that can apply together
    /// of what is limited. A game has one emulator and one machine, so of each kind ("emulator-", "machine-") only the fullest counts.
    /// </summary>
    public int Used() => Additions.Where(a => State(a) == SkillAdditionState.On).GroupBy(a => a.OnlyFor?.Split('-')[0] ?? "")
        .Sum(kind => kind.GroupBy(a => a.OnlyFor).Max(same => same.Sum(a => a.Length)));

    internal static string InBrackets(string text) => Placeholder().Replace(text, m => $"[{m.Groups[1].Value.Replace('-', ' ')}]");

    internal static bool OnlyPlaceholder(string text) => Placeholder().Replace(text, "").Trim().Length == 0;

    /// <summary>One part's text with its placeholders filled. Null when nothing is left of it.</summary>
    private string? Fill(SkillPart part, IReadOnlyDictionary<string, string>? values)
    {
        string Value(string name) => name == "settings" ? SkillSetting.List(Settings(part.Id))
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
