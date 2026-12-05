# walk_proc.py — a walk designed from how people walk (normative gait: foot rolls, hip / knee / ankle curves, pelvis bob,
# sway and turn, counter-rotating chest, loose arm swing), not copied from one person's capture. The feet are designed in
# the world: heel strike, the foot rolling flat, the heel lifting over the ball, toe-off, a swing with clearance and a
# heel-first landing; a foot on the ground stays exactly where it lands (no sliding). The pelvis is as high as the legs allow
# (a knee never past straight) with the loading-response dip; two-bone leg IK (posekit) then gives the knees.
# v2 (Adi: "legs feel wide", "robotic", "hands: perfect stops, not bending"):
#   * narrow track (feet ~12 cm apart, knees follow the toes, no outward bulge in the swing)
#   * TWO strides in one clip (4 steps) and every step a little different (length, heel strike angle, push-off, toe-out,
#     width, clearance), a slow drift in the sway / turn, pelvis surging forward and back, tilt, chest and head nodding at
#     step rate: nothing repeats exactly inside a stride
#   * arms: the shoulder swings, the elbow reverses LATER, the wrist later still (a loose, damped hand driven by the
#     forearm: it bends back as the arm accelerates and flicks on as it slows), no two moments where everything stops at once
#   python3 Tools/Anim/walk_proc.py [out.npz]           (numbers for the checks; the preview: walk_ortho.py)
import sys
import numpy as np
import retarget_bvh as R, posekit as K, mocap_walk as M

# the foot on the game's skeleton (metres, forward z / up y, flat foot, ankle joint at 0.095 above the ground)
YA = 0.095                    # ankle height, foot flat (the rest pose)
HEEL = np.array([-0.06, -YA])  # heel's contact, from the ankle
BALL = np.array([0.130, -YA])  # the ball of the foot (the toe joint's z), the pivot when the heel lifts
KEY1 = (0.65, 0.225)           # the first swing key (phase, ankle height): the ankle keeps rising fast out of toe-off
LIFT_OFF = 0.026              # m: the foot peeling off the ground in the last stretch before toe-off


def rot(phi, v):
    """a (z, y) vector turned toes-up by phi degrees"""
    c, s = np.cos(np.radians(phi)), np.sin(np.radians(phi)); return np.array([v[0] * c - v[1] * s, v[0] * s + v[1] * c])


def ease(u): u = np.clip(u, 0, 1); return u * u * (3 - 2 * u)


def spline(keys, p, d0=None, d1=None):
    """Catmull-Rom through (p, value) keys, optional end tangents (per unit p)"""
    ps = [k[0] for k in keys]; vs = [k[1] for k in keys]; n = len(keys)
    i = max(m for m in range(n - 1) if ps[m] <= p) if p < ps[-1] else n - 2
    h = ps[i + 1] - ps[i]; u = (p - ps[i]) / h
    def tan(m):
        if m == 0: return d0 if d0 is not None else (vs[1] - vs[0]) / (ps[1] - ps[0])
        if m == n - 1: return d1 if d1 is not None else (vs[-1] - vs[-2]) / (ps[-1] - ps[-2])
        return (vs[m + 1] - vs[m - 1]) / (ps[m + 1] - ps[m - 1])
    m0, m1 = tan(i), tan(i + 1)
    return (2 * u ** 3 - 3 * u ** 2 + 1) * vs[i] + (u ** 3 - 2 * u ** 2 + u) * h * m0 + (-2 * u ** 3 + 3 * u ** 2) * vs[i + 1] + (u ** 3 - u ** 2) * h * m1


