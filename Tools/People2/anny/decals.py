# decals.py — the driver suit's sponsor logos and text as crisp decal patches (driver_new.py, ANNY).
# The suit's own texture squeezes 2 m^2 of cloth into one atlas tile, so a 9 cm logo got ~50 texels and its letters
# ~5: blurry at any close look (Adi: "the texts are not clear, the designs are not sharp"). Here every sticker is
# drawn again from its fonts at ~0.3 mm per texel into a decal page of the atlas, and the suit's own faces under it
# (LOD 0: further away the text is too small to read anyway) are copied 0.6 mm out along their normals with uvs into that page. The page holds the suit's colour
# under the patch (sampled from the suit tile, the old blurry logo painted out) with the sharp sticker over it, so the
# patch is opaque: same material, same draw call, no alpha, a few hundred extra triangles.
# Placements: the same planar projections that painted the suit (Anny frame: z up, front -y, metres, feet z=-0.845).
import os
import numpy as np, cv2
from PIL import Image, ImageDraw, ImageFont

SC = 1.045; DZ = 0.845411   # anny_glb.py: shift feet to 0, scale; glb raw = (-x, z + DZ, -y) * SC (Unity space)
F = '/usr/share/fonts/opentype/inter/'; FB = F + 'Inter-ExtraBold.otf'; FI = F + 'Inter-SemiBoldItalic.otf'
FS = '/usr/share/fonts/truetype/dejavu/DejaVuSerif-Bold.ttf'; FO = '/usr/share/fonts/truetype/freefont/FreeSansBoldOblique.ttf'


def C(h): h = h.lstrip('#'); return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))


