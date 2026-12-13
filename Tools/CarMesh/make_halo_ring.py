#!/usr/bin/env python3
"""Tools/CarMesh/make_halo_ring.py: the halo's hoop WITHOUT its centre post, for "Halo in cockpit: Hide" (Adi, Dec 12:
hide only the front centre post, cleanly, the hoop and the car's nose left whole).

The full car's halo (part halo_hoop, made by make_halo.py) is the hoop sweep and the post joined with a fillet. This
writes the same hoop sweep alone (make_halo.Hoop: the very same rings, so away from the fillet it is the same surface,
vertex for vertex) as a closed, smooth tube, part halo_ring: the leg ends buried in the chassis dropped as make_halo.py
does, normals from the hoop's distance field, AO baked the same way. CarModel keeps it as a second mesh of the
halo_hoop renderer (no object, no draw call of its own) and the setting swaps the two (CarModel.HaloPost).

So that nothing is left behind on the nose when the post goes, it also:
  * moves the loose carbon pieces left over from the source model's old post (at its top inside the hoop's nose, along
    its foot) and the teardrop fairing the post stands on (a raised carbon strip in a slot of the paint, from the
    cockpit rim to the post's foot) out of "carbon" into the halo_hoop mesh, so they go with the post (the halo's
    material; back faces twinned here, as the halo's material culls them and these are open skins);
  * fills that slot in the paint (the nose's top skin, flush with the paint round it), so the nose is whole without it;
  * takes the post's and the fairing's ambient occlusion out of the nose round the foot (the AO the post casts, baked
    with and without it, the difference added back): no dark "ghost" of the post on a nose that has none. (With the
    post shown, its real-time shadow at High / Ultra still grounds it.)

Run once, on a car.bytes without halo_ring (make_halo.py, which rebuilds halo_hoop, would drop the moved pieces: run
this again after it, on the car.bytes it started from). Parts keep their order; halo_ring is appended last.
Then re-run Tools/CarMesh/bake_cockpit_keep.py (carbon and paint_red changed).
Run: python3 Tools/CarMesh/make_halo_ring.py [--dry]
"""
import os, sys
import numpy as np
import trimesh
from trimesh.ray.ray_pyembree import RayMeshIntersector
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import make_halo as mh  # noqa: E402

BODY_SKIP = ('halo_', 'wheel_', 'steer_')

def weld(P, tol=1e-4):
    key = np.round(P / tol).astype(np.int64)
    u, inv = np.unique(key, axis=0, return_inverse=True); inv = inv.ravel()
    Pu = np.zeros((len(u), 3)); Pu[inv] = P
    return inv, Pu

def components(P, F):
    """per triangle, the id of its piece (triangles sharing a welded vertex)"""
    inv, _ = weld(P); G = inv[F]
    par = np.arange(G.max() + 1)
    def root(a):
        r = a
        while par[r] != r: r = par[r]
        while par[a] != r: par[a], a = r, par[a]
        return r
    for a, b, c in G:
        ra = root(a)
        for x in (b, c):
            rx = root(x)
            if rx != ra: par[rx] = ra
    return np.array([root(i) for i in range(len(par))])[G[:, 0]]

