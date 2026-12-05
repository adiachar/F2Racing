# mocap_walk.py — one clean looping walk cycle from a CMU walk (retarget_bvh.py): two steps from a left heel strike to
# the next, the heading turned onto +z, the forward travel taken out (the game moves the rig: phase = distance / stride),
# the seam closed (the last frame's difference spread over the cycle), feet planted on the ground (ankle at the rest
# height in stance) and locked while planted (leg IK: no sliding at the clip's own stride).
import os
import numpy as np
import bvh as BV, retarget_bvh as R


def qmul(a, b):
    x1, y1, z1, w1 = a[..., 0], a[..., 1], a[..., 2], a[..., 3]; x2, y2, z2, w2 = b[..., 0], b[..., 1], b[..., 2], b[..., 3]
    return np.stack([w1 * x2 + x1 * w2 + y1 * z2 - z1 * y2, w1 * y2 - x1 * z2 + y1 * w2 + z1 * x2,
                     w1 * z2 + x1 * y2 - y1 * x2 + z1 * w2, w1 * w2 - x1 * x2 - y1 * y2 - z1 * z2], -1)


def qinv(a): return a * np.array([-1, -1, -1, 1.0])


def qslerp_id(q, u):
    """identity .. q by u (q (...,4), u scalar or (...))"""
    q = np.where(q[..., 3:4] < 0, -q, q)
    ang = 2 * np.arccos(np.clip(q[..., 3], -1, 1)); s = np.sin(ang / 2)
    ax = q[..., :3] / np.maximum(s, 1e-9)[..., None]
    a2 = ang * u
    return np.concatenate([ax * np.sin(a2 / 2)[..., None], np.cos(a2 / 2)[..., None]], -1)


def qnlerp(a, b, u):
    b = np.where((a * b).sum(-1, keepdims=True) < 0, -b, b)
    q = a * (1 - u) + b * u; return q / np.linalg.norm(q, axis=-1, keepdims=True)


def yaw_quat(deg):
    a = np.radians(deg) / 2; return np.array([0, np.sin(a), 0, np.cos(a)])


def two_bone(a, t, l1, l2, pole):
    d = t - a; L = np.linalg.norm(d); dn = d / max(L, 1e-6)
    dist = np.clip(L, abs(l1 - l2) + 0.01, l1 + l2 - 0.002)
    ca = np.clip((l1 * l1 + dist * dist - l2 * l2) / (2 * l1 * dist), -1, 1); sa = np.sqrt(1 - ca * ca)
    pp = pole - dn * (pole @ dn); pp /= np.linalg.norm(pp) + 1e-12
    return a + dn * (l1 * ca) + pp * (l1 * sa), a + dn * dist


def stance_mask(Y, V, y_tol=0.035, v_tol=0.35):
    """planted frames of one joint: low (within y_tol of its lowest) and slow (world speed < v_tol m/s)"""
    return (Y < Y.min() + y_tol) & (V < v_tol)


