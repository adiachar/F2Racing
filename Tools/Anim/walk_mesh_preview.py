# walk_mesh_preview.py — the game's walk clip (anim.bytes DWalk) on the real skinned Driver mesh, walking over a checker
# floor (the camera follows), side and front three-quarter views. GIF for Adi.
#   python3 Tools/Anim/walk_mesh_preview.py out.gif [cycles]               (the pack's DWalk)
#   python3 Tools/Anim/walk_mesh_preview.py out.gif 1 39_01:A 82_12:B      (candidate takes in $MOCAP, side by side)
import sys, struct, os
import numpy as np
from PIL import Image, ImageDraw
import retarget_bvh as R, meshview as MV, mocap_walk as M
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'People2'))
import raster  # noqa: E402

PACK = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'Assets', 'Resources', 'People2', 'anim.bytes')


def read_pack(path=PACK):
    b = open(path, 'rb').read(); o = 4 + 8
    nj = 22
    for _ in range(2):
        n, = struct.unpack_from('<I', b, o); o += 4 + n
    nb, = struct.unpack_from('<i', b, o); o += 4
    nc, = struct.unpack_from('<i', b, o); o += 4
    clips = {}
    for _ in range(nc):
        ln = b[o]; o += 1; name = b[o:o + ln].decode(); o += ln
        fps, n, loop, stride = struct.unpack_from('<fiBf', b, o); o += 13
        q = np.frombuffer(b, '<i2', n * nj * 4, o).reshape(n, nj, 4) / 32767.0; o += n * nj * 8
        p = np.frombuffer(b, '<f4', n * 3, o).reshape(n, 3).astype(float); o += n * 12
        clips[name] = dict(fps=fps, q=q, p=p, loop=bool(loop), stride=stride)
    return clips


def floor(cz, half=6.0, sq=0.5):
    P = []; I = []; C = []
    z0 = np.floor((cz - half) / sq) * sq
    for ix in range(int(2 * half / sq)):
        for iz in range(int(2 * half / sq) + 2):
            x = -half + ix * sq; z = z0 + iz * sq; k = len(P)
            P += [(x, 0, z), (x + sq, 0, z), (x + sq, 0, z + sq), (x, 0, z + sq)]
            I += [(k, k + 2, k + 1), (k, k + 3, k + 2)]
            c = (0.80, 0.80, 0.78) if (ix + int(round(z / sq))) % 2 else (0.62, 0.63, 0.62)
            C += [c, c]
    return dict(P=np.array(P, float), I=np.array(I), col=np.array(C), both=True)


def render_walks(out, clips, cycles=2, views=None):
    """clips: [(label, clip)]; one tile per clip and view, the camera following each"""
    G = R.GameSkel(); D = MV.DriverMesh()
    views = views or [('side', np.array([3.2, 1.1, 0.0]), 34), ('front 3/4', np.array([-1.9, 1.3, 2.7]), 34)]
    n = max(len(c['q']) for _, c in clips) * cycles; frames = []
    tw, th = 300, 400
    for i in range(n):
        f = Image.new('RGB', (tw * len(views) * len(clips), th))
        for k, (label, clip) in enumerate(clips):
            N = len(clip['q']); v = clip['stride'] / (N / clip['fps'])
            W = G.world(clip['q'][i % N], clip['p'][i % N]); dz = v * i / clip['fps']; W[:, 2, 3] += dz
            for m, (name, off, fov) in enumerate(views):
                at = np.array([0, 0.9, dz]); eye = at + off - [0, 0.9 - 1.0, 0]
                img = D.render(W, eye, at, size=(tw, th), fov=fov, extra=[floor(dz)])
                im = Image.fromarray((np.clip(img, 0, 1) * 255).astype(np.uint8))
                ImageDraw.Draw(im).text((8, 6), ('%s  ' % label if label else '') + name, fill=(40, 40, 40))
                f.paste(im, ((k * len(views) + m) * tw, 0))
        frames.append(f); print('.', end='', flush=True)
    fps = clips[0][1]['fps']
    frames[0].save(out, save_all=True, append_images=frames[1:], duration=int(1000 / fps), loop=0, optimize=True)
    print('\nwrote', out, len(frames), 'frames')


def main(out, cycles=2, takes=()):
    if takes:
        G = R.GameSkel(); mocap = os.environ.get('MOCAP', '/tmp/mocap/bvh'); clips = []
        for t in takes:
            name, label = t.split(':') if ':' in t else (t, t)
            c = M.build_walk(G, os.path.join(mocap, name + '.bvh'))
            print('  %s: speed %.2f m/s, stride %.3f m' % (label, c['stride'] / c['T'], c['stride']))
            clips.append((label, c))
        render_walks(out, clips, cycles)
    else:
        render_walks(out, [('', read_pack()['DWalk'])], cycles)


if __name__ == '__main__':
    main(sys.argv[1], int(sys.argv[2]) if len(sys.argv) > 2 else 2, sys.argv[3:])