def post_bits(carbon):
    """carbon triangles that belong with the post: the source model's old post pieces and the fairing it stands on.
    The pieces (distances to make_halo's post and hoop surfaces, m): wholly within 3 cm of the post and behind its foot
    (z < 1.08 keeps the antenna's base just ahead of it), and either its skin outside the hoop (within 12 mm of the
    post, > 4 mm off the hoop), or deep in the post's top (poking out under the hoop's nose), or loose in the air beside
    it (> 4 cm off the hoop, up by the hoop's nose). Pieces on the hoop (its top bar, the oval plate at its front)
    stay: they look the same with the post or without it."""
    P, F = carbon['P'], carbon['F']
    comp = components(P, F); C = P[F].mean(1)
    hoop, pil = mh.Hoop(), mh.Pillar()
    move = np.zeros(len(F), bool)
    for i in np.unique(comp[(np.abs(C[:, 0]) < 0.1) & (C[:, 2] > 0.6) & (C[:, 2] < 1.2) & (C[:, 1] > 0.6)]):
        t = comp == i; Q = P[np.unique(F[t])]; dp = pil(Q); dh = hoop(Q)
        if dp.max() > 0.03 or Q[:, 2].max() > 1.08: continue
        if (dp.max() < 0.012 and dh.min() > 0.004) or dp.min() < -0.01 or (dh.min() > 0.04 and Q[:, 1].min() > 0.8): move |= t
    # the fairing: the piece that has most triangles over the slot; its triangles ahead of the cockpit rim's face
    # (z 0.8814-0.8818, kept: the rim's lip is the same piece)
    over = (np.abs(C[:, 0]) < 0.03) & (C[:, 2] > 0.885) & (C[:, 2] < 1.08) & (C[:, 1] > 0.65) & ~move
    k = np.bincount(comp[over]).argmax()
    move |= (comp == k) & (np.abs(C[:, 0]) < 0.03) & (P[F][:, :, 2].max(1) > 0.8825)
    return move

def winding_sign(P, F, N):
    """+1 if the file's triangles wind so that cross(b - a, c - a) points along their normals"""
    T = P[F]; fn = np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0])
    return 1.0 if (fn * N[F].mean(1)).sum() > 0 else -1.0

def ladder(W):
    """triangles across a slot outline W (its open edge, one end to the other round the tip): rungs from side to side,
    in order along z, so each vertex's normal (the cockpit edge's rounding at the back) only reaches its neighbours"""
    tip = int(np.argmax(W[:, 2]))
    L = list(range(0, tip + 1)); R = list(range(len(W) - 1, tip - 1, -1))   # both from the cockpit edge to the tip
    tris = []; i = j = 0
    while i < len(L) - 1 or j < len(R) - 1:
        if j == len(R) - 1 or (i < len(L) - 1 and W[L[i + 1], 2] <= W[R[j + 1], 2]):
            tris.append((L[i], R[j], L[i + 1])); i += 1
        else:
            tris.append((L[i], R[j], R[j + 1])); j += 1
    return [t for t in tris if len(set(t)) == 3]

def fill_slot(paint):
    """the paint's top skin has a slot (open edge) under the fairing, from the cockpit's front edge (z 0.8816) to the
    post's foot (z 1.073): close it with triangles flush with its edge (same vertices, normals and colours)"""
    P, F, N, C = paint['P'], paint['F'], paint['N'], paint['C']
    inv, Pu = weld(P); G = inv[F]
    E = np.sort(np.concatenate([G[:, [0, 1]], G[:, [1, 2]], G[:, [2, 0]]]), 1)
    eu, ec = np.unique(E, axis=0, return_counts=True); B = eu[ec == 1]
    mid = Pu[B].mean(1)
    S = B[(np.abs(mid[:, 0]) < 0.03) & (mid[:, 2] > 0.882) & (mid[:, 2] < 1.08) & (mid[:, 1] > 0.67)]
    adj = {}
    for a, b in S: adj.setdefault(a, []).append(b); adj.setdefault(b, []).append(a)
    ends = [v for v, n in adj.items() if len(n) == 1]
    if len(ends) != 2 or len(adj) != len(S) + 1: raise SystemExit(f'slot fill: the slot edge is not one open chain ({len(S)} edges)')
    chain = [min(ends, key=lambda v: Pu[v, 0])]
    while len(chain) < len(adj):
        chain.append([n for n in adj[chain[-1]] if n not in chain][0])
    W = Pu[chain]
    print(f'  slot: {len(chain)} edge vertices, x {W[:, 0].min():.4f}..{W[:, 0].max():.4f}, z {W[:, 2].min():.4f}..{W[:, 2].max():.4f}, y {W[:, 1].min():.4f}..{W[:, 1].max():.4f}')
    tri = np.array(ladder(W), np.int64)
    # the new vertices: copies of the edge's, with its mean normal and the colour of one of its vertices
    nv = len(P); first = np.full(len(Pu), -1); first[inv[::-1]] = np.arange(nv)[::-1]
    Nn = np.zeros((len(chain), 3))
    for i, v in enumerate(chain): Nn[i] = N[inv == v].mean(0)
    Nn /= np.linalg.norm(Nn, axis=1, keepdims=True)
    Pn = W.astype(np.float32); Cn = C[first[chain]]
    s = winding_sign(P, F, N)
    fn = np.cross(Pn[tri[:, 1]] - Pn[tri[:, 0]], Pn[tri[:, 2]] - Pn[tri[:, 0]])
    tri[fn[:, 1] * s < 0] = tri[fn[:, 1] * s < 0][:, ::-1]   # each one facing up
    print(f'  slot filled: {len(tri)} triangles')
    return dict(paint, P=np.vstack([P, Pn]).astype(np.float32), N=np.vstack([N, Nn]).astype(np.float32),
                C=np.vstack([C, Cn]), F=np.vstack([F, tri + nv]).astype(np.int32)), nv

