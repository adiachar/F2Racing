#!/usr/bin/env python3
"""Bakes Assets/Resources/Car/car_cockpit_keep.bytes: which triangles of the full car's body parts (car.bytes: paint,
carbon, white, metal, light) the cockpit view can ever need. CarCockpitTrim.cs draws only those while the camera is at
the driver's eyes (on top of its old rule, which drops what lies wholly behind the plane z = 0).

Two sets per triangle:
  * SEEN: it is the first thing a ray from the eye hits, for any eye in the box below (seat height / position settings, head
    sway, shake, the brake lunge, the body's pitch and roll under the camera) and any point of the car: what the eye can
    see, in any direction;
  * CAST: it is the first thing between a seen point and the sun, for any sun direction (the High / Ultra self-shadow map draws
    the cockpit's renderers as casters: a shadow on something you can see must keep its caster); seen points are the
    kept body, the front tyres and rims, the halo, the steering wheel and a box where the driver sits.
    Skip a fixed caster if visible fixed bodywork blocks every sampled ray it would shadow.
Occluders are the body parts only: the wheels (they steer), the steering wheel (it turns), the halo (Settings can hide
it in the cockpit) and the driver never hide anything here, so the set is on the safe side.

Geometry as the game builds it (CarModel.CreateFromAsset): tyres FitTyre'd, wheels at WheelY, the lower body dropped.
The game keeps the triangle order of a body part from the file (Compact, LowerBody and CarDecals.Split keep it; twins,
when made, are appended), then CarModel.SplitWings cuts paint / carbon / white into the rest ("carbon") and the wing
pieces ("carbon_dmg1" ..) in that order: the bits are written per mesh the game makes, named like its GameObject. A
mesh whose triangle count no longer matches is not trimmed by these bits (CarCockpitTrim checks, with a warning), so a
stale file only costs speed. Re-run after any change
to car.bytes (Tools/CarMesh/resimplify.py, Tools/add_mirror_glass.py).

Format "F2C1": int mesh count; per mesh: int name length, UTF-8 name, int triangle count, then two bit arrays of
ceil(count / 8) bytes each (bit k = triangle k of the mesh, little bit order): SEEN (the eye can see it) and CAST (it can
throw a self-shadow onto something seen). The game draws SEEN, plus CAST while the self-shadow map is on (High / Ultra
with Shadows on), because that map draws the same renderers as casters.
Needs numpy, trimesh, embreex:  pip install numpy trimesh embreex
Run:  python3 Tools/CarMesh/bake_cockpit_keep.py   (about a minute)
"""
import os, struct, sys, time
import numpy as np, trimesh
from trimesh.ray.ray_pyembree import RayMeshIntersector

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.join(HERE, '..', '..')
RES = os.path.join(ROOT, 'Assets', 'Resources', 'Car')
sys.path.insert(0, os.path.join(ROOT, 'Tools', 'Shadow'))
from bake_car_shadow import wheel_y, fit_tyre, lower_body  # noqa: E402  (the game's geometry, shared with the shadow bake)

TRIM = ('paint_red', 'carbon', 'white', 'metal', 'light')  # the parts CarCockpitTrim trims (pivot 0, the body frame)
TrimZ = 0.0
# eye box, model units in the car's frame (GameManager: eye (0, 0.76 + seat height, 0.30 + seat position) + DriverFeel
# offset; seat height +-0.08, position +-0.10; sway +-0.02, shake +-0.025 at 200 %, surge/lunge -0.015 .. +0.08; the body
# pitches and rolls up to 1.7 deg under the camera: ~2.5 cm more each way)
EX = (-0.08, 0.0, 0.08)
EY = (0.60, 0.68, 0.76, 0.84, 0.92)
EZ = (0.13, 0.27, 0.41, 0.55)
# where the driver sits (shoulders, arms, helmet, gloves): receivers of the self-shadow
DRV = dict(x=(-0.26, 0.26), y=(0.50, 0.96), z=(-0.05, 0.75), step=0.03)


