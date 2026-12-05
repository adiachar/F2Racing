# walk_style.py — restyle a clean mocap walk cycle (mocap_walk.make_walk + ground_and_lock): a longer stride at a
# chosen cadence, the feet placed nearer the walking line, more pelvis / shoulder turn and arm swing. The game walks its
# drivers at 1.4–1.75 m/s (PreRace) with the feet planted at the clip's own stride, so a slow stylish take (100STYLE
# "Proud": 1.05 m/s, 1.33 m) would play with short hurried steps; stretched to the game's pace it keeps its carriage.
#   stride: the in-place ankle and pelvis offsets along the walk scaled by k (the planted foot then stays put at k x the
#   speed), the pelvis lowered where a leg could not reach, the legs re-solved by two-bone IK (knee in its own plane,
#   the foot keeps its world rotation); then the feet re-planted (ground_and_lock) and the cycle retimed (cadence).
import numpy as np
import retarget_bvh as R, mocap_walk as M, posekit as K


def qlog(q):
    """(..., 4) xyzw -> rotation vectors (..., 3)"""
    q = np.where(q[..., 3:4] < 0, -q, q)
    s = np.linalg.norm(q[..., :3], axis=-1); ang = 2 * np.arctan2(s, q[..., 3])
    return q[..., :3] * (ang / np.maximum(s, 1e-12))[..., None]


def qexp(v):
    a = np.linalg.norm(v, axis=-1); ax = v / np.maximum(a, 1e-12)[..., None]
    return np.concatenate([ax * np.sin(a / 2)[..., None], np.cos(a / 2)[..., None]], -1)


def qmean(Q):
    """average rotation of a (N, 4) series (largest eigenvector of the outer-product sum)"""
    w, V = np.linalg.eigh(Q.T @ Q); m = V[:, -1]; return m if m[3] >= 0 else -m


def scale_dev(Q, k):
    """a joint's (N, 4) local rotations with their swing about the cycle's mean rotation scaled by k"""
    m = qmean(Q); d = M.qmul(np.broadcast_to(M.qinv(m), Q.shape), Q)
    return M.qmul(np.broadcast_to(m, Q.shape), qexp(qlog(d) * k))


def cyc_smooth(x, sig):
    """cyclic gaussian smoothing of a (N,) series, sig in frames"""
    N = len(x); r = int(3 * sig) + 1; k = np.exp(-0.5 * (np.arange(-r, r + 1) / sig) ** 2); k /= k.sum()
    return np.array([sum(k[i + r] * x[(f + i) % N] for i in range(-r, r + 1)) for f in range(N)])


