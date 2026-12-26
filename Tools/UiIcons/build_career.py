#!/usr/bin/env python3
# build_career.py: Assets/Resources/Ui/CareerCh1.jpg (1024 x 1024 RGB), the pictures on the career's event plates
# (Adi, Dec 26: "the images on the boxes for each events", as in the approved career preview). Sources: Tools/UiIcons/career/*.jpg,
# renders of the game's own WebGL build at Parkside (made-up teams and sponsors only). The darkening under the plate's text is
# baked in, so a plate draws its picture with ONE DrawTextureWithTexCoords in place of its fill (UI/CareerScreens.cs: Cell).
#   cells 0-3  launch, corner, clean laps, sprint: 512 x 300 each, two to a row
#   cell 4     the rival race: 1024 x 296 at y = 600
import os
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__))
SRC = os.path.join(HERE, 'career')
OUT = os.path.join(HERE, '..', '..', 'Assets', 'Resources', 'Ui', 'CareerCh1.jpg')
# (x, y, w, h, source, focus x, focus y)
CELLS = [
    (0,   0,   512, 300, 'launch.jpg', 0.50, 0.70),
    (512, 0,   512, 300, 'corner.jpg', 0.45, 0.35),
    (0,   300, 512, 300, 'clean.jpg',  0.50, 0.80),
    (512, 300, 512, 300, 'race.jpg',   0.50, 0.55),
    (0,   600, 1024, 296, 'rival.jpg', 0.50, 0.62),
]
DARK = (17, 18, 20)

def cover(im, w, h, fx, fy):
    s = max(w / im.width, h / im.height)
    im = im.resize((max(w, round(im.width * s)), max(h, round(im.height * s))), Image.LANCZOS)
    x = round((im.width - w) * fx); y = round((im.height - h) * fy)
    return im.crop((x, y, x + w, y + h))

def shade(w, h):
    # 0 at the top, rising under the text in the lower half; a light veil over all so white text reads on a bright sky
    m = Image.new('L', (1, h))
    for y in range(h):
        t = max(0.0, (y / (h - 1) - 0.38) / 0.62); t = t * t * (3 - 2 * t)
        m.putpixel((0, y), round(255 * (0.10 + 0.78 * t)))
    return m.resize((w, h))

def main():
    sheet = Image.new('RGB', (1024, 1024), DARK)
    for x, y, w, h, name, fx, fy in CELLS:
        im = cover(Image.open(os.path.join(SRC, name)).convert('RGB'), w, h, fx, fy)
        im = Image.composite(Image.new('RGB', (w, h), DARK), im, shade(w, h))
        sheet.paste(im, (x, y))
    sheet.save(OUT, quality=88)
    print('wrote', os.path.normpath(OUT), os.path.getsize(OUT) // 1024, 'KB')

if __name__ == '__main__':
    main()
