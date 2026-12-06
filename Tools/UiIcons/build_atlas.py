#!/usr/bin/env python3
"""Builds Assets/Resources/Ui/UiIcons.png (8x8 grid of 128 px white-on-transparent icons, order = icons.txt = UiIcons.Names
in UiKit) and UiThumbs.png (4x4 grid of 256x128 thumbnails). Icons: Phosphor (MIT, p:), Lucide (ISC, l:) from npm
@phosphor-icons/core and lucide-static; two custom ones drawn here. Needs: pip install cairosvg pillow."""
import cairosvg, io, re, math, sys, os
from PIL import Image, ImageDraw
SRC = os.environ.get("ICON_SRC", "/home/claude/icons_dl")
PB = f"{SRC}/x_phosphor-icons-core-2.1.1/package/assets/bold/"
LU = f"{SRC}/x_lucide-static-1.88.0/package/icons/"
C = 128
def svg(spec, sz):
    src, n = spec.split(":")
    if src == "p": t = re.sub(r'fill="[^"]*"', '', open(PB + n + "-bold.svg").read()).replace("<svg ", '<svg fill="#FFFFFF" ', 1)
    else: t = open(LU + n + ".svg").read().replace("currentColor", "#FFFFFF").replace('stroke-width="2"', 'stroke-width="2.4"')
    return Image.open(io.BytesIO(cairosvg.svg2png(bytestring=t.encode(), output_width=sz, output_height=sz))).convert("RGBA")
def disc():
    S = C * 4; im = Image.new("RGBA", (S, S), (0, 0, 0, 0)); d = ImageDraw.Draw(im); c = S / 2; w = int(S * .075); col = (255, 255, 255, 255)
    d.ellipse([S*.1, S*.1, S*.9, S*.9], outline=col, width=w); d.ellipse([c-S*.1, c-S*.1, c+S*.1, c+S*.1], outline=col, width=w)
    for i in range(6):
        a = math.radians(i * 60 + 30); x = c + S*.27*math.cos(a); y = c + S*.27*math.sin(a); r = S*.045; d.ellipse([x-r, y-r, x+r, y+r], fill=col)
    d.arc([0, 0, S, S], -35, 35, fill=col, width=int(S*.1))
    return im.resize((C, C), Image.LANCZOS)
def tilt():  # landscape phone with side-tilt arrows (Adi's pick A)
    big = Image.new("RGBA", (C, C), (0, 0, 0, 0))
    ph = svg("p:device-mobile", int(C * .8)).rotate(90, resample=Image.BICUBIC)
    big.alpha_composite(ph, (C // 2 - ph.width // 2, C // 2 - ph.height // 2))
    for spec, dx in (("p:arrow-arc-left", -.36), ("p:arrow-arc-right", .36)):
        a = svg(spec, int(C * .42)); big.alpha_composite(a, (int(C / 2 - a.width / 2 + dx * C), int(C / 2 - a.height / 2 - .22 * C)))
    return big
names = []; atlas = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
for i, line in enumerate(l.split() for l in open(os.path.join(os.path.dirname(__file__), "icons.txt")) if l.strip()):
    n, spec = line; names.append(n)
    if spec == "custom:disc": ic = disc()
    elif spec == "custom:tilt": ic = tilt()
    else:
        ic = svg(spec, int(C * .8)); pad = Image.new("RGBA", (C, C), (0, 0, 0, 0)); pad.alpha_composite(ic, ((C - ic.width) // 2, (C - ic.height) // 2)); ic = pad
    atlas.alpha_composite(ic, ((i % 8) * C, (i // 8) * C))
os.makedirs("../../Assets/Resources/Ui", exist_ok=True)
atlas.save("../../Assets/Resources/Ui/UiIcons.png", optimize=True)
print(len(names), "icons:", ",".join(names))
# thumbnails (real shots; see README): gfx 0-3 = Low..Ultra chase, res 4-7 = Auto(65%), 100, 85, 70
th = Image.new("RGB", (1024, 512), (0, 0, 0))
def cell(i, im): th.paste(im.resize((256, 128), Image.LANCZOS), ((i % 4) * 256, (i // 4) * 128))
for i, q in enumerate(["Low", "Medium", "High", "Ultra"]):
    cell(i, Image.open(f"/tmp/g_{q}/shot_00_s1450_chase.png").convert("RGB").crop((320, 120, 1600, 760)))
src = Image.open("/tmp/s1/shot_00_s850_chase.png").convert("RGB")
for i, v in enumerate([65, 100, 85, 70]):
    w, h = src.size; low = src.resize((int(w*v/100), int(h*v/100)), Image.BILINEAR).resize((w, h), Image.BILINEAR)
    cell(4 + i, low.crop((680, 330, 1240, 610)))
th.save("../../Assets/Resources/Ui/UiThumbs.png", optimize=True)
