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

## What stays in the programs

The form an answer must take (its JSON schema), and the checks on every answer, are in each program's code. A skill
can't change them, so nothing said in a skill makes a program do what it otherwise wouldn't.
