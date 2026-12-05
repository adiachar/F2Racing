# Tools/CarMesh/resimplify.py — lighter car meshes with a bounded shape error (no visible change).
# Reads a car .bytes (F2M2, CarModel.cs format), simplifies the chosen parts with MeshLab's quadric edge collapse
# (pymeshlab) and writes the same parts (names, material ids, pivots, order) back. The error is bounded both ways:
# the part is reduced in small steps; after each step the original surface is measured against the new one and the
# new against the original, and a step that puts any spot further off than its limit (finer in front of the cockpit,
# where the driver looks from 1-3 m) is undone and the faces round that spot are locked; it stops when nothing more
# can go. Result (2026-12-05): car 129.4k -> 108.1k triangles, car_lod 38.8k -> 31.5k, car_far 14.8k -> 8.3k.
# Attributes are carried over from the original, not recomputed: normals (smooth groups split at the part's crease angle,
# each normal taken from the nearest original vertex of the same facing) and the vertex colours (baked AO in R / B,
# disc mask G, A) the same way, so the shading and the AO look as before.
# usage: python3 resimplify.py in.bytes out.bytes full|lod|far
import sys, struct, numpy as np
from scipy.spatial import cKDTree
import pymeshlab, trimesh

def load(path):
    d = open(path, 'rb').read(); o = 4; n, = struct.unpack_from('<i', d, o); o += 4; parts = []
    assert d[:4] == b'F2M2'
    for _ in range(n):
        l, = struct.unpack_from('<i', d, o); o += 4; nm = d[o:o + l].decode(); o += l
        mid, px, py, pz = struct.unpack_from('<i3f', d, o); o += 16
        nv, ni = struct.unpack_from('<ii', d, o); o += 8
        P = np.frombuffer(d, np.float32, nv * 3, o).reshape(-1, 3).copy(); o += nv * 12
        N = np.frombuffer(d, np.float32, nv * 3, o).reshape(-1, 3).copy(); o += nv * 12
        C = np.frombuffer(d, np.uint8, nv * 4, o).reshape(-1, 4).copy(); o += nv * 4
        F = np.frombuffer(d, np.int32, ni, o).reshape(-1, 3).copy(); o += ni * 4
        parts.append(dict(nm=nm, mid=mid, piv=(px, py, pz), P=P, N=N, C=C, F=F))
    return parts

def save(path, parts):
    with open(path, 'wb') as f:
        f.write(b'F2M2'); f.write(struct.pack('<i', len(parts)))
        for p in parts:
            b = p['nm'].encode(); f.write(struct.pack('<i', len(b))); f.write(b)
            f.write(struct.pack('<i3f', p['mid'], *p['piv']))
            f.write(struct.pack('<ii', len(p['P']), p['F'].size))
            f.write(p['P'].astype('<f4').tobytes()); f.write(p['N'].astype('<f4').tobytes())
            f.write(np.ascontiguousarray(p['C'], np.uint8).tobytes()); f.write(p['F'].astype('<i4').tobytes())

def compact(p):
    u = np.unique(p['F'])
    if len(u) == len(p['P']): return p
    mp = -np.ones(len(p['P']), np.int64); mp[u] = np.arange(len(u))
    return dict(p, P=p['P'][u], N=p['N'][u], C=p['C'][u], F=mp[p['F']].astype(np.int32))

def welded(P, F):
    q = np.round(P.astype(np.float64) / 1e-5).astype(np.int64)
    _, first, inv = np.unique(q, axis=0, return_index=True, return_inverse=True); inv = inv.reshape(-1)
    V = P[first].astype(np.float64); FF = inv[F]
    ok = (FF[:, 0] != FF[:, 1]) & (FF[:, 1] != FF[:, 2]) & (FF[:, 0] != FF[:, 2])
    FF = FF[ok]; u = np.unique(FF)            # drop vertices no face uses (they would count as error forever)
    mp = -np.ones(len(V), np.int64); mp[u] = np.arange(len(u))
    return V[u], mp[FF]

PRESERVE_BOUNDARY = False
def _err(Va, Fa, Vb, Fb):
    """distance of every vertex of mesh a to the surface of mesh b"""
    ms = pymeshlab.MeshSet(); ms.add_mesh(pymeshlab.Mesh(Va, Fa)); ms.add_mesh(pymeshlab.Mesh(Vb, Fb))
    ms.compute_scalar_by_distance_from_another_mesh_per_vertex(measuremesh=0, refmesh=1, signeddist=False,
        maxdist=pymeshlab.PercentageValue(50))
    return np.abs(ms.mesh(0).vertex_scalar_array())

