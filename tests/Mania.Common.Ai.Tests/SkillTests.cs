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
        Assert.Equal(["retro-support", "theme-designer"], SkillLibrary.For("retro-mania").Select(s => s.Id));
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
