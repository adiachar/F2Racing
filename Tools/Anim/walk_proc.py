# walk_proc.py — a walk designed from how people walk (normative gait: foot rolls, hip / knee / ankle curves, pelvis bob,
# sway and turn, counter-rotating chest, relaxed arm swing), not copied from one person's capture. The feet are
# designed in the world: heel strike, the foot rolling flat, the heel lifting over the ball, toe-off, a swing with clearance
# and a heel-first landing; a foot on the ground stays exactly where it lands (no sliding). The pelvis is as high as the
# legs allow (a knee never past straight) with the loading-response dip; two-bone leg IK (posekit) then gives the knees.
#   python3 Tools/Anim/walk_proc.py [out.npz]           (numbers for the checks; the preview: walk_mesh_preview)
import sys
import numpy as np
import retarget_bvh as R, posekit as K, mocap_walk as M, walk_style as S

# the foot on the game's skeleton (metres, forward z / up y, flat foot, ankle joint at 0.095 above the ground)
YA = 0.095                    # ankle height, foot flat (the rest pose)
HEEL = np.array([-0.06, -YA])  # heel's contact, from the ankle
BALL = np.array([0.130, -YA])  # the ball of the foot (the toe joint's z), the pivot when the heel lifts
TOE = np.array([0.207, -0.080])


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
    """one foot's cycle in the world, phase p in [0, 1): 0 heel strike, ~8 % flat, ~40 % heel lifts, 60 % toe-off, swing"""
    def __init__(self, S_, hs=18.0, toeoff=55.0, flat=0.08, heel_off=0.40, to=0.60, lift=0.0, zp_frac=0.27, toe_out=7.0):
        self.S = S_; self.hs = hs; self.to_deg = toeoff; self.flat = flat; self.ho = heel_off; self.to = to; self.lift = lift
        self.zp = zp_frac * S_; self.toe_out = toe_out
        # the heel strike and toe-off poses, and the tangents (per unit phase) the swing has to meet
        self.a0 = self.stance(0.0); self.a1 = self.stance(1e-4); self.b0 = self.stance(to - 1e-4); self.b1 = self.stance(to)
        d = lambda a, b, h: (a[0] - b[0]) / h
        self.dz0 = (self.stance(0.5e-3)[0] - self.stance(0.0)[0]) / 0.5e-3; self.dy0 = (self.stance(0.5e-3)[1] - self.stance(0.0)[1]) / 0.5e-3
        self.dz1 = (self.stance(to)[0] - self.stance(to - 0.5e-3)[0]) / 0.5e-3; self.dy1 = (self.stance(to)[1] - self.stance(to - 0.5e-3)[1]) / 0.5e-3
        self.dp0 = (self.stance(0.5e-3)[2] - self.stance(0.0)[2]) / 0.5e-3; self.dp1 = (self.stance(to)[2] - self.stance(to - 0.5e-3)[2]) / 0.5e-3
        self.ic = self.stance(0.0)

    def stance(self, p):
        """(ankle z, ankle y, foot pitch deg) in stance (p < to)"""
        zp = self.zp
        if p < self.flat:                                   # heel rocker: the heel stays, the foot comes down
            u = p / self.flat; phi = self.hs * (1 - u) ** 2
            a = np.array([zp + HEEL[0], 0.0]) + rot(phi, -HEEL)
            return a[0], a[1], phi
        if p < self.ho: return zp, YA, 0.0
        u = (p - self.ho) / (self.to - self.ho); phi = -self.to_deg * u ** 1.5                     # heel lifts over the ball, quickening into toe-off (push-off)
        a = np.array([zp + BALL[0], 0.0]) + rot(phi, -BALL)
        return a[0], a[1], phi

    def at(self, p):
        """(ankle z, y, pitch deg, toe bend deg) at phase p; z relative to the cycle's own origin (the next heel strike is S on)"""
        p = p % 1.0
        if p < self.to:
            z, y, phi = self.stance(p)
            toe = min(phi, 0.0) if p >= self.ho else 0.0       # toes flat on the ground while the heel is up
            return z, y, phi, toe
        u = (p - self.to) / (1 - self.to)
        z1, y1, ph1 = self.b1; z2, y2, ph2 = self.S + self.a0[0], self.a0[1], self.a0[2]
        # z: eased from the toe-off pose to the next heel strike (velocities matched at both ends)
        zz = spline([(self.to, z1), (1.0, z2)], p, self.dz1, self.dz0)
        # y: the toe-off height, up to the swing's peak, down onto the heel strike; tangents matched
        yk = [(self.to, y1), (0.66, 0.205), (0.72, 0.232), (0.80, 0.190), (0.88, 0.135), (0.95, 0.113), (1.0, y2)]
        yy = spline(yk, p, self.dy1, self.dy0)
        pk = [(self.to, ph1), (0.66, -40.0), (0.73, -21.0), (0.80, -7.0), (0.88, 4.0), (0.95, 12.0), (1.0, ph2)]
        phi = spline(pk, p, self.dp1, self.dp0)
        toe = min(ph1, 0.0) * (1 - ease(u / 0.35))              # the toes let go of the ground
        return zz, yy, phi, toe


