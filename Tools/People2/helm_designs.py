# helm_designs.py — the helmet livery art (see helmets.py / helm_canvas.py). Plane coordinates: a = forward, b = up (rad).
import math
import numpy as np
import helm_canvas as hc
from helm_canvas import *


class Dz:
    def __init__(self, name, cell, free, cols, visor, draw, brow=None):
        self.name, self.cell, self.free, self.cols, self.visor, self.draw, self.brow = name, cell, free, cols, visor, draw, brow


def rgb(h): return tuple(int(h[i:i + 2], 16) / 255.0 for i in (1, 3, 5))


FONT = '/usr/share/fonts/opentype/inter/Inter-Bold.otf'


def draw_grid(cv):
    A, B = grid()
    for k in range(-6, 7):
        v = k * 0.25
        cv.paint(np.clip(0.5 - (np.abs(A - v) - 0.004) * K, 0, 1), 1, 1.0 if k % 2 == 0 else 0.5)
        cv.paint(np.clip(0.5 - (np.abs(B - v) - 0.004) * K, 0, 1), 2, 1.0 if k % 2 == 0 else 0.5)
    cv.paint(ring(0, 0, 1.5708 - 0.008, 1.5708 + 0.008), 3)
    for r in (0.5, 1.0):
        cv.paint(ring(0, 0, r - 0.004, r + 0.004), 3, 0.7)
    # the visor's footprint
    cv.ink(np.clip(0.5 - (np.abs(A) - 0.003) * K, 0, 1), 'k', 0.8)
    cv.ink(np.clip(0.5 - (np.abs(B) - 0.003) * K, 0, 1), 'k', 0.8)
    for a in (-1.0, 0.0, 0.5, 1.0):
        for b in (-1.0, -0.5, 0.0, 0.5, 1.0):
            t = hc.text_mask('%g,%g' % (a, b), FONT, 96)
            m = hc.place(t, a + 0.02, b + 0.05, 0.07)
            cv.ink(m, 'k')
    hc.px
    # the visor
    ap = visor_hull()
    cv.ink(hc.poly(ap), 'k', 0.5)


def visor_hull():
    import cv2 as _cv
    # right half of the visor's vertices in plane coords (measured from the mesh, helmets.py plane_of)
    pts = [(0.289, -0.113), (0.43, -0.235), (0.566, -0.268), (0.846, -0.286), (1.122, -0.315), (1.391, -0.357), (1.523, -0.386),
           (1.571, 0.03), (1.553, 0.239), (1.275, 0.204), (0.995, 0.183), (0.714, 0.171), (0.431, 0.145), (0.289, 0.055), (0.289, -0.057)]
    return pts


DESIGNS = [Dz('grid', 1, True, (rgb('#d8d8dc'),) * 4, (rgb('#303038'),) * 2, draw_grid)]


# ================================================================================================ the kit
from scipy.interpolate import CubicSpline


def crv(knots):
    """a smooth function b = f(a) through (a, b) knots"""
    k = np.array(knots, float)
    cs = CubicSpline(k[:, 0], k[:, 1], bc_type='natural')
    lo, hi = k[0, 0], k[-1, 0]
    return lambda a: cs(np.clip(a, lo, hi))


def line_on(fn, w, a0=-1.7, a1=1.7):
    """a line of width w along b = fn(a)"""
    A, B = grid()
    h = 1e-3
    sl = (fn(A + h) - fn(A - h)) / (2 * h)
    d = np.abs(B - fn(A)) / np.sqrt(1 + sl * sl)
    return np.clip(0.5 - (d - w / 2) * K, 0, 1) * ((A >= a0) & (A <= a1))


def under(fn, soft=1.0):
    A, B = grid()
    h = 1e-3
    sl = (fn(A + h) - fn(A - h)) / (2 * h)
    return np.clip(0.5 - (B - fn(A)) / np.sqrt(1 + sl * sl) * K / soft, 0, 1)


def over(fn, soft=1.0):
    return 1.0 - under(fn, soft)


def between(f_lo, f_hi):
    return under(f_hi) * over(f_lo)


def band_poly(path, w0, w1=None):
    """a tapered brush stroke along a spline through `path` (plane pts): width w0 at the start, w1 at the end"""
    if w1 is None: w1 = w0
    c = np.array(hc.curve(path, n=160))
    d = np.gradient(c, axis=0); d /= np.linalg.norm(d, axis=1, keepdims=True) + 1e-9
    nrm = np.stack([-d[:, 1], d[:, 0]], 1)
    t = np.linspace(0, 1, len(c))[:, None]
    w = (w0 + (w1 - w0) * t) / 2
    left = c + nrm * w; right = c - nrm * w
    return hc.poly([tuple(p) for p in np.vstack([left, right[::-1]])])


def aperture_mask():
    return hc.poly(visor_hull())


def apply_trim(cv, w=0.03):
    """the black rubber seal round the visor (and a thin shadow line outside it)"""
    ap = aperture_mask()
    g = hc.grow(ap, w)
    cv.ink(np.clip(g - ap, 0, 1), 'k', 0.96)


