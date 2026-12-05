# Tools/CarDecals/make_decals.py — the car sticker atlas (Assets/Resources/Car/decals.bytes, a grey PNG that
# CarDecals.cs loads as an R8 texture with mips) and the slot table in C# (Assets/Scripts/Game/CarDecalsSlots.cs).
# One channel, white = ink (coverage); the shader tints it with a livery colour. Layout (1024 x 1024, rows from the top):
#   y   0..511  32 sponsor wordmarks, 4 x 8 cells of 256 x 64 (cell index 0..31)
#   y 512..703  11 team names (Livery.Teams order), cells 32..42, same grid
#   y 704..959  12 team badges 128 x 128, 8 per row (0..10 the teams, 11 the player's)
#   y 960..1023 digits 0..9, 48 x 64 (race numbers: two side by side)
# Sponsors are invented (the trackside boards' names, TracksideArt.AdNames, and 16 more): no real brand. Team marks:
# the team logos thread's art (/mnt/project-files/logos, approved by Adi 2026-12-05). Fonts: SIL OFL (Archivo and
# Titillium from Assets/Resources/Fonts; the rest from github.com/google/fonts, fetched once into ~/.cache).
# usage: python3 make_decals.py [--logos DIR] [--out decals.bytes] [--preview png]
import sys, os, argparse, urllib.request
import numpy as np
from PIL import Image, ImageDraw, ImageFont
HERE = os.path.dirname(os.path.abspath(__file__)); ROOT = os.path.normpath(os.path.join(HERE, '..', '..'))
sys.path.insert(0, HERE)
import slots

FONTS = os.path.join(ROOT, 'Assets', 'Resources', 'Fonts')
CACHE = os.path.expanduser('~/.cache/f2fonts')
GF = 'https://raw.githubusercontent.com/google/fonts/main/ofl/'
REMOTE = {'russo': 'russoone/RussoOne-Regular.ttf', 'orbitron': 'orbitron/Orbitron%5Bwght%5D.ttf',
          'michroma': 'michroma/Michroma-Regular.ttf', 'audiowide': 'audiowide/Audiowide-Regular.ttf',
          'zendots': 'zendots/ZenDots-Regular.ttf', 'kanit': 'kanit/Kanit-ExtraBoldItalic.ttf',
          'saira': 'saira/Saira-Italic%5Bwdth,wght%5D.ttf', 'exo': 'exo2/Exo2-Italic%5Bwght%5D.ttf',
          'chakra': 'chakrapetch/ChakraPetch-BoldItalic.ttf', 'oxanium': 'oxanium/Oxanium%5Bwght%5D.ttf',
          'shoulders': 'bigshouldersdisplay/BigShouldersDisplay%5Bwght%5D.ttf'}
LOCAL = {'archivo_xbi': 'Archivo-ExtraBoldItalic.ttf', 'archivo_xb': 'Archivo-ExtraBold.ttf',
         'tit_black': 'TitilliumWeb-Black.ttf', 'tit_bi': 'TitilliumWeb-BoldItalic.ttf'}

def font_path(key):
    if key in LOCAL: return os.path.join(FONTS, LOCAL[key])
    os.makedirs(CACHE, exist_ok=True); p = os.path.join(CACHE, key + '.ttf')
    if not os.path.exists(p): urllib.request.urlretrieve(GF + REMOTE[key], p)
    return p

def font(key, size, axes=None):
    f = ImageFont.truetype(font_path(key), size)
    if axes:
        try:
            ax = f.get_variation_axes(); vals = []
            for a in ax:
                n = (a['name'] if isinstance(a['name'], str) else a['name'].decode()).lower()
                tag = 'wght' if n.startswith('weight') else 'wdth' if n.startswith('width') else n[:4]
                vals.append(min(max(axes.get(tag, a['default']), a['minimum']), a['maximum']))
            f.set_variation_by_axes(vals)
        except Exception as e:
            print('  (variation axes ignored for', key, e, ')')
    return f

