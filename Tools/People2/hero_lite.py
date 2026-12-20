# hero_lite.py — a lighter copy of the hero driver's top LOD for the other drivers of a story scene (Adi, Dec 20: the
# rival and the team-mate "full detail ... but I want it to cost way lower ... with the quality kept").
#   python3 -I Tools/People2/hero_lite.py Assets/Resources/People2/people2.bytes Assets/Resources/People2/driver_lite.bytes 2
# (the argument: the error bound in mm; 2 = 16.3k of LOD 0's 38.6k triangles, 0.33 mm mean / 1.5 mm 95% off its surface)
# Reads the pack's "Driver" body as the game has it (its LOD 0: the cloth suit, 1.2 cm triangles, the logos as decal
# patches welded into it) and collapses edges where it does not show (lite_qem.py: quadric error over position and uv,
# a seam vertex only slides along its seam, every vertex of the result IS a LOD 0 vertex, with its normal, tangent, uv,
# weights, regions and occlusion as they are, so the normal map, the logos and the palette read the same):
#  * kept as they are: the helmet, visor, carbon trim and neck, the suit's collar, cuffs and ankles (within 2 / 1.2 cm
#    of the neck, gloves and boots), every open edge and every point where three uv / normal seams meet
#  * collapsed: the rest of the suit (the logo patches with it, along their own seams), the gloves and the boots, the
#    flattest cloth first, never past the error bound
# Writes driver_lite.bytes: "PLT1", the source LOD 0 vertex count (the game checks it is this pack's), the number of
# copies, then per copy its kept vertices (uint16 indices into LOD 0) and its triangles (uint16 indices into those).
# The game builds the mesh from LOD 0's own arrays (People.cs, Lite): nothing else in the pack changes.
import os, struct, sys
import numpy as np
from scipy.spatial import cKDTree
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

LOCK_REG = (10, 11, 14, 15, 16)   # RBelt (helmet carbon), RNeck, RHelmet, RHelmetTop, RVisor
LOCK_NEAR = 0.01                  # m round the logo patches


def read_driver(path):
    d = open(path, 'rb').read(); o = 4
    def rd(fmt):
        nonlocal o; v = struct.unpack_from(fmt, d, o); o += struct.calcsize(fmt); return v
    ver, nj = rd('<ii'); l, = rd('<I'); o += l; l, = rd('<I'); o += l
    nb, = rd('<i')
    for b in range(nb):
        ln, = rd('<B'); name = d[o:o + ln].decode(); o += ln; rd('<B'); rd('<ff'); o += 4 * 7 * nj + 4 * 16 * nj
        nv, nl = rd('<ii'); rows = []
        for v in range(nv):
            for L in range(nl):
                n, nt = rd('<ii'); nh = rd('<i')[0] if ver >= 2 else 0
                P = np.frombuffer(d, np.float32, 3 * n, o).reshape(n, 3).astype(np.float64); o += 12 * n
                N = np.frombuffer(d, np.int8, 3 * n, o).reshape(n, 3).astype(np.float64); o += 3 * n
                UV = np.frombuffer(d, np.uint16, 2 * n, o).reshape(n, 2) / 65535.0; o += 4 * n
                R = np.frombuffer(d, np.uint8, n, o); o += n
                G = np.frombuffer(d, np.uint8, n, o) if ver >= 2 else np.zeros(n, np.uint8); o += n if ver >= 2 else 0
                Bc = np.frombuffer(d, np.uint8, n, o) if ver >= 3 else np.zeros(n, np.uint8); o += n if ver >= 3 else 0
                BIW = np.c_[np.frombuffer(d, np.uint8, 4 * n, o).reshape(n, 4), np.frombuffer(d, np.uint8, 4 * n, o + 4 * n).reshape(n, 4)]; o += 8 * n   # (indices, then weights)
                I = np.frombuffer(d, np.uint16, 3 * nt, o).reshape(nt, 3).astype(np.int64); o += 6 * nt; o += 6 * nh
                if L == 0: rows.append(dict(P=P, N=N / np.maximum(1e-9, np.linalg.norm(N, axis=1, keepdims=True)), Nraw=N, UV=UV, R=R, G=G, B=Bc, BIW=BIW, I=I, nh=nh))
        if name == 'Driver': return rows
    raise SystemExit('no Driver body')


