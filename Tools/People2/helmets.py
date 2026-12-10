# helmets.py — the driver helmet designs (Adi, Dec 6: "different helmet designs which match the teams, and others I can
# choose from, in a Helmet section of the Driver menu"; Adi, Dec 6 later: "this is how Formula One helmets look like: brand,
# stickers... all of yours look cartoonish. It is a professional game").
#
# The helmet is the pack driver's own mesh (regions 14 shell, 15 brow band, 16 visor; arms.bytes HelmetNear / HelmetFar and
# people2.bytes "Driver" share its UV layout: the shell lives in the atlas rectangle u 0..0.25, v 0..0.5). A design is a
# texture cell painted over that rectangle (people2_helm.png, 4 x 4 cells): R, G, B = how much of the 1st, 2nd, 3rd accent
# colour (the rest is the base shell colour), A = ink (0.5 none, 0 black .. 1 white, any opacity). The colours come from
# the driver's palette at run time (People.cs), so every team helmet is its design in the team's colours.
#
# The art is drawn flat on a paint canvas (helm_canvas.py: a side-view map of the shell, mirrored to the other cheek) by
# the design functions in helm_designs.py: layered livery shapes, tone-on-tone pin-lines, the invented sponsors of the
# cars (Tools/CarDecals), the team's own badge and name (Tools/People2/helm_logos), then baked into the mesh's UV cells here.
# This file is also the preview renderer (a small z-buffer on the real mesh) and the shader's twin.
#
#   python3 Tools/People2/helmets.py bake                 # writes Assets/Resources/People2/people2_helm.png
#   python3 Tools/People2/helmets.py sheet OUT_DIR        # preview sheets (team helmets, free designs)
#   python3 Tools/People2/helmets.py one NAME OUT.png     # one design from six views, large
#   python3 Tools/People2/helmets.py grid OUT.png         # the canvas map on the helmet (to place things)
#
# PlayerHelmet.cs lists the same designs in the same order (cell index = row-major in the PNG, 4 x 4 cells).
import os, struct, sys, math
import numpy as np
import cv2
from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, '..', '..'))
ARMS = os.path.join(REPO, 'Assets/Resources/People2/arms.bytes')
OUTPNG = os.path.join(REPO, 'Assets/Resources/People2/people2_helm.png')
sys.path.insert(0, HERE)
import helm_canvas as hc

# the helmet's atlas rectangle (Unity uv, v up) and the mask size per design
U0, V0, U1, V1 = 0.0, 0.0, 0.25, 0.5
CS = 768
GRID = 4                              # 4 x 4 cells of CS = 2048 x 2048
CENTRE = np.array([0.0, 0.006, -0.013])
SCALE = 0.145                         # helmet-frame metres per unit of the pattern space (a sphere of ~1 round the shell)


# ------------------------------------------------------------------------------------------------ the helmet mesh
def load_helmet(lod=0):
    d = open(ARMS, 'rb').read(); o = 4

    def u(f):
        nonlocal o
        s = struct.calcsize(f); v = struct.unpack_from(f, d, o); o += s; return v
    u('<iii'); u('<3f'); o += 8 * 16 * 4
    n = u('<i')[0]; parts = []
    for i in range(n):
        nv, nt = u('<ii')
        P = np.frombuffer(d, '<f4', nv * 3, o).reshape(nv, 3).astype(float); o += nv * 12
        N = np.frombuffer(d, np.int8, nv * 3, o).reshape(nv, 3).astype(float); o += nv * 3
        UV = np.frombuffer(d, '<u2', nv * 2, o).reshape(nv, 2) / 65535.0; o += nv * 4
        R = np.frombuffer(d, np.uint8, nv, o); o += nv; o += nv * 2; o += nv * 8
        I = np.frombuffer(d, '<u2', nt * 3, o).reshape(nt, 3).astype(int); o += nt * 6
        parts.append(dict(P=P, N=N / (np.linalg.norm(N, axis=1, keepdims=True) + 1e-9), UV=UV, R=R, I=I))
    return parts[3 + lod]


