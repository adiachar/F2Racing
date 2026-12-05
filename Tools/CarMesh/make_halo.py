#!/usr/bin/env python3
"""Tools/CarMesh/make_halo.py: a clean, smooth halo for the player's full car (car.bytes).

The source model's halo was a soup of 35 loose pieces (crumpled front, blade-thin legs, gaps): in the cockpit view, where
it fills the top of the screen, it read as crumpled grey foil. This rebuilds it on the same path and at the same size
(the cockpit camera was fitted to a real onboard frame with the old one), as one closed, smooth surface:

  * the hoop: a rounded, slightly flattened section (a superellipse, faired like the 2022+ halos) swept along the old
    hoop's centre line (measured from the old mesh: legs at x +-0.257 rising 0.734 -> 0.791, the front arc round
    (0, z 0.45) with radius 0.250 -> 0.285); the leg ends dive into the chassis behind the headrest;
  * the centre pillar: a slim blade (22 mm across, as before) from the hoop's nose down to the chassis, flaring into
    the hoop with a real fillet (the two shapes are joined with a smooth minimum of their distance fields);
  * meshed with marching cubes (2 mm), decimated with a bounded error (MeshLab quadric collapse) and the triangles
    buried in the chassis dropped; normals from the distance field's gradient (perfectly smooth shading, no facets);
  * vertex colours as convert_car_model.py bakes them: R = B = ambient occlusion along the normal (ray traced against
    the car), G = 0, A = 255.

Writes the parts halo_hoop (the hoop with the fillet) and halo_pillar back into car.bytes in place of the old ones
(names, material 2, pivot 0 kept: CarModel and the "Halo in cockpit: Hide" setting find them by name).
car_lod / car_far keep their halo (merged into the body at 4 / 8 mm: the chase and TV views).
After running, re-run Tools/CarMesh/bake_cockpit_keep.py (car.bytes changed).

Needs: pip install numpy scipy trimesh embreex scikit-image pymeshlab  (pymeshlab's filters need libopengl0)
Run:   python3 Tools/CarMesh/make_halo.py [--preview out.png]
"""
import os, sys, struct, time
import numpy as np
from scipy.spatial import cKDTree
import trimesh
from trimesh.ray.ray_pyembree import RayMeshIntersector
from skimage.measure import marching_cubes
import pymeshlab

HERE = os.path.dirname(os.path.abspath(__file__))
CAR = os.path.join(HERE, '..', '..', 'Assets', 'Resources', 'Car', 'car.bytes')

# ---------------------------------------------------------------- F2M2 io (CarModel.cs format)
def load(path):
    d = open(path, 'rb').read(); assert d[:4] == b'F2M2'; o = 8; n, = struct.unpack_from('<i', d, 4); parts = []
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
            f.write(np.ascontiguousarray(p['P'], '<f4').tobytes()); f.write(np.ascontiguousarray(p['N'], '<f4').tobytes())
            f.write(np.ascontiguousarray(p['C'], np.uint8).tobytes()); f.write(np.ascontiguousarray(p['F'], '<i4').tobytes())

