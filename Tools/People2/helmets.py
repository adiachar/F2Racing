# helmets.py — the driver helmet designs (Adi, Dec 6: "different helmet designs which match the teams, and others I can
# choose from, in a Helmet section of the Driver menu").
#
# The helmet is the pack driver's own mesh (regions 14 shell, 15 brow band, 16 visor; arms.bytes HelmetNear / HelmetFar and
# people2.bytes "Driver" share its UV layout: the shell lives in the atlas rectangle u 0..0.25, v 0..0.5). A design is a
# small MASK texture painted over that rectangle: R = share of the 1st accent colour, G = 2nd accent, B = 3rd accent,
# A = a pin-line (0.5 none, 0 black, 1 white). The colours come from the driver's palette at run time (People.cs), so
# the same 14 patterns can be any colours and every team helmet is a pattern in the team's colours.
#
# Every pattern is drawn in 3D (helmet-frame position, so it runs on across the three UV islands without a seam) and baked
# into the mask by walking the mesh's UV triangles, then padded past the island edges. This file is also the preview
# renderer (a small z-buffer on the real mesh) and the shader's twin: lerp(base, accents, masks) then the pin-line.
#
#   python3 Tools/People2/helmets.py bake                 # writes Assets/Resources/People2/people2_helm.png
#   python3 Tools/People2/helmets.py sheet OUT_DIR        # preview sheets (team helmets, free designs, one design all round)
#
# People.cs HelmetDesigns lists the same designs in the same order (cell index = row-major in the PNG, 4 x 4 cells).
import os, struct, sys, math
import numpy as np
from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, '..', '..'))
ARMS = os.path.join(REPO, 'Assets/Resources/People2/arms.bytes')
OUTPNG = os.path.join(REPO, 'Assets/Resources/People2/people2_helm.png')

# the helmet's atlas rectangle (Unity uv, v up) and the mask size per design
U0, V0, U1, V1 = 0.0, 0.0, 0.25, 0.5
CS = 512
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
    for _ in range(10):
        acc = np.zeros_like(pos); an = np.zeros_like(nor); cnt = np.zeros((cs, cs))
        for dy in (-1, 0, 1):
            for dx in (-1, 0, 1):
                if dy == 0 and dx == 0: continue
                v = np.roll(ok, (dy, dx), (0, 1)); acc += np.roll(pos, (dy, dx), (0, 1)) * v[..., None]
                an += np.roll(nor, (dy, dx), (0, 1)) * v[..., None]; cnt += v
        new = (~ok) & (cnt > 0)
        pos[new] = acc[new] / cnt[new][:, None]; nor[new] = an[new] / cnt[new][:, None]; ok |= new
    return pos, nor, ok


# ------------------------------------------------------------------------------------------------ the patterns
AA = 0.010                                                  # edge softness (pattern units; ~1.5 texel)


def sm(d, aa=AA):                                           # d < 0 inside -> 1
    return np.clip(0.5 - d / (2 * aa), 0, 1)


def band(v, c, w, aa=AA):                                   # |v - c| < w
    return sm(np.abs(v - c) - w, aa)


def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1); return t * t * (3 - 2 * t)


class Coord:
    def __init__(self, pos):
        q = (pos - CENTRE) / SCALE
        self.X, self.Y, self.Z = q[..., 0], q[..., 1], q[..., 2]          # x right, y up, z forward (the visor)
        self.AX = np.abs(self.X)
        r = np.sqrt(self.X ** 2 + self.Y ** 2 + self.Z ** 2) + 1e-6
        self.pole = np.arccos(np.clip(self.Y / r, -1, 1))                  # angle from the crown (rad)
        self.az = np.arctan2(self.X, self.Z)                               # round the helmet, 0 = straight ahead
        self.side = smooth(0.18, 0.42, self.AX)                            # 0 on the centre line, 1 on the flanks


def line_of(d, off=0.0, w=0.012):                                   # a thin line round a layer's edge (d = signed distance)
    return sm(np.abs(d - off) - w, 0.007)


# each design returns (a1, a2, a3, pin): masks 0..1 and a pin-line value 0..1 (0.5 = none, 0 black, 1 white)
def pin(like, black=None, white=None):
    p = np.full(like.shape, 0.5)
    if black is not None: p = np.where(black > 0.5, 0.0, p)
    if white is not None: p = np.where(white > 0.5, 1.0, p)
    return p


def d_pinstripe(c):                                    # one wide centre stripe, a pin-stripe either side
    d1 = c.AX - 0.17
    a1 = sm(d1); a2 = band(c.AX, 0.255, 0.022)
    return a1, a2, 0 * a1, pin(a1, black=line_of(d1, 0.0, 0.010) * (1 - a2))


