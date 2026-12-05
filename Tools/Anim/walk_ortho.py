# walk_ortho.py — a walk clip on the real skinned Driver mesh in true orthographic FRONT, SIDE and BACK views (no perspective:
# widths and angles can be read straight off the picture). One GIF: front | side | back, one loop of the clip. The ground line,
# a 10 cm grid at the walker's centre line (front / back: vertical lines at the centre and at the hip width), and ground ticks
# that stay where they are in the world (a planted foot stays on its tick).
#   python3 Tools/Anim/walk_ortho.py out.gif [clip.npz | pack]            (default: the pack's DWalk)
#   python3 Tools/Anim/walk_ortho.py out.png clip.npz 12,28                (frames, as a still strip, no GIF)
import sys, os
import numpy as np
from PIL import Image, ImageDraw
import retarget_bvh as R, meshview as MV, walk_mesh_preview as WP
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'People2'))
import raster  # noqa: E402

HALF = 1.02            # half the picture's height, metres
CY = 0.93              # the picture's centre height


def tile(D, W, view, dz, size, ticks, hip=0.1157, label=None):
    w, h = size; HALF_, CY_ = HALF, CY
    if view.startswith('hands'): HALF_, CY_ = 0.40, 0.98; view = view.split('_')[1]       # the arms and hands close up (front / side)
    if view == 'side': eye = np.array([5.0, CY_, dz]); at = np.array([0, CY_, dz])
    elif view == 'front': eye = np.array([0.0, CY_, dz + 5.0]); at = np.array([0, CY_, dz])
    else: eye = np.array([0.0, CY_, dz - 5.0]); at = np.array([0, CY_, dz])
    cam = raster.look(eye, at); _, r, u, f = cam
    tl = [dict(P=D.skin(W), I=D.I, uv=D.uvf, img=D.img)]
    img = raster.render(tl, cam, size=size, ortho=HALF_, light=(0.35, 0.8, 0.55) if view == 'front' else (0.4, 0.8, -0.5))
    im = Image.fromarray((np.clip(img, 0, 1) * 255).astype(np.uint8)); dr = ImageDraw.Draw(im)
    sc = h / 2 / HALF_
    def scr(P):
        rel = np.asarray(P, float) - eye; return w / 2 + (rel @ r) * sc, h / 2 - (rel @ u) * sc
    # ground line, 10 cm height ticks on the left edge
    gy = scr([0, 0, dz])[1]
    if gy < h: dr.line([(0, gy), (w, gy)], fill=(70, 70, 70), width=1)
    for hh in np.arange(0.1, 2.0, 0.1):
        y = scr([0, hh, dz])[1]
        if 0 <= y < h: dr.line([(0, y), (6 if round(hh * 10) % 5 else 12, y)], fill=(150, 150, 150))
    if view == 'side':
        for zt in ticks:
            x, y = scr([0, 0, zt]); dr.line([(x, y), (x, y + 9)], fill=(60, 60, 60), width=2)
    else:
        for xx, col in ((0.0, (190, 70, 70)), (hip, (120, 120, 190)), (-hip, (120, 120, 190))):
            x, _ = scr([xx, 0, dz]); dr.line([(x, 0), (x, h)], fill=col, width=1)
    if label: dr.text((8, 6), label, fill=(30, 30, 30))
    return im


def render(out, clip, views=('front', 'side', 'back'), size=(300, 560), frames=None):
    G = R.GameSkel(); D = MV.DriverMesh()
    N = len(clip['q']); v = clip['stride'] / (N / clip['fps'])
    nt = 12; sp = clip['stride'] / nt; ticks = [k * sp for k in range(-40, 80)]
    idx = list(range(N)) if frames is None else frames
    out_f = []
    for i in idx:
        W = G.world(clip['q'][i % N], clip['p'][i % N]); dz = v * i / clip['fps']; W[:, 2, 3] += dz
        f = Image.new('RGB', (size[0] * len(views), size[1]))
        for m, vw in enumerate(views):
            f.paste(tile(D, W, vw, dz, size, ticks, label='%s   %d/%d' % (vw.upper(), i % N + 1, N)), (m * size[0], 0))
        out_f.append(f); print('.', end='', flush=True)
    if out.lower().endswith('.gif'):
        out_f[0].save(out, save_all=True, append_images=out_f[1:], duration=int(1000 / clip['fps']), loop=0, optimize=True)
    else:
        s = Image.new('RGB', (out_f[0].width, out_f[0].height * len(out_f)))
        for k, t in enumerate(out_f): s.paste(t, (0, k * t.height))
        s.save(out)
    print('\nwrote', out, len(out_f), 'frames')


if __name__ == '__main__':
    out = sys.argv[1]; src = sys.argv[2] if len(sys.argv) > 2 else 'pack'
    if src.endswith('.npz'):
        d = np.load(src); clip = dict(q=d['q'], p=d['p'], fps=float(d['fps']), T=float(d['T']), stride=float(d['stride']))
    else: clip = WP.read_pack()['DWalk']
    fr = [int(a) for a in sys.argv[3].split(',')] if len(sys.argv) > 3 and sys.argv[3] != 'all' else None
    vw = tuple(sys.argv[4].split(',')) if len(sys.argv) > 4 else ('front', 'side', 'back')
    sz = (360, 400) if vw[0].startswith('hands') else (300, 560)
    render(out, clip, views=vw, size=sz, frames=fr)
