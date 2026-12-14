#!/usr/bin/env python3
"""Builds Assets/Resources/Ui/UiChallenges.png: 512x512, 4x4 cells of 128 px, white icons on transparent (the menus tint them):
0 overtake, 1 clean race (shield + check), 2 podium, 3 finish (chequered flag), 4 win (trophy), 5 fastest lap (stopwatch),
6 clean laps (loop), 7 hard win (star ring), 8 streak flame, 9 daily (sun), 10 weekly (calendar), 11 check, 12 XP bolt.
Used by UI/MenuChallenges.cs. Needs: pip install pillow."""
import math, os
from PIL import Image, ImageDraw
HERE = os.path.dirname(os.path.abspath(__file__))
K = 4; N = 128 * K; W = (255, 255, 255, 255); T = (0, 0, 0, 0)
def P(x, y): return (x * N / 100, y * N / 100)
def pts(l): return [P(x, y) for x, y in l]
def lw(v): return int(v * N / 100)
def new(): im = Image.new("RGBA", (N, N), T); return im, ImageDraw.Draw(im)
def overtake():
    im, d = new()
    for o in (0, 24): d.polygon(pts([(16 + o, 24), (42 + o, 50), (16 + o, 76), (30 + o, 76), (56 + o, 50), (30 + o, 24)]), fill=W)
    return im
def clean():
    im, d = new()
    sh = [(50, 8), (86, 22), (84, 54), (50, 92), (16, 54), (14, 22)]
    d.polygon(pts(sh), fill=W); d.polygon(pts([(50 + (x - 50) * 0.78, 50 + (y - 50) * 0.78 - 1) for x, y in sh]), fill=T)
    d.line(pts([(33, 50), (45, 62), (68, 36)]), fill=W, width=lw(8), joint="curve")
    return im
def podium():
    im, d = new()
    for x0, y0, x1 in ((10, 56, 35), (37, 34, 63), (65, 66, 90)): d.rectangle([P(x0, y0), P(x1, 88)], fill=W)
    d.polygon(pts([(50, 12), (53, 20), (62, 20), (55, 25), (58, 33), (50, 28), (42, 33), (45, 25), (38, 20), (47, 20)]), fill=W)
    return im
def finish():
    im, d = new()
    d.rectangle([P(18, 12), P(25, 90)], fill=W)
    for r in range(4):
        for c in range(5):
            if (r + c) % 2 == 0: d.rectangle([P(27 + c * 11, 14 + r * 11), P(27 + c * 11 + 11, 14 + r * 11 + 11)], fill=W)
    d.rectangle([P(27, 14), P(82, 58)], outline=W, width=lw(2.2))
    return im
def win():
    im, d = new()
    d.polygon(pts([(28, 12), (72, 12), (68, 46), (50, 60), (32, 46)]), fill=W)
    for cx in (22, 78): d.ellipse([P(cx - 13, 18), P(cx + 13, 44)], outline=W, width=lw(5))
    d.polygon(pts([(28, 12), (72, 12), (68, 46), (50, 60), (32, 46)]), fill=W)
    d.rectangle([P(45, 58), P(55, 76)], fill=W); d.rectangle([P(30, 76), P(70, 88)], fill=W)
    return im
def fastest():
    im, d = new()
    d.ellipse([P(18, 22), P(82, 86)], outline=W, width=lw(7)); d.rectangle([P(43, 8), P(57, 18)], fill=W)
    d.line([P(50, 54), P(50, 34)], fill=W, width=lw(7)); d.line([P(50, 54), P(64, 62)], fill=W, width=lw(6)); d.ellipse([P(45, 49), P(55, 59)], fill=W)
    d.line([P(74, 22), P(82, 14)], fill=W, width=lw(6))
    return im
def loops():
    im, d = new()
    d.arc([P(16, 16), P(84, 84)], 30, 320, fill=W, width=lw(9))
    a = math.radians(320); cx, cy, r = 50 + 34 * math.cos(a), 50 + 34 * math.sin(a), 34
    d.polygon(pts([(cx + 12, cy - 8), (cx - 12, cy - 14), (cx - 3, cy + 14)]), fill=W)
    d.line(pts([(36, 52), (46, 62), (64, 40)]), fill=W, width=lw(7), joint="curve")
    return im
def hardwin():
    im, d = new()
    d.ellipse([P(10, 10), P(90, 90)], outline=W, width=lw(6))
    s = [(50 + (30 if k % 2 == 0 else 12) * math.cos(math.radians(-90 + 36 * k)), 52 + (30 if k % 2 == 0 else 12) * math.sin(math.radians(-90 + 36 * k))) for k in range(10)]
    d.polygon(pts(s), fill=W); return im
def flame():
    im, d = new()
    d.polygon(pts([(50, 6), (62, 24), (74, 40), (80, 58), (74, 76), (60, 90), (40, 90), (26, 76), (20, 58), (26, 42), (36, 52), (38, 30)]), fill=W)
    d.polygon(pts([(50, 90), (38, 84), (34, 72), (42, 60), (50, 70), (58, 58), (66, 72), (62, 84)]), fill=T)
    return im
def sun():
    im, d = new()
    d.ellipse([P(30, 30), P(70, 70)], fill=W)
    for k in range(8):
        a = math.radians(45 * k); d.line([P(50 + 28 * math.cos(a), 50 + 28 * math.sin(a)), P(50 + 42 * math.cos(a), 50 + 42 * math.sin(a))], fill=W, width=lw(6))
    return im
def calendar():
    im, d = new()
    d.rounded_rectangle([P(14, 20), P(86, 88)], radius=lw(8), outline=W, width=lw(6)); d.rectangle([P(14, 20), P(86, 40)], fill=W)
    for x in (32, 68): d.rounded_rectangle([P(x - 3, 10), P(x + 3, 28)], radius=lw(3), fill=W)
    for r in range(2):
        for c in range(3): d.rectangle([P(24 + c * 20, 48 + r * 18), P(36 + c * 20, 58 + r * 18)], fill=W)
    return im
def check():
    im, d = new(); d.line(pts([(18, 52), (40, 74), (82, 26)]), fill=W, width=lw(13), joint="curve"); return im
def bolt():
    im, d = new(); d.polygon(pts([(58, 6), (22, 56), (46, 56), (38, 94), (78, 40), (54, 40)]), fill=W); return im
icons = [overtake, clean, podium, finish, win, fastest, loops, hardwin, flame, sun, calendar, check, bolt]
atlas = Image.new("RGBA", (512, 512), T)
for i, f in enumerate(icons):
    c = f().resize((100, 100), Image.LANCZOS)
    atlas.paste(c, ((i % 4) * 128 + 14, (i // 4) * 128 + 14), c)
out = os.path.join(HERE, "../../Assets/Resources/Ui/UiChallenges.png")
atlas.save(out, optimize=True)
print("wrote", os.path.normpath(out), os.path.getsize(out), "bytes")