def make_walk(path, G, fps=30.0, seg=(0.25, 0.85), verbose=True):
    B = BV.Bvh(path); src = R.source(B)
    Q, P, k = R.retarget(B, G, range(src['first'], B.n), src)   # (CMU frame 0: the T-pose added by the conversion)
    dt = B.dt; n = B.n - src['first']
    ps = G.pscale
    Ws = np.array([G.world(Q[f], P[f]) for f in range(n)])
    pos = Ws[:, :, :3, 3]
    vel = np.gradient(pos, dt, axis=0); spd = np.linalg.norm(vel[:, :, [0, 2]], axis=2)
    ker = np.ones(9) / 9; spd = np.stack([np.convolve(spd[:, j], ker, 'same') for j in range(22)], 1)
    # left heel strikes in the middle of the take: the ankle stops (planted) after moving
    L = stance_mask(pos[:, 16, 1], spd[:, 16], 0.03, 0.5)
    L &= np.convolve(L, np.ones(5), 'same') >= 5   # (a few frames in a row)
    strikes = [f for f in range(int(n * seg[0]), int(n * seg[1])) if L[f] and not L[f - 1]]
    if len(strikes) < 2: raise RuntimeError('no full cycle in ' + path)
    # the cleanest cycle of the take: the smallest pose jump between its ends, the straightest, the most typical length
    durs = np.diff(strikes); med = np.median(durs); best = None
    for a, b in zip(strikes[:-1], strikes[1:]):
        if b - a > 1.4 * med or b - a < 0.7 * med: continue
        seam = sum(np.degrees(2 * np.arccos(min(1.0, abs(float(np.dot(Q[a, j], Q[b, j])))))) for j in range(22))
        h0 = Ws[a, 0, :3, 2]; h1 = Ws[b, 0, :3, 2]
        turn = abs(np.degrees(np.arctan2(h0[0], h0[2]) - np.arctan2(h1[0], h1[2])))
        score = seam + 4 * min(turn, 360 - turn) + 200 * abs(b - a - med) * dt
        if best is None or score < best[0]: best = (score, a, b)
    a, b = best[1], best[2]
    T = (b - a) * dt
    # heading onto +z
    disp = P[b] - P[a]; yaw = np.degrees(np.arctan2(disp[0], disp[2]))
    qy = yaw_quat(-yaw); c, s = np.cos(np.radians(-yaw)), np.sin(np.radians(-yaw))
    Ry = np.array([[c, 0, s], [0, 1, 0], [-s, 0, c]])
    N = int(round(T * fps))
    ts = np.linspace(a, b, N + 1)
    Qc = np.zeros((N + 1, 22, 4)); Pc = np.zeros((N + 1, 3))
    for i, t in enumerate(ts):
        f0 = int(np.floor(t)); f1 = min(f0 + 1, n - 1); u = t - f0
        Qc[i] = qnlerp(Q[f0], Q[f1], u); Pc[i] = P[f0] * (1 - u) + P[f1] * u
    Qc[:, 0] = qmul(np.broadcast_to(qy, (N + 1, 4)), Qc[:, 0])
    Pc = (Pc - Pc[0] * [1, 0, 1]) @ Ry.T
    travel = Pc[N, 2] - Pc[0, 2]
    stride = travel * ps                                     # world m per cycle (Driver body)
    # in place: the forward travel and the lateral drift out
    u = np.linspace(0, 1, N + 1)
    Pc[:, 0] -= Pc[0, 0] + (Pc[N, 0] - Pc[0, 0]) * u
    Pc[:, 2] -= travel * u
    # close the seam: the end's difference to the start spread over the cycle
    for j in range(22):
        e = qmul(Qc[N, j], qinv(Qc[0, j]))
        for i in range(N + 1): Qc[i, j] = qmul(qslerp_id(qinv(e), u[i]), Qc[i, j])
    Pc -= np.outer(u, Pc[N] - Pc[0])
    Qc = Qc[:N]; Pc = Pc[:N]
    Pc[:, 0] -= Pc[:, 0].mean(); Pc[:, 2] -= Pc[:, 2].mean()
    if verbose: print('%s: frames %d..%d, cycle %.3f s, %d frames @%g, stride %.3f m, speed %.2f m/s, k %.4f' % (path.split('/')[-1], a, b, T, N, fps, stride, stride / T, k))
    return dict(q=Qc, p=Pc, fps=fps, T=T, stride=stride, src=path)


def world_track(G, clip, v=None):
    """world matrices per frame with the root moving forward at the clip's own speed"""
    q, p = clip['q'], clip['p']; N = len(q); v = clip['stride'] / clip['T'] if v is None else v
    out = []
    for i in range(N):
        W = G.world(q[i], p[i]); W[:, 2, 3] += v * i / clip['fps']; out.append(W)
    return np.array(out)