def design(G=None, T=32 / 30.0, stride=1.44, fps=30.0, sway=0.026, yaw=4.5, chest_yaw=6.5, obliq=3.2, pitch=3.0,
           step_w=0.088, toe_out=7.0, kmin=3.0, dip=0.006, bob_floor=0.0, ER=1, SIG=1.0, verbose=True):
    G = G or R.GameSkel(); Pz = K.Poser(G); N = int(round(T * fps)); v = stride / T
    foot = Foot(stride, toe_out=toe_out)
    l1, l2 = Pz.len[15], Pz.len[16]; Lmax = np.sqrt(l1 * l1 + l2 * l2 + 2 * l1 * l2 * np.cos(np.radians(kmin)))
    hipL = G.Pq[14] - G.Pq[0]; hipR = G.Pq[18] - G.Pq[0]
    frames = []
    for i in range(N):
        ph = i / N
        pl = ph; pr = (ph + 0.5) % 1.0
        zl, yl, phil, tl = foot.at(pl); zr, yr, phir, tr_ = foot.at(pr)
        zl_rel = zl - stride * ph; zr_rel = zr + (-stride / 2 if ph < 0.5 else stride / 2) - stride * ph
        # lateral: the feet stay at +-step_w / 2 + ... in the world (a little outward in mid swing)
        def lat(p_, sg):
            s = 0.0 if p_ < foot.to else np.sin(np.pi * (p_ - foot.to) / (1 - foot.to)) ** 2
            return sg * (step_w + 0.012 * s)
        xl = lat(pl, -1); xr = lat(pr, 1)
        px = -sway * np.cos(2 * np.pi * (ph - 0.30))               # towards the stance leg (left = -x), most at mid stance
        yaw_p = yaw * np.cos(2 * np.pi * ph)                       # left hip forward at the left heel strike
        r = obliq * np.cos(2 * np.pi * (ph - 0.30))                # swing side drops (+ = leans to its right)
        body = K.ypr(yaw_p, pitch, r)
        frames.append(dict(ph=ph, A=(np.array([xl, yl, zl_rel]), np.array([xr, yr, zr_rel])), phi=(phil, phir), toe=(tl, tr_), px=px, body=body,
                           yaw=yaw_p, r=r))
    # the pelvis height: as high as both legs reach, less the loading-response dip, smoothed
    ymax = np.zeros(N)
    for f in frames:
        ys = []
        for A, hip in zip(f['A'], (hipL, hipR)):
            h = f['body'] @ hip; d = A - np.array([f['px'] + h[0], 0, h[2] + G.Pq[0, 2]])
            ys.append(A[1] - h[1] + np.sqrt(max(Lmax ** 2 - d[0] ** 2 - d[2] ** 2, 0.0)))
        f['ymax'] = min(ys); ymax[frames.index(f)] = f['ymax']
    # cyclic smoothing and the dip
    def cs(x, sig):
        n = len(x); r = int(3 * sig) + 1; k = np.exp(-0.5 * (np.arange(-r, r + 1) / sig) ** 2); k /= k.sum()
        return np.array([sum(k[m + r] * x[(i + m) % n] for m in range(-r, r + 1)) for i in range(n)])
    # (a minimum filter first, so smoothing the cusp where the two legs swap never lifts it above what a leg reaches)
    ym = np.array([min(ymax[(i + m) % N] for m in range(-ER, ER + 1)) for i in range(N)])
    yp = cs(ym, SIG) - 0.001
    for i, f in enumerate(frames):
        p2 = (f['ph'] % 0.5)
        yp[i] -= dip * np.sin(np.pi * min(p2 / 0.2, 1.0)) ** 2 if p2 < 0.2 else 0.0
    Q = []; P = []
    for i, f in enumerate(frames):
        (Al, Ar) = f['A']; (pl, pr) = f['phi']; (tl, tr_) = f['toe']
        pel = np.array([f['px'], yp[i] - bob_floor, G.Pq[0, 2]])
        ph = f['ph']
        chest = K.ry(-(chest_yaw + yaw) * np.cos(2 * np.pi * ph)) @ K.rx(-1.0) @ K.rz(0.55 * f['r'])
        Pk = dict(pelvis=pel, body=f['body'], chest=chest)
        for nm, A, phi, tb, sg in (('L', Al, pl, tl, -1), ('R', Ar, pr, tr_, 1)):
            A = A + np.array([0, 0, 0]); frot = K.ry(sg * toe_out) @ K.rx(-phi)
            Pk['foot_' + nm] = (A + np.array([0, 0, G.Pq[0, 2]]), np.array([sg * 0.07, 0, 0.10]), frot, float(tb))
        q, p, X = Pz.solve(Pk); Q.append(q); P.append(p)
    Q = np.array(Q)
    for j in range(22):
        for f in range(1, N):
            if np.dot(Q[f, j], Q[f - 1, j]) < 0: Q[f, j] = -Q[f, j]
    clip = dict(q=Q, p=np.array(P), fps=fps, T=T, stride=stride)
    if verbose: print('walk: %d frames @%g, cycle %.3f s (%.0f steps/min), stride %.2f m, speed %.2f m/s, pelvis bob %.3f m' % (N, fps, T, 120 / T, stride, v, np.ptp(yp)))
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


def finish(G, clip, chest_up=4.0, head_pitch=-2.0, arms=True, swing=(-12.0, 18.0), bend=(10.0, 28.0), abduct=6.0, lag=0.04, verbose=True):
    """posture (upper back, head level, shoulders forward) and the relaxed arm swing"""
    c = M.posture(G, clip, chest_up=chest_up, neck_back=0.0, head_pitch=head_pitch, verbose=verbose)
    if arms: c = S.arms(G, c, swing, bend, abduct, lag, verbose=verbose)
    return c


if __name__ == '__main__':
    G = R.GameSkel(); c = design(G); np.set_printoptions(precision=0, suppress=True, linewidth=200)
    cv = curves(G, c); print('hip  ', cv[:, 0].round()); print('knee ', cv[:, 1].round())
    c = finish(G, c)
    if len(sys.argv) > 1: np.savez(sys.argv[1], q=c['q'], p=c['p'], fps=c['fps'], T=c['T'], stride=c['stride'])
