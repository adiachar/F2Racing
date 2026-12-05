# editorlib.py — the animation editor's data (Tools/Anim/editor): a design is a few key poses on the game's 22-joint
# skeleton; this turns a clip into keys (presets) and keys back into a clip (anim.bytes), exactly as the editor's
# JavaScript samples them (same Euler order, same mirror, same spline).
#
#   pose = pelvis position p = [x sway, y height, z] in metres + per joint e[j] = [rx, ry, rz] degrees: the joint's
#   rotation from the rest (T-pose) in the character's frame (x = his right, y up, z forward), D = Ry(ry) Rx(rx) Rz(rz),
#   chained down the skeleton: W[j] = Wd[parent] D[j] Rq[j]. Arms hang at rz = +-83 (left +), legs / spine straight at 0.
#   mirror (walk): only the keys of the first half cycle are stored; the second half is their left / right mirror.
import json
import numpy as np
import retarget_bvh as R

LR = [(6, 10), (7, 11), (8, 12), (9, 13), (14, 18), (15, 19), (16, 20), (17, 21)]
NJ = 22


def rx(a):
    a = np.radians(a); c, s = np.cos(a), np.sin(a); return np.array([[1, 0, 0], [0, c, -s], [0, s, c]])


def ry(a):
    a = np.radians(a); c, s = np.cos(a), np.sin(a); return np.array([[c, 0, s], [0, 1, 0], [-s, 0, c]])


def rz(a):
    a = np.radians(a); c, s = np.cos(a), np.sin(a); return np.array([[c, -s, 0], [s, c, 0], [0, 0, 1]])


def eul2m(e): return ry(e[1]) @ rx(e[0]) @ rz(e[2])


def m2eul(m):
    """R = Ry(b) Rx(a) Rz(c) -> [a, b, c] degrees"""
    a = np.arcsin(np.clip(-m[1, 2], -1, 1))
    if abs(np.cos(a)) > 1e-6: b = np.arctan2(m[0, 2], m[2, 2]); c = np.arctan2(m[1, 0], m[1, 1])
    else: b = np.arctan2(-m[2, 0], m[0, 0]); c = 0.0
    return [float(np.degrees(a)), float(np.degrees(b)), float(np.degrees(c))]


def vec(pose):
    """pose dict -> flat 69 vector (p, then e)"""
    return np.concatenate([np.asarray(pose['p'], float), np.asarray(pose['e'], float).reshape(-1)])


def unvec(v): return dict(p=[float(x) for x in v[:3]], e=[[float(x) for x in v[3 + 3 * j:6 + 3 * j]] for j in range(NJ)])


def mirror_vec(v):
    """left / right mirror of a pose vector: swap the pairs, (rx, -ry, -rz), x sway negated"""
    e = v[3:].reshape(NJ, 3).copy(); out = e.copy()
    for a, b in LR: out[a] = e[b]; out[b] = e[a]
    out *= [1, -1, -1]
    return np.concatenate([[-v[0], v[1], v[2]], out.reshape(-1)])


def expand(design):
    """the full cycle's keys: [(t, vec)] sorted (mirror: the first half's keys and their mirrors half a cycle on)"""
    T = design['T']; ks = [(float(k['t']), vec(k)) for k in design['keys']]
    if design.get('mirror'): ks += [(t + T / 2, mirror_vec(v)) for t, v in ks]
    return sorted(ks, key=lambda k: k[0])