TOPB = crv([(0.3, 0.20), (0.5, 0.30), (0.8, 0.322), (1.0, 0.338), (1.25, 0.395), (1.5, 0.43), (1.7, 0.44)])   # the brow band's upper edge
TOP = crv([(0.29, 0.055), (0.43, 0.145), (0.71, 0.171), (1.0, 0.183), (1.275, 0.204), (1.55, 0.239), (1.7, 0.25)])
BOT = crv([(0.29, -0.113), (0.43, -0.235), (0.85, -0.286), (1.12, -0.315), (1.39, -0.357), (1.57, -0.40), (1.7, -0.41)])


def brow_strip(cv, ink='w', cid=None, op=1.0, gap=0.028, wid=0.0):
    """the sun-strip above the visor: the brow band (the shell's own thin island), TOP + gap .. its upper edge"""
    A, B = grid()
    lo = lambda a: TOP(a) + gap
    hi = lambda a: TOPB(a) - 0.012
    m = between(lo, hi) * (A > 0.30) * (A < 1.75)
    m = m.astype(np.float32)
    if cid is not None: cv.paint(m, cid, op)
    else: cv.ink(m, ink, op)
    return m


def hinge(cv, a=0.20, b=-0.02, cid=2, r=0.062):
    cv.ink(hc.disc(a, b, r * 1.25), 'k', 0.95)
    cv.paint(hc.disc(a, b, r), cid)
    cv.ink(hc.disc(a, b, r * 0.62), 'k', 0.9)
    cv.ink(hc.disc(a, b, r * 0.30), 'w', 0.55)


def vents(cv, b0=-0.66, a0=1.36, rows=3, step=0.075, hh=0.022):
    """the chin-bar air intake, centred on the seam (a = pi/2): a dark housing, a pale frame, black slots"""
    top = b0 + 0.075; bot = b0 - step * (rows - 1) - 0.075
    box = hc.poly([(a0 - 0.04, top - 0.02), (1.75, top - 0.02), (1.75, bot + 0.02), (a0 - 0.04, bot + 0.02), (a0 - 0.065, (top + bot) / 2)])
    cv.ink(hc.edge(box, 0.007, False, 0.0), 'w', 0.30)
    cv.ink(box, 'k', 0.80)
    for i in range(rows):
        b = b0 - i * step
        cv.ink(hc.poly([(a0 + 0.05, b + hh), (1.75, b + hh), (1.75, b - hh), (a0 + 0.05, b - hh), (a0 + 0.03, b)]), 'k', 1.0)


# ------------------------------------------------------------------------------------------------ items
_SP = None


def SP(name):
    global _SP
    if _SP is None:
        import os, pickle
        p = '/tmp/h3/sponsors.pkl'
        if os.path.exists(p): _SP = pickle.load(open(p, 'rb'))
        else:
            _SP = hc.sponsors(); pickle.dump(_SP, open(p, 'wb'))
    return _SP[name]


def put(cv, img, a, b, h=None, ang=0.0, ink='w', cid=None, op=1.0, flip=True, span=None):
    """an item on the canvas: ink 'w' / 'k', or painted in accent cid (0 = base: a knock-out)"""
    m = hc.place(img, a, b, h, ang, flip, span)
    if cid is not None: cv.paint(m, cid, op)
    else: cv.ink(m, ink, op)


def spon(cv, name, a, b, h=0.07, ang=0.0, ink='w', cid=None, op=1.0):
    put(cv, SP(name), a, b, h, ang, ink, cid, op)


def badge(cv, t, a, b, h=0.26, ang=0.0, ink='w', cid=None, op=1.0, flip=False):
    put(cv, hc.team_badge(t), a, b, h, ang, ink, cid, op, flip)


def word(cv, t, a, b, h=0.08, ang=0.0, ink='w', cid=None, op=1.0):
    put(cv, hc.team_wordmark(t), a, b, h, ang, ink, cid, op)


def lines_from(fn, offs, w, cv, kind='k', op=0.3, a0=-1.7, a1=1.7):
    for o in offs:
        cv.ink(line_on(lambda a, o=o: fn(a) + o, w, a0, a1), kind, op)



def plate(cv, a, b, w, h, ang=0.0, cid=0, op=1.0):
    c, s = math.cos(math.radians(ang)), math.sin(math.radians(ang))
    pts = [(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)]
    cv.paint(hc.poly([(a + x * c - y * s, b + x * s + y * c) for x, y in pts]), cid, op)


def outline(cv, m, w=0.012, kind='w', op=0.9, off=0.0):
    cv.ink(hc.edge(m, w, False, off), kind, op)


def pin(cv, m, w=0.007, kind='k', op=0.5, off=0.012, inside=False):
    cv.ink(hc.edge(m, w, inside, off), kind, op)


def finish(cv, strip=None, hinge_cid=2, vent=False, strip_op=0.97):
    apply_trim(cv)
    hinge(cv, cid=hinge_cid)
    if vent: vents(cv)


