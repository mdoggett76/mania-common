using System.Globalization;
using System.Text.Json.Nodes;
using Mania.Common.Suite;

namespace Mania.Common.Ai;

/// <summary>What a program had set up for one AI service before the settings were shared. The key is not encrypted here.</summary>
public sealed record AiServiceSetup(string? Key = null, string? Model = null, string? Address = null, string? ImageModel = null);

/// <summary>
/// The AI settings the Mania programs share: the engine, and each service's key, model and address. They are in
/// ai.json in the shared folder; docs/suite-contract.md sets out the file and its rules.
/// </summary>
/// <param name="program">The program asking, by its id in the suite, such as "retro-mania".</param>
public sealed class AiSettings(SharedFolder folder, string program)
{
    public const int CurrentFormat = 1;

    private JsonObject? Read() => SharedJson.Read(folder.AiFile) is { } root && SharedJson.Format(root) <= CurrentFormat ? root : null;

    /// <summary>
    /// True once this program's own settings have been brought in. Until then, and whenever the file can't be used,
    /// the program goes by its own settings.
    /// </summary>
    public bool Ready => SharedJson.Text(Read()?["imported"], program) is not null;

    /// <summary>
    /// Brings in what the program had set up itself, once. Only what is missing is filled in: nothing another
    /// program set is replaced. If the programs were using different engines, this one stays on its own until an
    /// engine is next chosen in it. False when it couldn't be saved.
    /// </summary>
    /// <param name="engine">The engine the user chose in the program; null when they never chose one.</param>
    /// <param name="imageQuality">OpenAI's picture quality, where the user changed it in the program.</param>
    public bool Import(string? engine, IReadOnlyDictionary<string, AiServiceSetup> services, string? imageQuality = null)
    {
        if (Ready)
            return true;
        return Change(root =>
        {
            var imported = Child(root, "imported");
            if (SharedJson.Text(imported, program) is not null)
                return;
            if (engine is not null)
            {
                if (SharedJson.Text(root, "engine") is not { } shared)
                    root["engine"] = engine;
                else if (shared != engine)
                    Child(root, "engines")[program] = engine;
            }
            foreach (var (id, setup) in services)
            {
                var entry = Service(root, id);
                void Fill(string name, string? value)
                {
                    if (!string.IsNullOrWhiteSpace(value) && string.IsNullOrEmpty(SharedJson.Text(entry, name)))
                        entry[name] = value.Trim();
                }
                Fill("key", Secrets.Suite.Protect(setup.Key?.Trim()));
                Fill("model", setup.Model);
                Fill("address", setup.Address);
                Fill("imageModel", setup.ImageModel);
                Tidy(root, id);
            }
            if (Blank(imageQuality) is { } quality && Blank(SharedJson.Text(root, "imageQuality")) is null)
                root["imageQuality"] = quality;
            imported[program] = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        });
    }

    /// <summary>The engine this program uses: the suite's, unless it kept its own when the settings were brought in. Null when none was chosen.</summary>
    public string? Engine => Read() is { } root ? EngineIn(root) : null;

    private string? EngineIn(JsonObject root) => SharedJson.Text(root["engines"], program) ?? SharedJson.Text(root, "engine");

    /// <summary>Chooses the engine for the suite. Saving the one already in use changes nothing.</summary>
    public bool SetEngine(string engine) => Engine == engine || Change(root =>
    {
        root["engine"] = engine;
        if (root["engines"] is JsonObject own)
        {
            own.Remove(program);
            if (own.Count == 0)
                root.Remove("engines");
        }
    });

    public string? Key(string service) => Secrets.Suite.Unprotect(Get(service, "key"));

    /// <summary>Stores a key encrypted for this Windows user; null forgets it.</summary>
    public bool SetKey(string service, string? key) =>
        Key(service) == Blank(key) || Set(service, "key", Secrets.Suite.Protect(Blank(key)));

    public string? Model(string service) => Get(service, "model");

    public bool SetModel(string service, string? model) => Set(service, "model", model);

    /// <summary>The address of the user's own choice of service.</summary>
    public string? Address(string service) => Get(service, "address");

    public bool SetAddress(string service, string? address) => Set(service, "address", address);

    /// <summary>The picture model, where the user changed it from the usual one.</summary>
    public string? ImageModel(string service) => Get(service, "imageModel");

    public bool SetImageModel(string service, string? model) => Set(service, "imageModel", model);

    /// <summary>OpenAI's picture quality, where the user changed it from the usual one.</summary>
    public string? ImageQuality => Blank(SharedJson.Text(Read(), "imageQuality"));

    public bool SetImageQuality(string? quality) => Read() is not null && ImageQuality == Blank(quality) || Change(root =>
    {
        if (Blank(quality) is { } text)
            root["imageQuality"] = text;
        else
            root.Remove("imageQuality");
    });

    /// <summary>The folder the shared Ollama is in; null until a program records one.</summary>
    public string? OllamaFolder => SharedJson.Text(Read()?["ollama"], "folder");

    public bool SetOllamaFolder(string path) => OllamaFolder == path || Change(root => Child(root, "ollama")["folder"] = path);

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private string? Get(string service, string name) => Blank(SharedJson.Text((Read()?["services"] as JsonObject)?[service], name));

    private bool Set(string service, string name, string? value) => Read() is not null && Get(service, name) == Blank(value) || Change(root =>
    {
        var entry = Service(root, service);
        if (Blank(value) is { } text)
            entry[name] = text;
        else
            entry.Remove(name);
        Tidy(root, service);
    });

    private static JsonObject Child(JsonObject parent, string name)
    {
        if (parent[name] is not JsonObject child)
            parent[name] = child = [];
        return child;
    }

    private static JsonObject Service(JsonObject root, string id) => Child(Child(root, "services"), id);

    private static void Tidy(JsonObject root, string id)
    {
        if (root["services"] is JsonObject services && services[id] is JsonObject { Count: 0 })
            services.Remove(id);
    }

    private bool Change(Action<JsonObject> change)
    {
        // A file from a newer suite is read-only to this version.
        if (SharedJson.Read(folder.AiFile) is { } now && SharedJson.Format(now) > CurrentFormat)
            return false;
        return SharedJson.Change(folder.AiFile, root =>
        {
            root["format"] = CurrentFormat;
            change(root);
        });
    }
}
