using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Mania.Common.Ai.Skills;

namespace Mania.Common.Ai.Pages;

/// <summary>A program whose settings a skill can change, and to which a user can add another.</summary>
/// <param name="Part">The skill's action that holds its settings, such as "dolphin-settings".</param>
/// <param name="Name">What the program is called.</param>
/// <param name="Find">The settings it really has that could be added. Problems are SettingsException, in words for the user.</param>
/// <param name="Check">Makes sure that it has the setting and takes the values. Returns what is wrong, in words for the user, or null.</param>
public sealed record SettingsSource(string Part, string Name, Func<IReadOnlyList<FoundSetting>> Find, Func<SkillSetting, string?> Check);

/// <summary>A setting a program has, and what it is now.</summary>
public sealed record FoundSetting(string Key, string Now, string File = "", string Section = "", string Meaning = "");

/// <summary>A program's settings can't be read, said in words for the user.</summary>
public sealed class SettingsException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Adding and changing a setting of the user's own.</summary>
public sealed partial class SkillsPage
{
    private const int MostListed = 1000;

    /// <summary>The spellings programs use for on and off.</summary>
    private static readonly (string On, string Off)[] Switches = [("true", "false"), ("True", "False"), ("1", "0"), ("yes", "no"), ("on", "off"), ("Enabled", "Disabled"), ("enabled", "disabled")];

    /// <summary>One line of the list of settings.</summary>
    private sealed record Listed(FoundSetting Found)
    {
        public override string ToString() => Found.Key + (Found.Section.Length > 0 ? $"  ({Found.Section})" : "") + "  is now " + Found.Now;
    }

