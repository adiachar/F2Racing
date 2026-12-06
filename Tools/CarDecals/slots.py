# Tools/CarDecals/slots.py — where the stickers go on the car (one table for the game and the offline preview).
# Every slot is a box in the car's object space (model units, after CarModel.LowerBody): u, v = the sticker's own
# 0..1 coordinates (affine in the position: projected flat, as a real sticker is laid on from one side), w = 0..1
# through the box's thickness (so a slot never inks a surface of another slot). The `out` axis is the side the
# sticker faces (the facing test, and which slot a vertex belongs to). A single-skin part (wings, endplates) is the
# same triangles seen from both sides: `twin` is the slot its back face uses (its own reading direction).
# role: 0..3 the car's sponsors 1..4, 4 the team's name, 5 the team badge, 6 the race number.
# make_decals.py writes Assets/Scripts/Car/CarDecalsSlots.cs from this table (the C# tags the mesh vertices with the
# slot index at load and sends the rows to the shader).
import numpy as np

def box(name, role, origin, eu, ev, ew, size, depth, out, parts=(0, 1, 2), twin=0, panel=0.0, nmin=0.3):
    """origin: the sticker's bottom-left corner as seen by its reader; eu / ev: reading right / up (unit vectors);
    size: (width, height); depth: (w0, w1) along ew from origin's plane; out: the facing direction"""
    o = np.array(origin, float); eu = np.array(eu, float); ev = np.array(ev, float); ew = np.array(ew, float)
    W, H = size; d0, d1 = depth
    U = np.append(eu / W, -o @ eu / W); V = np.append(ev / H, -o @ ev / H)
    Wr = np.append(ew / (d1 - d0), -(o @ ew + d0) / (d1 - d0))
    return dict(name=name, role=role, U=U, V=V, W=Wr, out=np.array(out, float) / np.linalg.norm(out), parts=parts,
                twin=twin, panel=panel, nmin=nmin)

def slanted(row, k_by_z):
    """v row with a slope: v -= k * z / H (lines of constant v rise k per unit z)"""
    r = row.copy(); r[2] -= k_by_z * r[1]; return r

