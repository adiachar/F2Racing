#!/usr/bin/env python3
# build_career.py: Assets/Resources/Ui/CareerCh1.jpg (2048 x 1024 RGB), the pictures on the career's event plates
# (Adi, Dec 26: "the images on the boxes for each events", as in the approved career preview). Sources: Tools/UiIcons/career/*.jpg,
# renders of the game's own WebGL build at Parkside (made-up teams and sponsors only). The darkening under the plate's text is
# baked in, so a plate draws its picture with ONE DrawTextureWithTexCoords in place of its fill (UI/CareerScreens.cs: Cell).
#   cells 0-3  launch, corner, clean laps, sprint: 512 x 300 each, two to a row
#   cell 4     the rival race: 1024 x 296 at y = 600
#   cell 5     the circuit from the air (the chapter's box): 1024 x 352 at x = 1024
# and Ui/CareerCh1Air.jpg (2048 x 1024): the same aerial view for the way in, the whole screen. Its 2048 x 722 picture is
# stored stretched to the power-of-two height (CareerScreens.AirAspect is its real shape). Source: career/air1.jpg, the
# game's own circuit intro at Parkside (Tools/Shots/shoot.py --track Parkside --tod morning --param intro=5 --w 2048 --h 1024,
# cropped above its caption).
import os
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__))
SRC = os.path.join(HERE, 'career')
OUT = os.path.join(HERE, '..', '..', 'Assets', 'Resources', 'Ui', 'CareerCh1.jpg')
OUT_AIR = os.path.join(HERE, '..', '..', 'Assets', 'Resources', 'Ui', 'CareerCh1Air.jpg')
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
    sheet = Image.new('RGB', (2048, 1024), DARK)
    for x, y, w, h, name, fx, fy in CELLS:
        im = cover(Image.open(os.path.join(SRC, name)).convert('RGB'), w, h, fx, fy)
        im = Image.composite(Image.new('RGB', (w, h), DARK), im, shade(w, h))
        sheet.paste(im, (x, y))
    air = Image.open(os.path.join(SRC, 'air1.jpg')).convert('RGB')
    sheet.paste(cover(air, 1024, 352, 0.5, 0.5), (1024, 0))
    sheet.save(OUT, quality=88)
    air.resize((2048, 1024), Image.LANCZOS).save(OUT_AIR, quality=88)
    print('wrote', os.path.normpath(OUT), os.path.getsize(OUT) // 1024, 'KB')

if __name__ == '__main__':
    main()
