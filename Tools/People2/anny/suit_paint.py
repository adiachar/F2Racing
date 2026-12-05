# suit_paint.py — the driver suit's own design painted through its garment UVs (Adi's reference: a red race suit
# with white side panels down the torso and legs edged in a red gap and a white piping cord, white piping over the
# shoulders, round the armholes and down the outside of the sleeves, a white back yoke with a piping edge, white cuffs,
# a strap belt at the waist, chest and back V seams and diamond quilting on the legs). Every line is a curve on the
# fitted suit in 3D (Anny frame: z up, front -y, metres) and every texel is coloured by its distance to them, so the
# piping is crisp and continuous across the UV islands. Logos and text are not here: decals.py draws them sharp.
#   python3 suit_paint.py <in_dir: suit_uv_fit.obj, anny_adi.npz> <out_dir> [R=4096]
# writes out_dir/suit_albedo_game.png (R^2, sRGB), suit_lines.png (2048^2: r = seam groove, g = piping cord,
# b = belt; read by suit_normal.py) and patch_uv.npy (uv of a white and a red texel for the collar / cuffs / placket).
import sys, os
import numpy as np, cv2
from PIL import Image
from scipy.spatial import cKDTree
from scipy.interpolate import splprep, splev
from scipy.ndimage import gaussian_filter1d
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from posmap import posmap, bleed

IN, OUT = sys.argv[1], sys.argv[2]; R = int(sys.argv[3]) if len(sys.argv) > 3 else 4096
RED = np.array([148, 40, 46]) / 255.0; WHITE = np.array([236, 236, 232]) / 255.0; BELT = np.array([142, 37, 43]) / 255.0   # (the reference red as it renders under the menu light: measured)
W_PANEL, GAP, CORD = 0.025, 0.0045, 0.003
ARM_W = 0.0060   # the white armhole / shoulder stripe's width (m)
ARM_IN = 0.012   # its plane moved in from the armhole seam (m)
PIPING = False   # (Adi: "let's not add that thin strip around the edges of the dress": no white piping cords)
CREW = os.environ.get('SUIT_DESIGN') == 'crew'   # (the pit crew's overalls: team colour top, charcoal trousers part, a trim stripe down the legs)
CHAR = np.array([25, 26, 29]) / 255.0   # (below the tint threshold, max 0.12: a lighter charcoal took a blotchy part of the team colour)
CUFF = 0.013     # the white strip at the sleeve end (thin, as on the reference; the glove tucks in under it)        # side panel half width, red gap, piping cord width (m)

POS, NRM, M = posmap(f'{IN}/suit_uv_fit.obj', R)
# the design is laid on the mesh the game draws close up (the suit LOD 0, suit_lod0.obj when there: written by
# lod0_obj.py from the glb), not on the fine fitted suit: a line drawn in 3D on the fine surface lands with a kink at
# every edge of the coarse triangles (the uvs interpolate differently): the zigzag piping round the shoulders
ON0 = None
if os.path.exists(f'{IN}/suit_lod0.obj'):
    P0, N0, M0 = posmap(f'{IN}/suit_lod0.obj', R)
    POS[M0] = P0[M0]; NRM[M0] = N0[M0]; M = M | M0
    ON0 = M0[M]   # (the texels the game's mesh draws)
P = POS[M].astype(np.float64); N = NRM[M].astype(np.float64); n = len(P)
if ON0 is None: ON0 = np.ones(n, bool)
print('texels', n, flush=True)
A = np.load(f'{IN}/anny_adi.npz', allow_pickle=True)
J = {nm: A['h'][i] for i, nm in enumerate(A['names'])}
V = np.load(os.path.join(os.path.dirname(os.path.abspath(__file__)), '../../../Art/People3/driver_anny/suit_fit_points.npy')).astype(np.float64)


def nz(v): return v / np.linalg.norm(v, axis=-1, keepdims=True)


# ---- body part of every point: nearest bone segment, distance scaled by the limb's radius
def seg_d(X, a, b):
    ab = b - a; t = np.clip(((X - a) @ ab) / (ab @ ab), 0, 1); return np.linalg.norm(X - (a + t[:, None] * ab), axis=1), t
