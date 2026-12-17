"""review.py <cid> [tag]: montage of evaluated candidates with lap/corner stats, on the site map."""
import sys, pickle, math, json, os
import numpy as np, matplotlib
matplotlib.use('Agg')
import matplotlib.pyplot as plt
sys.path.insert(0, '/home/claude/tl/compose')
import sitecost as SITE
from gen import OLD
cid = sys.argv[1]; TAG = sys.argv[2] if len(sys.argv) > 2 else ''
C = pickle.load(open('cand_%s%s.pkl' % (cid, TAG), 'rb'))
E = json.load(open('eval_%s%s.json' % (cid, TAG)))
S = SITE.build(cid)
cols = 5; rows = math.ceil(len(E) / cols)
fig, axs = plt.subplots(rows, cols, figsize=(cols * 3.6, rows * 3.9))
ext = (S['x0'], S['x0'] + S['nx'] * S['cell'], S['z0'], S['z0'] + S['nz'] * S['cell'])
bg = np.zeros((S['nz'], S['nx'], 3)) + [0.85, 0.92, 0.8]
bg[S['d_bld'] < 3] = [0.45, 0.3, 0.5]; bg[S['d_wat'] < 3] = [0.4, 0.6, 0.9]; bg[S['d_wmin'] < 3] = [0.6, 0.75, 0.95]; bg[S['d_road'] < 4] = [0.9, 0.55, 0.2]
o = OLD[cid]
for a, e in zip(axs.flat, E):
    r = C[e['q']]
    a.imshow(bg, origin='lower', extent=ext)
    a.plot(S['old'][:, 0], S['old'][:, 1], color='grey', lw=0.6)
    x = np.array(r['x']); y = np.array(r['y'])
    a.plot(np.r_[x, x[:1]], np.r_[y, y[:1]], color='k', lw=1.5); a.plot(x[0], y[0], 'o', color='red', ms=4)
    pad = 200
    a.set_xlim(min(x.min(), S['old'][:, 0].min()) - pad, max(x.max(), S['old'][:, 0].max()) + pad)
    a.set_ylim(min(y.min(), S['old'][:, 1].min()) - pad, max(y.max(), S['old'][:, 1].max()) + pad)
    a.set_aspect('equal'); a.set_xticks([]); a.set_yticks([])
    a.set_title("c%d lap %.1f/%.1f  %dc/%d  ovl %d%%" % (e['q'], e['lap'], o[0], e['corners'], o[2], e['overlap'] * 100), fontsize=8)
for a in axs.flat[len(E):]: a.axis('off')
fig.tight_layout(); fig.savefig('/home/claude/tl/compose/rev_%s%s.png' % (cid, TAG), dpi=65); print('ok')
