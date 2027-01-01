# Mania series: logo and icon style

Mark is making several programs in a "Mania" series (Retro Mania is the first) and wants
their logos and icons to match. This folder is the shared store. Agreed with Mark on
2026-12-27 while making the Retro Mania artwork.

## The lettering

- One PNG per character, white on a transparent background, cropped to the character
  with a 4-pixel margin, so it can be tinted any colour.
- File names: `upper_A.png` to `upper_Z.png`, `lower_a.png` to `lower_z.png`,
  `digit_0.png` to `digit_9.png`, and punctuation by name (`exclamation.png`, `at.png`,
  `hash.png`, `paren_left.png`, `quote_double.png`, `underscore.png`, and so on).
- `characters.json` lists every file with its character, its size, and how far it hangs
  below the line of text (`belowBaseline`), which is needed to line characters up.
- Capitals are about 205 pixels tall. The four source sheets were not drawn to exactly
  the same scale, and the characters were left at their drawn size.

## The logo (wordmark)

- The program's name in capitals, on one line, transparent background.
- Every letter is filled with a smooth gradient running from the top of the letters to
  the bottom.
- Letter spacing 30 pixels and word spacing 110 pixels at the lettering's own size.

## The icon

- A square with rounded corners: the corner radius is 24% of the icon's width, between
  a square and a circle. Outside the corners is transparent.
- Filled with the same two colours as the logo, running diagonally from the top left to
  the bottom right.
- The program's initials side by side on one line, centred, white with a black border
  (23 pixels on the 1024-pixel master). The letters and their borders do not touch.
- Delivered as a 1024-pixel master PNG, a 256-pixel PNG and an `.ico` holding 16, 24,
  32, 48, 64, 128 and 256 pixel versions.

## Colours

Mark chooses the colours for each program. The shape, layout and lettering stay the same.

| Program | Top / top left | Bottom / bottom right |
|---|---|---|
| Retro Mania | deep bright yellow `#FFD000` | deep bright red `#E61020` |
| System Mania | light blue `#6EC8FF` | navy blue `#0B1F5C` |
| Theme Mania | bright green `#22C12E` | deep bright red `#E61020` |

Add a row here when a new program's colours are agreed.

## Making the artwork

The two scripts in `tools` reproduce the Retro Mania files exactly and take the name,
initials and colours as arguments. They need Python with Pillow and NumPy.

```
python "D:\Projects\Common\Mania Font\tools\make_logo.py" "RETRO MANIA" logo.png --top FFD000 --bottom E61020
python "D:\Projects\Common\Mania Font\tools\make_icon.py" RM out_folder app-icon --top FFD000 --bottom E61020
```

## History of what Mark asked for

- Logo: gradient fill, yellow at the top to red at the bottom.
- Icon, first version: R top left and M bottom right. Mark then asked for the letters not
  to touch, then for them to be centred on one line, then for rounded corners rather than
  a square, but not a full circle. The description above is the final form.
