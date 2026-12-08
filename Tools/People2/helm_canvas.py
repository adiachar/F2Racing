# helm_canvas.py — the paint canvas of the helmet designs (Tools/People2/helmets.py bakes them into people2_helm.png).
#
# A helmet livery is drawn once, flat, the way a real helmet painter works from a side view: the canvas is an
# AZIMUTHAL EQUIDISTANT map of the shell seen from the right ear. Plane position (a, b) = rho * (cos phi, sin phi), where
# rho = the angle from the ear (the helmet's +x axis), phi = atan2(up, forward) round the ear. So a = forward (the visor
# is on the right), b = up, 1 unit = 1 radian = ~15 cm of shell; the crown, the chin line, the back and the front all
# lie on the circle rho = pi/2, where the right side meets the left. The left side is the mirror image (same canvas),
# so a stripe over the top continues down the other cheek with no seam. Text and logos ("items") are drawn flipped on
# the left canvas so they read the right way round from that side too.
#
# Paint = weights of the four palette colours (0 base shell, 1..3 the accents) + an ink layer (white / black, any opacity:
# partial opacity gives tone-on-tone pin-lines and shading). The bake turns a canvas into one design cell.
import os, math
import numpy as np
import cv2
from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, '..', '..'))
K = 400.0                     # canvas px per radian
RMAX = 1.70                   # canvas radius (rad); the seam circle is pi/2
N = int(round(2 * RMAX * K))
SS = 3                        # supersampling of the shapes
LOGOS = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'helm_logos')   # the team badges and wordmarks at 4x (Tools/Logos/gen.py --hires; Dec 2026 invented teams) + the player's badge

_AB = None


def grid():
    global _AB
    if _AB is None:
        ys, xs = np.mgrid[0:N, 0:N].astype(np.float32)
        _AB = ((xs + 0.5 - N / 2) / K, (N / 2 - (ys + 0.5)) / K)
    return _AB


def px(a, b):
    return N / 2 + a * K, N / 2 - b * K


def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


# ------------------------------------------------------------------------------------------------ shapes -> masks
def _fill(polys, holes=()):
    m = np.zeros((N * SS, N * SS), np.uint8)
    for p in polys:
        a = np.array([[(N / 2 + x * K) * SS, (N / 2 - y * K) * SS] for x, y in p])
        cv2.fillPoly(m, [np.round(a).astype(np.int32)], 255)
    for p in holes:
        a = np.array([[(N / 2 + x * K) * SS, (N / 2 - y * K) * SS] for x, y in p])
        cv2.fillPoly(m, [np.round(a).astype(np.int32)], 0)
    return cv2.resize(m, (N, N), interpolation=cv2.INTER_AREA).astype(np.float32) / 255.0


def poly(pts):
    return _fill([pts])


def curve(pts, closed=False, n=240, k=3):
    """a smooth spline through the points (plane coords) -> dense polyline"""
    from scipy.interpolate import splprep, splev
    p = np.array(pts, float)
    if closed: p = np.vstack([p, p[:1]])
    kk = min(k, len(p) - 1)
    tck, _ = splprep([p[:, 0], p[:, 1]], s=0, k=kk, per=1 if closed else 0)
    u = np.linspace(0, 1, n)
    x, y = splev(u, tck)
    return list(zip(x, y))


def stroke(pts, w, cap=True):
    """a line of width w (rad) along the polyline"""
    m = np.zeros((N * SS, N * SS), np.uint8)
    a = np.array([[(N / 2 + x * K) * SS, (N / 2 - y * K) * SS] for x, y in pts])
    cv2.polylines(m, [np.round(a).astype(np.int32)], False, 255, max(1, int(round(w * K * SS))), cv2.LINE_AA)
    return cv2.resize(m, (N, N), interpolation=cv2.INTER_AREA).astype(np.float32) / 255.0


def disc(a, b, r):
    A, B = grid()
    return np.clip(0.5 - (np.hypot(A - a, B - b) - r) * K, 0, 1)


def ring(a, b, r0, r1):
    A, B = grid(); d = np.hypot(A - a, B - b)
    return np.clip(0.5 - (d - r1) * K, 0, 1) * np.clip(0.5 + (d - r0) * K, 0, 1)


def below(fn, soft=1.0):
    """everything under the curve b = fn(a)"""
    A, B = grid()
    return np.clip(0.5 - (B - fn(A)) * K / soft, 0, 1)