SPINE = [J['pelvis'], J['spine_01'], J['spine_02'], J['spine_03'], np.array([0, 0.054, 0.396]), J['neck_01']]
def labels(X):
    """0 torso, 1 upper arm, 2 forearm, 3 thigh, 4 calf (side: sign of x)"""
    s = np.where(X[:, 0] >= 0, 'l', 'r'); best = np.full(len(X), np.inf); lab = np.zeros(len(X), int); tt = np.zeros(len(X))
    for a, b in zip(SPINE[:-1], SPINE[1:]):
        d, _ = seg_d(X, a, b); d = d / 0.14; m = d < best; best[m] = d[m]; lab[m] = 0
    for sd in 'lr':
        sel = s == sd
        for code, a, b, r in ((1, 'upperarm_', 'lowerarm_', 0.055), (2, 'lowerarm_', 'hand_', 0.045), (3, 'thigh_', 'calf_', 0.085), (4, 'calf_', 'foot_', 0.055)):
            d, t = seg_d(X[sel], J[a + sd], J[b + sd]); d = d / r
            idx = np.where(sel)[0]; m = d < best[idx]; best[idx[m]] = d[m]; lab[idx[m]] = code; tt[idx[m]] = t[m]
    return lab, tt
LAB, TT = labels(P); LV, _ = labels(V)
VD, LVD = P[::5], LAB[::5]   # (the texels of the mesh the game draws, for the side panel's line: its vertices alone were too sparse, the line wobbled)
SIDE = np.where(P[:, 0] >= 0, 1.0, -1.0)
KD = cKDTree(P)
def snap(X): return P[KD.query(X)[1]]


def curve(ctrl, step=0.0005, smooth=6):
    """a smooth curve on the suit through control points (on the surface): spline, resampled, snapped, smoothed"""
    ctrl = np.asarray(ctrl, float)
    k = min(3, len(ctrl) - 1)
    tck, _ = splprep(ctrl.T, k=k, s=0)
    L = np.sum(np.linalg.norm(np.diff(ctrl, axis=0), axis=1)); m = max(int(L / step), 8)
    C = np.array(splev(np.linspace(0, 1, m), tck)).T
    for _ in range(3):
        C = snap(C); C = gaussian_filter1d(C, smooth * 2, axis=0, mode='nearest')
    return C   # (not snapped again: the nearest texel jumps between folds at the shoulder, a wobbly line)


def dist_to(C, sel=None, far=0.06, tang=False):
    """distance (m) of every texel to the curve C (np.inf beyond far)"""
    d = np.full(n, np.inf)
    lo = C.min(0) - far; hi = C.max(0) + far
    m = np.all((P > lo) & (P < hi), axis=1)
    if sel is not None: m &= sel
    idx = np.where(m)[0]
    dd, j = cKDTree(C).query(P[idx], distance_upper_bound=far); ok = np.isfinite(dd) & tang
    # (measured in the surface's tangent plane: the smoothed curve sits a mm or two off the cloth on the round of the
    #  shoulder, and a 3 mm cord measured in 3D would break up there)
    r = P[idx[ok]] - C[j[ok]]; nn = N[idx[ok]]; rn = np.sum(r * nn, 1)
    dd[ok] = np.where(np.abs(rn) < 0.012, np.linalg.norm(r - rn[:, None] * nn, axis=1), np.inf); d[idx] = dd
    return d


def surf(x, z, side='front', lab_ok=(0,), tol=0.006):
    """the suit's surface point at (x, z) seen from the front / back / top (from the fitted suit's vertices)"""
    if side == 'top':
        m = (np.abs(V[:, 0] - x) < tol) & np.isin(LV, lab_ok) & (np.abs(V[:, 1] - z) < 0.03)
        return snap(V[m][np.argmax(V[m][:, 2])][None])[0]
    m = (np.abs(V[:, 0] - x) < tol) & (np.abs(V[:, 2] - z) < tol) & np.isin(LV, lab_ok)
    if not m.any():   # (off the side of the body: the nearest points in x, z)
        dxz = np.hypot(V[:, 0] - x, V[:, 2] - z) + 1e3 * (~np.isin(LV, lab_ok)); m = dxz < dxz.min() + 0.004
        print('  surf: (%.3f, %.3f) %s moved %.1f mm' % (x, z, side, 1000 * dxz.min()))
    Q = V[m]; q = Q[np.argmin(Q[:, 1])] if side == 'front' else Q[np.argmax(Q[:, 1])]
    return snap(q[None])[0]


col = np.tile(RED, (n, 1))
groove = np.zeros(n); cord = np.zeros(n); beltm = np.zeros(n)
def PIPE(pip):
    global cord
    if PIPING: paint(pip, WHITE); cord = np.maximum(cord, pip)
