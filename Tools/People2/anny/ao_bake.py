# ao_bake.py — ambient occlusion per vertex of a game mesh (Blender's BVH ray casts; run by driver_new.py):
# cosine-weighted rays over each vertex's hemisphere, a hit closer than DIST counts as occluded, its weight falling
# with distance (so a far wall shades softly and a tight fold darkly). Adi: the previews (path traced) looked real and
# the game flat: the game has no shadows in the folds, so they are baked into the atlas.
#   blender -b -P ao_bake.py -- in.npz (P, N, I) out.npy [rays=64] [dist=0.16]
import sys
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

a = sys.argv[sys.argv.index('--') + 1:]
d = np.load(a[0]); P, N, I = d['P'].astype(np.float64), d['N'].astype(np.float64), d['I'].astype(np.int64)
NR = int(a[2]) if len(a) > 2 else 64; DIST = float(a[3]) if len(a) > 3 else 0.16
bvh = BVHTree.FromPolygons([tuple(p) for p in P], [tuple(int(x) for x in t) for t in I], all_triangles=True, epsilon=0.0)
# fixed cosine-weighted directions (a Fibonacci disc lifted to the hemisphere), rotated per vertex onto its normal
k = np.arange(NR) + 0.5; r = np.sqrt(k / NR); th = k * 2.399963229728653
D = np.stack([r * np.cos(th), r * np.sin(th), np.sqrt(np.maximum(1 - r * r, 0))], 1)
Nn = N / (np.linalg.norm(N, axis=1, keepdims=True) + 1e-12)
ao = np.ones(len(P), np.float32)
rng = np.random.default_rng(7)
for v in range(len(P)):
    n = Nn[v]
    t = np.cross(n, [0.0, 1.0, 0.0] if abs(n[1]) < 0.9 else [1.0, 0.0, 0.0]); t /= np.linalg.norm(t); b = np.cross(n, t)
    rot = rng.uniform(0, 2 * np.pi); c, s = np.cos(rot), np.sin(rot); t, b = c * t + s * b, -s * t + c * b
    W = D[:, :1] * t + D[:, 1:2] * b + D[:, 2:] * n
    o = Vector(P[v] + n * 0.0015); occ = 0.0
    for w in W:
        hit = bvh.ray_cast(o, Vector(w), DIST)
        if hit[0] is not None: occ += 1.0 - (hit[3] / DIST) ** 2 * 0.6
    ao[v] = 1.0 - occ / NR
np.save(a[1], ao)
print('ao baked', len(P), 'verts, mean %.3f, min %.3f' % (ao.mean(), ao.min()))