class Foot:
    """one foot's cycle in the world, phase p in [0, 1): 0 heel strike at world z = zp, ~8 % flat, ~40 % heel lifts, ~60 % toe-off, swing
    to the NEXT placement of the same foot (nxt: its Foot); this foot's own heel strike angle, push-off, clearance, toe-out, width"""
    def __init__(self, zp, hs=18.0, toeoff=55.0, flat=0.08, heel_off=0.40, to=0.60, lift=1.0, toe_out=7.0, w=0.058):
        self.hs = hs; self.to_deg = toeoff; self.flat = flat; self.ho = heel_off; self.to = to; self.lift = lift
        self.zp = zp; self.toe_out = toe_out; self.w = w
        e = 0.5e-3
        self.a0 = self.stance(0.0); self.b1 = self.stance(to)
        self.dz0 = (self.stance(e)[0] - self.stance(0.0)[0]) / e; self.dy0 = (self.stance(e)[1] - self.stance(0.0)[1]) / e
        self.dp0 = (self.stance(e)[2] - self.stance(0.0)[2]) / e
        self.dz1 = (self.stance(to)[0] - self.stance(to - e)[0]) / e; self.dy1 = (self.stance(to)[1] - self.stance(to - e)[1]) / e
        self.dp1 = (self.stance(to)[2] - self.stance(to - e)[2]) / e

    def stance(self, p):
        """(ankle z, ankle y, foot pitch deg) in stance (p < to)"""
        zp = self.zp
        if p < self.flat:                                   # heel rocker: the heel stays, the foot comes down
            u = p / self.flat; phi = self.hs * (1 - u) ** 2
            a = np.array([zp + HEEL[0], 0.0]) + rot(phi, -HEEL)
            return a[0], a[1], phi
        if p < self.ho: return zp, YA, 0.0
        u = (p - self.ho) / (self.to - self.ho); phi = -self.to_deg * u ** 1.5                     # heel lifts over the ball, quickening into toe-off
        a = np.array([zp + BALL[0], 0.0]) + rot(phi, -BALL)
        # (a rigid foot turning about the ball stops rising near 54 deg: the last stretch before toe-off the leg lifts the foot off
        # the ground, so the ankle keeps its upward speed into the swing and the knee does not stall and then snap)
        return a[0], a[1] + LIFT_OFF * np.clip((p - 0.46) / (self.to - 0.46), 0, 1) ** 2, phi

    def at(self, p, nxt):
        """(ankle z, y, pitch deg, toe bend deg, lateral width, toe-out deg) at phase p"""
        p = p % 1.0
        if p < self.to:
            z, y, phi = self.stance(p)
            toe = min(phi, 0.0) if p >= self.ho else 0.0       # toes flat on the ground while the heel is up
            return z, y, phi, toe, self.w, self.toe_out
        u = (p - self.to) / (1 - self.to)
        z1, y1, ph1 = self.b1; z2, y2, ph2 = nxt.a0
        zz = spline([(self.to, z1), (1.0, z2)], p, self.dz1, nxt.dz0)
        L = self.lift                                           # the clearance of this swing (a little different every step)
        yk = [(self.to, y1), (KEY1[0], YA + L * (KEY1[1] - YA)), (0.72, YA + L * (0.232 - YA)), (0.80, YA + L * (0.190 - YA)),
              (0.88, YA + L * (0.135 - YA)), (0.95, 0.113), (1.0, y2)]
        yy = spline(yk, p, self.dy1, nxt.dy0)
        pk = [(self.to, ph1), (0.66, -40.0), (0.73, -21.0), (0.80, -7.0), (0.88, 4.0), (0.95, 12.0), (1.0, ph2)]
        phi = spline(pk, p, self.dp1, nxt.dp0)
        toe = min(ph1, 0.0) * (1 - ease(u / 0.35))              # the toes let go of the ground
        s = ease(u)
        return zz, yy, phi, toe, self.w + (nxt.w - self.w) * s + 0.006 * np.sin(np.pi * u) ** 2, self.toe_out + (nxt.toe_out - self.toe_out) * s


# four steps = two strides; step k is the heel strike at time k * T / 2 of foot k % 2 (0 left, 1 right); every step its own
STEP = np.array([1.020, 0.982, 0.992, 1.006])            # step lengths (x the mean step)
HS = [18.0, 16.0, 19.0, 17.0]                            # heel strike angle of the foot
TOE_DEG = [55.0, 52.0, 57.0, 54.0]                       # push-off roll of the foot
LIFT = [1.00, 0.94, 1.04, 0.98]                          # swing clearance
TOE_OUT = [7.0, 6.0, 5.5, 8.0]                           # foot turn-out (deg)
WID = [1.00, 1.05, 0.96, 1.03]                           # track width (x step_w)
HO = [0.400, 0.420, 0.390, 0.410]                        # heel-off phase
TO = [0.600, 0.595, 0.605, 0.598]                        # toe-off phase


