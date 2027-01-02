using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Mania.Common.Ai.Skills;
using Mania.Common.Suite;

namespace Mania.Common.Ai.Pages.Tests;

/// <summary>Adding an emulator setting on the AI Skills page, with a stand-in for the emulator. Nothing is drawn.</summary>
public sealed class SettingPageTests : IDisposable
{
    private readonly SharedFolder _folder = new(Path.Combine(Path.GetTempPath(), "mania-pages-" + Guid.NewGuid().ToString("N")));
    private readonly List<SkillSetting> _checked = [];
    private string? _refusal;

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<Application>().UseHeadless(new AvaloniaHeadlessPlatformOptions());

    public void Dispose()
    {
        if (Directory.Exists(_folder.Path))
            Directory.Delete(_folder.Path, true);
    }

    private AiSkill Support => SkillLibrary.Get("retro-mania", SkillLibrary.RetroSupport, _folder);

    private SkillsPage Page()
    {
        var page = new SkillsPage(new SkillsHost("retro-mania", _folder, new("", "", "", "", "", ""), new Dictionary<string, string>())
        {
            Try = (_, _, _) => Task.FromResult("An answer"),
            Settings = skill => skill.Id != SkillLibrary.RetroSupport ? [] :
            [
                new("dolphin-settings", "Dolphin", () => [new("SomethingNew", "False", "GFX.ini", "Settings"), new("Depth", "3", "GFX.ini", "Settings"), new("MSAA", "1", "GFX.ini", "Settings"),
                    new("DumpPath", "x", "Dolphin.ini", "General"), new("Folder", "C:\\x", "Dolphin.ini", "General")], setting =>
                {
                    _checked.Add(setting);
                    return _refusal;
                }),
                new("pcsx2-settings", "PCSX2", () => throw new SettingsException("It can't be read."), _ => null),
            ],
        });
        Named<ComboBox>(page, "Skill").SelectedItem = "Retro Support";
        return page;
    }

    private static IEnumerable<Control> Everything(Control page) => page.GetLogicalDescendants().OfType<Control>();

    private static T Named<T>(Control page, string name) where T : Control => Everything(page).OfType<T>().Single(c => AutomationProperties.GetName(c) == name);

    private static void Press(Control page, string name) =>
        Everything(page).OfType<Button>().First(b => b.Content as string == name || AutomationProperties.GetName(b) == name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static bool Says(Control page, string words) => Everything(page).OfType<TextBlock>().Any(t => t.IsVisible && t.Text?.Contains(words) == true);

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 500 && !done(); i++)
            await Task.Delay(10);
        Assert.True(done());
    }

    private static async Task Run(Func<Task> test)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(SettingPageTests));
        await session.Dispatch(async () =>
        {
            await test();
            return true;
        }, CancellationToken.None);
    }

    [Fact]
    public Task A_setting_is_found_described_checked_saved_and_changed() => Run(async () =>
    {
        var page = Page();
        Press(page, "Add a setting…");
        Named<ComboBox>(page, "Emulator").SelectedItem = "PCSX2";
        await Until(() => Says(page, "It can't be read."));
        Named<ComboBox>(page, "Emulator").SelectedItem = "Dolphin";
        var list = Named<ListBox>(page, "Settings");
        await Until(() => list.ItemCount > 0);
        // MSAA is built in; the others hold folders.
        Assert.Equal(["Depth  (Settings)  is now 3", "SomethingNew  (Settings)  is now False"], list.Items.Select(i => i!.ToString()));
        Named<TextBox>(page, "Search").Text = "depth";
        await Until(() => list.ItemCount == 1);
        list.SelectedIndex = 0;

        Press(page, "Save setting");
        Assert.True(Says(page, "Write the lowest and the highest number"));
        Named<TextBox>(page, "Lowest").Text = "0";
        Named<TextBox>(page, "Highest").Text = "9";
        Press(page, "Save setting");
        Assert.True(Says(page, "Write what the setting does"));
        Named<TextBox>(page, "What it does").Text = "how deep it looks";
        _refusal = "Dolphin doesn't take that.";
        Press(page, "Save setting");
        await Until(() => Says(page, _refusal));
        Assert.Empty(Support.Additions);
        _refusal = null;
        Press(page, "Save setting");
        await Until(() => Support.Additions.Count == 1);
        Assert.Equal(2, _checked.Count);
        Assert.Equal(new SkillSetting("Depth", "how deep it looks", null, "GFX.ini", "Settings") { Least = 0, Most = 9 }, Support.Settings("dolphin-settings")[^1] with { Choices = _checked[1].Choices });

        await Until(() => Says(page, "how deep it looks (0 to 9)"));
        Press(page, "Edit Depth");
        Assert.Equal("9", Named<TextBox>(page, "Highest").Text);
        Named<TextBox>(page, "Highest").Text = "5";
        Press(page, "Save setting");
        await Until(() => Support.Settings("dolphin-settings")[^1].Most == 5);
        await Until(() => Says(page, "how deep it looks (0 to 5)"));
        Press(page, "Switch off Depth");
        Assert.DoesNotContain(Support.Settings("dolphin-settings"), s => s.Key == "Depth");
    });

    [Fact]
    public Task An_on_or_off_setting_keeps_the_emulators_spelling() => Run(async () =>
    {
        var page = Page();
        Press(page, "Add a setting…");
        Named<ComboBox>(page, "Emulator").SelectedItem = "Dolphin";
        var list = Named<ListBox>(page, "Settings");
        await Until(() => list.ItemCount == 2);
        list.SelectedIndex = 1;
        Assert.Equal("On or off", Named<ComboBox>(page, "What it can be").SelectedItem);
        Named<TextBox>(page, "What it does").Text = "something";
        Press(page, "Save setting");
        await Until(() => Support.Additions.Count == 1);
        Assert.Equal(["True", "False"], Support.Settings("dolphin-settings")[^1].Choices);
    });
}