def ground_and_lock(G, clip, verbose=True):
    """pelvis height so the planted ankles stand at the rest ankle height; then each foot locked where it is planted
    (ankle while flat, the ball after heel-off) by two-bone leg IK, the knee kept in its own plane"""
    q, p = clip['q'].copy(), clip['p'].copy(); N = len(q); fps = clip['fps']; v = clip['stride'] / clip['T']; ps = G.pscale
    W = world_track(G, dict(clip, q=q, p=p))
    ankle_rest = G.Pq[16, 1]; ball_rest = G.Pq[17, 1]
    # the lowest contact (ankle over a flat foot, or the ball) just touches: ankle at its rest height, ball at its own
    low = np.minimum(np.minimum(W[:, 16, 1, 3], W[:, 20, 1, 3]) - ankle_rest, np.minimum(W[:, 17, 1, 3], W[:, 21, 1, 3]) - ball_rest)
    dy = -np.percentile(low, 5)
    p[:, 1] += dy / ps
    W = world_track(G, dict(clip, q=q, p=p))
    pos = W[:, :, :3, 3]
    spd = np.linalg.norm((np.roll(pos, -1, 0) - np.roll(pos, 1, 0))[:, :, [0, 2]], axis=2) * fps / 2
    spd[0] = spd[1]; spd[-1] = spd[-2]
    rep = []
    for side, (th, ca, an, ba) in enumerate(((14, 15, 16, 17), (18, 19, 20, 21))):
        Ya = pos[:, an, 1]; Yb = pos[:, ba, 1]
        stA = stance_mask(Ya, spd[:, an], 0.03, 0.30); stB = stance_mask(Yb, spd[:, ba], 0.02, 0.30)
        slide_before = []
        # contact segments (cyclic) of "ankle or ball planted"
        st = stA | stB
        tgt = pos[:, an].copy(); w = np.zeros(N)
        i = 0; segs = []
        idx = np.arange(N)
        # rotate so a segment does not wrap
        start = int(np.argmin(st)) if (~st).any() else 0
        order = np.roll(idx, -start)
        run = []
        for f in list(order) + [None]:
            if f is not None and st[f]: run.append(f)
            else:
                if len(run) >= 3: segs.append(run)
                run = []
        for run in segs:
            # lock: the point planted first (ankle flat, else the ball) held at its world position
            # a run across the cycle's end: the frames after it are one stride further on (world_track moves the
            # root by frame index), so they are unwrapped before the planted point is averaged
            off = np.zeros((len(run), 3)); wr = 0
            for m in range(1, len(run)):
                if run[m] < run[m - 1]: wr += 1
                off[m, 2] = wr * clip['stride']
            Pa = pos[run, an] + off; Pb = pos[run, ba] + off
            slide_before.append(np.ptp(Pa[stA[run]][:, [0, 2]], axis=0).max() if stA[run].sum() > 1 else 0)
            lockA = Pa[stA[run]].mean(0) if stA[run].any() else None
            lockB = Pb[stB[run]].mean(0) if stB[run].any() else None
            for m, f in enumerate(run):
                if stA[f] and lockA is not None: t = lockA - off[m]; t[1] = Ya[f]
                elif stB[f] and lockB is not None: t = lockB - off[m] + (pos[f, an] - pos[f, ba]); t[1] = pos[f, an, 1] + (lockB[1] - pos[f, ba, 1])
                else: continue
                tgt[f] = t
                # blend weight: ease in / out over 2 frames at the segment ends
                e = min(m + 1, len(run) - m) / 3.0
                w[f] = min(1.0, e)
        # apply: leg IK towards tgt (world), back into local rotations
        for f in range(N):
            if w[f] <= 0: continue
            Wf = W[f]
            A = Wf[th, :3, 3]; Kp = Wf[ca, :3, 3]; F = Wf[an, :3, 3]
            l1 = np.linalg.norm(Kp - A); l2 = np.linalg.norm(F - Kp)
            T = F + (tgt[f] - F) * w[f]
            pole = Kp - (A + F) / 2
            K2, F2 = two_bone(A, T, l1, l2, pole)
            # thigh: turn so it points at K2; calf: at F2; the foot keeps its world rotation
            Rth = Wf[th, :3, :3]; Rca = Wf[ca, :3, :3]; Rft = Wf[an, :3, :3]
            r1 = R.rot_between(Kp - A, K2 - A); Rth2 = r1 @ Rth
            Rca_w = r1 @ Rca; F_after = A + r1 @ (F - A); K_after = K2
            r2 = R.rot_between(F_after - K_after, F2 - K_after); Rca2 = r2 @ Rca_w
            Rpar = Wf[G.parent[th], :3, :3]
            q[f, th] = R.mat_quat(Rpar.T @ Rth2); q[f, ca] = R.mat_quat(Rth2.T @ Rca2); q[f, an] = R.mat_quat(Rca2.T @ Rft)
        rep.append((side, len(segs), max(slide_before) if slide_before else 0))
    W2 = world_track(G, dict(clip, q=q, p=p))
    if verbose:
        for side, ns, sb in rep:
            an = 16 if side == 0 else 20
            st = stance_mask(W2[:, an, 1, 3], np.linalg.norm((np.roll(W2[:, an, :3, 3], -1, 0) - np.roll(W2[:, an, :3, 3], 1, 0))[:, [0, 2]], axis=1) * fps / 2, 0.03, 0.3)
            sa = np.ptp(W2[st, an, :3, 3][:, [0, 2]], axis=0).max() if st.sum() > 1 else 0
            print('  foot %s: %d stance(s), slide before %.3f m, after %.3f m; ground dy %.3f m' % ('LR'[side], ns, sb, sa, dy))
    for j in range(22):
        for f in range(1, N):
            if np.dot(q[f, j], q[f - 1, j]) < 0: q[f, j] = -q[f, j]
    return dict(clip, q=q, p=p)


