using Mania.Common.Themes;

namespace Mania.Common.Tests;

public sealed class ThemeCatalogueTests : IDisposable
{
    private readonly TempShared _shared = new();

    public void Dispose() => _shared.Dispose();

    private static string Theme(string id, string name, string accent = "#112233", string more = "") => $$$"""
        {"id":"{{{id}}}","name":"{{{name}}}","userMade":true,"colours":{"surface0":"#000000","surface1":"#010101","surface2":"#020202",
         "surface3":"#030303","line":"#404040","accent":"{{{accent}}}","text":"#FFFFFF"{{{more}}}}}
        """;

    private static string Catalogue(params string[] themes) => $$"""{"format":1,"themes":[{{string.Join(',', themes)}}]}""";

    [Fact]
    public void Without_a_shared_catalogue_the_fifteen_built_in_themes_are_offered()
    {
        var themes = ThemeCatalogue.Load(_shared.Folder);

        Assert.Equal(15, themes.Count);
        Assert.Equal("Aqua", themes[0].Name);
        Assert.Equal("tm-aqua", themes[0].ProgramId);
        Assert.Equal("#00CEE6", themes[0].Colours.Accent);
    }

    [Fact]
    public void In_every_built_in_theme_words_can_be_read()
    {
        Assert.All(ThemeCatalogue.BuiltIn, t =>
        {
            var c = t.Colours;
            foreach (var surface in new[] { c.Surface0, c.Surface1, c.Surface2 })
            {
                Assert.True(ManiaColour.Contrast(c.Text, surface) >= 4.5, t.Name);
                Assert.True(ManiaColour.Contrast(c.TextSecondary, surface) >= 4.5, t.Name);
                Assert.True(ManiaColour.Contrast(c.Bad, surface) >= 4.5, t.Name);
            }
            Assert.True(ManiaColour.Contrast(c.OnAccent, c.Accent) >= 4.5, t.Name);
            Assert.True(ManiaColour.Contrast("#FFFFFF", c.Selection) >= 4.5, t.Name);
        });
    }

    [Fact]
    public void A_new_theme_and_changed_colours_come_from_the_shared_catalogue()
    {
        _shared.Write(_shared.Folder.ThemesFile, Catalogue(Theme("my-own", "Zesty"), Theme("aqua", "Aqua", "#abcdef")));

        var themes = ThemeCatalogue.Load(_shared.Folder);

        Assert.Equal(16, themes.Count);
        Assert.Equal("Zesty", themes[^1].Name);
        Assert.Equal("#ABCDEF", themes.Single(t => t.Id == "aqua").Colours.Accent);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"format":1}""")]
    [InlineData("""{"format":2,"themes":[{"id":"later"}]}""")]
    [InlineData("""{"format":1,"themes":[null,3,{"id":7}]}""")]
    public void A_catalogue_that_cannot_be_used_leaves_the_built_in_themes(string text)
    {
        _shared.Write(_shared.Folder.ThemesFile, text);
        Assert.Equal(15, ThemeCatalogue.Load(_shared.Folder).Count);
    }

    [Fact]
    public void A_damaged_theme_is_left_out_and_the_rest_kept()
    {
        var noAccent = Theme("half", "Half", "blue");
        var badId = Theme("../up", "Up");

        Assert.Equal(["fine"], ThemeCatalogue.Parse(Catalogue(noAccent, badId, Theme("fine", "Fine"))).Select(t => t.Id));
    }

    [Fact]
    public void A_role_the_catalogue_leaves_out_takes_the_nearest_one()
    {
        var c = ThemeCatalogue.Parse(Catalogue(Theme("plain", "Plain", more: ""","alert":"#FF0000","future":"#123456" """))).Single().Colours;

        Assert.Equal(("#030303", "#112233", "#FF0000", "#FFFFFF"), (c.Surface4, c.AccentHigh, c.Bad, c.TextControls));
        Assert.Equal("#FFFFFF", c.OnAccent);
    }

    [Fact]
    public void A_deep_colour_is_lifted_only_until_it_reads()
    {
        Assert.Equal("#E8AC28", ManiaColour.Readable("#E8AC28", "#060D15"));
        var lifted = ManiaColour.Readable("#0A8074", "#050B0C");
        Assert.NotEqual("#0A8074", lifted);
        Assert.True(ManiaColour.Contrast(lifted, "#050B0C") >= 4.5);
    }
}
