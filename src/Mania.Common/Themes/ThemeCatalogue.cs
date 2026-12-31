using System.Text.Json;
using System.Text.Json.Nodes;
using Mania.Common.Suite;

namespace Mania.Common.Themes;

/// <summary>
/// Every Theme Mania theme, by name. Theme Mania writes the list to the shared folder; a copy built into this
/// library fills in when Theme Mania isn't installed or is older than the program reading.
/// </summary>
public static class ThemeCatalogue
{
    public const int CurrentFormat = 1;

    /// <summary>Far more than any real catalogue: a larger file isn't one.</summary>
    private const long MostBytes = 4 << 20;

    /// <summary>The themes built into this library.</summary>
    public static IReadOnlyList<ManiaTheme> BuiltIn { get; } = ReadBuiltIn();

    /// <summary>
    /// The themes to offer: the shared catalogue's, with any built-in one it lacks. Never empty, and never throws.
    /// </summary>
    public static IReadOnlyList<ManiaTheme> Load(SharedFolder? folder = null)
    {
        var shared = ReadFile((folder ?? SharedFolder.Default).ThemesFile);
        return shared.UnionBy(BuiltIn, t => t.Id)
            .OrderBy(t => t.UserMade).ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static List<ManiaTheme> ReadFile(string file)
    {
        try
        {
            return new FileInfo(file) is { Exists: true, Length: <= MostBytes } ? Parse(File.ReadAllText(file)) : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static List<ManiaTheme> ReadBuiltIn()
    {
        using var stream = typeof(ThemeCatalogue).Assembly.GetManifestResourceStream("Mania.Common.themes.json")!;
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    /// <summary>The themes in a catalogue's text. A theme that is damaged is left out; a newer format gives none.</summary>
    internal static List<ManiaTheme> Parse(string json)
    {
        JsonObject? root;
        try
        {
            root = JsonNode.Parse(json) as JsonObject;
        }
        catch (JsonException)
        {
            return [];
        }
        if (root is null || SharedJson.Format(root) > CurrentFormat || root["themes"] is not JsonArray themes)
            return [];
        return themes.Select(One).OfType<ManiaTheme>().DistinctBy(t => t.Id).ToList();
    }

    private static ManiaTheme? One(JsonNode? node)
    {
        var id = SharedJson.Text(node, "id");
        var name = SharedJson.Text(node, "name")?.Trim();
        // The id becomes part of settings and folder names, so only plain ones are taken.
        if (id is not { Length: > 0 and <= 64 } || id.Any(c => !char.IsAsciiLetterLower(c) && !char.IsAsciiDigit(c) && c != '-')
            || string.IsNullOrEmpty(name) || node!["colours"] is not JsonObject given)
            return null;
        var colours = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var role in given.Select(p => p.Key))
        {
            if (ManiaColour.Valid(SharedJson.Text(given, role)) is { } colour)
                colours[role] = colour;
        }
        return ManiaPalette.Needed.All(colours.ContainsKey)
            ? new ManiaTheme(id, name, SharedJson.Text(node, "about") ?? "", SharedJson.Text(node, "author") ?? "",
                node["userMade"] is JsonValue v && v.TryGetValue<bool>(out var made) && made, new ManiaPalette(colours))
            : null;
    }
}
