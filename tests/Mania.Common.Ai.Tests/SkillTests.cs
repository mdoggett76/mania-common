using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mania.Common.Ai.Skills;

namespace Mania.Common.Ai.Tests;

public class SkillTests
{
    private static readonly string[] Programs = ["retro-mania", "theme-mania", "system-mania"];

    [Fact]
    public void Each_program_gets_only_the_skills_assigned_to_it()
    {
        Assert.Equal(["game-companion", "game-details", "library-assistant", "retro-support", "theme-designer"], SkillLibrary.For("retro-mania").Select(s => s.Id));
        Assert.Equal(["theme-designer"], SkillLibrary.For("theme-mania").Select(s => s.Id));
        Assert.Empty(SkillLibrary.For("system-mania"));
        Assert.Throws<KeyNotFoundException>(() => SkillLibrary.Get("theme-mania", SkillLibrary.RetroSupport));
    }

    [Fact]
    public void Every_shipped_part_is_sound()
    {
        foreach (var skill in Programs.SelectMany(SkillLibrary.For))
        {
            Assert.Equal(skill.Parts.Count, skill.Parts.Select(p => p.Id).Distinct().Count());
            foreach (var kind in Enum.GetValues<SkillPartKind>())
                Assert.Contains(skill.Parts, p => p.Kind == kind);
            foreach (var part in skill.Parts)
            {
                Assert.Matches("^[a-z0-9-]+$", part.Id);
                Assert.NotEmpty(part.Title.Trim());
                Assert.NotEmpty(part.Text.Trim());
                Assert.Equal(part.Settings.Count > 0, part.Text.Contains("{{settings}}"));
                Assert.Equal(part.Settings.Count, part.Settings.Select(s => s.Key).Distinct().Count());
                foreach (var setting in part.Settings)
                {
                    Assert.True(setting.Choices.Count > 0 || setting.Least < setting.Most, setting.Key);
                    Assert.DoesNotMatch(new Regex("path|directory|password|username|token|_ip_|address", RegexOptions.IgnoreCase), setting.Key);
                    Assert.True(setting.Default is null || setting.Accepts(setting.Default), setting.Key);
                }
            }
        }
    }

    [Fact]
    public void The_theme_skill_shares_its_guidance_and_keeps_each_programs_colours_apart()
    {
        var retro = SkillLibrary.Get("retro-mania", SkillLibrary.ThemeDesigner);
        var theme = SkillLibrary.Get("theme-mania", SkillLibrary.ThemeDesigner);
        Assert.Contains("only-what-is-asked", retro.Parts.Select(p => p.Id).Intersect(theme.Parts.Select(p => p.Id)));
        Assert.Contains("accent2", retro.Part("colours-retro").Text);
        Assert.Throws<KeyNotFoundException>(() => theme.Part("colours-retro"));
    }

    private static AiSkill Made(string parts) => SkillLibrary.Read(JsonNode.Parse($$"""
        { "format": 1, "id": "x", "name": "X", "about": "", "programs": ["retro-mania"], "parts": [{{parts}}] }
        """)!.AsObject(), "retro-mania");

    [Fact]
    public void A_prompt_has_the_parts_that_apply_in_order_with_their_values()
    {
        var skill = Made("""
            { "id": "a", "kind": "instruction", "title": "A", "text": ["Hello {{who}}.", "{{extra}}", "", "End"] },
            { "id": "b", "kind": "topic", "title": "B", "when": ["tv", "pad"], "text": ["On a TV."] },
            { "id": "c", "kind": "action", "title": "C", "text": ["{{extra}}"] },
            { "id": "d", "kind": "action", "title": "D", "programs": ["theme-mania"], "text": ["Not here"] },
            { "id": "e", "kind": "action", "title": "E", "task": "paint", "text": ["Paint {{who}}"] },
            { "id": "f", "kind": "action", "title": "F", "text": ["Set:", "{{settings}}"], "settings": [
              { "key": "k", "meaning": "how loud", "range": [0, 1.5], "decimals": true }, { "key": "m", "meaning": "way", "choices": ["a", "b"] }] }
            """);
        var values = new Dictionary<string, string> { ["who"] = "{{extra}}", ["extra"] = "" };
        const string set = "Set:\n- k: how loud; 0 to 1.5\n- m: way; a, b";
        Assert.Equal("Hello {{extra}}.\n\nEnd\n" + set, skill.Prompt(values, ["tv"]));
        Assert.Equal("Hello {{extra}}.\n\nEnd\nOn a TV.\n" + set, skill.Prompt(values, ["pad", "tv"]));
        Assert.Equal("Paint me", skill.Prompt(new Dictionary<string, string> { ["who"] = "me" }, task: "paint"));
        Assert.Throws<KeyNotFoundException>(() => skill.Prompt());
    }