def aa(d, half):   # antialiased band |d| < half (~1 texel ramp)
    px = 0.0004; return np.clip((half - np.abs(d)) / px + 0.5, 0, 1)
def paint(w, c):
    global col
    col = col * (1 - w[:, None]) + np.asarray(c)[None] * w[:, None]

leg_or_torso = np.isin(LAB, (0, 3, 4)); CLS = []
for s in (1.0, -1.0):
    sd = 'l' if s > 0 else 'r'
    # ---- side panel centreline: the body's side (slightly forward of it) from the armpit to the hem
    # (on the legs it turns further to the front, as on the reference: the white shows from the front, wider; found on
    #  the mesh the game draws, whose legs hang straighter than the fitted suit's)
    pts = []
    for z0 in np.arange(0.37, -0.736, -0.004):
        k = min(max((-0.02 - z0) / 0.10, 0.0), 1.0)
        dirv = nz(np.array([s, -0.25 - 0.30 * k, 0.0]))
        m = (np.abs(VD[:, 2] - z0) < 0.006 + 0.006 * k) & np.isin(LVD, (0, 3, 4)) & (VD[:, 0] * s > 0)
        if m.sum() < 3: continue
        Q = VD[m]; pts.append(Q[np.argmax(Q @ dirv)])
    pts = np.array(pts); pts[:, :2] = gaussian_filter1d(pts[:, :2], 4, axis=0, mode='nearest')
    CL = curve(pts[::3], smooth=10); CLS.append((s, CL))
    side_sel = leg_or_torso & (SIDE == s)
    d = dist_to(CL, side_sel, far=0.05)
    wp = W_PANEL + 0.007 * np.clip((-0.02 - P[:, 2]) / 0.10, 0, 1)   # (wider down the legs)
    paint(np.clip((wp - d) / 0.0004 + 0.5, 0, 1), WHITE)
    pip = aa(d - (W_PANEL + GAP + CORD / 2), CORD / 2); PIPE(pip)
    groove = np.maximum(groove, np.exp(-((d - wp) / 0.0008) ** 2))
    # ---- armhole piping: from the panel's piping at the armpit, round the front / back of the armhole to the
    # shoulder point, on along the shoulder to the collar, and down the outside of the sleeve to the cuff
    top = CL[0]; tn = N[KD.query(top[None])[1][0]]
    tf = nz(np.cross(tn, [0, 0, 1.0])); tf = tf if tf[1] < 0 else -tf
    off = W_PANEL - 0.003                                      # (starts inside the panel: one white line)
    F0 = snap((top + tf * off)[None])[0]; B0 = snap((top - tf * off)[None])[0]
    xs = s * 0.205
    SP = surf(xs, -0.02, 'top', (0, 1))                       # shoulder point (top of the shoulder)
    F1 = surf(s * 0.178, 0.435, 'front', (0, 1)); B1 = surf(s * 0.178, 0.435, 'back', (0, 1))
    S1 = surf(s * 0.15, -0.01, 'top', (0, 1)); S2 = surf(s * 0.098, -0.015, 'top', (0,))
    # (the armhole stripe, Adi's reference has it: the cut of the cloth by a plane through the armhole ring. A curve drawn
    #  in 3D and measured by distance broke up into dashes and notches where the cloth creases round the shoulder; a
    #  plane's cut is one continuous line on any cloth. Its distance is divided by the slope of the plane across the
    #  cloth, so the stripe keeps its width. No stripe along the shoulder top to the collar: it tore up there, Adi)
    RING = np.array([F0, F1, SP, B1, B0]); c0 = RING.mean(0)
    pn = np.linalg.svd(RING - c0)[2][2]; pn = pn if pn[0] * s > 0 else -pn; rr = np.linalg.norm(RING - c0, axis=1).max()
    print('  armhole plane: off-plane %.1f mm, radius %.0f mm' % (1000 * np.abs((RING - c0) @ pn).max(), 1000 * rr))
    near = (SIDE == s) & np.isin(LAB, (0, 1)) & (P[:, 2] > min(F0[2], B0[2]) - 0.004) & (np.linalg.norm(P - c0, axis=1) < rr + 0.03)
    dpl = (P - c0) @ pn + ARM_IN   # (ARM_IN: off the armhole seam onto the body's smoother cloth: on the seam it zigzagged with its puckers)
    # (the stripe: the distance to the plane's cut line itself, so it keeps its width where the plane crosses the cloth
    #  at a slant, by the armpit; the cut line from the drawn mesh's texels on the plane)
    Z0 = P[near & ON0 & (np.abs(dpl) < 0.0004)]
    d = np.full(n, np.inf); idx = np.where(near)[0]
    dd, _ = cKDTree(Z0).query(P[idx], distance_upper_bound=0.01); d[idx] = dd
    paint(aa(d, ARM_W / 2), WHITE)
    groove = np.maximum(groove, 0.6 * np.exp(-((np.abs(d) - ARM_W / 2) / 0.0006) ** 2))
    # sleeve: along the outer side of the arm (outward and up from the bone)
    ctrl = [SP]
    for a, b, ts in (('upperarm_', 'lowerarm_', (0.3, 0.6, 0.9)), ('lowerarm_', 'hand_', (0.3, 0.6, 0.86))):
        a3, b3 = J[a + sd], J[b + sd]; ax = nz(b3 - a3)
        o = np.array([s, 0.0, 1.0]); o = nz(o - ax * (o @ ax))
        for t in ts:
            c = a3 + t * (b3 - a3); m = (np.linalg.norm(V - c, axis=1) < 0.09) & np.isin(LV, (1, 2))
            ctrl.append(snap(V[m][np.argmax((V[m] - c) @ o)][None])[0])
    SL = curve(ctrl, smooth=12); d = dist_to(SL, np.isin(LAB, (0, 1, 2)), far=0.02, tang=True)
    pip = aa(d, CORD / 2); PIPE(pip)
    # ---- white cuff at the end of the sleeve
    sel = (LAB == 2) & (SIDE == s)
    ax = J['hand_' + sd] - J['lowerarm_' + sd]; L = np.linalg.norm(ax); along = ((P[sel] - J['lowerarm_' + sd]) @ ax) / L
    # (the sleeve's open end is not square to the forearm: its end found per direction round the arm, 24 sectors)
    axn = ax / L; q = (P[sel] - J['lowerarm_' + sd]) - np.outer(along, axn)
    b1 = np.cross(axn, [0, 0, 1.0]); b1 /= np.linalg.norm(b1); b2 = np.cross(axn, b1)
    sec = ((np.arctan2(q @ b2, q @ b1) + np.pi) / (2 * np.pi) * 24).astype(int) % 24
    ends = np.array([np.percentile(along[sec == k], 99.5) if (sec == k).sum() > 20 else np.percentile(along, 99.5) for k in range(24)])
    ends = (np.roll(ends, 1) + 2 * ends + np.roll(ends, -1)) / 4; end = ends[sec]
    w = np.clip((along - (end - CUFF)) / 0.0004 + 0.5, 0, 1)
    tmp = np.zeros(n); tmp[sel] = w; paint(tmp, WHITE)
    groove[sel] = np.maximum(groove[sel], np.exp(-((along - (end - CUFF)) / 0.0008) ** 2))
    # ---- quilting: diamonds stitched on the legs (front and back, not on the panel)
    sel = np.isin(LAB, (3, 4)) & (SIDE == s)
    a3 = J['thigh_' + sd]; b3 = J['foot_' + sd]; ax = nz(b3 - a3)
    rel = P[sel] - a3; sa = rel @ ax; rd = rel - np.outer(sa, ax)
    e1 = nz(np.array([s, 0, 0.0]) - ax * ax[0]); e2 = np.cross(ax, e1)
    ang = np.arctan2(rd @ e2, rd @ e1) * 0.075
    Lq = 0.095
    q1 = (sa + ang) / Lq; q2 = (sa - ang) / Lq
    dq = np.minimum(np.abs(q1 - np.round(q1)), np.abs(q2 - np.round(q2))) * Lq / np.sqrt(2)
    dpan = dist_to(CL, sel, far=0.05)[sel]
    ok = (dpan > W_PANEL + GAP + CORD + 0.004) & (sa > 0.07) & (sa < np.percentile(sa, 99) - 0.03)
    stitch = np.exp(-(dq / 0.0006) ** 2) * ok
    tmp = np.zeros(n); tmp[sel] = stitch; groove = np.maximum(groove, tmp * 0.55)
    col[sel] *= (1 - 0.10 * stitch)[:, None]

