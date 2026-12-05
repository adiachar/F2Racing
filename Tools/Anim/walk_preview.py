# walk_preview.py — the walk candidates on the bare skeleton, walking across a grid (the camera follows), side and
# front three-quarter views, footprints where the feet were planted (no sliding = the prints stay put). GIF for Adi.
#   python3 Tools/Anim/walk_preview.py out.gif 39_01:A 35_01:B
import sys, os
import numpy as np
from PIL import Image, ImageDraw
import retarget_bvh as R, mocap_walk as M, skelview as V

MOCAP = os.environ.get('MOCAP', '/tmp/mocap/bvh')


def track(G, clip, cycles=3):
    N = len(clip['q']); v = clip['stride'] / clip['T']; fps = clip['fps']
    out = []
    for i in range(N * cycles):
        W = G.world(clip['q'][i % N], clip['p'][i % N]); W[:, 2, 3] += v * i / fps; out.append(W)
    return np.array(out), v


def main(out, specs):
    G = R.GameSkel()
    cands = []
    for s in specs:
        name, label = s.split(':')
        c = M.ground_and_lock(G, M.make_walk(os.path.join(MOCAP, name + '.bvh'), G))
        Ws, v = track(G, c)
        cands.append((label, c, Ws, v))
    n = min(len(c[2]) for c in cands)
    frames = []
    prints = [[] for _ in cands]
    for i in range(n):
        tiles = []
        for k, (label, c, Ws, v) in enumerate(cands):
            W = Ws[i]
            for an, ba in ((16, 17), (20, 21)):
                if i > 0:
                    sp = np.linalg.norm(Ws[i, ba, :3, 3] - Ws[i - 1, ba, :3, 3]) * c['fps']
                    if sp < 0.25 and Ws[i, ba, 1, 3] < 0.06: prints[k].append(Ws[i, ba, :3, 3] * [1, 0, 1])
            cz = v * i / c['fps']
            def extra(d, P, pr=prints[k]):
                for p in pr[-60:]:
                    a = P(p); d.ellipse([a[0] - 3, a[1] - 2, a[0] + 3, a[1] + 2], fill=(165, 165, 160))
            im = V.draw_frame([W], [(0, 4), (-55, 12)], size=(300, 380), scale=165, centre=(0, 0.88, cz), extra=extra,
                              labels=['%s  side' % label, '%s  front 3/4' % label])
            tiles.append(im)
        f = Image.new('RGB', (sum(t.width for t in tiles) + 8 * (len(tiles) - 1), 380), (255, 255, 255))
        x = 0
        for t in tiles: f.paste(t, (x, 0)); x += t.width + 8
        frames.append(f)
    V.save_gif(frames, out, cands[0][1]['fps'])
    for label, c, Ws, v in cands: print(label, 'stride %.2f m  speed %.2f m/s  cycle %.2f s' % (c['stride'], c['stride'] / c['T'], c['T']))


if __name__ == '__main__':
    main(sys.argv[1], sys.argv[2:])
