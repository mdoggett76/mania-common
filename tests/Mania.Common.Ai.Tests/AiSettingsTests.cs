using System.Text.Json.Nodes;

namespace Mania.Common.Ai.Tests;

public sealed class AiSettingsTests : IDisposable
{
    private readonly TempShared _temp = new();

    public void Dispose() => _temp.Dispose();

    private AiSettings For(string program) => new(_temp.Folder, program);

    private JsonObject Saved() => JsonNode.Parse(File.ReadAllText(_temp.Folder.AiFile))!.AsObject();

    private static readonly Dictionary<string, AiServiceSetup> None = [];

    [Fact]
    public void What_a_program_had_is_brought_in_once()
    {
        var retro = For("retro-mania");
        Assert.False(retro.Ready);
        Assert.True(retro.Import("claude", new Dictionary<string, AiServiceSetup>
        {
            ["claude"] = new(Key: " not-a-real-key ", Model: "claude-x"),
            ["custom"] = new(Address: "http://localhost:1234/v1"),
            ["gemini"] = new(),
        }));
        Assert.True(retro.Ready);
        Assert.Equal(("claude", "not-a-real-key", "claude-x"), (retro.Engine, retro.Key("claude"), retro.Model("claude")));
        Assert.Equal("http://localhost:1234/v1", retro.Address("custom"));
        Assert.False(Saved()["services"]!.AsObject().ContainsKey("gemini"));
        if (OperatingSystem.IsWindows())
            Assert.DoesNotContain("not-a-real-key", File.ReadAllText(_temp.Folder.AiFile));

        // A second time changes nothing, even if something was cleared since.
        Assert.True(retro.SetKey("claude", null));
        Assert.True(retro.Import("openai", new Dictionary<string, AiServiceSetup> { ["claude"] = new(Key: "old") }));
        Assert.Equal("claude", retro.Engine);
        Assert.Null(retro.Key("claude"));
    }

    [Fact]
    public void A_second_program_fills_gaps_and_keeps_its_own_engine_until_one_is_chosen()
    {
        var retro = For("retro-mania");
        var theme = For("theme-mania");
        retro.Import("ollama", new Dictionary<string, AiServiceSetup> { ["openai"] = new(Model: "first") });
        theme.Import("openai", new Dictionary<string, AiServiceSetup> { ["openai"] = new(Key: "k", Model: "second") });

        Assert.Equal(("ollama", "openai"), (retro.Engine, theme.Engine));
        Assert.Equal(("first", "k"), (retro.Model("openai"), retro.Key("openai")));

        // Saving the engine it already has isn't a choice; another one is, for the whole suite.
        Assert.True(theme.SetEngine("openai"));
        Assert.Equal("ollama", retro.Engine);
        Assert.True(theme.SetEngine("claude"));
        Assert.Equal(("claude", "claude"), (retro.Engine, theme.Engine));
        Assert.False(Saved().ContainsKey("engines"));
    }

    [Fact]
    public void The_picture_quality_is_shared_where_it_was_changed()
    {
        var theme = For("theme-mania");
        theme.Import(null, None, "low");
        For("retro-mania").Import(null, None, "max");
        Assert.Equal("low", For("retro-mania").ImageQuality);
        Assert.True(theme.SetImageQuality("medium"));
        Assert.Equal("medium", Saved()["imageQuality"]!.GetValue<string>());
        Assert.True(theme.SetImageQuality(null));
        Assert.False(Saved().ContainsKey("imageQuality"));
        Assert.Null(theme.ImageQuality);
    }

    [Fact]
    public void A_program_that_never_chose_an_engine_takes_the_suites()
    {
        For("theme-mania").Import(null, None);
        For("retro-mania").Import("gemini", None);
        Assert.Equal("gemini", For("theme-mania").Engine);
    }