def build():
    S = []
    def side(name, role, z0, z1, ybot, h, slope, x0, x1, twin_role=None, panel=0.0, parts=(0, 1, 2), nmin=0.3):
        # a sticker on a side face (x projection), read from outside the car; slope: dy/dz of its baseline
        L = z1 - z0
        for sx in (1, -1):
            if sx > 0: s = box(name + '_R', role, (x0, ybot, z0), (0, 0, 1), (0, 1, 0), (1, 0, 0), (L, h), (0, x1 - x0), (1, 0, 0), parts, panel=panel, nmin=nmin)
            else:      s = box(name + '_L', role, (-x0, ybot, z1), (0, 0, -1), (0, 1, 0), (-1, 0, 0), (L, h), (0, x1 - x0), (-1, 0, 0), parts, panel=panel, nmin=nmin)
            if slope:  # baseline y = ybot + slope * (z - z0)
                s['V'][2] -= slope / h; s['V'][3] += slope * z0 / h
            S.append(s)
            if twin_role is not None:   # the inside face of the same skin: read from inside (u runs the other way)
                if sx > 0: t = box(name + 'i_R', twin_role, (x0, ybot, z1), (0, 0, -1), (0, 1, 0), (1, 0, 0), (L, h), (0, x1 - x0), (-1, 0, 0), parts, panel=panel, nmin=nmin)
                else:      t = box(name + 'i_L', twin_role, (-x0, ybot, z0), (0, 0, 1), (0, 1, 0), (-1, 0, 0), (L, h), (0, x1 - x0), (1, 0, 0), parts, panel=panel, nmin=nmin)
                if slope: t['V'][2] -= slope / h; t['V'][3] += slope * z0 / h
                S.append(t)
    # sidepods: the title sponsor big along the pod side (baseline rising 0.10 per unit z towards the inlet)
    side('SP', 0, -0.42, 0.34, 0.300, 0.19, 0.10, 0.45, 0.78)
    # the shark fin on the engine cover (thin from z -1.2 to -0.7): the race number at its rear, the team's name ahead
    side('FIN', 6, -1.18, -0.94, 0.665, 0.16, 0.0, -0.005, 0.07, nmin=0.5)
    side('EC', 4, -0.92, -0.42, 0.695, 0.125, 0.0, -0.005, 0.13, nmin=0.4)
    # the engine cover's flank low down (the coke-bottle wall, |x| ~0.27): sponsor 4
    side('ECL', 3, -1.18, -0.62, 0.452, 0.14, 0.0, 0.17, 0.40, nmin=0.5)
    # nose sides: sponsor 2 along the nose, following its falling top line
    side('NS', 1, 1.50, 2.02, 0.405, 0.13, -0.10, 0.06, 0.24, nmin=0.45)
    # chassis side ahead of the cockpit, under the halo's front: sponsor 3
    side('CS', 2, 0.94, 1.38, 0.47, 0.11, 0.0, 0.10, 0.28, nmin=0.45)
    # rear wing endplates (|x| 0.54): a panel in the team colour with sponsor 2 outside, the team's name inside (chase cam)
    side('EP', 1, -1.99, -1.56, 0.745, 0.1075, 0.0, 0.44, 0.66, twin_role=4, panel=1.0, nmin=0.4)
    # front wing endplates (|x| ~0.57, y 0.19-0.40): the team's name outside, sponsor 2 inside
    side('FEP', 4, 2.15, 2.63, 0.235, 0.12, 0.0, 0.45, 0.70, twin_role=1, nmin=0.4)
    # sidepod tops: sponsor 2, read from beside the car (text up towards the centre line)
    for sx in (1, -1):
        L, H = 0.66, 0.165
        if sx > 0: S.append(box('SPT_R', 2, (0.565, 0.45, -0.44), (0, 0, 1), (-1, 0, 0), (0, 1, 0), (L, H), (0, 0.32), (0, 1, 0), nmin=0.35))
        else:      S.append(box('SPT_L', 2, (-0.565, 0.45, 0.22), (0, 0, -1), (1, 0, 0), (0, 1, 0), (L, H), (0, 0.32), (0, 1, 0), nmin=0.35))
    # nose top: the team badge (read from the cockpit) and the race number (read from in front, TV head-on)
    S.append(box('NT', 5, (-0.075, 0.45, 1.30), (1, 0, 0), (0, 0, 1), (0, 1, 0), (0.15, 0.15), (0, 0.35), (0, 1, 0), nmin=0.45))
    S.append(box('NN', 6, (0.08, 0.33, 2.157), (-1, 0, 0), (0, 0, -1), (0, 1, 0), (0.16, 0.107), (0, 0.28), (0, 1, 0), nmin=0.4))
    # rear wing flap (steep, ~34 deg): its rear face (what the chase cam sees) carries the title sponsor, read from
    # behind; ev runs up the flap towards its top edge. Its front (top) face sponsor 2, read from behind and above with
    # the wing open (Dec 2026: the flap then lies almost flat on the straights and the chase cam looks down on that face;
    # read from in front, it showed upside down there): ev runs down the flap, towards its leading edge, and the sticker
    # is the flap's own chord tall (9.5 cm, 4:1: the 15.5 cm box ran off the flap and cut the letters).
    fe = np.array((0, 0.555, -0.832)); fn = np.array((0, -0.832, -0.555))
    S.append(box('RWF', 0, (-0.31, 0.853, -1.887), (1, 0, 0), fe, fn, (0.62, 0.155), (-0.05, 0.05), fn, nmin=0.3))
    S.append(box('RWFi', 1, tuple(np.array((-0.19, 0.853, -1.887)) + 0.093 * fe), (1, 0, 0), -fe, -fn, (0.372, 0.093), (-0.05, 0.05), -fn, nmin=0.3))
    # main plane top: the team's name, read from behind
    S.append(box('RWM', 4, (-0.28, 0.70, -1.86), (1, 0, 0), (0, 0, 1), (0, 1, 0), (0.56, 0.14), (0, 0.17), (0, 1, 0), nmin=0.3))
    # twins: index of the back-face slot (1-based, 0 = none): X <-> Xi, X_R <-> Xi_R
    names = [s['name'] for s in S]
    def partner(n):
        base, suf = (n[:-2], n[-2:]) if n[-2:] in ('_R', '_L') else (n, '')
        other = base[:-1] + suf if base.endswith('i') else base + 'i' + suf
        return names.index(other) + 1 if other in names else 0
    for s_ in S: s_['twin'] = partner(s_['name'])
    return S

SLOTS = build()

def tag_tris(P, F, mid, N=None):
    """slot index (1-based, 0 none) per TRIANGLE: a slot whose box the triangle overlaps (any part of it: a big
    triangle over a small sticker counts) and that the face looks out of, the best-facing one. The mesh's vertices are
    then split so every triangle's three vertices carry its own slot (CarDecals.Split)."""
    T = P[F]; fn = np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]); fn /= np.linalg.norm(fn, axis=1)[:, None] + 1e-20
    if N is not None:   # orient by the stored normals (the winding of a single-skin part can be either way)
        flip = (fn * N[F].sum(1)).sum(1) < 0; fn[flip] *= -1
    best = np.zeros(len(F), int); bestd = np.full(len(F), -1.0)
    for k, s in enumerate(SLOTS):
        if mid not in s['parts']: continue
        u = T @ s['U'][:3] + s['U'][3]; v = T @ s['V'][:3] + s['V'][3]; w = T @ s['W'][:3] + s['W'][3]
        ok = (u.max(1) > 0) & (u.min(1) < 1) & (v.max(1) > 0) & (v.min(1) < 1) & (w.max(1) > 0) & (w.min(1) < 1)
        d = fn @ s['out']
        ok &= d > s['nmin']
        better = ok & (d > bestd)
        best[better] = k + 1; bestd[better] = d[better]
    return best
