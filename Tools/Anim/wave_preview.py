# wave_preview.py — the in-car win wave (PostRace cool-down lap) checked against the real car body, off-line.
# The car (Assets/Resources/Car/car.bytes) is drawn once from the game's camera into a colour + depth buffer; the
# driver's right arm (DriverModel's bone lengths and sleeve / glove radii), the helmet and the open glove are drawn
# over it per frame, and every frame's clearance (arm, glove to the car's surface and the helmet) is measured.
#   python3 Tools/Anim/wave_preview.py out_dir            -> out_dir/wave.gif, out_dir/clearance.txt, stills
# Driver frame = metres in the car root's space (x right, y up, z forward), as DriverModel / DriverGeo.
import os, sys
import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, '..'))
from render_car_model import load  # noqa: E402

K = 3.40 / 3.135
S = np.array([0.18, 0.605, 0.245])          # right shoulder (DriverGeo.ShoulderL mirrored)
LU, LF = 0.29, 0.265                         # upper arm, forearm
HELM_C = np.array([0.0, 0.835, 0.262]); HELM = (0.122, 0.142, 0.13, 0.142, 0.168)  # x, up, down, front, back
PIVOT = np.array([0.0, 0.6039, 0.7995]) * K; PITCH = -16.34
WRIST_L = np.array([-0.163, -0.021, -0.123])
POLE = np.array([0.55, -0.83, -0.1])
RU, RF, RH = 0.054, 0.044, 0.042             # sleeve, forearm, glove cuff radii


def nz(v): return v / (np.linalg.norm(v) + 1e-12)


def rotx(a):
    a = np.radians(a); c, s = np.cos(a), np.sin(a)
    return np.array([[1, 0, 0], [0, c, -s], [0, s, c]])


def look_rot(f, u):
    """Unity Quaternion.LookRotation as a matrix (columns x, y, z)"""
    z = nz(f); x = nz(np.cross(u, z)); y = np.cross(z, x)
    return np.stack([x, y, z], 1)


def wheel_arm():
    """the right arm on the wheel at rest (DriverGeo.Arm): shoulder, elbow, wrist"""
    w = PIVOT + rotx(PITCH) @ (WRIST_L * [-1, 1, 1])
    d = w - S; dist = min(np.linalg.norm(d), (LU + LF) * 0.999); ax = nz(d); w = S + ax * dist
    x = (LU * LU - LF * LF + dist * dist) / (2 * dist); h = np.sqrt(max(0.0, LU * LU - x * x))
    pole = POLE * [-1, 1, 1] * [-1, 1, 1]; pole = np.array([0.55, -0.83, -0.1])  # (mirrored for the right side)
    b = pole - ax * (pole @ ax); b = nz(b)
    e = S + ax * x + b * h
    return e, w


# ---------------------------------------------------------------- the wave (mirrors DriverWave.cs)
# up through the cockpit opening in front of the helmet (the rim's inner edge is at |x| 0.15 m, the halo hoop at
# |x| 0.27 m only 8 cm above the rim: no arm fits under it), the forearm up past the hoop, the hand above it
E_UP = np.array([0.095, 0.79, 0.465])        # elbow raised (in front of the helmet, inside the rim)
F_UP = nz(np.array([0.36, 1.0, -0.02]))      # forearm, mid swing (leaning out ~20 deg)
E_MID = np.array([0.12, 0.52, 0.44])         # elbow on the way (low and inward: under the rim's edge)
W_MID = np.array([0.02, 0.66, 0.45])         # wrist on the way (through the opening, not the rim)
SWING, HZ, FLAP = 20.0, 1.7, 14.0            # forearm swing +- deg, waves per second, hand lag +- deg


def smooth(x): x = np.clip(x, 0, 1); return x * x * (3 - 2 * x)


def bez(a, b, c, u): return (1 - u) ** 2 * a + 2 * (1 - u) * u * b + u * u * c


