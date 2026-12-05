# climb.py — the driver climbing into his car (PreRace, after the cockpit edge), keyed on the bare skeleton (posekit) in
# the car's frame (metres: x right, y up from the ground, z forward), entering from the car's right side: he steps up
# to the sidepod and takes the halo with both hands, lifts his near (right) leg over the sidepod and the cockpit side
# onto the seat, pulls himself up and in, brings the left leg over, stands in the cockpit holding the halo, then slides
# his feet forward into the footwell and lowers himself into the seat. Mirrored for the left side.
#   python3 Tools/Anim/climb.py preview out.gif          (the skeleton as a mannequin with the real car, two views)
import os, sys
import numpy as np
from PIL import Image, ImageDraw
import retarget_bvh as R, posekit as K
import wave_preview as WP

START = np.array([1.20, 0.0, 0.375])   # where PreRace's walk stops him: 1.2 m out, beside the cockpit, facing the car
HOOP_RR = np.array([0.30, 0.865, 0.17])  # the wrist over the halo hoop's right side: rear (low) and front grips
HOOP_RF = np.array([0.30, 0.925, 0.50])
HOOP_LR = HOOP_RR * [-1, 1, 1]; HOOP_LF = HOOP_RF * [-1, 1, 1]
SEAT_Y = 0.40                            # ankle height standing on the seat (its top ~0.31 m)

# keys: time -> pelvis, body (yaw, pitch, roll), chest (pitch, yaw), hands, ankles, foot yaw / pitch, toe bend
KEYS = [
    dict(t=0.00, pelvis=(1.20, 0.925, 0.375), body=(-90, 3, 0), chest=(0, 0),
         hL=('b', (-0.20, -0.07, 0.04)), hR=('b', (0.20, -0.07, 0.04)),
         fL=((1.20, 0.095, 0.26), -90, 0, 0), fR=((1.20, 0.095, 0.49), -90, 0, 0), look=(0.0, 0.8, 0.4)),
    dict(t=0.55, pelvis=(0.96, 0.89, 0.38), body=(-90, 34, 0), chest=(8, 0),
         hL=('w', HOOP_RR), hR=('w', HOOP_RF),
         fL=((1.02, 0.095, 0.27), -95, 0, 0), fR=((0.98, 0.095, 0.49), -85, 0, 0), look=(0.1, 0.6, 0.45)),
    dict(t=1.05, pelvis=(0.90, 0.95, 0.40), body=(-82, 26, 0), chest=(6, 0),
         hL=('w', HOOP_RR), hR=('w', HOOP_RF),
         fL=((1.02, 0.095, 0.27), -95, 0, 0), fR=((0.66, 0.98, 0.52), -80, 25, 0), look=(0.1, 0.5, 0.5)),
    dict(t=1.45, pelvis=(0.76, 1.00, 0.42), body=(-72, 20, 0), chest=(4, 0),
         hL=('w', HOOP_RR), hR=('w', HOOP_RF),
         fL=((0.98, 0.16, 0.27), -95, 10, 30), fR=((0.13, 0.78, 0.51), -60, 20, 0), look=(0.0, 0.4, 0.5)),
    dict(t=1.85, pelvis=(0.58, 1.06, 0.42), body=(-60, 14, 0), chest=(2, 0),
         hL=('w', HOOP_RR), hR=('w', HOOP_RF),
         fL=((0.90, 0.32, 0.27), -95, 30, 0), fR=((0.06, SEAT_Y, 0.50), -40, 0, 0), look=(0.0, 0.4, 0.6)),
    dict(t=2.25, pelvis=(0.28, 1.08, 0.40), body=(-35, 24, 0), chest=(6, 0),
         hL=('w', HOOP_RR + [0, 0.02, 0.05]), hR=('w', HOOP_RF),
         fL=((0.45, 0.98, 0.30), -60, 25, 0), fR=((0.06, SEAT_Y, 0.50), -30, 0, 0), look=(0.0, 0.6, 1.2)),
    dict(t=2.60, pelvis=(0.0, 1.02, 0.42), body=(-5, 30, 0), chest=(8, 0),
         hL=('w', HOOP_LR + [0, 0.02, 0.08]), hR=('w', HOOP_RF + [0, 0, -0.05]),
         fL=((-0.07, SEAT_Y, 0.36), -5, 0, 0), fR=((0.07, SEAT_Y, 0.48), -5, 0, 0), look=(0.0, 0.8, 2.0)),
    dict(t=3.00, pelvis=(0.0, 0.80, 0.50), body=(0, 18, 0), chest=(6, 0),
         hL=('w', HOOP_LR + [0, 0.03, 0.18]), hR=('w', HOOP_RR + [0, 0.03, 0.18]),
         fL=((-0.09, 0.33, 0.82), 0, -10, 0), fR=((0.09, 0.33, 0.82), 0, -10, 0), look=(0.0, 0.8, 3.0)),
    dict(t=3.45, pelvis=(0.0, 0.44, 0.56), body=(0, -22, 0), chest=(12, 0),
         hL=('w', (-0.24, 0.66, 0.62)), hR=('w', (0.24, 0.66, 0.62)),
         fL=((-0.10, 0.32, 1.20), 0, -20, 0), fR=((0.10, 0.32, 1.20), 0, -20, 0), look=(0.0, 0.8, 3.0)),
    dict(t=3.85, seated=True, pelvis=(0.0, 0.24, 0.56), body=(0, -46, 0), chest=(10, 0),
         hL=('w', (-0.17, 0.50, 0.78)), hR=('w', (0.17, 0.50, 0.78)),
         fL=((-0.10, 0.33, 1.38), 0, -25, 0), fR=((0.10, 0.33, 1.38), 0, -25, 0), look=(0.0, 0.8, 3.0)),
]
FPS = 30.0