def above(fn, soft=1.0):
    return 1.0 - below(fn, soft)


def sdf(m):
    """signed distance (rad, + outside) of a mask's 0.5 contour"""
    b = (m > 0.5).astype(np.uint8)
    out = cv2.distanceTransform(1 - b, cv2.DIST_L2, 5)
    inn = cv2.distanceTransform(b, cv2.DIST_L2, 5)
    return (out - inn).astype(np.float32) / K


def grow(m, d):
    """the mask grown by d rad (shrunk if negative), with a clean edge"""
    return np.clip(0.5 - (sdf(m) - d) * K, 0, 1)


def edge(m, w, inside=False, off=0.0):
    """a line of width w along the mask's edge (outside it, or inside); off = gap from the edge"""
    if inside: return np.clip(m * (1 - grow(m, -off - w)) - 0 * m, 0, 1) * grow(m, -off)
    return grow(m, off + w) * (1 - grow(m, off))


def lerp_mask(a, b, t):
    return a * (1 - t) + b * t


# ------------------------------------------------------------------------------------------------ items (text, logos)
_font_cache = {}


def font(path, size):
    k = (path, size)
    if k not in _font_cache: _font_cache[k] = ImageFont.truetype(path, size)
    return _font_cache[k]


def text_mask(txt, fontpath, size=256, track=0.0, skew=0.0, axes=None):
    """white text on black as a uint8 array, tightly cropped"""
    f = font(fontpath, size)
    if axes:
        try:
            ax = f.get_variation_axes(); vals = []
            for a_ in ax:
                n = (a_['name'] if isinstance(a_['name'], str) else a_['name'].decode()).lower()
                tag = 'wght' if n.startswith('weight') else 'wdth' if n.startswith('width') else n[:4]
                vals.append(min(max(axes.get(tag, a_['default']), a_['minimum']), a_['maximum']))
            f.set_variation_by_axes(vals)
        except Exception: pass
    xs = []; x = 0
    for c in txt: xs.append(x); x += f.getlength(c) + track * size
    W = int(x + size); Hh = int(size * 1.6)
    im = Image.new('L', (W, Hh), 0); dr = ImageDraw.Draw(im)
    for c, xx in zip(txt, xs): dr.text((xx + size * 0.2, size * 0.2), c, font=f, fill=255)
    a = np.asarray(im)
    if skew:
        t = math.tan(math.radians(-skew)); M = np.float32([[1, t, -t * Hh / 2], [0, 1, 0]])
        a = cv2.warpAffine(a, M, (W, Hh), flags=cv2.INTER_CUBIC)
    return crop(a)


def crop(a):
    ys, xs = np.where(a > 8)
    if len(xs) == 0: return a
    return a[ys.min():ys.max() + 1, xs.min():xs.max() + 1]


def place(img, a, b, h, ang=0.0, flip=True, span=None):
    """an item (uint8 mask) of height h rad (or total width `span`) centred at plane (a, b), turned ang degrees (ccw).
    returns the (right, left) canvas masks; the left one is mirrored in place so that text reads the right way round
    from the left (flip=False for emblems that should keep facing forward on both sides)"""
    ih, iw = img.shape[:2]
    sc = (span * K / iw) if span else (h * K / ih)
    nw, nh = max(2, int(round(iw * sc))), max(2, int(round(ih * sc)))
    it = cv2.resize(img, (nw, nh), interpolation=cv2.INTER_AREA if sc < 1 else cv2.INTER_CUBIC).astype(np.float32) / 255.0
    pad = int(0.6 * math.hypot(nw, nh)) + 4
    it = np.pad(it, ((pad, pad), (pad, pad)))
    hh, ww = it.shape
    M = cv2.getRotationMatrix2D((ww / 2, hh / 2), ang, 1.0)
    it = cv2.warpAffine(it, M, (ww, hh), flags=cv2.INTER_LINEAR)
    cx, cy = px(a, b)
    outs = []
    for side in (0, 1):
        src = it if (side == 0 or not flip) else it[:, ::-1]
        m = np.zeros((N, N), np.float32)
        x0 = int(round(cx - ww / 2)); y0 = int(round(cy - hh / 2))
        sx0, sy0 = max(0, -x0), max(0, -y0)
        dx0, dy0 = max(0, x0), max(0, y0)
        w_ = min(ww - sx0, N - dx0); h_ = min(hh - sy0, N - dy0)
        if w_ > 0 and h_ > 0: m[dy0:dy0 + h_, dx0:dx0 + w_] = src[sy0:sy0 + h_, sx0:sx0 + w_]
        outs.append(m)
    return outs[0], outs[1]