def load(path):
    d = open(path, 'rb').read(); assert d[:4] == b'F2M2'; o = 4
    def I():
        nonlocal o; v = struct.unpack_from('<i', d, o)[0]; o += 4; return v
    def F():
        nonlocal o; v = struct.unpack_from('<f', d, o)[0]; o += 4; return v
    parts = []
    for _ in range(I()):
        ln = I(); name = d[o:o + ln].decode('utf8'); o += ln
        mid = I(); piv = np.array([F(), F(), F()]); nv = I(); ni = I()
        pos = np.frombuffer(d, '<f4', nv * 3, o).reshape(nv, 3).astype(np.float64); o += nv * 12 + nv * 12 + nv * 4
        idx = np.frombuffer(d, '<i4', ni, o).reshape(-1, 3).copy(); o += ni * 4
        wheel = name.startswith('wheel_')
        if wheel:
            piv[1] = wheel_y(name[6] == 'F')
            if name.endswith('_tyre'): pos = fit_tyre(pos, idx, name[6] == 'F')
        elif not name.startswith('steer_'):
            pos = lower_body(pos)
        parts.append((name, mid, pos + piv, idx))
    return parts


SPLIT = ('carbon', 'white', 'paint_red')  # the parts CarModel.SplitWings cuts into wing pieces


def wing_region(tri):
    """CarModel.WingRegion of each triangle's centre ((a + b + c) / 3 in float32), and how close any centre is to a boundary"""
    c = ((tri[:, 0] + tri[:, 1]) + tri[:, 2]) / np.float32(3)
    x, y, z = c[:, 0], c[:, 1], c[:, 2]; ax = np.abs(x)
    reg = np.zeros(len(c), int)
    front = (z > np.float32(2.05)) & (y < np.float32(0.5)) & (ax > np.float32(0.14))
    reg[front] = np.where(ax[front] > np.float32(0.68), np.where(x[front] < 0, 3, 4), np.where(x[front] < 0, 1, 2))
    rear = ~front & (z < np.float32(-1.75)) & (y > np.float32(0.5)); reg[rear] = 5
    # margin: only the tests that decide (the others hold, so a one-ulp difference in that one would move the triangle)
    f32 = np.float32; inf = np.full(len(c), np.inf)
    zf, yf, xf = z > f32(2.05), y < f32(0.5), ax > f32(0.14)
    m = [np.where(yf & xf, np.abs(z - f32(2.05)), inf), np.where(zf & xf, np.abs(y - f32(0.5)), inf),
         np.where(zf & yf, np.abs(ax - f32(0.14)), inf), np.where(front, np.abs(ax - f32(0.68)), inf),
         np.where(~front & (y > f32(0.5)), np.abs(z + f32(1.75)), inf), np.where(~front & (z < f32(-1.75)), np.abs(y - f32(0.5)), inf)]
    return reg, float(min(a.min() for a in m))


def samples(V, T, rng, per_cm2=0.25, lo=3, hi=48):
    """centroids plus random points, more on big triangles; returns points and their triangle index"""
    tri = V[T]; area = 0.5 * np.linalg.norm(np.cross(tri[:, 1] - tri[:, 0], tri[:, 2] - tri[:, 0]), axis=1)
    n = np.clip(np.ceil(area * 1e4 * per_cm2), lo, hi).astype(int)  # model units^2 -> cm^2 (near enough)
    owner = np.repeat(np.arange(len(T)), n)
    b = rng.dirichlet([1, 1, 1], len(owner)); P = (tri[owner] * b[:, :, None]).sum(1)
    first = np.r_[0, np.cumsum(n)[:-1]]; P[first] = tri.mean(1)  # each triangle's first sample is its centroid
    return P, owner