def strip_text(*a, **k):                           # (the strip's text is painted in the brow cell: BR)
    pass


def lineset(cv, fn, offs, w, kind='k', op=0.3):
    for o in offs: cv.ink(line_on(lambda a, o=o: fn(a) + o, w), kind, op)


def BR(cid=None, ink=None, team=None, name=None, tcid=None, tink='w', sides=(None, None), scid=None, sink=None):
    """the brow strip (the thin uv island above the visor, 20 texels tall; X runs from the wearer's right pivot over the
    front centre (539) to the left): the strip colour, the name at the front, a small sponsor over each cheek"""
    def fn(cp):
        full = cp.rect(300, 700, 770, 760)
        if cid is not None: cp.paint(full, cid)
        else: cp.ink(full, ink or 'w', 0.97)
        cp.ink(cp.rect(300, 731, 770, 760), 'k', 0.0)
        img = hc.team_wordmark(team) if team is not None else SP(name)
        cp.put(img, 539, 724, 10, 0, tink, tcid)
        for sx, nm in zip((418, 662), sides):
            if nm: cp.put(SP(nm), sx, 724, 9, 0, sink or tink, scid if scid is not None else tcid, 0.95)
    return fn


# ================================================================================================ the 11 teams
# (Dec 2026, Play Store: the teams are invented, Livery.Teams / Tools/Logos: Tavrin, Kovari, Ostrel, Brevane, Maldris, Ixion,
# Lorken, Eskar, Sandrel, Verrick, Auriel. Each helmet is its team's colours and badge on a livery shape of its own; no
# shape keeps the colours of the teams these replaced.)
def draw_tavrin(cv):                            # violet, a gold blade swept back from the visor, a white blade inside it
    blade = band_poly([(1.55, 1.00), (0.75, 0.80), (0.0, 0.46), (-0.8, -0.05), (-1.5, -0.6)], 0.34, 0.07)
    cv.paint(blade, 1)
    blade2 = band_poly([(1.5, 0.52), (0.8, 0.40), (0.1, 0.12), (-0.6, -0.30), (-1.2, -0.72)], 0.10, 0.03)
    cv.paint(blade2, 2)
    pin(cv, blade, 0.008, 'w', 0.55, 0.018)
    pin(cv, blade, 0.006, 'k', 0.6, 0.0, True)
    lineset(cv, crv([(-1.7, -0.62), (-0.6, -0.55), (0.4, -0.66), (1.7, -0.72)]), (0, 0.045, 0.09), 0.008, 'w', 0.35)
    finish(cv, 1, 2)
    badge(cv, 0, -0.42, -0.30, 0.32, 0, cid=1)
    spon(cv, 'VORLEK', -0.05, 1.02, 0.105, -4, 'w')
    spon(cv, 'NIMRAX', -0.28, -0.52, 0.10, 0, 'w')
    spon(cv, 'OMNIRA', 0.98, -0.62, 0.095, 3, 'w')
    spon(cv, 'CORVIK', 0.95, 0.68, 0.095, 4, 'w')


def draw_kovari(cv):                            # canary yellow, charcoal plates over the crown and chin, cyan slashes
    pl = hc.poly([(-1.75, 1.8), (1.75, 1.8), (1.75, 0.86), (1.0, 0.86), (0.55, 0.60), (0.0, 0.56), (-0.6, 0.70), (-1.1, 0.50), (-1.75, 0.46)])
    cv.paint(pl, 1)
    pin(cv, pl, 0.008, 'w', 0.6, 0.016)
    for i in range(3):
        s = band_poly([(0.15 - 0.22 * i, -0.22), (-0.40 - 0.22 * i, -0.62)], 0.065, 0.065)
        cv.paint(s, 2)
    ch = hc.poly([(-1.75, -0.50), (-0.6, -0.62), (0.3, -0.66), (1.0, -0.62), (1.75, -0.60), (1.75, -1.8), (-1.75, -1.8)])
    cv.paint(ch, 1)
    pin(cv, ch, 0.007, 'w', 0.6, 0.014)
    finish(cv, 2, 2)
    badge(cv, 1, -0.45, 0.20, 0.34, 0, cid=1)
    spon(cv, 'ZANTRO', -0.28, -0.52, 0.105, 0, 'k')
    spon(cv, 'KAVBRO', 0.98, -0.62, 0.095, 3, 'w')
    spon(cv, 'STRAVO', 0.95, 0.68, 0.095, 4, 'k')
    spon(cv, 'FENRIQ', -0.45, 1.02, 0.10, -6, 'w')