# ------------------------------------------------------------------------------------------------ the sponsor art
_sponsor_mod = None
SPONSOR_NAMES = None


def sponsors():
    """the 32 invented sponsors of the cars (Tools/CarDecals/make_decals.py) at 4x the car atlas' size: name -> uint8 mask"""
    global _sponsor_mod, SPONSOR_NAMES
    if _sponsor_mod is not None: return _sponsor_mod
    import sys
    sys.path.insert(0, os.path.join(REPO, 'Tools', 'CarDecals'))
    import make_decals as md
    md.CW, md.CH = 1024, 256
    out = {}
    for sp in md.SPONSORS:
        out[sp[0]] = crop(np.asarray(md.draw_word(*sp)))
    _sponsor_mod = out
    return out


TEAM_FILES = ['tavrin', 'kovari', 'ostrel', 'brevane', 'maldris', 'ixion', 'lorken', 'eskar', 'sandrel', 'verrick', 'auriel']


def team_wordmark(t):
    a = np.asarray(Image.open(os.path.join(LOGOS, '%02d_%s_wordmark.png' % (t, TEAM_FILES[t]))).split()[3])
    return crop(a)


def team_badge(t):
    a = np.asarray(Image.open(os.path.join(LOGOS, '%02d_%s_badge.png' % (t, TEAM_FILES[t]))).split()[3])
    return crop(a)


def player_badge():
    a = np.asarray(Image.open(os.path.join(LOGOS, '11_player_badge.png')).split()[3])
    return crop(a)


# ------------------------------------------------------------------------------------------------ the canvas
class Design:
    """two canvases (right, left): weights w[0..3] (0 = base) and the ink layers (white, black)"""
    def __init__(self):
        self.w = [np.zeros((4, N, N), np.float32) for _ in range(2)]
        for s in (0, 1): self.w[s][0] = 1.0
        self.white = [np.zeros((N, N), np.float32) for _ in range(2)]
        self.black = [np.zeros((N, N), np.float32) for _ in range(2)]

    # a mask shared by both sides (m) or (right, left) masks
    def _each(self, m):
        return (m, m) if isinstance(m, np.ndarray) else m

    def paint(self, m, cid, op=1.0):
        """cid 0 = base, 1..3 accents; covers the ink under it"""
        for s, mm in enumerate(self._each(m)):
            mm = mm * op
            w = self.w[s]
            w *= (1 - mm)[None]
            w[cid] += mm
            self.white[s] *= (1 - mm); self.black[s] *= (1 - mm)

    def ink(self, m, kind, op=1.0):
        """kind 'w' or 'k': light / dark ink at opacity op (partial opacity = tone on tone)"""
        for s, mm in enumerate(self._each(m)):
            mm = mm * op
            if kind == 'w':
                self.white[s] = self.white[s] * (1 - mm) + mm; self.black[s] *= (1 - mm)
            else:
                self.black[s] = self.black[s] * (1 - mm) + mm; self.white[s] *= (1 - mm)

    def shade(self, m, op, kind='k'):
        """darken (or lighten) under mask m by op without hiding the paint: ink added on top at low opacity"""
        for s, mm in enumerate(self._each(m)):
            mm = mm * op
            if kind == 'k':
                self.black[s] = np.clip(self.black[s] + mm * (1 - self.white[s]) * (1 - self.black[s]), 0, 1)
            else:
                self.white[s] = np.clip(self.white[s] + mm * (1 - self.black[s]) * (1 - self.white[s]), 0, 1)

    def result(self):
        """per side: float32 (N, N, 4): w1, w2, w3, signed ink (0.5 none, 0 black, 1 white)"""
        out = []
        for s in (0, 1):
            r = np.zeros((N, N, 4), np.float32)
            r[..., 0:3] = np.clip(self.w[s][1:4].transpose(1, 2, 0), 0, 1)
            r[..., 3] = 0.5 + 0.5 * (self.white[s] - self.black[s])
            out.append(r)
        return out
