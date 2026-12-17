#!/usr/bin/env python3
"""Builds Assets/Resources/Ui/UiRays.png: 512x256, white on transparent. Left cell (256x256): 12-degree diagonal light rays
fading out towards the edge. Right cell: a soft round glow. The menus tint and draw them under a hero (a rank medal), so one
small texture gives the "premium" treatment with no per-frame work (UiKit.Rays / UiKit.Glow). Needs: pip install pillow."""
import math, os
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__))
S = 256; t12 = math.tan(math.radians(12)); P = 34.0
im = Image.new("RGBA", (512, S), (255, 255, 255, 0)); px = im.load()
for y in range(S):
    for x in range(S):
        dx, dy = (x - S / 2) / (S / 2), (y - S / 2) / (S / 2); r = math.hypot(dx, dy)
        fade = max(0.0, 1.0 - r) ** 1.4
        t = ((x - y * t12) % P) / P                       # rays lean 12 degrees
        band = 1.0 if t < 0.42 else max(0.0, 1.0 - (t - 0.42) / 0.06) if t < 0.48 else 0.0
        px[x, y] = (255, 255, 255, int(255 * fade * band * 0.55))
        g = max(0.0, 1.0 - r) ** 2.2
        px[x + S, y] = (255, 255, 255, int(255 * g * 0.9))
out = os.path.join(HERE, "../../Assets/Resources/Ui/UiRays.png")
im.save(out, optimize=True); print("wrote", os.path.normpath(out), os.path.getsize(out), "bytes")
