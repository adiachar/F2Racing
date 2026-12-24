"""Compose closed laps from real corner pieces + straights; solve closure; fit to a site."""
import json, math, sys, random
import numpy as np
from scipy.optimize import least_squares
from scipy.ndimage import gaussian_filter1d
sys.path.insert(0, '/home/claude/tl/compose')
import sitecost as SITE
DS = 2.0
import os
TERRAIN = os.environ.get('TERRAIN', '0') == '1'
PIECES = json.load(open('/home/claude/tl/compose/pieces.json'))

def orient(k, mirror, reverse):
    k = np.asarray(k, float)
    if reverse: k = -k[::-1]
    if mirror: k = -k
    return k

AG = np.linspace(0.76, 1.26, 51)
class Plan:
    def __init__(self, segs):
        # segs: list of ('S', length0, lo, hi) or ('P', karray, name)
        self.segs = segs
        self.P = [s for s in segs if s[0] == 'P']; self.S = [s for s in segs if s[0] == 'S']
        m = len(self.P)
        self.tab = np.zeros((m, len(AG)), complex); self.dtab = np.zeros((m, len(AG)), complex); self.turn = np.zeros(m)
        for i, s in enumerate(self.P):
            k = s[1]; th = np.cumsum(k) * DS - k * DS / 2
            E = np.exp(1j * np.outer(AG, th))
            self.tab[i] = DS * E.sum(1); self.dtab[i] = DS * (E * (1j * th)[None, :]).sum(1)
            self.turn[i] = np.sum(k) * DS
        self.isP = np.array([s[0] == 'P' for s in segs]); self.pidx = np.cumsum(self.isP) - 1
        self.sidx = np.cumsum(~self.isP) - 1
        self.plen = np.array([len(s[1]) for s in self.P]) * DS
        self.ppos = np.where(self.isP)[0]; self.spos = np.where(~self.isP)[0]

    def unpack(self, v):
        m = len(self.P); return v[:m], v[m:2 * m], v[2 * m:]

    def endpoint(self, v):
        a, b, l = self.unpack(v)
        f = (a - AG[0]) / (AG[1] - AG[0]); i0 = np.clip(f.astype(int), 0, len(AG) - 2); w = f - i0
        r = np.arange(len(a))
        chord = (self.tab[r, i0] * (1 - w) + self.tab[r, i0 + 1] * w) * b
        turns = np.where(self.isP, (a * self.turn)[self.pidx], 0.0)
        phi = np.r_[0.0, np.cumsum(turns)[:-1]]
        loc = np.where(self.isP, chord[self.pidx], l[self.sidx] + 0j)
        z = np.sum(loc * np.exp(1j * phi))
        L = np.sum(b * DS * np.array([len(s[1]) for s in self.P])) + np.sum(l)
        return z.real, z.imag, float(np.sum(turns)), float(L)

    def solve(self, target_turn, Lt):
        m = len(self.P); n = len(self.S)
        v0 = np.r_[np.ones(m), np.ones(m), [s[1] for s in self.S]]
        lo = np.r_[np.full(m, 0.8), np.full(m, 0.85), [s[2] for s in self.S]]
        hi = np.r_[np.full(m, 1.22), np.full(m, 1.2), [s[3] for s in self.S]]
        v0 = np.clip(v0, lo + 1e-6, hi - 1e-6)
        l0 = v0[2 * m:].copy()
        def res(v):
            x, y, phi, L = self.endpoint(v)
            a, b, l = self.unpack(v)
            return np.r_[x / 5.0, y / 5.0, (phi - target_turn) * 400.0, (L - Lt) / 40.0, (a - 1) * 2.0, (b - 1) * 2.0, (l - l0) / 300.0]
        nv = len(v0); NR = 4 + nv
        def jac(v):
            a, b, l = self.unpack(v)
            f = (a - AG[0]) / (AG[1] - AG[0]); i0 = np.clip(f.astype(int), 0, len(AG) - 2); w = f - i0
            r_ = np.arange(m)
            ch = self.tab[r_, i0] * (1 - w) + self.tab[r_, i0 + 1] * w
            dch = self.dtab[r_, i0] * (1 - w) + self.dtab[r_, i0 + 1] * w
            turns = np.where(self.isP, (a * self.turn)[self.pidx], 0.0)
            phi = np.r_[0.0, np.cumsum(turns)[:-1]]; e = np.exp(1j * phi)
            loc = np.where(self.isP, (ch * b)[self.pidx], l[self.sidx] + 0j) * e
            suf = np.r_[np.cumsum(loc[::-1])[::-1][1:], 0j]          # sum over segments after each one
            J = np.zeros((NR, nv))
            dza = b * dch * e[self.ppos] + 1j * self.turn * suf[self.ppos]
            dzb = ch * e[self.ppos]; dzl = e[self.spos]
            dz = np.r_[dza, dzb, dzl]
            J[0] = dz.real / 5.0; J[1] = dz.imag / 5.0
            J[2, :m] = self.turn * 400.0
            J[3, m:2 * m] = self.plen / 40.0; J[3, 2 * m:] = 1.0 / 40.0
            J[4:4 + m, :m] = np.eye(m) * 2.0; J[4 + m:4 + 2 * m, m:2 * m] = np.eye(m) * 2.0
            J[4 + 2 * m:, 2 * m:] = np.eye(n) / 300.0
            return J
        r = least_squares(res, v0, jac=jac, bounds=(lo, hi), max_nfev=200)
        x, y, phi, L = self.endpoint(r.x)
        return r.x, math.hypot(x, y), abs(phi - target_turn), L

    def build(self, v, smooth=5.0):
        a, b, l = self.unpack(v)
        ks = []; marks = []; ip = 0; isg = 0; s0 = 0.0
        for s in self.segs:
            if s[0] == 'S':
                n = max(0, int(round(l[isg] / DS))); ks.append(np.zeros(n)); marks.append(('S', s0, s0 + n * DS)); s0 += n * DS; isg += 1
            else:
                k = s[1]; n0 = len(k); n = max(2, int(round(n0 * b[ip])))
                kk = np.interp(np.linspace(0, n0 - 1, n), np.arange(n0), k) * a[ip] / b[ip] * (n0 * b[ip] / n)
                ks.append(kk); marks.append(('P', s0, s0 + n * DS, s[2])); s0 += n * DS; ip += 1
        k = np.concatenate(ks)
        k = gaussian_filter1d(k, smooth / DS, mode='wrap')
        # exact closure: heading by scaling, position by a small linear correction
        tot = np.sum(k) * DS; k *= (2 * math.pi * np.sign(tot)) / tot
        th = np.cumsum(k) * DS - k * DS / 2
        x = np.cumsum(np.cos(th)) * DS; y = np.cumsum(np.sin(th)) * DS
        x = np.r_[0, x[:-1]]; y = np.r_[0, y[:-1]]
        ex = x[-1] + math.cos(th[-1]) * DS; ey = y[-1] + math.sin(th[-1]) * DS
        t = np.arange(len(x)) / len(x)
        x -= ex * t; y -= ey * t
        return x, y, k, marks