def d_racing(c):                                       # two racing stripes and a pin-stripe
    a1 = band(c.AX, 0.20, 0.075); a2 = band(c.AX, 0.40, 0.022)
    return a1, a2, 0 * a1, pin(a1)


def d_split(c):                                        # two halves, a pin-line down the middle
    a1 = sm(-c.X, 0.02); a2 = band(c.X, 0.0, 0.028, 0.01)
    return a1, a2, 0 * a1, pin(a1)


def d_swoosh(c):                                       # a flash from the chin, sweeping up and back to a point on each flank
    u = np.clip((1.0 - c.Z) / 2.0, 0, 1)
    yl = -0.70 + 1.40 * u ** 1.15; yu = -0.02 + 0.74 * u
    d = np.maximum(yl - c.Y, c.Y - yu)                  # < 0 inside the wedge
    a1 = sm(d) * c.side
    a2 = sm(np.abs(c.Y - (yu + 0.075)) - 0.022) * c.side * (1 - smooth(0.88, 1.0, u))
    return a1, a2, 0 * a1, pin(a1, black=line_of(d, 0.0, 0.008) * c.side * (1 - a2))


def d_chevron(c):                                      # arrow heads on the flanks pointing at the visor
    t = np.abs(c.Y - 0.02) + 0.9 * c.Z
    a1 = band(t, 0.52, 0.11) * c.side; a2 = band(t, 0.17, 0.06) * c.side
    return a1, a2, 0 * a1, pin(a1)


def d_roundel(c):                                      # a roundel on each flank
    sx = np.where(c.X >= 0, 1.0, -1.0)
    r = np.sqrt((c.X - sx * 0.80) ** 2 + (c.Y - 0.22) ** 2 + (c.Z + 0.12) ** 2)
    d1 = r - 0.55
    a1 = sm(d1); a2 = sm(r - 0.37); a3 = sm(r - 0.18)
    return a1, a2, a3, pin(a1, white=line_of(d1, 0.0, 0.010) * 0)


def d_chequer(c):                                      # a chequered band round the helmet
    h = 0.115
    row = np.floor((c.Y + 0.05) / h); col = np.floor(c.az / h)
    chk = ((row + col) % 2 == 0).astype(float)
    inb = band(c.Y, 0.06 + 0.0, h, 0.008)
    a1 = inb * chk
    a2 = band(c.Y, 0.06, h + 0.065, 0.008) * (1 - band(c.Y, 0.06, h + 0.02, 0.008))
    return a1, a2, 0 * a1, pin(a1)


def d_flames(c):                                       # flame tongues climbing the shell from the chin, leaning back
    k = 7.0
    g = (c.az * k / (2 * math.pi) + 0.55 * c.Y) % 1.0
    T = (1.0 - np.abs(2 * g - 1.0)) ** 1.35
    F1 = c.Y - (-0.52 + 1.25 * T); F2 = c.Y - (-0.52 + 0.80 * T); F3 = c.Y - (-0.52 + 0.34 * T)
    return sm(F1, 0.012), sm(F2, 0.012), sm(F3, 0.012), pin(F1, black=line_of(F1, 0, 0.007) * (1 - sm(F2, 0.012)))


def d_sash(c):                                         # a diagonal sash over the crown, front low to back high
    d = 0.78 * c.Y + 0.62 * c.Z - 0.05
    a1 = band(d, 0.0, 0.22); a2 = band(d, 0.36, 0.045)
    return a1, a2, 0 * a1, pin(a1)


def d_hoops(c):                                        # three bands round the helmet
    a1 = band(c.Y, 0.46, 0.085); a2 = band(c.Y, 0.20, 0.045); a3 = band(c.Y, -0.30, 0.085)
    return a1, a2, a3, pin(a1)


def d_bib(c):                                          # the lower shell in a second colour, wavy edge, a pin-line above
    e = -0.08 + 0.07 * np.sin(c.az * 5.0)
    a1 = sm(c.Y - e, 0.012)
    a2 = sm(np.abs(c.Y - (e + 0.085)) - 0.02, 0.012)
    return a1, a2, 0 * a1, pin(a1)


