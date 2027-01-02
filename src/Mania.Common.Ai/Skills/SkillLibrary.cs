using System.Text.Json.Nodes;
using Mania.Common.Suite;

namespace Mania.Common.Ai.Skills;

/// <summary>
/// The AI skills of the Mania programs. Each is a JSON file built into this library, which says which programs may
/// use it; docs/ai-skills.md sets out the files. A program sees only the skills, and the parts of them, that are its own.
/// </summary>
public static class SkillLibrary
{
    public const string ThemeDesigner = "theme-designer", RetroSupport = "retro-support", LibraryAssistant = "library-assistant",
        GameCompanion = "game-companion", GameDetails = "game-details";

    private const string Prefix = "Mania.Common.Ai.Skills.";

    private static readonly Lazy<IReadOnlyList<JsonObject>> Files = new(() =>
    [
        .. typeof(SkillLibrary).Assembly.GetManifestResourceNames().Where(n => n.StartsWith(Prefix, StringComparison.Ordinal)).Order(StringComparer.Ordinal).Select(Open),
    ]);

    /// <summary>The skills assigned to a program.</summary>
    /// <param name="program">The program asking, by its id in the suite, such as "retro-mania".</param>
    public static IReadOnlyList<AiSkill> For(string program) =>
        [.. Files.Value.Where(f => Strings(f["programs"]).Contains(program)).Select(f => Read(f, program))];

    /// <summary>One skill. Throws when the program may not use it, or there is none.</summary>
    public static AiSkill Get(string program, string skill) =>
        For(program).FirstOrDefault(s => s.Id == skill) ?? throw new KeyNotFoundException($"{program} has no skill {skill}.");

    /// <summary>The skills assigned to a program, with what the user added to them as it is at this moment.</summary>
    public static IReadOnlyList<AiSkill> For(string program, SharedFolder folder)
    {
        var all = new SkillAdditions(folder).All();
        return [.. For(program).Select(s => s with { Additions = [.. all.Where(a => a.Skill == s.Id && Concerns(a, program))] })];
    }

    /// <summary>One skill with what the user added to it. Throws when the program may not use it, or there is none.</summary>
    public static AiSkill Get(string program, string skill, SharedFolder folder) =>
        For(program, folder).FirstOrDefault(s => s.Id == skill) ?? throw new KeyNotFoundException($"{program} has no skill {skill}.");

    /// <summary>Whether an addition is for this program: not for another one, nor about what only another one has.</summary>
    private static bool Concerns(SkillAddition addition, string program)
    {
        if (addition.Program is { } one && one != program)
            return false;
        var file = Files.Value.First(f => SharedJson.Text(f, "id") == addition.Skill);
        bool Elsewhere(string list, string? id) => id is not null && (file[list] as JsonArray)?.FirstOrDefault(p => SharedJson.Text(p, "id") == id) is { } found
            && found["programs"] is { } only && !Strings(only).Contains(program);
        return !Elsewhere("parts", addition.Corrects) && !Elsewhere("parts", addition.SettingOf) && !Elsewhere("choices", addition.OnlyFor);
    }

    private static JsonObject Open(string resource)
    {
        using var stream = typeof(SkillLibrary).Assembly.GetManifestResourceStream(resource)!;
        return JsonNode.Parse(stream)!.AsObject();
    }

    /// <summary>
    /// A skill's file as one program has it. What ships is checked by the tests, so a mistake in it throws rather than being passed over.
    /// </summary>
    internal static AiSkill Read(JsonObject file, string program)
    {
        var id = Needed(file, "id");
        var parts = new List<SkillPart>();
        foreach (var part in file["parts"]!.AsArray())
        {
            if (part!["programs"] is { } only && !Strings(only).Contains(program))
                continue;
            parts.Add(new SkillPart(Needed(part, "id"), Enum.Parse<SkillPartKind>(Needed(part, "kind"), ignoreCase: true), Needed(part, "title"),
                string.Join("\n", Strings(part["text"])), SharedJson.Text(part, "task"), Strings(part["when"]),
                [.. (part["settings"] as JsonArray ?? []).Select(s => Setting(s!))]));
        }
        return new AiSkill(program, id, Needed(file, "name"), Needed(file, "about"), Strings(file["programs"]), parts,
            [.. (file["choices"] as JsonArray ?? []).Where(c => c!["programs"] is not { } only || Strings(only).Contains(program))
                .Select(c => new SkillChoice(Needed(c!, "id"), Needed(c!, "name"), c!["picture"]?.GetValue<bool>() == true))]);
    }

    private static SkillSetting Setting(JsonNode s)
    {
        var setting = new SkillSetting(Needed(s, "key"), Needed(s, "meaning"), SharedJson.Text(s, "default"),
            SharedJson.Text(s, "file") ?? "", SharedJson.Text(s, "section") ?? "")
        {
            Choices = Strings(s["choices"]),
        };
        if (setting.Choices.Count > 0)
            return setting;
        var range = s["range"]?.AsArray() ?? throw new FormatException($"The setting {setting.Key} has neither choices nor a range.");
        return setting with { Least = range[0]!.GetValue<decimal>(), Most = range[1]!.GetValue<decimal>(), Decimals = s["decimals"]?.GetValue<bool>() == true };
    }

    private static string Needed(JsonNode node, string name) => SharedJson.Text(node, name) ?? throw new FormatException($"A skill has a part with no {name}.");

    private static IReadOnlyList<string> Strings(JsonNode? list) => list is JsonArray a ? [.. a.Select(v => v!.GetValue<string>())] : [];
}
