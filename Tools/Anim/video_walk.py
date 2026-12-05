# video_walk.py — step 2: a looping walk for the game from a tracked side-view clip (video_track.py). A walk is
# periodic, so instead of trusting single noisy frames every step of the clip is cut out, put on a common phase and
# averaged (median) into one clean cycle. The side view gives the walking plane exactly: the angles of the trunk, head,
# thighs, shins, feet, upper arms and forearms, the pelvis bob, cadence and speed. The limb facing the camera is
# measured; the far one is the same half a cycle later (a symmetric gait). What a side view cannot see (the pelvis
# sway / turn, the feet's track width) comes from normal gait values. The angles go onto the game skeleton's own bone
# lengths (posekit), the feet are planted and locked (mocap_walk.ground_and_lock).
#   python3 Tools/Anim/video_walk.py track.npz out.npz [--side L|R]
import sys, argparse
import numpy as np
import retarget_bvh as R, posekit as K, mocap_walk as M

# MediaPipe Pose landmark ids
NOSE, EAR = 0, (7, 8)
SH, EL, WR = (11, 12), (13, 14), (15, 16)
HIP, KNEE, ANK, HEEL, TOE = (23, 24), (25, 26), (27, 28), (29, 30), (31, 32)
PH = 60   # phase samples per cycle


def smooth(x, k=5):
    """centred moving average along time, NaN-safe (gaps filled linearly first)"""
    x = x.copy(); n = len(x); t = np.arange(n)
    flat = x.reshape(n, -1)
    for c in range(flat.shape[1]):
        m = np.isnan(flat[:, c])
        if m.all(): continue
        if m.any(): flat[m, c] = np.interp(t[m], t[~m], flat[~m, c])
    ker = np.ones(k) / k; pad = k // 2
    out = np.stack([np.convolve(np.pad(flat[:, c], pad, mode='edge'), ker, 'valid') for c in range(flat.shape[1])], 1)
    return out.reshape(x.shape)


def angle(v):
    """sagittal angle of a 2D vector (forward, up) from straight down, + = forward"""
    return np.arctan2(v[..., 0], -v[..., 1])


def cycles(sig, fps, lo=0.7, hi=1.6):
    """maxima of a periodic signal (the near ankle's lead over the hip: heel strikes), one cycle per two steps"""
    s = sig - np.nanmean(sig); n = len(s); peaks = []
    w = int(0.25 * fps)
    for i in range(w, n - w):
        if s[i] == np.max(s[i - w:i + w + 1]) and s[i] > 0.3 * np.nanmax(s): peaks.append(i)
    out = []
    for a, b in zip(peaks[:-1], peaks[1:]):
        if lo * fps <= b - a <= hi * fps: out.append((a, b))
    return out


def resample(x, a, b):
    """x[a..b] (a cycle) onto PH phase samples"""
    t = np.linspace(a, b, PH + 1)[:-1]; i0 = np.floor(t).astype(int); u = (t - i0)[:, None]
    xs = x.reshape(len(x), -1); r = xs[i0] * (1 - u) + xs[np.minimum(i0 + 1, len(x) - 1)] * u
    return r.reshape((PH,) + x.shape[1:])


def measure(trk, side=None):
    img = trk['img'].astype(float); vis = trk['vis']; fps = float(trk['fps'])
    img = smooth(img, 3)
    hipc = (img[:, 23] + img[:, 24]) / 2
    # walking direction in the image: + x; image y down -> up
    dirx = np.sign(np.nanmedian(np.gradient(hipc[:, 0])))
    P = np.stack([(img[..., 0] - hipc[:, None, 0]) * dirx, -(img[..., 1] - hipc[:, None, 1])], -1)   # (n, 33, 2) px, hip-centred
    if side is None: side = 'L' if np.nanmean(vis[:, [11, 13, 15, 23, 25, 27]]) > np.nanmean(vis[:, [12, 14, 16, 24, 26, 28]]) else 'R'
    s = 0 if side == 'L' else 1
    # scale: the near leg in pixels against the game skeleton's (0.841 m), per frame, smoothed hard (perspective)
    leg = np.linalg.norm(P[:, HIP[s]] - P[:, KNEE[s]], axis=1) + np.linalg.norm(P[:, KNEE[s]] - P[:, ANK[s]], axis=1)
    scale = smooth(leg[:, None], int(fps) | 1)[:, 0] / 0.841     # px per metre
    hip_y = -(hipc[:, 1]) / scale; hip_x = hipc[:, 0] * dirx / scale
    lead = (P[:, ANK[s], 0]) / scale
    cyc = cycles(lead, fps)
    if len(cyc) < 1: raise RuntimeError('no full walking cycle found (side %s)' % side)
    # per-cycle phase samples of every angle / height
    feats = []
    for a, b in cyc:
        f = {}
        Pc = P[a:b + 1]; sc = scale[a:b + 1, None]
        def seg(i, j): return resample((Pc[:, j] - Pc[:, i]) / sc, 0, b - a)
        f['trunk'] = angle(-seg((23 if s == 0 else 24), SH[s]))          # hip -> shoulder, from straight up (+ fwd)
        f['neck'] = angle(-seg(SH[s], EAR[s]))
        f['head'] = np.arctan2(*(seg(EAR[s], NOSE)[:, [1, 0]].T)) if False else angle(seg(EAR[s], NOSE)[:, [1, 0]] * [1, -1])
        f['thigh'] = angle(seg(HIP[s], KNEE[s])); f['shin'] = angle(seg(KNEE[s], ANK[s]))
        f['foot'] = np.arctan2(*(seg(HEEL[s], TOE[s])[:, ::-1].T))       # heel -> toe, + = toes up
        f['upper'] = angle(seg(SH[s], EL[s])); f['fore'] = angle(seg(EL[s], WR[s]))
        hy = resample(hip_y[a:b + 1, None], 0, b - a)[:, 0]; f['bob'] = hy - hy.mean()
        f['T'] = (b - a) / fps; f['speed'] = (hip_x[b] - hip_x[a]) / f['T']
        feats.append(f)
    keys = [k for k in feats[0] if k not in ('T', 'speed')]
    mean = {k: np.median(np.stack([f[k] for f in feats]), 0) for k in keys}
    mean['T'] = float(np.median([f['T'] for f in feats])); mean['speed'] = float(np.median([f['speed'] for f in feats]))
    mean['n'] = len(feats); mean['side'] = side
    # where in the cycle the measured (near) ankle leads most = its heel strike at phase 0
    return mean


