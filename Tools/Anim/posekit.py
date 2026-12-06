# posekit.py — hand-keyed poses on the game's 22-joint skeleton (People.cs; the People2 Driver's bone lengths), by
# targets: the pelvis (position, body rotation), the chest bend, the head, hands and ankles placed in the world (metres)
# with two-bone IK and pole hints, feet turned as asked. solve() returns the clip's local rotations and pelvis position,
# the same data retarget_bvh / anim.bytes use. Keys are interpolated as targets (Catmull-Rom), not as rotations, so
# hands and feet stay where they are put between keys.
import numpy as np
import retarget_bvh as R
from mocap_walk import two_bone
from qskel import quat_mat

ARM = {'L': (6, 7, 8, 9), 'R': (10, 11, 12, 13)}
LEG = {'L': (14, 15, 16, 17), 'R': (18, 19, 20, 21)}


def nz(v): return v / (np.linalg.norm(v) + 1e-12)


def rx(a):
    a = np.radians(a); c, s = np.cos(a), np.sin(a); return np.array([[1, 0, 0], [0, c, -s], [0, s, c]])


def ry(a):
    a = np.radians(a); c, s = np.cos(a), np.sin(a); return np.array([[c, 0, s], [0, 1, 0], [-s, 0, c]])


def rz(a):
    a = np.radians(a); c, s = np.cos(a), np.sin(a); return np.array([[c, -s, 0], [s, c, 0], [0, 0, 1]])


def ypr(y, p=0.0, r=0.0):
    """body rotation: yaw about up (+ = turn right), then pitch about the body's side axis (+ = lean forward), then
    roll about its forward axis (+ = lean to its right)"""
    return ry(y) @ rx(p) @ rz(-r)


class Poser:
    def __init__(self, G=None):
        self.G = G or R.GameSkel()
        self.L0 = [quat_mat(q) for q in self.G.q]       # rest local rotations
        self.R0 = self.G.Rq                              # rest world rotations
        self.t = self.G.t.copy()
        self.len = {j: np.linalg.norm(self.t[j]) for j in range(22)}

    def twist_of(self, Wlo, Whd, hd):
        """the hand's turn about the forearm's axis (rad) from a straight wrist on this forearm"""
        Rr = (Wlo @ self.L0[hd]).T @ Whd                      # the hand in its straight-wrist frame
        a = self.L0[hd].T @ np.array([0, 1.0, 0])             # the forearm's axis in that frame
        q = R.mat_quat(Rr)                                    # x, y, z, w
        if q[3] < 0: q = -q                                   # (the short way round)
        return 2 * np.arctan2(q[:3] @ a, q[3])

    def wrist_bend(self, Wlo, Whd, hd):
        """the wrist's bend (deg) after the twist: the angle between the hand's and the straight wrist's axes"""
        a = (Wlo @ self.L0[hd]) @ np.array([0, 1.0, 0]); b = Whd @ np.array([0, 1.0, 0])
        return np.degrees(np.arccos(np.clip(a @ b, -1, 1)))

    def solve(self, P):
        """P: dict
             pelvis (3,) m, body (3x3, ypr) | chest (3x3, relative to the body; spread over spine 1-3) |
             head (3x3, relative to the chest; 35 % at the neck) |
             hand_L/R: (wrist target, pole, hand rot (3x3, world, applied to the rest) or None, weight 0..1) |
             foot_L/R: (ankle target, pole (knee), foot rot (3x3 world, applied to the rest), toe bend deg) |
             clav_L/R: (3x3 relative to the chest) ;   returns q (22,4) local quats xyzw, p (3,) clip units, X (22,3)"""
        G = self.G; par = G.parent; W = [None] * 22; X = np.zeros((22, 3))
        body = P.get('body', np.eye(3)); chest = P.get('chest', np.eye(3)); head = P.get('head', np.eye(3))
        X[0] = P['pelvis']; W[0] = body @ self.R0[0]

        def place(j):
            X[j] = X[par[j]] + W[par[j]] @ self.t[j]
        # spine: the chest bend spread 30 / 35 / 35 %
        ang, ax = rot_axis_angle(chest); acc = 0.0
        for j, k in ((1, 0.30), (2, 0.35), (3, 0.35)):
            acc += k; W[j] = body @ axis_angle(ax, ang * acc) @ self.R0[j]; place(j)
        C = body @ chest
        ha, hx = rot_axis_angle(head)
        W[4] = C @ axis_angle(hx, ha * 0.35) @ self.R0[4]; place(4)
        W[5] = C @ head @ self.R0[5]; place(5)
        for s, (cl, up, lo, hd) in ARM.items():
            W[cl] = C @ P.get('clav_' + s, np.eye(3)) @ self.R0[cl]; place(cl)
            W[up] = C @ self.R0[up]; place(up)
            h = P.get('hand_' + s)
            if h is not None:
                tgt, pole, hrot, w = (list(h) + [None, 1.0])[:4] if len(h) < 4 else h[:4]
                twist = len(h) > 4 and h[4]
                rest_wrist = X[up] + W[up] @ (self.t[lo] + self.L0[lo] @ self.t[hd])
                tgt = rest_wrist + (np.asarray(tgt, float) - rest_wrist) * (1.0 if w is None else w)
                e, wpos = two_bone(X[up], tgt, self.len[lo], self.len[hd], np.asarray(pole, float))
                W[up] = rot_between(W[up] @ self.t[lo], e - X[up]) @ W[up]
                place(lo); W[lo] = W[up] @ self.L0[lo]
                W[lo] = rot_between(W[lo] @ self.t[hd], wpos - X[lo]) @ W[lo]
                place(hd); W[hd] = (hrot @ self.R0[hd]) if hrot is not None else W[lo] @ self.L0[hd]
                if hrot is not None and twist:
                    # the forearm turns about its own axis with the hand (pronation / supination, up to TwistMax): the
                    # wrist then only bends, as a wrist does (the hand's rotation is kept exactly)
                    phi = self.twist_of(W[lo], W[hd], hd)
                    W[lo] = W[lo] @ axis_angle(np.array([0, 1.0, 0]), float(np.clip(phi, -TwistMax, TwistMax)))
            else:
                place(lo); W[lo] = W[up] @ self.L0[lo]; place(hd); W[hd] = W[lo] @ self.L0[hd]
        for s, (th, ca, an, ba) in LEG.items():
            W[th] = body @ self.R0[th]; place(th)
            tgt, pole, frot, toe = P['foot_' + s]
            k, a = two_bone(X[th], np.asarray(tgt, float), self.len[ca], self.len[an], np.asarray(pole, float))
            W[th] = rot_between(W[th] @ self.t[ca], k - X[th]) @ W[th]
            place(ca); W[ca] = W[th] @ self.L0[ca]
            W[ca] = rot_between(W[ca] @ self.t[an], a - X[ca]) @ W[ca]
            place(an); W[an] = frot @ self.R0[an]
            place(ba); side = W[an] @ np.array([1.0, 0, 0])
            W[ba] = axis_angle(side, np.radians(toe)) @ W[an] @ self.L0[ba]
        q = np.zeros((22, 4))
        for j in range(22):
            q[j] = R.mat_quat(W[j] if par[j] < 0 else W[par[j]].T @ W[j])
        return q, X[0] / G.pscale, X