# ------------------------------------------------------------------------------------------------ baking positions
def bake_positions(H, cs=CS):
    """3D position and normal of every texel of the helmet's uv rectangle (padded 8 px past the islands)"""
    pos = np.zeros((cs, cs, 3)); nor = np.zeros((cs, cs, 3)); ok = np.zeros((cs, cs), bool)
    UV = H['UV']; P = H['P']; N = H['N']
    X = (UV[:, 0] - U0) / (U1 - U0) * cs
    Y = (1.0 - (UV[:, 1] - V0) / (V1 - V0)) * cs          # image row 0 = v 1
    for a, b, c in H['I']:
        if H['R'][a] == 16 or H['R'][b] == 16 or H['R'][c] == 16: continue   # (the visor: one uv point)
        xs = np.array([X[a], X[b], X[c]]); ys = np.array([Y[a], Y[b], Y[c]])
        x0 = max(int(math.floor(xs.min())) - 1, 0); x1 = min(int(math.ceil(xs.max())) + 1, cs - 1)
        y0 = max(int(math.floor(ys.min())) - 1, 0); y1 = min(int(math.ceil(ys.max())) + 1, cs - 1)
        if x1 < x0 or y1 < y0: continue
        den = (ys[1] - ys[2]) * (xs[0] - xs[2]) + (xs[2] - xs[1]) * (ys[0] - ys[2])
        if abs(den) < 1e-9: continue
        gx, gy = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
        w0 = ((ys[1] - ys[2]) * (gx - xs[2]) + (xs[2] - xs[1]) * (gy - ys[2])) / den
        w1 = ((ys[2] - ys[0]) * (gx - xs[2]) + (xs[0] - xs[2]) * (gy - ys[2])) / den
        w2 = 1 - w0 - w1
        e = -0.02                                         # (a touch past the edge: no pin-holes between triangles)
        ins = (w0 >= e) & (w1 >= e) & (w2 >= e)
        if not ins.any(): continue
        sl = (slice(y0, y1 + 1), slice(x0, x1 + 1))
        pp = w0[..., None] * P[a] + w1[..., None] * P[b] + w2[..., None] * P[c]
        nn = w0[..., None] * N[a] + w1[..., None] * N[b] + w2[..., None] * N[c]
        m = ins
        pos[sl][m] = pp[m]; nor[sl][m] = nn[m]; ok[sl] |= m
    # pad: grow the valid texels 10 px (each pass takes the mean of the valid 8-neighbours)
    for _ in range(14):
        acc = np.zeros_like(pos); an = np.zeros_like(nor); cnt = np.zeros((cs, cs))
        for dy in (-1, 0, 1):
            for dx in (-1, 0, 1):
                if dy == 0 and dx == 0: continue
                v = np.roll(ok, (dy, dx), (0, 1)); acc += np.roll(pos, (dy, dx), (0, 1)) * v[..., None]
                an += np.roll(nor, (dy, dx), (0, 1)) * v[..., None]; cnt += v
        new = (~ok) & (cnt > 0)
        pos[new] = acc[new] / cnt[new][:, None]; nor[new] = an[new] / cnt[new][:, None]; ok |= new
    return pos, nor, ok


def srgb2lin(c): return np.power(np.asarray(c, float), 2.2)


def lin2srgb(c): return np.power(np.clip(c, 0, 1), 1 / 2.2)


def sample(tex, uv):                                     # tex (h, w, 4) float, uv (n,2) in the cell rect (Unity, v up); bilinear
    h, w = tex.shape[:2]
    x = (uv[:, 0] - U0) / (U1 - U0) * w - 0.5; y = (1.0 - (uv[:, 1] - V0) / (V1 - V0)) * h - 0.5
    x0 = np.clip(np.floor(x).astype(int), 0, w - 1); y0 = np.clip(np.floor(y).astype(int), 0, h - 1)
    x1 = np.clip(x0 + 1, 0, w - 1); y1 = np.clip(y0 + 1, 0, h - 1)
    fx = np.clip(x - x0, 0, 1)[:, None]; fy = np.clip(y - y0, 0, 1)[:, None]
    return (tex[y0, x0] * (1 - fx) * (1 - fy) + tex[y0, x1] * fx * (1 - fy) + tex[y1, x0] * (1 - fx) * fy + tex[y1, x1] * fx * fy)


