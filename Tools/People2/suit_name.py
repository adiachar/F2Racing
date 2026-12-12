# suit_name.py — the player's own name and number on the hero driver's suit (Adi: "the name should be the name of the
# driver"). The suit's three driver stickers (anny/decals.py: 'name' across the back, 'num' and 'flagname' on the belt)
# were baked as "ADI" / "19" into the decal page. Now the page keeps only their cloth (and the belt's chequered flag),
# and the game draws the words itself (Assets/Scripts/People/SuitName.cs, People2Hero.shader): the profile's name across
# the back, its number on the belt, the name's three-letter code beside the flag, into a small coverage texture made
# once when the name or number changes. This tool writes what the game needs for that:
#   Assets/Resources/People2/suitname.bytes: where the three stickers lie in the decal page (people2_dec.png, the
#   atlas' top-left 1024^2: uv x 0..0.25, y 0.5..1), their sizes, and a glyph set of the font the suit's words were
#   drawn in (InterDisplay Black: A-Z, 0-9, a few signs and the Latin capitals with accents; coverage, run-length coded
#   per glyph). Layout: 'SNM1', int 1; per sticker (back name, belt number, belt flag name): float x0, y0, w, h (its
#   words' area in the decal page's uv, y up), float width, height (page pixels), byte left-aligned, byte pad (% of the
#   cap height); float cap height (px), int glyphs; per glyph: uint code point, short x, y (bitmap's top-left from the
#   pen on the baseline, y down), short w, h, float advance, int offset, length (in the coded block); int length, the
#   coded block (0 / 255 followed by a run length 1..255, any other byte as it is)
#   python3 Tools/People2/suit_name.py          (writes suitname.bytes; run again after any rebuild of people2.bytes)
#   python3 Tools/People2/suit_name.py clean    (one-off: paints the baked words out of people2_dec / _atlas / _nrm;
#                                                decals.py now leaves them out, so a rebuilt pack needs no clean)
# The stickers are found on the pack itself (people2.bytes, Driver LOD 0: the decal patches' faces round each sticker's
# place), so the file follows the pack's layout.
import os, sys, struct
import numpy as np, cv2
from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__)); ROOT = os.path.abspath(os.path.join(HERE, '..', '..'))
sys.path.insert(0, os.path.join(HERE, 'anny')); sys.path.insert(0, os.path.join(ROOT, 'Tools', 'Anim'))
import decals
RES = os.path.join(ROOT, 'Assets', 'Resources', 'People2')
OUT = os.path.join(RES, 'suitname.bytes')
PAGE = 1024           # the decal page: atlas pixels (0..1024, 0..1024), people2_dec.png at the same size
MG = 0.03             # decals.build: each patch is its sticker plus this margin round it (in sticker widths / heights)
FONT = decals.FBK     # InterDisplay Black: the back name and the number were drawn in it
CAP = 112             # glyph cap height in pixels (the back name's band is 256 px high: ~190 px caps for a short name)
CHARS = ('ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 -.\'&!?'
         'ÀÁÂÃÄÅÆÇÈÉÊËÌÍÎÏÐÑÒÓÔÕÖØÙÚÛÜÝÞ' 'ĀĂĄĆČĎĐĒĘĚĞĪİŁŃŇŌŐŒŘŚŞŠŢŤŪŮŰŲŸŹŻŽ')

# the three stickers: where decals.placements put them (Anny frame, metres), in the game's frame (x = -x, y = z + DZ,
# z = -y, times SC; the back is z < 0), and how their words sit (pad: decals.text_img's, in cap heights)
STICKERS = [  # name, anny centre (x, z), back?, pad, left-aligned
    ('name', (0.0, 0.372), True, 0.10, False),
    ('num', (-0.095, 0.088), False, 0.10, False),
    ('flagname', (0.095, 0.088), False, 0.12, True),
]