def self_clear(x, y, gap=220.0, step=4):
    P = np.c_[x, y][::step]; n = len(P); sd = DS * step
    from scipy.spatial import cKDTree
    T = cKDTree(P); best = 1e9
    for i, j in T.query_pairs(60.0):
        al = abs(i - j); al = min(al, n - al) * sd
        if al > gap:
            d = np.hypot(*(P[i] - P[j])); best = min(best, d)
    return best

def random_plan(rng, Lt, exclude, direction, nmain=(550, 900), allow_marina=False):
    pool = [p for p in PIECES if p['track'] not in exclude and p['length'] <= 520 and abs(p['angle']) <= 215 and (allow_marina or p['track'] != 'marina')]
    main = rng.uniform(*nmain)
    segs = [('S', main, main * 0.85, main * 1.15)]
    total = main; chosen = []
    used_tracks = {}
    while total < Lt * 0.97:
        p = rng.choice(pool)
        if p['name'] in [c['name'] for c in chosen]: continue
        if used_tracks.get(p['track'], 0) >= 3: continue
        chosen.append(p); used_tracks[p['track']] = used_tracks.get(p['track'], 0) + 1
        total += p['length']
        u = rng.random()
        st = rng.uniform(0, 25) if u < 0.45 else rng.uniform(40, 160) if u < 0.87 else rng.uniform(160, 350)
        total += st
        chosen[-1] = dict(chosen[-1], _st=st)
    # orientation: random, then flip toward direction*360
    ori = []
    for p in chosen:
        want = direction if rng.random() < 0.72 else -direction
        rev = rng.random() < 0.5
        sign0 = 1 if p['angle'] >= 0 else -1
        # mirror so that the piece's net turn has the wanted sign (reverse also flips it)
        eff = sign0 * (-1 if rev else 1)
        ori.append((eff != want, rev))
    ang = lambda i: (-1 if ori[i][0] != ori[i][1] else 1) * chosen[i]['angle']     # mirror or reverse flips the turn; both keep it
    for _ in range(40):
        s = sum(ang(i) for i in range(len(chosen)))
        err = s - direction * 360
        if abs(err) < 35: break
        # flip the piece that best reduces the error
        best = None
        for i in range(len(chosen)):
            e2 = abs(err - 2 * ang(i))
            if best is None or e2 < best[0]: best = (e2, i)
        if best[0] >= abs(err): return None
        i = best[1]; ori[i] = (not ori[i][0], ori[i][1])
    s = sum(ang(i) for i in range(len(chosen)))
    if abs(s - direction * 360) > 70: return None
    for i, p in enumerate(chosen):
        segs.append(('P', orient(p['k'], ori[i][0], ori[i][1]), p['name'] + ('m' if ori[i][0] else '') + ('r' if ori[i][1] else '')))
        if i < len(chosen) - 1:
            st = p['_st']; segs.append(('S', st, max(0.0, st * 0.6 - 10), st * 1.4 + 20))
    return Plan(segs)

