# collar.py — a clean stand-up collar for the driver suit (the draped neckband piece had a ragged top edge: Adi's
# reference has a smooth white collar). Built on the suit's own neckline (its open boundary loop at the neck),
# smoothed, raised 3.4 cm along the neck and drawn in to hug it, with a rolled top lip and an inner face.
#   python3 collar.py <in_dir: suit_uv_fit.obj, anny_adi.npz> <out: collar.obj>
import sys, os, numpy as np
from scipy.ndimage import gaussian_filter1d
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from posmap import read_obj
IN, OUT = sys.argv[1], sys.argv[2]
V, VT, T, TT = read_obj(f'{IN}/suit_uv_fit.obj')
E = np.sort(np.concatenate([T[:, [0, 1]], T[:, [1, 2]], T[:, [2, 0]]]), axis=1)
u, c = np.unique(E, axis=0, return_counts=True); B = u[c == 1]
B = B[(V[B[:, 0], 2] > 0.5) & (V[B[:, 1], 2] > 0.5)]
# walk the loop
nb = {}
for a, b in B: nb.setdefault(a, []).append(b); nb.setdefault(b, []).append(a)
start = B[0, 0]; loop = [start]; prev = None; cur = start
while True:
    nx = [x for x in nb[cur] if x != prev]
    if not nx or nx[0] == start: break
    prev, cur = cur, nx[0]; loop.append(cur)
L = V[loop]
print('neckline loop', len(L), 'verts, z', L[:, 2].min().round(3), L[:, 2].max().round(3))
A = np.load(f'{IN}/anny_adi.npz', allow_pickle=True); J = {n: A['h'][i] for i, n in enumerate(A['names'])}
a0 = J['neck_01']; a1 = J['head']; ax = (a1 - a0) / np.linalg.norm(a1 - a0)
# resample the loop evenly by angle round the neck axis, smooth it
ctr = L.mean(0)
e1 = np.array([1.0, 0, 0]); e1 -= ax * (e1 @ ax); e1 /= np.linalg.norm(e1); e2 = np.cross(ax, e1)
rel = L - ctr; th = np.arctan2(rel @ e2, rel @ e1); o = np.argsort(th); th = th[o]; L = L[o]
NA = 128; tq = np.linspace(-np.pi, np.pi, NA, endpoint=False)
thx = np.r_[th - 2 * np.pi, th, th + 2 * np.pi]; Lx = np.r_[L, L, L]
R0 = np.stack([np.interp(tq, thx, Lx[:, k]) for k in range(3)], 1)
R0 = gaussian_filter1d(R0, 3, axis=0, mode='wrap')
# neck radius (body) round the collar's height, to keep it off the skin
bv = A['v']; hh = (bv - ctr) @ ax; rr = np.linalg.norm((bv - ctr) - np.outer(hh, ax), axis=1)
Hc = 0.034
bth = np.arctan2((bv - ctr) @ e2, (bv - ctr) @ e1); near = rr < 0.11
def body_r(th, h):
    """the body's radius (skin, neck) round the axis in direction th at height h along it"""
    d = np.abs(((bth[near] - th + np.pi) % (2 * np.pi)) - np.pi) < 0.08
    m = d & (np.abs(hh[near] - h) < 0.005)
    return np.percentile(rr[near][m], 85) if m.sum() > 2 else 0.0
def ring(t, inward, lift):
    """a ring at fraction t of the height: the neckline raised along the axis and drawn towards it"""
    rel = R0 - ctr; h = rel @ ax; rd = rel - np.outer(h, ax); r = np.linalg.norm(rd, axis=1); d = rd / r[:, None]
    hb = h + Hc * t + lift; ang = np.arctan2(d @ e2, d @ e1)
    rb = np.array([body_r(a_, h_) for a_, h_ in zip(ang, hb)])
    rb = gaussian_filter1d(np.maximum.reduce([np.roll(rb, k) for k in range(-3, 4)]), 4, mode='wrap')
    rt = gaussian_filter1d(np.minimum(np.maximum(r * (1 - 0.16 * t), rb + 0.005), r), 3, mode='wrap') - inward
    return ctr + np.outer(h + Hc * t + lift, ax) + d * rt[:, None]
rings = [ring(t, 0, 0) for t in np.linspace(0, 1, 7)]
# the lip: rolls over the top and back down inside
rings += [ring(1, 0.0015, 0.0012), ring(1, 0.0032, 0.0008), ring(1, 0.004, -0.0005), ring(0.75, 0.004, 0)]
Vc = np.concatenate(rings); F = []
for k in range(len(rings) - 1):
    for i in range(NA):
        a = k * NA + i; b = k * NA + (i + 1) % NA; c_ = (k + 1) * NA + (i + 1) % NA; d = (k + 1) * NA + i
        F.append((a, b, c_, d))
# outward facing: check the first quad's normal against the radial direction
q = F[0]; n = np.cross(Vc[q[1]] - Vc[q[0]], Vc[q[3]] - Vc[q[0]])
if n @ (Vc[q[0]] - ctr - ax * ((Vc[q[0]] - ctr) @ ax)) < 0: F = [f[::-1] for f in F]
with open(OUT, 'w') as f:
    f.write('o collar\n')
    for p in Vc: f.write('v %.6f %.6f %.6f\n' % tuple(p))
    f.write('vt 0.5 0.5\n')
    for q in F: f.write('f ' + ' '.join('%d/1' % (i + 1) for i in q) + '\n')
print('wrote', OUT, len(Vc), 'verts')