def stretch(G, clip, k=1.2, narrow=1.0, pelvis=1.0, spine=1.0, arm=1.0, elbow=1.0, flex=1.0, heel=55.0, heel_ds=25.0, verbose=True):
    q = clip['q'].copy(); p = clip['p'].copy(); N = len(q); ps = G.pscale
    if pelvis != 1.0: q[:, 0] = scale_dev(q[:, 0], pelvis)
    if spine != 1.0:
        for j in (1, 2, 3): q[:, j] = scale_dev(q[:, j], spine)
    if arm != 1.0:
        for j in (7, 11): q[:, j] = scale_dev(q[:, j], arm)
    if elbow != 1.0:
        for j in (8, 12): q[:, j] = scale_dev(q[:, j], elbow)
    W0 = np.array([G.world(q[f], p[f]) for f in range(N)])           # in place (no travel)
    p2 = p.copy(); p2[:, 2] *= k
    legs = ((14, 15, 16, 17), (18, 19, 20, 21))
    tgt = {}; ball = {}; contact = {}
    for th, ca, an, ba in legs:
        A = W0[:, an, :3, 3].copy(); A[:, 0] *= narrow; A[:, 2] *= k; tgt[an] = A
        B = W0[:, ba, :3, 3].copy(); B[:, 0] *= narrow; B[:, 2] *= k; ball[an] = B
        cm = (A[:, 1] < A[:, 1].min() + 0.03) | (B[:, 1] < B[:, 1].min() + 0.02)
        st = int(np.argmin(cm)) if (~cm).any() else 0; run = []   # (runs shorter than 4 frames: a low swing, not a step)
        for i in list(range(st, st + N)) + [None]:
            if i is not None and cm[i % N]: run.append(i % N); continue
            if len(run) < 4: cm[run] = False
            run = []
        contact[an] = cm
    # the pelvis height from the planted legs' knees: through each stance (heel strike .. 60 %) the knee follows the
    # normal gait curve (near straight at heel strike, ~18 deg at loading response, straight again by mid-stance;
    # x flex), the pelvis exactly as high as that leg asks (in double support the lower wins); after 60 % the foot
    # rolls onto its ball (below) and the swinging leg bends as it needs
    l1, l2 = np.linalg.norm(G.t[15]), np.linalg.norm(G.t[16])
    y = np.full(N, np.inf); ub = np.full(N, np.inf); lb = np.full(N, -np.inf)
    for th, ca, an, ba in legs:
        cm = contact[an]; st = int(np.argmin(cm)); run = []
        for i in list(range(st, st + N)) + [None]:
            if i is not None and cm[i % N]: run.append(i % N); continue
            for m_, f in enumerate(run):
                sp = m_ / max(len(run), 1)
                # stance knee (deg): ~4 at heel strike, ~18 at loading response, ~4 from mid-stance, bending again in
                # pre-swing (the other foot down); the heel coming up from mid-stance, quicker in pre-swing
                kd = 4.0 + 14.0 * np.sin(np.pi * min(sp / 0.5, 1.0)) ** 2 if sp < 0.5 else 4.0 + 35.0 * max(0.0, (sp - 0.8) / 0.2) ** 2
                rl = 0.0 if sp < 0.45 else (heel_ds * (sp - 0.45) / 0.35 if sp < 0.8 else heel_ds + (heel - heel_ds) * (sp - 0.8) / 0.2)
                kap = np.radians(flex * kd)
                D = np.sqrt(l1 * l1 + l2 * l2 + 2 * l1 * l2 * np.cos(kap))
                W = G.world(q[f], p2[f]); h = W[th, :3, 3]; T = tgt[an][f]
                if rl > 0:
                    Bt = ball[an][f]; Rft = W0[f, an, :3, :3]; side = Rft @ G.Rq[an].T @ np.array([1.0, 0, 0])
                    up = 1.0 if (K.axis_angle(side, 0.1) @ (T - Bt))[1] > (T - Bt)[1] else -1.0
                    T = Bt + K.axis_angle(side, up * np.radians(rl)) @ (T - Bt)
                d = T - h; hz = d[0] ** 2 + d[2] ** 2
                v = W[0, 1, 3] + (T[1] - h[1]) + np.sqrt(max(D * D - hz, 0.0))
                if sp <= 0.45: y[f] = min(y[f], v)
                else: ub[f] = min(ub[f], v)
                if 0.45 < sp <= 0.8:
                    # terminal stance: the knee stays near straight (the pelvis no lower than that leg on a flat foot)
                    d = tgt[an][f] - h; D8 = np.sqrt(l1 * l1 + l2 * l2 + 2 * l1 * l2 * np.cos(np.radians(8.0)))
                    lb[f] = max(lb[f], W[0, 1, 3] + (tgt[an][f][1] - h[1]) + np.sqrt(max(D8 * D8 - d[0] ** 2 - d[2] ** 2, 0.0)))
            run = []
    ok = np.isfinite(y); idx = np.arange(N)
    y = np.interp(idx, idx[ok], y[ok], period=N)                    # (frames with no leg in early stance)
    y = np.minimum(cyc_smooth(np.maximum(y, lb), 1.0), ub)
    reach = 0.997 * (l1 + l2)
    drop = p2[:, 1] * ps - y
    p2[:, 1] = y / ps; roll = np.zeros(N)
    for f in range(N):
        W = G.world(q[f], p2[f])
        for th, ca, an, ba in legs:
            Ah = W[th, :3, 3]; Kp = W[ca, :3, 3]; F = W[an, :3, 3]
            pole = (W0[f, ca, :3, 3] - (W0[f, th, :3, 3] + W0[f, an, :3, 3]) / 2)
            T = tgt[an][f]; Rft = W0[f, an, :3, :3]                       # the foot keeps its world rotation ...
            if np.linalg.norm(T - Ah) > reach:
                # ... unless the leg cannot reach: the heel comes up, the foot rolling over its ball (toe-off)
                Bt = ball[an][f]; side = Rft @ G.Rq[an].T @ np.array([1.0, 0, 0])
                up = 1.0 if (K.axis_angle(side, 0.1) @ (T - Bt))[1] > (T - Bt)[1] else -1.0
                lo_, hi_ = 0.0, np.radians(55)
                for _ in range(30):
                    mid = (lo_ + hi_) / 2
                    if np.linalg.norm(Bt + K.axis_angle(side, up * mid) @ (T - Bt) - Ah) > reach: lo_ = mid
                    else: hi_ = mid
                Rr = K.axis_angle(side, up * hi_); T = Bt + Rr @ (T - Bt); Rft = Rr @ Rft; roll[f] = max(roll[f], np.degrees(hi_))
            K2, F2 = M.two_bone(Ah, T, np.linalg.norm(Kp - Ah), np.linalg.norm(F - Kp), pole)
            Rth = W[th, :3, :3]; r1 = R.rot_between(Kp - Ah, K2 - Ah); Rth2 = r1 @ Rth
            F_after = Ah + r1 @ (F - Ah); r2 = R.rot_between(F_after - K2, F2 - K2); Rca2 = r2 @ r1 @ W[ca, :3, :3]
            q[f, th] = R.mat_quat(W[G.parent[th], :3, :3].T @ Rth2); q[f, ca] = R.mat_quat(Rth2.T @ Rca2)
            q[f, an] = R.mat_quat(Rca2.T @ Rft); q[f, ba] = R.mat_quat(Rft.T @ W0[f, ba, :3, :3])   # (toes as they were)
    for j in range(22):
        for f in range(1, N):
            if np.dot(q[f, j], q[f - 1, j]) < 0: q[f, j] = -q[f, j]
    if verbose: print('  stretch x%.2f: stride %.3f -> %.3f m, pelvis moved %+.3f..%+.3f m, bob %.3f m, heel roll up to %.0f deg' % (k, clip['stride'], clip['stride'] * k, -drop.max(), -drop.min(), np.ptp(y), roll.max()))
    return dict(clip, q=q, p=p2, stride=clip['stride'] * k)