def straighten_head(G, clip, verbose=True):
    """the take's subject looks a few degrees to one side the whole way: turn the neck and head (half each, about the
    vertical) so the head's mean heading matches the chest's"""
    q = clip['q'].copy(); N = len(q)
    W = world_track(G, clip)
    def yaw(Wf, j):
        f = Wf[j, :3, :3] @ G.Rq[j].T @ np.array([0, 0, 1.0]); return np.arctan2(f[0], f[2])
    off = np.mean([yaw(W[f], 5) - yaw(W[f], 3) for f in range(N)])
    def Ry(a):
        c, s = np.cos(a), np.sin(a); return np.array([[c, 0, s], [0, 1, 0], [-s, 0, c]])
    for f in range(N):
        R3 = W[f, 3, :3, :3]; R4 = Ry(-off / 2) @ W[f, 4, :3, :3]; R5 = Ry(-off) @ W[f, 5, :3, :3]
        q[f, 4] = R.mat_quat(R3.T @ R4); q[f, 5] = R.mat_quat(R4.T @ R5)
    for j in (4, 5):
        for f in range(1, N):
            if np.dot(q[f, j], q[f - 1, j]) < 0: q[f, j] = -q[f, j]
    if verbose: print('  head turned back by %.1f deg' % np.degrees(off))
    return dict(clip, q=q)


def _rx(a):
    a = np.radians(a); c, s = np.cos(a), np.sin(a); return np.array([[1, 0, 0], [0, c, -s], [0, s, c]])


def _ry(a):
    a = np.radians(a); c, s = np.cos(a), np.sin(a); return np.array([[c, 0, s], [0, 1, 0], [-s, 0, c]])


def _rz(a):
    a = np.radians(a); c, s = np.cos(a), np.sin(a); return np.array([[c, -s, 0], [s, c, 0], [0, 0, 1]])


def posture(G, clip, chest_up=4.0, neck_back=6.0, head_pitch=-1.0, protract=16.0, drop=2.0, verbose=True):
    """a held, upright carriage over the take (the clip walks along +z): the upper back straightened (chest up, turned
    back about the body's side axis at spine 2 and 3), the neck back so the head sits over the shoulders, the head
    pitched to a level gaze (mean facing head_pitch deg, + = down), and the shoulders brought forward (protract deg
    about the vertical at the clavicles) and a little down: the game skeleton's shoulder joints sit ~5 cm behind the
    spine line, so the arms hung from the back of the chest. The upper arms keep their world rotation (the swing stays
    in the walking plane)."""
    q = clip['q'].copy(); p = clip['p']; N = len(q)
    def head_down(Wf):
        f = Wf[5, :3, :3] @ G.Rq[5].T @ np.array([0, 0, 1.0]); return np.degrees(np.arcsin(-f[1]))
    for f in range(N):
        for j, a in ((2, -chest_up * 0.4), (3, -chest_up * 0.6), (4, -neck_back)):
            W = G.world(q[f], p[f]); Wj = _rx(a) @ W[j, :3, :3]
            q[f, j] = R.mat_quat(W[G.parent[j], :3, :3].T @ Wj)
        W = G.world(q[f], p[f])
        for cl, up, sg in ((6, 7, 1), (10, 11, -1)):
            Wc = _rz(sg * drop) @ _ry(sg * protract) @ W[cl, :3, :3]
            q[f, cl] = R.mat_quat(W[G.parent[cl], :3, :3].T @ Wc); q[f, up] = R.mat_quat(Wc.T @ W[up, :3, :3])
    hd = np.mean([head_down(G.world(q[f], p[f])) for f in range(N)])
    for f in range(N):
        W = G.world(q[f], p[f]); Wh = _rx(head_pitch - hd) @ W[5, :3, :3]
        q[f, 5] = R.mat_quat(W[4, :3, :3].T @ Wh)
    for j in range(22):
        for f in range(1, N):
            if np.dot(q[f, j], q[f - 1, j]) < 0: q[f, j] = -q[f, j]
    if verbose: print('  posture: chest up %.1f, neck back %.1f, head %+.1f -> %+.1f deg down, shoulders forward %.1f, down %.1f' % (chest_up, neck_back, hd, head_pitch, protract, drop))
    return dict(clip, q=q)


# the game's walk: take, seg (the part of the take used) and the carriage per take (posture())
TAKES = {
    '39_01': dict(chest_up=4.0),
    '82_12': dict(chest_up=1.5),
    '35_01': dict(chest_up=4.0),
}


def build_walk(G, path, verbose=True):
    """take -> the game's walk clip: retargeted cycle, feet planted, head straight, held carriage"""
    take = os.path.basename(path).split('.')[0]
    c = make_walk(path, G, verbose=verbose)
    c = straighten_head(G, ground_and_lock(G, c, verbose=verbose), verbose=verbose)
    return posture(G, c, verbose=verbose, **TAKES.get(take, {}))