# ---------------------------------------------------------------- the shape (model units, x right, y up, z forward)
ZC = 0.45            # the front arc's centre (top view)
def hoop_path(n=1600):
    """centre line, left leg end -> nose -> right leg end; with the section half-width a (across, in the
    horizontal) and half-height b at every point"""
    # one side (x > 0): the leg from its buried end to the arc, then the arc to the nose
    legz = np.linspace(0.05, ZC, 260)
    lx = 0.263 - (legz - 0.09) * 0.033                      # 0.263 at the mount .. 0.251 at the arc (measured)
    ly = 0.734 + (legz - 0.09) * 0.158                      # 0.734 .. 0.791
    # the end dives into the chassis: the last 4 cm bend down 2 cm (the chassis top is 0.715-0.734 there)
    ly -= 0.02 * np.clip((0.09 - legz) / 0.04, 0, 1) ** 2
    la = np.full_like(legz, 0.0255); lb = np.full_like(legz, 0.025)
    ang = np.radians(np.linspace(0, 90, 400)[1:])
    rr = 0.251 + 0.034 * (ang / (np.pi / 2)) ** 1.6         # 0.251 at the side .. 0.285 at the nose
    ax = rr * np.cos(ang); az = ZC + rr * np.sin(ang)
    ay = 0.791 + 0.054 * np.sin(ang) ** 1.2                 # 0.791 .. 0.845 (measured 0.795 at 5 deg, 0.839 at 60)
    aa = 0.0255 + 0.0115 * np.sin(ang) ** 1.5               # the section widens to the nose (0.051 -> 0.074 across)
    ab = np.full_like(ang, 0.025)
    X = np.concatenate([lx, ax]); Y = np.concatenate([ly, ay]); Z = np.concatenate([legz, az])
    A = np.concatenate([la, aa]); B = np.concatenate([lb, ab])
    # mirror to the left side, nose in the middle
    X = np.concatenate([-X, X[::-1][1:]]); Y = np.concatenate([Y, Y[::-1][1:]]); Z = np.concatenate([Z, Z[::-1][1:]])
    A = np.concatenate([A, A[::-1][1:]]); B = np.concatenate([B, B[::-1][1:]])
    C = np.stack([X, Y, Z], 1)
    # even spacing
    s = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(C, axis=0), axis=1))]); u = np.linspace(0, s[-1], n)
    C = np.stack([np.interp(u, s, C[:, k]) for k in range(3)], 1)
    return C, np.interp(u, s, A), np.interp(u, s, B)

# the centre pillar: a slim blade leaning forward ~30 deg (as the old one: its trailing edge reaches the chassis at
# z ~0.91, the leading edge at ~1.06), 22 mm across, a 65 mm chord, flaring a little where it meets the hoop's nose
PIL_DIR = np.array([0.0, -0.493, 0.870])                # down and forward (30 deg)
PIL_C = np.array([0.0, 0.870, 0.493])                   # the chord: up-forward, at right angles to PIL_DIR
PIL_TOP = np.array([0.0, 0.847, 0.719])                 # starts inside the hoop's nose (its section shrinks to fit)
PIL_LEN = 0.45                                          # to y ~0.625, deep in the chassis
def pil_size(t):
    """half-width (across, x) and half-chord at t (0 = top, inside the hoop .. 1 = buried foot)"""
    s = t * PIL_LEN
    a = 0.011 + 0.010 * np.clip((0.15 - s) / 0.12, 0, 1) ** 2
    k = np.clip(s / 0.05, 0, 1); k = k * k * (3 - 2 * k)
    h = 0.0325 * (0.55 + 0.45 * k) + 0.006 * np.clip((s - 0.26) / 0.19, 0, 1)
    return a, h

def frames(C):
    T = np.gradient(C, axis=0); T /= np.linalg.norm(T, axis=1)[:, None]
    S = np.cross(np.array([0.0, 1.0, 0.0]), T)          # across (horizontal)
    S /= np.linalg.norm(S, axis=1)[:, None]
    U = np.cross(T, S); U /= np.linalg.norm(U, axis=1)[:, None]
    return T, S, U

def se(theta, e):
    """unit superellipse point (cos-like, sin-like)"""
    c, s = np.cos(theta), np.sin(theta)
    return np.sign(c) * np.abs(c) ** (2.0 / e), np.sign(s) * np.abs(s) ** (2.0 / e)

HOOP_E, HOOP_TOP, HOOP_BOT = 2.6, 1.08, 0.92            # a little fuller on top, flatter underneath (faired)
PIL_E = 2.2