def draw_ostrel(cv):                            # deep teal, two sand wings sweeping back, coral edges
    up = band_poly([(0.62, 0.50), (-0.2, 0.62), (-0.9, 0.86), (-1.55, 1.25)], 0.05, 0.34)
    lo = band_poly([(0.70, -0.52), (-0.2, -0.52), (-0.9, -0.64), (-1.55, -0.80)], 0.05, 0.36)
    for m in (up, lo):
        cv.paint(m, 1)
        outline(cv, m, 0.012, 'w', 0.9, 0.010)
    cv.paint(hc.edge(up, 0.016, False, 0.034), 2, 0.95)
    cv.paint(hc.edge(lo, 0.016, False, 0.034), 2, 0.95)
    ch = hc.stroke([(0.15, 1.52), (-0.45, 1.20), (-1.05, 1.30)], 0.05)
    cv.paint(ch, 2)
    finish(cv, 2, 1)
    badge(cv, 2, -0.38, 0.02, 0.38, 0, cid=1)
    spon(cv, 'QUELBA', 0.95, 0.68, 0.10, 4, 'w')
    spon(cv, 'SKYRAL', -0.50, 1.02, 0.10, -6, 'w')
    spon(cv, 'TEMPIX', 0.98, -0.62, 0.10, 3, 'w')
    spon(cv, 'HALCYR', -0.28, -0.52, 0.095, 0, 'k')


def draw_brevane(cv):                           # wine, a pearl chin cover, tonal pin-lines, a gold stroke over the crown
    edge = crv([(-1.7, -0.30), (-1.0, -0.42), (-0.3, -0.52), (0.4, -0.50), (1.0, -0.55), (1.7, -0.50)])
    cv.paint(under(edge), 2)
    cv.paint(line_on(lambda a: edge(a) + 0.045, 0.012), 3)
    cv.ink(line_on(lambda a: edge(a) + 0.085, 0.007), 'k', 0.45)
    top = crv([(-1.7, 0.60), (-1.0, 0.62), (-0.2, 0.56), (0.5, 0.50), (1.2, 0.52), (1.7, 0.55)])
    lineset(cv, top, (0.0, 0.05, 0.10, 0.15), 0.010, 'k', 0.40)
    lineset(cv, edge, (0.14, 0.19, 0.24), 0.008, 'k', 0.32)
    cv.paint(hc.stroke([(-1.55, 1.20), (-0.9, 1.35), (-0.2, 1.45), (0.4, 1.50), (1.0, 1.52), (1.6, 1.54)], 0.05), 3)
    finish(cv, 2, 3)
    badge(cv, 3, -0.42, 0.10, 0.36, 0, cid=3)
    spon(cv, 'OBRANI', 0.98, -0.66, 0.105, 3, 'k')
    spon(cv, 'MORLEX', -0.30, -0.66, 0.10, 0, 'k')
    spon(cv, 'TALVEN', -0.55, 1.02, 0.10, -6, 'w')
    spon(cv, 'LUMAXA', 0.95, 0.68, 0.095, 4, 'w')


def draw_maldris(cv):                           # magenta, a graphite crown panel with a stepped edge, a graphite chin, white lines
    zig = hc.poly([(-1.75, 1.8), (1.75, 1.8), (1.75, 0.62), (1.2, 0.62), (0.95, 0.90), (0.55, 0.62), (0.15, 0.30), (-0.30, 0.70),
                   (-0.75, 0.40), (-1.2, 0.95), (-1.75, 0.55)])
    cv.paint(zig, 1)
    outline(cv, zig, 0.016, 'w', 0.95, 0.012)
    pin(cv, zig, 0.007, 'k', 0.45, 0.045)
    low = hc.poly([(-1.75, -0.30), (-1.0, -0.50), (-0.25, -0.38), (0.45, -0.58), (1.0, -0.50), (1.75, -0.62), (1.75, -1.8), (-1.75, -1.8)])
    cv.paint(low, 1)
    outline(cv, low, 0.014, 'w', 0.9, 0.010)
    finish(cv, 2, 2)
    badge(cv, 4, -0.40, -0.28, 0.34, 0, cid=1)
    spon(cv, 'HULGEN', 0.95, 0.68, 0.10, 4, 'w')
    spon(cv, 'VASKIN', 0.98, -0.66, 0.10, 3, 'w')
    spon(cv, 'ZEPHRA', -0.30, 0.38, 0.105, 0, 'w')
    spon(cv, 'YALDEN', -0.55, 1.02, 0.095, -6, 'w')


def draw_ixion(cv):                             # cyan, black speed lines, a white flash over the crown, a black chin band
    for i, (w0, w1, y0) in enumerate(((0.12, 0.02, 0.0), (0.09, 0.015, -0.10), (0.06, 0.01, -0.19))):
        s = band_poly([(0.55, 0.50 + y0 * 0.5), (-0.2, 0.40 + y0), (-0.9, 0.16 + y0), (-1.5, -0.2 + y0 * 1.4)], w0, w1)
        cv.paint(s, 1)
    fl = band_poly([(1.45, 0.95), (0.6, 0.92), (-0.1, 1.0), (-0.9, 1.15), (-1.5, 1.35)], 0.15, 0.04)
    cv.paint(fl, 2)
    pin(cv, fl, 0.007, 'k', 0.9, 0.014)
    ch = band_poly([(1.2, -0.62), (0.4, -0.70), (-0.4, -0.66), (-1.2, -0.62)], 0.10, 0.04)
    cv.paint(ch, 1)
    finish(cv, 2, 2)
    badge(cv, 5, -0.55, -0.42, 0.30, 0, cid=1)
    spon(cv, 'TRIVOX', -0.30, 0.34, 0.10, 0, 'k')
    spon(cv, 'ELVORA', 0.98, -0.62, 0.095, 3, 'w')
    spon(cv, 'TORVEX', 0.95, 0.68, 0.095, 4, 'k')
    spon(cv, 'PLEXOR', -0.55, 1.02, 0.09, -6, 'k')


