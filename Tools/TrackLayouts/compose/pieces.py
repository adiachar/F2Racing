"""Split corner complexes into pieces of 1-3 corners (cut at quiet, low-curvature points)."""
import json, numpy as np
DS = 2.0
def split(c, maxlen=520.0, minlen=70.0, maxapex=3):
    k = np.array(c['k']); n = len(k)
    ak = np.abs(k)
    # apex indices
    ap = [i for i in range(1, n - 1) if ak[i] >= ak[i - 1] and ak[i] >= ak[i + 1] and ak[i] > 1 / 300]
    # candidate cuts: local minima of |k| below 1/350, or sign changes
    cand = [i for i in range(5, n - 5) if (ak[i] <= ak[i - 1] and ak[i] <= ak[i + 1] and ak[i] < 1 / 350) or (k[i] * k[i + 1] < 0)]
    if n * DS <= maxlen and len(ap) <= maxapex: return [(0, n)]
    out = []; a = 0
    while a < n:
        # furthest cut such that piece <= maxlen and <= maxapex apexes
        best = None
        for c2 in cand:
            if c2 <= a + minlen / DS: continue
            if (c2 - a) * DS > maxlen: break
            if sum(1 for q in ap if a <= q < c2) > maxapex: break
            best = c2
        if best is None or (n - a) * DS <= maxlen and sum(1 for q in ap if a <= q < n) <= maxapex:
            out.append((a, n)); break
        out.append((a, best)); a = best
    # merge a too-short tail
    if len(out) > 1 and (out[-1][1] - out[-1][0]) * DS < minlen:
        out[-2] = (out[-2][0], out[-1][1]); out.pop()
    return out

if __name__ == '__main__':
    lib = json.load(open('lib.json'))
    P = []
    for c in lib:
        if abs(c['angle']) < 12 and c['n_peaks'] <= 1: continue    # near-straight kinks: straights do that job
        for (a, b) in split(c):
            kk = np.array(c['k'][a:b])
            ang = float(np.degrees(np.sum(kk) * DS))
            ap = int(np.sum((np.abs(kk[1:-1]) > np.abs(kk[:-2])) & (np.abs(kk[1:-1]) >= np.abs(kk[2:])) & (np.abs(kk[1:-1]) > 1 / 300)))
            if abs(ang) < 8 and ap < 2: continue
            P.append(dict(name='%s.%d' % (c['name'], len([p for p in P if p['name'].startswith(c['name'] + '.')]) + 1), track=c['track'], k=kk.tolist(),
                          length=len(kk) * DS, angle=ang, rmin=float(1 / max(1e-6, np.abs(kk).max())), apexes=ap))
    json.dump(P, open('pieces.json', 'w'))
    print(len(P), 'pieces')
    from collections import Counter
    print(Counter(p['track'] for p in P))
    for p in P[:200]: print("  %-18s %4.0f m %+5.0f deg Rmin %4.0f apexes %d" % (p['name'], p['length'], p['angle'], p['rmin'], p['apexes']))
