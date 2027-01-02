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
        Set("settingOf", addition.Setting is null ? null : addition.SettingOf);
        Set("setting", addition.Setting is { } setting ? Written(setting) : null);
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

    private static JsonObject Written(SkillSetting s)
    {
        var written = new JsonObject { ["key"] = s.Key };
        if (s.File.Length > 0)
            written["file"] = s.File;
        if (s.Section.Length > 0)
            written["section"] = s.Section;
        if (s.Choices.Count > 0)
            written["choices"] = new JsonArray([.. s.Choices.Select(c => (JsonNode)c)]);
        else
            written["range"] = new JsonArray(s.Least, s.Most);
        if (s.Decimals)
            written["decimals"] = true;
        return written;
    }

    /// <summary>A setting the user added. Null when it can't be understood, or is one that may not be added, however it got into the file.</summary>
    private static SkillSetting? Setting(JsonNode? entry)
    {
        if (entry is not JsonObject || SharedJson.Text(entry, "key") is not { } key)
            return null;
        var setting = new SkillSetting(key, "", null, SharedJson.Text(entry, "file") ?? "", SharedJson.Text(entry, "section") ?? "");
        if (entry["choices"] is JsonArray choices)
        {
            setting = setting with { Choices = [.. choices.OfType<JsonValue>().Select(v => v.TryGetValue<string>(out var s) ? s : "")] };
            if (setting.Choices.Count == 0)
                return null;
        }
        else if (entry["range"] is JsonArray { Count: 2 } range && Number(range[0]) is { } least && Number(range[1]) is { } most)
        {
            setting = setting with { Least = least, Most = most, Decimals = entry["decimals"] is JsonValue d && d.TryGetValue<bool>(out var yes) && yes };
        }
        else
        {
            return null;
        }
        return SettingRules.Problem(setting) is null ? setting : null;
    }

    private static decimal? Number(JsonNode? node) => node is JsonValue v && v.TryGetValue<decimal>(out var number) ? number : null;

    private static SkillAddition? One(JsonNode? entry)
    {
        if (SharedJson.Text(entry, "id") is not { Length: > 0 } id || SharedJson.Text(entry, "skill") is not { } skill
            || !Enum.TryParse<SkillPartKind>(SharedJson.Text(entry, "kind"), ignoreCase: true, out var kind) || !Enum.IsDefined(kind)
            || SharedJson.Text(entry, "text") is not { Length: > 0 } text)
            return null;
        var setting = Setting(entry!["setting"]);
        if (setting is null && entry["setting"] is not null)
            return null;
        return new SkillAddition(skill, kind, SharedJson.Text(entry, "title") ?? "", text)
        {
            Id = id,
            Program = SharedJson.Text(entry, "program"),
            OnlyFor = SharedJson.Text(entry, "onlyFor"),
            OnlyForName = SharedJson.Text(entry, "onlyForName"),
            Corrects = SharedJson.Text(entry, "corrects"),
            Seen = entry!["seen"] is JsonArray seen ? [.. seen.OfType<JsonValue>().Select(v => v.TryGetValue<string>(out var s) ? s : null).OfType<string>()] : [],
            SettingOf = setting is null ? null : SharedJson.Text(entry, "settingOf") ?? "",
            Setting = setting,
            Off = entry["off"] is JsonValue v && v.TryGetValue<bool>(out var off) && off,
        };
    }
}