def d_dots(c):                                         # polka dots
    cell = 0.30
    row = np.floor(c.Y / cell + 0.5)
    az = c.az + 0.5 * (cell / 1.0) * (row % 2)
    ac = (np.floor(az / cell + 0.5)) * cell
    dy = c.Y - row * cell; dx = (az - ac) * np.sqrt(np.clip(1 - np.minimum(np.abs(c.Y), 0.95) ** 2, 0.05, 1))
    r = np.sqrt(dx ** 2 + dy ** 2)
    a1 = sm(r - 0.085) * smooth(0.95, 0.75, np.abs(c.Y))
    return a1, 0 * a1, 0 * a1, pin(a1)


def d_fade(c):                                         # a soft blend from the crown colour into the shell colour
    a1 = smooth(-0.3, 0.75, c.Y)
    return a1, 0 * a1, 0 * a1, pin(a1)


def d_wings(c):                                        # three swept feathers on each flank
    out = []
    for y0, sl, w0 in ((-0.05, 0.10, 0.07), (0.10, 0.27, 0.06), (0.26, 0.44, 0.05)):
        yc = y0 + sl * (0.9 - c.Z); w = w0 * np.clip((c.Z + 1.0) / 1.9, 0.05, 1.0) ** 0.6
        out.append(sm(np.abs(c.Y - yc) - w) * c.side)
    a1 = np.clip(out[0] + out[2], 0, 1); a2 = out[1]
    return a1, a2, 0 * a1, pin(a1)


def d_dart(c):                                         # a wedge down the crown, wide at the back, a point at the visor
    w = 0.07 + 0.38 * np.clip((1.0 - c.Z) / 2.0, 0, 1)
    top = smooth(-0.1, 0.25, c.Y)
    a1 = sm(c.AX - w) * top; a2 = sm(np.abs(c.AX - (w + 0.07)) - 0.018) * top
    return a1, a2, 0 * a1, pin(a1)


# the 15 patterns, in cell order after cell 0 (the original look): name, function
PATTERNS = [('Pinstripe', d_pinstripe), ('Racing', d_racing), ('Split', d_split), ('Swoosh', d_swoosh), ('Chevron', d_chevron),
            ('Roundel', d_roundel), ('Chequer', d_chequer), ('Flames', d_flames), ('Sash', d_sash), ('Hoops', d_hoops),
            ('Bib', d_bib), ('Dots', d_dots), ('Fade', d_fade), ('Wings', d_wings), ('Dart', d_dart)]


def rgb(h): return tuple(int(h[i:i + 2], 16) / 255.0 for i in (1, 3, 5))


# the free designs' preview colours: base, accent 1..3 (the menu lets the player pick them)
FREE_COLS = {
    'Pinstripe': ('#f2f2f2', '#c8102e', '#101010', '#f2f2f2'), 'Racing': ('#14213d', '#f2f2f2', '#fca311', '#f2f2f2'),
    'Split': ('#f2f2f2', '#1b5e8a', '#101010', '#f2f2f2'), 'Swoosh': ('#101820', '#f5a31a', '#f2f2f2', '#f2f2f2'),
    'Chevron': ('#f2f2f2', '#2457c5', '#e0262f', '#f2f2f2'), 'Roundel': ('#101010', '#f2f2f2', '#d6001c', '#f2f2f2'),
    'Chequer': ('#c8102e', '#f2f2f2', '#101010', '#f2f2f2'), 'Flames': ('#101010', '#e6410f', '#f6a800', '#ffe27a'),
    'Sash': ('#2a2d34', '#f2f2f2', '#d6001c', '#f2f2f2'), 'Hoops': ('#f2f2f2', '#16a085', '#101010', '#16a085'),
    'Bib': ('#2457c5', '#f2f2f2', '#f6a800', '#f2f2f2'), 'Dots': ('#f6c800', '#101010', '#101010', '#101010'),
    'Fade': ('#e8e8e8', '#5b2a86', '#101010', '#101010'), 'Wings': ('#101010', '#f2f2f2', '#c8102e', '#f2f2f2'),
    'Dart': ('#c8102e', '#f2f2f2', '#101010', '#f2f2f2'),
}
# the 11 team helmets: a pattern in the team's own colours (Livery.Teams: primary, secondary, accent)
TEAMS = [
    ('Mercator',      'Swoosh',    ((0.035, 0.040, 0.050), (0.66, 0.69, 0.72), (0.00, 0.72, 0.64))),
    ('Red Bison',     'Chevron',   ((0.03, 0.05, 0.20), (0.82, 0.05, 0.11), (1.00, 0.80, 0.05))),
    ('Ferrara',       'Pinstripe', ((0.72, 0.02, 0.03), (0.95, 0.95, 0.96), (0.03, 0.03, 0.04))),
    ('McLaurel',      'Sash',      ((1.00, 0.42, 0.00), (0.10, 0.10, 0.11), (0.94, 0.94, 0.95))),
    ('Willard',       'Racing',    ((0.03, 0.16, 0.62), (0.95, 0.95, 0.96), (0.20, 0.62, 1.00))),
    ('Ashton Marlin', 'Wings',     ((0.00, 0.27, 0.17), (0.72, 0.95, 0.08), (0.02, 0.02, 0.03))),
    ('Alpinist',      'Split',     ((0.02, 0.32, 0.92), (1.00, 0.32, 0.65), (0.97, 0.97, 0.98))),
    ('Audax',         'Hoops',     ((0.58, 0.60, 0.63), (0.03, 0.03, 0.035), (0.92, 0.06, 0.12))),
    ('Haze',          'Bib',       ((0.93, 0.93, 0.95), (0.03, 0.03, 0.04), (0.86, 0.04, 0.09))),
    ('Racing Bisons', 'Dart',      ((0.94, 0.94, 0.96), (0.08, 0.22, 0.78), (0.88, 0.05, 0.11))),
    ('Cadence',       'Chequer',   ((0.03, 0.03, 0.035), (0.95, 0.95, 0.96), (0.70, 0.72, 0.75))),
]