def body_mesh(parts, extra=()):
    ms = [trimesh.Trimesh(p['P'] + np.array(p['piv'], np.float32), p['F'], process=False) for p in parts if not p['nm'].startswith(BODY_SKIP)]
    return trimesh.util.concatenate(ms + [trimesh.Trimesh(V, F, process=False) for V, F in extra])

def ring_mesh(bm):
    hoop = mh.Hoop()
    V, Fc = hoop.mesh()
    it = RayMeshIntersector(bm)
    O = V.copy(); O[:, 1] = 2.0
    loc, ray, _ = it.intersects_location(O, np.tile([0, -1.0, 0], (len(O), 1)), multiple_hits=False)
    top = np.full(len(V), -1.0); top[ray] = loc[:, 1]
    buried = (V[:, 2] < 0.10) & (V[:, 1] < top - 0.002)          # the leg ends, as make_halo.py
    keep = ~buried[Fc].all(1)
    Fc = Fc[keep]; u = np.unique(Fc); mp = -np.ones(len(V), np.int64); mp[u] = np.arange(len(u)); V = V[u]; Fc = mp[Fc]
    return V, Fc, mh.grad(hoop, V)

def near_post(P):
    return (np.abs(P[:, 0]) < 0.16) & (P[:, 2] > 0.70) & (P[:, 2] < 1.32) & (P[:, 1] > 0.60)