# 32 invented sponsors: name, font, variation axes, skew (deg), tracking (em), mark
SPONSORS = [
    ('VORLEK', 'archivo_xbi', None, 0, 0.02, 'bar'),   ('ZANTRO', 'russo', None, -10, 0.04, None),
    ('QUELBA', 'kanit', None, 0, 0.0, 'tri'),          ('NIMRAX', 'orbitron', {'wght': 900}, 0, 0.06, None),
    ('KAVBRO', 'saira', {'wght': 900, 'wdth': 125}, 0, 0.0, 'dbl'), ('OBRANI', 'russo', None, 0, 0.12, 'dot'),
    ('TEMPIX', 'archivo_xbi', None, 0, 0.0, 'box'),    ('HULGEN', 'exo', {'wght': 900}, 0, 0.03, 'dot'),
    ('BRELTO', 'shoulders', {'wght': 900}, -8, 0.04, 'bar'), ('VASKIN', 'audiowide', None, 0, 0.04, None),
    ('MORLEX', 'chakra', None, 0, 0.02, 'chev'),       ('SKYRAL', 'zendots', None, 0, 0.02, None),
    ('FENRIQ', 'tit_black', None, -12, 0.03, 'bar'),   ('CORVIK', 'oxanium', {'wght': 800}, 0, 0.05, 'box'),
    ('YALDEN', 'archivo_xb', None, 0, 0.10, None),     ('WIXORA', 'kanit', None, 0, 0.0, 'under'),
    ('ZEPHRA', 'saira', {'wght': 800, 'wdth': 100}, 0, 0.02, 'tri'), ('TRIVOX', 'russo', None, 0, 0.08, 'box'),
    ('OMNIRA', 'archivo_xb', None, 0, 0.14, 'under'),      ('PLEXOR', 'orbitron', {'wght': 800}, -6, 0.03, 'chev'),
    ('GALVIK', 'archivo_xbi', None, 0, 0.05, 'under'), ('STRAVO', 'exo', {'wght': 800}, 0, 0.0, 'bar'),
    ('LUMAXA', 'audiowide', None, 0, 0.02, 'dbl'),     ('KYNETO', 'shoulders', {'wght': 900}, -10, 0.10, 'dbl'),
    ('ORBIQ', 'zendots', None, 0, 0.04, 'dot'),        ('HALCYR', 'tit_bi', None, 0, 0.06, 'under'),
    ('VANTRIX', 'chakra', None, 0, 0.0, 'tri'),        ('QUORVA', 'oxanium', {'wght': 800}, -8, 0.02, None),
    ('BRAXEN', 'saira', {'wght': 900, 'wdth': 112}, 0, 0.0, 'box'), ('ELVORA', 'tit_black', None, 0, 0.10, 'chev'),
    ('MIRAXO', 'exo', {'wght': 900}, 0, 0.04, None),   ('DELTRYN', 'archivo_xbi', None, 0, 0.0, 'tri'),
]
TEAMS = ['mercator', 'red_bison', 'ferrara', 'mclaurel', 'willard', 'ashton_marlin', 'alpinist', 'audax', 'haze',
         'racing_bisons', 'cadence']
S = 4                     # drawn at 4x, then reduced (clean edges)
W = H = 1024
CW, CH = 256, 64
BADGE_Y, BS = 704, 128
DIG_Y, DW, DH = 960, 48, 64

