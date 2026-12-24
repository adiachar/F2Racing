"""Corner library: curvature profiles of corner complexes cut from the 10 original centrelines."""
import numpy as np, json, math, os
from scipy.ndimage import gaussian_filter1d
IDS = ['marina','greenwood','parkside','airfield','thunderhills','redhill','goldvalley','redsun','alpinering','sanddunes']
DS = 2.0

def load_old(cid):
    a = np.loadtxt('/home/claude/tl/old/%s.csv' % cid, delimiter=',', skiprows=2)
    x, y = a[:, 0], a[:, 1]
    return x, y

def curvature(x, y, sigma_m=8.0):
    # closed loop: resample at DS, heading, curvature
    P = np.c_[x, y]; P = np.r_[P, P[:1]]
    d = np.hypot(*np.diff(P, axis=0).T); s = np.r_[0, np.cumsum(d)]; L = s[-1]
    n = int(round(L / DS)); ss = np.linspace(0, L, n, endpoint=False)
    xr = np.interp(ss, s, P[:, 0]); yr = np.interp(ss, s, P[:, 1])
    dx = np.roll(xr, -1) - np.roll(xr, 1); dy = np.roll(yr, -1) - np.roll(yr, 1)
    th = np.unwrap(np.arctan2(dy, dx))
    dth = np.diff(np.r_[th, th[0] + (th[-1] - th[0]) + (np.arctan2(dy[0], dx[0]) - np.arctan2(dy[-1], dx[-1]) + np.pi) % (2 * np.pi) - np.pi])
    dth = (dth + np.pi) % (2 * np.pi) - np.pi
    k = dth / (L / n)
    k = gaussian_filter1d(k, sigma_m / DS, mode='wrap')
    return xr, yr, k, L / n

def complexes(cid, kstraight=1 / 700.0, minstraight=70.0, pad=12.0):
    x, y, k, ds = curvature(*load_old(cid))
    n = len(k)
    st = np.abs(k) < kstraight
    # mark straights: runs of st longer than minstraight
    runs = []
    i = 0
    # rotate so index 0 is inside the longest straight
    lab = st.astype(int)
    best = 0; bi = 0; cur = 0
    for j in range(2 * n):
        if lab[j % n]: cur += 1
        else: cur = 0
        if cur > best: best = cur; bi = j % n
    off = (bi - best // 2) % n
    k = np.roll(k, -off); x = np.roll(x, -off); y = np.roll(y, -off); st = np.roll(st, -off)
    isstr = np.zeros(n, bool)
    j = 0
    while j < n:
        if st[j]:
            e = j
            while e < n and st[e]: e += 1
            if (e - j) * ds >= minstraight: isstr[j:e] = True
            j = e
        else: j += 1
    out = []
    j = 0
    while j < n:
        if not isstr[j]:
            e = j
            while e < n and not isstr[e]: e += 1
            p = int(pad / ds)
            a, b = max(0, j - p), min(n, e + p)
            kk = k[a:b].copy()
            ang = float(np.sum(kk) * ds)
            out.append(dict(track=cid, i0=int(a), i1=int(b), off=int(off), length=float((b - a) * ds), angle=math.degrees(ang),
                            rmin=float(1 / max(1e-6, np.abs(kk).max())), k=kk.tolist(), n_peaks=int(np.sum((np.abs(kk[1:-1]) > np.abs(kk[:-2])) & (np.abs(kk[1:-1]) >= np.abs(kk[2:])) & (np.abs(kk[1:-1]) > 1 / 300)))))
            j = e
        else: j += 1
    straights = []
    j = 0
    while j < n:
        if isstr[j]:
            e = j
            while e < n and isstr[e]: e += 1
            straights.append((e - j) * ds); j = e
        else: j += 1
    return out, straights, ds

if __name__ == '__main__':
    lib = []
    for cid in IDS:
        cs, sts, ds = complexes(cid)
        print("%-11s %2d complexes, straights %s" % (cid, len(cs), [int(s) for s in sts]))
        for q, c in enumerate(cs):
            c['name'] = '%s#%d' % (cid, q + 1)
            print("   %-14s len %5.0f  turn %+6.0f  Rmin %4.0f  apexes %d" % (c['name'], c['length'], c['angle'], c['rmin'], c['n_peaks']))
        lib += cs
    json.dump(lib, open('/home/claude/tl/compose/lib.json', 'w'))