def pose_at(t, Pz):
    """targets at time t (the keys' channels interpolated) -> solver input"""
    def ch(f): return K.catmull([(k['t'], f(k)) for k in KEYS], t)
    pelvis = ch(lambda k: np.array(k['pelvis'], float))
    yaw, pitch, roll = ch(lambda k: np.array(k['body'], float))
    cp, cy = ch(lambda k: np.array(k['chest'], float))
    body = K.ypr(yaw, pitch, roll); chest = K.ry(cy) @ K.rx(cp)
    fwd = body @ np.array([0, 0, 1.0]); right = body @ np.array([1.0, 0, 0]); up = np.array([0, 1.0, 0])
    P = dict(pelvis=pelvis, body=body, chest=chest)
    for s, sg in (('L', -1), ('R', 1)):
        # hands: world points, or body-relative (pelvis frame) at the standing keys; blended as world points
        def hp(k, s=s):
            kind, v = k['h' + s]; v = np.asarray(v, float)
            return v if kind == 'w' else np.asarray(k['pelvis'], float) + K.ypr(*k['body']) @ v
        # poles (body frame: x his right, y up, z forward), per key where asked: elbows out, back and down; knees forward
        pe = ch(lambda k, s=s, sg=sg: np.array(k.get('e' + s, (0.8 * sg, -0.5, -0.4)), float))
        pk = ch(lambda k, s=s, sg=sg: np.array(k.get('k' + s, (0.15 * sg, 0.25, 1.0)), float))
        P['hand_' + s] = (ch(hp), body @ pe, None, 1.0)
        a = ch(lambda k, s=s: np.array(k['f' + s][0], float))
        fy, fp, toe = ch(lambda k, s=s: np.array(k['f' + s][1:], float))
        P['foot_' + s] = (a, body @ pk, K.ry(fy) @ K.rx(fp), toe)
    # head: a level look at the keyed point (60 % head, the rest from the chest already)
    look = ch(lambda k: np.array(k['look'], float))
    C = body @ chest; hpos = pelvis + C @ np.array([0, 0.62, 0.03])
    d = K.nz(look - hpos); hy = np.degrees(np.arctan2(d[0], d[2])); hpch = np.degrees(np.arcsin(-d[1]))
    P['head'] = C.T @ K.ry(hy) @ K.rx(hpch * 0.7)
    return P