def wave_pose(w, t):
    """w: 0 = hands on the wheel .. 1 = waving; t: s. Returns elbow, wrist, hand rotation (3x3: x right-ish, y back of
    the hand, z fingers)"""
    e0, h0 = wheel_arm()
    ph = np.sin(2 * np.pi * HZ * t); ph2 = np.sin(2 * np.pi * HZ * t - 0.9)
    a = np.radians(SWING * ph) * smooth((w - 0.7) / 0.3)
    fwd = np.array([0, 0, 1.0])
    # forearm swing about the forward axis (the frontal plane: palm to the front)
    ca, sa = np.cos(a), np.sin(a)
    Rz = np.array([[ca, -sa, 0], [sa, ca, 0], [0, 0, 1]])
    d2 = Rz @ F_UP
    eu = E_UP + np.array([0.012 * ph, 0, 0]) * smooth((w - 0.7) / 0.3)
    hu = eu + d2 * LF
    u = smooth(w)
    et = bez(e0, E_MID, eu, u); ht = bez(h0, W_MID, hu, u)
    e = S + nz(et - S) * LU
    h = e + nz(ht - e) * LF
    fd = nz(h - e)
    fd = nz(fd + np.array([0, 1.0, 0]) * (1 - smooth((w - 0.55) / 0.4)))   # (on the way up the hand points up: clear of the halo)
    # hand: fingers on along the forearm (a little lag / flap about the palm normal), palm to the front
    fl = np.radians(FLAP * ph2) * smooth((w - 0.7) / 0.3)
    up_back = -fwd
    R = look_rot(fd, up_back)
    c, s = np.cos(fl), np.sin(fl)
    Ry = np.array([[c, 0, s], [0, 1, 0], [-s, 0, c]])   # about the hand's y (palm normal)
    Rw = R @ Ry
    # on the wheel (w=0) the fist's own rotation is kept by DriverModel; the open glove shows from w > 0.35
    return e, h, Rw


# ---------------------------------------------------------------- the open glove (mirrors DriverWave.Glove)
def tube(path, rx, ry, hint, cols=8, cap=True):
    V = []; F = []; n = len(path)
    for i in range(n):
        t = nz(path[min(i + 1, n - 1)] - path[max(i - 1, 0)]); x = nz(np.cross(hint, t)); y = np.cross(t, x)
        for c in range(cols):
            a = 2 * np.pi * c / cols
            V.append(path[i] + x * rx[i] * np.cos(a) + y * ry[i] * np.sin(a))
    for i in range(n - 1):
        for c in range(cols):
            a = i * cols + c; b = i * cols + (c + 1) % cols
            F += [[a, b + cols, b], [a, a + cols, b + cols]]
    if cap:
        for end, i in ((0, 0), (1, n - 1)):
            ci = len(V); V.append(path[i])
            for c in range(cols):
                a = i * cols + c; b = i * cols + (c + 1) % cols
                F.append([ci, a, b] if end else [ci, b, a])
    return np.array(V), np.array(F)


