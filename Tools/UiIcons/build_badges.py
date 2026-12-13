#!/usr/bin/env python3
"""Builds Assets/Resources/Ui/UiBadges.png: 768x384, 6x3 cells of 128 px, the rating badges.
Row 0: driver rating E D C B A A+   (cells 0-5)  slanted shields with a letter
Row 1: safety rating E D C B A S     (cells 6-11) round dials with a letter
Row 2: ranked tiers (cells 12-17)    hexagon medals with chevrons / gems / a star
The step up in each row must be felt at a glance (Adi, Dec 13): prestige p = 0..5 adds material and detail:
  p0 plain, flat, dull, thin rim       p1 clearer colour, a rim line and a little gloss
  p2 two-tone metal rim, inner ring    p3 + wings (one blade a side), stronger gradient
  p4 + glow, two blades, sparkles      p5 + gold-white rim, three blades, crown spikes, strong glow, a shine streak
The division pips are drawn by the game (UiKit.Badge). Needs: pip install pillow, and the Inter font."""
import math, os
from PIL import Image, ImageDraw, ImageFont, ImageFilter
HERE = os.path.dirname(os.path.abspath(__file__))
FONT = next(p for p in ("/usr/share/fonts/opentype/inter/Inter-BlackItalic.otf", "C:/Windows/Fonts/ariblk.ttf",
                        "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf") if os.path.exists(p))
PAPER = (22, 23, 27); CHIP = (33, 35, 40); FG = (228, 228, 231); GOLD = (0xF0, 0xD0, 0x80)
def mix(a, b, t): return tuple(int(a[i] * (1 - t) + b[i] * t) for i in range(3))
GR = {"E": (0xB5, 0x52, 0x4E), "D": (0xBF, 0x7A, 0x45), "C": (0xB8, 0x9B, 0x4A), "B": (0x5E, 0x9E, 0x6E), "A": (0x4F, 0x8F, 0xB0),
      "A+": (0x8A, 0x78, 0xB8), "S": (0x8A, 0x78, 0xB8)}
TIERS = [(0xA8, 0x6A, 0x45), (0x9A, 0xA0, 0xAA), (0xC2, 0xA0, 0x45), (0x4F, 0x9E, 0x9A), (0x6F, 0xA8, 0xD8), (0xD0, 0x30, 0x28)]
K = 4; N = 128 * K
# ---- outlines (points for a shape of box w x h centred at (cx, cy), shrunk by inset)
def shield(cx, cy, w, h, i):
    x0, y0 = cx - w / 2, cy - h / 2; w *= 0.88
    pts = [(0.50 * w, i), (w - i, 0.16 * h + i * 0.4), (w - i - 0.02 * w, 0.62 * h), (0.5 * w, h - i), (i + 0.02 * w, 0.62 * h), (i, 0.16 * h + i * 0.4)]
    return [(x0 + x + (h - y) * 0.10, y0 + y) for x, y in pts]
def disc(cx, cy, w, h, i):
    return [(cx + (w / 2 - i) * math.cos(t / 40 * 2 * math.pi), cy + (h / 2 - i) * math.sin(t / 40 * 2 * math.pi)) for t in range(40)]
def hexa(cx, cy, w, h, i):
    x0, y0 = cx - w / 2, cy - h / 2
    return [(x0 + x, y0 + y) for x, y in [(0.5 * w, i), (w - i, 0.26 * h + i * 0.3), (w - i, 0.74 * h - i * 0.3), (0.5 * w, h - i), (i, 0.74 * h - i * 0.3), (i, 0.26 * h + i * 0.3)]]
def gradient(c1, c2):   # vertical
    g = Image.new("RGBA", (N, N)); d = ImageDraw.Draw(g)
    for y in range(N): d.line([(0, y), (N, y)], fill=mix(c1, c2, y / N) + (255,))
    return g
def fill_poly(img, pts, fill):
    m = Image.new("L", (N, N), 0); ImageDraw.Draw(m).polygon(pts, fill=255)
    layer = fill if isinstance(fill, Image.Image) else Image.new("RGBA", (N, N), tuple(fill) + (255,))
    img.paste(layer, (0, 0), m); return m
