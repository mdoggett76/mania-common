"""Makes a Mania-series wordmark from the shared lettering.

python make_logo.py "RETRO MANIA" out.png [--top FFD000] [--bottom E61020]

Capitals only, one line, transparent background. Each letter is filled with a smooth
gradient from the top colour to the bottom colour.
"""
import argparse, json, os
from PIL import Image
import numpy as np

FONT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
p = argparse.ArgumentParser()
p.add_argument('text'); p.add_argument('out')
p.add_argument('--top', default='FFD000'); p.add_argument('--bottom', default='E61020')
p.add_argument('--gap', type=int, default=30, help='space between letters')
p.add_argument('--space', type=int, default=110, help='width of a space between words')
a = p.parse_args()
rgb = lambda h: np.array([int(h[i:i + 2], 16) for i in (0, 2, 4)], float)
m = json.load(open(os.path.join(FONT, 'characters.json'), encoding='utf-8'))
by_char = {e['char']: e for e in m.values()}
pad = 24
glyphs = [None if ch == ' ' else (Image.open(os.path.join(FONT, by_char[ch]['file'])), by_char[ch]) for ch in a.text]
asc = max(e['height'] - 4 - e['belowBaseline'] for g in glyphs if g for e in [g[1]])
desc = max(e['belowBaseline'] + 4 for g in glyphs if g for e in [g[1]])
H = asc + desc + 2 * pad
W = 2 * pad + sum(a.space if g is None else g[1]['width'] + a.gap for g in glyphs)
alpha = np.zeros((H, W), np.uint8)
x = pad
for g in glyphs:
    if g is None:
        x += a.space - a.gap; continue
    img, e = g
    y = pad + asc - (e['height'] - 4 - e['belowBaseline'])
    al = np.asarray(img)[:, :, 3]
    alpha[y:y + al.shape[0], x:x + al.shape[1]] = np.maximum(alpha[y:y + al.shape[0], x:x + al.shape[1]], al)
    x += e['width'] + a.gap
ys = np.flatnonzero(alpha.any(axis=1)); xs = np.flatnonzero(alpha.any(axis=0))
top, bottom = ys[0], ys[-1]
t = np.clip((np.arange(H) - top) / (bottom - top), 0, 1)[:, None]
col = rgb(a.top) * (1 - t) + rgb(a.bottom) * t
rgba = np.dstack([np.broadcast_to(col[:, k:k + 1], (H, W)).astype(np.uint8) for k in range(3)] + [alpha])
img = Image.fromarray(rgba, 'RGBA').crop((xs[0] - pad, top - pad, xs[-1] + pad + 1, bottom + pad + 1))
img.save(a.out)
print(a.out, img.size)