def glove_mesh():
    """right hand, open, in its own frame: z fingers, y back of the hand, x away from the thumb; wrist at 0"""
    parts = []
    # cuff (gauntlet) and palm
    parts.append(tube([np.array([0, 0, -0.045]), np.array([0, 0, -0.01]), np.array([0, 0, 0.005])], [0.043, 0.04, 0.034], [0.04, 0.036, 0.028], np.array([0, 1.0, 0])))
    parts.append(tube([np.array([0, 0, 0.0]), np.array([0, 0, 0.03]), np.array([0, 0, 0.07]), np.array([0, 0, 0.095])], [0.036, 0.043, 0.045, 0.043], [0.016, 0.017, 0.015, 0.012], np.array([0, 1.0, 0])))
    # fingers: little .. index (+x .. -x), a little fanned and curled towards the palm
    for k, (x0, L) in enumerate(((0.031, 0.06), (0.012, 0.075), (-0.008, 0.08), (-0.027, 0.074))):
        fan = np.radians((x0) * 160)
        d = nz(np.array([np.sin(fan), 0, np.cos(fan)]))
        p0 = np.array([x0, 0.0, 0.092]); p1 = p0 + d * L * 0.5 + np.array([0, -0.006, 0]); p2 = p0 + d * L + np.array([0, -0.02, 0])
        r = [0.0105, 0.0095, 0.0085]
        parts.append(tube([p0, p1, p2], r, r, np.array([0, 1.0, 0]), cols=6))
    # thumb: from the heel of the palm on the -x side, out and up, in front of the palm a little
    t0 = np.array([-0.03, -0.006, 0.02]); t1 = np.array([-0.058, -0.012, 0.05]); t2 = np.array([-0.07, -0.016, 0.083])
    parts.append(tube([t0, t1, t2], [0.013, 0.012, 0.0105], [0.013, 0.012, 0.0105], np.array([0, 1.0, 0]), cols=6))
    V = []; F = []; o = 0
    for v, f in parts: V.append(v); F.append(f + o); o += len(v)
    return np.concatenate(V), np.concatenate(F)


def ellipsoid(c, ax_pos, ax_neg, lat=14, lon=20):
    V = []; F = []
    for i in range(lat + 1):
        th = np.pi * i / lat
        for j in range(lon):
            ph = 2 * np.pi * j / lon
            d = np.array([np.sin(th) * np.cos(ph), np.cos(th), np.sin(th) * np.sin(ph)])
            r = np.where(d >= 0, ax_pos, ax_neg)
            V.append(c + d * r)
    for i in range(lat):
        for j in range(lon):
            a = i * lon + j; b = i * lon + (j + 1) % lon
            F += [[a, b, b + lon], [a, b + lon, a + lon]]
    return np.array(V), np.array(F)


# ---------------------------------------------------------------- rendering
class Cam:
    def __init__(self, pos, look, fov, W=480, H=360):
        self.p = np.asarray(pos, float); f = nz(np.asarray(look, float) - self.p)
        r = nz(np.cross([0, 1, 0], f)); u = np.cross(f, r)
        self.R = np.stack([r, u, f]); self.k = (H / 2) / np.tan(np.radians(fov) / 2); self.W = W; self.H = H

    def proj(self, P):
        q = (P - self.p) @ self.R.T
        z = np.maximum(q[:, 2], 1e-4)
        return np.stack([self.W / 2 + q[:, 0] / z * self.k, self.H / 2 - q[:, 1] / z * self.k, q[:, 2]], 1)


def raster(cam, img, zb, P, F, col, light=nz(np.array([0.3, 0.8, 0.45])), two_sided=True):
    Q = cam.proj(P); T = P[F]
    fn = nz(np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]).T).T if len(F) else np.zeros((0, 3))
    fn = fn / (np.linalg.norm(fn, axis=1, keepdims=True) + 1e-12)
    col = np.broadcast_to(np.asarray(col, float), (len(F), 3)) if np.ndim(col) == 1 else col
    for k in range(len(F)):
        i0, i1, i2 = F[k]
        if min(Q[i0, 2], Q[i1, 2], Q[i2, 2]) < 0.02: continue
        x0, y0, x1, y1, x2, y2 = Q[i0, 0], Q[i0, 1], Q[i1, 0], Q[i1, 1], Q[i2, 0], Q[i2, 1]
        mnx = int(max(0, np.floor(min(x0, x1, x2)))); mxx = int(min(cam.W - 1, np.ceil(max(x0, x1, x2))))
        mny = int(max(0, np.floor(min(y0, y1, y2)))); mxy = int(min(cam.H - 1, np.ceil(max(y0, y1, y2))))
        if mnx > mxx or mny > mxy: continue
        den = (y1 - y2) * (x0 - x2) + (x2 - x1) * (y0 - y2)
        if abs(den) < 1e-9: continue
        xs = np.arange(mnx, mxx + 1) + 0.5; ys = np.arange(mny, mxy + 1) + 0.5; X, Y = np.meshgrid(xs, ys)
        a = ((y1 - y2) * (X - x2) + (x2 - x1) * (Y - y2)) / den; b = ((y2 - y0) * (X - x2) + (x0 - x2) * (Y - y2)) / den; c = 1 - a - b
        m = (a >= 0) & (b >= 0) & (c >= 0)
        if not m.any(): continue
        z = 1 / (a / Q[i0, 2] + b / Q[i1, 2] + c / Q[i2, 2])
        sub = zb[mny:mxy + 1, mnx:mxx + 1]; m &= z < sub
        if not m.any(): continue
        sh = 0.35 + 0.65 * abs(fn[k] @ light)
        sub[m] = z[m]; img[mny:mxy + 1, mnx:mxx + 1][m] = col[k] * sh