    [Fact]
    public void A_setting_takes_only_its_choices_or_a_number_within_its_limits()
    {
        var choice = new SkillSetting("driver", "") { Choices = ["gl", "vulkan"] };
        Assert.True(choice.Accepts("gl"));
        Assert.False(choice.Accepts("GL"));
        Assert.False(choice.Accepts("C:\\evil.dll"));
        var whole = new SkillSetting("rate", "") { Least = -3, Most = 3 };
        Assert.All(["-3", "0", "3"], v => Assert.True(whole.Accepts(v)));
        Assert.All(["-4", "4", "1.5", "", " 1", "+1", "1e0", "NaN"], v => Assert.False(whole.Accepts(v)));
        Assert.True((whole with { Decimals = true }).Accepts("1.5"));
    }
}

public sealed class SkillAdditionTests : IDisposable
{
    private readonly TempShared _shared = new();

    public void Dispose() => _shared.Dispose();

    private SkillAdditions Store => new(_shared.Folder);

    private AiSkill Support => SkillLibrary.Get("retro-mania", SkillLibrary.RetroSupport, _shared.Folder);

    private static SkillAddition Topic(string text, string? onlyFor = null) => new(SkillLibrary.RetroSupport, SkillPartKind.Topic, "Mine", text) { OnlyFor = onlyFor };

    [Fact]
    public void Nothing_added_leaves_the_skill_as_it_ships()
    {
        Assert.Equal(SkillLibrary.Get("retro-mania", SkillLibrary.RetroSupport).Prompt(), Support.Prompt());
        Assert.Equal(0, Support.Used());
    }

    [Fact]
    public void An_addition_is_sent_when_it_applies_and_can_be_changed_switched_off_and_deleted()
    {
        var topic = Topic("My stick is {{settings}}.", "emulator-mame");
        Assert.True(Store.Save(topic));
        Assert.DoesNotContain("My stick", Support.Prompt());
        Assert.EndsWith("- Mine: My stick is {{settings}}.", Support.Prompt(now: ["emulator-mame"]));
        Assert.StartsWith(SkillLibrary.Get("retro-mania", SkillLibrary.RetroSupport).Prompt(), Support.Prompt(now: ["emulator-mame"]));
        Assert.True(Store.Save(topic with { Text = "Changed", Off = true }));
        Assert.Equal(SkillAdditionState.Off, Support.State(Assert.Single(Support.Additions)));
        Assert.DoesNotContain("Changed", Support.Prompt(now: ["emulator-mame"]));
        Assert.True(Store.Delete(topic.Id));
        Assert.Empty(Store.All());
    }

    [Fact]
    public void Each_kind_of_work_gets_its_own_parts_and_what_is_limited_to_it()
    {
        SkillAddition Mine(string text, string? onlyFor = null, string? corrects = null) => new(SkillLibrary.LibraryAssistant, SkillPartKind.Topic, "", text)
        {
            OnlyFor = onlyFor,
            Corrects = corrects,
            Seen = corrects is null ? [] : [SkillLibrary.Get("retro-mania", SkillLibrary.LibraryAssistant).Part(corrects).Version],
        };
        foreach (var a in new[] { Mine("ALWAYS"), Mine("TOURS", "work-journey"), Mine("KEEP", corrects: "check-keep") })
            Assert.True(Store.Save(a));
        var skill = SkillLibrary.Get("retro-mania", SkillLibrary.LibraryAssistant, _shared.Folder);
        var values = new Dictionary<string, string> { ["request"] = "racing" };
        var check = skill.Prompt(values, ["work-check"]);
        Assert.Contains("KEEP", check);
        Assert.Contains("ALWAYS", check);
        Assert.DoesNotContain("TOURS", check);
        var journey = skill.Prompt(values, ["work-journey", "stops"]);
        Assert.Contains("TOURS", journey);
        Assert.DoesNotContain("KEEP", journey);
        Assert.Null(skill.WorkToTry);
        Assert.Equal("work-check", (skill with { Trying = Mine("", corrects: "check-keep") }).WorkToTry);
        Assert.Equal("work-journey", (skill with { Trying = Mine("", "work-journey") }).WorkToTry);
        Assert.Null((skill with { Trying = Mine("", corrects: "sort") }).WorkToTry);
    }