    [Fact]
    public void Values_from_later_versions_are_kept_and_newer_or_damaged_files_left_alone()
    {
        Directory.CreateDirectory(_temp.Folder.Path);
        File.WriteAllText(_temp.Folder.AiFile, """{"format":1,"later":true,"services":{"openai":{"voice":"x"}}}""");
        var ai = For("retro-mania");
        Assert.True(ai.SetModel("openai", "m"));
        Assert.True(ai.SetModel("openai", null));
        Assert.Equal("x", (string?)Saved()["services"]!["openai"]!["voice"]);
        Assert.True((bool)Saved()["later"]!);

        foreach (var text in new[] { """{"format":2,"engine":"claude","imported":{"retro-mania":"x"}}""", "{ damaged" })
        {
            File.WriteAllText(_temp.Folder.AiFile, text);
            Assert.False(ai.Ready);
            Assert.Null(ai.Engine);
            Assert.False(ai.Import("claude", None));
            Assert.False(ai.SetEngine("ollama"));
            Assert.False(ai.SetModel("openai", null));
            Assert.Equal(text, File.ReadAllText(_temp.Folder.AiFile));
        }
    }

    [Fact]
    public void Odd_values_in_the_file_are_no_error()
    {
        Directory.CreateDirectory(_temp.Folder.Path);
        File.WriteAllText(_temp.Folder.AiFile, """{"engine":3,"engines":[],"services":"x","ollama":1,"imported":0}""");
        var ai = For("retro-mania");
        Assert.Null(ai.Engine);
        Assert.Null(ai.Key("openai"));
        Assert.Null(ai.OllamaFolder);
        Assert.True(ai.Import("claude", new Dictionary<string, AiServiceSetup> { ["claude"] = new(Model: "m") }));
        Assert.Equal("m", ai.Model("claude"));
    }

    [Fact]
    public void Secrets_for_one_purpose_are_not_read_with_another()
    {
        var stored = Secrets.Suite.Protect("hunter2");
        Assert.Equal("hunter2", Secrets.Suite.Unprotect(stored));
        Assert.Null(Secrets.Suite.Protect(""));
        if (OperatingSystem.IsWindows())
            Assert.Null(new Secrets("something else").Unprotect(stored));
    }

    [Fact]
    public void Ollama_is_moved_with_its_models_and_found_again()
    {
        var ai = For("retro-mania");
        var own = Path.Combine(_temp.Folder.Path, "library", "ollama");
        var shared = _temp.Folder.OllamaFolder;
        // Nothing installed yet: the shared folder is where it would go, and nothing is recorded.
        Assert.Equal(shared, OllamaHome.Settle(ai, own, shared));
        Assert.Null(ai.OllamaFolder);

        Directory.CreateDirectory(Path.Combine(own, "models"));
        File.WriteAllText(Path.Combine(own, "ollama.exe"), "x");
        File.WriteAllText(Path.Combine(own, "models", "big"), "model");
        Assert.Equal(shared, OllamaHome.Settle(ai, own, shared));
        Assert.Equal("model", File.ReadAllText(Path.Combine(shared, "models", "big")));
        Assert.False(Directory.Exists(own));
        Assert.Equal(shared, For("theme-mania").OllamaFolder);
        Assert.Equal(shared, OllamaHome.Settle(ai, own, shared));
    }

    [Fact]
    public void Ollama_that_cannot_be_moved_is_used_where_it_is()
    {
        var ai = For("retro-mania");
        var own = Path.Combine(_temp.Folder.Path, "library", "ollama");
        var shared = _temp.Folder.OllamaFolder;
        Directory.CreateDirectory(own);
        File.WriteAllText(Path.Combine(own, "ollama.exe"), "x");
        // Something is in the way.
        Directory.CreateDirectory(shared);
        File.WriteAllText(Path.Combine(shared, "left over"), "x");
        Assert.Equal(own, OllamaHome.Settle(ai, own, shared));
        Assert.Equal(own, ai.OllamaFolder);

        // The library was copied elsewhere, and Ollama with it: the record is put right though the old copy is still there.
        var later = Path.Combine(_temp.Folder.Path, "moved", "ollama");
        Directory.CreateDirectory(later);
        File.Copy(Path.Combine(own, "ollama.exe"), Path.Combine(later, "ollama.exe"));
        Assert.Equal(later, OllamaHome.Settle(ai, later, shared));
        Assert.Equal(later, ai.OllamaFolder);
    }
}
