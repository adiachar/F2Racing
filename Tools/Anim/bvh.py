# bvh.py — a BVH reader (CMU mocap in Bruce Hahne's 2010 BVH conversion: Y up, the T-pose faces +Z) into Unity space
# (left-handed: x flipped), world joint positions and rotations per frame.
import numpy as np

S = np.diag([-1.0, 1.0, 1.0])


def _rot(axis, deg):
    a = np.radians(deg); c, s = np.cos(a), np.sin(a)
    if axis == 'X': return np.array([[1, 0, 0], [0, c, -s], [0, s, c]])
    if axis == 'Y': return np.array([[c, 0, s], [0, 1, 0], [-s, 0, c]])
    return np.array([[c, -s, 0], [s, c, 0], [0, 0, 1]])


class Bvh:
    def __init__(self, path):
        tok = open(path).read().split()
        self.names, self.parent, self.offset, self.chan, self.ends = [], [], [], [], {}
        i = 0; stack = []; cur = -1; chi = 0
        while tok[i] != 'MOTION':
            t = tok[i]
            if t in ('ROOT', 'JOINT'):
                self.names.append(tok[i + 1]); self.parent.append(cur); self.offset.append(None); self.chan.append([])
                cur = len(self.names) - 1; i += 2
            elif t == 'End':
                # End Site: remember its offset as the joint's tip
                j = cur; i += 2  # 'End', 'Site'
                assert tok[i] == '{'; assert tok[i + 1] == 'OFFSET'
                self.ends[j] = np.array([float(x) for x in tok[i + 2:i + 5]]); i += 6
            elif t == '{': stack.append(cur); i += 1
            elif t == '}':
                stack.pop(); cur = self.parent[cur] if cur >= 0 else -1; i += 1
            elif t == 'OFFSET': self.offset[cur] = np.array([float(x) for x in tok[i + 1:i + 4]]); i += 4
            elif t == 'CHANNELS':
                n = int(tok[i + 1]); self.chan[cur] = [(chi + k, tok[i + 2 + k]) for k in range(n)]; chi += n; i += 2 + n
            else: i += 1
        i += 1
        assert tok[i] == 'Frames:'; self.n = int(tok[i + 1]); assert tok[i + 2] == 'Frame' and tok[i + 3] == 'Time:'
        self.dt = float(tok[i + 4]); i += 5
        self.data = np.array(tok[i:i + self.n * chi], float).reshape(self.n, chi)
        self.idx = {n: k for k, n in enumerate(self.names)}

    def world(self, f, zero=False):
        """world positions (J,3) and rotations (J,3,3) of frame f in Unity space (zero: every rotation 0, the bind)"""
        J = len(self.names); P = np.zeros((J, 3)); R = np.zeros((J, 3, 3))
        row = self.data[f]
        for j in range(J):
            Rl = np.eye(3); T = self.offset[j].copy()
            for c, name in self.chan[j]:
                v = row[c]
                if name.endswith('position'):
                    if not zero: T[' XYZ'.index(name[0]) - 1] = v
                elif not zero: Rl = Rl @ _rot(name[0], v)
            p = self.parent[j]
            if p < 0: P[j] = T; R[j] = Rl
            else: P[j] = P[p] + R[p] @ T; R[j] = R[p] @ Rl
        return P @ S, np.einsum('ab,jbc,cd->jad', S, R, S)
