#!/usr/bin/env python3
"""Builds Assets/Resources/Ui/UiIcons2.png: 512x512, 4x4 cells of 128 px white-on-transparent icons, glyphs 64.. of
UiKit.GlyphNames (order below). Phosphor bold (MIT, p:) and Material Symbols outlined (Apache 2.0, m:), from npm
@phosphor-icons/core and @material-symbols/svg-600 unpacked under ICON_SRC. Needs: pip install cairosvg pillow."""
import cairosvg, io, re, os
from PIL import Image
SRC = os.environ.get("ICON_SRC", "/home/claude/icons_dl")
PB = f"{SRC}/x_phosphor-icons-core-2.1.1/package/assets/bold/"
MO = f"{SRC}/x_mat/package/outlined/"
ICONS = [("suit", "p:t-shirt"), ("helmet", "m:sports_motorsports"), ("visor", "p:goggles"), ("glove", "p:hand"), ("boot", "p:sneaker")]
C = 128
def svg(spec):
    src, n = spec.split(":")
    path = PB + n + "-bold.svg" if src == "p" else MO + n + ".svg"
    t = re.sub(r'fill="[^"]*"', '', open(path).read()).replace("<svg ", '<svg fill="#FFFFFF" ', 1)
    return Image.open(io.BytesIO(cairosvg.svg2png(bytestring=t.encode(), output_width=C, output_height=C))).convert("RGBA")
atlas = Image.new("RGBA", (512, 512), (0, 0, 0, 0))
for i, (name, spec) in enumerate(ICONS):
    s = int(C * .8); im = svg(spec).resize((s, s), Image.LANCZOS)   # the same 80 % as UiIcons.png
    atlas.alpha_composite(im, ((i % 4) * C + (C - s) // 2, (i // 4) * C + (C - s) // 2))
atlas.save(os.path.join(os.path.dirname(__file__), "../../Assets/Resources/Ui/UiIcons2.png"))
print("names:", ", ".join(n for n, _ in ICONS))