def fit_keys(Pz, verbose=False):
    """where the keyed hands cannot reach their grips, he bends over more and sinks lower (the least of both that
    reaches, within 30 deg and 18 cm), keeping his feet where they are"""
    for k in KEYS:
        if k.get('seated') or (k['hL'][0] != 'w' and k['hR'][0] != 'w'): continue
        y0, p0 = k['pelvis'][1], k['body'][1]; best = None
        for dp in range(0, 31, 3):
            for dy in np.arange(0, k.get('maxdrop', 0.18) + 0.001, 0.02):
                k['pelvis'] = (k['pelvis'][0], y0 - dy, k['pelvis'][2]); k['body'] = (k['body'][0], p0 + dp, k['body'][2])
                P = pose_at(k['t'], Pz); X = Pz.solve(P)[2]
                short = sum(max(0.0, np.linalg.norm(X[j] - P[s][0]) - 0.015) for s, j in (('hand_L', 9), ('hand_R', 13), ('foot_L', 16), ('foot_R', 20)))
                cost = short * 10 + dp / 30 * 0.3 + dy / 0.18 * 0.3
                if best is None or cost < best[0]: best = (cost, dp, dy, short)
        k['pelvis'] = (k['pelvis'][0], y0 - best[2], k['pelvis'][2]); k['body'] = (k['body'][0], p0 + best[1], k['body'][2])
        if verbose and (best[1] or best[2]): print('  key %.2f s: +%d deg over, %.2f m lower, %.3f m still short' % (k['t'], best[1], best[2], best[3]))


def clip(Pz=None):
    Pz = Pz or K.Poser(); fit_keys(Pz, True); n = int(round(KEYS[-1]['t'] * FPS)) + 1
    Q = []; Pp = []; Xs = []
    for i in range(n):
        q, p, X = Pz.solve(pose_at(i / FPS, Pz)); Q.append(q); Pp.append(p); Xs.append(X)
    Q = np.array(Q)
    for j in range(22):
        for f in range(1, n):
            if np.dot(Q[f, j], Q[f - 1, j]) < 0: Q[f, j] = -Q[f, j]
    return dict(q=Q, p=np.array(Pp), X=np.array(Xs), fps=FPS)


# ---------------------------------------------------------------- the mannequin (bones as tubes, the helmet)
BONES = [(0, 1, 0.11), (1, 2, 0.12), (2, 3, 0.13), (3, 4, 0.12), (4, 5, 0.05),
         (6, 7, 0.05), (7, 8, 0.05), (8, 9, 0.042), (10, 11, 0.05), (11, 12, 0.05), (12, 13, 0.042),
         (0, 14, 0.08), (14, 15, 0.075), (15, 16, 0.055), (16, 17, 0.045), (0, 18, 0.08), (18, 19, 0.075), (19, 20, 0.055), (20, 21, 0.045)]
LEFT = {6, 7, 8, 9, 14, 15, 16, 17}; RIGHT = {10, 11, 12, 13, 18, 19, 20, 21}


def mannequin(X, W5):
    out = []
    for a, b, r in BONES:
        pa, pb = X[a], X[b]
        hint = np.array([1.0, 0, 0]) if abs(K.nz(pb - pa)[0]) < 0.9 else np.array([0, 1.0, 0])
        v, f = WP.tube([pa, (pa + pb) / 2, pb], [r, r, r * 0.9], [r, r, r * 0.9], hint, cols=8)
        col = (0.2, 0.35, 0.85) if b in LEFT else (0.85, 0.25, 0.2) if b in RIGHT else (0.85, 0.85, 0.82)
        out.append((v, f, col))
    hc = X[5] + W5 @ np.array([0, 0.09, 0.03])
    hv, hf = WP.ellipsoid(hc, np.array([0.122, 0.142, 0.142]), np.array([0.122, 0.13, 0.168]), lat=10, lon=14)
    out.append((hv, hf, (1.0, 0.82, 0.18)))
    # gloves (the hand bone: 9 cm)
    for hd in (9, 13):
        e = X[hd] + (X[hd] - X[hd - 1]) / np.linalg.norm(X[hd] - X[hd - 1]) * 0.09
        v, f = WP.tube([X[hd], e], [0.04, 0.03], [0.04, 0.03], np.array([0, 1.0, 0]), cols=6); out.append((v, f, (0.15, 0.15, 0.17)))
    return out