def design(G=None, T=32 / 30.0, stride=1.44, fps=30.0, sway=0.026, yaw=4.5, chest_yaw=6.5, obliq=3.2, pitch=3.0,
           step_w=0.058, kmin=3.0, dip=0.006, surge=0.008, ER=1, SIG=1.0, verbose=True):
    G = G or R.GameSkel(); Pz = K.Poser(G); NC = int(round(T * fps)); N = 2 * NC; T2 = 2 * T
    steps = STEP * stride / 2.0; total = float(steps.sum()); v = total / T2
    Z = np.zeros(4); Z[0] = 0.27 * stride
    for k in range(1, 4): Z[k] = Z[k - 1] + steps[k]
    plc = lambda k: Z[k % 4] + total * (k // 4)
    feet = {}
    def F(k):
        if k not in feet:
            i = k % 4; feet[k] = Foot(plc(k), HS[i], TOE_DEG[i], 0.08, HO[i], TO[i], LIFT[i], TOE_OUT[i], step_w * WID[i])
        return feet[k]
    l1, l2 = Pz.len[15], Pz.len[16]; Lmax = np.sqrt(l1 * l1 + l2 * l2 + 2 * l1 * l2 * np.cos(np.radians(kmin)))
    hipL = G.Pq[14] - G.Pq[0]; hipR = G.Pq[18] - G.Pq[0]; z0 = G.Pq[0, 2]
    frames = []
    for i in range(N):
        c = i / float(NC); t = c * T; u = i / float(N)                        # c: cycles (0..2), u: the clip
        mod = 1.0 + 0.07 * np.sin(2 * np.pi * u + 0.6)                         # the sway and turn drift slowly over the two strides
        A = []; phi = []; toe = []; wid = []; tout = []
        for s in (0, 1):
            m = int(np.floor(c - 0.5 * s)); k = s + 2 * m
            zf, yf, ph_, tb, w_, to_ = F(k).at(c - k / 2.0, F(k + 2))
            sg = -1 if s == 0 else 1
            A.append(np.array([sg * w_, yf, zf - v * t])); phi.append(ph_); toe.append(tb); wid.append(w_); tout.append(to_)
        px = -sway * mod * np.cos(2 * np.pi * (c - 0.30))                      # towards the stance leg (left = -x), most at mid stance
        pz = surge * np.sin(4 * np.pi * c)                                     # the pelvis surges forward in double support, slows over the stance leg
        yaw_p = yaw * mod * np.cos(2 * np.pi * c)                              # left hip forward at the left heel strike
        r = obliq * mod * np.cos(2 * np.pi * (c - 0.30))                       # swing side drops (+ = leans to its right)
        body = K.ypr(yaw_p, pitch + 1.4 * np.cos(4 * np.pi * (c - 0.06)), r)
        frames.append(dict(c=c, A=A, phi=phi, toe=toe, tout=tout, px=px, pz=pz, body=body, yaw=yaw_p, r=r, mod=mod))
    # the pelvis height: as high as both legs reach, less the loading-response dip, smoothed
    ymax = np.zeros(N)
    for i, f in enumerate(frames):
        ys = []
        for Ai, hip in zip(f['A'], (hipL, hipR)):
            h = f['body'] @ hip; d = Ai - np.array([f['px'] + h[0], 0, f['pz'] + h[2]])
            ys.append(Ai[1] - h[1] + np.sqrt(max(Lmax ** 2 - d[0] ** 2 - d[2] ** 2, 0.0)))
        ymax[i] = min(ys)
    def cs(x, sig):
        n = len(x); r_ = int(3 * sig) + 1; k = np.exp(-0.5 * (np.arange(-r_, r_ + 1) / sig) ** 2); k /= k.sum()
        return np.array([sum(k[m + r_] * x[(i + m) % n] for m in range(-r_, r_ + 1)) for i in range(n)])
    # (a minimum filter first, so smoothing the cusp where the two legs swap never lifts it above what a leg reaches)
    ym = np.array([min(ymax[(i + m) % N] for m in range(-ER, ER + 1)) for i in range(N)])
    yp = cs(ym, SIG) - 0.001
    for i, f in enumerate(frames):
        p2 = f['c'] % 0.5
        if p2 < 0.2: yp[i] -= dip * np.sin(np.pi * p2 / 0.2) ** 2
    Q = []; P = []
    for i, f in enumerate(frames):
        c = f['c']; mod = f['mod']
        pel = np.array([f['px'], yp[i], z0 + f['pz']])
        chest = K.ry(-(chest_yaw + yaw) * mod * np.cos(2 * np.pi * c)) @ K.rx(-1.0 + 1.3 * np.cos(4 * np.pi * (c - 0.12))) @ K.rz(0.55 * f['r'])
        head = K.ry(0.8 * chest_yaw * mod * np.cos(2 * np.pi * c)) @ K.rx(1.0 * np.cos(4 * np.pi * (c - 0.30))) @ K.rz(-0.2 * f['r'])
        Pk = dict(pelvis=pel, body=f['body'], chest=chest, head=head)
        for nm, s, sg in (('L', 0, -1), ('R', 1, 1)):
            to_ = f['tout'][s]; th = np.radians(to_ + 2.0)
            frot = K.ry(sg * to_) @ K.rx(-f['phi'][s])
            Pk['foot_' + nm] = (f['A'][s] + np.array([0, 0, z0]), np.array([sg * np.sin(th) * 0.10, 0, np.cos(th) * 0.10]), frot, float(f['toe'][s]))
        q, p, X = Pz.solve(Pk); Q.append(q); P.append(p)
    Q = np.array(Q)
    for j in range(22):
        for f in range(1, N):
            if np.dot(Q[f, j], Q[f - 1, j]) < 0: Q[f, j] = -Q[f, j]
    clip = dict(q=Q, p=np.array(P), fps=fps, T=T2, stride=total)
    if verbose: print('walk: %d frames @%g, two strides in %.3f s (%.0f steps/min), %.2f m, speed %.2f m/s, pelvis bob %.3f m' % (N, fps, T2, 120 / T, total, v, np.ptp(yp)))
    return clip


def curves(G, clip):
    """hip / knee / ankle-ish angles per frame (deg) for the left leg, to compare with normal gait"""
    out = []
    for f in range(len(clip['q'])):
        W = G.world(clip['q'][f], clip['p'][f]); P = W[:, :3, 3]
        th = P[15] - P[14]; sh = P[16] - P[15]
        hip = np.degrees(np.arctan2(th[2], -th[1]))                      # + = thigh forward
        shin = np.degrees(np.arctan2(sh[2], -sh[1]))
        knee = np.degrees(np.arccos(np.clip(th @ sh / np.linalg.norm(th) / np.linalg.norm(sh), -1, 1)))
        out.append((hip, knee, shin))
    return np.array(out)


def loose_hand(theta, T2, f0=1.5, zeta=0.30, bias=6.0, gain=1.0):
    """the wrist as a loose, damped hinge hanging off the forearm (periodic steady state, exact in the frequency domain):
    alpha'' + 2 zeta w alpha' + w^2 (alpha - bias) = -theta''   (theta: the forearm's own swing, deg, N samples of the loop of
    T2 s; alpha: the hand's bend relative to the forearm, deg, + = curling on forward). It lags the arm and overshoots a
    little, so the hand flicks instead of stopping with the arm."""
    N = len(theta); th = np.fft.rfft(theta); k = np.arange(len(th)); wk = 2 * np.pi * k / T2; wn = 2 * np.pi * f0
    H = wk ** 2 / (wn ** 2 - wk ** 2 + 2j * zeta * wn * wk)
    H[0] = 0.0
    return bias + gain * np.fft.irfft(th * H, N)


def arms(G, clip, swing=(-13.0, 15.0), elbow=(12.0, 27.0), abduct=(14.0, 15.0), fore_abduct=(6.0, 8.0), amp=(1.0, 0.9), lag=(0.04, 0.07), elb_lag=0.07,
         hand_f=1.5, hand_zeta=0.40, hand_gain=0.45, bias=(-1.0, -1.0), radial=16.0, verbose=True):
    """a loose arm swing: each arm swings opposite its own leg (the swing as a sum of the stride rate and a little of twice it,
    the dominant right arm bigger; amplitude drifts slowly); the elbow flexes more as the arm comes forward and reverses LATER
    than the shoulder; the wrist is a damped hinge driven by the forearm (loose_hand) with a small turn of the forearm about
    its own length. Angles about the chest's side axis, + = forward."""
    q = clip['q'].copy(); p = clip['p']; N = len(q); NC = N // 2; T2 = clip['T']; ii = np.arange(N); c = ii / float(NC); u = ii / float(N)
    info = []
    for s, (cl, up, lo, hd, sg) in enumerate(((6, 7, 8, 9, -1), (10, 11, 12, 13, 1))):
        x = c - lag[s] - (0.5 if sg < 0 else 0.0)                       # the left arm swings forward with the right leg
        am = amp[s] * (1.0 + 0.07 * np.sin(np.pi * c + (0.9 if s else 2.4)))   # slow drift of the amplitude (period two strides)
        mid = (swing[0] + swing[1]) / 2; half = (swing[1] - swing[0]) / 2
        sh = mid + am * half * (np.cos(2 * np.pi * x) + 0.10 * np.cos(4 * np.pi * x - 0.9))     # shoulder, + forward
        xe = x - elb_lag
        e = elbow[0] + (elbow[1] - elbow[0]) * ((1 + np.cos(2 * np.pi * xe) + 0.12 * np.cos(4 * np.pi * xe + 0.5)) / 2.0) ** 1.15 * am   # elbow flexion
        ab = abduct[s] - 2.4 * np.cos(2 * np.pi * x)                    # the UPPER arm swings out a little going back, across going forward
        abf = fore_abduct[s] - 2.4 * np.cos(2 * np.pi * x)              # the FOREARM hangs closer to the body (as in v2): the elbow turns it back in
        pron = 7.0 * np.cos(2 * np.pi * (x - 0.18)) * am               # the forearm turns about its length
        al = loose_hand(sh + e, T2, hand_f, hand_zeta, bias[s], hand_gain)
        for f in range(N):
            W = G.world(q[f], p[f]); C = W[3, :3, :3] @ G.Rq[3].T
            t2 = np.radians(sh[f]); ps_ = np.radians(ab[f])
            u2 = C @ np.array([sg * np.sin(ps_), -np.cos(ps_) * np.cos(t2), np.cos(ps_) * np.sin(t2)])
            uu = W[lo, :3, 3] - W[up, :3, 3]; fo = W[hd, :3, 3] - W[lo, :3, 3]
            r = R.rot_between(uu, u2); Wup = r @ W[up, :3, :3]; Wlo = r @ W[lo, :3, :3]; fo = r @ fo
            pf = np.radians(abf[f])
            u2f = C @ np.array([sg * np.sin(pf), -np.cos(pf) * np.cos(t2), np.cos(pf) * np.sin(t2)])   # the forearm's own straight line (closer to the body)
            n = np.cross(u2f, C @ np.array([0, 0, 1.0])); n = n / (np.linalg.norm(n) + 1e-12)   # elbow hinge (side axis)
            Wlo = R.rot_between(fo, u2f) @ Wlo                           # the forearm laid along its straight line ...
            Rb = K.axis_angle(n, np.radians(e[f])); Wlo = Rb @ Wlo       # ... then bent forward about the hinge
            fdir = Rb @ u2f
            Wlo = K.axis_angle(fdir, np.radians(sg * pron[f])) @ Wlo     # forearm turn
            L0h = G.Rq[lo].T @ G.Rq[hd]                                  # the hand straight on the forearm (rest)
            Whand = K.axis_angle(n, np.radians(al[f])) @ Wlo @ L0h        # the wrist: bent about the side axis, by the loose hand
            # the glove mesh's hand is already curled ~22 deg to the palm side (towards the thigh when the arm hangs): hang the hand
            # straighter along the arm (turn it about the chest's forward axis so the fingers point down, not inwards at the thigh)
            if radial: Whand = K.axis_angle(C @ np.array([0, 0, 1.0]), np.radians(sg * radial)) @ Whand
            q[f, up] = R.mat_quat(W[cl, :3, :3].T @ Wup); q[f, lo] = R.mat_quat(Wup.T @ Wlo); q[f, hd] = R.mat_quat(Wlo.T @ Whand)
        info.append((sh.min(), sh.max(), e.min(), e.max(), al.min(), al.max()))
        if verbose: print('  arm %s: shoulder %+.0f..%+.0f, elbow %.0f..%.0f, wrist %+.0f..%+.0f deg' % ('LR'[s], *info[-1]))
    for j in range(22):
        for f in range(1, N):
            if np.dot(q[f, j], q[f - 1, j]) < 0: q[f, j] = -q[f, j]
    return dict(clip, q=q)


def finish(G, clip, chest_up=4.0, head_pitch=-2.0, verbose=True, **arm):
    """posture (upper back, head level, shoulders forward) and the loose arm swing"""
    c = M.posture(G, clip, chest_up=chest_up, neck_back=0.0, head_pitch=head_pitch, verbose=verbose)
    return arms(G, c, verbose=verbose, **arm)


if __name__ == '__main__':
    G = R.GameSkel(); c = design(G); np.set_printoptions(precision=0, suppress=True, linewidth=250)
    cv = curves(G, c); print('hip  ', cv[:, 0].round()); print('knee ', cv[:, 1].round())
    c = finish(G, c)
    if len(sys.argv) > 1: np.savez(sys.argv[1], q=c['q'], p=c['p'], fps=c['fps'], T=c['T'], stride=c['stride'])
