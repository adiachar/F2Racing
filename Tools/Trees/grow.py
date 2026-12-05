"""grow.py - our own tree generator (numpy, no third-party code) for the tree-card renderer (render_cards.py).

A tree is a trunk and up to three levels of branches, each a tapered tube of rings, grown section by section: every
section bends a little at random (gnarl) and turns towards a growth force (up for poplars, down for the hanging
spruce twigs). Children leave a parent at chosen heights (spread or in whorls), at an angle and a radial angle; their
length can follow a profile along the parent (a cone for conifers, a dome for park trees). Leaves are photo leaf
sprays (EZ-Tree's cut-outs, MIT; Tools/Trees/README.md) on crossed quads along the last level. The idea follows
EZ-Tree's generator (github.com/dgreenheck/ez-tree); the code is ours.

Z is up. Units are metres. grow(params, seed) -> Tree with .wood (verts, faces, uvs) and .leaves (list of quads).
"""
import math
import numpy as np


def rot_axis(axis, ang):
    axis = np.asarray(axis, float); axis = axis / (np.linalg.norm(axis) + 1e-12)
    x, y, z = axis; c, s = math.cos(ang), math.sin(ang); C = 1 - c
    return np.array([[c + x * x * C, x * y * C - z * s, x * z * C + y * s],
                     [y * x * C + z * s, c + y * y * C, y * z * C - x * s],
                     [z * x * C - y * s, z * y * C + x * s, c + z * z * C]])


def rx(a): return rot_axis((1, 0, 0), a)
def rz(a): return rot_axis((0, 0, 1), a)


def turn_towards(R, target, max_ang):
    """turn R's growth axis (column 2) towards target by at most max_ang (radians)"""
    d = R[:, 2]; t = np.asarray(target, float); t = t / (np.linalg.norm(t) + 1e-12)
    c = float(np.clip(np.dot(d, t), -1, 1)); ang = math.acos(c)
    if ang < 1e-6 or max_ang <= 0: return R
    ax = np.cross(d, t)
    if np.linalg.norm(ax) < 1e-9: ax = R[:, 0]
    return rot_axis(ax, min(ang, max_ang)) @ R


class Tree:
    def __init__(self):
        self.wv, self.wf, self.wuv = [], [], []        # wood vertices, faces (quads as two tris), uvs
        self.leaves = []                               # (corner0, corner1, corner2, corner3, kind) per quad
        self.tips = []                                 # end points of the last level (palms, tufts)


class Branch:
    __slots__ = ("o", "R", "length", "radius", "level", "parent_t")

    def __init__(self, o, R, length, radius, level, parent_t=0.0):
        self.o, self.R, self.length, self.radius, self.level, self.parent_t = np.array(o, float), R, length, radius, level, parent_t


