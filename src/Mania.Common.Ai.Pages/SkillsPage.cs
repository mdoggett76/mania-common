using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Mania.Common.Ai.Skills;
using Mania.Common.Suite;

namespace Mania.Common.Ai.Pages;

/// <summary>The style classes a program gives the page's parts, so that it looks like the program it is in.</summary>
public sealed record SkillsLook(string Heading, string Hint, string Card, string Primary, string Plain, string Link);

/// <summary>What the page needs from the program it is in.</summary>
/// <param name="Program">The program, by its id in the suite.</param>
/// <param name="Names">What the programs are called, by id.</param>
public sealed record SkillsHost(string Program, SharedFolder Folder, SkillsLook Look, IReadOnlyDictionary<string, string> Names)
{
    /// <summary>More that an addition to a skill can be limited to, such as the machines in the library.</summary>
    public Func<AiSkill, IReadOnlyList<SkillChoice>> Choices { get; init; } = _ => [];

    /// <summary>The programs whose settings a user can add to a skill; none for most skills.</summary>
    public Func<AiSkill, IReadOnlyList<SettingsSource>> Settings { get; init; } = _ => [];

    /// <summary>
    /// Asks the AI with the skill as given, and returns its answer in words. Nothing is changed by it. Problems are
    /// AiChatException, in words for the user. <see cref="AiSkill.WorkToTry"/> says which of its kinds of work to do.
    /// </summary>
    public required Func<AiSkill, string, CancellationToken, Task<string>> Try { get; init; }

    /// <summary>What to type to try a skill, such as "a calm forest theme", and what it will be tried on.</summary>
    public Func<AiSkill, string> TryHint { get; init; } = _ => "";
}

/// <summary>
/// The AI Skills page: what each skill is made of, and the user's own instructions, topics, actions and corrections. What
/// ships can be read but not changed. Everything is saved as it is done, in the file the programs share.
/// </summary>
public sealed partial class SkillsPage : UserControl
{
    private readonly SkillsHost _host;
    private readonly SkillAdditions _store;
    private readonly StackPanel _body = new() { Spacing = 16 };
    private readonly HashSet<string> _open = [];            // the shipped parts being read
    private string _skill;
    private string? _deleting;                             // the addition whose Delete was pressed once
    private string _problem = "";
    private CancellationTokenSource? _trying;

    public SkillsPage(SkillsHost host)
    {
        (_host, _store) = (host, new(host.Folder));
        _skill = SkillLibrary.For(host.Program)[0].Id;
        Content = _body;
        Show();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _trying?.Cancel();
        base.OnDetachedFromVisualTree(e);
    }

    private AiSkill Skill => SkillLibrary.Get(_host.Program, _skill, _host.Folder);

    // ------------------------------------------------------------------ the pieces it is drawn with
    private TextBlock Text(string words, string classes = "")
    {
        var block = new TextBlock { Text = words, TextWrapping = TextWrapping.Wrap };
        if (classes.Length > 0)
            block.Classes.Add(classes);
        return block;
    }

    private TextBlock Hint(string words) => Text(words, _host.Look.Hint);

    private static Button Button(string words, string classes, Action press, string? name = null)
    {
        var button = new Button { Content = words, VerticalAlignment = VerticalAlignment.Center };
        if (classes.Length > 0)
            button.Classes.Add(classes);
        if (name is not null)
            AutomationProperties.SetName(button, name);
        button.Click += (_, _) => press();
        return button;
    }

    private Border Card(params Control[] inside)
    {
        var stack = new StackPanel { Spacing = 10 };
        stack.Children.AddRange(inside);
        var card = new Border { Child = stack };
        card.Classes.Add(_host.Look.Card);
        return card;
    }

