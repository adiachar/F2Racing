# climb_mesh.py — the climb-in (climb.py) on the real People2 "Driver" mesh (helmet on, LOD 0 / 1), off-line:
#   * clearance: every frame, every skinned vertex against the car's surface round the cockpit (car.bytes, driver
#     frame = metres in the car root's space). The surface is sampled ~6 mm apart with its outward normals; a vertex
#     behind the nearest sample's surface (by more than a tolerance, within 5 cm of it) is "in the car". Reported per
#     body part (gloves first: the hands must never go through the car), per frame.
#   * preview: the mesh in the suit's colours over the car (drawn once per view), GIF / stills.
#   python3 Tools/Anim/climb_mesh.py check [R|L]            (the worst penetration per part and when)
#   python3 Tools/Anim/climb_mesh.py preview out.gif [every] [R|L]
import os, sys
import numpy as np
from PIL import Image, ImageDraw
from scipy.spatial import cKDTree
import retarget_bvh as R, posekit as K, climb as C, wave_preview as WP, cockpit_arms as CA

HERE = os.path.dirname(os.path.abspath(__file__))
CAR = os.path.join(HERE, '..', '..', 'Assets', 'Resources', 'Car', 'car.bytes')
# the parts: the glove by its region (People.RGlove), the rest by the bone that carries each vertex most
PARTS = ('glove', 'arm', 'helmet/head', 'torso', 'thigh', 'shin/boot')
BONE_PART = {0: 'torso', 1: 'torso', 2: 'torso', 3: 'torso', 4: 'helmet/head', 5: 'helmet/head', 6: 'torso', 10: 'torso',
             7: 'arm', 8: 'arm', 9: 'arm', 11: 'arm', 12: 'arm', 13: 'arm', 14: 'thigh', 18: 'thigh',
             15: 'shin/boot', 16: 'shin/boot', 17: 'shin/boot', 19: 'shin/boot', 20: 'shin/boot', 21: 'shin/boot'}
# the inside of the tub (seat, floor, footwell, inner walls, under the dash): his place; only the gloves are checked
# against it (the rest of him sits in the seat's padding there, out of sight)
def tub_inside(p):
    return (np.abs(p[:, 0]) < 0.29) & (p[:, 1] < 0.715) & (p[:, 2] > -0.05) & (p[:, 2] < 1.45)
REG_COL = {0: (0.72, 0.06, 0.08), 1: (0.9, 0.9, 0.9), 2: (0.9, 0.9, 0.9), 3: (0.72, 0.06, 0.08), 4: (0.72, 0.06, 0.08),
           5: (0.55, 0.05, 0.07), 6: (0.72, 0.06, 0.08), 7: (0.9, 0.9, 0.9), 8: (0.72, 0.06, 0.08), 9: (0.1, 0.1, 0.11),
           10: (0.1, 0.1, 0.11), 11: (0.9, 0.9, 0.9), 14: (0.80, 0.06, 0.09), 15: (0.93, 0.93, 0.92), 16: (0.08, 0.08, 0.1),
           20: (0.72, 0.06, 0.08)}


class Body:
    def __init__(self, lod=0):
        pk = CA.read_pack(); m = pk['lods'][lod]
        self.P, self.I, self.reg, self.BI, self.BW = m['P'], m['I'], m['reg'], m['BI'], m['BW'] / 255.0
        self.bind = pk['bind']
        self.fcol = np.array([REG_COL.get(int(r), (0.72, 0.06, 0.08)) for r in self.reg[self.I[:, 0]]])

    def skin(self, W):
        M = np.einsum('jab,jbc->jac', W, self.bind)
        Ph = np.c_[self.P, np.ones(len(self.P))]
        out = np.zeros((len(self.P), 3))
        for k in range(4):
            out += self.BW[:, k:k + 1] * np.einsum('vab,vb->va', M[self.BI[:, k]], Ph)[:, :3]
        return out / np.maximum(self.BW.sum(1, keepdims=True), 1e-6)


