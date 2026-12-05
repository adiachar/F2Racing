"""prep_textures.py - the leaf textures the card renderer puts on its leaf quads, in <out>:

    python3 -I Tools/Trees/prep_textures.py <EZ-Tree assets dir> <out dir>

<EZ-Tree assets dir> holds EZ-Tree's leaf cut-outs (MIT, github.com/dgreenheck/ez-tree, src/lib/assets/leaves):
ash_color.png, aspen_color.png, oak_color.png, pine_color.png (the last is a spruce twig), and its bark colour maps
oak_color_1k.jpg (Poly Haven bark_brown_02, CC0), pine_color_1k.jpg (texturecan, CC0).
Writes RGBA PNGs: oak, ash, spruce (as they are, colour dilated under the cut-out), lime (the aspen sprays, autumn
yellow turned to summer green: lime, poplar and maple have the same rounded leaves), tuft (umbrella-pine needle tufts,
drawn here) and frond (a pinnate palm frond, drawn here).
"""
import math, os, sys
import numpy as np
from PIL import Image, ImageFilter

SRC, OUT = sys.argv[1], sys.argv[2]
os.makedirs(OUT, exist_ok=True)
rng = np.random.default_rng(7)


def dilate(rgba, passes=16):
    """colour grown into the cut-out texels (no dark fringe when the renderer filters the edge)"""
    known = rgba[..., 3] > 8
    rgb = rgba[..., :3].astype(np.float64)
    col = np.where(known[..., None], rgb, 0.0)
    for _ in range(passes):
        acc = np.zeros_like(col); cnt = np.zeros(known.shape)
        kf = known.astype(np.float64)
        for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            acc += np.roll(np.roll(col * kf[..., None], dy, 0), dx, 1); cnt += np.roll(np.roll(kf, dy, 0), dx, 1)
        new = (~known) & (cnt > 0)
        col[new] = acc[new] / cnt[new][:, None]
        known = known | new
    if known.any(): col[~known] = col[known].mean(0)
    out = rgba.copy()
    out[..., :3] = np.where(rgba[..., 3:4] > 8, rgba[..., :3], np.clip(col, 0, 255)).astype(np.uint8)
    return out


def load(name):
    return np.array(Image.open(os.path.join(SRC, name)).convert("RGBA"))


def save(name, arr):
    Image.fromarray(dilate(arr)).save(os.path.join(OUT, name + ".png"))


for n, src in (("oak", "oak_color.png"), ("ash", "ash_color.png"), ("spruce", "pine_color.png")):
    save(n, load(src))

# lime: the aspen sprays recoloured to summer green, keeping the photo's shading (luminance) and some leaf-to-leaf hue
a = load("aspen_color.png").astype(np.float64)
lum = (0.3 * a[..., 0] + 0.59 * a[..., 1] + 0.11 * a[..., 2]) / 255.0
m = a[..., 3] > 128; ml = lum[m].mean()
rel = np.clip(lum / ml, 0.3, 1.8)
hue = (a[..., 0] - a[..., 1]) / 255.0  # orange (1) .. yellow (0): turned into yellow-green .. deep green
hue = (hue - hue[m].mean()) * 1.5
g = np.stack([0.30 + 0.10 * hue, 0.50 - 0.02 * hue, 0.16 - 0.04 * hue], -1) * rel[..., None]
g[..., 0] *= 1 - 0.15 * np.clip(rel - 1, 0, 1)  # the bright leaves a little bluer (sky sheen), not yellow
lime = a.copy(); lime[..., :3] = np.clip(g * 255, 0, 255)
# the stalk / twig (dark, thin) stays brown
stalk = (lum < 0.25 * ml) & m
lime[stalk, :3] = np.array([70, 55, 40]) * rel[stalk, None]
save("lime", lime.astype(np.uint8))


def stroke(img, x0, y0, x1, y1, w0, w1, col, alpha=1.0):
    """an anti-aliased tapered line into img (float RGBA, premultiplied-over)"""
    H, W = img.shape[:2]
    n = int(max(2, math.hypot(x1 - x0, y1 - y0) * 2))
    for s in range(n + 1):
        t = s / n; x = x0 + (x1 - x0) * t; y = y0 + (y1 - y0) * t; r = (w0 + (w1 - w0) * t) * 0.5
        xa, xb, ya, yb = int(x - r - 1), int(x + r + 2), int(y - r - 1), int(y + r + 2)
        if xb < 0 or yb < 0 or xa >= W or ya >= H: continue
        xa, ya = max(xa, 0), max(ya, 0); xb, yb = min(xb, W), min(yb, H)
        yy, xx = np.mgrid[ya:yb, xa:xb]
        d = np.sqrt((xx + 0.5 - x) ** 2 + (yy + 0.5 - y) ** 2)
        cov = np.clip(r + 0.5 - d, 0, 1) * alpha
        sub = img[ya:yb, xa:xb]
        na = cov + sub[..., 3] * (1 - cov)
        k = np.where(na > 0, cov / np.maximum(na, 1e-6), 0)
        for c in range(3): sub[..., c] += (col[c] - sub[..., c]) * k
        sub[..., 3] = na


