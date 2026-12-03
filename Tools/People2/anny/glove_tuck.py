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
# ---- relaxed fingers (Adi: "he is widening his fingers on the left hand"): the game's rig has no finger bones, so the
# gloves' fingers are posed here, in the mesh itself: each finger curled a little at its three joints towards the palm
# and drawn in towards the middle finger (no spread), the thumb in a touch; linear blend skinning by the body's own
# finger weights (4 nearest body vertices of the hand)
from scipy.spatial import cKDTree
names = [str(x) for x in A['names']]; Hh = A['h']; Tt = A['t']; par = A['par']; BV = A['v']; WI = A['wi']; WW = A['ww']
def rot(k, ang):
    k = k / np.linalg.norm(k); K = np.array([[0, -k[2], k[1]], [k[2], 0, -k[0]], [-k[1], k[0], 0]])
    return np.eye(3) + np.sin(ang) * K + (1 - np.cos(ang)) * K @ K
CURL = {'index': (12, 22, 12), 'middle': (15, 25, 13), 'ring': (18, 27, 14), 'pinky': (21, 29, 14)}
CLOSE = 0.75   # (share of each finger's spread from the middle finger taken out)
for sd in ('l', 'r'):
    ji = {n: i for i, n in enumerate(names)}
    hand = ji['hand_' + sd]
    fj = [ji[n] for n in names if n.endswith('_' + sd) and n.split('_')[0] in ('index', 'middle', 'ring', 'pinky', 'thumb')]
    J_ = set(fj + [hand])
    # palm normal: across the knuckles x along the hand, signed to the palm's side
    along = Hh[ji['middle_01_' + sd]] - Hh[hand]; across = Hh[ji['index_01_' + sd]] - Hh[ji['pinky_01_' + sd]]
    npm = np.cross(along, across); npm /= np.linalg.norm(npm)
    if npm[0] * (1.0 if sd == 'l' else -1.0) > 0: npm = -npm   # (the rest pose's palms face the thighs)
    # joint transforms (rest space): M_j = M_parent o rotation about the joint's head
    Mr = {hand: np.eye(3)}; Mt = {hand: np.zeros(3)}
    dmid = Tt[ji['middle_01_' + sd]] - Hh[ji['middle_01_' + sd]]
    for fg in ('index', 'middle', 'ring', 'pinky', 'thumb'):
        for k in (1, 2, 3):
            j = ji[f'{fg}_0{k}_{sd}']; p = par[j]; h = Hh[j]; d = Tt[j] - h; d /= np.linalg.norm(d)
            if fg == 'thumb':
                Rl = rot(np.cross(d, npm), np.radians((4, 8, 10)[k - 1]))
            else:
                Rl = rot(np.cross(d, npm), np.radians(CURL[fg][k - 1]))
                if k == 1 and fg != 'middle':      # draw the finger in towards the middle finger, in the palm's plane
                    dp = d - npm * (d @ npm); mp = dmid - npm * (dmid @ npm)
                    sa = np.arctan2(np.cross(dp, mp) @ npm, dp @ mp)
                    Rl = rot(npm, sa * CLOSE) @ Rl
            R0, t0 = Mr[p], Mt[p]
            # x -> M_p( Rl (x - h) + h ) = R0 Rl x + R0 (h - Rl h) + t0
            Mr[j] = R0 @ Rl; Mt[j] = R0 @ (h - Rl @ h) + t0
    # glove vertex weights from the body's hand vertices
    bw = np.zeros((len(BV), len(names)))
    for k in range(WI.shape[1]): np.add.at(bw, (np.arange(len(BV)), WI[:, k]), WW[:, k])
    onhand = bw[:, list(J_)].sum(1) > 0.5
    bidx = np.where(onhand)[0]; kd = cKDTree(BV[bidx])
    gi = np.where((G2 - Hh[hand]) @ (Hh[ji['middle_01_' + sd]] - Hh[hand]) > -0.01)[0]
    gi = gi[np.linalg.norm(G2[gi] - Hh[hand], axis=1) < 0.25]
    dd, nn = kd.query(G2[gi], 4); wv = 1 / np.maximum(dd, 1e-4); wv /= wv.sum(1, keepdims=True)
    W = np.einsum('vk,vkj->vj', wv, bw[bidx[nn]])
    out_ = np.zeros((len(gi), 3)); tot = np.zeros(len(gi))
    for j in J_:
        w = W[:, j]
        if j == hand: continue
        out_ += w[:, None] * (G2[gi] @ Mr[j].T + Mt[j]); tot += w
    out_ += (1 - tot)[:, None] * G2[gi]   # (the rest: the hand, the wrist, the forearm stay)
    G2[gi] = out_
    print('relaxed fingers', sd, len(gi), 'verts')
with open(out, 'w') as f:
    vi = 0
    for l in open(src):
        if l.startswith('v '): f.write('v %.6f %.6f %.6f\n' % tuple(G2[vi])); vi += 1
        else: f.write(l)
print('glove_tuck: moved', moved, 'of', len(G))
