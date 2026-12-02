# glove_tuck.py — the gloves' gauntlets tucked inside the suit sleeves (Adi: "the gloves wrist section should be hidden
# behind the dress as in the reference"): every glove vertex under the sleeve is drawn in to 3 mm inside the sleeve's
# own radius in its direction round the forearm; past the sleeve end it stays that slim to the wrist and blends back over the start of the hand.
# Same vertices, uvs and faces as the input (the paint and the skinning do not change). Anny frame.
#   python3 glove_tuck.py <gloves_lod1.obj> <suit_lod0.obj> <anny_adi.npz> <out.obj>
import sys, numpy as np
src, suit, npz, out = sys.argv[1:5]
G = np.array([l.split()[1:4] for l in open(src) if l.startswith('v ')], float)
V = np.array([l.split()[1:4] for l in open(suit) if l.startswith('v ')], float)
A = np.load(npz, allow_pickle=True); J = {n: A['h'][i] for i, n in enumerate(A['names'])}
G2 = G.copy(); moved = 0
for s, sd in ((1.0, 'l'), (-1.0, 'r')):
    H = J['hand_' + sd]; E = J['lowerarm_' + sd]; ax = (H - E) / np.linalg.norm(H - E)
    e1 = np.cross(ax, [0, 0, 1.0]); e1 /= np.linalg.norm(e1); e2 = np.cross(ax, e1)
    def cyl(P):
        d = P - H; t = d @ ax; q = d - np.outer(t, ax); return t, np.linalg.norm(q, axis=1), np.arctan2(q @ e2, q @ e1)
    vs = V[(V[:, 0] * s > 0.25)]; ts, rs, th_s = cyl(vs); keep = (rs < 0.08) & (ts < 0.0) & (ts > -0.25); ts, rs, th_s = ts[keep], rs[keep], th_s[keep]
    tend = ts.max()                                            # the sleeve's open end (along the forearm, from the wrist)
    T0, T1 = max(tend, -0.008), 0.012                          # (slim to the wrist joint, free on the hand)
    gi = np.where(G[:, 0] * s > 0)[0]; tg, rg, thg = cyl(G[gi])
    for k, i in enumerate(gi):
        t = tg[k]
        if t > T1: continue
        tq = min(t, tend - 0.004)
        dth = np.abs(((th_s - thg[k] + np.pi) % (2 * np.pi)) - np.pi)
        m = (np.abs(ts - tq) < 0.012) & (dth < 0.45)
        if m.sum() < 2: m = (np.abs(ts - tq) < 0.02) & (dth < 0.8)
        if not m.any(): continue
        cap = np.percentile(rs[m], 25) - (0.003 if t <= tend else 0.002)
        if rg[k] <= cap: continue
        # (past the sleeve end the gauntlet stays as slim as the cuff's opening to the wrist, then blends back to the
        #  glove's own shape over the start of the hand: Adi, "it should not be wide at the wrist")
        w = 1.0 if t <= T0 else 1.0 - (t - T0) / (T1 - T0); w = w * w * (3 - 2 * w)
        rn = rg[k] + (cap - rg[k]) * w
        d = G[i] - H; q = d - (d @ ax) * ax
        G2[i] = H + (d @ ax) * ax + q / max(rg[k], 1e-9) * rn; moved += 1
with open(out, 'w') as f:
    vi = 0
    for l in open(src):
        if l.startswith('v '): f.write('v %.6f %.6f %.6f\n' % tuple(G2[vi])); vi += 1
        else: f.write(l)
print('glove_tuck: moved', moved, 'of', len(G))
