namespace Mania.Common.Themes;

/// <summary>
/// A theme's colours by role, each as #RRGGBB. The catalogue must give the ones a program can't do without; a role
/// it leaves out takes the nearest one, so an older catalogue still works with a newer program.
/// </summary>
public sealed class ManiaPalette
{
    internal static readonly string[] Needed = ["surface0", "surface1", "surface2", "surface3", "line", "accent", "text"];

    private readonly IReadOnlyDictionary<string, string> _colours;

    internal ManiaPalette(IReadOnlyDictionary<string, string> colours) => _colours = colours;

    private string Get(string role, string otherwise) => _colours.GetValueOrDefault(role, otherwise);

    /// <summary>The deepest surface: behind everything.</summary>
    public string Surface0 => _colours["surface0"];

    /// <summary>The window's own surface.</summary>
    public string Surface1 => _colours["surface1"];

    /// <summary>Panels and bars.</summary>
    public string Surface2 => _colours["surface2"];

    /// <summary>Raised controls.</summary>
    public string Surface3 => _colours["surface3"];

    /// <summary>A control under the pointer.</summary>
    public string Surface4 => Get("surface4", Surface3);

    public string Line => _colours["line"];

    /// <summary>The main accent, and where the signature gradient starts.</summary>
    public string Accent => _colours["accent"];

    public string AccentHigh => Get("accentHigh", Accent);

    public string AccentLow => Get("accentLow", Accent);

    /// <summary>Where the signature gradient ends. Often a deep shade: lift it with <see cref="ManiaColour.Readable"/> for words.</summary>
    public string GradientEnd => Get("gradientEnd", Accent);

    /// <summary>The theme's second highlight, on close buttons and small details. Not always red.</summary>
    public string Alert => Get("alert", "#FF5A5A");

    /// <summary>Something is wrong: always reads as bad news, unlike <see cref="Alert"/>.</summary>
    public string Bad => Get("bad", Alert);

    public string Warning => Get("warning", "#FFBA3C");

    public string Text => _colours["text"];

    public string TextSecondary => Get("textSecondary", ManiaColour.Mix(Text, Surface1, 0.3));

    /// <summary>Words on buttons, menus and tabs.</summary>
    public string TextControls => Get("textControls", Text);

    /// <summary>Words on the accent colour.</summary>
    public string OnAccent => Get("onAccent", ManiaColour.Luminance(Accent) > 0.18 ? "#0B0B14" : "#FFFFFF");

    /// <summary>Behind selected items; white words read on it.</summary>
    public string Selection => Get("selection", ManiaColour.Mix(Surface2, Accent, 0.4));

    public string ScrollThumb => Get("scrollThumb", Line);
}

/// <summary>One theme of the catalogue.</summary>
/// <param name="Id">Theme Mania's folder name for it, such as "reactor", or "my-…" for one the user made.</param>
/// <param name="About">A few words on its colours.</param>
/// <param name="UserMade">True when it came from the theme creator on this PC.</param>
public sealed record ManiaTheme(string Id, string Name, string About, string Author, bool UserMade, ManiaPalette Colours)
{
    /// <summary>What the id is prefixed with where a program lists its own themes beside these.</summary>
    public const string Prefix = "tm-";

    /// <summary>The id a program stores for it, such as "tm-reactor".</summary>
    public string ProgramId => Prefix + Id;
}