def patches():
    """{sticker: (x0, y0, x1, y1) decal page pixels of its patch (the sticker and its margin)}"""
    import cockpit_arms as ca
    from scipy.sparse import coo_matrix
    from scipy.sparse.csgraph import connected_components
    m = ca.read_pack()['lods'][0]; uv = m['UV'] / 65535.0; I = m['I']
    F = I[((uv[:, 0] < 0.25) & (uv[:, 1] > 0.5))[I].all(1)]
    _, wid = np.unique(m['UV'][:, 0].astype(np.int64) * 65536 + m['UV'][:, 1], return_inverse=True); wid = wid.reshape(-1)
    n = wid.max() + 1; e = np.concatenate([wid[F[:, [0, 1]]], wid[F[:, [1, 2]]]])
    _, lab = connected_components(coo_matrix((np.ones(len(e)), (e[:, 0], e[:, 1])), shape=(n, n)), directed=False)
    fl = lab[wid[F[:, 0]]]; out = {}
    for name, (ax, az), back, *_ in STICKERS:
        want = np.array([-ax * decals.SC, (az + decals.DZ) * decals.SC]); best = None
        for L in np.unique(fl):
            v = np.unique(F[fl == L].ravel()); c = m['P'][v].mean(0)
            if (c[2] < 0) != back: continue
            d = np.hypot(c[0] - want[0], c[1] - want[1])
            if best is None or d < best[0]: best = (d, v)
        d, v = best
        if d > 0.02: raise SystemExit('suit_name: no patch for %s near %s (nearest %.3f m)' % (name, want, d))
        px = uv[v, 0] * 4 * PAGE; py = (1 - (uv[v, 1] - 0.5) * 2) * PAGE
        out[name] = (px.min(), py.min(), px.max(), py.max())
    return out


def areas(P):
    """{sticker: (x0, y0, x1, y1) decal page pixels of its words}: the sticker inside its patch's margin; the belt's
    flag-name only right of the flag (decals.flag_name's layout)"""
    out = {}
    for name, *_ in STICKERS:
        x0, y0, x1, y1 = P[name]; k = MG / (1 + 2 * MG)
        sx0, sx1 = x0 + k * (x1 - x0), x1 - k * (x1 - x0); sy0, sy1 = y0 + k * (y1 - y0), y1 - k * (y1 - y0)
        if name == 'flagname':
            t = decals.text_img(decals.DRIVER, decals.FXB, (255, 255, 255), H=200, pad=0.12)
            fw = int(int(t.height * 0.62) * 1.45); W = fw + 30 + t.width
            sx0 = sx0 + (sx1 - sx0) * (fw + 30) / W
        out[name] = (sx0, sy0, sx1, sy1)
    return out


PADF = 24   # (texels of cloth round an area that the fill reads)


def fill(img, hole, valid):
    """the hole's texels from the cloth round it (valid: the patch's own texels, not the page's gutters), smooth
    (normalised convolution, finer and finer: the folds' slow shading carries on through it; an inpaint left a
    dithered outline of the letters in the normals)"""
    out = img.copy(); known = (valid & ~hole).astype(np.float32)
    for sg in (24.0, 12.0, 6.0, 3.0):
        k = int(sg * 3) | 1
        num = cv2.GaussianBlur(out * known[..., None], (k, k), sg); den = cv2.GaussianBlur(known, (k, k), sg)[..., None]
        est = num / np.maximum(den, 1e-6); ok = den[..., 0] > 0.05
        out[hole & ok] = est[hole & ok]
        known = np.maximum(known, (hole & ok).astype(np.float32) * 0.5)
    return out


