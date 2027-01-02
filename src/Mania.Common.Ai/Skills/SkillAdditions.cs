using System.Text.Json.Nodes;
using Mania.Common.Suite;

namespace Mania.Common.Ai.Skills;

/// <summary>
/// What users added to the skills: skills.json in the shared folder, which no update touches. docs/suite-contract.md
/// sets out the file. Every change is saved at once; each method says whether it could be.
/// </summary>
public sealed class SkillAdditions(SharedFolder folder)
{
    public const int CurrentFormat = 1;

    /// <summary>Every addition that can be understood, in the order they were made.</summary>
    public IReadOnlyList<SkillAddition> All() =>
        SharedJson.Read(folder.SkillsFile) is { } root && SharedJson.Format(root) <= CurrentFormat && root["additions"] is JsonArray list
            ? [.. list.Select(One).OfType<SkillAddition>()] : [];

    /// <summary>Adds it, or puts it in place of the one with its id.</summary>
    public bool Save(SkillAddition addition) => Change(list =>
    {
        var entry = Find(list, addition.Id);
        if (entry is null)
            list.Add(entry = new JsonObject { ["id"] = addition.Id });
        void Set(string name, JsonNode? value)
        {
            if (value is null)
                entry.Remove(name);
            else
                entry[name] = value;
        }
        Set("skill", addition.Skill);
        Set("kind", addition.Kind.ToString().ToLowerInvariant());
        Set("title", addition.Title);
        Set("text", addition.Text);
        Set("program", addition.Program);
        Set("onlyFor", addition.OnlyFor);
        Set("onlyForName", addition.OnlyForName);
        Set("corrects", addition.Corrects);
        Set("seen", addition.Seen.Count == 0 ? null : new JsonArray([.. addition.Seen.Select(s => (JsonNode)s)]));
        Set("off", addition.Off ? true : null);
    });

    public bool Delete(string id) => Change(list =>
    {
        if (Find(list, id) is { } entry)
            list.Remove(entry);
    });

    private static JsonObject? Find(JsonArray list, string id) => list.OfType<JsonObject>().FirstOrDefault(e => SharedJson.Text(e, "id") == id);

    private bool Change(Action<JsonArray> change)
    {
        // A file from a newer program is read-only to this version.
        if (SharedJson.Read(folder.SkillsFile) is { } now && SharedJson.Format(now) > CurrentFormat)
            return false;
        return SharedJson.Change(folder.SkillsFile, root =>
        {
            root["format"] = CurrentFormat;
            if (root["additions"] is not JsonArray list)
                root["additions"] = list = [];
            change(list);
        });
    }

    private static SkillAddition? One(JsonNode? entry)
    {
        if (SharedJson.Text(entry, "id") is not { Length: > 0 } id || SharedJson.Text(entry, "skill") is not { } skill
            || !Enum.TryParse<SkillPartKind>(SharedJson.Text(entry, "kind"), ignoreCase: true, out var kind) || !Enum.IsDefined(kind)
            || SharedJson.Text(entry, "text") is not { Length: > 0 } text)
            return null;
        return new SkillAddition(skill, kind, SharedJson.Text(entry, "title") ?? "", text)
        {
            Id = id,
            Program = SharedJson.Text(entry, "program"),
            OnlyFor = SharedJson.Text(entry, "onlyFor"),
            OnlyForName = SharedJson.Text(entry, "onlyForName"),
            Corrects = SharedJson.Text(entry, "corrects"),
            Seen = entry!["seen"] is JsonArray seen ? [.. seen.OfType<JsonValue>().Select(v => v.TryGetValue<string>(out var s) ? s : null).OfType<string>()] : [],
            Off = entry["off"] is JsonValue v && v.TryGetValue<bool>(out var off) && off,
        };
    }
}
