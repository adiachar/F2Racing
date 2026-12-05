#!/usr/bin/env python3
"""Solid tree cores: Resources/Textures/treecores.bytes from treecards.bytes (Tools/Trees/README.md, "Cores").

For every card of the atlas (16 cells of 512 x 512) and both card sets (the whole cell, and the crown alone from
EnvTex.CrownFrom up: scrub), one six-cornered polygon that lies inside the card's solid leaves on every mip level the
game draws it with (0 .. M1 = 4, from up close to ~11 texels per pixel): the alpha of each level as the game makes
it (EnvTex.Foliage: box filter, then the per-cell coverage remap), solid where the alpha test keeps every sample
whatever the bilinear read blends in (see solid()). Small enclosed pinholes of the smaller levels (HOLE; any size in
the forest-edge bands) are kept inside; on the full-size level 0 (the trees up close) none are, so a near tree's
gaps still show what is behind it. TreeCores.cs draws that
polygon (depth and the crowns' shade colour) before the alpha-tested cards, so the GPU skips what is hidden behind a
tree's solid middle; the picture stays the alpha card's.

Polygon: y-monotone, three levels (foot, middle, top) with a left and a right corner on each; per level the
corners as far out as the mask allows (brute force over the levels, best straight sides between them). Corners in
cell units (0..1 across, 0..1 up from the cell's foot), order: left-foot, right-foot, right-mid, right-top,
left-top, left-mid. A card whose best polygon is under MIN_AREA of the cell gets none (all zero).

Output "F2CO", uint32 version 2 (1: mips 1-4 only), uint32 length of treecards' alpha PNG, uint32 FNV-1a of every 61st byte of it
(the game checks both: cores belong to that atlas), then 16 cards x 2 sets x 6 corners x (x, y) float32.

python3 -I Tools/Trees/cores.py Assets/Resources/Textures/treecards.bytes Assets/Resources/Textures/treecores.bytes
"""
import io, struct, sys
import numpy as np
from PIL import Image
from scipy import ndimage

CN, CELLS = 512, 16
CROWN_FROM = 0.26                       # EnvTex.CrownFrom
M0, M1, MARGIN = 1, 4, 0.04             # fitting grid level (256 rows a cell) .. coarsest level; alpha margin (compression)
HOLE = 12                               # enclosed pinholes kept inside (texels of their level)
BANDS = (6, 7)                          # Grove, Grove2: every enclosed gap kept inside (deeper forest stands behind a band)
STEP = 4                                # level grid (rows of the 256-row grid)
MIN_AREA = 0.02                         # of the cell

def read_cards(path):
    d = open(path, 'rb').read()
    assert d[:4] == b'F2TC', 'not a treecards file'
    o = 4; n = struct.unpack('<I', d[o:o + 4])[0]; o += 4 + n
    n = struct.unpack('<I', d[o:o + 4])[0]; o += 4
    png = d[o:o + n]
    o2 = 8 + struct.unpack('<I', d[4:8])[0]
    jpg = d[8:o2]
    a = np.asarray(Image.open(io.BytesIO(png)).convert('L')).astype(np.float64) / 255.0
    rgb = np.asarray(Image.open(io.BytesIO(jpg)).convert('RGB')).astype(np.float64) / 255.0
    rgb = np.where(rgb <= 0.04045, rgb / 12.92, ((rgb + 0.055) / 1.055) ** 2.4)   # linear, as EnvTex.LoadCards
    lum = rgb @ np.array([0.3, 0.59, 0.11])
    return png, a[::-1].copy(), lum[::-1].copy()   # row 0 = the atlas's bottom (Unity's texel order)

def fnv(png):
    h = 0x811C9DC5
    for b in png[::61]: h = ((h ^ b) * 0x01000193) & 0xFFFFFFFF
    return h

