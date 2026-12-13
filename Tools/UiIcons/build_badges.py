#!/usr/bin/env python3
"""Builds Assets/Resources/Ui/UiBadges.png: 768x384, 6x3 cells of 128 px, the rating badges.
Row 0: driver rating E D C B A A+   (cells 0-5)  slanted shields with a letter
Row 1: safety rating S1 .. S6        (cells 6-11) round dials: warning colours up to calm teal, a ring of six segments,
                                     one lit per grade (more lit = safer, so S1 never reads as "number one")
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
def clip_layer(img, layer, pts):
    m = Image.new("L", (N, N), 0); ImageDraw.Draw(m).polygon(pts, fill=255)
    img.paste(layer, (0, 0), Image.composite(layer.split()[3], Image.new("L", (N, N), 0), m))
def engrave(img, fp, cx, cy, p, col):
    # the face's engraving: fine diagonal hatching (12 degrees, the game's slant) from p1, concentric rings of the outline from p2
    lay = Image.new("RGBA", (N, N), (0, 0, 0, 0)); d = ImageDraw.Draw(lay)
    a = 10 + 4 * p
    for k in range(-N, N, int(0.028 * N)): d.line([(k, N), (k + N * 0.2126, 0)], fill=(255, 255, 255, a), width=int(0.6 * K))
    clip_layer(img, lay, fp)
    if p >= 2:
        d2 = ImageDraw.Draw(img)
        for f in (0.86,):   # one fine ring near the edge: nothing crosses the letter or the emblem
            q = [(cx + (x - cx) * f, cy + (y - cy) * f) for x, y in fp]; d2.line(q + [q[0]], fill=mix(col, (255, 255, 255), 0.4) + (48,), width=int(1.0 * K))
def bevel(img, pts, cx, cy):
    # a light edge on the upper-left of the rim, a dark one lower-right
    d = ImageDraw.Draw(img); n = len(pts)
    for j in range(n):
        a, b = pts[j], pts[(j + 1) % n]; mx, my = (a[0] + b[0]) / 2 - cx, (a[1] + b[1]) / 2 - cy
        lit = (-mx - my) / (abs(mx) + abs(my) + 1e-6)
        c = (255, 255, 255, int(90 * max(0, lit))) if lit > 0 else (0, 0, 0, int(110 * -lit))
        d.line([a, b], fill=c, width=int(1.6 * K))
def rivets(img, pts, rim, n):
    d = ImageDraw.Draw(img); r = 0.016 * N
    idx = [int(j * len(pts) / n) for j in range(n)]
    for j in idx:
        x, y = pts[j]; d.ellipse([x - r, y - r, x + r, y + r], fill=mix(rim, (255, 255, 255), 0.5) + (255,)); d.ellipse([x - r * 0.45, y - r * 0.45, x + r * 0.2, y + r * 0.2], fill=(255, 255, 255, 220))
def ribbon(img, cx, by, w, colr):
    d = ImageDraw.Draw(img); hw, hh = w * 0.42, 0.055 * N; sk = 0.02 * N
    tail = mix(colr, (0, 0, 0), 0.35) + (255,)
    for sg in (-1, 1):
        d.polygon([(cx + sg * (hw - 0.02 * N), by - hh * 0.2), (cx + sg * (hw + 0.07 * N), by - hh * 0.1), (cx + sg * (hw + 0.045 * N), by + hh * 0.5), (cx + sg * (hw + 0.075 * N), by + hh * 1.1), (cx + sg * (hw - 0.02 * N), by + hh)], fill=tail)
    d.polygon([(cx - hw + sk, by), (cx + hw + sk, by), (cx + hw - sk, by + hh), (cx - hw - sk, by + hh)], fill=colr + (255,))
    d.line([(cx - hw + sk + 0.01 * N, by + 0.01 * N), (cx + hw + sk - 0.01 * N, by + 0.01 * N)], fill=(255, 255, 255, 120), width=int(1 * K))
def laurel(img, cx, cy, rad, colr):
    d = ImageDraw.Draw(img)
    for sg in (-1, 1):
        for k in range(7):
            a = math.radians(100 + k * 17); x = cx + sg * rad * math.cos(a - math.pi / 2 + math.pi / 2) * -1; 
            ang = math.radians(200 - k * 19) if sg < 0 else math.radians(-20 + k * 19)
            x, y = cx + rad * math.cos(ang), cy + rad * math.sin(ang) * 0.95
            lw_, lh_ = 0.045 * N, 0.022 * N
            leaf = Image.new("RGBA", (int(lw_ * 2), int(lw_ * 2)), (0, 0, 0, 0)); ImageDraw.Draw(leaf).ellipse([0, lw_ - lh_, lw_ * 2, lw_ + lh_], fill=colr + (255,))
            leaf = leaf.rotate(-math.degrees(ang) + (90 if sg > 0 else -90) + 35 * sg, resample=Image.BICUBIC)
            img.alpha_composite(leaf, (int(x - leaf.width / 2), int(y - leaf.height / 2)))
def medal(shape, p, col, label=None, emblem=None, scale=0.78, segs=0):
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
    if p == 5: laurel(img, cx, cy + 0.03 * N, max(w, h) * 0.56, mix(GOLD, (120, 90, 30), 0.25))
    blades(img, cx, cy, w, p, mix(rim, col, 0.15) if p < 5 else GOLD)
    if p == 5: crown(img, cx, cy - h / 2, GOLD)
    # rim: p0 flat, p2+ a two-tone metal (light top, dark bottom)
    fill_poly(img, outer, gradient(rim, mix(rim, col, 0.55)) if p >= 2 else rim)
    if p >= 2: bevel(img, outer, cx, cy)
    gap = (0.030 * N if p >= 1 else 0.018 * N) if not segs else 0.050 * N
    fill_poly(img, shape(cx, cy, w, h, 0.040 * N), mix(CHIP, (0, 0, 0), 0.25))
    face_in = 0.040 * N + gap
    fill_poly(img, shape(cx, cy, w, h, face_in), gradient(face0, face1) if p >= 1 else face0)
    fp = shape(cx, cy, w, h, face_in)
    if segs:   # the safety ring: six segments in the gap, one lit per grade, from the top clockwise
        d0 = ImageDraw.Draw(img); r0 = w / 2 - 0.040 * N - gap / 2
        for k in range(6):
            a0 = -90 + k * 60 + 5; d0.arc([cx - r0, cy - r0, cx + r0, cy + r0], a0, a0 + 50, fill=(mix(col, (255, 255, 255), 0.35) + (255,)) if k < segs else (70, 72, 80, 255), width=int(0.030 * N))
    if p >= 1: engrave(img, fp, cx, cy, p, col)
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
        d.text((pos[0] + 0.006 * N, pos[1] + 0.009 * N), label, font=ft, fill=(0, 0, 0, 90 + 15 * p), anchor="mm")   # a drop shadow
        if p >= 2:   # embossed: a dark outline, then the letter filled with a light-to-tint gradient
            d.text(pos, label, font=ft, fill=(0, 0, 0, 0), anchor="mm", stroke_width=int(0.012 * N), stroke_fill=mix(col, (0, 0, 0), 0.55) + (255,))
            lm = Image.new("L", (N, N), 0); ImageDraw.Draw(lm).text(pos, label, font=ft, fill=255, anchor="mm")
            img.paste(gradient((255, 255, 255) if p < 5 else (255, 250, 228), mix(FG, col, 0.30) if p < 5 else (240, 200, 110)), (0, 0), lm)
        else: d.text(pos, label, font=ft, fill=mix(FG, (150, 150, 155), 0.25 if p == 0 else 0), anchor="mm")
    if emblem: emblem(d, cx, cy, w, h, p)
    if p >= 3: rivets(img, outer, mix(rim, col, 0.2), 6 if shape is not disc else 8)
    if p >= 4: ribbon(img, cx, cy + h * 0.40, w, mix(col, (40, 40, 45), 0.15) if p == 4 else (0xC9, 0x3B, 0x2B))
    if p >= 4:
        spark(img, cx + w * 0.50, cy - h * 0.40, 0.045 * N); spark(img, cx - w * 0.52, cy + h * 0.18, 0.032 * N)
        if p == 5: spark(img, cx + w * 0.44, cy + h * 0.38, 0.030 * N)
    return img.resize((128, 128), Image.LANCZOS)
# ---- ranked emblems (drawn in the medal's own box)
def chevrons(n):
    def em(d, cx, cy, w, h, p):
        # the stack centred on the medal with clear room above and below (Adi, Dec 13: the third line touched the bottom)
        step, t, pk, hw = h * 0.115, h * 0.058, h * 0.10, w * 0.21
        y0 = cy - ((n - 1) * step + t - pk) / 2
        for k in range(n):
            y = y0 + k * step
            d.polygon([(cx - hw, y), (cx, y - pk), (cx + hw, y), (cx + hw, y + t), (cx, y - pk + t), (cx - hw, y + t)], fill=FG)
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
SAFE = [(0xC4, 0x55, 0x3A), (0xC9, 0x84, 0x3A), (0xB8, 0xA2, 0x4A), (0x8F, 0xA6, 0x5A), (0x5E, 0x9E, 0x6E), (0x4F, 0xA3, 0xA0)]   # warning -> calm
for i in range(6): cells.append(medal(disc, i, SAFE[i], "S%d" % (i + 1), segs=i + 1))
for i, em in enumerate([chevrons(1), chevrons(2), chevrons(3), gem(8), gem(4), star]): cells.append(medal(hexa, i, TIERS[i], None, em))
atlas = Image.new("RGBA", (768, 384), (0, 0, 0, 0))
for i, c in enumerate(cells): atlas.paste(c, ((i % 6) * 128, (i // 6) * 128))
out = os.path.join(HERE, "../../Assets/Resources/Ui/UiBadges.png")
atlas = atlas.quantize(256, method=Image.FASTOCTREE, dither=Image.NONE)   # 8-bit with alpha
atlas.save(out, optimize=True)
print("wrote", os.path.normpath(out), os.path.getsize(out), "bytes")
