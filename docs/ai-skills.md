# AI skills

What the AI is told for each kind of work is a skill. All the skills are here, in `src/Mania.Common.Ai/Skills`, one JSON
file each, built into `Mania.Common.Ai`. A program gets only the skills assigned to it:

```csharp
var skill = SkillLibrary.Get("retro-mania", SkillLibrary.ThemeDesigner);
string system = skill.Prompt(values, now: ["adjusting", "main-window"]);
```

| Skill | Assigned to |
|---|---|
| `theme-designer` | Retro Mania, Theme Mania |
| `retro-support` | Retro Mania |
| `library-assistant` | Retro Mania |
| `game-companion` | Retro Mania |
| `game-details` | Retro Mania |

## A skill's file

```json
{
  "format": 1,
  "id": "retro-support",
  "name": "Retro Support",
  "about": "Finds out why a game looks, sounds or runs wrong, and proposes changes that put it right.",
  "programs": ["retro-mania"],
  "parts": [
    { "id": "mame-controllers", "kind": "topic", "title": "Controllers in MAME", "text": ["One line.", "The next."] }
  ]
}
```

- `programs`: the ids of the programs that may use the skill, as in `suite.json`.
- `parts`: in the order the AI reads them. `kind` is one of:
  - `instruction`: the skill's scope and general guidelines.
  - `topic`: what the agent can do, and what it knows about it.
  - `action`: how the agent does it.
- `id`: lower-case letters, digits and hyphens. An id never changes or gets a new meaning once released, because users'
  own additions will refer to it.
- `title`: what the user sees the part called.
- `text`: what the AI is told, a line at a time. An empty line first separates the part from the one before.

A skill may also have `choices`: what a user can limit an addition to, each with an `id` and a `name`, and `programs` when
only some of the skill's programs know it. The program says which are so when it asks (`now`).

A skill that does several kinds of work has a choice for each, with an id that starts with `work-`, such as `work-journey`. Its
parts name the work in `when`, so users can correct them and can limit an addition to one kind. `"picture": true` marks work that
describes a picture to be painted: only corrections and what is limited to it go with it, in plain sentences.

A part may also have:

- `programs`: only some of the skill's programs have it. Leave it out for a part they share.
- `when`: what must be so for it to be sent, such as `big-screen`. Every one listed must be so. The program says what is.
- `task`: the other piece of work it belongs to, such as `wallpaper`. Parts without it are the skill's main work.
- `settings`: the settings of another program that the action may change. They take the place of `{{settings}}`.

`{{name}}` in a text is filled in by the program. A line that is only a placeholder goes when its value is empty.

### Settings

```json
{ "key": "audio_latency", "meaning": "sound buffer in milliseconds", "range": [16, 512] }
{ "key": "audio_driver", "meaning": "how sound reaches Windows", "choices": ["wasapi", "xaudio", "dsound", "sdl2"] }
```

- Either `choices` or `range`, never free text. `"decimals": true` lets a range take fractions.
- `default`, `file` and `section`, where the program needs them.
- No paths, accounts, network settings or button assignments.

## What users add

Users can add instructions, topics, actions and corrections to a skill. They can't make skills, or change or delete what
ships. Their additions are in [`skills.json`](suite-contract.md#skillsjson) in the shared folder, never in a skill's file:

```csharp
var skill = SkillLibrary.Get("retro-mania", SkillLibrary.ThemeDesigner, SharedFolder.Default);
```

- Get the skill this way for every question, so that a change made in another program counts at once. Without the folder
  it is the skill as it ships.
- A correction goes straight after the part it is about, and the AI is told to follow it where the two differ. Other
  additions go last, and only with the skill's main work. A part the program sends apart from `Prompt` needs
  `Correction(id)` beside it.
- 4,000 characters of additions can go with one question (`AiSkill.Room`), so that Ollama's small memory has room for the
  rest. The page doesn't save more.
- A user can also add a setting of another program to an action that has settings. `AiSkill.Settings(part)` gives the shipped ones and
  the user's together; a program must get them this way each time, and not keep them. `SettingRules` says what a user's setting may
  be: on or off, a number within limits, or one of some plain words. Never anything to do with folders, files, accounts, networks,
  controls, saved games or commands. The program must make sure that the setting really exists (`SkillsHost.Settings`).
- When an update changes the text of a part, corrections to it wait until the user has looked at them. Changing a
  part's text for no reason therefore costs users a question.

`SkillsPage` in `src/Mania.Common.Ai.Pages` is the page for all of this, made of Avalonia controls. The program gives it
the names of its own styles, and the way to try a skill. `AiSkill.WorkToTry` says which kind of work shows what an addition does.

## What stays in the programs

The form an answer must take (its JSON schema), and the checks on every answer, are in each program's code. A skill
can't change them, so nothing said in a skill makes a program do what it otherwise wouldn't.