def build(mean, G=None, fps=30.0):
    """the averaged cycle -> a game walk clip (local quats + pelvis, in place), the near side measured, the far side half
    a cycle on"""
    G = G or R.GameSkel(); Pz = K.Poser(G)
    T = mean['T']; N = int(round(T * fps)); stride = mean['speed'] * T
    L1, L2 = Pz.len[15], Pz.len[16]; A1, A2 = Pz.len[8], Pz.len[9]
    near = mean['side']
    def at(name, ph):
        x = mean[name]; t = (ph % 1.0) * PH; i0 = int(np.floor(t)) % PH; u = t - np.floor(t)
        return x[i0] * (1 - u) + x[(i0 + 1) % PH] * u
    Q = []; Pp = []
    for i in range(N):
        ph = i / N
        trunk = at('trunk', ph); bob = at('bob', ph)
        # pelvis: normal gait sway (towards the stance leg) and turn, from the near heel strike at phase 0
        sway = 0.018 * np.sin(2 * np.pi * ph + np.pi / 2) * (1 if near == 'L' else -1)
        turn = 4.0 * np.cos(2 * np.pi * ph) * (1 if near == 'L' else -1)
        pel = np.array([sway, G.Pq[0, 1] - 0.03 + bob, 0.0])
        body = K.ypr(turn, np.degrees(trunk) * 0.35, 0)
        chest = K.ry(-turn * 1.6) @ K.rx(np.degrees(trunk) * 0.65)
        P = dict(pelvis=pel, body=body, chest=chest)
        for sname, sg in (('L', -1), ('R', 1)):
            pp = ph if sname == near else ph + 0.5
            th, sh, ft = at('thigh', pp), at('shin', pp), at('foot', pp)
            hip = pel + body @ (G.Pq[14 if sname == 'L' else 18] - G.Pq[0])
            knee2 = np.array([L1 * np.sin(th), -L1 * np.cos(th)]); ank2 = knee2 + [L2 * np.sin(sh), -L2 * np.cos(sh)]
            lat = sg * 0.005
            ank = hip + np.array([lat, ank2[1], ank2[0]]); kneep = hip + np.array([0, knee2[1], knee2[0]])
            P['foot_' + sname] = (ank, kneep - (hip + ank) / 2 + np.array([0, 0, 0.02]), K.rx(-np.degrees(ft)), 0.0)
            up_, fo = at('upper', pp), at('fore', pp)
            P['hand_' + sname] = None   # placed after the solve (the shoulder's place is known then)
            P['arm_' + sname] = (up_, fo)
        q, p, X = Pz.solve(dict((k, v) for k, v in P.items() if not k.startswith('arm_') and v is not None))
        for sname, sg in (('L', -1), ('R', 1)):
            up_, fo = P['arm_' + sname]; shp = X[7 if sname == 'L' else 11]
            el = shp + np.array([sg * 0.03, -A1 * np.cos(up_), A1 * np.sin(up_)]); el = shp + K.nz(el - shp) * A1
            wr = el + np.array([sg * 0.01, -A2 * np.cos(fo), A2 * np.sin(fo)]); wr = el + K.nz(wr - el) * A2
            P['hand_' + sname] = (wr, el - (shp + wr) / 2 + np.array([sg * 0.02, 0, -0.01]), None, 1.0)
        # head: level the measured pitch onto the head (neck from the trunk)
        P['head'] = K.rx(np.degrees(at('neck', ph) - trunk) * 0.5) @ K.rx(-np.degrees(at('head', ph)) * 0.0)
        q, p, X = Pz.solve(dict((k, v) for k, v in P.items() if not k.startswith('arm_')))
        Q.append(q); Pp.append(p)
    Q = np.array(Q)
    for j in range(22):
        for f in range(1, N):
            if np.dot(Q[f, j], Q[f - 1, j]) < 0: Q[f, j] = -Q[f, j]
    return dict(q=Q, p=np.array(Pp), fps=fps, T=T, stride=stride, src='video')


def main():
    ap = argparse.ArgumentParser(); ap.add_argument('track'); ap.add_argument('out'); ap.add_argument('--side')
    a = ap.parse_args()
    trk = np.load(a.track, allow_pickle=True)
    mean = measure(trk, a.side)
    print('%d cycles averaged (near side %s): cycle %.2f s, speed %.2f m/s, stride %.2f m, trunk %+.1f deg' % (
        mean['n'], mean['side'], mean['T'], mean['speed'], mean['speed'] * mean['T'], np.degrees(np.mean(mean['trunk']))))
    G = R.GameSkel(); c = build(mean, G)
    c = M.ground_and_lock(G, c)
    np.savez(a.out, q=c['q'], p=c['p'], fps=c['fps'], T=c['T'], stride=c['stride'])
    print('wrote', a.out, len(c['q']), 'frames')


if __name__ == '__main__':
    main()