    /// <summary>Step one: which program, and which of its settings.</summary>
    private void AddSetting(AiSkill skill, IReadOnlyList<SettingsSource> sources)
    {
        (_deleting, _problem) = (null, "");
        var pick = new ComboBox { ItemsSource = sources.Select(s => s.Name).ToList(), MinWidth = 260, PlaceholderText = "Choose one" };
        AutomationProperties.SetName(pick, "Emulator");
        var look = new TextBox { PlaceholderText = "Part of the setting's name", IsEnabled = false };
        AutomationProperties.SetName(look, "Search");
        var list = new ListBox { Height = 260, IsEnabled = false };
        AutomationProperties.SetName(list, "Settings");
        var note = Hint("Only settings the emulator really has are listed. Ones for folders, accounts, networks, controls and saved games are left out, and so are the ones built in already.");
        IReadOnlyList<FoundSetting> found = [];
        SettingsSource? source = null;
        void Fill()
        {
            var words = (look.Text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            list.ItemsSource = found.Where(f => words.All(w => $"{f.Key} {f.Section} {f.Meaning}".Contains(w, StringComparison.OrdinalIgnoreCase))).Take(MostListed).Select(f => new Listed(f)).ToList();
        }
        look.TextChanged += (_, _) => Fill();
        pick.SelectionChanged += async (_, _) =>
        {
            if (pick.SelectedIndex < 0)
                return;
            var chosen = source = sources[pick.SelectedIndex];
            (found, look.IsEnabled, list.IsEnabled) = ([], false, false);
            Fill();
            note.Text = $"Reading {chosen.Name}'s settings…";
            IReadOnlyList<FoundSetting> read = [];
            string said;
            try
            {
                read = await Task.Run(chosen.Find);
                var has = Skill.Part(chosen.Part).Settings.Select(s => s.Key).Concat(Skill.Additions.Where(a => a.SettingOf == chosen.Part).Select(a => a.Setting!.Key)).ToHashSet(StringComparer.OrdinalIgnoreCase);
                read = [.. read.Where(f => !has.Contains(f.Key) && SettingRules.CanBeAdded(f.Key, f.Section, f.Now)).OrderBy(f => f.Key, StringComparer.OrdinalIgnoreCase)];
                said = read.Count == 0 ? $"{chosen.Name} has no more settings that could be added."
                    : $"{read.Count:N0} settings could be added. One that isn't here may not be written in {chosen.Name}'s settings yet: change it once in {chosen.Name} itself, then look again.";
            }
            catch (SettingsException e)
            {
                said = e.Message;
            }
            if (source != chosen)
                return;                         // another was chosen meanwhile
            (found, note.Text) = (read, said);
            look.IsEnabled = list.IsEnabled = read.Count > 0;
            Fill();
        };
        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedItem is Listed { Found: var f } && source is not null)
                EditSetting(new SkillAddition(skill.Id, SkillPartKind.Action, f.Key, f.Meaning) { SettingOf = source.Part, Setting = new SkillSetting(f.Key, "", null, f.File, f.Section) }, source, f.Now);
        };
        _body.Children.Clear();
        _body.Children.Add(Card(Text("YOUR SETTING", _host.Look.Heading),
            Hint("Lets the AI change one more setting of an emulator when it fixes a game. As with the built-in ones, nothing is changed until you say yes, and it can be undone."),
            Hint("Emulator"), pick, Hint("Setting"), look, list, note, Row(Button("Cancel", _host.Look.Plain, Show))));
    }

    /// <summary>Step two, and changing one later: what it does, and what it may be.</summary>
    /// <param name="now">What it is now, when it has just been picked.</param>
    private void EditSetting(SkillAddition a, SettingsSource source, string? now)
    {
        var skill = Skill;
        (_deleting, _problem) = (null, "");
        var setting = a.Setting!;
        var fresh = now is not null;
        var say = now ?? (setting.Choices.Count > 0 ? setting.Choices[0] : "");
        var onOff = Switches.FirstOrDefault(s => fresh ? say == s.On || say == s.Off : setting.Choices.SequenceEqual([s.On, s.Off]));

        var does = new TextBox { Text = a.Text, MaxLength = 300, AcceptsReturn = false, TextWrapping = TextWrapping.Wrap, PlaceholderText = "For example: makes distant scenery sharper, but slower" };
        AutomationProperties.SetName(does, "What it does");
        var kind = new ComboBox { MinWidth = 260 };
        AutomationProperties.SetName(kind, "What it can be");
        var kinds = new List<string>();
        if (onOff.On is not null)
            kinds.Add("On or off");
        kinds.AddRange(["A number", "One of a list"]);
        kind.ItemsSource = kinds;
        var isNumber = fresh ? decimal.TryParse(now, NumberStyles.Number, CultureInfo.InvariantCulture, out _) : setting.Choices.Count == 0;
        kind.SelectedItem = onOff.On is not null ? "On or off" : isNumber ? "A number" : "One of a list";

        TextBox Number(string name, decimal value)
        {
            var box = new TextBox { Width = 120, Text = fresh ? "" : value.ToString(CultureInfo.InvariantCulture) };
            AutomationProperties.SetName(box, name);
            return box;
        }
        var (least, most) = (Number("Lowest", setting.Least), Number("Highest", setting.Most));
        var decimals = new CheckBox { Content = "Can have a fraction, such as 0.5", IsChecked = fresh ? now!.Contains('.') : setting.Decimals };
        var number = new StackPanel { Spacing = 10, Children = { Row(Middle(Hint("From")), least, Middle(Hint("to")), most), decimals } };
        var choices = new TextBox { AcceptsReturn = true, MinHeight = 90, MaxHeight = 220, Text = fresh ? now + "\n" : string.Join("\n", setting.Choices) };
        AutomationProperties.SetName(choices, "Values");
        var some = new StackPanel { Spacing = 6, Children = { Hint("The values it can be, one to a line, spelt as the emulator spells them"), choices } };
        void Shape() => (number.IsVisible, some.IsVisible) = (kind.SelectedItem as string == "A number", kind.SelectedItem as string == "One of a list");
        kind.SelectionChanged += (_, _) => Shape();
        Shape();

        var wrong = new TextBlock { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold, IsVisible = false };
        void Say(string words) => (wrong.Text, wrong.IsVisible) = (words, words.Length > 0);

        // Null, having said why, while it is not complete.
        SkillAddition? Typed()
        {
            var plain = new SkillSetting(setting.Key, "", null, setting.File, setting.Section);
            static decimal? Read(TextBox box) => decimal.TryParse((box.Text ?? "").Trim(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) ? n : null;
            SkillSetting typed;
            switch (kind.SelectedItem as string)
            {
                case "On or off":
                    typed = plain with { Choices = [onOff.On!, onOff.Off!] };
                    break;
                case "A number" when Read(least) is { } from && Read(most) is { } to:
                    typed = plain with { Least = from, Most = to, Decimals = decimals.IsChecked == true };
                    break;
                case "A number":
                    Say("Write the lowest and the highest number it can be.");
                    return null;
                default:
                    var values = (choices.Text ?? "").Split('\n').Select(v => v.Trim()).Where(v => v.Length > 0).ToList();
                    if (values.Count == 0)
                    {
                        Say("Write the values it can be.");
                        return null;
                    }
                    typed = plain with { Choices = values };
                    break;
            }
            var text = (does.Text ?? "").Trim();
            var problem = text.Length == 0 ? "Write what the setting does, so that the AI knows when to use it." : SettingRules.Problem(typed);
            Say(problem ?? "");
            return problem is null ? a with { Title = setting.Key, Text = text, Setting = typed } : null;
        }

        Button? save = null;
        async void Save()
        {
            if (Typed() is not { } typed)
                return;
            save!.IsEnabled = false;
            Say($"Checking it with {source.Name}…");
            string? problem;
            try
            {
                problem = await Task.Run(() => source.Check(typed.Setting!));
            }
            catch (SettingsException e)
            {
                problem = e.Message;
            }
            save.IsEnabled = true;
            if (problem is null && Keep(skill, typed))
                Leave();
            else
                Say(problem ?? _problem);
        }
        void Leave()
        {
            _trying?.Cancel();
            _problem = "";
            Show();
        }
        save = Button("Save setting", _host.Look.Primary, Save);
        _body.Children.Clear();
        _body.Children.Add(Card(Text("YOUR SETTING", _host.Look.Heading),
            new TextBlock { Text = $"{setting.Key}, in {source.Name}" + (setting.Section.Length > 0 ? $" ({setting.Section})" : ""), FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
            Hint(fresh ? $"It is {now} now." : "To use another setting in its place, delete this one and add the other."),
            Hint("What it does, in plain words"), does, Hint("What it can be"), kind, number, some, wrong, Row(save, Button("Cancel", _host.Look.Plain, Leave))));
        _body.Children.Add(TryCard(skill, Typed));
        does.Focus();
    }

    /// <summary>One of the user's own settings, under the built-in ones of its emulator.</summary>
    private StackPanel MySetting(AiSkill skill, SkillAddition a, IReadOnlyList<SettingsSource> sources)
    {
        var state = skill.State(a);
        var source = sources.FirstOrDefault(s => s.Part == a.SettingOf);
        var line = Row(new TextBlock { Text = a.Setting!.Key, FontWeight = FontWeight.SemiBold, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap },
            Middle(Hint(state switch
            {
                SkillAdditionState.BuiltIn => "Yours, now built in",
                SkillAdditionState.PartGone => "Yours, not used: check this",
                SkillAdditionState.Off => "Yours, switched off",
                _ => "Yours",
            })));
        if (source is not null && state is SkillAdditionState.On or SkillAdditionState.Off)
        {
            line.Children.Add(Button("Edit…", _host.Look.Link, () => EditSetting(a, source!, null), "Edit " + a.Title));
            line.Children.Add(Button(a.Off ? "Switch on" : "Switch off", _host.Look.Link, () => Turn(skill, a), (a.Off ? "Switch on " : "Switch off ") + a.Title));
        }
        line.Children.Add(DeleteButton(a, a.Title));
        var all = new StackPanel { Spacing = 4, Children = { line, Text($"{a.Text} ({a.Setting.Values})") } };
        if (state == SkillAdditionState.BuiltIn)
            all.Children.Add(Hint("An update added this setting, so the built-in one is used. You can delete yours."));
        else if (_deleting == a.Id || state == SkillAdditionState.Off)
            all.Children.Add(Hint("Without it, fixes that changed this setting stop doing so, and the emulator gets its own value back when a game next starts."));
        return all;
    }
}