class Hoop:
    """distance-like field of the hoop (exact on the zero set): the superellipse section swept along the centre line,
    the nearest point found on the polyline's segments (continuous), flat caps past the buried ends"""
    def __init__(self):
        self.C, self.A, self.B = hoop_path(3000)
        self.T, self.S, self.U = frames(self.C); self.kd = cKDTree(self.C)
    def local(self, q):
        _, i = self.kd.query(q, workers=-1); n = len(self.C)
        best = None
        for j0 in (np.clip(i - 1, 0, n - 2), np.clip(i, 0, n - 2)):
            p0 = self.C[j0]; p1 = self.C[j0 + 1]; seg = p1 - p0; L2 = (seg * seg).sum(1)
            w = np.clip(((q - p0) * seg).sum(1) / L2, 0, 1); pt = p0 + seg * w[:, None]; d2 = ((q - pt) ** 2).sum(1)
            if best is None: best = (j0, w, d2)
            else:
                m = d2 < best[2]; best = (np.where(m, j0, best[0]), np.where(m, w, best[1]), np.where(m, d2, best[2]))
        j0, w, _ = best; w = w[:, None]
        L = lambda X: X[j0] * (1 - w) + X[j0 + 1] * w
        c = L(self.C); T = L(self.T); S = L(self.S); U = L(self.U)
        a = self.A[j0] * (1 - w[:, 0]) + self.A[j0 + 1] * w[:, 0]; b = self.B[j0] * (1 - w[:, 0]) + self.B[j0 + 1] * w[:, 0]
        return j0, w[:, 0], c, T, S, U, a, b
    def __call__(self, q):
        j0, w, c, T, S, U, a, b = self.local(q)
        d = q - c; along = (d * T).sum(1); s = (d * S).sum(1); t = (d * U).sum(1)
        b = b * np.where(t > 0, HOOP_TOP, HOOP_BOT)
        f = (np.abs(s / a) ** HOOP_E + np.abs(t / b) ** HOOP_E) ** (1.0 / HOOP_E)
        dist = (f - 1.0) * np.minimum(a, b)
        n = len(self.C)
        end = ((j0 == 0) & (w <= 0) & (along < 0)) | ((j0 == n - 2) & (w >= 1) & (along > 0))
        return np.where(end, np.maximum(dist, np.abs(along)), dist)
    def mesh(self, M=18, tol=0.0002):
        # ring spacing from the curvature: the chord between rings stays within tol of the arc
        T = self.T; k = np.linalg.norm(np.gradient(T, axis=0), axis=1) / (np.linalg.norm(np.gradient(self.C, axis=0), axis=1) + 1e-12)
        s = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(self.C, axis=0), axis=1))])
        ds = np.clip(np.sqrt(8 * tol / np.maximum(k, 1e-6)), 0.008, 0.045)
        us = [0.0]
        while us[-1] < s[-1]:
            us.append(min(s[-1], us[-1] + np.interp(us[-1], s, ds)))
        us = np.array(us); idx = np.interp(us, s, np.arange(len(s)))
        j0 = np.clip(np.floor(idx).astype(int), 0, len(s) - 2); w = (idx - j0)[:, None]
        L = lambda X: X[j0] * (1 - w) + X[j0 + 1] * w
        C, S, U = L(self.C), L(self.S), L(self.U); A = L(self.A[:, None])[:, 0]; B = L(self.B[:, None])[:, 0]
        th = (np.arange(M) + 0.5) / M * 2 * np.pi; cx, cy = se(th, HOOP_E); cy = cy * np.where(cy > 0, HOOP_TOP, HOOP_BOT)
        R = C[:, None, :] + S[:, None, :] * (A[:, None] * cx[None])[..., None] + U[:, None, :] * (B[:, None] * cy[None])[..., None]
        return tube(R, C[0], C[-1])

class Pillar:
    def local(self, q):
        t = ((q - PIL_TOP) @ PIL_DIR) / PIL_LEN
        tc = np.clip(t, 0, 1); c = PIL_TOP + PIL_DIR * (tc * PIL_LEN)[:, None]
        return t, tc, c
    def __call__(self, q):
        t, tc, c = self.local(q); a, h = pil_size(tc); d = q - c
        u = (d @ PIL_C) / h; x = d[:, 0] / a
        f = (np.abs(u) ** PIL_E + np.abs(x) ** PIL_E) ** (1.0 / PIL_E)
        dist = (f - 1.0) * np.minimum(a, h)
        past = np.where(t < 0, -t, np.where(t > 1, t - 1, 0)) * PIL_LEN
        return np.where(past > 0, np.maximum(dist, past), dist)
    def mesh(self, M=16, rings=28):
        t = np.linspace(0, 1, rings) ** 1.35                  # denser at the top (the flare and the fillet)
        a, h = pil_size(t); C = PIL_TOP + PIL_DIR * (t * PIL_LEN)[:, None]
        th = (np.arange(M) + 0.5) / M * 2 * np.pi; cu, cx = se(th, PIL_E)
        R = C[:, None, :] + PIL_C[None, None, :] * (h[:, None] * cu[None])[..., None] + np.array([1.0, 0, 0])[None, None, :] * (a[:, None] * cx[None])[..., None]
        return tube(R, C[0], C[-1])