def gbuffer(H, az, el, size=360, dist=0.80, fov=26.0):
    """rasterise the helmet once from a view: per pixel uv, normal, position, region (-1 = empty)"""
    az, el = math.radians(az), math.radians(el)
    eye = CENTRE + dist * np.array([math.sin(az) * math.cos(el), math.sin(el), math.cos(az) * math.cos(el)])
    f = CENTRE - eye; f /= np.linalg.norm(f); up = np.array([0, 1.0, 0]); r = np.cross(up, f); r /= np.linalg.norm(r); u = np.cross(f, r)
    P = H['P']; rel = P - eye
    x = rel @ r; y = rel @ u; z = rel @ f
    k = (size / 2) / math.tan(math.radians(fov) / 2)
    sx = size / 2 + x / z * k; sy = size / 2 - y / z * k
    uvb = np.zeros((size, size, 2)); nb = np.zeros((size, size, 3)); pb = np.zeros((size, size, 3)); zb = np.full((size, size), np.inf)
    rb = np.full((size, size), -1)
    N = H['N']; UV = H['UV']; R = H['R']
    for a, b, c in H['I']:
        # back faces: the face normal against the view (the mesh's own normals)
        nv = N[a] + N[b] + N[c]
        if np.dot(nv, eye - P[a]) <= 0: continue
        xs = np.array([sx[a], sx[b], sx[c]]); ys = np.array([sy[a], sy[b], sy[c]])
        x0 = max(int(math.floor(xs.min())), 0); x1 = min(int(math.ceil(xs.max())), size - 1)
        y0 = max(int(math.floor(ys.min())), 0); y1 = min(int(math.ceil(ys.max())), size - 1)
        if x1 < x0 or y1 < y0: continue
        den = (ys[1] - ys[2]) * (xs[0] - xs[2]) + (xs[2] - xs[1]) * (ys[0] - ys[2])
        if abs(den) < 1e-9: continue
        gx, gy = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
        w0 = ((ys[1] - ys[2]) * (gx - xs[2]) + (xs[2] - xs[1]) * (gy - ys[2])) / den
        w1 = ((ys[2] - ys[0]) * (gx - xs[2]) + (xs[0] - xs[2]) * (gy - ys[2])) / den
        w2 = 1 - w0 - w1
        ins = (w0 >= 0) & (w1 >= 0) & (w2 >= 0)
        if not ins.any(): continue
        zz = w0 * z[a] + w1 * z[b] + w2 * z[c]
        sub = zb[y0:y1 + 1, x0:x1 + 1]; ok = ins & (zz < sub)
        if not ok.any(): continue
        sl = (slice(y0, y1 + 1), slice(x0, x1 + 1))
        zb[sl][ok] = zz[ok]
        uvb[sl][ok] = (w0[..., None] * UV[a] + w1[..., None] * UV[b] + w2[..., None] * UV[c])[ok]
        nb[sl][ok] = (w0[..., None] * N[a] + w1[..., None] * N[b] + w2[..., None] * N[c])[ok]
        pb[sl][ok] = (w0[..., None] * P[a] + w1[..., None] * P[b] + w2[..., None] * P[c])[ok]
        rb[sl][ok] = R[a]
    return dict(uv=uvb, n=nb, p=pb, reg=rb, eye=eye, size=size)




# ------------------------------------------------------------------------------------------------ canvas -> cell
def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1); return t * t * (3 - 2 * t)


def plane_of(pos):
    """texel position (helmet frame) -> canvas plane (a, b) in rad and the side (0 right, 1 left)"""
    q = (pos - CENTRE) / SCALE
    r = np.linalg.norm(q, axis=-1) + 1e-9; d = q / r[..., None]
    rho = np.minimum(np.arccos(np.clip(np.abs(d[..., 0]), 0, 1)), hc.RMAX - 0.03)
    phi = np.arctan2(d[..., 1], d[..., 2])
    return rho * np.cos(phi), rho * np.sin(phi), (q[..., 0] < 0).astype(int)


