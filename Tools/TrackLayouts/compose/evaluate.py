"""evaluate.py <cid> [n]: heights, AI lap and corner mix for the n best placed candidates."""
import sys, pickle, json, math
import numpy as np
sys.path.insert(0, '/home/claude/tl'); sys.path.insert(0, '/home/claude/tl/compose')
import world, design, render
from gen import OLD, WIDTH
def resample(x, y, step=5.0):
    P = np.c_[x, y]; P2 = np.r_[P, P[:1]]
    d = np.hypot(*np.diff(P2, axis=0).T); s = np.r_[0, np.cumsum(d)]; L = s[-1]
    n = int(L / step); ss = np.linspace(0, L, n, endpoint=False)
    return np.interp(ss, s, P2[:, 0]), np.interp(ss, s, P2[:, 1])
def run(cid, n=10, idx=None):
    import os; TAG = os.environ.get('TAG', ''); C = pickle.load(open('/home/claude/tl/compose/cand_%s%s.pkl' % (cid, TAG), 'rb'))
    w = world.load(cid)
    sel = idx if idx is not None else list(range(min(n, len(C))))
    paths = []; rows = []
    for q in sel:
        r = C[q]
        x, y = resample(np.array(r['x']), np.array(r['y']))
        h, terr, _ = design.profile(w, x, y, sigma=40, gmax=float(os.environ.get('GMAX', '0.115')))
        p = design.write_csv('%s%s_c%d' % (cid, TAG, q), x, y, h, WIDTH[cid])
        paths.append(p); rows.append((q, x, y, h, terr))
    design.lab(paths)
    out = []
    for (q, x, y, h, terr), p in zip(rows, paths):
        res = json.load(open(p.replace('.csv', '.json')))
        cs = render.corners(res)
        sl = sum(1 for c in cs if c['v'] < 120); md = sum(1 for c in cs if 120 <= c['v'] < 200); fa = len(cs) - sl - md
        cut = h - terr
        o = OLD[cid]
        e = dict(q=q, L=res['length'], lap=res['lap'], corners=len(cs), mix=(sl, md, fa), cut=float(cut.min()), fill=float(cut.max()),
                 climb=float(h.max() - h.min()), overlap=design.overlap_old(w, x, y), cost=C[q]['cost'], names=C[q]['names'])
        e['score'] = abs(e['L'] / o[1] - 1) * 3 + abs(e['lap'] / o[0] - 1) * 2 + abs(e['corners'] - o[2]) / o[2] + max(0, -e['cut'] - 10) / 20 + max(0, e['fill'] - 10) / 20 + e['overlap'] + e['cost'] / 500
        out.append(e)
        print("c%-3d L %5.0f lap %6.1f (old %5.1f) corners %2d (old %2d) mix %s cut %5.1f fill %5.1f climb %4.0f ovl %3.0f%% cost %4.0f score %.2f  %s" % (
            q, e['L'], e['lap'], o[0], e['corners'], o[2], e['mix'], e['cut'], e['fill'], e['climb'], e['overlap'] * 100, e['cost'], e['score'], ' '.join(e['names'])))
    json.dump(out, open('/home/claude/tl/compose/eval_%s%s.json' % (cid, TAG), 'w'))
    return out
if __name__ == '__main__':
    run(sys.argv[1], int(sys.argv[2]) if len(sys.argv) > 2 else 10)
