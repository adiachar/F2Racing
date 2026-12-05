# retarget_bvh.py — CMU mocap (bvh.py, Unity space) onto the game's 22-joint skeleton (People.cs; the rest pose of the
# People2 "Driver"), the way Tools/People2/retarget.py does it for Mixamo: the source's limbs are turned (minimal
# rotations, parents first) so every limb bone points the way the game skeleton's does at rest (its T-pose); each frame's
# world rotation delta from that re-posed rest is put on the game skeleton's rest, then made local. Pelvis position
# scaled by the hip-to-ankle height ratio.
import os, sys, struct
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, '..', 'People2'))
from qskel import QSkel, fk, quat_mat  # noqa: E402
ROOT = os.path.join(HERE, '..', '..')

CMU = ['Hips', 'LowerBack', 'Spine', 'Spine1', 'Neck1', 'Head',
       'LeftShoulder', 'LeftArm', 'LeftForeArm', 'LeftHand', 'RightShoulder', 'RightArm', 'RightForeArm', 'RightHand',
       'LeftUpLeg', 'LeftLeg', 'LeftFoot', 'LeftToeBase', 'RightUpLeg', 'RightLeg', 'RightFoot', 'RightToeBase']
# limb joints re-posed to the game's directions: game joint -> (source child, game child)
# Only the arms and legs are re-posed (the rest T-poses differ there a little: the source's arms ~8 deg down); the
# clavicles, hands and feet differ by where the joints sit, not by pose (both stand flat-footed): left as they are, or a
# flat foot would come out toe-up.
LIMB = [(7, 'LeftForeArm', 8), (8, 'LeftHand', 9), (11, 'RightForeArm', 12), (12, 'RightHand', 13),
        (14, 'LeftLeg', 15), (15, 'LeftFoot', 16), (18, 'RightLeg', 19), (19, 'RightFoot', 20)]


def nz(v): return v / (np.linalg.norm(v) + 1e-12)


def rot_between(a, b):
    a = nz(a); b = nz(b); v = np.cross(a, b); c = float(a @ b)
    if c < -0.9999:
        ax = nz(np.cross(a, [1, 0, 0]) if abs(a[0]) < 0.9 else np.cross(a, [0, 1, 0]))
        return 2 * np.outer(ax, ax) - np.eye(3)
    K = np.array([[0, -v[2], v[1]], [v[2], 0, -v[0]], [-v[1], v[0], 0]])
    return np.eye(3) + K + K @ K / (1 + c)


def mat_quat(m):
    """3x3 -> (x, y, z, w)"""
    t = np.trace(m)
    if t > 0:
        s = np.sqrt(t + 1.0) * 2; w = 0.25 * s; x = (m[2, 1] - m[1, 2]) / s; y = (m[0, 2] - m[2, 0]) / s; z = (m[1, 0] - m[0, 1]) / s
    elif m[0, 0] > m[1, 1] and m[0, 0] > m[2, 2]:
        s = np.sqrt(1.0 + m[0, 0] - m[1, 1] - m[2, 2]) * 2; w = (m[2, 1] - m[1, 2]) / s; x = 0.25 * s; y = (m[0, 1] + m[1, 0]) / s; z = (m[0, 2] + m[2, 0]) / s
    elif m[1, 1] > m[2, 2]:
        s = np.sqrt(1.0 + m[1, 1] - m[0, 0] - m[2, 2]) * 2; w = (m[0, 2] - m[2, 0]) / s; x = (m[0, 1] + m[1, 0]) / s; y = 0.25 * s; z = (m[1, 2] + m[2, 1]) / s
    else:
        s = np.sqrt(1.0 + m[2, 2] - m[0, 0] - m[1, 1]) * 2; w = (m[1, 0] - m[0, 1]) / s; x = (m[0, 2] + m[2, 0]) / s; y = (m[1, 2] + m[2, 1]) / s; z = 0.25 * s
    q = np.array([x, y, z, w]); return q / np.linalg.norm(q)


class GameSkel:
    """the game skeleton: parents (people.bytes) and the People2 Driver's rest t / q (people2.bytes)"""
    def __init__(self, body='Driver'):
        Q = QSkel(os.path.join(ROOT, 'Assets', 'Resources', 'People', 'people.bytes'))
        self.parent = Q.parent
        d = open(os.path.join(ROOT, 'Assets', 'Resources', 'People2', 'people2.bytes'), 'rb').read(); o = [0]
        def rd(fmt):
            v = struct.unpack_from('<' + fmt, d, o[0]); o[0] += struct.calcsize('<' + fmt); return v
        assert d[:4] == b'PPL2'; o[0] = 4
        ver, nj = rd('ii'); n1, = rd('I'); o[0] += n1; n2, = rd('I'); o[0] += n2
        nb, = rd('i')
        for b in range(nb):
            ln, = rd('B'); name = d[o[0]:o[0] + ln].decode(); o[0] += ln; flags, = rd('B'); ps, h = rd('ff')
            t = np.zeros((22, 3)); q = np.zeros((22, 4))
            for j in range(22): v = rd('7f'); t[j] = v[:3]; q[j] = v[3:]
            o[0] += 22 * 64
            nv_, nl = rd('ii')
            for vi in range(nv_):
                for l in range(nl):
                    nv, nt = rd('ii'); nh = rd('i')[0] if ver >= 2 else 0
                    o[0] += nv * 12 + nv * 3 + nv * 4 + nv + (nv if ver >= 2 else 0) + (nv if ver >= 3 else 0) + nv * 8 + nt * 6 + nh * 6
            if name == body: self.t, self.q, self.pscale, self.height = t, q, ps, h
        self.W = fk(self.parent, self.t, self.q)
        self.Rq = self.W[:, :3, :3]; self.Pq = self.W[:, :3, 3]

    def world(self, q, p):
        """world matrices for local quats q (22,4) and the clip pelvis position p (clip units)"""
        t = self.t.copy(); t[0] = p * self.pscale
        return fk(self.parent, t, q)


