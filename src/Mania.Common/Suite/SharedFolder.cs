namespace Mania.Common.Suite;

/// <summary>
/// The folder every Mania program shares for the current Windows user: %LOCALAPPDATA%\Mania. The environment
/// variable MANIA_SHARED names another, for tests. What is in it is set out in docs/suite-contract.md.
/// </summary>
public sealed class SharedFolder(string path)
{
    public const string Variable = "MANIA_SHARED";

    public string Path { get; } = path;

    /// <summary>The theme catalogue, written by Theme Mania only.</summary>
    public string ThemesFile => System.IO.Path.Combine(Path, "themes.json");

    /// <summary>The suite theme and the register of installed programs, written by every program.</summary>
    public string SuiteFile => System.IO.Path.Combine(Path, "suite.json");

    /// <summary>The AI engine, models and keys every program uses, written by every program.</summary>
    public string AiFile => System.IO.Path.Combine(Path, "ai.json");

    /// <summary>What the user added to the AI skills, written by every program with AI.</summary>
    public string SkillsFile => System.IO.Path.Combine(Path, "skills.json");

    /// <summary>When each program looks for its updates, written by every program.</summary>
    public string UpdatesFile => System.IO.Path.Combine(Path, "updates.json");

    /// <summary>Where Ollama is kept unless ai.json names another folder.</summary>
    public string OllamaFolder => System.IO.Path.Combine(Path, "ollama");

    public static SharedFolder Default
    {
        get
        {
            var named = Environment.GetEnvironmentVariable(Variable);
            return new(string.IsNullOrWhiteSpace(named)
                ? System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Mania")
                : named);
        }
    }
}