def picture(e, yaw, pitch, W=840, H=360, vfov=80.0):
    """view rays of a cockpit picture from eye e (vertical field vfov, W x H), head turned by yaw and pitched"""
    th = np.tan(np.radians(vfov / 2)); tw = th * W / H
    u, v = np.meshgrid((np.arange(W) + 0.5) / W * 2 - 1, (np.arange(H) + 0.5) / H * 2 - 1)
    d = np.stack([u.ravel() * tw, v.ravel() * th, np.ones(W * H)], 1)
    cp, sp, cy, sy = np.cos(pitch), np.sin(pitch), np.cos(yaw), np.sin(yaw)
    d = d @ np.array([[1, 0, 0], [0, cp, -sp], [0, sp, cp]]).T @ np.array([[cy, 0, sy], [0, 1, 0], [-sy, 0, cy]]).T
    return d / np.linalg.norm(d, axis=1)[:, None]


def main():
    t0 = time.time(); rng = np.random.default_rng(7)
    parts = load(os.path.join(RES, 'car.bytes'))
    occ = [(n, p, t) for (n, m, p, t) in parts if n in TRIM]
    off = np.r_[0, np.cumsum([len(t) for _, _, t in occ])]
    V = np.vstack([p for _, p, _ in occ]); base = np.r_[0, np.cumsum([len(p) for _, p, _ in occ])[:-1]]
    T = np.vstack([t + b for (_, _, t), b in zip(occ, base)]); nt = len(T)
    rm = RayMeshIntersector(trimesh.Trimesh(V, T, process=False), scale_to_box=False)
    print('body: %d triangles in %s' % (nt, ', '.join('%s %d' % (n, len(t)) for n, _, t in occ)), flush=True)

    # 1) seen from the eye box
    P, _ = samples(V, T, rng)
    eyes = [np.array([x, y, z]) for x in EX for y in EY for z in EZ]
    eyes += list(np.column_stack([rng.uniform(EX[0], EX[-1], 40), rng.uniform(EY[0], EY[-1], 40), rng.uniform(EZ[0], EZ[-1], 40)]))
    seen = np.zeros(nt, bool)
    for e in eyes:
        d = P - e; d /= np.linalg.norm(d, axis=1)[:, None]
        h = rm.intersects_first(np.broadcast_to(e, d.shape).copy(), d); seen[h[h >= 0]] = True
    n0 = seen.sum()
    # ... plus dense pictures (slivers a sample point misses): every box corner and random eyes, head turned and nodding
    corners = [np.array([x, y, z]) for x in (EX[0], EX[-1]) for y in (EY[0], EY[-1]) for z in (EZ[0], EZ[-1])]
    rnd = list(np.column_stack([rng.uniform(EX[0], EX[-1], 80), rng.uniform(EY[0], EY[-1], 80), rng.uniform(EZ[0], EZ[-1], 80)]))
    grid = [np.array([x, y, z]) for x in EX for y in EY for z in EZ]
    for e in corners + grid + rnd:
        for yaw in (-14, 0, 14):
            d = picture(e, np.radians(yaw + rng.uniform(-4, 4)), np.radians(rng.uniform(-8, 4)), 1260, 540)
            h = rm.intersects_first(np.broadcast_to(e, d.shape).copy(), d); seen[h[h >= 0]] = True
    print('seen from the eye box (%d eyes, %d points; %d pictures): %d of %d (pictures added %d) (%.0f s)'
          % (len(eyes), len(P), 3 * (len(corners) + len(grid) + len(rnd)), seen.sum(), nt, seen.sum() - n0, time.time() - t0), flush=True)

    # a seen triangle's neighbours (sharing a corner, welded at 0.5 mm) are kept too: the slivers along silhouettes that only
    # show from eyes between the ones above
    key = np.round(V / 5e-4).astype(np.int64); _, wid = np.unique(key, axis=0, return_inverse=True); wid = wid.ravel()
    WT = wid[T]; vs = np.zeros(wid.max() + 1, bool); vs[WT[seen].ravel()] = True
    ring = vs[WT].any(1) & ~seen
    print('  + neighbours: %d' % ring.sum(), flush=True)
    seen |= ring

    # 2) casters of a shadow onto anything seen: rays from seen points towards the sun, first body triangle hit. Only from
    # points whose seen side faces the sun (the shaders read no shadow on a pixel turned from the sun) and that the eye
    # can see (the halo, the front wheels and the steering wheel may be hidden behind the body)
    ec = np.array([0.0, 0.76, 0.34]); RP = []; RN = []; RS = []
    def receivers(pv, tv, keepmask=None):
        P2, own = samples(pv, tv, rng, per_cm2=0.06, lo=1, hi=12)
        tri = pv[tv]; n = np.cross(tri[:, 1] - tri[:, 0], tri[:, 2] - tri[:, 0]); n /= np.maximum(np.linalg.norm(n, axis=1), 1e-12)[:, None]
        N2 = n[own]; N2 *= np.sign(((ec - P2) * N2).sum(1))[:, None]  # the side that faces the eye
        if keepmask is not None: P2, N2 = P2[keepmask[own]], N2[keepmask[own]]
        RP.append(P2); RN.append(N2); RS.append(np.full(len(P2), keepmask is not None))  # seen body: seen by construction
    behind = (V[T][:, :, 2] < TrimZ).all(1)
    receivers(V, T, seen & ~behind)  # only what is drawn: seen, and not wholly behind the plane
    for n, m, p, t in parts:
        if n.startswith('halo_') or n.startswith('steer_') or (n.startswith('wheel_F') and not n.endswith('hubstatic')): receivers(p, t)
    g = [np.arange(a, b + 1e-9, DRV['step']) for a, b in (DRV['x'], DRV['y'], DRV['z'])]
    D = np.stack(np.meshgrid(*g, indexing='ij'), -1).reshape(-1, 3); RP.append(D); RN.append(np.full(D.shape, np.nan)); RS.append(np.zeros(len(D), bool))
    R = np.vstack(RP); RNo = np.vstack(RN); vis = np.concatenate(RS)
    for e in [np.array([x, y, z]) for x in EX for y in (EY[0], EY[-1]) for z in (EZ[0], EZ[-1])] + [ec]:
        q = ~vis; d = R[q] - e; dist = np.linalg.norm(d, axis=1); d /= dist[:, None]
        hit = np.zeros(len(d), bool)
        _, ir, loc = rm.intersects_id(np.broadcast_to(e, d.shape).copy(), d, multiple_hits=False, return_locations=True)
        hit[ir] = np.linalg.norm(loc - e, axis=1) < dist[ir] - 3e-3
        vis[np.flatnonzero(q)[~hit]] = True
    R, RNo = R[vis], RNo[vis]
    # Keep a caster-only triangle unless every one of its sampled shadow
    # rays is also blocked by visible, non-detachable bodywork.
    fixed = ~behind
    for i, (name, _, _) in enumerate(occ):
        if name in SPLIT:
            sl = slice(off[i], off[i + 1])
            fixed[sl] &= wing_region(V[T[sl]].astype(np.float32))[0] == 0
    solid = trimesh.Trimesh(V, T[seen & fixed], process=False)
    blockers = RayMeshIntersector(solid, scale_to_box=False)
    cast = np.zeros(nt, bool); ndir = 0
    for el in (5, 10, 16, 24, 33, 44, 57, 72, 87):
        for az in np.arange(0, 360, 12 if el < 60 else 30):
            a, e = np.radians(az), np.radians(el)
            L = np.array([np.sin(a) * np.cos(e), np.sin(e), np.cos(a) * np.cos(e)])
            lit = ~(((RNo * L).sum(1)) <= 0.02)  # (nan normals, the driver box: always)
            Q = R[lit]
            origins = Q + L * 2e-3
            directions = np.broadcast_to(L, Q.shape).copy()
            h = rm.intersects_first(origins, directions)
            hits = np.flatnonzero(h >= 0)
            candidates = hits[fixed[h[hits]] & ~seen[h[hits]]]
            if len(candidates):
                redundant = blockers.intersects_any(origins[candidates], directions[candidates])
                h[candidates[redundant]] = -1
            cast[h[h >= 0]] = True
            ndir += 1
    print('self-shadow casters (%d sun directions, %d receiver points the eye sees): %d, of them not seen: %d (%.0f s)'
          % (ndir, len(R), cast.sum(), (cast & ~seen).sum(), time.time() - t0), flush=True)

    keep = seen | cast
    print('cockpit view, body triangles drawn: old rule (plane only) %d, new rule (plane + this file) %d of %d; without the self-shadow casters %d'
          % ((~behind).sum(), (keep & ~behind).sum(), nt, (seen & ~behind).sum()))
    # 3) check from eyes and views never used above: pixels of a wide cockpit picture (80 deg vertical field, the
    # widest setting, on a 21:9 screen; head turned and nodding) whose first body hit is not SEEN must be none
    bad = 0; tot = 0
    for k in range(96):
        e = np.array([rng.uniform(EX[0], EX[-1]), rng.uniform(EY[0], EY[-1]), rng.uniform(EZ[0], EZ[-1])])
        d = picture(e, np.radians(rng.uniform(-12, 12)), np.radians(rng.uniform(-8, 4)))
        h = rm.intersects_first(np.broadcast_to(e, d.shape).copy(), d); h = h[h >= 0]
        tot += len(h); bad += (~seen[h]).sum()
        seen[h] = True  # include extra slivers found by these views
    print('check, 96 new eyes x 302k pixels: %d of %d car pixels land on a triangle not kept (%.4f%%)' % (bad, tot, 100.0 * bad / max(tot, 1)), flush=True)
    # 4) the file's parts as the game draws them: CarModel.SplitWings cuts paint / carbon / white into the rest of the car
    # ("carbon") and up to five wing pieces ("carbon_dmg1" ..), each keeping the file's triangle order, by the centre of
    # each triangle (WingRegion, float maths as in C#). One entry per mesh the game makes, named like its GameObject.
    out = bytearray(); entries = 0; margin = 1e9
    for i, (n, _, t) in enumerate(occ):
        sl = slice(off[i], off[i + 1]); dr = ~behind[sl]
        subsets = [(n, np.arange(len(t)))]
        if n in SPLIT:
            reg, mg = wing_region(V[T[sl]].astype(np.float32)); margin = min(margin, mg)
            if (reg > 0).any(): subsets = [(n if k == 0 else '%s_dmg%d' % (n, k), np.flatnonzero(reg == k)) for k in range(6) if (reg == k).any()]
        for name, ix in subsets:
            nb = name.encode('utf8'); se = seen[sl][ix]; ca = cast[sl][ix]; d2 = dr[ix]
            out += struct.pack('<i', len(nb)) + nb + struct.pack('<i', len(ix))
            out += np.packbits(se.astype(np.uint8), bitorder='little').tobytes() + np.packbits(ca.astype(np.uint8), bitorder='little').tobytes()
            entries += 1
            print('  %-12s %6d triangles, drawn in the cockpit: %6d -> %6d (with the casters %6d)' % (name, len(ix), d2.sum(), (se & d2).sum(), ((se | ca) & d2).sum()))
    print('  (closest triangle centre to a wing-piece boundary: %.2g model units)' % margin)
    out = bytearray(b'F2C1') + struct.pack('<i', entries) + out
    with open(os.path.join(RES, 'car_cockpit_keep.bytes'), 'wb') as f: f.write(out)
    print('wrote car_cockpit_keep.bytes, %d bytes (%.0f s)' % (len(out), time.time() - t0))


if __name__ == '__main__':
    main()
