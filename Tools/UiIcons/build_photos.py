#!/usr/bin/env python3
# build_photos.py: Assets/Resources/Ui/UiPhotos.png (2048 x 1024 RGBA), the game renders shown on the menu tiles (Adi, Dec 14:
# the canvas v2 page designs). Every cell is a parallelogram with the panels' 8 degree lean baked into its alpha (anti-aliased),
# and the fade into the tile baked in too, so a tile draws its photo with ONE DrawTextureWithTexCoords at a fixed aspect
# (MenuUI.Photo: cells and aspects must match PhotoCells there). Sources: Tools/UiIcons/photos/*.jpg (renders of the game's
# own WebGL build: made-up teams and sponsors only; the mode cards: Ultra, evening, Tools/Shots/shoot.py, Dec 14).
#   cells 0-3  mode cards (quick, weekend, championship, practice): 493 x 380, the photo fades out at the bottom
#   cell 4     championship next-round hero: 760 x 390, fades out at the bottom
#   cell 5     weekly challenge banner: 1000 x 260, right edge leaning, fades out to the left
#   cell 6     settings camera tile: 600 x 244, right edge leaning, fades out to the left
import math, os
from PIL import Image, ImageDraw, ImageFilter
HERE = os.path.dirname(os.path.abspath(__file__))
SRC = os.path.join(HERE, 'photos')
OUT = os.path.join(HERE, '..', '..', 'Assets', 'Resources', 'Ui', 'UiPhotos.png')
K = math.tan(math.radians(8.0))
SS = 4
# (x, y, w, h, source, focus x, focus y, crop (l, t, r, b) in source fractions, fade)
CELLS = [
    (0,    0,   493, 380, 'mode-weekend.jpg',  0.38, 0.50, (0, 0.11, 0.92, 0.96), 'down'),
    (494,  0,   493, 380, 'mode-champ.jpg',    0.46, 0.50, (0.1, 0.1, 1, 0.97), 'down'),
    (988,  0,   493, 380, 'x-trophy.jpg',      0.52, 0.50, (0, 0, 1, 1), 'down'),
    (1482, 0,   493, 380, 'x-cockpit.jpg',     0.50, 0.40, (0, 0, 1, 0.92), 'down'),
    (0,    384, 760, 390, 'x-start.jpg',   0.50, 0.45, (0, 0, 1, 1), 'down'),
    (764,  384, 1000, 260, 'x-trophy.jpg', 0.50, 0.30, (0, 0, 0.995, 1), 'left'),
    (0,    778, 600, 244, 'x-cockpit.jpg', 0.50, 0.60, (0, 0, 1, 1), 'left'),
]

def cover(im, w, h, fx, fy):
    s = max(w / im.width, h / im.height) * 1.04
    im = im.resize((max(w, round(im.width * s)), max(h, round(im.height * s))), Image.LANCZOS)
    x = round((im.width - w) * fx); y = round((im.height - h) * fy)
    return im.crop((x, y, x + w, y + h))

def smooth(t):
    t = min(1.0, max(0.0, t)); return t * t * (3 - 2 * t)

def mask(w, h, fade):
    m = Image.new('L', (w * SS, h * SS), 0)
    s = h * K * SS
    if fade == 'down':   # the whole parallelogram (both edges lean)
        poly = [(s, 0), (w * SS, 0), (w * SS - s, h * SS), (0, h * SS)]
    else:                # left edge straight (it is faded out anyway), right edge leans
        poly = [(0, 0), (w * SS, 0), (w * SS - s, h * SS), (0, h * SS)]
    ImageDraw.Draw(m).polygon(poly, fill=255)
    m = m.resize((w, h), Image.LANCZOS)
    px = m.load()
    for y in range(h):
        for x in range(w):
            if fade == 'down': f = 1.0 - smooth((y / (h - 1) - 0.42) / 0.58)
            else: f = smooth((x / (w - 1)) / 0.5)
            px[x, y] = round(px[x, y] * f)
    return m

def main():
    atlas = Image.new('RGBA', (2048, 1024), (0, 0, 0, 0))
    for (x, y, w, h, src, fx, fy, cr, fade) in CELLS:
        im = Image.open(os.path.join(SRC, src)).convert('RGB')
        im = im.crop((round(cr[0] * im.width), round(cr[1] * im.height), round(cr[2] * im.width), round(cr[3] * im.height)))
        ph = cover(im, w, h, fx, fy)
        ph = ph.filter(ImageFilter.UnsharpMask(radius=1.2, percent=40, threshold=2))
        cell = ph.convert('RGBA'); cell.putalpha(mask(w, h, fade))
        # bleed the colour under transparent pixels (no dark fringes when filtered)
        bg = ph.convert('RGBA'); bg.putalpha(0)
        out = Image.alpha_composite(bg, cell)
        atlas.paste(out, (x, y))
    atlas.save(OUT, optimize=True)
    print('wrote', OUT, os.path.getsize(OUT))

if __name__ == '__main__':
    main()
