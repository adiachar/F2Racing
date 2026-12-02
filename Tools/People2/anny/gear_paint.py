# gear_paint.py — the driver's boots and gloves painted through their UVs from designs defined in 3D (Adi's
# reference): red boots with a black sole, white laces criss-crossed over a dark red tongue, a padded ankle strap edged
# white with the race number on it, three white stripes sweeping along each side and a small white word; red gloves
# with black palms and fingertips, a red cuff with a white edge and a small crest on the back of the cuff.
# Invented marks only. Anny frame (z up, front -y, metres; +x = the driver's left).
#   python3 gear_paint.py <in_dir: boots_lod1.obj, gloves_lod1.obj, anny_adi.npz> <out_dir> [R=1024]
import sys, os
import numpy as np, cv2
from PIL import Image, ImageDraw, ImageFont
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from posmap import posmap, bleed
import decals

IN, OUT = sys.argv[1], sys.argv[2]; R = int(sys.argv[3]) if len(sys.argv) > 3 else 1024
RED = np.array([148, 40, 46]) / 255.0; DRED = np.array([120, 12, 18]) / 255.0; WHITE = np.array([238, 238, 234]) / 255.0
BLACK = np.array([22, 22, 24]) / 255.0; GREY = np.array([70, 70, 74]) / 255.0
A = np.load(f'{IN}/anny_adi.npz', allow_pickle=True); J = {n: A['h'][i] for i, n in enumerate(A['names'])}
JT = {n: A['t'][i] for i, n in enumerate(A['names'])}
PX = 0.0005   # antialias ramp (m) ~ a texel


def nz(v): return v / np.linalg.norm(v, axis=-1, keepdims=True)
def band(d, half): return np.clip((half - np.abs(d)) / PX + 0.5, 0, 1)
def step(d): return np.clip(d / PX + 0.5, 0, 1)


def stamp(P, sel, img, c, e1, e2, w):
    """a sticker (RGBA PIL) projected along e1 x e2 onto the points P[sel] round centre c, width w: returns rgb, alpha"""
    a = np.asarray(img, np.float32) / 255.0; h = w * img.height / img.width
    u = ((P - c) @ e1) / w + 0.5; v = 0.5 - ((P - c) @ e2) / h
    ok = sel & (u >= 0) & (u < 1) & (v >= 0) & (v < 1)
    out = np.zeros((len(P), 4), np.float32)
    xs = (u[ok] * (a.shape[1] - 1)).astype(np.float32); ys = (v[ok] * (a.shape[0] - 1)).astype(np.float32)
    for k in range(4): out[ok, k] = cv2.remap(a[..., k], xs[None], ys[None], cv2.INTER_LINEAR)[0]
    return out[:, :3], out[:, 3]


def paint_boots():
    POS, NRM, M = posmap(f'{IN}/boots_lod1.obj', 2 * R)
    P = POS[M].astype(float); N = NRM[M].astype(float); col = np.tile(RED, (len(P), 1))
    def put(w, c):
        nonlocal col; col = col * (1 - w[:, None]) + np.asarray(c)[None] * w[:, None]
    zmin, zmax = P[:, 2].min(), P[:, 2].max()
    for s in (1.0, -1.0):
        sd = 'l' if s > 0 else 'r'; sel = (P[:, 0] * s) > 0
        heel = J['foot_' + sd]; ball = J['ball_' + sd]; toe = JT['ball_' + sd]
        fwd = ball - heel; fwd[2] = 0; fwd = nz(fwd); up = np.array([0, 0, 1.0]); lat = np.cross(fwd, up) * -s   # lat: outward
        lat = lat if lat[0] * s > 0 else -lat
        Pb = P[sel]; Nb = N[sel]
        cx = np.median(Pb @ lat)                        # the boot's centre line (lateral)
        f = (Pb - heel) @ fwd; l = Pb @ lat - cx; z = Pb[:, 2]
        cb = col[sel]
        def putb(w, c):
            nonlocal cb; cb = cb * (1 - w[:, None]) + np.asarray(c)[None] * w[:, None]
        # sole and the rand round it
        putb(step((zmin + 0.016) - z), BLACK)
        # tongue and laces: the top of the foot, from the ankle front to the toe box
        top = (Nb @ nz(up * 0.8 + fwd * 0.6) > 0.35)
        ff0, ff1 = 0.045, 0.125
        zone = top & (np.abs(l) < 0.017) & (f > ff0) & (f < ff1) & (z > zmin + 0.03)
        putb(zone * step(0.017 - np.abs(l)), DRED)
        pitch = 0.016; q1 = (f - ff0 + np.abs(l) * 0.75) / pitch; q2 = (f - ff0 - np.abs(l) * 0.75) / pitch
        lace = zone * np.maximum(band((q1 - np.round(q1)) * pitch * 0.8, 0.0014), band((q2 - np.round(q2)) * pitch * 0.8, 0.0014)) * (np.abs(l) < 0.0135)
        putb(lace, WHITE)
        eyel = zone * band(np.abs(l) - 0.0155, 0.0012)
        putb(eyel, GREY)
        # the ankle strap: a band round the top with white edges
        zt = z.max(); s0, s1 = zt - 0.034, zt - 0.010
        strap = step(z - s0) * step(s1 - z)
        putb(strap, RED * 0.92)
        # the ankle strap seen under the trouser hem: a padded band round the ankle with dark edges (the number on it)
        # (Adi: "the pant bottom or the shoe top has a stripe": a clear darker band right under the hem, dark seams and a
        #  white stitch line along both edges, as on the reference)
        a0, a1 = zmin + 0.068, zmin + 0.099
        nz_ = ~(zone | (top & (np.abs(l) < 0.02) & (f > ff0 - 0.01)))
        putb(step(z - a0) * step(a1 - z) * nz_, RED * 0.72)
        putb((band(z - a0, 0.0012) + band(z - a1, 0.0012)) * nz_, DRED * 0.45)
        putb((band(z - (a0 + 0.0032), 0.0006) + band(z - (a1 - 0.0032), 0.0006)) * nz_, WHITE * 0.92)
        putb(band(z - (zt - 0.002), 0.002), BLACK)        # the padded collar's dark lining at the very top
        # side stripes: three sweeping white lines, both sides of the boot
        side = np.abs(Nb @ lat) > 0.45
        for k in range(3):
            zc = zmin + 0.026 + k * 0.0075 + 0.10 * np.clip(f - 0.02, 0, 0.12) ** 1.0 * 0.35
            seg = (f > -0.01 + k * 0.006) & (f < 0.11 - k * 0.012)
            putb(side * seg * band(z - zc, 0.0019), WHITE)
        col[sel] = cb
        # the race number on the outer ankle (on the strap) and a word on the outside of the foot
        outer = sel & (P @ lat - cx > 0.01) & (N @ lat > 0.3)
        e2 = up; e1 = nz(np.cross(up, lat))           # reads left to right seen from outside the foot
        num = decals.text_img('19', decals.FBK, (240, 240, 236), H=200, pad=0.1)
        c = heel + lat * 0.0; zc = zmin + 0.0835
        cpt = P[outer][np.argmin(np.abs(P[outer][:, 2] - zc) + np.abs((P[outer] - heel) @ fwd + 0.015))]
        rgb, a = stamp(P, outer, num, cpt, e1, e2, 0.018); col = col * (1 - a[:, None]) + rgb * a[:, None]
        word = decals.text_img('KORSA', decals.FBI, (240, 240, 236), H=200, pad=0.1)
        cpt = P[outer][np.argmin(np.abs(P[outer][:, 2] - (zmin + 0.047)) + np.abs((P[outer] - heel) @ fwd - 0.04))]
        rgb, a = stamp(P, outer, word, cpt, e1, e2, 0.032); col = col * (1 - a[:, None]) + rgb * a[:, None]
    return POS, M, col


