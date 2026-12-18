"""fill.py - no open fields round the game's own circuits (Adi, Dec 17: "I don't want any open space when I'm in the
track ... either trees, more trees, or some buildings ... car parking"; "It should look realistic"; "performance cannot
be compromised").

The game's own layouts (CIRCUITS own_layout) run through the real circuits' estates, which the map has as lawn,
grass, farmland or "residential" grounds with a few trees: from the car, wide open fields. Here the open land from
just past the barrier's service strip (near, from the track's edge) to `far` becomes what a real circuit has round
it: woods (forest areas, kind 1) with a ragged edge and a few glades, and car parks (paved, kind 7) by the track.
Only map data changes: the game draws forest areas with its usual budgets (the same number of card trees, nearest
the track first, the edge bands and far tree lines under their caps; the forest's inside is the ground texture) and
fills car parks with its parked cars under their own budget (painted into the ground on Low). Nothing new is drawn.

Never over: buildings (and their gardens), roads, rails, water, paving, sand, rock, parks, woods already mapped,
the pits and paddock (the start straight), and never within `near` of the track's edge.
"""
import numpy as np
import shapely
from rasterio import features
from rasterio.transform import Affine
from scipy import ndimage
from scipy.spatial import cKDTree

OPEN = (0, 2, 3, 10, 11)       # grass, farmland, residential grounds, wetland, the old circuit's own ground
G = 4.0                        # m, the grid the fill is worked out on


def _no_holes(poly):
    """The game's areas are outer rings only: cut a polygon with holes into pieces without (each cut runs through a hole)."""
    out, stack = [], [poly]
    while stack:
        p = stack.pop()
        if p.is_empty or p.area < 1.0:
            continue
        if len(p.interiors) == 0:
            out.append(p)
            continue
        cx = shapely.Polygon(p.interiors[0]).centroid.x
        x0, z0, x1, z1 = p.bounds
        cut = shapely.box(x0 - 1, z0 - 1, cx, z1 + 1)
        for q in (shapely.intersection(p, cut), shapely.difference(p, cut)):
            for g in shapely.get_parts(q):
                if g.geom_type == "Polygon":
                    stack.append(g)
    return out


def _noise(shape, sigma, rng):
    """Smooth noise ranked to 0..1 (uniform)."""
    n = ndimage.gaussian_filter(rng.standard_normal(shape), sigma, mode="wrap")
    r = np.empty(n.size)
    r[np.argsort(n, axis=None)] = np.linspace(0.0, 1.0, n.size)
    return r.reshape(shape)


