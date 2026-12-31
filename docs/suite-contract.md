# The suite contract

How the Mania programs share files on one PC. Every program must keep to this. Change this page first, then the code,
and never in a way that breaks a program already installed: programs update at different times.

## The shared folder

`%LOCALAPPDATA%\Mania`, for the current Windows user. The environment variable `MANIA_SHARED` names another, for tests.

| File or folder | Holds | Written by | State |
|---|---|---|---|
| `themes.json` | The theme catalogue | Theme Mania only | In use |
| `suite.json` | The suite theme and the installed programs | Every program | In use |
| `ai.json` | AI engine, models, keys | Every program | Agreed next, not used yet |
| `ollama\` | One Ollama and its models | Every program | Agreed next, not used yet |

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