def car_samples(step=0.006):
    """the car's surface round the cockpit: points ~step apart, their outward normals, the part each is on"""
    pts, nrm, part = [], [], []
    for nm, mid, P, F in WP.load(CAR):
        if 'tyre' in nm or 'hub' in nm: continue
        T = P.astype(float)[F] * WP.K; c = T.mean(1)
        keep = (np.abs(c[:, 0]) < 1.1) & (c[:, 1] > 0.0) & (c[:, 1] < 1.4) & (c[:, 2] > -1.0) & (c[:, 2] < 1.9)
        T = T[keep]
        if not len(T): continue
        n = np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]); ln = np.linalg.norm(n, axis=1); ok = ln > 1e-12
        T = T[ok]; n = n[ok] / ln[ok, None]
        e = np.maximum.reduce([np.linalg.norm(T[:, 1] - T[:, 0], axis=1), np.linalg.norm(T[:, 2] - T[:, 0], axis=1), np.linalg.norm(T[:, 2] - T[:, 1], axis=1)])
        div = np.maximum(1, np.ceil(e / step)).astype(int)
        for d in np.unique(div):
            m = div == d; a, b = np.meshgrid(np.arange(d + 1) / d, np.arange(d + 1) / d); a = a.ravel(); b = b.ravel(); k = a + b <= 1 + 1e-9
            a = a[k]; b = b[k]; Tm = T[m]
            p = (Tm[:, 0, None, :] * (1 - a - b)[None, :, None] + Tm[:, 1, None, :] * a[None, :, None] + Tm[:, 2, None, :] * b[None, :, None]).reshape(-1, 3)
            pts.append(p); nrm.append(np.repeat(n[m], len(a), axis=0)); part += [nm] * len(p)
    return np.concatenate(pts), np.concatenate(nrm), np.array(part)


class Car:
    def __init__(self):
        cache = '/tmp/climb_car_samples.npz'
        if os.path.exists(cache): d = np.load(cache); self.p, self.n, self.part = d['p'], d['n'], d['part']
        else: self.p, self.n, self.part = car_samples(); np.savez(cache, p=self.p, n=self.n, part=self.part)
        self.full = (self.p, self.n, self.part, cKDTree(self.p))
        keep = ~tub_inside(self.p) | (self.part == 'steer_-16.34') | (self.part == 'halo_hoop')
        self.outer = (self.p[keep], self.n[keep], self.part[keep], cKDTree(self.p[keep]))
        self.use(True)

    def use(self, full):
        self.p, self.n, self.part, self.tree = self.full if full else self.outer

    def depth(self, V, reach=0.05, k=4):
        """how far each point is behind the car's surface (m, > 0 = in the car; 0 when outside or not near it), and the
        car part it is in. The k nearest samples vote (a point beside a thin edge sees both of its sides)"""
        d, i = self.tree.query(V, k=k, distance_upper_bound=reach)
        out = np.zeros(len(V)); where = np.full(len(V), '', dtype=object)
        ok = np.isfinite(d[:, 0])
        if not ok.any(): return out, where
        ii = i[ok]; dd = d[ok]
        valid = np.isfinite(dd)
        ii2 = np.where(valid, ii, ii[:, :1])
        s = np.einsum('vkc,vkc->vk', V[ok][:, None, :] - self.p[ii2], self.n[ii2])   # signed: + in front of the surface
        s = np.where(valid, s, np.inf)
        behind = (s < 0).sum(1) > valid.sum(1) / 2                                       # most of the nearest say behind
        dep = np.where(behind, -np.max(np.where(valid & (s < 0), s, -np.inf), axis=1), 0.0)
        out[ok] = np.maximum(dep, 0.0); where[ok] = self.part[ii[:, 0]]
        return out, where


def clip_side(side='R'):
    G = R.GameSkel(); Pz = K.Poser(G); c = C.clip(Pz, side=side)
    return G, c


def check(side='R', every=1, tol=0.004, verbose=True):
    G, c = clip_side(side); B = Body(0); car = Car()
    worst = {k: (0.0, 0.0, '') for k in PARTS}; per_frame = []
    main = B.BI[np.arange(len(B.BI)), B.BW.argmax(1)]
    vp = np.array(['glove' if r == 5 else BONE_PART[int(b)] for r, b in zip(B.reg, main)])
    gl = vp == 'glove'
    for f in range(0, len(c['q']), every):
        W = G.world(c['q'][f], c['p'][f]); V = B.skin(W)
        car.use(True); dep, where = car.depth(V)
        car.use(False); d2, w2 = car.depth(V)
        dep = np.where(gl, dep, d2); where = np.where(gl, where, w2)
        row = {}
        for k in PARTS:
            m = (vp == k) & (dep > tol)
            if m.any():
                j = np.argmax(np.where(m, dep, 0)); row[k] = (dep[j], where[j], int(m.sum()))
                if dep[j] > worst[k][0]: worst[k] = (dep[j], f / c['fps'], where[j])
        per_frame.append((f / c['fps'], row))
    if verbose:
        for t, row in per_frame:
            if row: print('  %.2f s ' % t + '  '.join('%s %.3f (%s, %d v)' % (k, d, w, n) for k, (d, w, n) in row.items()))
        print('worst:')
        for k, (d, t, w) in worst.items(): print('  %-15s %.3f m at %.2f s (%s)' % (k, d, t, w))
    return worst, per_frame