def add_fill(c, groups, rbox, ring_ccw, log):
    """-> (the areas in the game's drawing order, the woods' front-row trees (x, z, height))."""
    cfg = dict(near=16.0, far=300.0, cover_near=0.92, cover_far=0.8, parks=6, seed=7, belt=16.0, belt_step=6.5, tree_h=(13.0, 21.0))
    cfg.update(c.cfg.get("fill", {}))
    P = c.trk[:, :2]
    hw = c.hw
    N = len(P)
    ds = float(c.meta["ds"])
    L = N * ds
    far, near = cfg["far"], cfg["near"]
    x0, z0 = P.min(0) - far - 40
    x1, z1 = P.max(0) + far + 40
    rx0, rz0, rx1, rz1 = rbox.bounds
    x0, z0, x1, z1 = max(x0, rx0), max(z0, rz0), min(x1, rx1), min(z1, rz1)
    nx, nz = int((x1 - x0) / G), int((z1 - z0) / G)
    tr = Affine(G, 0, x0, 0, G, z0)
    gx = x0 + (np.arange(nx) + 0.5) * G
    gz = z0 + (np.arange(nz) + 0.5) * G
    XX, ZZ = np.meshgrid(gx, gz)
    pts = np.c_[XX.ravel(), ZZ.ravel()]

    # the land as the game sees it: land cover, then land use (larger first, later wins), then water
    order = []
    for grp in (0, 1, 2):
        order += [(k, r) for a, k, r in sorted(groups[grp], key=lambda e: -e[0])]
    shapes = [(shapely.Polygon(r), k + 1) for k, r in order]
    kind = features.rasterize(shapes, out_shape=(nz, nx), transform=tr, fill=0, dtype="uint8").astype(np.int16) - 1  # -1: no area
    # buildings and their gardens
    bmask = np.zeros((nz, nx), bool)
    if c.bldg:
        bmask = features.rasterize([(shapely.Polygon(b[5]), 1) for b in c.bldg], out_shape=(nz, nx), transform=tr, fill=0,
                                   all_touched=True, dtype="uint8").astype(bool)
    bdist = ndimage.distance_transform_edt(~bmask) * G
    # roads and rails, with their verges
    road = np.zeros((nz, nx), bool)
    if c.lines:
        rl = []
        for k, w, lp in c.lines:
            if len(lp) < 2:
                continue
            rl.append((shapely.buffer(shapely.LineString(lp), w / 2 + (6.0 if k == 5 else 4.0), quad_segs=2), 1))
        road = features.rasterize(rl, out_shape=(nz, nx), transform=tr, fill=0, all_touched=True, dtype="uint8").astype(bool)
    # the track: distance from its edge, where along the lap, which side
    tt = cKDTree(P)
    d, idx = tt.query(pts)
    edge = (d - hw).reshape(nz, nx)
    idx = idx.reshape(nz, nx)
    tan = np.roll(P, -1, 0) - np.roll(P, 1, 0)
    tan /= np.linalg.norm(tan, axis=1)[:, None]
    rel = pts - P[idx.ravel()]
    side = np.sign(tan[idx.ravel(), 0] * rel[:, 1] - tan[idx.ravel(), 1] * rel[:, 0]).reshape(nz, nx)  # +1 left of travel
    s = idx * ds
    # pits and paddock: the start straight (the pit lane's side deeper)
    pit = int(cfg.get("pit", c.cfg.get("pit", 1)))
    start = (s > L - 420.0) | (s < 320.0)
    paddock = start & (((side == pit) & (edge < 170.0)) | ((side != pit) & (edge < 45.0)))

    open_ = np.isin(kind, OPEN) | (kind < 0)
    ok = open_ & (edge >= near) & (edge <= far) & ~road & ~paddock
    ok &= bdist >= 14.0
    # homes' gardens stay gardens: where buildings stand close together (a street, a village), not round the circuit's
    # own scattered buildings on its lawns
    dens = ndimage.uniform_filter(bmask.astype(np.float32), size=int(120.0 / G) | 1)
    ok &= ~((dens > 0.06) & (bdist < 40.0))
    n_open = int(ok.sum())

    # ---- car parks: by the track, every ~600 m of the lap where a whole one fits on open land, parallel to the road
    rng = np.random.default_rng(cfg["seed"])
    okf = ok.ravel()
    parks, taken = [], []
    sizes = [(130.0, 55.0), (100.0, 45.0), (75.0, 35.0)]
    want = int(cfg["parks"])
    step = max(1, int(25.0 / ds))
    best_at = []
    for i in range(0, N, step):
        t = tan[i]
        nrm = np.array([-t[1], t[0]])   # left
        for sd in (1, -1):
            for off in (26.0, 40.0, 60.0, 90.0):
                for (ln, wd) in sizes:
                    cxz = P[i] + nrm * sd * (hw + off + wd / 2)
                    u = np.linspace(-ln / 2, ln / 2, int(ln / 6) + 1)
                    v = np.linspace(-wd / 2, wd / 2, int(wd / 6) + 1)
                    UU, VV = np.meshgrid(u, v)
                    q = cxz + UU.ravel()[:, None] * t + VV.ravel()[:, None] * nrm * sd
                    ii = ((q[:, 0] - x0) / G).astype(int)
                    jj = ((q[:, 1] - z0) / G).astype(int)
                    if ii.min() < 0 or jj.min() < 0 or ii.max() >= nx or jj.max() >= nz:
                        continue
                    if not okf[jj * nx + ii].all():
                        continue
                    # clear of the rest of the lap too (hairpins, parallel straights)
                    if tt.query(q)[0].min() - hw < near + 4.0:
                        continue
                    best_at.append((off - ln / 10.0, i * ds, cxz, t, nrm * sd, ln, wd))
                    break
                else:
                    continue
                break
    best_at.sort(key=lambda e: e[0])
    for sc, si, cxz, t, nr, ln, wd in best_at:
        if len(parks) >= want:
            break
        if any(min(abs(si - o), L - abs(si - o)) < 550.0 for o in taken):
            continue
        a, b = t * ln / 2, nr * wd / 2
        ring = np.array([cxz - a - b, cxz + a - b, cxz + a + b, cxz - a + b])
        poly = shapely.Polygon(ring)
        parks.append(poly)
        taken.append(si)
    pmask = np.zeros((nz, nx), bool)
    if parks:
        pmask = features.rasterize([(shapely.buffer(p, 10.0, join_style=2), 1) for p in parks], out_shape=(nz, nx),
                                   transform=tr, fill=0, all_touched=True, dtype="uint8").astype(bool)

    # ---- woods: ragged edges and a few glades; nearly everything near the track, a little less further out
    nse = 0.65 * _noise((nz, nx), 60.0 / G, rng) + 0.35 * _noise((nz, nx), 18.0 / G, rng)
    f = np.clip((edge - near) / max(1.0, far - near), 0, 1)
    cover = cfg["cover_near"] + (cfg["cover_far"] - cfg["cover_near"]) * f
    w = ok & ~pmask
    rank = np.zeros_like(nse)
    rank[ok] = np.argsort(np.argsort(nse[ok])) / max(1, ok.sum() - 1)
    w &= rank < cover
    w = ndimage.binary_opening(w, iterations=1)
    w = ndimage.binary_closing(w, iterations=2) & ok & ~pmask
    lab, n = ndimage.label(w)
    if n:
        sz = ndimage.sum(w, lab, np.arange(1, n + 1)) * G * G
        w &= np.isin(lab, 1 + np.where(sz >= 800.0)[0])
    woods = []
    for geom, val in features.shapes(w.astype(np.uint8), mask=w, transform=tr):
        p = shapely.geometry.shape(geom).buffer(0)
        p = shapely.simplify(p, 2.0)
        for q in shapely.get_parts(p):
            if q.geom_type != "Polygon":
                continue
            for r in _no_holes(q):
                if r.area >= 400.0:
                    woods.append(r)
    # ---- the woods' front: rows of grown trees (TREE points) along the woods next to the track, from 1 m inside their
    # edge to `belt` deeper, on a jittered grid. The game takes mapped trees first (nearest the track first) within the
    # same tree budget, so the woods the driver sees are a full wall of trees, not the natural woods' clumps and gaps
    # (young trees there hide behind the fence); the woods behind are the edge bands and the ground's canopy colour.
    inner = ndimage.binary_erosion(w, iterations=1)
    belt = inner & (edge >= near + 1.0) & (edge <= near + 1.0 + cfg["belt"])
    st = cfg["belt_step"]
    bx = np.arange(x0 + st / 2, x1, st)
    bz = np.arange(z0 + st / 2, z1, st)
    BX, BZ = np.meshgrid(bx, bz)
    q = np.c_[BX.ravel(), BZ.ravel()] + rng.uniform(-0.35, 0.35, (BX.size, 2)) * st
    ii = np.clip(((q[:, 0] - x0) / G).astype(int), 0, nx - 1)
    jj = np.clip(((q[:, 1] - z0) / G).astype(int), 0, nz - 1)
    q = q[belt[jj, ii]]
    h0, h1 = cfg["tree_h"]
    hq = rng.uniform(h0, h1, len(q))
    hq[np.abs(hq - 10.0) < 0.1] += 0.3   # (10 m and 8 m are the map's "no height" defaults: the game resizes those)
    belt_trees = [(float(x), float(z), float(h)) for (x, z), h in zip(q, hq)]
    out_w, out_p, aw, ap = [], [], 0.0, 0.0
    for q in woods:
        r = ring_ccw(shapely.Polygon(q.exterior), 1.0)
        if r is not None:
            out_w.append((1, r)); aw += q.area
    for q in parks:
        r = ring_ccw(q, 0.5)
        if r is not None:
            out_p.append((7, r)); ap += q.area
    import os
    if os.environ.get("FILL_DEBUG"):
        np.savez_compressed(os.path.join(os.environ["FILL_DEBUG"], c.cfg["id"] + ".npz"), kind=kind, bdist=bdist, road=road, edge=edge,
                            paddock=paddock, ok=ok, w=w, pmask=pmask, x0=x0, z0=z0, P=P)
    log("  fill (own layout): open land %.0f ha within %.0f-%.0f m of the edge -> woods %d areas %.0f ha (front rows %d trees), car parks %d (%.1f ha)" % (
        n_open * G * G / 1e4, near, far, len(out_w), aw / 1e4, len(belt_trees), len(out_p), ap / 1e4))
    # the game draws areas in order, later over earlier: the fill after all land use (it only covers land that ends up
    # open), water last
    res = []
    for grp in (0, 1):
        res += [(k, r) for a, k, r in sorted(groups[grp], key=lambda e: -e[0])]
    res += out_w + out_p
    res += [(k, r) for a, k, r in sorted(groups[2], key=lambda e: -e[0])]
    return res, belt_trees