def cell_of(name):
    return 1 + [n for n, _ in PATTERNS].index(name)


def team_cols(t):
    p, s, a = TEAMS[t][2]
    return (p, s, a, s)


def free_cols(name):
    return tuple(rgb(h) for h in FREE_COLS[name])


def bake(pos, fn):
    c = Coord(pos)
    a1, a2, a3, p = fn(c)
    m = np.zeros(pos.shape[:2] + (4,))
    m[..., 0] = np.clip(a1, 0, 1); m[..., 1] = np.clip(a2, 0, 1); m[..., 2] = np.clip(a3, 0, 1); m[..., 3] = p
    return m


def bake_all(pos):
    """cell 0 = the original atlas look (no mask), then the 15 patterns"""
    c0 = np.zeros(pos.shape[:2] + (4,)); c0[..., 3] = 0.5
    return [c0] + [bake(pos, fn) for _, fn in PATTERNS]


def atlas_png(cells):
    img = np.zeros((GRID * CS, GRID * CS, 4), np.uint8); img[..., 3] = 128
    for i, m in enumerate(cells):
        cx, cy = i % GRID, i // GRID
        img[cy * CS:(cy + 1) * CS, cx * CS:(cx + 1) * CS] = np.round(m * 255).astype(np.uint8)
    return img


# ------------------------------------------------------------------------------------------------ preview renderer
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


def shade(G, mask, cols, original=None, bg=(0.93, 0.93, 0.94)):
    """the shader's maths on the gbuffer: albedo = lerp(base, accents, masks), the pin-line, then a lacquer-like light"""
    S = G['size']; reg = G['reg']; has = reg >= 0
    n = G['n'] / (np.linalg.norm(G['n'], axis=2, keepdims=True) + 1e-9)
    base, c1, c2, c3 = [srgb2lin(c) for c in cols]
    uv = G['uv'].reshape(-1, 2)
    m = sample(mask, uv).reshape(S, S, 4)
    alb = np.broadcast_to(base, (S, S, 3)).copy()
    for k, ck in enumerate((c1, c2, c3)): alb = alb * (1 - m[..., k:k + 1]) + ck * m[..., k:k + 1]
    ln = (m[..., 3:4] - 0.5) * 2.0
    alb = np.where(ln > 0, alb * (1 - ln) + srgb2lin((0.95, 0.95, 0.95)) * ln, alb * (1 + ln) + srgb2lin((0.03, 0.03, 0.035)) * (-ln))
    vis = reg == 16
    alb = np.where(vis[..., None], srgb2lin((0.02, 0.025, 0.04)), alb)
    gloss = np.where(vis, 1.0, 0.85)[..., None]
    L = np.array([0.45, 0.70, 0.55]); L /= np.linalg.norm(L)
    V = G['eye'][None, None, :] - G['p']; V /= np.linalg.norm(V, axis=2, keepdims=True) + 1e-9
    nl = np.sum(n * L, axis=2, keepdims=True)
    diff = np.clip((nl + 0.25) / 1.25, 0, 1)
    sky = np.array([0.50, 0.58, 0.72]); gnd = np.array([0.25, 0.23, 0.22])
    amb = gnd + (sky - gnd) * (n[..., 1:2] * 0.5 + 0.5)
    H = L + V; H /= np.linalg.norm(H, axis=2, keepdims=True) + 1e-9
    spec = np.power(np.clip(np.sum(n * H, axis=2, keepdims=True), 0, 1), 64) * 0.9 * gloss * np.clip(nl * 4, 0, 1)
    R = 2 * np.sum(n * V, axis=2, keepdims=True) * n - V
    fr = (1 - np.clip(np.sum(n * V, axis=2, keepdims=True), 0, 1)) ** 2
    refl = (gnd + (sky - gnd) * (R[..., 1:2] * 0.5 + 0.5)) * gloss ** 2 * (0.10 + 0.5 * fr)
    box = smooth(0.78, 0.92, R[..., 1:2]) * 0.35
    col = alb * (diff * 1.15 + amb * 0.85) + spec + refl + box * gloss
    img = lin2srgb(col / (1 + 0.15 * col))
    out = np.where(has[..., None], img, np.array(bg))
    return (out * 255).astype(np.uint8)