def tube(R, c0, c1):
    """rings (n, M, 3) -> a closed triangle mesh (caps fanned from the end centres), faces outwards"""
    n, M, _ = R.shape
    V = np.vstack([R.reshape(-1, 3), c0[None], c1[None]]); i0, i1 = n * M, n * M + 1
    F = []
    for i in range(n - 1):
        for k in range(M):
            a = i * M + k; b = i * M + (k + 1) % M; c = (i + 1) * M + k; d = (i + 1) * M + (k + 1) % M
            F += [(a, c, b), (b, c, d)]
    for k in range(M):
        F.append((i0, k, (k + 1) % M)); F.append((i1, (n - 1) * M + (k + 1) % M, (n - 1) * M + k))
    F = np.array(F, np.int64)
    m = trimesh.Trimesh(V, F, process=False)
    if m.volume < 0: F = F[:, ::-1].copy()
    return V, F

def smin(a, b, k):
    h = np.clip(0.5 + 0.5 * (b - a) / k, 0, 1)
    return b * (1 - h) + a * h - k * h * (1 - h)

FILLET = 0.018
def build_field():
    hoop = Hoop(); pil = Pillar()
    return (lambda q: smin(hoop(q), pil(q), FILLET)), hoop, pil

def grad(F, P, e=1e-4):
    g = np.zeros_like(P)
    for k in range(3):
        d = np.zeros(3); d[k] = e
        g[:, k] = F(P + d) - F(P - d)
    return g / (np.linalg.norm(g, axis=1)[:, None] + 1e-12)

def project(F, P, it=6):
    P = P.copy()
    for _ in range(it):
        f = F(P); g = np.zeros_like(P); e = 1e-4
        for k in range(3):
            d = np.zeros(3); d[k] = e; g[:, k] = (F(P + d) - F(P - d)) / (2 * e)
        P -= (f / ((g * g).sum(1) + 1e-12))[:, None] * g
    return P

def union(A, B):
    import manifold3d as mf
    ma = mf.Manifold(mf.Mesh(vert_properties=A[0].astype(np.float32), tri_verts=A[1].astype(np.uint32)))
    mb = mf.Manifold(mf.Mesh(vert_properties=B[0].astype(np.float32), tri_verts=B[1].astype(np.uint32)))
    u = (ma + mb).to_mesh()
    return np.asarray(u.vert_properties, np.float64)[:, :3], np.asarray(u.tri_verts, np.int64)

def fillet(F, hoop, pil, V, Fc, edge=0.0075, rounds=2):
    """the pillar-hoop crease remeshed finely (MeshLab isotropic remeshing on the faces near it only, so the rest of the
    clean sweep stays as it is) and its vertices moved onto the smooth union (smin): a real fillet"""
    for r in range(rounds):
        dh, dp = hoop(V), pil(V)
        zone = (np.abs(dh - dp) < FILLET * 1.6) & (np.abs(np.minimum(dh, dp)) < 0.004)
        ms = pymeshlab.MeshSet(); ms.add_mesh(pymeshlab.Mesh(V, Fc.astype(np.int32), v_scalar_array=zone.astype(np.float64)))
        ms.compute_selection_by_condition_per_vertex(condselect='q > 0.5')
        ms.compute_selection_transfer_vertex_to_face(inclusive=True)
        ms.apply_selection_dilatation()
        ms.meshing_isotropic_explicit_remeshing(iterations=4, selectedonly=True, targetlen=pymeshlab.PureValue(edge),
            featuredeg=181, checksurfdist=False, reprojectflag=False)
        m = ms.current_mesh(); V = m.vertex_matrix().copy(); Fc = m.face_matrix().astype(np.int64)
        dh, dp = hoop(V), pil(V)
        near = np.abs(dh - dp) < FILLET * 2.5
        V[near] = project(F, V[near])
    return V, Fc