def draw_word(name, fkey, axes, skew, track, mark):
    """one sponsor cell (CW x CH at S): white on black, text fitted with a margin"""
    cw, ch = CW * S, CH * S
    pad_x, pad_y = 12 * S, 13 * S
    big = font(fkey, 120 * S // 2, axes)
    # measure the text with tracking
    def layout(f):
        xs = []; x = 0
        for c in name:
            xs.append(x); bb = f.getbbox(c); x += f.getlength(c) + track * f.size
        return xs, x - track * f.size
    xs, tw = layout(big)
    asc_bb = big.getbbox(name); th = asc_bb[3] - asc_bb[1]
    mk_w = 0.62 * th if mark in ('bar', 'tri', 'dot', 'dbl') else 0
    gap = 0.18 * th if mk_w else 0
    avail_w, avail_h = cw - 2 * pad_x, ch - 2 * pad_y
    if mark == 'box': k = min((avail_w) / (tw + 0.56 * th), avail_h / (1.64 * th))
    else: k = min(avail_w / (tw + mk_w + gap), avail_h / th)
    f = font(fkey, max(8, int(big.size * k)), axes)
    xs, tw = layout(f); bb = f.getbbox(name); th = bb[3] - bb[1]
    mk_w = 0.62 * th if mark in ('bar', 'tri', 'dot', 'dbl') else 0; gap = 0.18 * th if mk_w else 0
    im = Image.new('L', (cw * 2, ch), 0); dr = ImageDraw.Draw(im)
    total = tw + mk_w + gap
    x0 = cw - total / 2; y0 = (ch - th) / 2 - bb[1]
    if mark == 'box':   # the name knocked out of a filled box
        bx0, bx1 = x0 - 0.28 * th, x0 + total + 0.28 * th; by0, by1 = ch / 2 - th * 0.82, ch / 2 + th * 0.82
        dr.rectangle([bx0, by0, bx1, by1], fill=255)
    ink = 0 if mark == 'box' else 255
    tx = x0 + mk_w + gap
    for c, xx in zip(name, xs): dr.text((tx + xx, y0), c, font=f, fill=ink)
    ty0, ty1 = ch / 2 - th / 2, ch / 2 + th / 2
    if mark == 'bar':   dr.polygon([(x0 + 0.22 * th, ty0), (x0 + mk_w, ty0), (x0 + mk_w - 0.22 * th, ty1), (x0, ty1)], fill=255)
    elif mark == 'tri': dr.polygon([(x0, ty0), (x0 + mk_w, (ty0 + ty1) / 2), (x0, ty1)], fill=255)
    elif mark == 'dot': dr.ellipse([x0, ty0 + 0.1 * th, x0 + mk_w * 0.95, ty1 - 0.1 * th + (mk_w * 0.95 - 0.8 * th) * 0], fill=255); dr.ellipse([x0 + mk_w * 0.3, (ty0 + ty1) / 2 - mk_w * 0.17, x0 + mk_w * 0.64, (ty0 + ty1) / 2 + mk_w * 0.17], fill=0)
    elif mark == 'dbl':
        for a in (0.0, 0.5): dr.polygon([(x0 + (a + 0.18) * mk_w, ty0), (x0 + (a + 0.42) * mk_w, ty0), (x0 + (a + 0.24) * mk_w, ty1), (x0 + a * mk_w, ty1)], fill=255)
    elif mark == 'chev':
        cx = x0 + total + 0.15 * th
        for a in (0.0, 0.32):
            dr.polygon([(cx + a * th, ty0), (cx + (a + 0.16) * th, ty0), (cx + (a + 0.36) * th, (ty0 + ty1) / 2), (cx + (a + 0.16) * th, ty1), (cx + a * th, ty1), (cx + (a + 0.2) * th, (ty0 + ty1) / 2)], fill=255)
    elif mark == 'under':
        dr.polygon([(x0 - 0.05 * th, ty1 + 0.12 * th), (x0 + total, ty1 + 0.06 * th), (x0 + total * 0.98, ty1 + 0.2 * th), (x0 - 0.08 * th, ty1 + 0.22 * th)], fill=255)
    if skew:
        t = np.tan(np.radians(-skew))
        im = im.transform(im.size, Image.AFFINE, (1, t, -t * ch / 2, 0, 1, 0), resample=Image.BICUBIC)
    # crop the centre cell; if the mark or skew pushed outside, rescale to fit
    a = np.asarray(im); cols = np.where(a.max(0) > 0)[0]
    if len(cols):
        l, r = cols.min(), cols.max()
        if l < pad_x // 2 + cw // 2 or r > cw * 2 - cw // 2 - pad_x // 2:
            sub = im.crop((l - pad_x, 0, r + pad_x, ch)); kk = cw / sub.size[0]
            sub = sub.resize((cw, max(1, int(ch * kk))), Image.LANCZOS)
            cell = Image.new('L', (cw, ch), 0); cell.paste(sub, (0, (ch - sub.size[1]) // 2)); return cell
    return im.crop((cw // 2, 0, cw // 2 + cw, ch))

def alpha_cell(path, w, h, pad):
    a = Image.open(path).convert('RGBA').split()[3]
    a = a.resize((w - 2 * pad, h - 2 * pad), Image.LANCZOS)
    cell = Image.new('L', (w, h), 0); cell.paste(a, (pad, pad)); return cell

def build(logos):
    img = Image.new('L', (W * S, H * S), 0)
    for i, sp in enumerate(SPONSORS):
        c, r = i % 4, i // 4
        img.paste(draw_word(*sp), (c * CW * S, r * CH * S))
    small = img.resize((W, H), Image.LANCZOS)
    for t, nm in enumerate(TEAMS):
        k = 32 + t; c, r = k % 4, k // 4
        wm = os.path.join(logos, f'{t:02d}_{nm}_wordmark.png')
        if os.path.exists(wm): small.paste(alpha_cell(wm, CW, CH, 4), (c * CW, r * CH))
        else: print('missing', wm)
    for b in range(12):
        nm = TEAMS[b] if b < 11 else 'player'
        bp = os.path.join(logos, f'{b:02d}_{nm}_badge.png')
        if os.path.exists(bp): small.paste(alpha_cell(bp, BS, BS, 5), ((b % 8) * BS, BADGE_Y + (b // 8) * BS))
        else: print('missing', bp)
    # digits
    dimg = Image.new('L', (10 * DW * S, DH * S), 0); dr = ImageDraw.Draw(dimg)
    f = font('tit_black', 84 * S)
    for d in range(10):
        bb = dr.textbbox((0, 0), str(d), font=f); tw, th = bb[2] - bb[0], bb[3] - bb[1]
        k = min((DW - 8) * S / tw, (DH - 8) * S / th)
        ff = font('tit_black', int(84 * S * k)); bb = dr.textbbox((0, 0), str(d), font=ff); tw, th = bb[2] - bb[0], bb[3] - bb[1]
        dr.text(((d + 0.5) * DW * S - tw / 2 - bb[0], DH * S / 2 - th / 2 - bb[1]), str(d), font=ff, fill=255)
    small.paste(dimg.resize((10 * DW, DH), Image.LANCZOS), (0, DIG_Y))
    return small

def cs_table():
    """Assets/Scripts/Game/CarDecalsSlots.cs: the slot rows for the shader and the vertex tagging"""
    L = ['// CarDecalsSlots.cs — GENERATED by Tools/CarDecals/make_decals.py from Tools/CarDecals/slots.py: do not edit by hand.',
         '// Each slot: U, V, W rows (u = dot(p, row.xyz) + row.w in the car body frame, model units), info (role, twin slot,',
         '// team-colour panel, facing threshold) and the facing direction. See CarDecals.cs.',
         'using UnityEngine;', '', 'public static partial class CarDecals', '{',
         f'    public const int SlotCount = {len(slots.SLOTS)};', '    static readonly float[] SlotRows =', '    {']
    for s in slots.SLOTS:
        vals = list(s['U']) + list(s['V']) + list(s['W']) + [s['role'], s['twin'], s['panel'], s['nmin']] + list(s['out']) + [float(min(s['parts'])), float(max(s['parts']))]
        L.append('        ' + ', '.join(f'{v:.6f}f' for v in vals) + f', // {s["name"]}')
    L += ['    };', '}', '']
    return '\n'.join(L)

if __name__ == '__main__':
    ap = argparse.ArgumentParser()
    ap.add_argument('--logos', default='/mnt/project-files/logos')
    ap.add_argument('--out', default=os.path.join(ROOT, 'Assets', 'Resources', 'Car', 'decals.bytes'))
    ap.add_argument('--cs', default=os.path.join(ROOT, 'Assets', 'Scripts', 'Game', 'CarDecalsSlots.cs'))
    ap.add_argument('--preview', default=None)
    a = ap.parse_args()
    atlas = build(a.logos)
    atlas.save(a.out, format='PNG', optimize=True)
    print('wrote', a.out, os.path.getsize(a.out), 'bytes')
    if a.preview: atlas.save(a.preview)
    open(a.cs, 'w').write(cs_table()); print('wrote', a.cs)