def bake_cell(pos, ok, res, brow=None, bmask=None):
    """sample the (right, left) canvas results at every texel of the cell -> (cs, cs, 4) float"""
    a, b, side = plane_of(pos)
    mx = (hc.N / 2 + a * hc.K - 0.5).astype(np.float32); my = (hc.N / 2 - b * hc.K - 0.5).astype(np.float32)
    out = np.zeros(pos.shape[:2] + (4,), np.float32)
    for s in (0, 1):
        src = cv2.GaussianBlur(res[s], (0, 0), 1.0)
        v = cv2.remap(src, mx, my, cv2.INTER_LINEAR, borderMode=cv2.BORDER_REPLICATE)
        out = np.where((side == s)[..., None], v, out)
    out[~ok] = (0, 0, 0, 0.5)
    if brow is not None: out = np.where(bmask[..., None], brow, out)
    # every helmet: the black rubber seal round the neck opening
    k = smooth(-0.117, -0.128, pos[..., 1])
    sgn = (out[..., 3] - 0.5) * 2.0
    out[..., 3] = 0.5 + 0.5 * (sgn * (1 - k) - 0.96 * k)
    out[..., 0:3] *= (1 - k)[..., None]
    return out


def brow_mask(H, cs=CS, grow=9):
    """the cell texels of the brow band island (region 15: the visor-header strip), grown a few texels for the padding"""
    UV = H['UV']; I = H['I']; R = H['R']
    m = np.zeros((cs, cs), np.uint8)
    X = UV[:, 0] / (U1 - U0) * cs; Y = (1.0 - (UV[:, 1] - V0) / (V1 - V0)) * cs
    for a, b, c in I:
        if R[a] == 15 and R[b] == 15 and R[c] == 15:
            cv2.fillConvexPoly(m, np.round(np.array([[X[a], Y[a]], [X[b], Y[b]], [X[c], Y[c]]])).astype(np.int32), 1)
    k = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (2 * grow + 1, 2 * grow + 1))
    return cv2.dilate(m, k) > 0


class CellPaint:
    """a cell-sized canvas in texel coordinates, for the brow strip (its own thin island of the mesh's uv)"""
    def __init__(self, cs=CS):
        self.cs = cs
        self.w = np.zeros((4, cs, cs), np.float32); self.w[0] = 1
        self.white = np.zeros((cs, cs), np.float32); self.black = np.zeros((cs, cs), np.float32)

    def paint(self, m, cid, op=1.0):
        m = m * op
        self.w *= (1 - m)[None]; self.w[cid] += m
        self.white *= (1 - m); self.black *= (1 - m)

    def ink(self, m, kind, op=1.0):
        m = m * op
        if kind == 'w': self.white = self.white * (1 - m) + m; self.black *= (1 - m)
        else: self.black = self.black * (1 - m) + m; self.white *= (1 - m)

    def rect(self, x0, y0, x1, y1):
        m = np.zeros((self.cs, self.cs), np.float32); cv2.rectangle(m, (int(x0), int(y0)), (int(x1), int(y1)), 1.0, -1); return m

    def put(self, img, x, y, h, ang=0.0, ink='w', cid=None, op=1.0):
        ih, iw = img.shape[:2]; sc = h / ih
        nw, nh = max(2, int(round(iw * sc))), max(2, int(round(h)))
        it = cv2.resize(img, (nw, nh), interpolation=cv2.INTER_AREA).astype(np.float32) / 255.0
        m = np.zeros((self.cs, self.cs), np.float32)
        x0 = int(round(x - nw / 2)); y0 = int(round(y - nh / 2))
        sx0, sy0 = max(0, -x0), max(0, -y0); dx0, dy0 = max(0, x0), max(0, y0)
        w_ = min(nw - sx0, self.cs - dx0); h_ = min(nh - sy0, self.cs - dy0)
        if w_ > 0 and h_ > 0: m[dy0:dy0 + h_, dx0:dx0 + w_] = it[sy0:sy0 + h_, sx0:sx0 + w_]
        if cid is not None: self.paint(m, cid, op)
        else: self.ink(m, ink, op)

    def result(self):
        r = np.zeros((self.cs, self.cs, 4), np.float32)
        r[..., 0:3] = np.clip(self.w[1:4].transpose(1, 2, 0), 0, 1)
        r[..., 3] = 0.5 + 0.5 * (self.white - self.black)
        return r