# ---- back yoke: a white tongue down the upper back from the collar, its edge a curve on the smooth upper back
# (it went on over the shoulders to the shoulder points as a thin white band, but on the creased cloth there its edge
#  tore up into white flecks, Adi: the shoulders are now plain, crossed only by the armhole stripe)
S2l = surf(0.098, -0.015, 'top', (0,))
yr = S2l[1]   # (behind this y: the back)
ybot = [(0.082, 0.47), (0.078, 0.44), (0.064, 0.418), (0.035, 0.411), (0.0, 0.41)]
ybot = ybot + [(-x, z) for x, z in ybot[::-1][1:]]
# (the tongue's sides go up and narrow in to the back of the neck under the collar: straight up, its top corners
#  reached the shoulder's ridge and showed from the side as white wedges with a torn edge)
ytop = [(0.082, 0.52), (0.07, 0.545), (0.05, 0.562), (0.045, 0.60)]   # (its top corners meet the collar's foot, z ~0.565 at the back)
ctrl = [surf(-x, z, 'back', (0,)) for x, z in ytop[::-1]] + [surf(x, z, 'back', (0, 1)) for x, z in ybot] + \
       [surf(x, z, 'back', (0,)) for x, z in ytop]
YK = curve(ctrl, smooth=8)
bx = np.array([x for x, _ in ybot]); bz = np.array([z for _, z in ybot]); o = np.argsort(bx)
zb = np.interp(P[:, 0], bx[o], bz[o])   # (np.interp wants rising x)
xw = np.interp(P[:, 2], [z for _, z in ytop], [x for x, _ in ytop])   # (the sides' half width up the tongue)
back = (P[:, 1] > yr) & (P[:, 2] > zb) & (np.abs(P[:, 0]) < xw) & np.isin(LAB, (0, 1)) & (P[:, 2] > 0.35)
dY = dist_to(YK, np.isin(LAB, (0, 1)), far=0.03)
fill = back.astype(float) * np.clip((dY) / 0.0004 + 0.5, 0, 1)
paint(np.maximum(fill, aa(dY, 0.0004) * back), WHITE)
pip = aa(dY - (GAP + CORD / 2), CORD / 2) * (~back); PIPE(pip)
groove = np.maximum(groove, np.exp(-(dY / 0.0008) ** 2) * (P[:, 1] > yr))

