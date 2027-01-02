# The suite contract

How the Mania programs share files on one PC. Every program must keep to this. Change this page first, then the code,
and never in a way that breaks a program already installed: programs update at different times.

## The shared folder

`%LOCALAPPDATA%\Mania`, for the current Windows user. The environment variable `MANIA_SHARED` names another, for tests.

| File or folder | Holds | Written by | State |
|---|---|---|---|
| `themes.json` | The theme catalogue | Theme Mania only | In use |
| `suite.json` | The suite theme and the installed programs | Every program | In use |
| `ai.json` | AI engine, models, keys, where Ollama is | Every program with AI | In use |
| `skills.json` | What users added to the AI skills | Every program with AI | In use |
| `updates.json` | When each program looks for its updates | Every program | In use |
| `ollama\` | One Ollama and its models, unless `ai.json` names another folder | Every program with AI | In use |

A program running as a Windows service has a different user, so it sees a different folder. Services must not use it.
System Mania's background service is one of these.

## Rules for every file

- UTF-8 JSON, an object at the top, with a whole number `format`. All are format 1.
- Adding a value does not change `format`. Readers ignore what they don't know, and writers keep it.
- `format` goes up only when an older program would misread the file. A program that finds a higher `format` than it
  knows neither uses nor changes the file.
- A missing or damaged file is never an error the user sees. The program carries on with its own defaults, and leaves a
  damaged file as it is.
- Write a new file beside the old one, then swap it in, so that nobody reads half a file.
- To change a file that several programs write, first create `<file>.lock` in a way that fails if it exists. Read the
  file, change it, swap it in and delete the lock. Wait up to 5 seconds for someone else's lock. A lock over 30 seconds
  old was abandoned and may be deleted.

## themes.json

Made by Theme Mania's `engine/catalogue.py` from each theme's `theme.py`, which stays the only place colours are set. It
is written when Theme Mania starts, when a theme is created or deleted, and when a theme
is applied to Retro Mania or System Mania.

```json
{
  "format": 1,
  "themes": [
    {
      "id": "reactor",
      "name": "Reactor",
      "about": "Green to red on near-black",
      "author": "Mark Doggett",
      "userMade": false,
      "colours": { "surface0": "#0B0D10", "accent": "#00E676" }
    }
  ]
}
```

- `id`: lower-case letters, digits and hyphens, 64 at most. It never changes once released. Themes made with the theme
  creator start with `my-`. A program that lists its own themes beside these stores `tm-<id>`.
- `userMade`: made on this PC with the theme creator.
- Colours are `#RRGGBB`.

| Role | Used for | In `theme.py` |
|---|---|---|
| `surface0` * | Behind everything | `BG_0` |
| `surface1` * | The window | `BG_1` |
| `surface2` * | Panels and bars | `BG_2` |
| `surface3` * | Raised controls | `BG_3` |
| `surface4` | A control under the pointer | `BG_4` |
| `line` * | Borders | `LINE` |
| `accent` * | Main accent, start of the gradient | `GREEN` |
| `accentHigh`, `accentLow` | Accent under the pointer, and pressed | `GREEN_HI`, `GREEN_LO` |
| `gradientEnd` | End of the gradient; often too deep for words | `GRAD_END`, or `RED` |
| `alert` | The second highlight; not always red | `RED_HI` |
| `bad` | "Something is wrong"; always reads as bad news | `STATUS_BAD`, or `RED_HI` |
| `warning` | Warnings | `WARN` |
| `text` * , `textSecondary` | Words | `TEXT`, `TEXT_2` |
| `textControls` | Words on buttons, menus and tabs | `UI_TEXT` |
| `onAccent` | Words on the accent | `TEXT_ON_GREEN` |
| `selection` | Behind selected items, under white words | `SKIN_SELECTION` |
| `scrollThumb` | Scrollbars | `SCROLL_THUMB` |

A theme without all the starred roles is left out. Any other missing role takes the nearest one.

`Mania.Common` carries a copy of the shipped themes, for a PC without Theme Mania. The shared file wins for any theme it
has, and the built-in copy adds the ones it lacks. After changing a theme, refresh the copy from Theme Mania's `Themes`
folder:

```
python -I engine/catalogue.py --shipped --out <mania-common>/src/Mania.Common/Themes/themes.json
```

## suite.json

```json
{
  "format": 1,
  "theme": "reactor",
  "programs": {
    "retro-mania": {
      "name": "Retro Mania",
      "version": "3.6.0",
      "exe": "D:\\Retro Mania\\current\\RetroMania.exe",
      "lastStarted": "2026-12-31T12:00:00Z"
    }
  }
}
```

- `theme`: the id of the theme last applied by Theme Mania, or missing.
- Program ids: `theme-mania`, `retro-mania`, `system-mania`. Each program writes its own entry when its window starts.
  Uninstalling does not remove the entry, so check that `exe` still exists.
- Each program keeps its own theme setting, which wins. The value `suite` in that setting means "follow the suite theme".
  If there is no suite theme, or the program can't find it, it uses its default look.
- When Theme Mania applies a theme to any Mania program it sets `theme`. It also sets that program's own setting, unless
  that is `suite`.

## ai.json

```json
{
  "format": 1,
  "engine": "claude",
  "engines": { "theme-mania": "openai" },
  "services": {
    "claude": { "key": "dpapi:...", "model": "claude-opus-5-6" },
    "openai": { "key": "dpapi:...", "model": "...", "imageModel": "..." },
    "custom": { "address": "http://localhost:1234/v1", "model": "..." }
  },
  "imageQuality": "high",
  "ollama": { "folder": "D:\\Retro Mania Library\\ollama" },
  "imported": { "retro-mania": "2026-12-31T12:00:00Z" }
}
```