def atlas_png(cells):
    img = np.zeros((GRID * CS, GRID * CS, 4), np.uint8); img[..., 3] = 128
    for i, m in enumerate(cells):
        if m is None: continue
        cx, cy = i % GRID, i // GRID
        img[cy * CS:(cy + 1) * CS, cx * CS:(cx + 1) * CS] = np.round(np.clip(m, 0, 1) * 255).astype(np.uint8)
    return img


# ------------------------------------------------------------------------------------------------ preview renderer
def env(R):
    """a studio: a bright overhead soft box, a small window on the left, a dim card on the right, a dark floor, a pale sky"""
    y = R[..., 1:2]; x = R[..., 0:1]; z = R[..., 2:3]
    sky = np.array([0.50, 0.57, 0.70]); floor = np.array([0.07, 0.065, 0.065])
    c = floor + (sky - floor) * smooth(-0.30, 0.60, y)
    top = smooth(0.84, 0.93, y) * (1 - smooth(0.20, 0.40, np.abs(x))) * (1 - smooth(0.30, 0.55, np.abs(z)))
    win = smooth(0.60, 0.70, -x) * (1 - smooth(0.12, 0.30, np.abs(y - 0.20))) * (1 - smooth(0.25, 0.5, np.abs(z)))
    card = smooth(0.74, 0.84, x) * (1 - smooth(0.12, 0.30, np.abs(y))) * 0.35
    return c + top * 2.4 + win * 1.3 + card * np.array([1.0, 0.9, 0.8])


def luma(c): return c[..., 0:1] * 0.299 + c[..., 1:2] * 0.587 + c[..., 2:3] * 0.114