def grow(P, seed):
    """P: dict with 'levels' (list of per-level dicts, level 0 = trunk) and 'leaves' (dict or None).
    level keys: length, radius (trunk: m; others: fraction of the parent's radius there), sections, segments, taper,
      gnarl, force (dir), force_k, children (count on this branch), start (fraction where children begin), end,
      angle (deg), angle_var, prof ('cone' | 'dome' | 'flat' | None), len_var, whorl (branches per whorl or 0),
      up_bias (extra force towards +z for children), droop (force towards -z), twist (deg per child)
    leaves keys: level (which level carries them), count, size, size_var, start, angle, double, kind, tip (1 leaf at
      each tip too)"""
    rng = np.random.default_rng(seed)
    T = Tree()
    L = P["levels"]; nlev = len(L) - 1; leaves = P.get("leaves")
    queue = [Branch((0, 0, 0), np.eye(3), L[0]["length"], L[0]["radius"], 0)]
    while queue:
        b = queue.pop(0)
        p = L[b.level]
        nsec = max(2, int(p.get("sections", 8))); nseg = max(3, int(p.get("segments", 6)))
        seclen = b.length / nsec
        o = b.o.copy(); R = b.R.copy(); secs = []
        base = len(T.wv)
        for i in range(nsec + 1):
            f = i / nsec
            taper = p.get("taper", 0.8)
            r = b.radius * (1 - taper * f) if b.level < nlev or i < nsec else 0.002
            r = max(r, 0.002)
            for j in range(nseg + 1):
                a = 2 * math.pi * j / nseg
                T.wv.append(o + R @ np.array([math.cos(a) * r, math.sin(a) * r, 0.0]))
                T.wuv.append((j / nseg * max(1, round(b.radius * 6)), f * b.length / 1.2))
            secs.append((o.copy(), R.copy(), r))
            if i == nsec: break
            o = o + R[:, 2] * seclen
            g = p.get("gnarl", 0.05) * max(1.0, 1.0 / math.sqrt(max(r, 0.01)) * 0.35)
            R = R @ rx(rng.uniform(-g, g)) @ rot_axis((0, 1, 0), rng.uniform(-g, g))
            fd = p.get("force")
            if fd is not None:
                R = turn_towards(R, fd, p.get("force_k", 0.02) / max(r, 0.02) * seclen)
        for i in range(nsec):
            for j in range(nseg):
                a0 = base + i * (nseg + 1) + j; a1 = a0 + 1; b0 = a0 + nseg + 1; b1 = b0 + 1
                T.wf.append((a0, a1, b1)); T.wf.append((a0, b1, b0))

        def at(t):
            x = t * nsec; i = min(int(x), nsec - 1); fr = x - i
            (o0, R0, r0), (o1, R1, r1) = secs[i], secs[i + 1]
            return o0 + (o1 - o0) * fr, (R0 if fr < 0.5 else R1), r0 + (r1 - r0) * fr

        T.tips.append((secs[-1][0], secs[-1][1][:, 2], b.level))
        if b.level < nlev:
            c = L[b.level + 1]; n = int(p.get("children", 0))
            if n > 0:
                start, end = p.get("start", 0.3), p.get("end", 1.0)
                whorl = int(p.get("whorl", 0)); off = rng.uniform(0, 2 * math.pi)
                ts = []
                if whorl > 0:
                    nw = max(1, n // whorl)
                    for w in range(nw):
                        tw = start + (end - start) * (w + rng.uniform(0.2, 0.8)) / nw
                        k = whorl + int(rng.integers(-1, 2))
                        wo = rng.uniform(0, 2 * math.pi)
                        for q in range(max(2, k)): ts.append((tw, wo + 2 * math.pi * q / max(2, k) + rng.uniform(-0.3, 0.3)))
                else:
                    for q in range(n):
                        ts.append((rng.uniform(start, end), off + 2 * math.pi * q * 0.618034 * 2 + rng.uniform(-0.4, 0.4)))
                for t, rad in ts:
                    po, PR, pr = at(t)
                    ang = math.radians(c.get("angle", 50) + rng.uniform(-1, 1) * c.get("angle_var", 10))
                    CR = PR @ rz(rad) @ rx(ang)
                    prof = c.get("prof")
                    u = (t - start) / max(1e-6, end - start)
                    k = 1.0
                    if prof == "cone": k = max(0.03, ((1 - t) / (1 - start + 1e-6)) ** c.get("pow", 1.0))
                    elif prof == "dome": k = 0.35 + 0.65 * math.sin(math.pi * min(1.0, 0.15 + 0.85 * u))
                    elif prof == "flat": k = 0.55 + 0.45 * u
                    elif prof == "top": k = 0.4 + 0.6 * u
                    ln = c["length"] * k * (1 + rng.uniform(-1, 1) * c.get("len_var", 0.15))
                    if ln < 0.08: continue
                    queue.append(Branch(po, CR, ln, max(0.004, c.get("radius", 0.5) * pr), b.level + 1, t))
        if leaves and b.level in (leaves["level"] if isinstance(leaves["level"], (list, tuple)) else [leaves["level"]]):
            n = int(leaves["count"] * max(0.3, b.length / leaves.get("ref_len", b.length)))
            for q in range(n):
                t = rng.uniform(leaves.get("start", 0.2), 1.0)
                po, PR, pr = at(t)
                ang = math.radians(leaves.get("angle", 40) + rng.uniform(-15, 15))
                LR = PR @ rz(rng.uniform(0, 2 * math.pi)) @ rx(ang)
                fd = leaves.get("hang")
                if fd is not None: LR = turn_towards(LR, fd, math.radians(leaves.get("hang_deg", 30)))
                s = leaves["size"] * (1 + rng.uniform(-1, 1) * leaves.get("size_var", 0.2))
                add_leaf(T, po, LR, s, leaves.get("double", True), rng.uniform(0, 2 * math.pi), leaves.get("kind", 0), leaves.get("aspect", 1.0))
            if leaves.get("tip", False):
                po, PR, pr = at(1.0)
                add_leaf(T, po - PR[:, 2] * 0.05, PR, leaves["size"], leaves.get("double", True), rng.uniform(0, 6.28), leaves.get("kind", 0), leaves.get("aspect", 1.0))
    return T


def add_leaf(T, o, R, s, double, spin, kind, aspect=1.0):
    """a leaf quad growing from o along R's z axis, s long (aspect = width / length), turned by spin about that axis"""
    S = R @ rz(spin)
    ws, ls = s * aspect * 0.5, s
    for k in ((0.0, 1.5708) if double else (0.0,)):
        M = S @ rz(k)
        ax, az = M[:, 0], M[:, 2]
        T.leaves.append((o - ax * ws, o + ax * ws, o + ax * ws + az * ls, o - ax * ws + az * ls, kind))


def transform(T, M=None, offset=(0, 0, 0), scale=(1, 1, 1)):
    """apply a 3x3 matrix, then a per-axis scale, then an offset to everything in the tree (in place)"""
    M = np.eye(3) if M is None else M
    sc = np.asarray(scale, float); off = np.asarray(offset, float)
    T.wv = [(M @ v) * sc + off for v in T.wv]
    T.leaves = [tuple([(M @ c) * sc + off for c in q[:4]] + [q[4]]) for q in T.leaves]
    T.tips = [((M @ p) * sc + off, M @ d, l) for p, d, l in T.tips]
    return T


def bounds(T):
    pts = list(T.wv) + [c for q in T.leaves for c in q[:4]]
    a = np.array(pts)
    return a.min(0), a.max(0)