def simplify(V, FF, frac, limit, quiet=True, step=0.82, max_it=60):
    """Greedy, error-bounded: collapse the free faces in small steps (each step keeps `step` of them); after each
    step every ORIGINAL vertex is measured against the new surface (and the new vertices against the original, so
    nothing bulges out). A step that puts any vertex over its limit (`limit`: per original vertex, model units) is
    rolled back, the faces of the last good mesh round the offending spots are locked, and the step is tried again.
    Stops at `frac` of the faces, or when a step no longer removes anything."""
    tree0 = cKDTree(V)
    lim_of = lambda P: limit[tree0.query(P)[1]]
    cV, cF = V, FF; lock = np.zeros(len(FF), bool); n0 = len(FF); it = 0
    while it < max_it and len(cF) > frac * n0:
        it += 1
        free = (~lock).sum()
        if free < 8: break
        target = int(lock.sum() + free * step)
        ms = pymeshlab.MeshSet()
        ms.add_mesh(pymeshlab.Mesh(cV, cF, f_scalar_array=lock.astype(np.float64)))
        if lock.any(): ms.compute_selection_by_condition_per_face(condselect='fq < 0.5')
        ms.meshing_decimation_quadric_edge_collapse(targetfacenum=max(target, 4), qualitythr=0.3, preserveboundary=PRESERVE_BOUNDARY,
            boundaryweight=1.5, preservenormal=True, preservetopology=False, optimalplacement=True, planarquadric=True,
            planarweight=0.001, autoclean=True, selected=bool(lock.any()))
        m = ms.current_mesh(); nV = m.vertex_matrix().copy(); nF = m.face_matrix().copy()
        nlock = m.face_scalar_array().copy() > 0.5 if lock.any() else np.zeros(len(nF), bool)
        if len(nF) >= len(cF) - 2: break
        e1 = _err(V, FF, nV, nF); e2 = _err(nV, nF, V, FF)
        bad1 = e1 > limit; bad2 = e2 > lim_of(nV)
        if not quiet: print(f'    step {it}: {len(cF)} -> {len(nF)}  bad {bad1.sum()}+{bad2.sum()}')
        if not bad1.any() and not bad2.any():
            cV, cF, lock = nV, nF, nlock; continue
        # roll back: lock the last good mesh's faces round the bad spots (vertices within 3 cm, then one ring)
        pts = np.concatenate([V[bad1], nV[bad2]])
        tc = cKDTree(cV); add = np.zeros(len(cF), bool); rad = max(0.004, 3 * float(limit.max()))
        for grow in range(6):   # nothing new to lock that near: look further (doubling) before giving up
            hit = np.zeros(len(cV), bool)
            for lst in tc.query_ball_point(pts, r=rad):
                hit[lst] = True
            fb = hit[cF].any(1); vb = np.zeros(len(cV), bool); vb[cF[fb].reshape(-1)] = True
            add = vb[cF].any(1) & ~lock
            if add.any(): break
            rad *= 2
        if not add.any(): break
        lock |= add
    e = _err(V, FF, cV, cF)
    return cV, cF, e

def attributes(orig, V2, F2, crease):
    """split V2/F2 into smooth groups (crease angle in degrees) and take normals + colours from the original"""
    tm = trimesh.Trimesh(V2, F2, process=False)
    sm = trimesh.graph.smooth_shade(tm, angle=np.radians(crease))
    P = np.asarray(sm.vertices, np.float64); F = np.asarray(sm.faces, np.int64); Ng = np.asarray(sm.vertex_normals, np.float64)
    # original data
    oP = orig['P'].astype(np.float64); oN = orig['N'].astype(np.float64); oC = orig['C']
    on = oN / (np.linalg.norm(oN, axis=1)[:, None] + 1e-12)
    tree = cKDTree(oP)
    k = min(16, len(oP))
    d, idx = tree.query(P, k=k)
    if k == 1: d = d[:, None]; idx = idx[:, None]
    # prefer an original vertex whose normal agrees with this smooth group's normal (either sign: two-sided skins
    # store either facing; the group normal from the decimated faces fixes the side)
    agree = np.einsum('vkj,vj->vk', on[idx], Ng)
    score = d / (d[:, :1] + 1e-4) - 2.0 * agree    # near and facing the same way
    best = idx[np.arange(len(P)), np.argmin(score, 1)]
    ag = (on[best] * Ng).sum(1)
    N = np.where((ag > 0.5)[:, None], on[best], Ng)   # no agreeing original normal close by: the group's own
    C = oC[best]
    return P.astype(np.float32), (N / (np.linalg.norm(N, axis=1)[:, None] + 1e-12)).astype(np.float32), C, F.astype(np.int32)