def draw_lorken(cv):                            # copper, a cream band of peaks over the crown, a black chin, white outlines
    pts = [(-1.75, 0.45), (-1.45, 0.80), (-1.15, 0.50), (-0.85, 0.92), (-0.55, 0.52), (-0.25, 1.0), (0.05, 0.62), (0.35, 1.05), (0.65, 0.72), (1.0, 1.10), (1.75, 0.95)]
    peaks = hc.poly(pts + [(1.75, 1.8), (-1.75, 1.8)])
    cv.paint(peaks, 1)
    outline(cv, peaks, 0.014, 'w', 0.95, 0.012)
    low = hc.poly([(-1.75, -0.45), (-0.9, -0.62), (-0.2, -0.50), (0.5, -0.74), (1.2, -0.62), (1.75, -0.70), (1.75, -1.8), (-1.75, -1.8)])
    cv.paint(low, 3)
    outline(cv, low, 0.012, 'w', 0.9, 0.010)
    finish(cv, 2, 1)
    badge(cv, 6, -0.45, -0.18, 0.36, 0, cid=1)
    spon(cv, 'KYNETO', 0.98, -0.64, 0.10, 3, 'w')
    spon(cv, 'GALVIK', -0.28, -0.70, 0.095, 0, 'w')
    spon(cv, 'MIRAXO', 0.95, 0.68, 0.095, 4, 'w')
    spon(cv, 'VORLEK', -0.35, 0.34, 0.095, 0, 'w')


def draw_eskar(cv):                             # jade, white bars running back (every third one yellow), white lines low down
    rows = [(0.72, 1.10), (0.55, 1.45), (0.38, 0.85), (0.21, 1.25), (0.04, 0.70), (-0.13, 1.15), (-0.30, 0.95)]
    for i, (y, ln) in enumerate(rows):
        a1_ = 0.10 - ln
        c = 1 if i % 3 != 1 else 2
        cv.paint(hc.stroke([(a1_, y), (0.10, y)], 0.055), c)
        cv.paint(hc.disc(0.10, y, 0.0275), c)
        cv.paint(hc.disc(a1_, y, 0.0275), c)
    lineset(cv, crv([(-1.7, -0.55), (-0.5, -0.62), (0.6, -0.70), (1.7, -0.74)]), (0, 0.05), 0.009, 'w', 0.45)
    finish(cv, 1, 2)
    badge(cv, 7, 0.95, -0.62, 0.30, 0, cid=1, flip=True)
    spon(cv, 'BRAXEN', -0.55, 1.02, 0.10, -6, 'w')
    spon(cv, 'DELTRYN', -0.35, -0.62, 0.10, 0, 'w')
    spon(cv, 'SALVEK', 0.95, 0.68, 0.095, 4, 'w')
    spon(cv, 'ZANTRO', 0.50, 1.04, 0.09, 4, 'w')


def draw_sandrel(cv):                           # white, long lime pin-stripes and a lime crown band, a graphite chin
    edge = crv([(-1.7, -0.45), (-0.8, -0.52), (0.2, -0.50), (1.0, -0.56), (1.7, -0.52)])
    cv.paint(under(edge), 2)
    cv.paint(line_on(lambda a: edge(a) + 0.03, 0.014), 1)
    for k, o in enumerate((0.0, 0.07, 0.14, 0.21, 0.28)):
        cv.paint(line_on(crv([(-1.7, 0.30 + o * 1.2), (-0.8, 0.22 + o), (0.2, 0.14 + o * 0.7), (0.9, 0.10 + o * 0.4), (1.7, 0.06 + o * 0.3)]), 0.014 - 0.002 * k), 1, 1.0 - 0.1 * k)
    sw = band_poly([(1.5, 1.15), (0.5, 1.12), (-0.5, 1.02), (-1.5, 0.82)], 0.12, 0.02)
    cv.paint(sw, 1)
    finish(cv, 1, 2)
    badge(cv, 8, -0.45, 0.30, 0.34, 0, cid=2)
    spon(cv, 'TORVEX', -0.55, 1.02, 0.10, -6, 'k')
    spon(cv, 'SKYRAL', 0.98, -0.64, 0.10, 3, 'w')
    spon(cv, 'CORVIK', -0.28, -0.60, 0.095, 0, 'w')
    spon(cv, 'STRAVO', 0.95, 0.68, 0.09, 4, 'k')


