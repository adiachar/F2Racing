"""Site cost rasters: distance to hard obstacles (buildings that are not track furniture, water, big roads, rail), world bounds."""
import sys, math, pickle, os
import numpy as np
from PIL import Image, ImageDraw
from scipy.ndimage import distance_transform_edt
sys.path.insert(0, '/home/claude/tl')
import world
CELL = 5.0

def build(cid):
    cp = '/home/claude/tl/compose/cache_site_%s.pkl' % cid
    if os.path.exists(cp): return pickle.load(open(cp, 'rb'))
    w = world.load(cid); t = w.terr
    x0, z0 = t['x0'], t['z0']; x1 = x0 + (t['nx'] - 1) * t['cell']; z1 = z0 + (t['nz'] - 1) * t['cell']
    nx = int((x1 - x0) / CELL) + 1; nz = int((z1 - z0) / CELL) + 1
    def img(): return Image.new('L', (nx, nz), 0)
    def tr(p): return [((q[0] - x0) / CELL, (q[1] - z0) / CELL) for q in p]
    O = w.old
    from scipy.spatial import cKDTree
    T = cKDTree(O[:, :2])
    bh = img(); bd = ImageDraw.Draw(bh)
    nrem = 0
    for b in w.bldg:
        p = b[2]
        if len(p) < 3: continue
        d, _ = T.query(p.mean(0))
        if d < 40: nrem += 1; continue      # track furniture (pits, stands) goes with the old track
        bd.polygon(tr(p), fill=255)
    wa = img(); wd = ImageDraw.Draw(wa); wm = img(); wmd = ImageDraw.Draw(wm)
    for k, p in w.areas:
        if k != 5 or len(p) < 3: continue
        ext = p.max(0) - p.min(0)
        # area by shoelace
        A = 0.5 * abs(np.dot(p[:, 0], np.roll(p[:, 1], 1)) - np.dot(p[:, 1], np.roll(p[:, 0], 1)))
        if A < 2500 or min(ext) < 25: wmd.polygon(tr(p), fill=255)   # stream or small pond: can be bridged or filled
        else: wd.polygon(tr(p), fill=255)
    rd = img(); rdd = ImageDraw.Draw(rd)
    for k, wdth, p in w.lines:
        if k in (0, 1, 5) and len(p) >= 2:
            dd = np.min(T.query(p)[0])
            rdd.line(tr(p), fill=255, width=max(1, int(wdth / CELL)))
    arr = lambda im: np.array(im, bool)
    S = dict(x0=x0, z0=z0, nx=nx, nz=nz, cell=CELL,
             d_bld=distance_transform_edt(~arr(bh)) * CELL,
             d_wat=distance_transform_edt(~arr(wa)) * CELL,
             d_wmin=distance_transform_edt(~arr(wm)) * CELL,
             d_road=distance_transform_edt(~arr(rd)) * CELL,
             h=None, old=O[:, :2].copy(), nrem=nrem)
    # terrain on the same grid
    xs = x0 + np.arange(nx) * CELL; zs = z0 + np.arange(nz) * CELL
    hx = (xs - t['x0']) / t['cell']; hz = (zs - t['z0']) / t['cell']
    from scipy.ndimage import map_coordinates
    gz, gx = np.meshgrid(hz, hx, indexing='ij')
    S['h'] = map_coordinates(t['h'], [gz, gx], order=1, mode='nearest').astype(np.float32)
    for kk in ('d_bld', 'd_wat', 'd_wmin', 'd_road'): S[kk] = S[kk].astype(np.float32)
    pickle.dump(S, open(cp, 'wb'))
    return S

def ensure_hull(S):
    """distance (m) outside the old track's convex hull, so new laps stay on the old site."""
    if 'd_hull' in S: return
    from scipy.spatial import ConvexHull
    O = S['old']; h = ConvexHull(O); poly = O[h.vertices]
    im = Image.new('L', (S['nx'], S['nz']), 0)
    ImageDraw.Draw(im).polygon([((q[0] - S['x0']) / S['cell'], (q[1] - S['z0']) / S['cell']) for q in poly], fill=255)
    S['d_hull'] = (distance_transform_edt(~np.array(im, bool)) * S['cell']).astype(np.float32)
    S['hull_area'] = float(h.volume)

def sample(S, key, x, z):
    i = np.clip(((z - S['z0']) / S['cell']).astype(int), 0, S['nz'] - 1)
    j = np.clip(((x - S['x0']) / S['cell']).astype(int), 0, S['nx'] - 1)
    return S[key][i, j]

def inside(S, x, z, margin=250.0):
    return (x > S['x0'] + margin) & (x < S['x0'] + (S['nx'] - 1) * S['cell'] - margin) & (z > S['z0'] + margin) & (z < S['z0'] + (S['nz'] - 1) * S['cell'] - margin)

if __name__ == '__main__':
    for cid in sys.argv[1:]:
        S = build(cid); print(cid, S['nx'], S['nz'], 'removable track buildings', S['nrem'])