def place(S, x, y, hw, span=700, centre=None, pit=None, nmain=0):
    b1 = _place(S, x, y, hw, np.arange(0, 360, 10), centre, span, 60, pit, nmain, every=20)
    b2 = _place(S, x, y, hw, np.arange(b1[1] - 9, b1[1] + 10, 3), (b1[2], b1[3]), 75, 15, pit, nmain, every=10)
    return b2

def _place(S, x, y, hw, rots, centre, span, tstep, pit, nmain, every=10):
    """best rotation+translation on the site; returns (cost, rot, tx, ty)."""
    mx0, my0 = np.mean(x), np.mean(y)
    P = np.c_[x, y][::every] - [mx0, my0]
    nmain = nmain * 1.0 / every
    cx, cy = centre
    tx = np.arange(cx - span, cx + span + 1, tstep); ty = np.arange(cy - span, cy + span + 1, tstep)
    TX, TY = np.meshgrid(tx, ty); TX = TX.ravel(); TY = TY.ravel()
    best = None
    for r in rots:
        c, s = math.cos(math.radians(r)), math.sin(math.radians(r))
        R = np.c_[P[:, 0] * c - P[:, 1] * s, P[:, 0] * s + P[:, 1] * c]
        X = R[:, 0][None, :] + TX[:, None]; Y = R[:, 1][None, :] + TY[:, None]
        cost = (np.maximum(0, hw + 14 - SITE.sample(S, 'd_bld', X, Y)) ** 2).sum(1) * 4
        cost += (np.maximum(0, hw + 10 - SITE.sample(S, 'd_wat', X, Y)) ** 2).sum(1) * 4
        cost += (np.maximum(0, hw + 8 - SITE.sample(S, 'd_road', X, Y)) ** 2).sum(1) * 4
        cost += np.maximum(0, hw + 2 - SITE.sample(S, 'd_wmin', X, Y)).sum(1) * 0.5
        cost += (~SITE.inside(S, X, Y, 300.0)).sum(1) * 5000.0
        if TERRAIN:
            Hh = SITE.sample(S, 'h', X, Y); g = np.abs(np.diff(np.c_[Hh, Hh[:, :1]], axis=1)) / (DS * every)
            cost += (np.maximum(0, g - 0.12) ** 2).sum(1) * 1e5 * every / 20.0
        if 'd_hull' in S: cost += (np.maximum(0, SITE.sample(S, 'd_hull', X, Y) - 60.0) ** 2).sum(1) * 0.3 * every / 20.0
        if pit is not None and nmain > 2:
            m = max(2, int(nmain))
            mx = X[:, :m].mean(1); my = Y[:, :m].mean(1)
            hx = R[m - 1, 0] - R[0, 0]; hy = R[m - 1, 1] - R[0, 1]; hn = math.hypot(hx, hy) + 1e-9
            cosd = abs((hx * pit[2] + hy * pit[3]) / hn)
            cost += 0.3 * np.hypot(mx - pit[0], my - pit[1]) + 300.0 * (1 - cosd)
        i = int(np.argmin(cost))
        if best is None or cost[i] < best[0]: best = (float(cost[i]), float(r), float(TX[i]), float(TY[i]))
    return best

def transform(x, y, rot, tx, ty):
    mx, my = np.mean(x), np.mean(y)
    c, s = math.cos(math.radians(rot)), math.sin(math.radians(rot))
    X = (x - mx) * c - (y - my) * s + tx; Y = (x - mx) * s + (y - my) * c + ty
    return X, Y