# tuft: umbrella-pine needles, long (10-15 cm) in dense brushes at the twig ends, fanned upwards
S = 512
img = np.zeros((S, S, 4))
stroke(img, S * 0.5, S * 0.98, S * 0.5, S * 0.55, 9, 5, (0.30, 0.22, 0.14))
for brush in range(5):
    bx = S * 0.5 + rng.uniform(-60, 60); by = S * (0.62 - 0.08 * brush) + rng.uniform(-15, 15)
    if brush: stroke(img, S * 0.5, S * 0.7, bx, by, 5, 3, (0.30, 0.22, 0.14))
    for k in range(170):
        a = math.radians(rng.uniform(-80, 80) * (0.75 if k % 3 else 1.0))
        ln = S * rng.uniform(0.22, 0.42)
        bend = rng.uniform(-0.25, 0.25)
        x0, y0 = bx, by; segs = 6
        shade = rng.uniform(0.55, 1.05); tip = rng.uniform(0, 1)
        base = np.array([0.05, 0.12, 0.04]) * shade; lite = np.array([0.12, 0.22, 0.07]) * shade
        for sgi in range(segs):
            t0, t1 = sgi / segs, (sgi + 1) / segs
            a0, a1 = a + bend * t0, a + bend * t1
            xa = bx + math.sin(a0) * ln * t0; ya = by - math.cos(a0) * ln * t0
            xb = bx + math.sin(a1) * ln * t1; yb = by - math.cos(a1) * ln * t1
            col = base + (lite - base) * (t1 * (0.6 + 0.4 * tip))
            stroke(img, xa, ya, xb, yb, 2.2 * (1 - 0.6 * t0), 2.2 * (1 - 0.6 * t1), col)
tuft = np.zeros((S, S, 4), np.uint8)
tuft[..., :3] = np.clip(np.power(np.clip(img[..., :3], 0, 1), 1 / 2.2) * 255, 0, 255)
tuft[..., 3] = np.clip(img[..., 3] * 255, 0, 255)
save("tuft", tuft)

# frond: a pinnate palm leaf (date palm / Canary palm), base at the bottom, tip at the top: the rachis up the middle,
# leaflets both sides angled towards the tip, longest in the middle third, a few missing or split
W2, H2 = 256, 1024
img = np.zeros((H2, W2, 4))
stroke(img, W2 * 0.5, H2 * 0.995, W2 * 0.5, H2 * 0.01, 7, 1.5, (0.36, 0.33, 0.18))
n = 120
for k in range(n):
    t = 0.08 + 0.9 * k / n
    y = H2 * (1 - t)
    ln = W2 * 0.5 * (math.sin(math.pi * min(1, t * 1.1)) ** 0.7) * rng.uniform(0.8, 1.0)
    for side in (-1, 1):
        if rng.uniform() < 0.06: continue
        ang = math.radians(rng.uniform(28, 42))
        x1 = W2 * 0.5 + side * ln * math.cos(ang) * 0.98; y1 = y - ln * math.sin(ang)
        sh = rng.uniform(0.6, 1.1)
        col = np.array([0.08, 0.16, 0.05]) * sh if rng.uniform() > 0.08 else np.array([0.30, 0.28, 0.12]) * sh
        stroke(img, W2 * 0.5, y, x1, y1, 7.0, 2.0, col)
frond = np.zeros((H2, W2, 4), np.uint8)
frond[..., :3] = np.clip(np.power(np.clip(img[..., :3], 0, 1), 1 / 2.2) * 255, 0, 255)
frond[..., 3] = np.clip(img[..., 3] * 255, 0, 255)
save("frond", frond)

for b in ("oak_color_1k.jpg", "pine_color_1k.jpg"):
    Image.open(os.path.join(SRC, b)).convert("RGB").save(os.path.join(OUT, "bark_" + b.split("_")[0] + ".png"))
print("textures:", sorted(os.listdir(OUT)))