    [Fact]
    public void A_picture_is_described_with_only_what_is_meant_for_it_and_in_plain_sentences()
    {
        SkillAddition Mine(string text, string? onlyFor = null) => new(SkillLibrary.GameDetails, SkillPartKind.Instruction, "Name", text) { OnlyFor = onlyFor };
        var style = SkillLibrary.Get("retro-mania", SkillLibrary.GameDetails).Part("cover-style");
        foreach (var a in new[] { Mine("Use British spelling."), Mine("Use bold colours.", "work-cover"), Mine("A pixel picture.") with { Corrects = style.Id, Seen = [style.Version] } })
            Assert.True(Store.Save(a));
        var skill = SkillLibrary.Get("retro-mania", SkillLibrary.GameDetails, _shared.Folder);
        var values = new Dictionary<string, string> { ["machine"] = "Amiga", ["title"] = "Zool", ["year"] = "", ["genre"] = "", ["about"] = "" };
        var cover = skill.Prompt(values, ["work-cover"]);
        Assert.Contains(style.Text + "\nIn place of that, where they differ: A pixel picture.\n", cover);
        Assert.EndsWith("markings.\nUse bold colours.", cover);
        Assert.DoesNotContain("British", cover);
        var tidy = skill.Prompt(values, ["work-tidy"]);
        Assert.Contains("British", tidy);
        Assert.DoesNotContain("bold", tidy);
    }

    [Fact]
    public void A_correction_follows_its_part_until_an_update_changes_or_removes_the_part()
    {
        var part = Support.Part("fewest-changes");
        var fix = new SkillAddition(SkillLibrary.RetroSupport, part.Kind, "", "Two changes are fine.") { Corrects = part.Id, Seen = [part.Version] };
        Store.Save(fix);
        var prompt = Support.Prompt();
        Assert.Contains(part.Text + "\nCORRECTION FROM THE USER", prompt);
        Assert.DoesNotContain("ADDED BY THE USER", prompt);

        var updated = Support with { Parts = [.. Support.Parts.Select(p => p.Id == part.Id ? new SkillPart(p.Id, p.Kind, p.Title, "New.", p.Task, p.When, p.Settings) : p)] };
        Assert.Equal(SkillAdditionState.PartChanged, updated.State(fix));
        Assert.DoesNotContain("Two changes", updated.Prompt());
        // Seen beside the new one too: it works in this program and in one not yet updated.
        var kept = fix with { Seen = [.. fix.Seen, updated.Part(part.Id).Version] };
        Assert.Equal(SkillAdditionState.On, updated.State(kept));
        Assert.Equal(SkillAdditionState.On, Support.State(kept));

        var without = Support with { Parts = [.. Support.Parts.Where(p => p.Id != part.Id)] };
        Assert.Equal(SkillAdditionState.PartGone, without.State(fix));
        Assert.DoesNotContain("Two changes", without.Prompt());
    }

    [Fact]
    public void An_addition_reaches_only_the_programs_it_concerns()
    {
        SkillAddition Made(string text) => new(SkillLibrary.ThemeDesigner, SkillPartKind.Instruction, "", text);
        Store.Save(Made("both"));
        Store.Save(Made("one") with { Program = "theme-mania" });
        Store.Save(Made("part") with { Corrects = "colours-retro" });
        Store.Save(Made("choice") with { OnlyFor = "big-screen" });
        string[] In(string program) => [.. SkillLibrary.Get(program, SkillLibrary.ThemeDesigner, _shared.Folder).Additions.Select(a => a.Text)];
        Assert.Equal(["both", "part", "choice"], In("retro-mania"));
        Assert.Equal(["both", "one"], In("theme-mania"));
    }