def blades(img, cx, cy, w, p, rim):
    # wings: blades fan out and up from each side (p3: 1, p4: 2, p5: 3 bigger ones)
    n = {3: 1, 4: 2, 5: 3}.get(p, 0)
    d = ImageDraw.Draw(img)
    for sg in (-1, 1):
        for k in range(n):
            L = (0.13 + 0.05 * k + 0.02 * (p - 3)) * N; ex = cx + sg * w * 0.40; y = cy - 0.02 * N - k * 0.075 * N
            d.polygon([(ex, y + 0.05 * N), (ex + sg * L, y - 0.085 * N - k * 0.035 * N), (ex + sg * L * 0.93, y - 0.03 * N - k * 0.03 * N), (ex + sg * 0.02 * N, y + 0.10 * N)], fill=rim + (255,))
def crown(img, cx, top, rim):
    d = ImageDraw.Draw(img)
    for dx, hgt in ((-0.11, 0.07), (0, 0.11), (0.11, 0.07)):
        x = cx + dx * N; d.polygon([(x - 0.035 * N, top + 0.012 * N), (x, top - hgt * N), (x + 0.035 * N, top + 0.012 * N)], fill=rim + (255,))
def spark(img, x, y, r):
    d = ImageDraw.Draw(img); d.polygon([(x, y - r), (x + r * 0.22, y - r * 0.22), (x + r, y), (x + r * 0.22, y + r * 0.22), (x, y + r), (x - r * 0.22, y + r * 0.22), (x - r, y), (x - r * 0.22, y - r * 0.22)], fill=(255, 255, 255, 235))
def medal(shape, p, col, label=None, emblem=None, scale=0.78):
    img = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    cx, cy = N / 2 + 0.02 * N, N / 2 + 0.015 * N
    w, h = (0.86 if shape is hexa else 0.90) * N * scale, (0.97 if shape is hexa else 0.98 if shape is shield else 0.90) * N * scale
    if shape is disc: w = h = 0.92 * N * scale
    rim = mix(col, (235, 235, 240), [0.15, 0.30, 0.38, 0.45, 0.55, 0.0][p]); 
    if p == 5: rim = GOLD
    face0 = [mix(col, (95, 96, 102), 0.50), mix(col, (70, 72, 80), 0.25), mix(col, PAPER, 0.22), mix(col, PAPER, 0.15), mix(col, PAPER, 0.10), mix(col, (30, 20, 10), 0.10)][p]
    face1 = [face0, mix(face0, PAPER, 0.2), mix(face0, PAPER, 0.3), mix(face0, PAPER, 0.4), mix(face0, PAPER, 0.45), mix(face0, PAPER, 0.5)][p]
    outer = shape(cx, cy, w, h, 0)
    # glow
    if p >= 4:
        gl = Image.new("RGBA", (N, N), (0, 0, 0, 0)); fill_poly(gl, shape(cx, cy, w * 1.04, h * 1.04, 0), mix(col, (255, 255, 255), 0.25 if p == 4 else 0.5))
        gl = gl.filter(ImageFilter.GaussianBlur((7 if p == 4 else 11) * K)); a = gl.split()[3].point(lambda v: int(v * (0.55 if p == 4 else 0.9))); gl.putalpha(a); img.alpha_composite(gl)
    blades(img, cx, cy, w, p, mix(rim, col, 0.15) if p < 5 else GOLD)
    if p == 5: crown(img, cx, cy - h / 2, GOLD)
    # rim: p0 flat, p2+ a two-tone metal (light top, dark bottom)
    fill_poly(img, outer, gradient(rim, mix(rim, col, 0.55)) if p >= 2 else rim)
    gap = 0.030 * N if p >= 1 else 0.018 * N
    fill_poly(img, shape(cx, cy, w, h, 0.040 * N), mix(CHIP, (0, 0, 0), 0.25))
    face_in = 0.040 * N + gap
    fill_poly(img, shape(cx, cy, w, h, face_in), gradient(face0, face1) if p >= 1 else face0)
    fp = shape(cx, cy, w, h, face_in)
    if p >= 1:   # gloss on the upper half
        gl = Image.new("RGBA", (N, N), (0, 0, 0, 0)); ImageDraw.Draw(gl).polygon([(0, 0), (N, 0), (N, cy - 0.04 * N), (0, cy + 0.08 * N)], fill=(255, 255, 255, 12 + p * 6))
        m = Image.new("L", (N, N), 0); ImageDraw.Draw(m).polygon(fp, fill=255); img.paste(gl, (0, 0), Image.composite(gl.split()[3], Image.new("L", (N, N), 0), m))
    if p >= 2:
        ip = shape(cx, cy, w, h, face_in + 0.035 * N); ImageDraw.Draw(img).line(ip + [ip[0]], fill=mix(rim, col, 0.2) + (170,), width=int(1.4 * K))
    if p == 5:   # a shine streak
        sl = Image.new("RGBA", (N, N), (0, 0, 0, 0)); ImageDraw.Draw(sl).polygon([(cx - 0.20 * N, cy + 0.30 * N), (cx - 0.08 * N, cy + 0.30 * N), (cx + 0.20 * N, cy - 0.30 * N), (cx + 0.08 * N, cy - 0.30 * N)], fill=(255, 255, 255, 55))
        m = Image.new("L", (N, N), 0); ImageDraw.Draw(m).polygon(fp, fill=255); img.paste(sl, (0, 0), Image.composite(sl.split()[3], Image.new("L", (N, N), 0), m))
    d = ImageDraw.Draw(img)
    if label:
        fs = int(h * (0.50 if len(label) < 2 else 0.40)); ft = ImageFont.truetype(FONT, fs); pos = (cx + 0.02 * N, cy - 0.01 * N + (0.015 * N if shape is shield else 0))
        if p >= 3: d.text((pos[0] + 0.006 * N, pos[1] + 0.008 * N), label, font=ft, fill=(0, 0, 0, 110), anchor="mm")
        d.text(pos, label, font=ft, fill=FG if p < 5 else (255, 248, 225), anchor="mm")
    if emblem: emblem(d, cx, cy, w, h, p)
    if p >= 4:
        spark(img, cx + w * 0.50, cy - h * 0.40, 0.045 * N); spark(img, cx - w * 0.52, cy + h * 0.18, 0.032 * N)
        if p == 5: spark(img, cx + w * 0.44, cy + h * 0.38, 0.030 * N)
    return img.resize((128, 128), Image.LANCZOS)