# ---- seams: chest and back V's, the placket's edges
def seam_curve(ctrl, sel=None, strength=1.0):
    global groove
    C = curve(ctrl, smooth=8); d = dist_to(C, sel, far=0.01)
    groove = np.maximum(groove, strength * np.exp(-(d / 0.0008) ** 2))
torso = LAB == 0
for z_out, z_in in ((0.405, 0.315), (0.24, 0.155)):
    for s in (1, -1):
        seam_curve([surf(s * 0.165, z_out, 'front'), surf(s * 0.08, (z_out + z_in) / 2 + 0.01, 'front'), surf(s * 0.02, z_in + 0.006, 'front')], torso)
for s in (1, -1):
    seam_curve([surf(s * 0.175, 0.37, 'back'), surf(s * 0.09, 0.27, 'back'), surf(s * 0.005, 0.168, 'back')], torso)

# ---- placket: the zip flap from the collar down the front to the crotch, its edge just left of the centre (a sharp
# fold line, a shadow under the flap's edge and a faint sheen on the flap, as on the reference)
fr = np.isin(LAB, (0, 3, 4)) & (P[:, 1] < 0) & (np.abs(P[:, 0]) < 0.06)
PX = 0.012
PL = curve([surf(PX, 0.545, 'front'), surf(PX, 0.40, 'front'), surf(PX, 0.25, 'front'), surf(PX, 0.10, 'front'),
            surf(PX, 0.0, 'front', (0, 3, 4)), surf(PX * 0.6, -0.045, 'front', (0, 3, 4))], smooth=8)
dP = dist_to(PL, fr, far=0.02, tang=True)
sgn = np.sign(P[:, 0] - np.interp(P[:, 2], PL[::-1, 2], PL[::-1, 0]))
zok = fr & (P[:, 2] < 0.55) & (P[:, 2] > -0.05)
groove = np.maximum(groove, zok * np.exp(-(dP / 0.0007) ** 2))
col *= (1 - 0.16 * (zok & (sgn < 0)) * np.exp(-dP / 0.0025))[:, None]
col *= (1 + 0.05 * (zok & (sgn > 0)) * np.exp(-dP / 0.004))[:, None]