def cockpit_limit(P, fine, coarse):
    # in front of the cockpit (what the driver sees from 1-3 m: nose, cockpit rim, sidepod tops, front wing, mirrors,
    # front wheels' tops) the limit is `fine`, elsewhere `coarse`; a smooth blend over ~20 cm
    z, y, ax = P[:, 2], P[:, 1], np.abs(P[:, 0])
    w = np.clip((z + 0.45) / 0.25, 0, 1) * np.clip((y - 0.25) / 0.15, 0, 1)
    return coarse + (fine - coarse) * w

# per model: part name prefix -> (fraction of free faces kept, error limit fine, coarse (m model units), crease deg)
PLANS = {
    # player car: cockpit / halo view (fine in front of the cockpit) and the High chase view (2.5 mm = a third of a pixel at 5 m)
    'full': {'paint_red': (0.15, 0.0007, 0.0025, 35), 'carbon': (0.15, 0.0008, 0.0025, 35), 'white': (0.15, 0.0008, 0.0025, 35),
             'halo_hoop': (0.3, 0.0005, 0.0005, 70),
             'wheel_F?_hub': (0.15, 0.0015, 0.0015, 50), 'wheel_R?_hub': (0.15, 0.0015, 0.0015, 50),
             'hubstatic': (0.2, 0.0015, 0.0015, 50)},
    # rivals within ~36 m and the player's lite car (chase below High): 4 mm (under a pixel from 3 m)
    'lod':  {'paint_red': (0.15, 0.004, 0.004, 35), 'carbon': (0.15, 0.004, 0.004, 35), 'white': (0.15, 0.004, 0.004, 35),
             'wheel_F?_hub': (0.2, 0.003, 0.003, 50), 'wheel_R?_hub': (0.2, 0.003, 0.003, 50), 'hubstatic': (0.3, 0.003, 0.003, 50),
             'steer_': (0.3, 0.003, 0.003, 40)},
    # rivals 36-75 m (CarLod clusters it further away): 8-12 mm
    'far':  {'paint_red': (0.15, 0.008, 0.008, 35), 'carbon': (0.15, 0.012, 0.012, 35), 'white': (0.15, 0.008, 0.008, 35),
             'wheel_F?_hub': (0.2, 0.01, 0.01, 50), 'wheel_R?_hub': (0.2, 0.01, 0.01, 50), 'hubstatic': (0.3, 0.01, 0.01, 50)},
}
def plan_for(mode, name):
    import fnmatch
    for k, v in PLANS[mode].items():
        if fnmatch.fnmatch(name, k) or fnmatch.fnmatch(name, k + '*') or name.endswith(k): return v
    return None

if __name__ == '__main__':
    src, dst, mode = sys.argv[1], sys.argv[2], sys.argv[3]
    parts = load(src); out = []; t0 = t1 = 0
    for p in parts:
        p = compact(p); pl = plan_for(mode, p['nm']); n0 = len(p['F']); t0 += n0
        if pl is None:
            out.append(p); t1 += n0; print(f"{p['nm']:22s} kept {n0}"); continue
        frac, fine, coarse, crease = pl
        V, FF = welded(p['P'], p['F'])
        lim = cockpit_limit(V, fine, coarse) if mode == 'full' else np.full(len(V), fine)
        V2, F2, e = simplify(V, FF, frac, lim, step=0.8, max_it=150)
        P, N, C, F = attributes(p, V2, F2, crease)
        q = dict(p, P=P, N=N, C=C, F=F); out.append(q); t1 += len(F)
        print(f"{p['nm']:22s} {n0:6d} -> {len(F):6d} tris ({len(F) / n0:.0%}), verts {len(p['P'])} -> {len(P)}, max err {e.max() * 1000:.2f} mm")
    save(dst, out)
    print('TOTAL', t0, '->', t1)
