"""gen.py <cid> <n> [seed]: random compositions for a site; keeps the best placed ones."""
import sys, json, math, random, time, pickle
import numpy as np
sys.path.insert(0, '/home/claude/tl/compose'); sys.path.insert(0, '/home/claude/tl')
import compose as C, sitecost as SITE
import os
TLIM = int(os.environ.get('TLIM', '1500'))
MODE = os.environ.get('MODE', 'guided')
OLD = {'marina':(80.84,3330,31),'greenwood':(120.19,7001,23),'parkside':(90.80,5791,13),'airfield':(106.04,5887,19),'thunderhills':(104.58,5803,19),'redhill':(109.50,5509,21),'goldvalley':(92.04,4378,17),'redsun':(88.81,4654,13),'alpinering':(75.98,4316,16),'sanddunes':(84.55,4259,18)}
WIDTH = {'greenwood':12,'parkside':12,'airfield':13,'thunderhills':12,'redhill':13,'goldvalley':12,'redsun':12,'alpinering':11,'sanddunes':12}
def old_main(cid):
    sys.path.insert(0, '/home/claude/tl/compose'); import lib
    x, y, k, ds = lib.curvature(*lib.load_old(cid))
    st = np.abs(k) < 1 / 700.0; n = len(k)
    b = 0
    while st[(b - 1) % n] and b > -n: b -= 1
    e = 0
    while st[(e + 1) % n] and e < n: e += 1
    idx = np.arange(b, e + 1) % n
    best = (len(idx), 0)
    hx = x[idx[-1]] - x[idx[0]]; hy = y[idx[-1]] - y[idx[0]]; h = math.hypot(hx, hy)
    return (float(x[idx].mean()), float(y[idx].mean()), hx / h, hy / h, best[0] * ds)

def run(cid, N, seed=1, span=700):
    rng = random.Random(seed)
    S = SITE.build(cid); SITE.ensure_hull(S)
    from scipy.spatial import ConvexHull
    HMAX = float(os.environ.get('HULL', '1.2')) * S['hull_area']; nhull = 0
    Lt = OLD[cid][1]
    centre = S['old'].mean(0)
    pit = old_main(cid)
    hw = WIDTH[cid] / 2
    out = []; t0 = time.time(); tried = 0; okc = 0
    while okc < N and time.time() - t0 < TLIM:
        tried += 1
        d = rng.choice([1, -1])
        plan = C.guided_plan(rng, cid, Lt, d) if MODE == 'guided' else C.random_plan(rng, Lt, {cid}, d)
        if plan is None: continue
        v, cerr, herr, L = plan.solve(d * 2 * math.pi, Lt)
        if cerr > 3 or herr > 0.02: continue
        x, y, k, marks = plan.build(v)
        ha = ConvexHull(np.c_[x, y]).volume
        if ha > HMAX: nhull += 1; continue
        sc = C.self_clear(x, y)
        if sc < 45: continue
        okc += 1
        nm = int(round(plan.endpoint_main if hasattr(plan, 'endpoint_main') else 0))
        cost, rot, tx, ty = C.place(S, x, y, hw, centre=centre, span=span, pit=pit, nmain=int(marks[0][2] / C.DS))
        X, Y = C.transform(x, y, rot, tx, ty)
        out.append(dict(hull=float(ha / S['hull_area']), cost=cost, L=float(len(x) * C.DS), clear=float(sc), names=[s[2] for s in plan.segs if s[0] == 'P'], x=X.tolist(), y=Y.tolist(), k=k.tolist(), dir=d, marks=marks))
    out.sort(key=lambda r: r['cost'])
    print("%s: tried %d, too wide %d, closed+clear %d, %.0f s; best costs %s" % (cid, tried, nhull, okc, time.time() - t0, [round(r['cost']) for r in out[:10]]))
    pickle.dump(out[:40], open('/home/claude/tl/compose/cand_%s%s.pkl' % (cid, os.environ.get('TAG', '')), 'wb'))
    return out
if __name__ == '__main__':
    run(sys.argv[1], int(sys.argv[2]), int(sys.argv[3]) if len(sys.argv) > 3 else 1)