TwistMax = np.radians(100.0)   # the forearm's turn either way from its IK roll (posekit hand tuples with twist=True)


def rot_between(a, b): return R.rot_between(a, b)


def rot_axis_angle(M):
    ang = np.arccos(np.clip((np.trace(M) - 1) / 2, -1, 1))
    if ang < 1e-6: return 0.0, np.array([1.0, 0, 0])
    ax = np.array([M[2, 1] - M[1, 2], M[0, 2] - M[2, 0], M[1, 0] - M[0, 1]]); return ang, nz(ax)


def axis_angle(ax, a):
    ax = nz(ax); K = np.array([[0, -ax[2], ax[1]], [ax[2], 0, -ax[0]], [-ax[1], ax[0], 0]])
    return np.eye(3) + np.sin(a) * K + (1 - np.cos(a)) * K @ K


# ---------------------------------------------------------------- keys
def catmull(keys, t):
    """keys: [(time, value array)], value at t (clamped ends, Catmull-Rom between)"""
    ts = [k[0] for k in keys]
    if t <= ts[0]: return np.asarray(keys[0][1], float)
    if t >= ts[-1]: return np.asarray(keys[-1][1], float)
    i = max(k for k in range(len(ts) - 1) if ts[k] <= t)
    t0, t1 = ts[i], ts[i + 1]; u = (t - t0) / (t1 - t0)
    p0 = np.asarray(keys[max(i - 1, 0)][1], float); p1 = np.asarray(keys[i][1], float)
    p2 = np.asarray(keys[i + 1][1], float); p3 = np.asarray(keys[min(i + 2, len(keys) - 1)][1], float)
    # (non-uniform key spacing: tangents scaled by the neighbouring intervals; zero at the ends = ease in / out)
    d1 = (p2 - p0) / max(ts[min(i + 1, len(ts) - 1)] - ts[max(i - 1, 0)], 1e-6) * (t1 - t0) if i > 0 else np.zeros_like(p1)
    d2 = (p3 - p1) / max(ts[min(i + 2, len(ts) - 1)] - ts[i], 1e-6) * (t1 - t0) if i + 2 < len(keys) else np.zeros_like(p1)
    h00 = 2 * u ** 3 - 3 * u ** 2 + 1; h10 = u ** 3 - 2 * u ** 2 + u; h01 = -2 * u ** 3 + 3 * u ** 2; h11 = u ** 3 - u ** 2
    return h00 * p1 + h10 * d1 + h01 * p2 + h11 * d2