# ---------------------------------------------------------------- preview
VIEWS = [('front 3/4', (2.7, 1.55, 2.3), (0.35, 0.75, 0.40), 40), ('side', (3.4, 1.25, 0.35), (0.3, 0.7, 0.45), 40),
         ('rear 3/4', (2.4, 2.0, -1.6), (0.35, 0.75, 0.45), 42)]


CAR_GREY = {0: (0.62, 0.64, 0.67), 1: (0.9, 0.9, 0.9), 2: (0.16, 0.16, 0.18), 3: (0.5, 0.5, 0.55), 4: (0.07, 0.07, 0.07), 5: (0.38, 0.38, 0.42), 6: (1, 0.3, 0.2)}


def preview(out, every=2, side='R', W=420, H=315, views=None, frames=None):
    G, c = clip_side(side); B = Body(1)
    WP.CAR_COL.update(CAR_GREY)   # (a grey car: the red suit reads against it)
    views = views or VIEWS
    sg = 1 if side == 'R' else -1
    bufs = []
    for name, eye, at, fov in views:
        eye = np.array(eye) * [sg, 1, 1]; at = np.array(at) * [sg, 1, 1]
        cam = WP.Cam(eye, at, fov, W, H)
        cache = '/tmp/climbm_car_%s_%s_%d_%s.npz' % (name.replace(' ', '_').replace('/', ''), side, W, '_'.join('%.2f' % v for v in list(eye) + list(at) + [fov]))
        if os.path.exists(cache): d = np.load(cache); img, zb = d['img'], d['zb']
        else: img, zb = WP.car_buffers(cam, region=2.4); np.savez(cache, img=img, zb=zb)
        bufs.append((name, cam, img, zb))
    ims = []
    idx = frames if frames is not None else list(range(0, len(c['q']), every)) + [len(c['q']) - 1]
    for f in idx:
        Wm = G.world(c['q'][f], c['p'][f]); V = B.skin(Wm)
        tiles = []
        for name, cam, img0, zb0 in bufs:
            img = img0.copy(); zb = zb0.copy()
            WP.raster(cam, img, zb, V, B.I, B.fcol)
            im = Image.fromarray((np.clip(img, 0, 1) * 255).astype(np.uint8))
            ImageDraw.Draw(im).text((8, 6), '%s  %.2f s' % (name, f / c['fps']), fill=(20, 20, 20)); tiles.append(im)
        fr = Image.new('RGB', (W * len(tiles), H))
        for i, t in enumerate(tiles): fr.paste(t, (i * W, 0))
        ims.append(fr); print('.', end='', flush=True)
    if out.endswith('.gif'):
        ims += [ims[-1]] * 12
        ims[0].save(out, save_all=True, append_images=ims[1:], duration=int(1000 * every / c['fps']), loop=0, optimize=True)
    else:
        cols = 1; sheet = Image.new('RGB', (ims[0].width, ims[0].height * len(ims)))
        for i, im in enumerate(ims): sheet.paste(im, (0, i * ims[0].height))
        sheet.save(out)
    print('\nwrote', out, len(ims), 'frames')


if __name__ == '__main__':
    a = sys.argv[1:]
    if a[0] == 'check': check(a[1] if len(a) > 1 else 'R')
    elif a[0] == 'preview': preview(a[1], int(a[2]) if len(a) > 2 else 2, a[3] if len(a) > 3 else 'R')
    elif a[0] == 'stills':  # stills out.png t1,t2,... [R|L]
        fps = C.FPS; preview(a[1], side=a[3] if len(a) > 3 else 'R', frames=[int(round(float(t) * fps)) for t in a[2].split(',')])
