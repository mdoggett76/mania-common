using Mania.Common.Suite;

namespace Mania.Common.Tests;

public sealed class ManiaSuiteTests : IDisposable
{
    private readonly TempShared _shared = new();

    private ManiaSuite Suite => new(_shared.Folder);

    public void Dispose() => _shared.Dispose();

    [Fact]
    public void Before_any_program_has_written_there_is_no_theme_and_no_program()
    {
        Assert.Null(Suite.Theme);
        Assert.Empty(Suite.Programs);
        Assert.False(Directory.Exists(_shared.Folder.Path));
    }

    [Fact]
    public void Programs_and_the_theme_are_remembered_beside_values_this_version_does_not_know()
    {
        _shared.Write(_shared.Folder.SuiteFile, """{"format":1,"later":[1],"programs":{"other":{"name":"Other","extra":true}}}""");

        Assert.True(Suite.SetTheme("lava"));
        Assert.True(Suite.Register("retro-mania", "Retro Mania", "3.6.0", @"C:\nowhere\RetroMania.exe"));
        Assert.True(Suite.Register("retro-mania", "Retro Mania", "3.6.1", @"C:\nowhere\RetroMania.exe"));

        Assert.Equal("lava", Suite.Theme);
        Assert.Equal([("other", ""), ("retro-mania", "3.6.1")], Suite.Programs.Select(p => (p.Id, p.Version)));
        Assert.False(Suite.Programs[1].IsThere);
        var text = File.ReadAllText(_shared.Folder.SuiteFile);
        Assert.Contains("\"later\"", text);
        Assert.Contains("\"extra\"", text);
    }

    [Theory]
    [InlineData("""{"format":9,"theme":"lava"}""")]
    [InlineData("damaged")]
    public void A_file_from_a_newer_suite_or_a_damaged_one_is_not_replaced(string text)
    {
        _shared.Write(_shared.Folder.SuiteFile, text);

        Assert.Null(Suite.Theme);
        Assert.False(Suite.SetTheme("aqua"));
        Assert.Equal(text, File.ReadAllText(_shared.Folder.SuiteFile));
    }

    [Fact]
    public void Programs_starting_together_all_get_registered()
    {
        Parallel.For(0, 12, i => Assert.True(Suite.Register("p" + i, "P", "1", "")));
        Assert.Equal(12, Suite.Programs.Count);
        Assert.Equal([_shared.Folder.SuiteFile], Directory.GetFiles(_shared.Folder.Path));
    }

    [Fact]
    public void A_lock_left_behind_is_taken_over_and_a_live_one_is_respected()
    {
        var held = _shared.Folder.SuiteFile + ".lock";
        _shared.Write(held, "");
        Assert.False(SharedJson.Change(_shared.Folder.SuiteFile, _ => { }, TimeSpan.FromMilliseconds(150)));

        File.SetLastWriteTimeUtc(held, DateTime.UtcNow.AddMinutes(-2));
        Assert.True(Suite.SetTheme("aqua"));
        Assert.False(File.Exists(held));
    }
}