_INV = {}
def inventory(cid):
    """the original's corner pieces (own track) and its straights (longest first)."""
    if cid not in _INV:
        import lib
        cs, sts, ds = lib.complexes(cid)
        own = [p for p in PIECES if p['track'] == cid]
        _INV[cid] = (own, sorted(sts, reverse=True))
    return _INV[cid]

def guided_plan(rng, cid, Lt, direction, allow_marina=False, shuffle=1.0):
    """Swap every corner of the original for a similar corner from another track, in a new order, with the
    original's straights shuffled between them: same character and length, different shape."""
    own, sts = inventory(cid)
    pool = [p for p in PIECES if p['track'] != cid and p['length'] <= 560 and (allow_marina or p['track'] != 'marina')]
    chosen = []; used = set(); per = {}
    own2 = []
    for q in own:          # a long, many-apex sequence is matched as two halves
        if q['apexes'] > 4:
            h = dict(q, angle=q['angle'] / 2, length=q['length'] / 2, apexes=q['apexes'] // 2); own2 += [h, dict(h)]
        else: own2.append(q)
    for q in own2:
        qa = abs(q['angle'])
        def ok(p, tol):
            if p['name'] in used or per.get(p['track'], 0) >= 3: return False
            pa = abs(p['angle'])
            if abs(pa - qa) > max(25.0, 0.35 * qa) * tol: return False
            rr = p['rmin'] / max(q['rmin'], 1.0)
            if not (0.6 / tol <= rr <= 1.7 * tol): return False
            lr = p['length'] / q['length']
            if not (0.6 / tol <= lr <= 1.6 * tol): return False
            return abs(p['apexes'] - q['apexes']) <= (1 if tol < 1.2 else 2 if tol < 2 else 9)
        c = [p for p in pool if ok(p, 1.0)] or [p for p in pool if ok(p, 1.5)] or [p for p in pool if ok(p, 2.2)]
        if not c: return None
        p = rng.choice(c); used.add(p['name']); per[p['track']] = per.get(p['track'], 0) + 1
        chosen.append(p)
    # new order: a random permutation (rotated so the lap still starts on the main straight)
    order = list(range(len(chosen)))
    rng.shuffle(order)
    chosen = [chosen[i] for i in order]
    # straights: main = the original's longest; the rest shuffled into the gaps, short links elsewhere
    main = sts[0] if sts else 500.0
    rest = list(sts[1:]); rng.shuffle(rest)
    gaps = len(chosen) - 1
    gl = rest[:gaps] + [rng.uniform(0, 20) for _ in range(max(0, gaps - len(rest)))]
    extra = sum(rest[gaps:])
    rng.shuffle(gl)
    if extra > 0 and gaps > 0:
        for _ in range(3): gl[rng.randrange(gaps)] += extra / 3
    tot = main + sum(gl) + sum(p['length'] for p in chosen)
    f = Lt / tot
    main *= f; gl = [g * f for g in gl]
    segs = [('S', main, main * 0.85, main * 1.15)]
    # orientation
    ori = []
    for p in chosen:
        want = direction if rng.random() < 0.72 else -direction
        rev = rng.random() < 0.5
        sign0 = 1 if p['angle'] >= 0 else -1
        eff = sign0 * (-1 if rev else 1)
        ori.append((eff != want, rev))
    ang = lambda i: (-1 if ori[i][0] != ori[i][1] else 1) * chosen[i]['angle']
    for _ in range(40):
        s = sum(ang(i) for i in range(len(chosen)))
        err = s - direction * 360
        if abs(err) < 35: break
        best = None
        for i in range(len(chosen)):
            e2 = abs(err - 2 * ang(i))
            if best is None or e2 < best[0]: best = (e2, i)
        if best[0] >= abs(err): return None
        i = best[1]; ori[i] = (not ori[i][0], ori[i][1])
    s = sum(ang(i) for i in range(len(chosen)))
    if abs(s - direction * 360) > 70: return None
    for i, p in enumerate(chosen):
        segs.append(('P', orient(p['k'], ori[i][0], ori[i][1]), p['name'] + ('m' if ori[i][0] else '') + ('r' if ori[i][1] else '')))
        if i < len(chosen) - 1:
            st = gl[i]; segs.append(('S', st, max(0.0, st * 0.6 - 10), st * 1.4 + 20))
    return Plan(segs)
