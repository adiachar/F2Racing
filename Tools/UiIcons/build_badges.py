#!/usr/bin/env python3
"""Builds Assets/Resources/Ui/UiBadges.png: 768x384, 6x3 cells of 128 px, the rating badges (slanted shields: a light
rim, a muted face colour, a heavy italic letter; the division pips are drawn by the game, UiKit.Badge).
Row 0: driver rating E D C B A A+   (cells 0-5)
Row 1: safety rating E D C B A S     (cells 6-11)
Row 2: ranked tiers Bronze Silver Gold Platinum Diamond Champion (cells 12-17)
Needs: pip install pillow, and the Inter font (any bold italic font works: change FONT)."""
import os
from PIL import Image, ImageDraw, ImageFont
HERE = os.path.dirname(os.path.abspath(__file__))
FONT = next(p for p in ("/usr/share/fonts/opentype/inter/Inter-BlackItalic.otf", "C:/Windows/Fonts/ariblk.ttf",
                        "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf") if os.path.exists(p))
PAPER = (22, 23, 27); CHIP = (33, 35, 40); FG = (228, 228, 231)
def mix(a, b, t): return tuple(int(a[i] * (1 - t) + b[i] * t) for i in range(3))
GR = {"E": (0xB5, 0x52, 0x4E), "D": (0xBF, 0x7A, 0x45), "C": (0xB8, 0x9B, 0x4A), "B": (0x5E, 0x9E, 0x6E), "A": (0x4F, 0x8F, 0xB0),
      "A+": (0x8A, 0x78, 0xB8), "S": (0x8A, 0x78, 0xB8)}
TIERS = [("B", (0xA8, 0x6A, 0x45)), ("S", (0x9A, 0xA0, 0xAA)), ("G", (0xC2, 0xA0, 0x45)), ("P", (0x4F, 0x9E, 0x9A)),
         ("D", (0x6F, 0xA8, 0xD8)), ("C", (0xD0, 0x30, 0x28))]
cells = [(g, GR[g]) for g in ("E", "D", "C", "B", "A", "A+")] + [(g, GR[g]) for g in ("E", "D", "C", "B", "A", "S")] + TIERS
K = 4; C = 128 * K
def shield(d, w0, h, inset, fill):
    w = w0 * 0.88; i = inset   # (the shear takes the other 12 %)
    pts = [(0.50 * w, i), (w - i, 0.16 * h + i * 0.4), (w - i - 0.02 * w, 0.62 * h), (0.5 * w, h - i), (i + 0.02 * w, 0.62 * h), (i, 0.16 * h + i * 0.4)]
    pts = [(x + (h - y) * 0.10, y) for x, y in pts]
    d.polygon(pts, fill=fill); return pts
def cell(label, col):
    w, h = int(100 * K), int(112 * K)
    b = Image.new("RGBA", (w, h), (0, 0, 0, 0)); d = ImageDraw.Draw(b)
    shield(d, w, h, 0, mix(col, (235, 235, 240), 0.35))
    shield(d, w, h, 3.5 * K, mix(CHIP, (0, 0, 0), 0.1))
    pts = shield(d, w, h, 6 * K, mix(mix(col, PAPER, 0.25), PAPER, 0.15))
    hl = Image.new("RGBA", (w, h), (0, 0, 0, 0)); ImageDraw.Draw(hl).polygon([(0, 0), (w, 0), (w, 0.42 * h), (0, 0.55 * h)], fill=(255, 255, 255, 26))
    mask = Image.new("L", (w, h), 0); ImageDraw.Draw(mask).polygon(pts, fill=255)
    b.paste(hl, (0, 0), Image.composite(hl.split()[3], Image.new("L", (w, h), 0), mask))
    fs = int(h * (0.50 if len(label) < 2 else 0.40)); ft = ImageFont.truetype(FONT, fs)
    ImageDraw.Draw(b).text((w * 0.5 + 0.05 * h, h * 0.47), label, font=ft, fill=FG, anchor="mm")
    out = Image.new("RGBA", (C, C), (0, 0, 0, 0)); out.paste(b, ((C - w) // 2, (C - h) // 2 - 2 * K), b)
    return out.resize((128, 128), Image.LANCZOS)
atlas = Image.new("RGBA", (768, 384), (0, 0, 0, 0))
for i, (lab, col) in enumerate(cells):
    atlas.paste(cell(lab, col), ((i % 6) * 128, (i // 6) * 128))
out = os.path.join(HERE, "../../Assets/Resources/Ui/UiBadges.png")
atlas = atlas.quantize(256, method=Image.FASTOCTREE, dither=Image.NONE)   # 8-bit with alpha: a quarter of the size
atlas.save(out, optimize=True)
print("wrote", os.path.normpath(out), os.path.getsize(out), "bytes")