# ---- belt: a strap round the waist with stitched edges and a little shade under it
Z0, Z1 = 0.068, 0.108
zb_ = P[:, 2]; waist = np.isin(LAB, (0, 3, 4)).astype(float)   # (all the way round: Adi)
wb = np.clip((zb_ - Z0) / 0.0004 + 0.5, 0, 1) * np.clip((Z1 - zb_) / 0.0004 + 0.5, 0, 1) * waist
paint(wb, BELT); beltm = wb
for zz in (Z0, Z1): groove = np.maximum(groove, waist * np.exp(-((zb_ - zz) / 0.0008) ** 2))
for zz in (Z0 + 0.003, Z1 - 0.003):
    dash = (np.sin(2 * np.pi * np.arctan2(P[:, 1], P[:, 0]) * 0.16 / 0.004) > -0.2)
    groove = np.maximum(groove, 0.45 * waist * dash * np.exp(-((zb_ - zz) / 0.0004) ** 2))
sh = waist * np.exp(-np.maximum(Z0 - zb_, 0) / 0.005) * (zb_ < Z0)
col *= (1 - 0.18 * sh)[:, None]
if CREW:   # the trousers part in charcoal below the belt (not tinted: the same on every team), a thin trim stripe down each leg
    below = np.isin(LAB, (0, 3, 4)) * np.clip((Z0 - zb_) / 0.0004 + 0.5, 0, 1)
    paint(below, CHAR)
    for s_, CL_ in CLS:
        d_ = dist_to(CL_, np.isin(LAB, (0, 3, 4)) & (SIDE == s_), far=0.03)
        paint(np.clip((0.004 - d_) / 0.0004 + 0.5, 0, 1) * (zb_ < Z0), WHITE)
# the strap's end: a tab edge on the front, left of the centre
tab = torso & (P[:, 1] < -0.06) & (zb_ > Z0) & (zb_ < Z1)
groove = np.maximum(groove, tab * np.exp(-((P[:, 0] - 0.045) / 0.0008) ** 2))

# ---- cloth: a faint low-frequency mottling so the red is not a flat CG fill
rng = np.random.default_rng(3); G = rng.random((48, 48, 48)).astype(np.float32)
def vnoise(p, f):
    q = p * f + 50.0; i = np.floor(q).astype(int); t = q - i; t = t * t * (3 - 2 * t); out = 0
    for dx in (0, 1):
        for dy in (0, 1):
            for dz in (0, 1):
                w = (t[:, 0] if dx else 1 - t[:, 0]) * (t[:, 1] if dy else 1 - t[:, 1]) * (t[:, 2] if dz else 1 - t[:, 2])
                out = out + w * G[(i[:, 0] + dx) % 48, (i[:, 1] + dy) % 48, (i[:, 2] + dz) % 48]
    return out * 2 - 1
col *= (1 + 0.035 * vnoise(P, 9) + 0.015 * vnoise(P, 40))[:, None]
col *= (1 - 0.12 * groove)[:, None]

img = np.zeros((R, R, 3), np.float32); img[M] = np.clip(col, 0, 1)
full = np.zeros((R, R, 3), np.float32); full[M] = np.stack([groove, cord, beltm], 1)
# two solid swatches in an empty corner of the layout: white (collar, cuffs) and red (placket, ankle cuffs)
sw = R // 64
for k, c in enumerate((WHITE, RED)):
    x0 = R // 16 + k * 2 * sw; img[R // 64:R // 64 + sw, x0:x0 + sw] = c; M[R // 64:R // 64 + sw, x0:x0 + sw] = True
pu = np.array([[(R // 16 + k * 2 * sw + sw / 2) / R, 1 - (R // 64 + sw / 2) / R] for k in range(2)])
img = bleed(img, M, 10)
os.makedirs(OUT, exist_ok=True)
Image.fromarray((np.clip(img, 0, 1) * 255 + 0.5).astype(np.uint8)).save(f'{OUT}/suit_albedo_game.png')
np.save(f'{OUT}/patch_uv.npy', pu)
lines = cv2.resize(full, (2048, 2048), interpolation=cv2.INTER_AREA)
Image.fromarray((np.clip(lines, 0, 1) * 255 + 0.5).astype(np.uint8)).save(f'{OUT}/suit_lines.png')
np.save(f'{OUT}/suit_paint_dbg.npy', np.c_[P[::50], LAB[::50]])
print('wrote', OUT, flush=True)