    private static WrapPanel Row(params Control[] inside)
    {
        var row = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = 10, LineSpacing = 6 };
        row.Children.AddRange(inside);
        return row;
    }

    private static StackPanel Under(Control control) => new() { Margin = new Thickness(18, 0, 0, 0), Children = { control } };

    private string NameOf(string program) => _host.Names.GetValueOrDefault(program, program);

    // ------------------------------------------------------------------ the skill and its parts
    private void Show()
    {
        var skills = SkillLibrary.For(_host.Program, _host.Folder);
        var skill = skills.First(s => s.Id == _skill);
        _body.Children.Clear();

        var top = new List<Control>
        {
            Text("AI SKILLS", _host.Look.Heading),
            Hint("A skill is what the AI is told for one kind of work. You can read every part of it, and add your own. The built-in parts can't be changed or deleted, so updates to them never clash with yours."),
        };
        if (skills.Count > 1)
        {
            var pick = new ComboBox { ItemsSource = skills.Select(s => s.Name).ToList(), SelectedIndex = skills.ToList().FindIndex(s => s.Id == _skill), MinWidth = 260 };
            AutomationProperties.SetName(pick, "Skill");
            pick.SelectionChanged += (_, _) =>
            {
                if (pick.SelectedIndex < 0 || skills[pick.SelectedIndex].Id == _skill)
                    return;
                (_skill, _deleting, _problem) = (skills[pick.SelectedIndex].Id, null, "");
                _open.Clear();
                Show();
            };
            top.Add(pick);
        }
        else
        {
            top.Add(new TextBlock { Text = skill.Name, FontWeight = FontWeight.SemiBold });
        }
        top.Add(Text(skill.About));
        top.Add(Hint("Used by " + string.Join(" and ", skill.Programs.Select(NameOf)) + "."
            + (skill.Additions.Count > 0 ? $" Your additions use {skill.Used():N0} of the {AiSkill.Room:N0} characters that can go with one question." : "")));
        if (_problem.Length > 0)
            top.Add(new TextBlock { Text = _problem, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold });
        _body.Children.Add(Card([.. top]));

        Section(skill, SkillPartKind.Instruction, "INSTRUCTIONS", "What the skill is for, and its general guidelines.", "Add an instruction…");
        Section(skill, SkillPartKind.Topic, "TOPICS", "What the AI can help with, and what it knows about it.", "Add a topic…");
        Section(skill, SkillPartKind.Action, "ACTIONS", "How the AI does it: the steps it takes and the rules it keeps to.", "Add an action…");
        var gone = skill.Additions.Where(a => skill.State(a) == SkillAdditionState.PartGone).ToList();
        if (gone.Count > 0)
            _body.Children.Add(Card([Text("CHECK THESE", _host.Look.Heading), Hint("An update took out the parts these belonged to, so they are not used."), .. gone.Select(a => Mine(skill, a))]));
    }

    private void Section(AiSkill skill, SkillPartKind kind, string heading, string about, string add)
    {
        var inside = new List<Control> { Text(heading, _host.Look.Heading), Hint(about) };
        foreach (var part in skill.Parts.Where(p => p.Kind == kind))
        {
            inside.Add(Shipped(part));
            inside.AddRange(skill.Additions.Where(a => a.Corrects == part.Id || a.SettingOf == part.Id).Select(a => Under(Mine(skill, a))));
        }
        inside.AddRange(skill.Additions.Where(a => a.Kind == kind && a.Corrects is null && a.Setting is null).Select(a => Mine(skill, a)));
        var buttons = Row(Button(add, _host.Look.Plain, () => Edit(new SkillAddition(skill.Id, kind, "", ""), isNew: true)));
        if (kind == SkillPartKind.Action && _host.Settings(skill) is { Count: > 0 } sources)
            buttons.Children.Add(Button("Add a setting…", _host.Look.Plain, () => AddSetting(skill, sources)));
        inside.Add(buttons);
        _body.Children.Add(Card([.. inside]));
    }

    private Control Shipped(SkillPart part)
    {
        var open = _open.Contains(part.Id);
        var line = Row(new TextBlock { Text = part.Title, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap }, Middle(Hint("Built in")),
            Button(open ? "Hide" : "Read", _host.Look.Link, () =>
            {
                if (!_open.Remove(part.Id))
                    _open.Add(part.Id);
                Show();
            }, (open ? "Hide " : "Read ") + part.Title));
        if (part.CanBeCorrected)
        {
            line.Children.Add(Button("Correct…", _host.Look.Link,
                () => Edit(new SkillAddition(_skill, part.Kind, "", "") { Corrects = part.Id, Seen = [part.Version] }, isNew: true), "Correct " + part.Title));
        }
        if (!open)
            return line;
        return new StackPanel { Spacing = 6, Children = { line, Under(Words(part)) } };
    }

    private static TextBlock Middle(TextBlock text)
    {
        text.VerticalAlignment = VerticalAlignment.Center;
        return text;
    }

    /// <summary>A shipped part as the AI is told it, for reading and copying.</summary>
    private static SelectableTextBlock Words(SkillPart part) => new()
    {
        Text = part.ForReading,
        TextWrapping = TextWrapping.Wrap,
        Opacity = 0.85,
    };

    /// <summary>One of the user's own.</summary>
    private Control Mine(AiSkill skill, SkillAddition a)
    {
        if (a.Setting is not null)
            return MySetting(skill, a, _host.Settings(skill));
        var state = skill.State(a);
        var title = a.Title.Length > 0 ? a.Title : a.Corrects is not null ? "Your correction" : "Yours";
        var notes = new List<string> { a.Corrects is not null ? "Your correction" : "Yours" };
        if (a.OnlyFor is not null)
            notes.Add("only for " + OnlyForName(skill, a));
        if (a.Program is { } one)
            notes.Add("only in " + NameOf(one));
        if (state != SkillAdditionState.On)
            notes.Add(state == SkillAdditionState.Off ? "switched off" : "not used: check this");
        var line = Row(new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap },
            Middle(Hint(string.Join(", ", a.Title.Length > 0 || a.Corrects is null ? notes : notes.Skip(1)))),
            Button("Edit…", _host.Look.Link, () => Edit(a, isNew: false), "Edit " + title));
        if (state is SkillAdditionState.On or SkillAdditionState.Off)
        {
            line.Children.Add(Button(a.Off ? "Switch on" : "Switch off", _host.Look.Link, () => Turn(skill, a), (a.Off ? "Switch on " : "Switch off ") + title));
        }
        line.Children.Add(DeleteButton(a, title));
        var all = new StackPanel { Spacing = 4, Children = { line, Text(a.Text) } };
        if (state == SkillAdditionState.PartChanged)
        {
            all.Children.Add(Hint("An update changed the part this corrects, so it is waiting for you. Read the new one. If you still need your correction, use it again; if not, delete it."));
            all.Children.Add(Row(Button("Use it again", _host.Look.Plain, () =>
            {
                Keep(skill, a with { Seen = [.. a.Seen, skill.Part(a.Corrects!).Version] });
                Show();
            }, "Use again " + title)));
        }
        return all;
    }

    /// <summary>Deletes an addition at the second press.</summary>
    private Button DeleteButton(SkillAddition a, string title) => Button(_deleting == a.Id ? "Delete for good" : "Delete", _host.Look.Link, () =>
    {
        if (_deleting != a.Id)
            _deleting = a.Id;
        else
            (_deleting, _problem) = (null, Saved(_store.Delete(a.Id)));
        Show();
    }, "Delete " + title);

    private string OnlyForName(AiSkill skill, SkillAddition a) =>
        skill.Choices.Concat(_host.Choices(skill)).FirstOrDefault(c => c.Id == a.OnlyFor)?.Name ?? a.OnlyForName ?? a.OnlyFor!;

    /// <summary>What an addition with no limit is used for.</summary>
    private static string Everything(IReadOnlyList<SkillChoice> choices)
    {
        var apart = choices.Where(c => c.Picture).Select(c => c.Name.ToLower(CultureInfo.CurrentCulture)).ToList();
        return choices.Any(c => c.Id.StartsWith(SkillChoice.Work, StringComparison.Ordinal))
            ? "Everything it does" + (apart.Count > 0 ? ", except " + string.Join(" and ", apart) : "") : "Every question";
    }

    private void Turn(AiSkill skill, SkillAddition a)
    {
        Keep(skill, a with { Off = !a.Off });
        _deleting = null;
        Show();
    }

    /// <summary>Saves an addition if there is room for it, and says what went wrong if not. True when it is saved.</summary>
    private bool Keep(AiSkill skill, SkillAddition a)
    {
        var after = With(skill, a);
        _problem = after.Used() > AiSkill.Room && after.Used() > skill.Used()
            ? $"There isn't room for that: your additions would use {after.Used():N0} characters, and {AiSkill.Room:N0} can go with one question. Shorten something, or switch one off."
            : Saved(_store.Save(a));
        return _problem.Length == 0;
    }

    private static AiSkill With(AiSkill skill, SkillAddition a) => skill with
    {
        Additions = skill.Additions.Any(b => b.Id == a.Id) ? [.. skill.Additions.Select(b => b.Id == a.Id ? a : b)] : [.. skill.Additions, a],
    };

    private static string Saved(bool saved) => saved ? "" : "That couldn't be saved. Another Mania program may be newer than this one, or the file is in use. Update this program, or try again.";

    // ------------------------------------------------------------------ adding and changing one
    private void Edit(SkillAddition a, bool isNew)
    {
        var skill = Skill;
        (_deleting, _problem) = (null, "");
        var part = skill.Parts.FirstOrDefault(p => p.Id == a.Corrects);
        var kind = a.Kind.ToString().ToLowerInvariant();
        var (title, text) = (new TextBox { Text = a.Title, MaxLength = SkillAddition.LongestTitle }, new TextBox
        {
            Text = a.Text,
            MaxLength = SkillAddition.LongestText,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 110,
            MaxHeight = 320,
            VerticalContentAlignment = VerticalAlignment.Top,
        });
        AutomationProperties.SetName(title, "Name");
        AutomationProperties.SetName(text, "What the AI is told");
        var inside = new List<Control>
        {
            Text(a.Corrects is not null ? "YOUR CORRECTION" : $"YOUR {kind.ToUpperInvariant()}", _host.Look.Heading),
        };
        if (part is not null)
        {
            inside.Add(Text($"The built-in part, “{part.Title}”, says:"));
            inside.Add(new ScrollViewer { MaxHeight = 200, Content = Words(part) });
            inside.Add(Hint("It stays as it is. Say below what the AI should do instead; where the two differ, it follows yours."));
        }
        inside.Add(Hint("Name, for you to know it by"));
        inside.Add(title);
        inside.Add(Hint("What to tell the AI, in plain words. " + (part is not null ? "" : a.Kind switch
        {
            SkillPartKind.Instruction => "For example: I like high contrast, so make it stronger than usual.",
            SkillPartKind.Topic => "Say what it can help with and what it should know about it.",
            _ => "Say how to do something, step by step.",
        })));
        inside.Add(text);

        var choices = part is null ? skill.Choices.Concat(_host.Choices(skill)).ToList() : [];
        if (a.OnlyFor is not null && choices.All(c => c.Id != a.OnlyFor) && part is null)
            choices.Add(new SkillChoice(a.OnlyFor, a.OnlyForName ?? a.OnlyFor));
        ComboBox? only = null;
        if (choices.Count > 0)
        {
            only = new ComboBox { ItemsSource = choices.Select(c => c.Name).Prepend(Everything(choices)).ToList(), SelectedIndex = choices.FindIndex(c => c.Id == a.OnlyFor) + 1, MinWidth = 260 };
            AutomationProperties.SetName(only, "Used for");
            inside.Add(Hint("Used for"));
            inside.Add(only);
        }
        CheckBox? here = null;
        if (skill.Programs.Count > 1)
        {
            here = new CheckBox { Content = $"Only in {NameOf(_host.Program)}, not in {string.Join(" or ", skill.Programs.Where(p => p != _host.Program).Select(NameOf))}", IsChecked = a.Program is not null };
            inside.Add(here);
        }

        SkillAddition Typed()
        {
            var choice = only is { SelectedIndex: > 0 } ? choices[only.SelectedIndex - 1] : null;
            return a with
            {
                Title = (title.Text ?? "").Trim(),
                Text = (text.Text ?? "").ReplaceLineEndings("\n").Trim(),
                OnlyFor = choice?.Id,
                OnlyForName = choice?.Name,
                Program = here?.IsChecked == true ? _host.Program : null,
                // Saving it while the part is on the screen is having seen the part.
                Seen = part is null || a.Seen.Contains(part.Version) ? a.Seen : [.. a.Seen, part.Version],
            };
        }

        var wrong = new TextBlock { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold, IsVisible = false };
        void Say(string words) => (wrong.Text, wrong.IsVisible) = (words, words.Length > 0);
        text.TextChanged += (_, _) => Say("");
        void Leave()
        {
            _trying?.Cancel();
            _problem = "";
            Show();
        }
        inside.Add(wrong);
        var buttons = new List<Control>
        {
            // Named in full: the window around the page may have a Save of its own.
            Button(a.Corrects is not null ? "Save correction" : "Save " + kind, _host.Look.Primary, () =>
            {
                var typed = Typed();
                if (typed.Text.Length == 0)
                    Say("Write what to tell the AI first.");
                else if (Keep(skill, typed))
                    Leave();
                else
                    Say(_problem);
            }),
            Button("Cancel", _host.Look.Plain, Leave),
        };
        if (part is null && a.Corrects is not null)
        {
            buttons.Insert(1, Button("Keep it as an addition of its own", _host.Look.Plain, () =>
            {
                if (Keep(skill, Typed() with { Corrects = null, Seen = [] }))
                    Leave();
                else
                    Say(_problem);
            }));
        }
        inside.Add(Row([.. buttons]));
        _body.Children.Clear();
        _body.Children.Add(Card([.. inside]));
        _body.Children.Add(TryCard(skill, Typed, Typed, only));
        (isNew && part is null ? title : text).Focus();
    }

    /// <summary>Asks the AI the same thing without the addition and with it, and shows both answers.</summary>
    /// <param name="typed">The addition as it is now, or null after saying what is missing.</param>
    /// <param name="trial">The addition as it is now, complete or not, when what it is tried on depends on it.</param>
    /// <param name="limit">Where the user picks what the addition is limited to.</param>
    private Border TryCard(AiSkill skill, Func<SkillAddition?> typed, Func<SkillAddition>? trial = null, ComboBox? limit = null)
    {
        string Hinted() => _host.TryHint(skill with { Trying = trial?.Invoke() });
        var ask = new TextBox { PlaceholderText = Hinted() };
        // What it is tried on can depend on what it is for.
        if (limit is not null)
            limit.SelectionChanged += (_, _) => ask.PlaceholderText = Hinted();
        AutomationProperties.SetName(ask, "What to ask");
        var note = Hint("");
        note.IsVisible = false;
        var answers = new StackPanel { Spacing = 10 };
        Button? go = null;
        async void Go()
        {
            if (_trying is not null)
            {
                _trying.Cancel();
                return;
            }
            void Say(string words) => (note.Text, note.IsVisible) = (words, true);
            answers.Children.Clear();
            var addition = typed();
            if (string.IsNullOrWhiteSpace(ask.Text) || addition is not { Text.Length: > 0 })
            {
                Say("Write what to tell the AI above, and something to ask it here.");
                return;
            }
            using var trying = _trying = new CancellationTokenSource();
            go!.Content = "Stop";
            try
            {
                // Limited to one machine or program, it still has to be tried somewhere: here, and now. Limited to one kind of
                // work, it is tried on that.
                var limited = addition.OnlyFor?.StartsWith(SkillChoice.Work, StringComparison.Ordinal) == true ? addition.OnlyFor : null;
                var with = With(skill, addition with { OnlyFor = limited, Program = null, Off = false }) with { Trying = addition };
                var without = skill with { Additions = [.. skill.Additions.Where(b => b.Id != addition.Id)], Trying = addition };
                foreach (var (name, one) in new[] { ("Without it", without), ("With it", with) })
                {
                    Say($"Asking the AI: {name.ToLowerInvariant()}…");
                    var answer = await _host.Try(one, ask.Text!.Trim(), trying.Token);
                    answers.Children.Add(new TextBlock { Text = name, FontWeight = FontWeight.SemiBold });
                    answers.Children.Add(new SelectableTextBlock { Text = answer, TextWrapping = TextWrapping.Wrap });
                }
                Say("Nothing was changed. The AI's answers vary a little each time.");
            }
            catch (OperationCanceledException)
            {
                Say("Stopped.");
            }
            catch (AiChatException e)
            {
                Say(e.Message);
            }
            finally
            {
                _trying = null;
                go.Content = "Try it";
            }
        }
        go = Button("Try it", _host.Look.Plain, Go);
        return Card(Text("TRY IT", _host.Look.Heading),
            Hint("Asks the AI the same thing twice, without your addition and with it, so you can see what it does. Nothing is changed. A paid service charges for both answers."),
            ask, Row(go), note, answers);
    }
}