def paint_gloves():
    POS, NRM, M = posmap(f'{IN}/gloves_lod1.obj', R)
    P = POS[M].astype(float); N = NRM[M].astype(float); col = np.tile(RED, (len(P), 1))
    for s in (1.0, -1.0):
        sd = 'l' if s > 0 else 'r'; sel = (P[:, 0] * s) > 0
        H0 = J['hand_' + sd]; fwd = nz(J['middle_01_' + sd] - H0); across = nz(J['index_01_' + sd] - J['pinky_01_' + sd])
        palm = nz(np.cross(fwd, across))
        if (J['thumb_03_' + sd] - H0) @ palm < 0: palm = -palm
        Pg = P[sel]; Ng = N[sel]; f = (Pg - H0) @ fwd
        cg = col[sel]
        def putg(w, c):
            nonlocal cg; cg = cg * (1 - w[:, None]) + np.asarray(c)[None] * w[:, None]
        # palm and the palm side of the fingers / thumb: black
        pd = Ng @ palm
        putg(np.clip((pd - 0.15) / 0.2, 0, 1) * step(f + 0.02), BLACK)
        # fingertips: the last phalanx of every finger and the thumb
        for fn in ('index', 'middle', 'ring', 'pinky', 'thumb'):
            a3 = J[f'{fn}_03_{sd}']; b3 = JT[f'{fn}_03_{sd}']; ax = nz(b3 - a3)
            t = (Pg - a3) @ ax; dr = np.linalg.norm((Pg - a3) - np.outer(t, ax), axis=1)
            putg(step(t + 0.002) * (dr < 0.02) * (np.linalg.norm(Pg - a3, axis=1) < 0.05), BLACK)
        # cuff: the gauntlet over the wrist: a white edge at its open end, a dark seam where it meets the hand
        fmin = f.min()
        putg(band(f - (fmin + 0.004), 0.0025), WHITE)
        putg(band(f - (-0.02), 0.0008) * (pd < 0.2), DRED)
        col[sel] = cg
        # a small crest on the back of the cuff
        back = sel & (N @ (-palm) > 0.3)
        c0 = H0 - fwd * 0.035; cpt = P[back][np.argmin(np.linalg.norm(P[back] - c0, axis=1) - ((P[back] - c0) @ -palm) * 0.5)]
        e2 = -fwd; e1 = nz(np.cross(e2, -palm))     # upright with the hand hanging, seen from the back of the hand
        rgb, a = stamp(P, back & (np.linalg.norm(P - cpt, axis=1) < 0.035), decals.shield_logo(400), cpt, e1, e2, 0.022)
        col = col * (1 - a[:, None]) + rgb * a[:, None]
    return POS, M, col


os.makedirs(OUT, exist_ok=True)
for name, fn in (('boots', paint_boots), ('gloves', paint_gloves)):
    POS, M, col = fn()
    img = np.zeros(M.shape + (3,), np.float32); img[M] = np.clip(col, 0, 1); img = bleed(img, M, 6)
    Image.fromarray((img * 255 + 0.5).astype(np.uint8)).save(f'{OUT}/{name}_albedo.png'); print('wrote', name)
