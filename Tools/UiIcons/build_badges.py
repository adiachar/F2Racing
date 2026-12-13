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
def poly_mask(w, h, pts):
    m = Image.new("L", (w, h), 0); ImageDraw.Draw(m).polygon(pts, fill=255); return m
def finish(b, w, h, pts, label, emblem):
    hl = Image.new("RGBA", (w, h), (0, 0, 0, 0)); ImageDraw.Draw(hl).polygon([(0, 0), (w, 0), (w, 0.42 * h), (0, 0.55 * h)], fill=(255, 255, 255, 26))
    b.paste(hl, (0, 0), Image.composite(hl.split()[3], Image.new("L", (w, h), 0), poly_mask(w, h, pts)))
    d = ImageDraw.Draw(b)
    if label:
        fs = int(h * (0.50 if len(label) < 2 else 0.40)); ft = ImageFont.truetype(FONT, fs)
        d.text((w * 0.5 + 0.05 * h, h * 0.47), label, font=ft, fill=FG, anchor="mm")
    if emblem: emblem(d, w, h)
    out = Image.new("RGBA", (C, C), (0, 0, 0, 0)); out.paste(b, ((C - w) // 2, (C - h) // 2 - 2 * K), b)
    return out.resize((128, 128), Image.LANCZOS)
# the driver rating: a slanted shield
def shield_cell(label, col):
    w, h = int(100 * K), int(112 * K)
    b = Image.new("RGBA", (w, h), (0, 0, 0, 0)); d = ImageDraw.Draw(b)
    shield(d, w, h, 0, mix(col, (235, 235, 240), 0.35)); shield(d, w, h, 3.5 * K, mix(CHIP, (0, 0, 0), 0.1))
    pts = shield(d, w, h, 6 * K, mix(mix(col, PAPER, 0.25), PAPER, 0.15))
    return finish(b, w, h, pts, label, None)
# the safety rating: a round dial (a ring, a tick at each quarter)
import math
def dial_cell(label, col):
    w = h = int(104 * K)
    b = Image.new("RGBA", (w, h), (0, 0, 0, 0)); d = ImageDraw.Draw(b)
    def disc(i, fill): d.ellipse([i, i, w - i, h - i], fill=fill)
    disc(0, mix(col, (235, 235, 240), 0.35)); disc(3.5 * K, mix(CHIP, (0, 0, 0), 0.1)); disc(6 * K, mix(mix(col, PAPER, 0.25), PAPER, 0.15))
    d.ellipse([16 * K, 16 * K, w - 16 * K, h - 16 * K], outline=mix(col, (235, 235, 240), 0.35), width=int(1.6 * K))   # the inner ring
    for a in (0, 90, 180, 270):   # the quarter ticks over the rim
        r0, r1 = w * 0.5 - 6 * K, w * 0.5 - 17 * K; x, y = w * 0.5, h * 0.5; c, s_ = math.cos(math.radians(a)), math.sin(math.radians(a))
        d.line([(x + c * r0, y + s_ * r0), (x + c * r1, y + s_ * r1)], fill=mix(col, (235, 235, 240), 0.5), width=int(3 * K))
    pts = [(w / 2 + w / 2 * math.cos(t / 20 * 2 * math.pi), h / 2 + h / 2 * math.sin(t / 20 * 2 * math.pi)) for t in range(20)]
    b2 = finish(b, w, h, pts, label, None); return b2
# the ranked tiers: a pointed hexagon medal with an emblem (chevrons 1-3, two gems, a star)
def hexa(d, w, h, inset, fill):
    i = inset; pts = [(0.5 * w, i), (w - i, 0.26 * h + i * 0.3), (w - i, 0.74 * h - i * 0.3), (0.5 * w, h - i), (i, 0.74 * h - i * 0.3), (i, 0.26 * h + i * 0.3)]
    d.polygon(pts, fill=fill); return pts
def chevrons(n):
    def em(d, w, h):
        step = h * 0.15; y0 = h * 0.5 - (n - 1) * step / 2 + h * 0.06
        for k in range(n):
            y = y0 + k * step; t = h * 0.075
            d.polygon([(w * 0.26, y), (w * 0.5, y - h * 0.14), (w * 0.74, y), (w * 0.74, y + t), (w * 0.5, y - h * 0.14 + t), (w * 0.26, y + t)], fill=FG)
    return em
def gem(sides):
    def em(d, w, h):
        cx, cy, r = w * 0.5, h * 0.5, h * 0.25
        if sides == 4: pts = [(cx, cy - r * 1.15), (cx + r * 0.95, cy), (cx, cy + r * 1.15), (cx - r * 0.95, cy)]
        else: pts = [(cx + r * math.cos(math.radians(22.5 + 45 * k)), cy + r * math.sin(math.radians(22.5 + 45 * k))) for k in range(8)]
        d.polygon(pts, fill=FG)
        d.polygon([(cx + (x - cx) * 0.55, cy + (y - cy) * 0.55) for x, y in pts], fill=(168, 172, 184, 255))
        d.line(pts + [pts[0]], fill=(255, 255, 255, 255), width=int(1.4 * K))
    return em
def star(d, w, h):
    cx, cy, R, r = w * 0.5, h * 0.5, h * 0.27, h * 0.11
    pts = [((cx + (R if k % 2 == 0 else r) * math.cos(math.radians(-90 + 36 * k))), (cy + (R if k % 2 == 0 else r) * math.sin(math.radians(-90 + 36 * k)))) for k in range(10)]
    d.polygon(pts, fill=FG)
def rank_cell(i, col):
    w, h = int(100 * K), int(112 * K)
    b = Image.new("RGBA", (w, h), (0, 0, 0, 0)); d = ImageDraw.Draw(b)
    hexa(d, w, h, 0, mix(col, (235, 235, 240), 0.35)); hexa(d, w, h, 3.5 * K, mix(CHIP, (0, 0, 0), 0.1))
    pts = hexa(d, w, h, 6 * K, mix(mix(col, PAPER, 0.25), PAPER, 0.15))
    inner = hexa(d, w, h, 11 * K, mix(col, PAPER, 0.5)); d.line(inner + [inner[0]], fill=mix(col, (235, 235, 240), 0.45), width=int(1.4 * K))
    d.polygon(inner, fill=mix(mix(col, PAPER, 0.25), PAPER, 0.1))
    return finish(b, w, h, pts, None, [chevrons(1), chevrons(2), chevrons(3), gem(8), gem(4), star][i])
atlas = Image.new("RGBA", (768, 384), (0, 0, 0, 0))
for i, (lab, col) in enumerate(cells):
    c = shield_cell(lab, col) if i < 6 else dial_cell(lab, col) if i < 12 else rank_cell(i - 12, col)
    atlas.paste(c, ((i % 6) * 128, (i // 6) * 128))
out = os.path.join(HERE, "../../Assets/Resources/Ui/UiBadges.png")
atlas = atlas.quantize(256, method=Image.FASTOCTREE, dither=Image.NONE)   # 8-bit with alpha: a quarter of the size
atlas.save(out, optimize=True)
print("wrote", os.path.normpath(out), os.path.getsize(out), "bytes")
