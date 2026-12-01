# posmap.py — a mesh's position map through its UV layout: per texel the surface point, normal and tangent frame
# (suit_paint.py, gear_paint.py: designs defined in 3D on the driver's suit / boots / gloves, baked into their textures).
import numpy as np


def read_obj(src):
    Vs = []; VT = []; tri = []; tt = []
    for l in open(src):
        t = l.split()
        if not t: continue
        if t[0] == 'v': Vs.append([float(x) for x in t[1:4]])
        elif t[0] == 'vt': VT.append([float(x) for x in t[1:3]])
        elif t[0] == 'f':
            a = [x.split('/') for x in t[1:]]; f = [int(x[0]) - 1 for x in a]; g = [int(x[1]) - 1 for x in a]
            for k in range(1, len(f) - 1): tri.append([f[0], f[k], f[k + 1]]); tt.append([g[0], g[k], g[k + 1]])
    return np.array(Vs), np.array(VT), np.array(tri), np.array(tt)


def posmap(src, R, grow=0.03):
    """returns POS, NRM (R,R,3) float32 and the coverage mask M (R,R) for an OBJ with uvs (v up)"""
    Vs, VT, tri, tt = read_obj(src)
    fn = np.cross(Vs[tri[:, 1]] - Vs[tri[:, 0]], Vs[tri[:, 2]] - Vs[tri[:, 0]])
    vn = np.zeros_like(Vs)
    for k in range(3): np.add.at(vn, tri[:, k], fn)
    vn /= np.linalg.norm(vn, axis=1, keepdims=True) + 1e-12
    POS = np.zeros((R, R, 3), np.float32); NRM = np.zeros((R, R, 3), np.float32); M = np.zeros((R, R), bool)
    uvp = VT * [R, R]; uvp[:, 1] = R - uvp[:, 1]
    for t, u in zip(tri, tt):
        p = uvp[u]
        x0, y0 = np.floor(p.min(0)).astype(int); x1, y1 = np.ceil(p.max(0)).astype(int) + 1
        x0 = max(x0 - 1, 0); y0 = max(y0 - 1, 0); x1 = min(x1 + 1, R); y1 = min(y1 + 1, R)
        if x1 <= x0 or y1 <= y0: continue
        xs, ys = np.meshgrid(np.arange(x0, x1) + 0.5, np.arange(y0, y1) + 0.5)
        d = (p[1, 1] - p[2, 1]) * (p[0, 0] - p[2, 0]) + (p[2, 0] - p[1, 0]) * (p[0, 1] - p[2, 1])
        if abs(d) < 1e-12: continue
        a = ((p[1, 1] - p[2, 1]) * (xs - p[2, 0]) + (p[2, 0] - p[1, 0]) * (ys - p[2, 1])) / d
        b = ((p[2, 1] - p[0, 1]) * (xs - p[2, 0]) + (p[0, 0] - p[2, 0]) * (ys - p[2, 1])) / d
        c = 1 - a - b; m = (a >= -grow) & (b >= -grow) & (c >= -grow)
        if not m.any(): continue
        yy, xx = np.nonzero(m); yy = yy + y0; xx = xx + x0
        w = np.stack([a[m], b[m], c[m]], 1)
        POS[yy, xx] = w @ Vs[t]; NRM[yy, xx] = w @ vn[t]; M[yy, xx] = True
    NRM /= np.linalg.norm(NRM, axis=2, keepdims=True) + 1e-9
    return POS, NRM, M


def bleed(img, cov, n=8):
    """grow the covered texels into the gutters (mips, bilinear)"""
    import cv2
    img = img.copy(); cov = cov.copy(); k = np.ones((3, 3), np.float32)
    for _ in range(n):
        s = cv2.filter2D(img * cov[..., None], -1, k, borderType=cv2.BORDER_CONSTANT)
        c = cv2.filter2D(cov.astype(np.float32), -1, k, borderType=cv2.BORDER_CONSTANT)
        new = (~cov) & (c > 0); img[new] = s[new] / c[new][:, None]; cov |= new
    return img