    [Fact]
    public void The_room_counts_the_most_that_can_go_together()
    {
        Store.Save(Topic(new string('a', 96)));
        Store.Save(Topic(new string('b', 196), "emulator-mame"));
        Store.Save(Topic(new string('c', 296), "emulator-dolphin"));
        Store.Save(Topic(new string('d', 46), "machine-ps2"));
        Assert.Equal(100 + 300 + 50, Support.Used());
        Store.Save(Topic(new string('e', AiSkill.Room)));
        Assert.DoesNotContain("eeee", Support.Prompt());
        Assert.Contains("aaaa", Support.Prompt());
    }

    [Fact]
    public void A_damaged_or_newer_file_is_left_alone()
    {
        _shared.Write(_shared.Folder.SkillsFile, """{ "format": 2, "additions": [] }""");
        Assert.Empty(Store.All());
        Assert.False(Store.Save(Topic("x")));
        _shared.Write(_shared.Folder.SkillsFile, "{ damaged");
        Assert.Empty(Support.Additions);
        Assert.False(Store.Save(Topic("x")));
        _shared.Write(_shared.Folder.SkillsFile, """{ "format": 1, "new": 1, "additions": [ 3, { "id": "a", "skill": "gone", "kind": "topic", "text": "t", "later": true } ] }""");
        Assert.Empty(Support.Additions);
        Assert.True(Store.Save(Assert.Single(Store.All()) with { Text = "u" }));
        Assert.Contains("later", File.ReadAllText(_shared.Folder.SkillsFile));
        Assert.Contains("new", File.ReadAllText(_shared.Folder.SkillsFile));
    }
}

public sealed class SkillSettingAdditionTests : IDisposable
{
    private readonly TempShared _shared = new();

    public void Dispose() => _shared.Dispose();

    private SkillAdditions Store => new(_shared.Folder);

    private AiSkill Support => SkillLibrary.Get("retro-mania", SkillLibrary.RetroSupport, _shared.Folder);

    private static SkillAddition Mine(string part, SkillSetting setting, string does = "what it does") =>
        new(SkillLibrary.RetroSupport, SkillPartKind.Action, setting.Key, does) { SettingOf = part, Setting = setting };

    private static SkillSetting Skew => new("audio_max_timing_skew", "") { Least = 0, Most = 0.5m, Decimals = true };

    [Fact]
    public void A_setting_joins_the_ones_that_ship_and_the_ai_is_told_of_it()
    {
        Assert.True(Store.Save(Mine("retroarch-settings", Skew, "how far the speed\nmay change")));
        var dolphin = new SkillSetting("BorderlessFullscreen", "", null, "GFX.ini", "Settings") { Choices = ["True", "False"] };
        Assert.True(Store.Save(Mine("dolphin-settings", dolphin)));

        var shipped = SkillLibrary.Get("retro-mania", SkillLibrary.RetroSupport);
        var all = Support.Settings("retroarch-settings");
        Assert.Equal(shipped.Settings("retroarch-settings").Count + 1, all.Count);
        Assert.True(all[^1].Accepts("0.25"));
        Assert.False(all[^1].Accepts("0.6"));
        Assert.Contains("\n- audio_max_timing_skew: how far the speed may change; 0 to 0.5\n", Support.Prompt());
        Assert.DoesNotContain("ADDED BY THE USER", Support.Prompt());
        Assert.DoesNotContain("BorderlessFullscreen", Support.Prompt());                     // Dolphin's are sent only with a Dolphin game
        Assert.Equal(dolphin with { Meaning = "what it does" }, Support.Settings("dolphin-settings")[^1] with { Choices = dolphin.Choices });
        Assert.Equal(["True", "False"], Support.Settings("dolphin-settings")[^1].Choices);

        foreach (var a in Store.All())
            Store.Save(a with { Off = true });
        Assert.Equal(shipped.Prompt(), Support.Prompt());
        Assert.Equal(shipped.Settings("dolphin-settings").Count, Support.Settings("dolphin-settings").Count);
    }