def down(x): return (x[0::2, 0::2] + x[1::2, 0::2] + x[0::2, 1::2] + x[1::2, 1::2]) / 4.0
def levels(c, l):
    cov = (c >= 0.5).mean()
    out, a, lums = [c], c, [l]
    while a.shape[0] > 16:
        na = down(a); lums.append(down(l * a) / np.maximum(na, 1e-3)); l = lums[-1]; a = na; out.append(a)   # colour by coverage
    rem = [out[0]]
    for a in out[1:]:
        s = np.sort(a.ravel()); n = s.size
        t = np.clip(s[np.clip(n - int(round(cov * n)), 0, n - 1)], 0.03, 0.97)
        rem.append(np.where(a < t, a * 0.5 / t, 0.5 + (a - t) * 0.5 / (1.0 - t)))
    return rem, lums

def solid(c, l, hole=HOLE, band=False):
    rem, lums = levels(c, l); m = None
    for k in range(0, M1 + 1):
        # the alpha test keeps every MSAA sample (Foliage.cginc FoliageFragHi: alpha to coverage, a one-pixel ramp of
        # fwidth round the cut-off, the cut raised up to 0.71 on the dark texels at mid distance) wherever the lowest
        # texel the bilinear read can blend in is over the highest cut-off there plus half the steepest step, with a
        # margin for the texture compression
        a = rem[k]; lum = np.clip(lums[k] * 4.0, 0.0, 1.0)
        cut = 0.5 + np.maximum(0.62 - lum, 0.0) * 0.34
        g = np.abs(np.diff(a, axis=0, append=a[-1:])) + np.abs(np.diff(a, axis=1, append=a[:, -1:]))
        lo = ndimage.minimum_filter(a, size=3, mode='constant', cval=0.0)
        s = lo >= ndimage.maximum_filter(cut, size=3) + 0.5 * ndimage.maximum_filter(g, size=3) + MARGIN
        # pinholes (enclosed, at most HOLE texels of this level; any size in the forest-edge bands): kept inside the core. There the alpha test may leave
        # a sample of a pixel uncovered at worst (a dark gap in the crown's middle); TreeCores' depth pass paints the
        # crowns' shade colour under it, so nothing behind the tree shows through it either way
        # (level 0, the trees up close: no pinholes kept, except in the bands)
        if k > 0 or band:
            holes = ndimage.binary_fill_holes(s) & ~s
            lab, n = ndimage.label(holes)
            if n:
                size = ndimage.sum(holes, lab, range(1, n + 1))
                s |= np.isin(lab, 1 + np.where(size <= hole)[0])
        if k < M0: up = s[0::2, 0::2] & s[1::2, 0::2] & s[0::2, 1::2] & s[1::2, 1::2]   # level 0 -> the grid: all four
        else: up = np.kron(s, np.ones((2 ** (k - M0), 2 ** (k - M0)), bool))          # on the level-M0 grid (256 rows)
        m = up if m is None else (m & up)
    return m

def bounds(m, y_from):
    n = m.shape[0]; L = np.full(n, np.nan); R = np.full(n, np.nan)
    for y in range(y_from, n):
        r = m[y]
        if not r.any(): continue
        d = np.diff(np.concatenate([[0], r.astype(np.int8), [0]])); st = np.where(d == 1)[0]; en = np.where(d == -1)[0]
        i = int(np.argmax(en - st)); L[y] = st[i]; R[y] = en[i]
    # at the row boundary Y (between rows Y-1 and Y) the polygon must sit inside both rows' runs
    Lb = np.full(n + 1, np.nan); Rb = np.full(n + 1, np.nan)
    for Y in range(n + 1):
        lo = [L[y] for y in (Y - 1, Y) if 0 <= y < n]; hi = [R[y] for y in (Y - 1, Y) if 0 <= y < n]
        if any(np.isnan(lo)) or any(np.isnan(hi)): continue
        Lb[Y] = max(lo); Rb[Y] = min(hi)
    return Lb, Rb

