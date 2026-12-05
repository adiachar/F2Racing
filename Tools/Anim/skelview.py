# skelview.py — bare-skeleton previews of a clip on the game skeleton (stick figure, PIL): side, front and 3/4 views,
# ground grid, footprints, a GIF. Cheap: no mesh, no build. Left limbs blue, right red.
import numpy as np
from PIL import Image, ImageDraw, ImageFont

BONES = [(0, 1), (1, 2), (2, 3), (3, 4), (4, 5), (3, 6), (6, 7), (7, 8), (8, 9), (3, 10), (10, 11), (11, 12), (12, 13),
         (0, 14), (14, 15), (15, 16), (16, 17), (0, 18), (18, 19), (19, 20), (20, 21)]
LEFT = {6, 7, 8, 9, 14, 15, 16, 17}; RIGHT = {10, 11, 12, 13, 18, 19, 20, 21}
COL_L, COL_R, COL_C = (40, 110, 230), (225, 60, 50), (60, 60, 66)


def view_mat(yaw, pitch):
    """camera rotation: yaw about y (0 = looking along -x from +x: the side view), pitch down (deg)"""
    a, b = np.radians(yaw), np.radians(pitch)
    f = np.array([-np.cos(b) * np.cos(a), -np.sin(b), -np.cos(b) * np.sin(a)])  # forward (into the screen)
    r = np.cross([0, 1, 0], f); r /= np.linalg.norm(r); u = np.cross(f, r)
    return np.stack([r, u, f])


def draw_frame(Ws, views, size=(300, 380), scale=170, centre=(0, 0.9, 0), ground=0.0, trail=None, labels=None, extra=None):
    """Ws: list of (22,4,4) world matrices (several figures); views: list of (yaw, pitch); returns a PIL image"""
    W_, H_ = size; out = Image.new('RGB', (W_ * len(views), H_), (238, 238, 234))
    d = ImageDraw.Draw(out)
    c = np.asarray(centre, float)
    for vi, (yaw, pitch) in enumerate(views):
        R = view_mat(yaw, pitch); ox = vi * W_
        def P(p):
            q = R @ (np.asarray(p, float) - c); return (ox + W_ / 2 + q[0] * scale, H_ * 0.55 - q[1] * scale, q[2])
        # ground grid (0.5 m)
        gx, gz = np.round(c[0] * 2) / 2, np.round(c[2] * 2) / 2   # (the grid follows the camera, 0.5 m cells)
        for g in np.arange(-2.5, 2.51, 0.5):
            a = P((gx + g, ground, gz - 2.5)); b = P((gx + g, ground, gz + 2.5)); d.line([a[:2], b[:2]], fill=(205, 205, 200), width=1)
            a = P((gx - 2.5, ground, gz + g)); b = P((gx + 2.5, ground, gz + g)); d.line([a[:2], b[:2]], fill=(205, 205, 200), width=1)
        if trail is not None:
            for p in trail:
                a = P(p); d.ellipse([a[0] - 2, a[1] - 2, a[0] + 2, a[1] + 2], fill=(150, 150, 150))
        if extra is not None: extra(d, P)
        for W in Ws:
            pos = W[:, :3, 3]
            segs = []
            for a, b in BONES:
                pa, pb = P(pos[a]), P(pos[b]); col = COL_L if b in LEFT else COL_R if b in RIGHT else COL_C
                segs.append(((pa[2] + pb[2]) / 2, pa, pb, col, 7 if b in (14, 18, 15, 19, 1, 2, 3) else 5))
            for z, pa, pb, col, w in sorted(segs, key=lambda s: -s[0]):
                d.line([pa[:2], pb[:2]], fill=col, width=w)
            for j in range(22):
                p = P(pos[j]); r = 3
                d.ellipse([p[0] - r, p[1] - r, p[0] + r, p[1] + r], fill=(30, 30, 30))
            # head: a circle round a point 11 cm above the head joint
            hp = pos[5] + W[5][:3, :3] @ np.array([0, 0.0, 0]) + np.array([0, 0.11, 0.02])
            h = P(hp); r = 0.115 * scale
            d.ellipse([h[0] - r, h[1] - r, h[0] + r, h[1] + r], outline=COL_C, width=3)
        if labels: d.text((ox + 8, 6), labels[vi], fill=(90, 90, 90))
    return out


def save_gif(frames, path, fps):
    frames[0].save(path, save_all=True, append_images=frames[1:], duration=int(round(1000 / fps)), loop=0, optimize=True)
