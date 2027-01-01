"""Makes a Mania-series app icon from the shared lettering.

python make_icon.py RM out_folder name [--top FFD000] [--bottom E61020]

Writes name.png (1024 px master), name-256.png and name.ico (16 to 256 px).
The icon is a square with rounded corners (radius 24% of its width), filled with a
gradient from the top colour at the top left to the bottom colour at the bottom right.
The letters stand side by side on one line in the middle, white with a black border,
not touching each other.
"""
import argparse, json, os
from PIL import Image, ImageFilter, ImageDraw
import numpy as np

FONT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
p = argparse.ArgumentParser()
p.add_argument('letters'); p.add_argument('folder'); p.add_argument('name')
p.add_argument('--top', default='FFD000'); p.add_argument('--bottom', default='E61020')
a = p.parse_args()
rgb = lambda h: np.array([int(h[i:i + 2], 16) for i in (0, 2, 4)], float)
m = json.load(open(os.path.join(FONT, 'characters.json'), encoding='utf-8'))
by_char = {e['char']: e for e in m.values()}
S = 1024
yy, xx = np.mgrid[0:S, 0:S]
t = ((xx + yy) / (2 * (S - 1)))[:, :, None]
fill = (rgb(a.top) * (1 - t) + rgb(a.bottom) * t).astype(np.uint8)
icon = Image.fromarray(np.dstack([fill, np.full((S, S), 255, np.uint8)]), 'RGBA')

def glyph(ch, height):
    al = Image.open(os.path.join(FONT, by_char[ch]['file'])).getchannel('A')
    al = al.crop(al.getbbox())
    return al.resize((round(al.width * height / al.height), height), Image.LANCZOS)

# Two letters are 390 tall with 104 between them; more letters are made smaller to fit the same width.
h, gap, room = 390, 104, 832
while True:
    gs = [glyph(ch, h) for ch in a.letters]
    width = sum(g.width for g in gs) + gap * (len(gs) - 1)
    if width <= room:
        break
    h = int(h * 0.95); gap = max(60, int(gap * 0.95))
ink = Image.new('L', (S, S), 0)
x, y = (S - width) // 2, (S - h) // 2
for g in gs:
    ink.paste(g, (x, y)); x += g.width + gap
# Black border: the letters grown outwards by 23 px, drawn under the white.
border = ink.filter(ImageFilter.MaxFilter(47)).filter(ImageFilter.GaussianBlur(1.5))
icon.paste((0, 0, 0, 255), (0, 0), border)
icon.paste((255, 255, 255, 255), (0, 0), ink)
big = Image.new('L', (S * 4, S * 4), 0)
ImageDraw.Draw(big).rounded_rectangle((0, 0, S * 4 - 1, S * 4 - 1), radius=int(S * 4 * 0.24), fill=255)
icon.putalpha(big.resize((S, S), Image.LANCZOS))
os.makedirs(a.folder, exist_ok=True)
base = os.path.join(a.folder, a.name)
icon.save(base + '.png')
icon.resize((256, 256), Image.LANCZOS).save(base + '-256.png')
icon.save(base + '.ico', sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
print(base + '.png', base + '-256.png', base + '.ico')