def shade(G, cell, cols, visor, free=False, bg=(0.93, 0.93, 0.94)):
    """the shader's maths on the gbuffer: albedo = base + the accents' weights, the ink, then a lacquered clear coat; the
    visor is a mirror coating (two tints, a gradient from how the surface faces the eye and the sky)"""
    S = G['size']; reg = G['reg']; has = reg >= 0
    n = G['n'] / (np.linalg.norm(G['n'], axis=2, keepdims=True) + 1e-9)
    base, c1, c2, c3 = [srgb2lin(c) for c in cols]
    uv = G['uv'].reshape(-1, 2)
    m = sample(cell, uv).reshape(S, S, 4)
    alb = base + m[..., 0:1] * (c1 - base) + m[..., 1:2] * (c2 - base) + m[..., 2:3] * (c3 - base)
    ln = (m[..., 3:4] - 0.5) * 2.0
    kk = np.clip(np.abs(ln) - 0.02, 0, 1) * 1.02
    white = srgb2lin((0.93, 0.93, 0.94)); black = srgb2lin((0.025, 0.025, 0.03))
    if free:       # light ink on a light colour turns dark, dark ink on a dark colour turns light
        lm = luma(alb)
        white = np.where(lm > 0.50, black * 1.6, white)
        black = np.where(lm < 0.012, white * 0.9, black)
    lc = np.where(ln > 0, white, black)
    alb = alb * (1 - kk) + lc * kk
    vis = reg == 16
    L = np.array([0.45, 0.70, 0.55]); L /= np.linalg.norm(L)
    V = G['eye'][None, None, :] - G['p']; V /= np.linalg.norm(V, axis=2, keepdims=True) + 1e-9
    nl = np.sum(n * L, axis=2, keepdims=True); nv = np.clip(np.sum(n * V, axis=2, keepdims=True), 0, 1)
    diff = np.clip((nl + 0.25) / 1.25, 0, 1)
    sky = np.array([0.50, 0.58, 0.72]); gnd = np.array([0.22, 0.20, 0.19])
    amb = gnd + (sky - gnd) * (n[..., 1:2] * 0.5 + 0.5)
    Hh = L + V; Hh /= np.linalg.norm(Hh, axis=2, keepdims=True) + 1e-9
    R = 2 * np.sum(n * V, axis=2, keepdims=True) * n - V
    fres = 0.05 + 0.95 * (1 - nv) ** 5
    clear = 0.045 + 0.55 * fres                                                       # (a lacquer's clear coat: a soft box in the paint)
    spec = np.power(np.clip(np.sum(n * Hh, axis=2, keepdims=True), 0, 1), 90) * 1.4 * np.clip(nl * 4, 0, 1)
    rim = (1 - nv) ** 3 * 0.22 * np.array([0.8, 0.9, 1.0])
    col = alb * (diff * 1.10 + amb * 0.70) * (1 - clear * 0.5) + env(R) * clear + spec + rim * (alb + 0.15)
    # the visor: smoked glass under a dichroic mirror coat; vv = 0 at its lower edge .. 1 at the top (the game's vertex colour)
    t1 = srgb2lin(visor[0]); t2 = srgb2lin(visor[1]); strip = srgb2lin(visor[2]) if len(visor) > 2 else None
    P_ = G['p']; vv = np.clip((P_[..., 1:2] + 0.034) / 0.064, 0, 1)
    e = env(R)
    grad = smooth(0.0, 0.85, vv * 0.8 + (R[..., 1:2] * 0.5 + 0.5) * 0.35)
    tint = t2 + (t1 - t2) * grad
    vcol = tint * (0.14 + 0.85 * e) * (0.55 + 0.45 * vv) + tint * 0.12 * diff + spec * 1.1 + e * (0.04 + 0.30 * fres) * (0.4 + 0.6 * tint)
    if strip is not None:
        sm_ = smooth(0.80, 0.84, vv)
        scol = strip * (diff * 0.9 + amb * 0.6) + e * 0.04
        vcol = vcol * (1 - sm_) + scol * sm_
    col = np.where(vis[..., None], vcol, col)
    img = lin2srgb(col / (1 + 0.28 * col))
    out = np.where(has[..., None], img, np.array(bg))
    return (out * 255).astype(np.uint8)


# ------------------------------------------------------------------------------------------------ sheets
def font(sz):
    for p in ('/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf', '/usr/share/fonts/truetype/liberation/LiberationSans-Bold.ttf'):
        if os.path.exists(p): return ImageFont.truetype(p, sz)
    return ImageFont.load_default()


def render_views(H, cell, cols, visor, views, free=False, ss=2):
    """one design from several gbuffers (each rendered at ss x and reduced)"""
    out = []
    for G in views:
        im = shade(G, cell, cols, visor, free)
        S = G['size'] // ss
        out.append(np.asarray(Image.fromarray(im).resize((S, S), Image.LANCZOS)))
    return out


