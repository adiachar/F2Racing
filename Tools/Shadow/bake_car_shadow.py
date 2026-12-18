#!/usr/bin/env python3
"""Bakes the two small files behind the cars' formula shadow (CarModel.ShadowMesh / ContactShadowMat):

  Assets/Resources/Car/car_shadow_keep.bytes  which of car_far's triangles can ever shape the car's shadow on the road
                                              (a ray from the road towards the sun that hits the car still hits a kept
                                              triangle, for every sun height 6..80 deg and heading, on a 1.5 cm grid).
                                              The game projects only those onto the road: same shadow, ~40 % fewer
                                              triangles. "F2K1", int triangle count, then one bit per triangle.
  Assets/Resources/Car/car_skyshade.bytes     the car's SKY shadow on the road: 1 - the share of the sky dome (cosine
                                              weighted) each road point still sees past the car. It never moves with the
                                              sun, so it is ray-traced once. "F2A1", int w, int h, float x0, x1, z0, z1
                                              (model units, the root's frame), then w*h bytes (255 = no sky at all).

Geometry exactly as the game's shadow copy: car_far without lights / steering wheel / rims, wheels at WheelY, tyres
FitTyre'd, the lower body dropped (LowerBody). Model units (x RootScale = metres), the road at y = 0.
Needs numpy, trimesh, embreex:  pip install numpy trimesh embreex
Run:  python3 Tools/Shadow/bake_car_shadow.py
"""
import struct, sys, os, time
import numpy as np, trimesh
from trimesh.ray.ray_pyembree import RayMeshIntersector

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..')
RES = os.path.join(ROOT, 'Assets', 'Resources', 'Car')
RootScale = 3.40 / 3.135
TyreSquash, Drop, DropY0, DropY1 = 0.004, 0.045, 0.30, 0.52
AxleZY = [(1.724, 0.32), (-1.411, 0.32)]
def tyre_target(front): return (0.705 if front else 0.710) * 0.5 / RootScale
def wheel_y(front): return tyre_target(front) - TyreSquash
def fit_tyre(pos, idx, front):
    r_all = np.hypot(pos[:, 1], pos[:, 2]); ri = r_all[np.unique(idx)]
    R, rb = ri.max(), ri.min(); Rt = tyre_target(front)
    if R <= 0 or R >= Rt or rb >= R - 0.02: return pos
    k = (Rt - rb) / (R - rb); pos = pos.copy()
    m = (r_all >= rb) & (r_all >= 1e-5); s = (rb + (r_all[m] - rb) * k) / r_all[m]
    pos[m, 1] *= s; pos[m, 2] *= s; return pos
def lower_body(pos):
    pos = pos.copy(); band = DropY1 - DropY0
    fy = np.clip((DropY1 - pos[:, 1]) / band, 0, 1)
    xs = np.clip((np.abs(pos[:, 0]) - 0.20) / 0.36, 0, 1); keep = np.zeros(len(pos))
    for az, ay in AxleZY:
        r = np.hypot(pos[:, 2] - az, pos[:, 1] - ay); keep = np.maximum(keep, np.clip((0.31 - r) / 0.06, 0, 1) * xs)
    pos[:, 1] -= Drop * fy * (1 - keep) * (fy > 0); return pos
def load_shadow_src(path):
    d = open(path, 'rb').read(); assert d[:3] == b'F2M'; has_col = d[3:4] == b'2'; o = 4
    def I():
        nonlocal o; v = struct.unpack_from('<i', d, o)[0]; o += 4; return v
    def F():
        nonlocal o; v = struct.unpack_from('<f', d, o)[0]; o += 4; return v
    n = I(); V = []; T = []; base = 0
    for _ in range(n):
        ln = I(); name = d[o:o + ln].decode('utf8'); o += ln
        mid = I(); piv = np.array([F(), F(), F()]); nv = I(); ni = I()
        pos = np.frombuffer(d, '<f4', nv * 3, o).reshape(nv, 3).astype(np.float64); o += nv * 12; o += nv * 12
        if has_col: o += nv * 4
        idx = np.frombuffer(d, '<i4', ni, o).reshape(-1, 3).copy(); o += ni * 4
        wheel = name.startswith('wheel_')
        if mid == 6 or name.startswith('steer_') or (wheel and not name.endswith('_tyre')): continue
        if wheel: piv[1] = wheel_y(name[6] == 'F'); pos = fit_tyre(pos, idx, name[6] == 'F')
        else: pos = lower_body(pos)
        V.append(pos + piv); T.append(idx + base); base += nv
    return np.vstack(V), np.vstack(T)