def text_img(txt, font, fg, bg=None, pad=0.18, H=240, outline=None, logo=None, radius=0):
    radius = int(radius * H / 160)
    f = ImageFont.truetype(font, H); bb = f.getbbox(txt); tw, th = bb[2] - bb[0], bb[3] - bb[1]
    lw = int(th * 1.1) if logo else 0
    W = int(tw + lw + 2 * pad * th + (th * 0.2 if logo else 0)); Hh = int(th * (1 + 2 * pad))
    im = Image.new('RGBA', (W, Hh), (0, 0, 0, 0)); dr = ImageDraw.Draw(im)
    if bg: dr.rounded_rectangle([0, 0, W - 1, Hh - 1], radius=radius, fill=bg + (255,), outline=(outline + (255,)) if outline else None, width=max(3, Hh // 22))
    x0 = int(pad * th)
    if logo:
        cy = Hh / 2; r = th * 0.55; cx = x0 + r
        if logo == 'chev':
            dr.polygon([(cx - r, cy - r), (cx + r * 0.2, cy), (cx - r, cy + r), (cx - r * 0.4, cy + r), (cx + r * 0.8, cy), (cx - r * 0.4, cy - r)], fill=fg + (255,))
        elif logo == 'ring':
            dr.ellipse([cx - r, cy - r, cx + r, cy + r], outline=fg + (255,), width=int(r * 0.35))
        elif logo == 'tri':
            dr.polygon([(cx - r, cy + r * 0.8), (cx, cy - r), (cx + r, cy + r * 0.8)], fill=fg + (255,))
        x0 += lw + int(th * 0.2)
    dr.text((x0 - bb[0], int(pad * th) - bb[1]), txt, font=f, fill=fg + (255,))
    return im


def two_line(a, bt, font, fg, bg):
    i1 = text_img(a, font, fg, H=240, pad=0.1); i2 = text_img(bt, FB, fg, H=105, pad=0.1)
    W = max(i1.width, i2.width) + 60; Hh = i1.height + i2.height + 45
    im = Image.new('RGBA', (W, Hh), bg + (255,) if bg else (0, 0, 0, 0))
    im.alpha_composite(i1, ((W - i1.width) // 2, 15)); im.alpha_composite(i2, ((W - i2.width) // 2, i1.height + 22)); return im


FBI = F + 'InterDisplay-BlackItalic.otf'; FBK = F + 'InterDisplay-Black.otf'; FXB = F + 'InterDisplay-ExtraBold.otf'


def disc_logo(S=600):
    """the title sponsor: a blue disc, white rim, a white italic monogram (invented: 'vx')"""
    im = Image.new('RGBA', (S, S), (0, 0, 0, 0)); dr = ImageDraw.Draw(im)
    dr.ellipse([0, 0, S - 1, S - 1], fill=C('f4f4f2') + (255,))
    r = int(S * 0.045); dr.ellipse([r, r, S - 1 - r, S - 1 - r], fill=C('0a56c8') + (255,))
    f = ImageFont.truetype(FBI, int(S * 0.56)); bb = f.getbbox('vx')
    dr.text(((S - (bb[2] - bb[0])) / 2 - bb[0] - S * 0.01, (S - (bb[3] - bb[1])) / 2 - bb[1] - S * 0.02), 'vx', font=f, fill=C('ffffff') + (255,))
    return im


def shield_logo(S=600):
    """a graphite shield with a white rim, a chequered band over it, an orange bolt (invented team crest; was yellow with a
    black bolt: too near a famous team's badge for the Play Store)"""
    W, H = int(S * 0.8), S
    im = Image.new('RGBA', (W, H), (0, 0, 0, 0)); dr = ImageDraw.Draw(im)
    def sh(inset):
        i = inset; return [(i, i), (W - 1 - i, i), (W - 1 - i, H * 0.62), (W / 2, H - 1 - i * 1.4), (i, H * 0.62)]
    dr.polygon(sh(0), fill=C('f4f4f2') + (255,)); dr.polygon(sh(S * 0.03), fill=C('2b3038') + (255,))
    n = 6; cw = (W - 2 * S * 0.03) / n
    for k in range(n):
        for j in range(2):
            c = C('111111') if (k + j) % 2 == 0 else C('ffffff')
            x0 = S * 0.03 + k * cw; y0 = S * 0.03 + j * S * 0.055
            dr.rectangle([x0, y0, x0 + cw, y0 + S * 0.055], fill=c + (255,))
    bolt = [(0.58, 0.20), (0.28, 0.58), (0.47, 0.58), (0.36, 0.88), (0.72, 0.46), (0.53, 0.46), (0.66, 0.20)]
    dr.polygon([(x * W, y * H) for x, y in bolt], fill=C('ff8a1a') + (255,))
    return im


def hex_logo(S=600):
    """a yellow hexagon with a red rim and a red 'Q' (invented fuel brand)"""
    im = Image.new('RGBA', (S, int(S * 0.9)), (0, 0, 0, 0)); dr = ImageDraw.Draw(im); H = im.height
    def hx(i): return [(S * 0.25 + i * 0.5, i), (S * 0.75 - i * 0.5, i), (S - 1 - i, H / 2), (S * 0.75 - i * 0.5, H - 1 - i), (S * 0.25 + i * 0.5, H - 1 - i), (i, H / 2)]
    dr.polygon(hx(0), fill=C('d81e1e') + (255,)); dr.polygon(hx(S * 0.07), fill=C('ffcf1a') + (255,))
    f = ImageFont.truetype(FBK, int(S * 0.55)); bb = f.getbbox('Q')
    dr.text(((S - (bb[2] - bb[0])) / 2 - bb[0], (H - (bb[3] - bb[1])) / 2 - bb[1]), 'Q', font=f, fill=C('d81e1e') + (255,))
    return im


def bank_logo(word='Salvek'):
    """a red disc with a white rim and arrow over a white word with a dark edge (invented bank)"""
    t = text_img(word, FXB, C('ffffff'), H=170, pad=0.12)
    o = Image.new('RGBA', (t.width + 16, t.height + 16), (0, 0, 0, 0))
    a = np.asarray(t)[..., 3]; k = cv2.dilate(a, np.ones((9, 9), np.uint8)); sh_ = np.zeros((a.shape[0], a.shape[1], 4), np.uint8); sh_[..., 3] = k; sh_[..., :3] = 40
    o.alpha_composite(Image.fromarray(sh_), (8, 8)); o.alpha_composite(t, (8, 8))
    d = int(o.width * 0.36); W = o.width; H = d + o.height + 10
    im = Image.new('RGBA', (W, H), (0, 0, 0, 0)); dr = ImageDraw.Draw(im); x0 = (W - d) // 2
    dr.ellipse([x0, 0, x0 + d, d], fill=C('ffffff') + (255,)); r = int(d * 0.06); dr.ellipse([x0 + r, r, x0 + d - r, d - r], fill=C('e0141e') + (255,))
    cx, cy = x0 + d / 2, d / 2
    dr.polygon([(cx - d * 0.25, cy + d * 0.2), (cx + d * 0.12, cy - d * 0.17), (cx + d * 0.02, cy - d * 0.25), (cx + d * 0.3, cy - d * 0.28), (cx + d * 0.27, cy), (cx + d * 0.18, cy - d * 0.1), (cx - d * 0.17, cy + d * 0.27)], fill=C('ffffff') + (255,))
    im.alpha_composite(o, (0, d + 10)); return im


def two_line_l(a, bt, fa, fb, fg, acc=None):
    i1 = text_img(a, fa, fg, H=240, pad=0.08); i2 = text_img(bt, fb, fg, H=78, pad=0.08)
    W = max(i1.width, i2.width) + (90 if acc else 0); Hh = i1.height + i2.height
    im = Image.new('RGBA', (W, Hh), (0, 0, 0, 0)); im.alpha_composite(i1, (0, 0)); im.alpha_composite(i2, (W - i2.width - (90 if acc else 0) + (60 if acc else 0), i1.height - 6))
    if acc:
        dr = ImageDraw.Draw(im); x = i1.width + 6; h = i1.height
        dr.polygon([(x, h * 0.82), (x + 70, h * 0.82), (x + 35, h * 0.2)], fill=acc + (255,))
    return im


def chev_logo(S=400, col=None):
    col = col or C('ffffff'); im = Image.new('RGBA', (S, int(S * 0.55)), (0, 0, 0, 0)); dr = ImageDraw.Draw(im); H = im.height
    for k in range(2):
        x = k * S * 0.38
        dr.polygon([(x, 0), (x + S * 0.15, 0), (x + S * 0.55, H / 2), (x + S * 0.15, H), (x, H), (x + S * 0.40, H / 2)], fill=col + (255,))
    return im


def flag_name(name):
    t = text_img(name, FXB, C('ffffff'), H=200, pad=0.12)
    fh = int(t.height * 0.62); fw = int(fh * 1.45); W = fw + 30 + t.width; H = t.height
    im = Image.new('RGBA', (W, H), (0, 0, 0, 0)); dr = ImageDraw.Draw(im); y0 = (H - fh) // 2; n, m = 6, 4
    for i in range(n):
        for j in range(m):
            c = C('ffffff') if (i + j) % 2 == 0 else C('111111')
            dr.rectangle([i * fw / n, y0 + j * fh / m, (i + 1) * fw / n, y0 + (j + 1) * fh / m], fill=c + (255,))
    dr.rectangle([0, y0, fw, y0 + fh], outline=C('ffffff') + (255,), width=4)
    im.alpha_composite(t, (fw + 30, 0)); return im


DRIVER = 'ADI'
# the driver's own words (the back name, the belt number, the name beside the belt's flag): drawn by the game from the
# profile (Tools/People2/suit_name.py, SuitName.cs), so the page keeps only their cloth (the old print under them painted
# out as under every sticker) and the flag; DRIVER / '19' still size the patches
RUNTIME = {'name', 'num', 'flagname'}


def runtime_blank(name, lay, ox, sw):
    """the sticker layer without the words the game draws (the flag-name keeps its flag)"""
    if name not in RUNTIME: return lay
    lay = lay.copy()
    if name == 'flagname':
        t = text_img(DRIVER, FXB, (255, 255, 255), H=200, pad=0.12); fw = int(int(t.height * 0.62) * 1.45)
        lay[:, max(int(ox + sw * (fw + 30) / (fw + 30 + t.width)), 0):] = 0
    else: lay[...] = 0
    return lay
# stickers printed in one ink straight on the cloth: their white takes the suit's trim colour per team (see build())
INK = {'vorlek', 'galvik', 'chev', 'deltryn', 'kyneto', 'fenriq', 'pyr', 'name', 'num', 'flagname'}


def fit(im, W, H):
    """im scaled to fit a W x H canvas, centred. The sponsors are all made up (Play Store: no real brand on the suit);
    a renamed one keeps the canvas size of the one it replaced, so its patch, uvs and the decal page's layout stay as
    they were (people2.bytes / people4.bytes unchanged, only the atlas pixels change)."""
    s = min(W / im.width, H / im.height); im = im.resize((max(1, round(im.width * s)), max(1, round(im.height * s))), Image.LANCZOS)
    out = Image.new('RGBA', (W, H), (0, 0, 0, 0)); out.alpha_composite(im, ((W - im.width) // 2, (H - im.height) // 2)); return out


def stickers():
    W_ = C('ffffff')
    return {
        # (drawn ~2x or more the size they get in the hero's decal texture, 0.135 mm a texel: the shapes are drawn
        #  without anti-aliasing, the resize to the patch smooths their edges)
        # (the made-up names keep the canvas sizes of the ones they replaced: fit())
        'disc': disc_logo(1600), 'shield': shield_logo(900), 'hex': hex_logo(1000), 'bank': fit(bank_logo('Salvek'), 861, 491),
        'vorlek': fit(text_img('VORLEK', FBK, W_, H=260, pad=0.1), 778, 234),
        'galvik': fit(two_line_l('GALVIK', 'LOGISTICS', FBI, FXB, W_, acc=C('e0141e')), 985, 271),
        'chev': chev_logo(700),
        'deltryn': fit(text_img('DELTRYN', FXB, W_, H=220, pad=0.12), 1116, 198),
        'kyneto': fit(text_img('kyneto', FBI, W_, H=220, pad=0.12), 724, 207),
        'fenriq': fit(text_img('FENRIQ', FBK, W_, H=220, pad=0.12, logo='ring'), 1026, 205),
        'pyr': text_img('PYRANTH', FXB, W_, H=200, pad=0.12, logo='tri'),
        'name': text_img(DRIVER, FBK, W_, H=520, pad=0.1),
        'num': text_img('19', FBK, W_, H=260, pad=0.1),
        'flagname': flag_name(DRIVER),
    }


def placements(V):
    """(name, centre, axis, e1, width, depth, cut) (V: the fitted suit's vertices, Anny frame; +x is the driver's left)"""
    out = []
    def snap(xx, zz, side):
        m = (np.abs(V[:, 0] - xx) < 0.01) & (np.abs(V[:, 2] - zz) < 0.01) & (np.abs(V[:, 0]) < 0.2)
        ys = V[m, 1]; return np.array([xx, ys.min() if side < 0 else ys.max(), zz])
    def put(name, c, ax, e1, w, depth=0.05, cut=0.3): out.append((name, np.asarray(c, float), np.asarray(ax, float), np.asarray(e1, float), w, depth, cut))
    FR = (0, -1, 0); BK = (0, 1, 0)
    # front: as the reference: the title disc in the middle, two columns of three on the chest, the belt
    put('disc', snap(0.0, 0.255, -1), FR, (1, 0, 0), 0.105)
    put('disc', snap(-0.074, 0.455, -1), FR, (1, 0, 0), 0.046)
    put('shield', snap(0.074, 0.455, -1), FR, (1, 0, 0), 0.040)
    put('hex', snap(-0.083, 0.405, -1), FR, (1, 0, 0), 0.052)
    put('bank', snap(0.083, 0.408, -1), FR, (1, 0, 0), 0.066)
    put('vorlek', snap(-0.083, 0.352, -1), FR, (1, 0, 0), 0.062)
    put('galvik', snap(0.083, 0.352, -1), FR, (1, 0, 0), 0.068)
    put('num', snap(-0.095, 0.088, -1), FR, (1, 0, 0), 0.028, cut=0.2)
    put('flagname', snap(0.095, 0.088, -1), FR, (1, 0, 0), 0.058, cut=0.2)
    # shoulder tops (front), small marks
    for s in (1, -1):
        put('chev', snap(s * 0.15, 0.505, -1), (0, -0.6, 0.8), (1, 0, 0), 0.032, depth=0.04, cut=0.2)
    # back: crest on the yoke, the name, the title disc, a small mark above the V
    put('shield', snap(0.0, 0.47, 1), BK, (-1, 0, 0), 0.040)
    put('name', snap(0.0, 0.372, 1), BK, (-1, 0, 0), 0.085)
    put('disc', snap(0.0, 0.272, 1), BK, (-1, 0, 0), 0.105)
    put('chev', snap(0.0, 0.192, 1), BK, (-1, 0, 0), 0.034)
    # sleeves: the long name down the forearm, small marks stacked on the upper arm (outer front)
    for s in (1, -1):
        sh = np.array([s * 0.168, -0.016, 0.481]); el = np.array([s * 0.337, -0.021, 0.293]); wr = np.array([s * 0.457, -0.191, 0.176])
        for a0, a1, nm, w, t, o in ((el, wr, 'deltryn', 0.105, 0.5, (0.35 * s, -1.0, 0.2)),
                                    (sh, el, 'kyneto', 0.052, 0.36, (0.6 * s, -1.0, 0.5)),
                                    (sh, el, 'fenriq', 0.056, 0.62, (0.6 * s, -1.0, 0.4))):
            ax = a1 - a0; ax /= np.linalg.norm(ax)
            o = np.array(o, float); o -= ax * (o @ ax); o /= np.linalg.norm(o)
            # (the sleeve's surface in the slice through c0 across the bone: a ball alone let the forearm's name and
            # the upper arm's mark both slide to the elbow and print over each other, "the sides look off")
            c0 = a0 + t * (a1 - a0); m = (np.linalg.norm(V - c0, axis=1) < 0.09) & (np.abs((V - c0) @ ax) < 0.012)
            k = np.argmax((V[m] - c0) @ o); put(nm, V[m][k], o, ax * s, w, depth=0.04, cut=0.25)
    return out


def frame_of(ax, e1):
    ax = ax / np.linalg.norm(ax); e1 = e1 - ax * (e1 @ ax); e1 /= np.linalg.norm(e1); return ax, e1, np.cross(ax, e1)


def clip_poly(poly, box):
    """Sutherland-Hodgman: poly = list of attribute vectors whose first two entries are (u, v)"""
    for axis, lim, keep_ge in ((0, box[0], True), (0, box[1], False), (1, box[2], True), (1, box[3], False)):
        out = []
        n = len(poly)
        for i in range(n):
            a, b = poly[i], poly[(i + 1) % n]
            ina = a[axis] >= lim if keep_ge else a[axis] <= lim
            inb = b[axis] >= lim if keep_ge else b[axis] <= lim
            if ina: out.append(a)
            if ina != inb:
                t = (lim - a[axis]) / (b[axis] - a[axis]); out.append(a + (b - a) * t)
        poly = out
        if not poly: break
    return poly


class DecalPart:
    def __init__(self, P, N, KW, I): self.P, self.N, self.KW, self.I = P, N, KW, I


class SuitCut:
    """the suit LOD 0 cut along each sticker's rectangle, so the patch is an exact copy of the suit faces under it.
    (A patch clipped on its own gets new corners with blended skin weights; linear blend skinning moves those off the
    suit's flat triangles in a pose, so a logo warps or sinks into the cloth. Cutting the suit too puts the very same
    corners, weights and all, in both, and they move together.) Neighbour faces sharing a cut edge get the cut corners
    too (no T-junction, no crack)."""
    def __init__(self, d, p):
        self.R = [r for r in d['P']]; self.RN = [r for r in d['N']]; self.P = [r for r in p.P]; self.N = [r for r in p.N]
        self.KW = [r for r in p.KW]; self.uv = [r for r in p.uv]; self.I = np.asarray(p.I).copy()
        self.tag = -np.ones(len(self.I), np.int64)   # (-1: the suit; i: sticker i's patch)

    def anny(self, i):
        r = self.R[i]; return np.array([-r[0], -r[2], r[1]]) / SC - np.array([0, 0, DZ])

    def lerp(self, a, b, t):
        self.R.append(self.R[a] * (1 - t) + self.R[b] * t); n = self.RN[a] * (1 - t) + self.RN[b] * t; self.RN.append(n / (np.linalg.norm(n) + 1e-9))
        self.P.append(self.P[a] * (1 - t) + self.P[b] * t); n = self.N[a] * (1 - t) + self.N[b] * t; self.N.append(n / (np.linalg.norm(n) + 1e-9))
        w = self.KW[a] * (1 - t) + self.KW[b] * t; self.KW.append(w / max(w.sum(), 1e-9)); self.uv.append(self.uv[a] * (1 - t) + self.uv[b] * t)
        return len(self.R) - 1

    def centre(self, poly):
        k = len(poly); i0 = poly[0]; c = i0
        # (mean of the corners: built as a chain of lerps)
        acc = None
        for j, v in enumerate(poly):
            acc = v if acc is None else self.lerp(acc, v, 1.0 / (j + 1))
        return acc

    def fan(self, poly):
        if len(poly) == 3: return [list(poly)]
        c = self.centre(poly); return [[c, poly[j], poly[(j + 1) % len(poly)]] for j in range(len(poly))]

    def cut(self, sid, c, ax, e1, e2, w, h, box, depth, cutn):
        """cut along the box; returns the faces (index triples) inside it and every corner's u, v"""
        n0 = len(self.R); I = self.I
        Pa = np.array([self.anny(i) for i in range(n0)]); r = Pa - c
        u = (r @ e1) / w + 0.5; v = (r @ e2) / h + 0.5; dd = r @ ax
        Na = np.array([[-q[0], -q[2], q[1]] for q in self.RN])
        fu, fv = u[I], v[I]; fn = Na[I].mean(1); fn /= np.linalg.norm(fn, axis=1, keepdims=True) + 1e-9
        m = (fu.max(1) > box[0]) & (fu.min(1) < box[1]) & (fv.max(1) > box[2]) & (fv.min(1) < box[3]) & (np.abs(dd[I]).min(1) < depth) & (fn @ ax > cutn)
        U = list(u); Vv = list(v)
        wk = {}   # position -> one id (uv seams split the vertices: both sides must get the same cut corners)
        def W(i):
            k = tuple(np.round(self.R[i] * 1e5).astype(np.int64)); return wk.setdefault(k, len(wk))
        cache = {}; splits = {}; made = {}
        def new_on(x, y, t):
            i = self.lerp(x, y, t); U.append(U[x] * (1 - t) + U[y] * t); Vv.append(Vv[x] * (1 - t) + Vv[y] * t)
            wx, wy = W(x), W(y); made[i] = (min(x, y), max(x, y))
            splits.setdefault((min(wx, wy), max(wx, wy)), []).append((t if wx < wy else 1 - t, i))
            return i
        def split_point(x, y, key, t):
            kk = (min(x, y), max(x, y), key)
            if kk not in cache: cache[kk] = new_on(x, y, t)
            return cache[kk]
        def expand(a, b):
            """the cut corners lying on the edge a -> b (in order), this side's own vertices"""
            wa, wb = W(a), W(b); sp = splits.get((min(wa, wb), max(wa, wb)))
            if not sp: return []
            out = []; prev = a
            for t, q in sorted(((tw if wa < wb else 1 - tw), q) for tw, q in sp):
                if made[q] != (min(a, b), max(a, b)):   # (made on the other side of a uv seam: a corner of our own)
                    kk = (min(a, b), max(a, b), 'own', W(q))
                    if kk not in cache:
                        i = self.lerp(a, b, t); U.append(0.0); Vv.append(0.0); made[i] = made[q]; cache[kk] = i
                    q = cache[kk]
                out += expand(prev, q) + [q]; prev = q
            return out + expand(prev, b)
        planes = ((0, box[0], True), (0, box[1], False), (1, box[2], True), (1, box[3], False))
        inside, keep = [], []
        for fi in range(len(I)):
            if not m[fi]: keep.append((list(I[fi]), self.tag[fi])); continue
            poly = list(I[fi])
            for axis, lim, ge in planes:
                val = lambda i: (U[i] if axis == 0 else Vv[i]) - lim
                isin = lambda i: val(i) >= 0 if ge else val(i) <= 0
                pin, pout = [], []
                for j in range(len(poly)):
                    a_, b_ = poly[j], poly[(j + 1) % len(poly)]
                    ia, ib = isin(a_), isin(b_)
                    (pin if ia else pout).append(a_)
                    if ia != ib:
                        t = val(a_) / (val(a_) - val(b_)); x = split_point(a_, b_, (axis, lim), t); pin.append(x); pout.append(x)
                if len(pout) >= 3: keep.append((pout, self.tag[fi]))
                poly = pin
                if len(poly) < 3: poly = []; break
            if poly: inside.append(poly)
        # every face (cut or not) gets the cut corners lying on its edges: no T-junction, no crack
        def mend(poly):
            out = []
            for j in range(len(poly)): out += [poly[j]] + expand(poly[j], poly[(j + 1) % len(poly)])
            return out
        newI, tg = [], []
        for f, t in keep + [(f, sid) for f in inside]:
            fs = self.fan(mend(f)); newI += fs; tg += [t] * len(fs)
        self.I = np.array(newI, dtype=np.int64); self.tag = np.array(tg, np.int64)

    def uv_for(self, c, e1, e2, w, h):
        Pa = np.array([self.anny(i) for i in range(len(self.R))]); r = Pa - c
        return (r @ e1) / w + 0.5, (r @ e2) / h + 0.5

    def store(self, p):
        # (the suit without the faces the patches replace)
        p.P = np.array(self.P); p.N = np.array(self.N); p.KW = np.array(self.KW); p.uv = np.array(self.uv); p.I = self.I[self.tag < 0]


def ink_of(lr):
    """the plain white of a sticker (rgb, 0..1): 1 where it is white ink (takes the suit's trim colour)"""
    lmx = lr.max(-1); lmn = lr.min(-1)
    return np.clip((0.25 - (lmx - lmn) / (lmx + 1e-3)) / 0.19, 0, 1) * np.clip((lmn - 0.75) / 0.15, 0, 1)


def build(A, suit_raw, suit_parts, suit_obj, page, lods=(0,), lift=0.003, verbose=True, skip=(), hi=0):
    """A: atlas (suit tile + its normal layer already placed); suit_raw[k]: the glb prim dict of Suit_LOD{k} (raw rest
    positions, uvs); suit_parts[k]: its Part (game pose); suit_obj: the fitted suit's vertices (.npy, or the OBJ; Anny frame, for the snaps);
    page = (x, y, w, h) atlas pixels for the decal page. Returns {lod: [(DecalPart, atlas uv, 'dsuit'), ...]}.
    hi > 0: the page is also drawn hi x finer into A.dec (an atlas of the page's own size x hi, same layout; people3.py
    filters it to driver_new.DECAL_TEX, build.py writes it as <pack>_dec.png and People2Hero samples it for this page's
    uvs): the stickers again from their sources at that size, the cloth under them (smooth) scaled up. The texture is
    the logos' alone (ASTC 4x4 on Android, sharp mips: Assets/Editor/F2PeopleImport.cs) where the atlas is ASTC 6x6."""
    V = np.load(suit_obj).astype(float) if suit_obj.endswith('.npy') else np.array([l.split()[1:4] for l in open(suit_obj) if l.startswith('v ')], float)
    S = stickers(); PL = [pl for pl in placements(V) if pl[0] not in skip]   # (skip: sticker names left off, e.g. the crew's)
    # per sticker and LOD: the faces under it (facing it, near its plane), clipped to the sticker's rectangle (+ a
    # small margin) so the patch is the sticker's size: all of the page's texels go to the logos
    MG = 0.03
    box = (-MG, 1 + MG, -MG, 1 + MG)
    RF = 0.03   # (m: the cloth round a logo eases from its rigid weights back to the suit's own)
    sel = []
    for si, (name, c, ax, e1, w, depth, cut) in enumerate(PL):
        im = S[name]; h = w * im.height / im.width
        ax, e1, e2 = frame_of(ax, e1)
        per = {}
        for k in lods:
            d = suit_raw[k]; R = d['P']; Pa = np.c_[-R[:, 0], -R[:, 2], R[:, 1]] / SC - np.array([0, 0, DZ])
            Na = np.c_[-d['N'][:, 0], -d['N'][:, 2], d['N'][:, 1]]
            r = Pa - c; u = (r @ e1) / w + 0.5; v = (r @ e2) / h + 0.5; dd = r @ ax
            I = d['I']; fu, fv = u[I], v[I]
            fn = Na[I].mean(1); fn /= np.linalg.norm(fn, axis=1, keepdims=True) + 1e-9
            m = (fu.max(1) > box[0]) & (fu.min(1) < box[1]) & (fv.max(1) > box[2]) & (fv.min(1) < box[3]) & (np.abs(dd[I]).min(1) < depth) & (fn @ ax > cut)
            per[k] = (np.where(m)[0], u, v)
        sel.append(dict(name=name, c=c, e1=e1, e2=e2, depth=depth, cut=cut, ax=ax, w=w, h=h, per=per, box=box, ext=((1 + 2 * MG) * w, (1 + 2 * MG) * h)))
    # shelf-pack the patches into the page at one texel size (largest that fits)
    px, py, pw, ph = page
    order = sorted(range(len(sel)), key=lambda i: -sel[i]['ext'][1])
    def pack(s):
        x = y = rowh = 0; pos = {}
        for i in order:
            ew, eh = int(np.ceil(sel[i]['ext'][0] * s)) + 12, int(np.ceil(sel[i]['ext'][1] * s)) + 12
            if ew > pw: return None
            if x + ew > pw: x = 0; y += rowh; rowh = 0
            if y + eh > ph: return None
            pos[i] = (x + 6, y + 6, ew - 12, eh - 12); x += ew; rowh = max(rowh, eh)
        return pos
    lo, top = 100.0, 20000.0
    for _ in range(30):
        mid = (lo + top) / 2
        if pack(mid) is None: top = mid
        else: lo = mid
    pos = pack(lo)
    if verbose: print('  decals: %d patches, %.2f mm per texel' % (len(sel), 1000.0 / lo))
    out = {k: [] for k in lods}
    D = None
    if hi:
        D = type(A)(pw * hi, ph * hi); D.page = page; D.hi = hi; D.sep_acc = getattr(A, 'sep_acc', False); A.dec = D
    suit_rgb = A.rgb.copy(); nrm = A.nrm
    suit_tint = A.tint.copy(); suit_acc = A.acc.copy()   # (the team colour masks under the patch: driver_new.team_masks)
    cutter = SuitCut(suit_raw[0], suit_parts[0]) if 0 in lods and not os.environ.get('F2_DECAL_NOCUT') else None
    if cutter is not None:   # (all the cuts first: a later box overlapping an earlier patch cuts it too, no T-junction)
        for i, s in enumerate(sel): cutter.cut(i, s['c'], s['ax'], s['e1'], s['e2'], s['w'], s['h'], s['box'], s['depth'], s['cut'])
        cutter.store(suit_parts[0])
        # each logo moves as one piece in a pose: its corners take the patch's mean weights (4 strongest bones), or
        # the suit's own weights bend and pinch it (a dented chest disc). Round it the cloth eases from those weights back
        # to its own over RF (no step at the patch's edge on the fine hero suit). The weights the suit was fitted and
        # re-posed with stay as KWF: driver_new.apose inverts the re-pose with them, so in the bind pose the patch lies
        # exactly on the cloth (inverted with the rigid weights it came out as a card standing off the suit).
        p0 = suit_parts[0]; KW0 = p0.KW.astype(np.float64).copy(); p0.KWF = KW0
        n0 = len(KW0); Fm = np.zeros(n0); Tw = np.zeros_like(KW0); Ts = np.zeros(n0)
        RN = np.array([[-q[0], -q[2], q[1]] for q in cutter.RN])
        Pa0 = np.array([cutter.anny(j) for j in range(n0)])
        for i, s in enumerate(sel):
            vi = np.unique(cutter.I[cutter.tag == i].ravel())
            if not len(vi): continue
            wm = KW0[vi].mean(0); top = np.argsort(-wm)[:4]; wq = np.zeros_like(wm); wq[top] = wm[top]; wq /= wq.sum()
            r = Pa0 - s['c']; du = np.abs(r @ s['e1']) - (0.5 + MG) * s['w']; dv = np.abs(r @ s['e2']) - (0.5 + MG) * s['h']
            d = np.hypot(np.maximum(du, 0), np.maximum(dv, 0))
            f = np.clip(1 - d / RF, 0, 1); f = f * f * (3 - 2 * f)
            f *= (np.abs(r @ s['ax']) < s['depth']) & (RN @ s['ax'] > s['cut'])   # (the cloth facing it, not an arm behind)
            f[vi] = 1.0
            Fm = np.maximum(Fm, f); Tw += f[:, None] * wq[None]; Ts += f
        on = Ts > 0
        p0.KW[on] = (1 - Fm[on, None]) * KW0[on] + Fm[on, None] * Tw[on] / Ts[on, None]
        p0.KW[on] /= p0.KW[on].sum(1, keepdims=True)
    for i, s in enumerate(sel):
        rx, ry, rw, rh = pos[i]; rx += px; ry += py
        u0, u1, v0, v1 = s['box']
        def to_atlas(u, v):
            return np.c_[(rx + (u - u0) / (u1 - u0) * rw) / A.w, (ry + (v1 - v) / (v1 - v0) * rh) / A.h]
        # the patch per LOD: the suit's faces clipped to the box (attributes: u, v, game P, N, weights, suit uv)
        clipped = {}
        for k in sorted(s['per']):
            if k == 0 and cutter is not None:   # (LOD 0: the suit itself is cut along the box too, the patch is a copy of its faces in it)
                Iin = cutter.I[cutter.tag == i]
                if not len(Iin): continue
                u, v = cutter.uv_for(s['c'], s['e1'], s['e2'], s['w'], s['h']); p = suit_parts[0]; suv = A.map('suit', p.uv)
            else:
                fi, u, v = s['per'][k]
                if not len(fi): continue
                p = suit_parts[k]; Iin = suit_raw[k]['I'][fi]; suv = A.map('suit', suit_raw[k]['uv'])
            # (lifted along the patch's mean normal: one direction for the whole patch, so the patch has no
            #  cracks where the suit's uv islands split its vertices with different normals)
            axg = p.N[Iin.ravel()].mean(0); axg /= np.linalg.norm(axg) + 1e-9
            # skin weights: the suit's own, corner for corner (the same corners: they move together in any pose)
            Wp = p.KW.astype(np.float64); WFp = getattr(p, 'KWF', p.KW).astype(np.float64)   # (and the fit weights: apose)
            # normals: the suit splits them along its centre seam (a ridge: one side's vertices lean 20-45 degrees
            # sideways), which lit a thin line down a logo across it. A print is stiff: corners within 4 cm average one
            # normal, pulled half way to the patch's mean
            Np = p.N.astype(np.float64).copy(); vi = np.unique(Iin.ravel())
            from scipy.spatial import cKDTree
            # (the hero LOD 0 is fine now, ~1-2 cm corners with its folds as real geometry: a print 4 cm stiff and pulled to
            #  its mean read as a flat card stuck on the cloth, Adi wanted it "more detailed and clear"; there the print
            #  follows the folds and only the split normals at a seam are merged, within 1.5 cm)
            fine = k == 0 and cutter is not None
            nb = cKDTree(p.P[vi]).query_ball_point(p.P[vi], 0.015 if fine else 0.04)   # (LOD 1-3 corners are 2-7 cm apart)
            acc = np.array([Np[vi[j]].sum(0) for j in nb])
            Np[vi] = acc / (np.linalg.norm(acc, axis=1, keepdims=True) + 1e-9) + (0 if fine else axg[None])
            Np[vi] /= np.linalg.norm(Np[vi], axis=1, keepdims=True) + 1e-9
            if k == 0 and cutter is not None:
                # (the patch replaces the suit's faces: no lift, nothing under it to fight in the depth buffer or poke
                #  through; its rim keeps the suit's own normals so the light runs on across the cut)
                rim = (np.abs(u - 0.5) > 0.5 + MG - 1e-4) | (np.abs(v - 0.5) > 0.5 + MG - 1e-4)
                Np[rim] = p.N[rim]; Pp = p.P
            else:
                Pp = p.P + axg[None] * lift
            att = np.concatenate([np.c_[u, v], Pp, Np, Wp, WFp, suv], axis=1)
            if k == 0 and cutter is not None:
                tris = att[Iin]
            else:
                tris = []
                for f in Iin:
                    poly = clip_poly([att[f[0]], att[f[1]], att[f[2]]], s['box'])
                    for j in range(1, len(poly) - 1): tris.append([poly[0], poly[j], poly[j + 1]])
            if len(tris): clipped[k] = np.array(tris)   # (F,3,attr)
        base = np.zeros((rh, rw, 3), np.float32); cav = np.ones((rh, rw), np.float32); got = np.zeros((rh, rw), bool)
        btn = np.zeros((rh, rw), np.float32); bac = np.zeros((rh, rw), np.float32)
        nxy = np.full((rh, rw, 2), 0.5, np.float32)
        # the suit's folds carry on through the patch: its detail normals turned from the suit's uv frame into the
        # patch's, per triangle (the rotation / mirror part of the map between the two layouts: the suit's left and
        # right panels are mirrored in its uvs)
        qn = np.zeros((rh, rw, 4), np.float32); qn[..., 0] = 1; qn[..., 3] = 1
        def tri_q(T):
            xp = np.stack([T[..., 0] * rw / (u1 - u0), T[..., 1] * rh / (v1 - v0)], -1)
            xs_ = np.stack([T[..., -2] * A.w, (1 - T[..., -1]) * A.h], -1)
            dp = np.stack([xp[:, 1] - xp[:, 0], xp[:, 2] - xp[:, 0]], -1)      # (F, 2, 2): columns = edges
            ds = np.stack([xs_[:, 1] - xs_[:, 0], xs_[:, 2] - xs_[:, 0]], -1)
            det = dp[:, 0, 0] * dp[:, 1, 1] - dp[:, 0, 1] * dp[:, 1, 0]; ok = np.abs(det) > 1e-12
            inv = np.zeros_like(dp); inv[ok, 0, 0] = dp[ok, 1, 1]; inv[ok, 1, 1] = dp[ok, 0, 0]; inv[ok, 0, 1] = -dp[ok, 0, 1]; inv[ok, 1, 0] = -dp[ok, 1, 0]
            inv[ok] /= det[ok][:, None, None]
            Jm = ds @ inv; Q = np.tile(np.eye(2), (len(T), 1, 1))
            if ok.any():
                U_, _, V_ = np.linalg.svd(Jm[ok]); Q[ok] = U_ @ V_
            return Q.reshape(len(T), 4)
        import driver_new as dn
        for k in sorted(clipped, reverse=True):
            T = clipped[k]; uvc = to_atlas(T[..., 0].ravel(), T[..., 1].ravel()).reshape(len(T), 3, 2)
            Qt = tri_q(T); att2 = np.concatenate([T[..., -2:], np.repeat(Qt[:, None, :], 3, 1)], -1).astype(np.float32)
            val, cv = dn.raster_attr(A, uvc, att2)
            qs = val[ry:ry + rh, rx:rx + rw, 2:6]
            sub = val[ry:ry + rh, rx:rx + rw]; cm = cv[ry:ry + rh, rx:rx + rw]
            sx = (sub[..., 0] * A.w - 0.5).astype(np.float32); sy = (sub[..., 1] * A.h - 0.5).astype(np.float32)
            col = cv2.remap(suit_rgb, sx, sy, cv2.INTER_LINEAR, borderMode=cv2.BORDER_REPLICATE)
            base[cm] = col[cm]; got |= cm; qn[cm] = qs[cm]
            for src_, dst_ in ((suit_tint, btn), (suit_acc, bac)):
                cb = cv2.remap(src_, sx, sy, cv2.INTER_LINEAR, borderMode=cv2.BORDER_REPLICATE); dst_[cm] = cb[cm]
            if nrm is not None:
                cb = cv2.remap(nrm[..., 2].astype(np.float32), sx, sy, cv2.INTER_LINEAR, borderMode=cv2.BORDER_REPLICATE); cav[cm] = cb[cm]
                for ch in (0, 1):
                    cb = cv2.remap(nrm[..., ch].astype(np.float32), sx, sy, cv2.INTER_LINEAR, borderMode=cv2.BORDER_REPLICATE); nxy[cm, ch] = cb[cm]
        if not got.all():   # (texels no face covers: nearest covered colour)
            idx = cv2.distanceTransformWithLabels((~got).astype(np.uint8), cv2.DIST_L2, 5, labelType=cv2.DIST_LABEL_PIXEL)[1]
            ys, xs = np.nonzero(got); lut = np.zeros(idx.max() + 1, int); lut[idx[got]] = np.arange(len(ys))
            j = lut[idx]; base = base[ys[j], xs[j]]; cav = cav[ys[j], xs[j]]; nxy = nxy[ys[j], xs[j]]; qn = qn[ys[j], xs[j]]
            btn = btn[ys[j], xs[j]]; bac = bac[ys[j], xs[j]]
        # the sticker at its place in the patch (u, v in [0, 1]), high quality resample
        im = S[s['name']]
        tx0 = (0 - u0) / (u1 - u0) * rw; tx1 = (1 - u0) / (u1 - u0) * rw
        ty0 = (v1 - 1) / (v1 - v0) * rh; ty1 = (v1 - 0) / (v1 - v0) * rh
        sw, sh_ = max(int(round(tx1 - tx0)), 1), max(int(round(ty1 - ty0)), 1)
        st = np.asarray(im.resize((sw, sh_), Image.LANCZOS), np.float32) / 255.0
        lay = np.zeros((rh, rw, 4), np.float32)
        ox, oy = int(round(tx0)), int(round(ty0))
        xa, ya, xb, yb = max(ox, 0), max(oy, 0), min(ox + sw, rw), min(oy + sh_, rh)
        if xb > xa and yb > ya: lay[ya:yb, xa:xb] = st[ya - oy:yb - oy, xa - ox:xb - ox]
        a = lay[..., 3:4]
        # paint out the old (blurry) logo under the sticker, then lay the sharp one over it
        hole = cv2.dilate((a[..., 0] > 0.01).astype(np.uint8), np.ones((7, 7), np.uint8), iterations=2)
        lay = runtime_blank(s['name'], lay, ox, sw); a = lay[..., 3:4]
        b8 = np.clip(base * 255 + 0.5, 0, 255).astype(np.uint8)
        b8 = cv2.inpaint(b8, hole, 7, cv2.INPAINT_TELEA)
        base = b8.astype(np.float32) / 255.0
        col = base * (1 - a) + lay[..., :3] * a
        A.rgb[ry:ry + rh, rx:rx + rw] = col; A.cov[ry:ry + rh, rx:rx + rw] = 1
        # team colours: the cloth round the logo keeps the suit's masks; the logos' white ink takes the trim colour (the
        # accent: white on a red suit, black on a white one, silver on a black one), their other colours stay their own
        ink = ink_of(lay[..., :3]) * float(s['name'] in INK)   # (only the plain white words and marks: a badge keeps its own white on its own colour)
        a0 = a[..., 0]; tn = btn * (1 - a0) + a0 * ink
        A.tint[ry:ry + rh, rx:rx + rw] = tn
        A.acc[ry:ry + rh, rx:rx + rw] = (btn * bac * (1 - a0) + a0 * ink) / np.maximum(tn, 1e-3) * (tn > 1e-3)
        if D is not None:   # (the same patch hi x finer: the sticker drawn again at that size over the cloth scaled up)
            X, Y, RW, RH = (rx - px) * hi, (ry - py) * hi, rw * hi, rh * hi
            def up(z, it=cv2.INTER_LINEAR): return cv2.resize(np.ascontiguousarray(z, np.float32), (RW, RH), interpolation=it)
            b2 = np.clip(up(base, cv2.INTER_CUBIC), 0, 1)
            sw2, sh2 = max(int(round((tx1 - tx0) * hi)), 1), max(int(round((ty1 - ty0) * hi)), 1)
            st2 = np.asarray(im.resize((sw2, sh2), Image.LANCZOS), np.float32) / 255.0
            lay2 = np.zeros((RH, RW, 4), np.float32); ox2, oy2 = int(round(tx0 * hi)), int(round(ty0 * hi))
            xa, ya, xb, yb = max(ox2, 0), max(oy2, 0), min(ox2 + sw2, RW), min(oy2 + sh2, RH)
            if xb > xa and yb > ya: lay2[ya:yb, xa:xb] = st2[ya - oy2:yb - oy2, xa - ox2:xb - ox2]
            lay2 = runtime_blank(s['name'], lay2, ox2, sw2)
            a2 = lay2[..., 3]; ink2 = ink_of(lay2[..., :3]) * float(s['name'] in INK)
            bt2 = np.clip(up(btn), 0, 1); ba2 = np.clip(up(bac), 0, 1)
            D.rgb[Y:Y + RH, X:X + RW] = b2 * (1 - a2[..., None]) + lay2[..., :3] * a2[..., None]; D.cov[Y:Y + RH, X:X + RW] = 1
            tn2 = bt2 * (1 - a2) + a2 * ink2
            D.tint[Y:Y + RH, X:X + RW] = tn2
            D.acc[Y:Y + RH, X:X + RW] = (bt2 * ba2 * (1 - a2) + a2 * ink2) / np.maximum(tn2, 1e-3) * (tn2 > 1e-3)
        if nrm is not None:
            n2 = nxy * 2 - 1   # n' = Q^T n per texel (Q row-major in qn)
            v2 = np.stack([qn[..., 0] * n2[..., 0] + qn[..., 2] * n2[..., 1], qn[..., 1] * n2[..., 0] + qn[..., 3] * n2[..., 1]], -1)
            v2 = v2 * (1 - 0.7 * a)   # (a print is stiffer than the cloth: seams and creases fade under the logo)

            A.nrm[ry:ry + rh, rx:rx + rw, 0] = v2[..., 0] * 0.5 + 0.5; A.nrm[ry:ry + rh, rx:rx + rw, 1] = v2[..., 1] * 0.5 + 0.5
            A.nrm[ry:ry + rh, rx:rx + rw, 2] = cav * (1 - a[..., 0]) + a[..., 0]
        for k, T in clipped.items():
            n = len(T); flat = T.reshape(n * 3, -1); nk = suit_parts[k].KW.shape[1]
            Pn, Nn, KW, KWF = flat[:, 2:5], flat[:, 5:8], flat[:, 8:8 + nk], flat[:, 8 + nk:8 + 2 * nk]
            Nn = Nn / (np.linalg.norm(Nn, axis=1, keepdims=True) + 1e-9)
            dp = DecalPart(Pn, Nn, KW, np.arange(n * 3).reshape(n, 3)); dp.KWF = KWF
            out[k].append((dp, to_atlas(flat[:, 0], flat[:, 1]), 'dsuit'))
    # the team masks run on into the gutters between the patches (finish() bleeds the colour there): a patch's edge texels
    # filter with tinted neighbours, not with untinted grey (a light outline round every logo in team colours)
    import driver_new as dn
    cv_ = A.cov[py:py + ph, px:px + pw] > 0
    for arr in (A.tint, A.acc):
        arr[py:py + ph, px:px + pw] = dn.grow(arr[py:py + ph, px:px + pw].astype(np.float32), cv_, 8)
    if D is not None:
        for arr in (D.tint, D.acc): arr[...] = dn.grow(arr.astype(np.float32), D.cov > 0, 8 * hi)
        if verbose: print('  decals: the page also %dx finer (%d x %d, %.3f mm per texel) for the hero' % (hi, pw * hi, ph * hi, 1000.0 / lo / hi))
    return out