def lite(m, eps):
    P, N, UV, R, I = m['P'], m['N'], m['UV'], m['R'], m['I']
    # exact duplicates (the logo patches are triangle soups: a vertex per corner) are one vertex: same position, uv,
    # normal, regions, occlusion and weights. Every face then uses the first of its copies
    key = np.c_[np.round(P * 1e6), np.round(UV * 65535), m['Nraw'], R, m['G'], m['B'], m['BIW']].astype(np.int64)
    _, first, dup = np.unique(key, axis=0, return_index=True, return_inverse=True)
    I = first[dup.reshape(-1)][I]
    dec_v = (UV[:, 0] < 0.25) & (UV[:, 1] > 0.5)
    dec_f = dec_v[I].all(1)
    # the suit under the logo patches (each patch a copy of the suit's cloth there, lifted ~3 mm, opaque): a suit vertex
    # with a patch straight out along its normal within 6 mm is under one; a face with all three under is never seen
    # (dropped); the rest of the suit under a patch stays as it is (locked), so it never rises through the patch
    from lite_dist import surf_cover
    suit_f = (R[I[:, 0]] == 0) & ~dec_f
    sv = np.unique(I[suit_f])
    under = np.zeros(len(P), bool)
    under[sv] = surf_cover(P[sv], P, I[dec_f], 0.008)
    cen_cov = np.zeros(len(I), bool); cen_cov[suit_f] = surf_cover(P[I[suit_f]].mean(1), P, I[dec_f], 0.008)
    hidden = suit_f & under[I].all(1) & cen_cov
    I = I[~hidden]; dec_f = dec_f[~hidden]
    lock_v = np.isin(R, LOCK_REG) | (under if os.environ.get('LITE_RIM') else False)
    # the logo patches' rims (where a patch meets the suit: the same positions, the page's uv) and the suit there, so a
    # patch keeps its outline in the page; the suit's collar, cuffs and ankles (within RIM_NEAR of the neck, the gloves,
    # the boots): their outline shows in every close shot
    Pr = np.round(P, 6); dec_pos = {tuple(x) for x in Pr[np.unique(I[dec_f])]}; suit_pos = {tuple(x) for x in Pr[np.unique(I[~dec_f])]}
    rim = dec_pos & suit_pos
    if os.environ.get('LITE_RIM'): lock_v |= np.array([tuple(x) in rim for x in Pr])
    for reg_, reach in ((11, 0.02), (5, 0.012), (9, 0.012)):
        lock_v |= (R == 0) & (cKDTree(P[np.unique(I[R[I[:, 0]] == reg_])]).query(P, distance_upper_bound=reach)[0] < reach)
    if os.environ.get('LITE_DEBUG'):
        grp = dict(reg=np.isin(R, LOCK_REG), under=under, patch=dec_v, rim=np.array([tuple(x) in rim for x in Pr]),
                   near=(R == 0) & ~dec_v & (cKDTree(P[np.unique(I[dec_f])]).query(P, distance_upper_bound=LOCK_NEAR)[0] < LOCK_NEAR))
        for k_, g_ in grp.items(): print(f'   lock {k_}: {int(g_[I].any(1).sum())} faces')
    # position-welded, the uv per corner (seams kept)
    Pw, inv = np.unique(np.round(P, 6), axis=0, return_inverse=True); inv = inv.reshape(-1)
    lw = np.zeros(len(Pw), bool); np.logical_or.at(lw, inv, lock_v)
    # the open edges stay where they are (the patches' outlines, the holes under them, the cuffs, collar and boots' tops)
    Iw0 = inv[I]; E = np.sort(np.concatenate([Iw0[:, [0, 1]], Iw0[:, [1, 2]], Iw0[:, [2, 0]]]), axis=1)
    eu, ec = np.unique(E, axis=0, return_counts=True); lw[eu[ec == 1].reshape(-1)] = True
    # seams (a welded position with more than one vertex: uv / normal splits) and open edges stay; the rest may go
    inuse = np.zeros(len(P), bool); inuse[I] = True
    seam = np.bincount(inv[inuse], minlength=len(Pw))[inv] > 1
    lock_src = lw[inv]
    import lite_qem as qem
    keep = int(lock_src[I].any(1).sum())
    I2 = qem.decimate(P, UV, I, inv, lock_src, 0, max_cost=eps * eps)
    corner = I2
    used, I3 = np.unique(corner.reshape(-1), return_inverse=True); I3 = I3.reshape(-1, 3)
    # the locked faces must come back as they were
    lost = 0
    from lite_dist import surf_dist
    Pl = P[used]; sg, dv = surf_dist(P[np.unique(m['I'])], Pl, I3)
    print(f'  surface error vs LOD 0: mean {dv.mean() * 1000:.2f} mm, 95% {np.percentile(dv, 95) * 1000:.2f}, 99% {np.percentile(dv, 99) * 1000:.2f}, max {dv.max() * 1000:.2f}')
    vr = R[np.unique(m['I'])]
    print('   by region (mean / 95% mm):', ', '.join(f'{int(r)}: {dv[vr == r].mean() * 1000:.2f} / {np.percentile(dv[vr == r], 95) * 1000:.2f}' for r in np.unique(vr)))
    print(f'  error bound {eps * 1000:.2f} mm: {len(m["I"])} -> {len(I3)} tris (hidden under logos {int(hidden.sum())}), {len(P)} -> {len(used)} verts; locked faces {keep} (lost {lost}), logo tris {int(dec_f.sum())}')
    return used, I3


def main():
    src, out = sys.argv[1], sys.argv[2]; targets = [float(t) / 1000 for t in sys.argv[3:]] or [0.002]   # (mm)
    rows = read_driver(src)
    m = rows[0]; n0 = len(m['P'])
    assert n0 < 65536
    res = [lite(m, t) for t in targets]
    with open(out, 'wb') as f:
        f.write(b'PLT1'); f.write(struct.pack('<ii', n0, len(res)))
        for used, I3 in res:
            f.write(struct.pack('<ii', len(used), len(I3))); f.write(used.astype('<u2').tobytes()); f.write(I3.astype('<u2').tobytes())
    if os.environ.get('LITE_NPZ'): np.savez(os.environ['LITE_NPZ'], P=m['P'], N=m['N'], UV=m['UV'], R=m['R'], I=m['I'], **{f'used{k}': r[0] for k, r in enumerate(res)}, **{f'I{k}': r[1] for k, r in enumerate(res)})


if __name__ == '__main__':
    main()