# 100STYLE (Ian Mason, XSens, 60 fps; CC BY 4.0): its skeleton's names for the game's 22 joints, the limb children
STYLE100 = None   # filled by source() from the file's own names


def source(B):
    """the source's joint names for the game's 22 (CMU or 100STYLE), its limb list and how to get its rest T-pose"""
    if 'LowerBack' in B.idx: return dict(names=CMU, limb=LIMB, rest='frame0', first=1)
    n = B.names
    def pick(*cands):
        for c in cands:
            if c in B.idx: return c
        raise KeyError('no joint among %s in %s' % (cands, n))
    spine = [x for x in n if x.lower().startswith(('chest', 'spine'))]
    names = [pick('Hips'), spine[0], spine[len(spine) // 2], spine[-1], pick('Neck', 'Neck1'), pick('Head'),
             pick('LeftCollar', 'LeftShoulder'), pick('LeftShoulder', 'LeftArm') if 'LeftCollar' in B.idx else pick('LeftArm'),
             pick('LeftElbow', 'LeftForeArm'), pick('LeftWrist', 'LeftHand'),
             pick('RightCollar', 'RightShoulder'), pick('RightShoulder', 'RightArm') if 'RightCollar' in B.idx else pick('RightArm'),
             pick('RightElbow', 'RightForeArm'), pick('RightWrist', 'RightHand'),
             pick('LeftHip', 'LeftUpLeg'), pick('LeftKnee', 'LeftLeg'), pick('LeftAnkle', 'LeftFoot'), pick('LeftToe', 'LeftToeBase'),
             pick('RightHip', 'RightUpLeg'), pick('RightKnee', 'RightLeg'), pick('RightAnkle', 'RightFoot'), pick('RightToe', 'RightToeBase')]
    limb = [(7, names[8], 8), (8, names[9], 9), (11, names[12], 12), (12, names[13], 13),
            (14, names[15], 15), (15, names[16], 16), (18, names[19], 19), (19, names[20], 20)]
    return dict(names=names, limb=limb, rest='zero', first=0)


def retarget(B, G, frames, src=None):
    """source frames -> (n,22,4) local quats, (n,3) pelvis in clip units (ground = the source's lowest toe)"""
    src = src or source(B); CMU = src['names']; LIMB = src['limb']
    # the rest: CMU frame 0 (the T-pose the conversion added: legs straight, feet flat); 100STYLE: its zero pose
    Ps0, Rs0 = B.world(0, zero=src['rest'] == 'zero')
    J = len(B.names); child = {j: [k for k in range(J) if B.parent[k] == j] for j in range(J)}
    def subtree(j):
        out = [j]; k = 0
        while k < len(out): out += child[out[k]]; k += 1
        return out
    idx = [B.idx[n] for n in CMU]
    D = [np.eye(3) for _ in range(J)]; P2 = Ps0.copy()
    for j, cname, gchild in LIMB:
        node = idx[j]; ch = B.idx[cname]
        dm = P2[ch] - P2[node]
        dq = G.Pq[j] - G.Pq[G.parent[j]] if gchild is None else G.Pq[gchild] - G.Pq[j]
        Rt = rot_between(dm, dq); piv = P2[node].copy()
        for s in subtree(node):
            P2[s] = piv + Rt @ (P2[s] - piv); D[s] = Rt @ D[s]
    # pelvis scale: hip-to-ankle heights
    lf = idx[16]; hips = idx[0]
    k = (G.Pq[0, 1] - G.Pq[16, 1]) / (P2[hips, 1] - P2[lf, 1])
    Qs = np.zeros((len(frames), 22, 4)); Ps = np.zeros((len(frames), 3)); Wpos = []
    for f_i, f in enumerate(frames):
        P, R = B.world(f)
        Rw = np.zeros((22, 3, 3))
        for j in range(22):
            node = idx[j]
            Rw[j] = R[node] @ (D[node] @ Rs0[node]).T @ G.Rq[j]
        for j in range(22):
            p = G.parent[j]
            Qs[f_i, j] = mat_quat(Rw[j] if p < 0 else Rw[p].T @ Rw[j])
        Ps[f_i] = P[hips] * k
    for j in range(22):
        for f in range(1, len(frames)):
            if np.dot(Qs[f, j], Qs[f - 1, j]) < 0: Qs[f, j] = -Qs[f, j]
    return Qs, Ps / G.pscale, k