def sun(az, el):
    a, e = np.radians(az), np.radians(el); return np.array([np.sin(a) * np.cos(e), np.sin(e), np.cos(a) * np.cos(e)])
def views(els, step):
    for el in els:
        for az in np.arange(0, 360, step): yield az, el
def rays_for(V, L, dx):
    q = V - L[None, :] * (V[:, 1] / L[1])[:, None]
    xs = np.arange(q[:, 0].min() - 0.05, q[:, 0].max() + 0.05, dx); zs = np.arange(q[:, 2].min() - 0.05, q[:, 2].max() + 0.05, dx)
    GX, GZ = np.meshgrid(xs, zs); P = np.stack([GX.ravel(), np.full(GX.size, 0.003), GZ.ravel()], 1)
    return P + L * 0.002, np.tile(L, (len(P), 1))

if __name__ == '__main__':
    t0 = time.time()
    V, T = load_shadow_src(os.path.join(RES, 'car_far.bytes'))
    mesh = trimesh.Trimesh(V, T, process=False); rm = RayMeshIntersector(mesh, scale_to_box=False); nt = len(T)
    print('shadow source: %d vertices, %d triangles' % (len(V), nt))
    # 1) static greedy set cover on a coarse set of views: most-shading triangles first
    TR = []; RY = []; base = 0
    for az, el in views((8, 13, 24, 29, 38, 42), 10.0):
        o, dd = rays_for(V, sun(az, el), 0.02)
        it, ir = rm.intersects_id(o, dd, multiple_hits=True, max_hits=64)[:2]; TR.append(it); RY.append(ir + base); base += len(o)
    TR = np.concatenate(TR); RY = np.concatenate(RY); cover = np.bincount(TR, minlength=nt)
    srt = np.argsort(TR, kind='stable'); TRs = TR[srt]; RYs = RY[srt]; st = np.searchsorted(TRs, np.arange(nt + 1))
    covered = np.zeros(base, bool); keep = np.zeros(nt, bool)
    for t in np.argsort(-cover):
        if cover[t] == 0: break
        r = RYs[st[t]:st[t + 1]]
        if not covered[r].all(): keep[t] = True; covered[r] = True
    print('set cover: %d of %d triangles (%.0f s)' % (keep.sum(), nt, time.time() - t0), flush=True)
    del TR, RY, TRs, RYs
    # 2) fill-in over a much denser set of views (every 5 deg, sun 6..80 deg, 1.5 cm): any ray that hits the car but no
    # kept triangle adds its most-shading triangle
    added = 0
    for az, el in views((6, 8, 10, 13, 16, 20, 24, 27, 29, 33, 38, 42, 47, 55, 65, 80), 5.0):
        o, dd = rays_for(V, sun(az, el), 0.015)
        it, ir = rm.intersects_id(o, dd, multiple_hits=True, max_hits=64)[:2]
        if len(it) == 0: continue
        hitk = np.zeros(len(o), bool); hitk[ir[keep[it]]] = True
        miss = ~hitk[ir]                                   # hits on rays no kept triangle covers
        if miss.any():
            r_m = ir[miss]; t_m = it[miss]; order = np.lexsort((-cover[t_m], r_m)); r_m = r_m[order]; t_m = t_m[order]
            first = np.r_[True, r_m[1:] != r_m[:-1]]; new = np.unique(t_m[first]); new = new[~keep[new]]
            keep[new] = True; added += len(new)
    print('fill-in: +%d -> %d of %d triangles (%.0f s)' % (added, keep.sum(), nt, time.time() - t0), flush=True)
    # The greedy pass can leave redundant faces. For rays where the nearest
    # face belongs to a small candidate set, check for a second blocker from
    # outside that set. Removing all redundant candidates together is safe.
    # Check a quarter at a time. The other faces always remain
    # fixed during a pass, so independent removals cannot open a hole.
    for group in (None, 1, 2, 3):
        km = trimesh.Trimesh(V, T[keep], process=False)
        krm = RayMeshIntersector(km, scale_to_box=False)
        # First sample evenly across kept faces, then vary the sample
        # using the original indices to find additional redundant faces.
        candidates = (np.arange(keep.sum()) % 4 == 0 if group is None
                      else np.flatnonzero(keep) % 4 == group)
        other = trimesh.Trimesh(V, T[keep][~candidates], process=False)
        blockers = RayMeshIntersector(other, scale_to_box=False)
        for spacing, angles in [(0.02, views((8, 13, 24, 29, 38, 42), 10.0)),
                                (0.015, views((6, 8, 10, 13, 16, 20, 24, 27, 29, 33, 38, 42, 47, 55, 65, 80), 5.0))]:
            for az, el in angles:
                o, dd = rays_for(V, sun(az, el), spacing)
                first = krm.intersects_first(o, dd)
                test = np.flatnonzero((first >= 0) & candidates[first])
                if len(test):
                    covered = blockers.intersects_any(o[test], dd[test])
                    candidates[first[test[~covered]]] = False
        keep[keep] = ~candidates
        print('shadow faces after group', group, keep.sum(), flush=True)
    # 3) check on headings / heights never used above: kept triangles vs all, on a 1.5 cm grid
    km = trimesh.Trimesh(V, T[keep], process=False); krm = RayMeshIntersector(km, scale_to_box=False); worst = 0.0
    for az, el in ((17.0, 9.0), (133.0, 18.0), (251.0, 31.0), (322.0, 44.0), (77.0, 60.0)):
        o, dd = rays_for(V, sun(az, el), 0.015); a = rm.intersects_any(o, dd); b = krm.intersects_any(o, dd)
        e = (a != b).sum() / max(a.sum(), 1); worst = max(worst, e)
        print('  check sun %3d round %2d high: %.4f%% of the shadow differs' % (az, el, 100 * e))
    bits = np.packbits(keep.astype(np.uint8), bitorder='little')
    with open(os.path.join(RES, 'car_shadow_keep.bytes'), 'wb') as f: f.write(b'F2K1' + struct.pack('<i', nt) + bits.tobytes())
    # 4) the sky shade: share of the sky each road point sees (cosine-weighted, 512 directions), 2.5 cm texels
    n = 512; i = np.arange(n) + 0.5; r = np.sqrt(i / n); ph = i * np.pi * (3 - np.sqrt(5))
    D = np.stack([r * np.cos(ph), np.sqrt(1 - r * r), r * np.sin(ph)], 1)
    x0, x1, z0, z1, dx = -2.2, 2.2, -3.6, 3.8, 0.025  # reaches out to where less than ~3 % of the sky is hidden
    w = int(round((x1 - x0) / dx)); h = int(round((z1 - z0) / dx))
    xs = x0 + (np.arange(w) + 0.5) * dx; zs = z0 + (np.arange(h) + 0.5) * dx
    GX, GZ = np.meshgrid(xs, zs); P = np.stack([GX.ravel(), np.full(GX.size, 0.003), GZ.ravel()], 1); S = np.zeros(len(P))
    for j in range(0, n, 16):
        d = D[j:j + 16]; oo = np.repeat(P, len(d), 0); dd = np.tile(d, (len(P), 1))
        S += (~rm.intersects_any(oo + dd * 0.002, dd)).reshape(len(P), len(d)).sum(1)
    dark = 1 - (S / n).reshape(h, w)
    # the quad's edge must not show: fade the last 8 texels to nothing (the shade there is ~3 % or less)
    ex = np.minimum(np.arange(w), np.arange(w)[::-1]); ez = np.minimum(np.arange(h), np.arange(h)[::-1])
    edge = np.clip(np.minimum(ex[None, :], ez[:, None]) / 8.0, 0, 1); edge = edge * edge * (3 - 2 * edge)
    print('sky shade: %dx%d texels, darkest %.2f, at the quad edge before the fade %.3f (%.0f s)'
          % (w, h, dark.max(), max(dark[0].max(), dark[-1].max(), dark[:, 0].max(), dark[:, -1].max()), time.time() - t0))
    q = np.clip(np.round(dark * edge * 255), 0, 255).astype(np.uint8)
    with open(os.path.join(RES, 'car_skyshade.bytes'), 'wb') as f:
        f.write(b'F2A1' + struct.pack('<ii4f', w, h, x0, x1, z0, z1) + q.tobytes())
    print('done, worst check %.4f%%' % (100 * worst))