# ---- ranked emblems (drawn in the medal's own box)
def chevrons(n):
    def em(d, cx, cy, w, h, p):
        step = h * 0.15; y0 = cy - (n - 1) * step / 2 + h * 0.05
        for k in range(n):
            y = y0 + k * step; t = h * 0.07
            d.polygon([(cx - w * 0.24, y), (cx, y - h * 0.13), (cx + w * 0.24, y), (cx + w * 0.24, y + t), (cx, y - h * 0.13 + t), (cx - w * 0.24, y + t)], fill=FG)
    return em
def gem(sides):
    def em(d, cx, cy, w, h, p):
        r = h * 0.24
        pts = [(cx, cy - r * 1.15), (cx + r * 0.95, cy), (cx, cy + r * 1.15), (cx - r * 0.95, cy)] if sides == 4 else [(cx + r * math.cos(math.radians(22.5 + 45 * k)), cy + r * math.sin(math.radians(22.5 + 45 * k))) for k in range(8)]
        d.polygon(pts, fill=FG); d.polygon([(cx + (x - cx) * 0.55, cy + (y - cy) * 0.55) for x, y in pts], fill=(168, 172, 184, 255)); d.line(pts + [pts[0]], fill=(255, 255, 255, 255), width=int(1.4 * K))
    return em
def star(d, cx, cy, w, h, p):
    R, r = h * 0.27, h * 0.11
    d.polygon([(cx + (R if k % 2 == 0 else r) * math.cos(math.radians(-90 + 36 * k)), cy + (R if k % 2 == 0 else r) * math.sin(math.radians(-90 + 36 * k))) for k in range(10)], fill=(255, 248, 225))
cells = []
for i, g in enumerate(("E", "D", "C", "B", "A", "A+")): cells.append(medal(shield, i, GR[g], g))
for i, g in enumerate(("E", "D", "C", "B", "A", "S")): cells.append(medal(disc, i, GR[g], g))
for i, em in enumerate([chevrons(1), chevrons(2), chevrons(3), gem(8), gem(4), star]): cells.append(medal(hexa, i, TIERS[i], None, em))
atlas = Image.new("RGBA", (768, 384), (0, 0, 0, 0))
for i, c in enumerate(cells): atlas.paste(c, ((i % 6) * 128, (i // 6) * 128))
out = os.path.join(HERE, "../../Assets/Resources/Ui/UiBadges.png")
atlas = atlas.quantize(256, method=Image.FASTOCTREE, dither=Image.NONE)   # 8-bit with alpha
atlas.save(out, optimize=True)
print("wrote", os.path.normpath(out), os.path.getsize(out), "bytes")