# ------------------------------------------------------------------------------------------------ sheets
def font(sz):
    for p in ('/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf', '/usr/share/fonts/truetype/liberation/LiberationSans-Bold.ttf'):
        if os.path.exists(p): return ImageFont.truetype(p, sz)
    return ImageFont.load_default()


def original_mask(cs=CS):
    """the shipped helmet look (red shell, white band) as a mask, from the atlas' own alpha (preview only)"""
    im = Image.open(os.path.join(REPO, 'Assets/Resources/People2/people2_atlas.png'))
    w, h = im.size
    box = (int(U0 * w), int((1 - V1) * h), int(U1 * w), int((1 - V0) * h))
    a = np.asarray(im.crop(box).split()[3].resize((cs, cs), Image.BILINEAR), float) / 255.0
    m = np.zeros((cs, cs, 4)); m[..., 0] = np.clip(a * 2 - 1, 0, 1); m[..., 3] = 0.5
    return m


def views_row(H, cells_cols, views, tile, label):
    """one row: the same design from several views"""
    row = Image.new('RGB', (tile * len(views), tile), (236, 236, 238))
    for k, G in enumerate(views):
        mask, cols = cells_cols
        row.paste(Image.fromarray(shade(G, mask, cols)).resize((tile, tile), Image.LANCZOS), (k * tile, 0))
    return row


def sheet(path, entries, views, tile, ncols, title):
    """entries: [(name, mask, cols)]; each shown from every view, ncols entries per row"""
    f = font(18); per = tile * len(views); lab = 28
    rows = (len(entries) + ncols - 1) // ncols
    W = ncols * per; Hh = 50 + rows * (tile + lab)
    out = Image.new('RGB', (W, Hh), (236, 236, 238)); dr = ImageDraw.Draw(out); dr.text((14, 12), title, font=font(24), fill=(20, 20, 24))
    for i, (name, mask, cols) in enumerate(entries):
        x = (i % ncols) * per; y = 50 + (i // ncols) * (tile + lab)
        out.paste(views_row(None, (mask, cols), views, tile, name), (x, y)); dr.text((x + 10, y + tile + 3), name, font=f, fill=(20, 20, 24))
    out.save(path); return out


def main():
    cmd = sys.argv[1] if len(sys.argv) > 1 else 'sheet'
    H = load_helmet(0)
    pos, nor, ok = bake_positions(H)
    cells = bake_all(pos)
    if cmd == 'bake':
        Image.fromarray(atlas_png(cells), 'RGBA').save(OUTPNG, optimize=True); print('wrote', OUTPNG); return
    out = sys.argv[2] if len(sys.argv) > 2 else '/tmp/helm/out'; os.makedirs(out, exist_ok=True)
    V = [gbuffer(H, 38, 10, 300), gbuffer(H, 90, 6, 300), gbuffer(H, 150, 24, 300)]
    ent = [('Original (today)', original_mask(), ((0.80, 0.06, 0.09), (0.93, 0.93, 0.92), (0, 0, 0), (0, 0, 0)))]
    ent += [(n, cells[1 + i], free_cols(n)) for i, (n, _) in enumerate(PATTERNS)]
    sheet(os.path.join(out, 'free_designs.png'), ent, V, 260, 2, 'Free designs: front, side, back (colours are changeable)')
    tm = [(TEAMS[t][0], cells[cell_of(TEAMS[t][1])], team_cols(t)) for t in range(len(TEAMS))]
    sheet(os.path.join(out, 'team_helmets.png'), tm, V, 260, 2, 'Team helmets: front, side, back')
    print('done', out)


if __name__ == '__main__':
    main()