def _angle(a, b):
    return np.degrees(np.arccos(np.clip(a @ b / (np.linalg.norm(a) * np.linalg.norm(b) + 1e-12), -1, 1)))


def arms(G, clip, swing=(-12.0, 16.0), bend=(8.0, 26.0), abduct=7.0, lag=0.04, verbose=True):
    """a relaxed arm swing, as the tracked walkers have it (side_1: upper arm -9..+15 deg, elbow 4..21 deg): each arm
    swings opposite its own leg (the thigh's swing, normalised, a little later: lag of a cycle) over swing (deg from
    hanging straight down in the chest's frame, + = forward), the elbow bending from bend[0] (arm back) to bend[1] (arm
    forward), the arm held abduct deg out from the side. The hand keeps its local rotation."""
    q = clip['q'].copy(); p = clip['p']; N = len(q)
    for cl, up, lo, hd, sg, th_, kn_ in ((6, 7, 8, 9, -1, 14, 15), (10, 11, 12, 13, 1, 18, 19)):
        leg = np.zeros(N)
        for f in range(N):
            W = G.world(q[f], p[f]); d = W[kn_, :3, 3] - W[th_, :3, 3]; leg[f] = np.arctan2(d[2], -d[1])
        leg = (leg - (leg.max() + leg.min()) / 2) / max(np.ptp(leg) / 2, 1e-6)
        t = (np.arange(N) - lag * N) % N; i0 = np.floor(t).astype(int); u = t - i0
        leg = leg[i0] * (1 - u) + leg[(i0 + 1) % N] * u
        sw = -leg                                                    # -1 back .. +1 forward
        for f in range(N):
            W = G.world(q[f], p[f]); C = W[3, :3, :3] @ G.Rq[3].T
            t2 = np.radians((swing[0] + swing[1]) / 2 + sw[f] * (swing[1] - swing[0]) / 2); ps_ = np.radians(abduct)
            u2 = C @ np.array([sg * np.sin(ps_), -np.cos(ps_) * np.cos(t2), np.cos(ps_) * np.sin(t2)])
            uu = W[lo, :3, 3] - W[up, :3, 3]; fo = W[hd, :3, 3] - W[lo, :3, 3]
            r = R.rot_between(uu, u2); Wup = r @ W[up, :3, :3]; Wlo = r @ W[lo, :3, :3]; fo = r @ fo
            n = np.cross(u2, C @ np.array([0, 0, 1.0])); n = n / (np.linalg.norm(n) + 1e-12)   # elbow hinge (side axis)
            # the forearm laid along the upper arm (straight), then bent forward about the hinge
            want = np.radians(bend[0] + (bend[1] - bend[0]) * ((1 + sw[f]) / 2) ** 1.3)
            Wlo = R.rot_between(fo, u2) @ Wlo
            Wlo = K.axis_angle(n, want) @ Wlo
            q[f, up] = R.mat_quat(W[cl, :3, :3].T @ Wup); q[f, lo] = R.mat_quat(Wup.T @ Wlo)
        if verbose: print('  arm %s: swing %+.0f..%+.0f deg (opposite its leg, %.2f cycle later), elbow %.0f..%.0f deg' % ('LR'[sg > 0], swing[0], swing[1], lag, bend[0], bend[1]))
    for j in range(22):
        for f in range(1, N):
            if np.dot(q[f, j], q[f - 1, j]) < 0: q[f, j] = -q[f, j]
    return dict(clip, q=q)