CAR_COL = {0: (0.75, 0.08, 0.1), 1: (0.92, 0.92, 0.92), 2: (0.14, 0.14, 0.16), 3: (0.6, 0.6, 0.66), 4: (0.07, 0.07, 0.07), 5: (0.38, 0.38, 0.42), 6: (1, 0.3, 0.2)}


def car_buffers(cam, region=1.6):
    img = np.zeros((cam.H, cam.W, 3)); img[:] = (0.55, 0.68, 0.85); img[cam.H // 2:] = (0.35, 0.36, 0.35)
    zb = np.full((cam.H, cam.W), 1e9)
    for nm, mid, P, F in load(os.path.join(HERE, '..', '..', 'Assets', 'Resources', 'Car', 'car.bytes')):
        P = P.astype(float) * K
        c = P[F].mean(1); keep = np.linalg.norm(c - [0, 0.8, 0.4], axis=1) < region
        if not keep.any(): continue
        raster(cam, img, zb, P, F[keep], np.array(CAR_COL.get(mid, (1, 0, 1))))
    return img, zb


def arm_meshes(e, h, Rw, open_hand=True):
    out = []
    up = np.array([0, 1.0, 0])
    v, f = tube([S, S + (e - S) * 0.5, e], [RU, RU * 0.95, RF], [RU, RU * 0.95, RF], np.array([0, 0, 1.0]) if abs(nz(e - S)[1]) > 0.9 else up, cols=10)
    out.append((v, f, (0.70, 0.07, 0.11)))
    v, f = tube([e, e + (h - e) * 0.66, h], [RF, 0.04, RH], [RF, 0.04, RH], np.array([0, 0, 1.0]), cols=10)
    out.append((v, f, (0.70, 0.07, 0.11)))
    if open_hand:
        gv, gf = glove_mesh(); out.append((gv @ Rw.T + h, gf, (0.16, 0.16, 0.18)))
    hv, hf = ellipsoid(HELM_C, np.array([0.122, 0.142, 0.142]), np.array([0.122, 0.13, 0.168]))
    out.append((hv, hf, (1.0, 0.82, 0.18)))
    return out


# ---------------------------------------------------------------- clearance
def seg_dist(P, a, b):
    ab = b - a; t = np.clip(((P - a) @ ab) / (ab @ ab + 1e-12), 0, 1)
    return np.linalg.norm(P - (a + t[:, None] * ab), axis=1)


def helmet_dist(p):
    d = p - HELM_C; s = np.array([0.122, 0.142 if d[1] > 0 else 0.13, 0.142 if d[2] > 0 else 0.168])
    k = np.linalg.norm(d / s); return (k - 1) * min(s)   # (approximate signed distance)


def clearance(carP, e, h, Rw):
    """smallest gap (m, < 0 = into it) of the upper arm, forearm and glove to the car body and to the helmet"""
    near = carP[np.linalg.norm(carP - (e + h) / 2, axis=1) < 0.6]
    du = seg_dist(near, S + nz(e - S) * 0.09, e).min() - RU   # (from 9 cm out of the shoulder: inside the tub at rest)
    df = seg_dist(near, e, h).min() - RF
    tip = h + Rw @ np.array([0, 0, 0.16])
    dh = seg_dist(near, h, tip).min() - 0.04
    hel = min(helmet_dist(e + (h - e) * k) - RF for k in np.linspace(0, 1, 6))
    helU = min(helmet_dist(S + (e - S) * k) - RU for k in np.linspace(0.3, 1, 5))
    return du, df, dh, min(hel, helU)


def car_points():
    """the car's surface round the cockpit as points ~1 cm apart (driver frame), for the clearance"""
    out = []
    for nm, mid, P, F in load(os.path.join(HERE, '..', '..', 'Assets', 'Resources', 'Car', 'car.bytes')):
        if 'wheel' in nm or 'steer' in nm: continue
        T = P.astype(float)[F] * K; c = T.mean(1)
        T = T[(np.abs(c[:, 0]) < 0.7) & (c[:, 1] > 0.45) & (c[:, 1] < 1.3) & (c[:, 2] > -0.4) & (c[:, 2] < 1.2)]
        e = np.maximum(np.linalg.norm(T[:, 1] - T[:, 0], axis=1), np.linalg.norm(T[:, 2] - T[:, 0], axis=1))
        for n in (1, 2, 4, 8, 16, 32, 64):
            m = (e > 0.005 * n) & (e <= 0.01 * n) if n > 1 else e <= 0.01
            if not m.any(): continue
            a, b = np.meshgrid(np.linspace(0, 1, n + 1), np.linspace(0, 1, n + 1)); a = a.ravel(); b = b.ravel(); k = a + b <= 1; a = a[k]; b = b[k]
            Tm = T[m]
            out.append((Tm[:, 0, None, :] * (1 - a - b)[None, :, None] + Tm[:, 1, None, :] * a[None, :, None] + Tm[:, 2, None, :] * b[None, :, None]).reshape(-1, 3))
    return np.concatenate(out)


def main(out):
    os.makedirs(out, exist_ok=True)
    pts = car_points()
    # the game's cameras: front onboard (PostRace shot 2) and a side view from the right
    cams = {'onboard': Cam(np.array([0.62, 1.02, 1.10]) * K, np.array([0.05, 0.80, 0.16]) * K, 50),
            'side': Cam([1.9, 1.15, 0.45], [0.0, 0.85, 0.40], 40),
            'front': Cam([0.0, 1.25, 2.3], [0.0, 0.85, 0.35], 32)}
    bufs = {k: car_buffers(c) for k, c in cams.items()}
    frames = []; log = []
    ts = np.arange(0, 3.2, 1 / 15)
    for t in ts:
        w = smooth(t / 0.7) * smooth((3.2 - t) / 0.6)
        e, h, Rw = wave_pose(w, t)
        row = []
        for k, c in cams.items():
            img, zb = bufs[k][0].copy(), bufs[k][1].copy()
            for v, f, col in arm_meshes(e, h, Rw, open_hand=w > 0.35):
                raster(c, img, zb, v, f, np.array(col))
            row.append((np.clip(img, 0, 1) * 255).astype(np.uint8))
        frames.append(Image.fromarray(np.concatenate(row, 1)))
        if pts is not None:
            cl = clearance(pts, e, h, Rw)
            log.append('t %.2f w %.2f  upper %+.3f  fore %+.3f  hand %+.3f  helmet %+.3f' % ((t, w) + cl))
    frames[0].save(os.path.join(out, 'wave.gif'), save_all=True, append_images=frames[1:], duration=67, loop=0)
    frames[int(len(frames) * 0.45)].save(os.path.join(out, 'wave_still.png'))
    open(os.path.join(out, 'clearance.txt'), 'w').write('\n'.join(log) + '\n')
    print('\n'.join(log[::3]))


if __name__ == '__main__':
    main(sys.argv[1] if len(sys.argv) > 1 else '/tmp/wave_prev')