def draw_verrick(cv):                           # indigo, a white crown band and chin with amber edge lines
    top = crv([(-1.7, 0.50), (-0.8, 0.62), (0.0, 0.58), (0.8, 0.70), (1.7, 0.64)])
    cv.paint(over(top), 1)
    cv.paint(line_on(lambda a: top(a) - 0.04, 0.020), 2)
    cv.ink(line_on(lambda a: top(a) - 0.085, 0.008), 'w', 0.9)
    cv.paint(line_on(lambda a: top(a) - 0.115, 0.007), 2, 0.8)
    low = crv([(-1.7, -0.58), (-0.8, -0.66), (0.2, -0.58), (1.0, -0.64), (1.7, -0.6)])
    cv.paint(under(low), 1)
    cv.paint(line_on(lambda a: low(a) + 0.04, 0.016), 2)
    lineset(cv, crv([(-1.7, 0.1), (-0.5, 0.18), (0.6, 0.06), (1.7, -0.08)]), (0, 0.04), 0.010, 'w', 0.2)
    finish(cv, 1, 2)
    badge(cv, 9, -0.35, -0.02, 0.36, 0, cid=1)
    spon(cv, 'KAVBRO', -0.50, 1.02, 0.10, -6, 'k')
    spon(cv, 'ZEPHRA', 0.95, 0.68, 0.095, 4, 'k')
    spon(cv, 'ELVORA', 0.98, -0.66, 0.095, 3, 'k')
    spon(cv, 'FENRIQ', -0.30, -0.64, 0.095, 0, 'k')


def draw_auriel(cv):                            # black, a mint sun over the cheek cut by dark lines, a white chin band
    sun = hc.disc(-0.45, 0.06, 0.40)
    cv.paint(sun, 2)
    for k in range(5):                                      # (gaps in its lower half, wider towards the bottom)
        y = 0.00 - 0.075 * k
        cv.paint(hc.poly([(-1.1, y + 0.012 + 0.006 * k), (0.3, y + 0.012 + 0.006 * k), (0.3, y - 0.012 - 0.006 * k), (-1.1, y - 0.012 - 0.006 * k)]), 0)
    edge = crv([(-1.7, -0.58), (-0.8, -0.66), (0.2, -0.60), (1.0, -0.66), (1.7, -0.62)])
    cv.paint(under(edge), 1)
    cv.ink(line_on(lambda a: edge(a) + 0.04, 0.010), 'k', 0.95)
    cv.paint(line_on(lambda a: edge(a) + 0.075, 0.012), 2)
    lineset(cv, crv([(-1.7, 0.70), (-0.7, 0.88), (0.3, 0.82), (1.7, 0.78)]), (0, 0.045), 0.010, 'w', 0.35)
    finish(cv, 1, 2)
    badge(cv, 10, 0.0, 0.58, 0.30, 0, cid=2)
    spon(cv, 'OMNIRA', -0.50, -0.50, 0.10, 0, 'w')
    spon(cv, 'MIRAXO', 0.98, -0.66, 0.095, 3, 'k')
    spon(cv, 'HULGEN', 0.95, 0.68, 0.095, 4, 'w')
    spon(cv, 'NIMRAX', -0.55, 1.02, 0.095, -6, 'w')

# ================================================================================================ the 4 free designs
def pbadge(cv, a, b, h=0.30, ang=0.0, ink='w'):
    put(cv, hc.player_badge(), a, b, h, ang, ink, None, 1.0, False)


def draw_apex(cv):                              # layered swooshes: a wide colour wing, a second colour inside it, a dark chin
    s1 = band_poly([(1.55, 0.98), (0.55, 0.84), (-0.45, 0.46), (-1.15, -0.14), (-1.65, -0.85)], 0.50, 0.10)
    cv.paint(s1, 1)
    outline(cv, s1, 0.012, 'w', 0.9, 0.012)
    s2 = band_poly([(1.45, 0.62), (0.6, 0.50), (-0.15, 0.18), (-0.75, -0.28), (-1.3, -0.80)], 0.12, 0.03)
    cv.paint(s2, 2)
    pin(cv, s2, 0.006, 'k', 0.6, 0.012)
    edge = crv([(-1.7, -0.52), (-0.8, -0.60), (0.2, -0.56), (1.0, -0.64), (1.7, -0.60)])
    cv.paint(under(edge), 3)
    cv.ink(line_on(lambda a: edge(a) + 0.04, 0.009), 'w', 0.85)
    finish(cv, 2, 2)
    strip_text(cv, 0, name='PLEXOR', cid=None)
    pbadge(cv, -0.40, 0.04, 0.32)
    spon(cv, 'GALVIK', -0.50, 1.02, 0.105, -6, 'w')
    spon(cv, 'KYNETO', 0.98, -0.64, 0.10, 3, 'w')
    spon(cv, 'TEMPIX', -0.28, -0.60, 0.10, 0, 'w')
    spon(cv, 'MIRAXO', 0.95, 0.68, 0.095, 4, 'w')