- `engine`: `ollama`, `claude`, `openai`, `gemini`, `openrouter` or `custom`. Missing until someone chooses, which means
  `ollama`.
- `engines`: a program that keeps an engine of its own, because it was using a different one when its settings were
  brought in. Choosing another engine in that program sets `engine` for the suite and removes its entry here. Saving
  settings without changing the engine changes neither.
- A missing `model` or `imageModel` means the usual one, which each program knows. `address` is for `custom`, and for an
  Ollama that is not on this PC.
- `key` is `dpapi:` and base64: Windows DPAPI for the current user, with the entropy `Mania secrets v1` in UTF-8. A key is
  never written any other way, and never logged. One that can't be read counts as missing.
- `imageQuality`: OpenAI's picture quality, where the user changed it.
- What one program alone uses stays in its own settings: Retro Mania's engines for game info and media, its limits, and
  every program's count of its AI use.

### Bringing in a program's own settings

Each program had AI settings of its own before this file. The first time it finds no entry for itself in `imported`, it
fills in whatever is missing from its own settings, replacing nothing, and adds the entry, all in one change. From then on
it uses this file. It leaves its own settings where they are, so an older version still works, but forgets its own copy of
a key when the user changes or clears that key.

When `ai.json` can't be read, is newer, or can't be written, the program goes on using its own settings.

### Ollama

- `ollama.folder` holds `ollama.exe`, and the models in `models`. If it is missing or has no `ollama.exe`, look in the
  shared folder's `ollama\`.
- Retro Mania used to keep Ollama in its library folder. If that is on the same drive as the shared folder, Retro Mania
  moves it to `ollama\` by renaming it. If it is on another drive, or is running, it stays where it is and is recorded.
  Models are never copied or downloaded again.
- To use it: if anything answers on `http://localhost:11434`, use that, whoever started it. If not, start `ollama.exe serve`
  from the folder, with `OLLAMA_MODELS` set to its `models` folder.
- It runs for as long as any program that needs it is open, whichever started it. A program needs it while one of its
  engines is `ollama` on this PC: it starts it when it opens, and looks every few seconds that it still answers
  (`OllamaKeeper` in `Mania.Common.Ai`). A program added later does the same and is then counted like the others.
- The last program to close stops it. For that, each holds open the Windows job object
  `Local\Mania.Ollama.<first 16 hex digits of the SHA-256 of the folder's full path, in capitals, in UTF-8, with no \ at the end>`,
  which has the limit "kill on job close" and lets every program of this user in, as administrator or not. Whoever
  starts Ollama puts it in that job. The handle is never inherited. Windows then stops Ollama when the last handle is
  closed, also after a crash. Nobody stops it in any other way, except to replace its files.
- A version from before this rule (Theme Mania 3.3.0, Retro Mania 3.9.0 and older) still stops the Ollama it started as it closes. The
  others then start it again.
- An Ollama the user installed is used while it answers, and never stopped.

## skills.json

What users added to the [AI skills](ai-skills.md). The skills themselves ship with each program and are never written here,
so an update can't touch what a user added, and a user can't change what ships.

```json
{
  "format": 1,
  "additions": [
    { "id": "5f0c2b7a91de", "skill": "theme-designer", "kind": "instruction", "title": "High contrast",
      "text": "I like high contrast, so make it stronger than usual." },
    { "id": "0a41c9e27b33", "skill": "retro-support", "kind": "topic", "title": "Our TV", "text": "...",
      "corrects": "dolphin", "seen": ["3f9a01c2b4d5"] },
    { "id": "77d1be0c42fa", "skill": "retro-support", "kind": "action", "title": "audio_max_timing_skew",
      "text": "how far the speed may drift to keep picture and sound together", "settingOf": "retroarch-settings",
      "setting": { "key": "audio_max_timing_skew", "range": [0, 0.5], "decimals": true } }
  ]
}
```

- `skill`, `kind`: the skill, and `instruction`, `topic` or `action`. An addition with a kind that isn't known is left alone.
- `program`: the one program it is for. Missing for every program that has the skill.
- `onlyFor`, `onlyForName`: what must be so for it to be used, such as `emulator-mame`, and that in words. Missing for always.
- `corrects`: the id of the shipped part it puts right. `seen` holds the versions of that part the user has seen beside it.
  If the part in a program is another version, the correction is not used there until the user says it is still needed.
- `setting`, `settingOf`: a setting of another program that the AI may change, and the id of the shipped action it joins, such as
  `dolphin-settings`. `text` then says what the setting does. `setting` is written as in a skill's file, with `key`, `file`,
  `section`, and `choices` or `range`. One that breaks the rules in [ai-skills.md](ai-skills.md#what-users-add) is left alone and not used,
  however it got into the file. If the same setting ships later, the shipped one is used.
- `off`: `true` when the user switched it off.

## updates.json

```json
{
  "format": 1,
  "programs": {
    "retro-mania": { "onStartup": true, "schedule": "weekly", "lastChecked": "2027-01-01T12:00:00Z" }
  }
}
```

- Each program has an entry of its own, under its id in `suite.json`, and changes no other.
- `onStartup`: look each time the program starts. Missing means yes.
- `schedule`: `never`, `daily`, `weekly` or `monthly`, counted from `lastChecked`. Missing, or a word the program doesn't
  know, means `never`. It goes together with `onStartup`. A look that fell due while the program was closed is made as it
  starts, even when `onStartup` is off.
- `lastChecked`: the last look that got an answer, in UTC. One that failed is not recorded, so it is tried again.
- It is a file of its own, and not in each program's settings, because a program looks for an update before it opens
  anything that might be damaged.