# ---------------------------------------------------------------- AO (as convert_car_model.py: 24 directions, 0.46 reach)
_k = np.arange(24) + 0.5; _phi = np.arccos(1 - 2 * _k / 24); _th = np.pi * (1 + 5 ** 0.5) * _k
DIRS = np.stack([np.cos(_th) * np.sin(_phi), np.cos(_phi), np.sin(_th) * np.sin(_phi)], 1)
def bake_ao(P, N, occ_mesh):
    it = RayMeshIntersector(occ_mesh); res = np.empty(len(P), np.float32)
    cs = N @ DIRS.T; w = np.clip(cs, 0, None) ** 0.7 * (cs > 0.1)
    O = np.repeat(P + N * 0.004, len(DIRS), 0); D = np.tile(DIRS, (len(P), 1))
    dist = np.full(len(O), np.inf)
    loc, ray, _ = it.intersects_location(O, D, multiple_hits=False)
    dist[ray] = np.linalg.norm(loc - O[ray], axis=1)
    dist = dist.reshape(len(P), len(DIRS))
    occ = np.where(dist < 0.46, 1 - (dist + 0.03) / 0.55, 0)   # near occluders count more (as the voxel bake)
    ground = (P[:, None, 1] + DIRS[None, :, 1] * 0.46) < 0
    occ = np.maximum(occ, ground * 0.2)
    res[:] = 1 - (occ * w).sum(1) / np.maximum(w.sum(1), 1e-6)
    return res

def main():
    t0 = time.time()
    parts = load(CAR)
    names = [p['nm'] for p in parts]
    assert 'halo_hoop' in names
    F, hoop, pil = build_field()
    V, Fc = union(hoop.mesh(), pil.mesh())
    print(f'sweeps joined: {len(Fc)} triangles')
    V, Fc = fillet(F, hoop, pil, V, Fc)
    print(f'fillet: {len(Fc)} triangles ({time.time() - t0:.0f} s)')
    # the chassis (everything but the halo, wheels and steering wheel) hides the buried ends
    body = [p for p in parts if not p['nm'].startswith(('halo_', 'wheel_', 'steer_'))]
    bm = trimesh.util.concatenate([trimesh.Trimesh(p['P'] + np.array(p['piv'], np.float32), p['F'], process=False) for p in body])
    # drop the triangles buried in the chassis: below the chassis top at the leg mounts (z < 0.10) and the pillar's foot (z > 0.88)
    it = RayMeshIntersector(bm)
    O = V.copy(); O[:, 1] = 2.0
    loc, ray, _ = it.intersects_location(O, np.tile([0, -1.0, 0], (len(O), 1)), multiple_hits=False)
    top = np.full(len(V), -1.0); top[ray] = loc[:, 1]
    zone = (V[:, 2] < 0.10) | (V[:, 2] > 0.88)
    buried = zone & (V[:, 1] < top - 0.002)
    keep = ~buried[Fc].all(1)
    Fc = Fc[keep]; u = np.unique(Fc); mp = -np.ones(len(V), np.int64); mp[u] = np.arange(len(u)); V = V[u]; Fc = mp[Fc]
    print(f'  {keep.size - keep.sum()} buried triangles dropped: {len(Fc)} left')
    N = grad(F, V)
    occ = trimesh.util.concatenate([bm, trimesh.Trimesh(V, Fc, process=False)])
    ao = bake_ao(V, N, occ)
    print(f'  AO min {ao.min():.2f} mean {ao.mean():.2f}')
    # one part (hoop + pillar): one renderer, one draw call less than the old two (the "Halo in cockpit: Hide" setting
    # and UltraShadow find it as haloHoop; haloPillar stays null on the full car)
    C = np.zeros((len(V), 4), np.uint8); a8 = np.clip(ao * 255, 0, 255).astype(np.uint8); C[:, 0] = a8; C[:, 2] = a8; C[:, 3] = 255
    halo = dict(nm='halo_hoop', mid=2, piv=(0.0, 0.0, 0.0), P=V.astype(np.float32), N=N.astype(np.float32), C=C, F=Fc.astype(np.int32))
    out = []; old = 0
    for p in parts:
        if p['nm'] == 'halo_hoop': out.append(halo); old += len(p['F'])
        elif p['nm'] == 'halo_pillar': old += len(p['F'])
        else: out.append(p)
    print(f'  halo: {old} -> {len(Fc)} triangles (2 parts -> 1), {len(V)} vertices')
    if '--dry' not in sys.argv:
        save(CAR, out)
        print('wrote', os.path.normpath(CAR))
    np.savez('/tmp/halo_new.npz', V=V, F=Fc, N=N, ao=ao)
    print(f'done in {time.time() - t0:.0f} s')

if __name__ == '__main__':
    main()