    [Fact]
    public void A_setting_that_ships_later_is_used_in_place_of_the_users()
    {
        var mine = Mine("retroarch-settings", new("Audio_Latency", "") { Least = 1, Most = 9999 });
        Store.Save(mine);
        Assert.Equal(SkillAdditionState.BuiltIn, Support.State(mine));
        Assert.False(Support.Settings("retroarch-settings").Single(s => s.Key.Equals("audio_latency", StringComparison.OrdinalIgnoreCase)).Accepts("9999"));
        Assert.Equal(SkillAdditionState.PartGone, Support.State(Mine("gone", Skew)));
    }

    [Theory]
    [InlineData("savefile_directory", ""), InlineData("ISOPath0", "General"), InlineData("cheevos_enable", ""), InlineData("netplay_port", ""), InlineData("input_player1_a", "")]
    [InlineData("Enabled", "Achievements"), InlineData("Cross", "Pad1"), InlineData("EthApi", "DEV9/Eth"), InlineData("PSN status", "Net"), InlineData("autoboot_command", "")]
    [InlineData("user-id", ""), InlineData("UserName", ""), InlineData("http", ""), InlineData("gl_lib", ""), InlineData("stdin_cmd_enable", ""), InlineData("sort_savefiles_enable", ""), InlineData("camera_allow", ""), InlineData("config_save_on_exit", ""), InlineData("a\nb", ""), InlineData("a=b", ""), InlineData("x", "a]\n[b"), InlineData("", "")]
    public void Private_or_odd_names_are_refused(string key, string section)
    {
        Assert.NotNull(SettingRules.Problem(new SkillSetting(key, "", null, "", section) { Least = 0, Most = 1 }));
        Assert.False(SettingRules.CanBeAdded(key, section, "1"));
    }

    [Theory]
    [InlineData("audio_max_timing_skew", ""), InlineData("EFBScale", "Hacks"), InlineData("UserHacks_AutoFlushLevel", "EmuCore/GS"), InlineData("Resolution Scale", "Video")]
    [InlineData("support_hdr", ""), InlineData("v-sync", ""), InlineData("beam_width_min", ""), InlineData("layout.fullscreen", "display")]
    public void Ordinary_names_are_taken(string key, string section) => Assert.True(SettingRules.CanBeAdded(key, section, "1"));

    [Fact]
    public void Values_are_plain_words_and_numbers()
    {
        static string? Say(params string[] choices) => SettingRules.Problem(new SkillSetting("quality", "") { Choices = choices });
        Assert.Null(Say("Auto 4:3/3:2", "16:9", "-1", "Stretch to Window", "x2 (fast)"));
        foreach (var odd in new[] { "C:\\x", "c:/x", "/etc", "..", "a\nb", "\"", "#", "-exec", "", " ", "http://x", "%TEMP%", "evil.dll", "slot-mask.png", new string('a', 41), "on\n" })
            Assert.NotNull(Say("fine", odd));
        Assert.NotNull(Say("one"));
        Assert.NotNull(Say("On", "on"));
        Assert.NotNull(Say([.. Enumerable.Range(0, 21).Select(i => "v" + i)]));
        Assert.NotNull(SettingRules.Problem(new SkillSetting("quality", "") { Least = 1, Most = 1 }));
        Assert.NotNull(SettingRules.Problem(new SkillSetting("quality", "", null, "..\\x.ini") { Least = 0, Most = 1 }));
    }

    [Fact]
    public void A_setting_written_into_the_file_by_hand_keeps_to_the_same_rules()
    {
        Store.Save(Mine("retroarch-settings", Skew));
        Store.Save(Mine("retroarch-settings", new("system_directory", "") { Choices = ["a", "b"] }));
        Store.Save(Mine("retroarch-settings", new("video_x", "") { Choices = ["a", "C:\\b"] }));
        Assert.Equal("audio_max_timing_skew", Assert.Single(Store.All()).Setting!.Key);
    }
}