def draw_topo(cv):                              # contour lines, like a map of the shell
    rng = np.random.RandomState(11)
    f = rng.randn(N // 6, N // 6).astype(np.float32)
    f = cv2.GaussianBlur(f, (0, 0), 7.0)
    f = cv2.resize(f, (N, N), interpolation=cv2.INTER_CUBIC)
    f = (f - f.mean()) / f.std()
    ph = f * 2.4
    gy, gx = np.gradient(ph)
    g = np.hypot(gx, gy) + 1e-3                              # phase per px
    fr = ph - np.floor(ph)
    dpx = np.minimum(fr, 1 - fr) / g                          # distance to the nearest whole contour, px
    idx = np.floor(ph + 0.5).astype(int)
    thick = np.clip(0.5 - (dpx - 6.0), 0, 1)
    thin = np.clip(0.5 - (dpx - 2.0), 0, 1)
    even = (idx % 2 == 0).astype(np.float32)
    cv.paint(thick * even, 1)
    cv.paint(thin * (1 - even), 2)
    finish(cv, 2, 1)
    for (a, b, w, h, ang) in ((-0.30, -0.55, 0.62, 0.17, 0), (-0.50, 1.02, 0.60, 0.16, -6), (0.98, -0.64, 0.52, 0.16, 3), (-0.40, 0.04, 0.42, 0.42, 0)):
        plate(cv, a, b, w, h, ang, 0)
    strip_text(cv, 0, name='HALCYR', cid=None)
    pbadge(cv, -0.40, 0.04, 0.30)
    spon(cv, 'SALVEK', -0.50, 1.02, 0.105, -6, 'w')
    spon(cv, 'BRAXEN', -0.30, -0.55, 0.10, 0, 'w')
    spon(cv, 'DELTRYN', 0.98, -0.64, 0.095, 3, 'w')
    # clear plates for the logos


def draw_slip(cv):                              # five swooshes riding one curve, colours alternating, white pin-edges
    path = [(1.55, 0.92), (0.6, 0.76), (-0.35, 0.40), (-1.1, -0.10), (-1.65, -0.70)]
    cols = (1, 3, 2, 1, 3)
    for k in range(5):
        off = -0.24 + k * 0.16
        p = [(a + 0.0, b + off) for a, b in path]
        w0 = (0.15, 0.12, 0.09, 0.07, 0.05)[k]; w1 = w0 * 0.25
        m = band_poly(p, w0, w1)
        cv.paint(m, cols[k])
        pin(cv, m, 0.005, 'w', 0.7, 0.010)
    edge = crv([(-1.7, -0.62), (-0.8, -0.68), (0.2, -0.62), (1.0, -0.70), (1.7, -0.66)])
    cv.paint(under(edge), 3)
    cv.ink(line_on(lambda a: edge(a) + 0.04, 0.009), 'w', 0.85)
    finish(cv, 1, 2)
    strip_text(cv, 0, name='MIRAXO', cid=None)
    pbadge(cv, -0.45, -0.10, 0.34)
    spon(cv, 'SALVEK', -0.50, 1.02, 0.105, -6, 'w')
    spon(cv, 'ZEPHRA', 0.98, -0.64, 0.10, 3, 'w')
    spon(cv, 'ELVORA', -0.28, -0.66, 0.095, 0, 'w')


def draw_stealth(cv):                           # tone-on-tone: a quiet shell with fine pin-stripes, one colour blade
    for k in range(-12, 13):
        o = k * 0.085
        pts = [(-1.7, -1.7 * 0.62 + o), (1.7, 1.7 * 0.62 + o)]
        cv.ink(hc.stroke(pts, 0.007 + 0.003 * (k % 3 == 0)), 'w', 0.20 + 0.10 * (k % 3 == 0))
    blade = band_poly([(1.55, 0.92), (0.6, 0.74), (-0.4, 0.40), (-1.2, -0.12), (-1.65, -0.60)], 0.17, 0.03)
    cv.paint(blade, 1)
    pin(cv, blade, 0.006, 'w', 0.6, 0.016)
    blade2 = band_poly([(1.5, 0.50), (0.6, 0.38), (-0.2, 0.08), (-0.8, -0.34), (-1.3, -0.78)], 0.045, 0.01)
    cv.paint(blade2, 2)
    edge = crv([(-1.7, -0.50), (-0.8, -0.58), (0.2, -0.54), (1.0, -0.62), (1.7, -0.58)])
    cv.ink(under(edge), 'k', 0.35)
    cv.ink(line_on(lambda a: edge(a) + 0.03, 0.008), 'w', 0.5)
    finish(cv, 1, 1)
    strip_text(cv, 0, name='DELTRYN', cid=None)
    pbadge(cv, -0.40, 0.10, 0.30)
    spon(cv, 'GALVIK', -0.50, 1.02, 0.105, -6, 'w')
    spon(cv, 'SALVEK', -0.28, -0.68, 0.10, 0, 'w')
    spon(cv, 'BRAXEN', 0.98, -0.66, 0.095, 3, 'w')


T = rgb
DESIGNS = [
    Dz('Tavrin', 1, False, (T('#380c7a'), T('#e0a314'), T('#f5f5f7'), T('#f5f5f7')), (T('#ffb347'), T('#2a0a48'), T('#e0a314')), draw_tavrin, brow=BR(cid=1, team=0, tcid=0, sides=('VORLEK', 'NIMRAX'))),
    Dz('Kovari', 2, False, (T('#facc05'), T('#16171b'), T('#00bdeb'), T('#f5f5f7')), (T('#58b6ff'), T('#0b1e5c'), T('#00bdeb')), draw_kovari, brow=BR(cid=1, team=1, tcid=0, sides=('ZANTRO', 'KAVBRO'))),
    Dz('Ostrel', 3, False, (T('#00616b'), T('#e6d19e'), T('#ff5c42'), T('#f5f5f7')), (T('#ff9a3a'), T('#3a0f20'), T('#ff5c42')), draw_ostrel, brow=BR(cid=1, team=2, tcid=0, sides=('QUELBA', 'SKYRAL'))),
    Dz('Brevane', 4, False, (T('#5c051f'), T('#e0a314'), T('#e0dbe6'), T('#e0a314')), (T('#ffb347'), T('#7a1030'), T('#e0a314')), draw_brevane, brow=BR(cid=2, team=3, tcid=0, sides=('OBRANI', 'LUMAXA'))),
    Dz('Maldris', 5, False, (T('#c70570'), T('#16171c'), T('#f5f5f7'), T('#f5f5f7')), (T('#ff4fb0'), T('#2c0a34'), T('#c70570')), draw_maldris, brow=BR(cid=1, team=4, tcid=0, sides=('HULGEN', 'ZEPHRA'))),
    Dz('Ixion', 6, False, (T('#009edb'), T('#0b0b0e'), T('#f5f5f7'), T('#ff8000')), (T('#9ad8ff'), T('#14161c'), T('#f5f5f7')), draw_ixion, brow=BR(cid=1, team=5, tcid=0, sides=('TRIVOX', 'ELVORA'))),
    Dz('Lorken', 7, False, (T('#8c4012'), T('#f2e0b8'), T('#0c0c0f'), T('#0c0c0f')), (T('#ffb347'), T('#2a1408'), T('#f2e0b8')), draw_lorken, brow=BR(cid=3, team=6, tcid=1, sides=('KYNETO', 'MIRAXO'))),
    Dz('Eskar', 8, False, (T('#007a5c'), T('#f2f2f5'), T('#fad90d'), T('#f2f2f5')), (T('#d4ff3a'), T('#0c3a22'), T('#fad90d')), draw_eskar, brow=BR(cid=1, team=7, tcid=0, sides=('BRAXEN', 'DELTRYN'))),
    Dz('Sandrel', 9, False, (T('#ededf2'), T('#9ee60d'), T('#1a1c21'), T('#1a1c21')), (T('#d4ff3a'), T('#202433'), T('#9ee60d')), draw_sandrel, brow=BR(cid=2, team=8, tcid=1, sides=('SKYRAL', 'CORVIK'))),
    Dz('Verrick', 10, False, (T('#2924b3'), T('#f5f5f7'), T('#ff9e0d'), T('#f5f5f7')), (T('#58b6ff'), T('#101a5c'), T('#ff9e0d')), draw_verrick, brow=BR(cid=2, team=9, tcid=0, sides=('KAVBRO', 'ZEPHRA'))),
    Dz('Auriel', 11, False, (T('#0a0a0c'), T('#f2f2f4'), T('#6bf2b8'), T('#f2f2f4')), (T('#9ad8ff'), T('#14161c'), T('#6bf2b8')), draw_auriel, brow=BR(cid=2, team=10, tcid=0, sides=('OMNIRA', 'HULGEN'))),
    Dz('Apex', 12, True, (T('#f2f2f4'), T('#1737c8'), T('#ff6a00'), T('#101012')), (T('#ff7ad0'), T('#ff8a1a'), T('#ff6a00')), draw_apex, brow=BR(cid=2, name='PLEXOR', sides=('GALVIK', 'MIRAXO'))),
    Dz('Topo', 13, True, (T('#c4f016'), T('#0b0b0d'), T('#0b0b0d'), T('#f2f2f4')), (T('#ff4fb0'), T('#2a1a6a'), T('#0b0b0d')), draw_topo, brow=BR(cid=2, name='HALCYR', sides=('SALVEK', 'DELTRYN'))),
    Dz('Slipstream', 14, True, (T('#f4f4f6'), T('#e0101c'), T('#101012'), T('#ffb400')), (T('#ff9a3a'), T('#3a0f20'), T('#e0101c')), draw_slip, brow=BR(cid=1, name='MIRAXO', sides=('SALVEK', 'ZEPHRA'))),
    Dz('Stealth', 15, True, (T('#16171c'), T('#d6001c'), T('#aab0b8'), T('#f2f2f2')), (T('#9ad8ff'), T('#202433'), T('#d6001c')), draw_stealth, brow=BR(cid=1, name='DELTRYN', sides=('GALVIK', 'SALVEK'))),
]