def sample(design, t, ks=None):
    """the pose vector at time t (a loop: cyclic Catmull-Rom spline through the keys, angles unwrapped; else clamped)"""
    ks = ks or expand(design); T = design['T']; loop = design.get('loop', True); n = len(ks)
    if n == 1: return ks[0][1].copy()
    if loop: t = t % T
    else: t = min(max(t, ks[0][0]), ks[-1][0])
    # segment: keys i, i + 1
    if loop:
        i = n - 1
        for m in range(n):
            if ks[m][0] <= t: i = m
        if t < ks[0][0]: i = n - 1
    else:
        i = 0
        for m in range(n - 1):
            if ks[m][0] <= t: i = m
        i = min(i, n - 2)

    def key(m):
        if loop: return ks[m % n][0] + T * (m // n), ks[m % n][1]
        m = min(max(m, 0), n - 1); return ks[m][0], ks[m][1]
    t0, p0 = key(i - 1); t1, p1 = key(i); t2, p2 = key(i + 1); t3, p3 = key(i + 2)
    if t < t1 and loop: t += T                                             # (before the first key: the last one's segment)
    if t1 > t2 or t < t1 - 1e-9:
        pass
    if t2 - t1 < 1e-9: return p1.copy()
    def unw(p, ref):
        q = p.copy(); q[3:] += 360.0 * np.round((ref[3:] - q[3:]) / 360.0); return q
    p2 = unw(p2, p1); p0 = unw(p0, p1); p3 = unw(p3, p2)
    u = (t - t1) / (t2 - t1); h = t2 - t1
    m1 = (p2 - p0) / max(t2 - t0, 1e-9); m2 = (p3 - p1) / max(t3 - t1, 1e-9)
    h00 = 2 * u ** 3 - 3 * u ** 2 + 1; h10 = u ** 3 - 2 * u ** 2 + u; h01 = -2 * u ** 3 + 3 * u ** 2; h11 = u ** 3 - u ** 2
    return h00 * p1 + h10 * h * m1 + h01 * p2 + h11 * h * m2


def pose_clip(G, v):
    """pose vector -> (local quats (22, 4), pelvis clip position (3,))"""
    p = v[:3]; e = v[3:].reshape(NJ, 3); Wd = [None] * NJ; q = np.zeros((NJ, 4)); Wp = [None] * NJ
    for j in range(NJ):
        par = G.parent[j]; D = eul2m(e[j]); Wd[j] = D if par < 0 else Wd[par] @ D
        W = Wd[j] @ G.Rq[j]; Wp[j] = W
        q[j] = R.mat_quat(W if par < 0 else Wp[par].T @ W)
    return q, np.asarray(p) / G.pscale


def design_clip(G, design, fps=30.0):
    """the design -> a game clip dict (q (N, 22, 4), p (N, 3), fps, T, stride): sampled at fps over one cycle"""
    T = design['T']; N = max(2, int(round(T * fps))) if design.get('loop', True) else max(2, int(round(T * fps)) + 1)
    ks = expand(design); Q = np.zeros((N, NJ, 4)); P = np.zeros((N, 3))
    for i in range(N):
        t = i * T / N if design.get('loop', True) else min(i / fps, T)
        Q[i], P[i] = pose_clip(G, sample(design, t, ks))
    for j in range(NJ):
        for f in range(1, N):
            if np.dot(Q[f, j], Q[f - 1, j]) < 0: Q[f, j] = -Q[f, j]
    sp = design.get('speed'); sp = float(sp) if isinstance(sp, (int, float)) else 0.0
    return dict(q=Q, p=P, fps=fps, T=N / fps if design.get('loop', True) else T, stride=sp * T if design.get('loop', True) else 0.0)


def clip_to_keys(G, clip, n=6, mirror=True, name='DWalk'):
    """a looping clip -> a design with n keys over the first half cycle (mirror) or n * 2 over the whole cycle"""
    q = clip['q']; p = clip['p']; N = len(q); T = N / clip['fps']
    nk = n if mirror else n * 2
    span = T / 2 if mirror else T
    keys = []
    for k in range(nk):
        ph = k / (2 * n)                                                   # (n keys per half cycle: every 1 / 2n)
        f = ph * N; f0 = int(np.floor(f)) % N; f1 = (f0 + 1) % N; u = f - np.floor(f)
        qq = q[f0] * (1 - u) + q[f1] * u * np.where((q[f0] * q[f1]).sum(-1, keepdims=True) < 0, -1, 1)
        qq = qq / np.linalg.norm(qq, axis=-1, keepdims=True); pp = p[f0] * (1 - u) + p[f1] * u
        W = G.world(qq, pp); Wd = [None] * NJ; e = []
        for j in range(NJ):
            par = G.parent[j]; Wm = W[j, :3, :3] @ G.Rq[j].T
            Wd[j] = Wm; D = Wm if par < 0 else Wd[par].T @ Wm; e.append(m2eul(D))
        keys.append(dict(t=round(ph * T, 4), p=[round(float(x), 4) for x in W[0, :3, 3]], e=[[round(a, 2) for a in x] for x in e]))
    speed = clip['stride'] / T if clip.get('stride') else 0.0
    return dict(format='f2racing-anim', version=1, name=name, T=round(T, 4), loop=True, mirror=mirror, plant=True, speed=round(speed, 3), keys=keys)


def stand_design(name='DStand'):
    e = [[0.0, 0.0, 0.0] for _ in range(NJ)]
    e[7][2] = 83.0; e[11][2] = -83.0
    G = R.GameSkel()
    return dict(format='f2racing-anim', version=1, name=name, T=1.0, loop=False, mirror=False, plant=False, speed=0.0,
                keys=[dict(t=0.0, p=[0.0, round(float(G.Pq[0, 1]), 4), round(float(G.Pq[0, 2]), 4)], e=e)])


def load(path):
    d = json.load(open(path)); assert d.get('format') == 'f2racing-anim', 'not an animation design'; return d