def main():
    parts = mh.load(mh.CAR)
    names = [p['nm'] for p in parts]
    if 'halo_ring' in names: raise SystemExit('car.bytes already has halo_ring (and the post pieces moved): run on the car.bytes before it')
    assert all(np.allclose(p['piv'], 0) for p in parts if not p['nm'].startswith(('wheel_', 'steer_')))
    ix = {n: i for i, n in enumerate(names)}
    carbon, paint, halo = parts[ix['carbon']], parts[ix['paint_red']], parts[ix['halo_hoop']]

    move = post_bits(carbon)
    print(f'  carbon: {move.sum()} of {len(move)} triangles go with the post')
    Fm = carbon['F'][move]; u = np.unique(Fm); mp = -np.ones(len(carbon['P']), np.int64); mp[u] = np.arange(len(u))
    bits = dict(P=carbon['P'][u], N=carbon['N'][u], C=carbon['C'][u], F=mp[Fm])
    carbon2 = dict(carbon, F=carbon['F'][~move])          # (its unused vertices stay: CarModel.Compact drops them)
    paint2, paint_nv = fill_slot(paint)

    # AO: what the post, its fairing and the old pieces hide of the sky, taken out of the nose round the foot
    after = [paint2 if p['nm'] == 'paint_red' else carbon2 if p['nm'] == 'carbon' else p for p in parts]
    V, Fc, Nr = ring_mesh(body_mesh(after))
    bm_with = body_mesh(parts, [(halo['P'], halo['F'])])
    bm_without = body_mesh(after, [(V, Fc)])
    for p in after:
        if p['nm'].startswith(BODY_SKIP): continue
        m = near_post(p['P'])
        if p is paint2: m[paint_nv:] = False                  # the fill copies its edge's colours (below)
        if not m.any(): continue
        Pm, Nm = p['P'][m], p['N'][m]
        C = p['C'].astype(np.float32)
        for ch, sgn in ((0, 1.0), (2, -1.0)):               # R: the front face's AO, B: the back face's (twins)
            d = mh.bake_ao(Pm, Nm * sgn, bm_without) - mh.bake_ao(Pm, Nm * sgn, bm_with)
            C[m, ch] = np.clip(C[m, ch] + np.clip(d, 0, None) * 255, 0, 255)
            if ch == 0: print(f'  {p["nm"]}: AO lifted on {(d > 0.02).sum()} vertices (up to +{d.max():.2f})')
        p['C'] = np.round(C).astype(np.uint8)
    # the nose top over and round the slot: the source's AO there is noisy (left and right differ by up to 40 %) and was
    # baked with a bigger old post, so the lift above leaves it darker than round it. Rebake it without the post (the
    # filled slot included) and blend into the paint's own AO 4-7.5 cm out to the sides and past the foot
    P2, N2 = paint2['P'], paint2['N']
    top = (np.abs(P2[:, 0]) < 0.075) & (P2[:, 2] > 0.87) & (P2[:, 2] < 1.11) & (P2[:, 1] > 0.665) & (N2[:, 1] > 0.5)
    top[paint_nv:] = True
    ao_top = mh.bake_ao(P2[top], N2[top], bm_without)
    w = np.clip((0.075 - np.abs(P2[top, 0])) / 0.035, 0, 1) * np.clip((1.11 - P2[top, 2]) / 0.03, 0, 1)
    w[np.arange(top.sum()) >= top[:paint_nv].sum()] = 1.0      # the fill: all its own
    C = paint2['C'].astype(np.float32)
    C[top, 0] = C[top, 0] * (1 - w) + ao_top * 255 * w
    paint2['C'] = np.round(np.clip(C, 0, 255)).astype(np.uint8)
    print(f'  paint_red: nose top round the slot rebaked ({top.sum()} vertices, AO {ao_top.min():.2f}..{ao_top.max():.2f})')

    # the full halo: + the post's pieces, twinned (the halo's material culls back faces; these are open skins)
    nb = len(bits['P']); nh = len(halo['P'])
    Cb = bits['C']; Cb2 = Cb[:, [2, 1, 0, 3]]                # the twin facing the other way takes the back AO (B) as its own (R)
    halo2 = dict(halo, P=np.vstack([halo['P'], bits['P'], bits['P']]).astype(np.float32),
                 N=np.vstack([halo['N'], bits['N'], -bits['N']]).astype(np.float32),
                 C=np.vstack([halo['C'], Cb, Cb2]),
                 F=np.vstack([halo['F'], bits['F'] + nh, bits['F'][:, ::-1] + nh + nb]).astype(np.int32))
    print(f'  halo_hoop: {len(halo["F"])} -> {len(halo2["F"])} triangles')

    ao = mh.bake_ao(V, Nr, trimesh.util.concatenate([bm_without]))
    C = np.zeros((len(V), 4), np.uint8); a8 = np.clip(ao * 255, 0, 255).astype(np.uint8); C[:, 0] = a8; C[:, 2] = a8; C[:, 3] = 255
    ring = dict(nm='halo_ring', mid=2, piv=(0.0, 0.0, 0.0), P=V.astype(np.float32), N=Nr.astype(np.float32), C=C, F=Fc.astype(np.int32))
    print(f'  halo_ring: {len(Fc)} triangles, {len(V)} vertices, AO min {ao.min():.2f} mean {ao.mean():.2f}')

    out = [halo2 if p['nm'] == 'halo_hoop' else p for p in after] + [ring]
    if '--dry' not in sys.argv:
        mh.save(mh.CAR, out); print('wrote', os.path.normpath(mh.CAR))
    else:
        mh.save('/tmp/car_ring.bytes', out); print('wrote /tmp/car_ring.bytes (dry run)')

if __name__ == '__main__':
    main()