def retime(clip, T, fps=30.0):
    """the cycle resampled to T seconds (cyclic: slerp between frames, the last wraps to the first)"""
    q, p = clip['q'], clip['p']; N = len(q); N2 = int(round(T * fps))
    Q = np.zeros((N2, 22, 4)); P = np.zeros((N2, 3))
    for i in range(N2):
        t = i * N / N2; f0 = int(np.floor(t)) % N; f1 = (f0 + 1) % N; u = t - np.floor(t)
        Q[i] = M.qnlerp(q[f0], q[f1], u); P[i] = p[f0] * (1 - u) + p[f1] * u
    for j in range(22):
        for f in range(1, N2):
            if np.dot(Q[f, j], Q[f - 1, j]) < 0: Q[f, j] = -Q[f, j]
    return dict(clip, q=Q, p=P, T=N2 / fps, fps=fps)


def hero(G, path, k=1.22, T=1.05, narrow=0.8, pelvis=1.25, spine=1.15, arm=1.1, elbow=1.0, flex=1.0, swing=(-11.0, 15.0), bend=(10.0, 22.0), abduct=7.0, lag=0.04, verbose=True, **post):
    """take -> the game's walk: clean cycle, feet planted, head straight, restyled (stride, swing), re-planted, held
    carriage (mocap_walk.posture), retimed"""
    c = M.make_walk(path, G, verbose=verbose)
    c = M.straighten_head(G, M.ground_and_lock(G, c, verbose=verbose), verbose=verbose)
    c = stretch(G, c, k, narrow, pelvis, spine, arm, elbow, flex, verbose=verbose)
    c = M.ground_and_lock(G, c, verbose=verbose)
    c = M.posture(G, c, verbose=verbose, **post)
    if swing: c = arms(G, c, swing, bend, abduct, lag, verbose=verbose)
    return retime(c, T)


# the game's walk (build_anim.py): 100STYLE Proud at 1.63 m per cycle in 1.067 s
HERO = dict(k=1.22, T=1.067, chest_up=8.0, head_pitch=-2.0)