def sheet(path, entries, views, tile, ncols, title):
    """entries: [(name, cell, cols, visor, free)]; each shown from every view, ncols entries per row"""
    f = font(18); per = tile * len(views); lab = 30
    rows = (len(entries) + ncols - 1) // ncols
    W = ncols * per; Hh = 54 + rows * (tile + lab)
    out = Image.new('RGB', (W, Hh), (236, 236, 238)); dr = ImageDraw.Draw(out); dr.text((14, 12), title, font=font(24), fill=(20, 20, 24))
    for i, (name, cell, cols, visor, free) in enumerate(entries):
        x = (i % ncols) * per; y = 54 + (i // ncols) * (tile + lab)
        for k, im in enumerate(render_views(None, cell, cols, visor, views, free)):
            out.paste(Image.fromarray(im).resize((tile, tile), Image.LANCZOS), (x + k * tile, y))
        dr.text((x + 10, y + tile + 3), name, font=f, fill=(20, 20, 24))
    out.save(path); return out


def cells_for(designs, pos, ok, only=None):
    """bake every design (or those named in `only`) -> {name: cell}"""
    res = {}
    bm = brow_mask(load_helmet(0))
    for d in designs:
        if only and d.name not in only: continue
        cv = hc.Design()
        d.draw(cv)
        cp = CellPaint()
        if getattr(d, 'brow', None): d.brow(cp)
        res[d.name] = bake_cell(pos, ok, cv.result(), cp.result() if getattr(d, 'brow', None) else None, bm)
        print('  baked', d.name, flush=True)
    return res


def main():
    import helm_designs as hd
    cmd = sys.argv[1] if len(sys.argv) > 1 else 'sheet'
    H = load_helmet(0)
    cp = '/tmp/h3/pos_%d.npz' % CS
    if os.path.exists(cp):
        z = np.load(cp); pos, nor, ok = z['pos'], z['nor'], z['ok']
    else:
        pos, nor, ok = bake_positions(H); os.makedirs('/tmp/h3', exist_ok=True); np.savez(cp, pos=pos, nor=nor, ok=ok)
    if cmd == 'grid':
        cv = hc.Design(); hd.draw_grid(cv)
        cell = bake_cell(pos, ok, cv.result())
        V = [gbuffer(H, az, el, 700) for az, el in ((90, 4), (45, 10), (0, 8), (180, 8), (90, 80), (270, 4))]
        ims = render_views(H, cell, ((0.8, 0.8, 0.82), (0.9, 0.1, 0.1), (0.1, 0.3, 0.9), (0.1, 0.7, 0.2)), ((0.3, 0.3, 0.35),) * 2, V, ss=2)
        W = Image.new('RGB', (350 * 3, 350 * 2))
        for i, im in enumerate(ims): W.paste(Image.fromarray(im), ((i % 3) * 350, (i // 3) * 350))
        W.save(sys.argv[2] if len(sys.argv) > 2 else '/tmp/h3/grid.png'); return
    only = None
    if cmd in ('one',): only = {sys.argv[2]}
    cells = cells_for(hd.DESIGNS, pos, ok, only)
    if cmd == 'bake':
        out = [None] * 16
        for d in hd.DESIGNS: out[d.cell] = cells[d.name]
        Image.fromarray(atlas_png(out), 'RGBA').save(OUTPNG, optimize=True); print('wrote', OUTPNG); return
    if cmd == 'one':
        d = [x for x in hd.DESIGNS if x.name == sys.argv[2]][0]
        V = [gbuffer(H, az, el, 900) for az, el in ((90, 4), (45, 10), (0, 8), (135, 12), (180, 8), (270, 4))]
        ims = render_views(H, cells[d.name], d.cols, d.visor, V, d.free, ss=2)
        W = Image.new('RGB', (450 * 3, 450 * 2))
        for i, im in enumerate(ims): W.paste(Image.fromarray(im), ((i % 3) * 450, (i // 3) * 450))
        W.save(sys.argv[3] if len(sys.argv) > 3 else '/tmp/h3/one.png'); return
    out = sys.argv[2] if len(sys.argv) > 2 else '/tmp/h3/out'; os.makedirs(out, exist_ok=True)
    V = [gbuffer(H, 38, 10, 520), gbuffer(H, 90, 6, 520), gbuffer(H, 150, 24, 520)]
    tm = [(d.name, cells[d.name], d.cols, d.visor, d.free) for d in hd.DESIGNS if not d.free]
    fr = [(d.name, cells[d.name], d.cols, d.visor, d.free) for d in hd.DESIGNS if d.free]
    if tm: sheet(os.path.join(out, 'team_helmets.png'), tm, V, 330, 1 if len(tm) < 3 else 2, 'Team helmets: front, side, back')
    if fr: sheet(os.path.join(out, 'free_designs.png'), fr, V, 330, 2, 'Free designs (colours changeable)')
    print('done', out)


if __name__ == '__main__':
    main()