def preview(out, every=1):
    G = R.GameSkel(); Pz = K.Poser(G); c = clip(Pz)
    views = [('rear 3/4', (2.5, 2.1, -1.7), (0.35, 0.75, 0.45), 44), ('front 3/4', (2.6, 1.35, 2.5), (0.3, 0.8, 0.45), 42)]
    bufs = []
    for name, eye, at, fov in views:
        cam = WP.Cam(eye, at, fov, 420, 315)
        cache = '/tmp/climb_car_%s.npz' % name.replace(' ', '_').replace('/', '')
        if os.path.exists(cache): d = np.load(cache); img, zb = d['img'], d['zb']
        else: img, zb = WP.car_buffers(cam, region=2.2); np.savez(cache, img=img, zb=zb)
        bufs.append((name, cam, img, zb))
    frames = []
    for i in range(0, len(c['q']), every):
        W = G.world(c['q'][i], c['p'][i])
        tiles = []
        for name, cam, img0, zb0 in bufs:
            img = img0.copy(); zb = zb0.copy()
            for v, f, col in mannequin(W[:, :3, 3], W[5, :3, :3]):
                WP.raster(cam, img, zb, v, f, np.array(col))
            im = Image.fromarray((np.clip(img, 0, 1) * 255).astype(np.uint8))
            ImageDraw.Draw(im).text((8, 6), '%s  %.2f s' % (name, i / c['fps']), fill=(20, 20, 20)); tiles.append(im)
        fr = Image.new('RGB', (840, 315)); fr.paste(tiles[0], (0, 0)); fr.paste(tiles[1], (420, 0)); frames.append(fr)
        print('.', end='', flush=True)
    frames += [frames[-1]] * 15
    frames[0].save(out, save_all=True, append_images=frames[1:], duration=int(1000 * every / c['fps']), loop=0, optimize=True)
    print('\nwrote', out, len(frames), 'frames')
    return c


def report(c):
    """reach (hands and feet short of their targets), the seated end against DriverModel's seated driver"""
    G = R.GameSkel(); Pz = K.Poser(G)
    worst = {}
    for k in KEYS:
        P = pose_at(k['t'], Pz); X = Pz.solve(P)[2]
        print('  key %.2f s short:' % k['t'], ' '.join('%s %.2f' % (s, np.linalg.norm(X[j] - P[s][0])) for s, j in (('hand_L', 9), ('hand_R', 13), ('foot_L', 16), ('foot_R', 20))))
    for i in range(len(c['q'])):
        P = pose_at(i / FPS, Pz); X = c['X'][i]
        for s, j in (('hand_L', 9), ('hand_R', 13), ('foot_L', 16), ('foot_R', 20)):
            d = np.linalg.norm(X[j] - P[s][0])
            if d > worst.get(s, (0, 0))[0]: worst[s] = (d, i / FPS)
    for s, (d, t) in worst.items(): print('  %s: up to %.3f m short (at %.2f s)' % (s, d, t))
    X = c['X'][-1]
    print('  seated: shoulders %s / %s (DriverModel +-0.18, 0.605, 0.245), neck top %s (HeadPivot 0, 0.745, 0.215)' % (X[11].round(3), X[7].round(3), X[5].round(3)))


if __name__ == '__main__':
    if sys.argv[1] == 'preview':
        c = preview(sys.argv[2], int(sys.argv[3]) if len(sys.argv) > 3 else 2); report(c)


def clearance(c, every=1):
    """how far each limb goes into the car's surface (m, + = into it) per frame: bones as capsules against the car's
    surface points round the cockpit (the seat and footwell excepted: inside the tub he is meant to be)"""
    pts = WP.car_points()
    # (inside the cockpit opening and the tub below the rim: his place)
    inside = (np.abs(pts[:, 0]) < 0.24) & (pts[:, 2] > 0.05) & (pts[:, 2] < 1.6) & (pts[:, 1] < 0.78)
    pts = pts[~inside]
    rows = []
    for i in range(0, len(c['X']), every):
        X = c['X'][i]; worst = (0.0, '')
        for a, b, r in BONES:
            seg = WP.seg_dist(pts[np.linalg.norm(pts - (X[a] + X[b]) / 2, axis=1) < 0.6], X[a], X[b]) if True else None
            if len(seg) == 0: continue
            pen = r * 0.85 - seg.min()
            if pen > worst[0]: worst = (pen, '%d-%d' % (a, b))
        rows.append((i / c['fps'], worst))
    return rows