def clean():
    """paint the baked words out of the decal page, the atlas' page and the detail normals' page: inside each words
    area, the texels whose tint byte says ink (the words: alpha 1 = the trim colour, the cloth round them 0.5) and a
    few round them, filled from the cloth round them (the folds' normals and the cavity too: the print had flattened
    them under the letters)"""
    P = patches(); A = areas(P)
    files = [('people2_dec.png', 'RGBA'), ('people2_atlas.png', 'RGBA'), ('people2_nrm.png', 'RGB')]
    ims = {f: np.array(Image.open(os.path.join(RES, f)).convert(md)) for f, md in files}
    dec = ims['people2_dec.png']
    for name, (x0, y0, x1, y1) in A.items():
        X0, Y0, X1, Y1 = int(np.floor(x0)) - 2, int(np.floor(y0)) - 2, int(np.ceil(x1)) + 2, int(np.ceil(y1)) + 2
        al = dec[Y0:Y1, X0:X1, 3].astype(np.float32)
        ink = al > np.median(al) + 14
        if name == 'flagname': ink[:, :3] = False   # (the flag's white squares end left of the area)
        if not ink.any(): print('  %s: nothing to clean' % name); continue
        hole = cv2.dilate(ink.astype(np.uint8), np.ones((3, 3), np.uint8), iterations=5)
        px0, py0, px1, py1 = P[name]
        yy, xx = np.mgrid[Y0 - PADF:Y1 + PADF, X0 - PADF:X1 + PADF]
        valid = (xx >= px0 + 1) & (xx < px1 - 1) & (yy >= py0 + 1) & (yy < py1 - 1)
        hp = np.pad(hole, PADF).astype(bool) & valid
        for f, md in files:
            sub = ims[f][Y0 - PADF:Y1 + PADF, X0 - PADF:X1 + PADF]
            sub[...] = np.clip(fill(sub.astype(np.float32), hp, valid) + 0.5, 0, 255).astype(np.uint8)
        print('  %s: %d texels painted out' % (name, int(hole.sum())))
    for f, md in files: Image.fromarray(ims[f], md).save(os.path.join(RES, f), optimize=True)
    print('cleaned', ', '.join(f for f, _ in files))


def rle(b):
    """runs of 0 and 255 as (value, count 1..255), anything else as it is"""
    out = bytearray(); i = 0; n = len(b)
    while i < n:
        v = b[i]
        if v == 0 or v == 255:
            j = i
            while j < n and j - i < 255 and b[j] == v: j += 1
            out += bytes((v, j - i)); i = j
        else: out.append(v); i += 1
    return bytes(out)


def glyphs():
    f = ImageFont.truetype(FONT, 100); hb = f.getbbox('H', anchor='ls'); size = int(round(100 * CAP / -hb[1]))
    f = ImageFont.truetype(FONT, size); cap = -f.getbbox('H', anchor='ls')[1]
    out = []
    for ch in CHARS:
        adv = f.getlength(ch)
        if ch == ' ': out.append((ord(ch), 0, 0, 0, 0, adv, b'')); continue
        x0, y0, x1, y1 = f.getbbox(ch, anchor='ls'); w, h = x1 - x0 + 2, y1 - y0 + 2
        im = Image.new('L', (w, h), 0); ImageDraw.Draw(im).text((1 - x0, 1 - y0), ch, font=f, fill=255, anchor='ls')
        out.append((ord(ch), x0 - 1, y0 - 1, w, h, adv, np.asarray(im, np.uint8).tobytes()))
    return cap, out


def write():
    P = patches(); A = areas(P)
    cap, G = glyphs()
    o = bytearray(b'SNM1'); o += struct.pack('<i', 1)
    for name, _, _, pad, left in STICKERS:
        x0, y0, x1, y1 = A[name]
        # (decal page uv: x right, y up; the area's bottom-left and size; then its size in page pixels for the layout)
        o += struct.pack('<4f', x0 / PAGE, 1 - y1 / PAGE, (x1 - x0) / PAGE, (y1 - y0) / PAGE)
        o += struct.pack('<2f2B', x1 - x0, y1 - y0, int(left), int(round(pad * 100)))
        print('  %-8s words at page px x %.1f-%.1f y %.1f-%.1f (%.1f x %.1f)' % (name, x0, x1, y0, y1, x1 - x0, y1 - y0))
    o += struct.pack('<fi', cap, len(G)); z = bytearray(); raw = 0
    for code, gx, gy, w, h, adv, bits in G:   # (each glyph's coverage coded on its own: the game decodes only the ones it draws)
        c = rle(bits); o += struct.pack('<Ihhhhfii', code, gx, gy, w, h, adv, len(z), len(c)); z += c; raw += len(bits)
    o += struct.pack('<i', len(z)); o += z
    open(OUT, 'wb').write(bytes(o))
    print('wrote %s (%.1f KB: %d glyphs, cap %d px, coverage %d -> %d bytes)' % (OUT, len(o) / 1024, len(G), cap, raw, len(z)))


if __name__ == '__main__':
    clean() if sys.argv[1:] == ['clean'] else write()