def side(B, Yb, Ym, Yt):
    """least integral of a two-piece line x(Y) >= B(Y) over [Yb, Yt], knots at Yb, Ym, Yt: (integral, (a, c, e))"""
    c = np.arange(B[Ym], B[Ym] + 260.0, 2.0)
    Y1 = np.arange(Yb, Ym); s = (Y1 - Yb) / (Ym - Yb)
    a = ((B[Y1][None, :] - c[:, None] * s[None, :]) / (1.0 - s[None, :])).max(axis=1)
    Y2 = np.arange(Ym + 1, Yt + 1); s2 = (Y2 - Ym) / (Yt - Ym)
    e = ((B[Y2][None, :] - c[:, None] * (1.0 - s2[None, :])) / s2[None, :]).max(axis=1)
    v = (a + c) * 0.5 * (Ym - Yb) + (c + e) * 0.5 * (Yt - Ym)
    i = int(np.argmin(v)); return v[i], (a[i], c[i], e[i])

def fit(m, y_from):
    Lb, Rb = bounds(m, y_from)
    ok = ~np.isnan(Lb); n = m.shape[0]
    best = (0.0, None)
    Ys = [Y for Y in range(y_from, n + 1, STEP) if ok[Y]]
    for i0, Yb in enumerate(Ys):
        for Yt in Ys[i0 + 2:]:
            if not ok[Yb:Yt + 1].all(): break           # (a gap: no taller polygon from Yb either)
            for Ym in Ys[i0 + 1:]:
                if Ym >= Yt: break
                lv, lp = side(Lb, Yb, Ym, Yt)
                rv, rp = side(-Rb, Yb, Ym, Yt)
                if any(-r <= l + 1.0 for l, r in zip(lp, rp)): continue
                area = -rv - lv
                if area > best[0]: best = (area, (Yb, Ym, Yt, lp, tuple(-x for x in rp)))
    return best

def main():
    src, dst = sys.argv[1], sys.argv[2]
    png, A, LUM = read_cards(src)
    W = A.shape[1] // CN
    out = np.zeros((CELLS, 2, 6, 2), np.float32)
    slot_of = [4, 5, 6, 7, 2, 3, 0, 1, 8, 9, 10, 11, 12, 13, 14, 15]   # EnvTex.SlotOf
    g = CN // 2 ** M0                                                 # grid rows per cell (256)
    for card in range(CELLS):
        s = slot_of[card]; x0 = (s % W) * CN; y0 = (s // W) * CN
        c = A[y0:y0 + CN, x0:x0 + CN]
        kept = (c >= 0.5).sum()
        if kept < 100: continue
        m = solid(c, LUM[y0:y0 + CN, x0:x0 + CN], 10 ** 9 if card in BANDS else HOLE, card in BANDS)
        for crown in (0, 1):
            y_from = int(np.ceil(CROWN_FROM * g)) if crown else 0
            area, p = fit(m, y_from)
            if p is None or area / (g * g) < MIN_AREA:
                print(f"card {card:2d} {'crown' if crown else 'whole'}: none"); continue
            Yb, Ym, Yt, lp, rp = p
            pts = [(lp[0], Yb), (rp[0], Yb), (rp[1], Ym), (rp[2], Yt), (lp[2], Yt), (lp[1], Ym)]
            out[card, crown] = np.array([(x / g, y / g) for x, y in pts], np.float32)
            print(f"card {card:2d} {'crown' if crown else 'whole'}: {area / kept * (2 ** M0) ** 2 * 100:5.1f}% of the kept leaves, "
                  f"{area / (g * g) * 100:4.1f}% of the cell", flush=True)
    with open(dst, 'wb') as f:
        f.write(b'F2CO'); f.write(struct.pack('<III', 2, len(png), fnv(png))); f.write(out.tobytes())

if __name__ == '__main__':
    main()
