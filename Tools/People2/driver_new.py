# driver_new.py — the game's race driver from Adi's new models (Art/People3/driver_new, 28 Nov 2026):
#   driver_suited_m.glb  CC0 body, Mixamo bone names (52 bones, A-pose), one mesh per part with its own _LOD0..3
#                        (Suit, Boots, Gloves, Body_Suited = head + neck skin, Hands, Hair_Cap, Eyes, Brows), white textures
#   helmet_base.glb      unrigged helmet in the same world frame: shell, visor, visor frame, carbon trim, HANS, padding
# -> the "Driver" body of the public pack people2.bytes (people3.build_drivers). Same game skeleton / retarget as every
# People2 body, so People.Rig, the clips and the IK drive it unchanged. The file's own LODs are used (no decimation of
# the body); only the helmet group (it has one LOD) is decimated for the far LODs.
#  * kept: Suit, Boots, Gloves (LOD 0..3), the neck of Body_Suited (a dark balaclava: the closed helmet hides the face),
#    the helmet group. Dropped (never visible): Hands (inside the gloves), Hair_Cap, Eyes, Brows, helmet padding, tear-offs.
#  * colour: every white texel of suit / gloves / boots / helmet shell is team-tinted (atlas alpha, People2 v2 encoding);
#    the palette regions as before: suit RSuit, accent (side seam stripes, sleeve tops) RStripe, gloves RGlove, boots RBoot,
#    shell RHelmet, helmet top stripe + chin + visor frame RHelmetTop (the team colour), visor RVisor, carbon RBelt, neck RNeck.
#  * the helmet rides on the Head joint. No HANS collar (not worn walking round the garage / on the podium).
#  * the file's Normal + ORM maps are baked into the atlas colour as cavity / AO shading (the People2 shader has no normal map).
import os
import sys
import numpy as np
import cv2
from PIL import Image
from p2io import Model
from retarget import Src, skin_repose, weights22, MIX
import build as B

SRC = 'Art/People3/driver_new'
# ANNY: the player's driver from Adi's Anny build (Art/People3/driver_anny/driver_anny.glb, Tools/People2/anny/anny_glb.py):
# a cloth-simulated suit with its own colours and sponsor stickers already painted, boots and gloves; the helmet stays
# helmet_base.glb (moved onto the Anny head). False = the driver_new body as before.
ANNY = True
ANNY_GLB = 'Art/People3/driver_anny/driver_anny.glb'
# the fitted suit (Anny frame) the decals snap to: anny_glb.py's input, also kept in the repo next to the glb
DECAL_OBJ = os.path.join(os.path.dirname(os.path.abspath(__file__)), '../../Art/People3/driver_anny/suit_fit_points.npy')
HEAD, SPINE3 = 5, 3
AO_BAKE, AO_DIST, AO_STRENGTH = False, 0.16, 0.85   # baked ambient occlusion (bake_ao): off (Adi: it read as a dirty suit in game), ray reach (m), strength
HERO_AO, HERO_AO_DIST = True, 0.16   # per-vertex occlusion of the hero LOD in its bind pose for People2Hero (hero_ao; pack v3)
CREW_ALBEDO = 'Art/People3/driver_anny/crew_albedo.png'   # the pit crew's overalls (people3.build_crew, Resources/People2/people4)
CREW_SKIP = ('name', 'num', 'flagname')   # the driver's own stickers the crew do not wear
APOSE = True   # bind the driver in the fitted suit's own pose (arms ~48 deg down), not the game's T-pose (apose)
COLLAR_TRIM = False   # the collar's dark piping welt and the contact shadow below it: off (Adi: "something black on the neck")
NECK_CLEAN = True     # the cloth round the collar's foot: smooth normals, kept inside it below its foot (neck_normals; Adi: "the edges near the neck are not clear")
GLOVE_FIX = True   # anny/gloves.py: fingertip tops red (no nails), seam / grip detail normals
DECAL_HI = 2   # the hero's logos also drawn this many times finer for their own texture (people2_dec.png; 0 = only the atlas page)
DECAL_TEX = 1024   # ... which is then filtered down to this size: the page's own (2048^2 was 4x the memory for a first mip no
                   # view uses: the menu reads mips 3-4, a close-up 1-2; drawn at 2x, the logos' edges are anti-aliased from it)
NECK_Y = 1.55            # Body_Suited faces below this keep (neck); above is the face / skull inside the helmet
HELMET_LODS = [None, 900, 400, 150]
HELMET_SCALE = 1.08
# BARE: also build the helmet-off variants (People.GBare face, the hand-held helmet). Adi: "never show the driver face,
# always make him wear the helmet": off, so the pack has the helmet-on row only (People.DriverHelmet() is then null: the
# menu stands him with his helmet on, the pre-race walk starts with it on) and the head / hair / eyes tiles are not used
BARE = False


def srgb_dec(x): return np.where(x <= 0.04045, x / 12.92, np.power((x + 0.055) / 1.055, 2.4))


def raster_attr(A, uvc, attr, mask_out=None):
    """rasterise per-corner attributes (F,3,k) of faces with atlas uvs (F,3,2; 0..1, v down) into atlas-sized (h,w,k);
    returns (values, covered)"""
    H, W = A.h, A.w; k = attr.shape[2]
    out = np.zeros((H, W, k), np.float32); cov = np.zeros((H, W), bool)
    px = uvc * np.array([W, H])
    for t in range(len(px)):
        xs, ys = px[t, :, 0], px[t, :, 1]
        x0, x1 = max(int(np.floor(xs.min())), 0), min(int(np.ceil(xs.max())), W - 1)
        y0, y1 = max(int(np.floor(ys.min())), 0), min(int(np.ceil(ys.max())), H - 1)
        if x0 > x1 or y0 > y1: continue
        den = (ys[1] - ys[2]) * (xs[0] - xs[2]) + (xs[2] - xs[1]) * (ys[0] - ys[2])
        if abs(den) < 1e-9: continue
        gx, gy = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
        w0 = ((ys[1] - ys[2]) * (gx - xs[2]) + (xs[2] - xs[1]) * (gy - ys[2])) / den
        w1 = ((ys[2] - ys[0]) * (gx - xs[2]) + (xs[0] - xs[2]) * (gy - ys[2])) / den
        w2 = 1 - w0 - w1
        ins = (w0 >= -0.02) & (w1 >= -0.02) & (w2 >= -0.02)
        if not ins.any(): continue
        v = w0[..., None] * attr[t, 0] + w1[..., None] * attr[t, 1] + w2[..., None] * attr[t, 2]
        sub = out[y0:y1 + 1, x0:x1 + 1]; sub[ins] = v[ins]; cov[y0:y1 + 1, x0:x1 + 1] |= ins
    return out, cov


def mat_image(M, mat_name, slot):
    """a material's normal / occlusion image (PIL, RGB) by material name; slot 'normal' | 'orm'"""
    import io, os
    g = M.G.g
    for m in g.materials:
        if m.name != mat_name: continue
        if slot == 'normal': tx = m.normalTexture
        else: tx = m.occlusionTexture or (m.pbrMetallicRoughness.metallicRoughnessTexture if m.pbrMetallicRoughness else None)
        if tx is None: return None
        im = g.images[g.textures[tx.index].source]
        bv = g.bufferViews[im.bufferView]; raw = M.G.buffer(bv.buffer)[(bv.byteOffset or 0):(bv.byteOffset or 0) + bv.byteLength]
        return Image.open(io.BytesIO(raw)).convert('RGB')
    return None


def bake_relief(A, key, M, d, k_cav=0.22, k_ao=0.55):
    tx, ty, tw, th, *_ = A.tiles[key]
    nrm = mat_image(M, d['mat'], 'normal'); orm = mat_image(M, d['mat'], 'orm')
    shade = np.ones((th, tw), np.float32)
    if nrm is not None:
        n = np.asarray(nrm.resize((tw, th), Image.LANCZOS), np.float32) / 255.0 * 2 - 1
        slope = np.clip(np.sqrt(n[..., 0] ** 2 + n[..., 1] ** 2), 0, 1)       # 0 = flat, 1 = steep (a seam / fold)
        blur = cv2.GaussianBlur(slope, (0, 0), 3.0)
        cav = np.clip(slope - blur, 0, None)                                      # the narrow creases, not the broad curves
        shade *= 1.0 - np.clip(k_cav * cav * 3.0, 0, 0.45)
    if orm is not None:
        ao = np.asarray(orm.resize((tw, th), Image.LANCZOS), np.float32)[..., 0] / 255.0
        shade *= 1.0 - k_ao * (1.0 - ao) * 0.6
    A.rgb[ty:ty + th, tx:tx + tw] *= shade[..., None]
    print('   relief', key, 'mean shade', round(float(shade.mean()), 3), 'min', round(float(shade.min()), 2))


def smooth(x, a, b): return np.clip((x - a) / (b - a), 0, 1)


def grow(arr, cov, n=6):
    """a mask grown into the texels no face covers (a few px round each island: mips / bilinear keep clean edges)"""
    a = arr.copy(); free = ~cov; k = np.ones((3, 3), np.uint8)
    for _ in range(n): a = np.where(free, np.maximum(a, cv2.dilate(a, k)), a)
    return a


def team_masks(rgb):
    """team colour masks of a painted red-and-white gear texture (sRGB 0..1, H x W x 3): tint = 1 on the red / white
    family (reds, dark reds, whites, the anti-aliased mixes between them; not black, grey-dark or other hues: palms, soles,
    the crest's yellow), accent share = how white it is (People2 v2: the red takes the team colour, the white the trim)"""
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    mx = rgb.max(-1); mn = rgb.min(-1)
    fam = (1 - smooth(np.abs(g - b) / (mx + 1e-3), 0.12, 0.25)) * smooth(r - np.maximum(g, b), -0.06, -0.02)
    tint = fam * smooth(mx, 0.12, 0.22)
    sat = (mx - mn) / (mx + 1e-3)
    acc = 1 - smooth(sat, 0.06, 0.70)   # (the suit red's saturation is ~0.73, its white ~0.02)
    return tint.astype(np.float32), (acc * (tint > 0.01)).astype(np.float32)


def paint_helmet(A, shell, frame, hc, hs, hshift, crew=False):
    """the helmet's livery on the shell tile (People2 v2 tint): the base in RHelmet, a sweeping side band, a thin
    parallel line and the centre stripe in the accent (RHelmetTop), dark pin lines along their edges, a dark sponsor
    strip over the visor (the visor frame) with a white word, small logos on the chin bar, the number on the back; a
    soft occlusion towards the visor opening and the rim. Designed on the helmet model's own frame (helmet_base.glb:
    y up, z forward, x across; visor opening y 1.61-1.68 at the front)"""
    sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), 'anny'))
    import decals
    def raw(P): return (P - hshift - hc) / hs + hc
    uvh = A.map('shell', shell.uv)[shell.I]
    v, cov = raster_attr(A, uvh, np.concatenate([raw(shell.P)[shell.I], shell.N[shell.I]], axis=2))
    tx, ty, tw, th, *_ = A.tiles['shell']
    p = v[ty:ty + th, tx:tx + tw, :3].astype(np.float64); n = v[ty:ty + th, tx:tx + tw, 3:]; cv = cov[ty:ty + th, tx:tx + tw]
    x, y, z = p[..., 0], p[..., 1], p[..., 2]
    ang = np.abs(np.arctan2(x, z - 0.03)) / np.pi        # 0 = straight ahead, 1 = straight back (round the head's centre)
    px = 0.0007                                         # (anti-alias ramp ~ a texel at 1024^2)
    def band(d, half): return np.clip((half - np.abs(d)) / px + 0.5, 0, 1)
    ss = lambda t: t * t * (3 - 2 * t)
    # the side band: low on the chin bar, along under the visor, sweeping up to the back of the crown
    t = np.clip((ang - 0.22) / 0.70, 0, 1)
    yb = 1.586 + 0.006 * np.clip(ang / 0.22, 0, 1) + 0.150 * ss(t)
    hw = 0.016 + 0.010 * ss(t)
    d = y - yb
    acc = band(d, hw)
    acc = np.maximum(acc, band(d - (hw + 0.012), 0.0035) * (ang > 0.30))          # a thin parallel line above it
    # the centre stripe over the top, from the visor to the back (narrower at the back)
    top = (y > 1.70) & (n[..., 1] > -0.2)
    wst = 0.020 - 0.008 * np.clip((0.12 - z) / 0.24, 0, 1)
    acc = np.maximum(acc, band(x, wst) * top * (z < 0.16))
    # dark pin lines along every edge of the accent (always readable, whatever the two colours)
    pin = np.maximum(band(d - hw - 0.0022, 0.0011), band(d + hw + 0.0022, 0.0011))
    pin = np.maximum(pin, band(np.abs(x) - wst - 0.0022, 0.0011) * top * (z < 0.16))
    col = np.full(p.shape, 0.80)
    tint = np.ones(x.shape)
    # soft occlusion: into the visor opening and round the bottom rim (the paint itself stays one tone)
    ao = 1 - 0.22 * np.exp(-np.maximum(y - 1.515, 0) / 0.012) - 0.12 * np.exp(-np.abs(y - 1.645) / 0.012) * (z > 0.06)
    col *= ao[..., None]
    col = col * (1 - pin[..., None]) + 0.04 * pin[..., None]; tint *= 1 - pin
    # stickers (own colours, untinted): small title discs on the chin bar sides, the number on the back
    def stamp(img, c, e1, e2, w, sel):
        a_ = np.asarray(img, np.float32) / 255.0; h_ = w * img.height / img.width
        u = ((p - c) @ e1) / w + 0.5; vv = 0.5 - ((p - c) @ e2) / h_
        ok = sel & cv & (u >= 0) & (u < 1) & (vv >= 0) & (vv < 1)
        out = np.zeros(p.shape[:2] + (4,), np.float32)
        xs = (u[ok] * (a_.shape[1] - 1)).astype(np.float32); ys = (vv[ok] * (a_.shape[0] - 1)).astype(np.float32)
        for k in range(4): out[ok, k] = cv2.remap(a_[..., k], xs[None], ys[None], cv2.INTER_LINEAR)[0]
        return out[..., :3], out[..., 3]
    def put(img, c, e1, e2, w, sel):
        nonlocal col, tint
        rgb, a = stamp(img, np.asarray(c, float), np.asarray(e1, float), np.asarray(e2, float), w, sel)
        col = col * (1 - a[..., None]) + rgb * a[..., None]; tint *= 1 - a
    up = np.array([0.0, 1.0, 0.0])
    for sgn in (1.0, -1.0):   # chin bar, both sides (seen from the side: reads front to back on each side)
        sel = (x * sgn > 0.04) & (y < 1.61) & (z > 0.02)
        put(decals.disc_logo(300), (sgn * 0.118, 1.566, 0.118), (0, 0, sgn), up, 0.030, sel)
    num = decals.text_img('19', decals.FBK, (245, 245, 242), H=220, pad=0.12)
    nb = np.asarray(num, np.float32); ab = cv2.dilate(nb[..., 3], np.ones((15, 15), np.uint8))   # (a dark outline round it)
    o = np.zeros_like(nb); o[..., :3] = 15; o[..., 3] = ab; oi = Image.fromarray(o.astype(np.uint8)); oi.alpha_composite(num)
    if not crew: put(oi, (0.0, 1.70, -0.118), (1, 0, 0), up, 0.050, (z < -0.06))   # (the crew's helmets: no number)
    A.rgb[ty:ty + th, tx:tx + tw][cv] = col[cv].astype(np.float32)
    A.tint[ty:ty + th, tx:tx + tw][cv] = tint[cv]; A.acc[ty:ty + th, tx:tx + tw][cv] = (acc * tint)[cv]
    # the visor frame: a dark strip with a sponsor word each side of the middle (its own uvs in the shell texture)
    uvf = A.map('shell', frame.uv)[frame.I]
    vf, cf = raster_attr(A, uvf, np.concatenate([raw(frame.P)[frame.I]], axis=2))
    pf = vf[ty:ty + th, tx:tx + tw]; cfm = cf[ty:ty + th, tx:tx + tw]
    if cfm.any():
        A.rgb[ty:ty + th, tx:tx + tw][cfm] = 0.035; A.tint[ty:ty + th, tx:tx + tw][cfm] = 0.0; A.acc[ty:ty + th, tx:tx + tw][cfm] = 0.0
        word = decals.fit(decals.text_img('VORLEK', decals.FBK, (245, 245, 242), H=200, pad=0.06), 586, 168)   # (made up; the old word's size)
        wa = np.asarray(word, np.float32) / 255.0
        fx, fy, fz = pf[..., 0], pf[..., 1], pf[..., 2]
        # (along the strip: the angle round the head, so the word wraps with the brow)
        fang = np.arctan2(fx, fz - 0.03)
        mid = cfm & (np.abs(fang) < 0.5)
        ymid = 0.5 * (fy[mid].min() + fy[mid].max()) if mid.any() else 1.681
        hgt = 0.6 * (fy[mid].max() - fy[mid].min()) if mid.any() else 0.018
        ww = hgt * word.width / word.height / 0.14   # (the word ~60% of the strip's height; its width as an angle round the ~14 cm brow)
        for c0 in (-0.36, 0.36):
            u = (c0 - fang) / ww + 0.5; vv = 0.5 - (fy - ymid) / hgt
            ok = cfm & (u >= 0) & (u < 1) & (vv >= 0) & (vv < 1)
            if not ok.any(): continue
            xs = (u[ok] * (wa.shape[1] - 1)).astype(np.float32); ys = (vv[ok] * (wa.shape[0] - 1)).astype(np.float32)
            al = cv2.remap(wa[..., 3], xs[None], ys[None], cv2.INTER_LINEAR)[0]
            sub = A.rgb[ty:ty + th, tx:tx + tw]; cur = sub[ok]
            sub[ok] = cur * (1 - al[:, None]) + 0.95 * al[:, None]
    # bleed the painted texels a few px into the gaps (mips)
    for arr in (A.tint, A.acc):
        sub = arr[ty:ty + th, tx:tx + tw]; arr[ty:ty + th, tx:tx + tw] = grow(sub.astype(np.float32), cv | cfm, 4)


def lum_of(img_rgb):
    lin = srgb_dec(np.asarray(img_rgb, np.float32) / 255.0)
    return 0.2126 * lin[..., 0] + 0.7152 * lin[..., 1] + 0.0722 * lin[..., 2]


# ---------------------------------------------------------------- sponsor stickers (made-up brands) projected on the suit
BRANDS = [  # name, background, text, glyph
    ('ZORVEX', (250, 204, 21), (20, 20, 24), 'bolt'), ('KALDRIX', (245, 245, 245), (200, 30, 40), 'tri'),
    ('MYRELLO', (16, 28, 64), (245, 245, 245), 'bars'), ('QUINTAVO', (245, 245, 245), (22, 24, 30), 'ring'),
    ('FLUXORA', (245, 120, 30), (255, 255, 255), 'dot'), ('VANTRYX', (226, 232, 240), (30, 70, 160), 'bars'),
    ('GLORVEN', (22, 160, 110), (255, 255, 255), 'tri'), ('DRAXIO', (14, 14, 18), (245, 245, 245), 'bolt'),
    ('NELVARA', (20, 150, 170), (255, 255, 255), 'ring'), ('SKORVIK', (236, 72, 120), (255, 255, 255), 'dot')]
FONT = '/usr/share/fonts/truetype/freefont/FreeSansBold.ttf'


def sticker(brand, w_px, h_px):
    """a neat flat sticker (RGBA, 4x supersampled): rounded plate, a small glyph, the name in bold caps"""
    from PIL import ImageDraw, ImageFont
    name, bg, fg, glyph = brand; S = 4; W, H = w_px * S, h_px * S
    im = Image.new('RGBA', (W, H), (0, 0, 0, 0)); d = ImageDraw.Draw(im)
    d.rounded_rectangle((0, 0, W - 1, H - 1), radius=int(H * 0.22), fill=bg + (255,))
    d.rounded_rectangle((int(H * 0.06), int(H * 0.06), W - 1 - int(H * 0.06), H - 1 - int(H * 0.06)), radius=int(H * 0.17), outline=fg + (255,), width=max(2, int(H * 0.04)))
    g = int(H * 0.46); gx, gy = int(H * 0.32), H // 2
    if glyph == 'bolt': d.polygon([(gx, gy - g), (gx - g // 2, gy + g // 8), (gx - g // 10, gy + g // 8), (gx - g // 3, gy + g), (gx + g // 2, gy - g // 8), (gx + g // 12, gy - g // 8)], fill=fg + (255,))
    elif glyph == 'tri': d.polygon([(gx, gy - g), (gx + g, gy + g), (gx - g, gy + g)], fill=fg + (255,))
    elif glyph == 'ring': d.ellipse((gx - g, gy - g, gx + g, gy + g), outline=fg + (255,), width=max(3, g // 3))
    elif glyph == 'dot': d.ellipse((gx - g, gy - g, gx + g, gy + g), fill=fg + (255,))
    else:
        for i in range(3): d.rectangle((gx - g, gy - g + i * (g * 2 // 3), gx + g, gy - g + i * (g * 2 // 3) + g // 3), fill=fg + (255,))
    x0 = int(H * 0.32 + g + H * 0.14); size = int(H * 0.5)
    f = ImageFont.truetype(FONT, size)
    while f.getlength(name) > W - x0 - H * 0.2 and size > 8: size -= 2; f = ImageFont.truetype(FONT, size)
    d.text((x0, H // 2), name, font=f, fill=fg + (255,), anchor='lm')
    return im.resize((w_px, h_px), Image.LANCZOS)


# (brand index, approx centre (x, y, z) on the suit, outward direction, width m, height m, 'up' hint)
DECALS = [
    (0, (0.075, 1.30, 0.10), (0, 0.2, 1), 0.105, 0.034, (0, 1, 0)),   # left chest
    (1, (-0.075, 1.30, 0.10), (0, 0.2, 1), 0.095, 0.032, (0, 1, 0)),  # right chest
    (2, (0.0, 1.05, 0.12), (0, 0, 1), 0.10, 0.03, (0, 1, 0)),         # belly
    (3, (0.10, 0.80, 0.09), (0, 0, 1), 0.10, 0.03, (0, 1, 0)),        # left thigh front
    (4, (-0.10, 0.62, 0.09), (0, 0, 1), 0.085, 0.028, (0, 1, 0)),     # right thigh front (lower)
    (5, (0.30, 1.46, 0.0), (0, 1, 0.1), 0.10, 0.03, (1, 0, 0)),       # left upper arm (top)
    (6, (-0.30, 1.46, 0.0), (0, 1, 0.1), 0.095, 0.03, (1, 0, 0)),     # right upper arm (top)
    (7, (0.0, 1.38, -0.09), (0, 0.1, -1), 0.16, 0.05, (0, 1, 0)),     # back, upper
    (8, (0.08, 1.10, -0.09), (0, 0, -1), 0.09, 0.028, (0, 1, 0)),     # back, lower left
    (9, (-0.10, 0.48, 0.06), (0, 0, 1), 0.08, 0.026, (0, 1, 0)),      # right shin front
    (3, (0.12, 0.42, 0.06), (0, 0, 1), 0.075, 0.025, (0, 1, 0)),      # left shin front
]


def paint_decals(A, s0, key='suit'):
    """project the stickers onto the suit's atlas tile through the surface position map: each texel knows its 3D point,
    so a decal is a plane patch (centre, normal, up) sampled where the surface lies within it"""
    uvc = A.map(key, s0.uv)[s0.I]
    v, cov = raster_attr(A, uvc, np.concatenate([s0.P[s0.I], s0.N[s0.I]], axis=2))
    p = v[..., :3]; n = v[..., 3:] / (np.linalg.norm(v[..., 3:], axis=2, keepdims=True) + 1e-6)
    tx, ty, tw, th, *_ = A.tiles[key]
    for bi, c, dr, w, h, up in DECALS:
        w *= 1.7; h *= 1.7
        c = np.array(c, float); dr = np.array(dr, float); dr /= np.linalg.norm(dr)
        # snap the centre onto the surface: the suit vertices near it facing the decal's way
        vs = s0.P; ns = s0.N
        near = (np.linalg.norm(vs - c, axis=1) < 0.06) & (ns @ dr > 0.4)
        if near.sum() < 3: print('  decal', BRANDS[bi][0], 'no surface at', c); continue
        c = vs[near].mean(0); nm = ns[near].mean(0); nm /= np.linalg.norm(nm)
        right = np.cross(nm, np.array(up, float)); right /= np.linalg.norm(right) + 1e-9; upv = np.cross(right, nm)
        # (mirror: the model is mirrored in x for Unity, so a left-side sticker keeps reading left to right as seen from outside)
        rel = p - c
        u = rel @ right; vv = rel @ upv; dn = rel @ nm
        inside = cov & (np.abs(u) < w / 2) & (np.abs(vv) < h / 2) & (np.abs(dn) < 0.03) & ((n @ nm) > 0.55)
        if not inside.any(): print('  decal', BRANDS[bi][0], 'covers no texels'); continue
        spx = int(max(64, w / 0.0035)); sh = int(max(24, spx * h / w))
        img = np.asarray(sticker(BRANDS[bi], spx, sh), np.float32) / 255.0
        su = (u / w + 0.5) * (spx - 1); sv = (0.5 - vv / h) * (sh - 1)
        samp = cv2.remap(img, su.astype(np.float32), sv.astype(np.float32), cv2.INTER_LINEAR, borderMode=cv2.BORDER_CONSTANT, borderValue=(0, 0, 0, 0))
        a = samp[..., 3] * inside
        sl = (slice(ty, ty + th), slice(tx, tx + tw))
        A.rgb[sl] = A.rgb[sl] * (1 - a[sl][..., None]) + samp[..., :3][sl] * a[sl][..., None]
        A.tint[sl] *= (1 - a[sl]); A.acc[sl] *= (1 - a[sl])
        print('   decal', BRANDS[bi][0], 'texels', int((a > 0.5).sum()))


class Part:
    """one prim brought to the game: re-posed positions / normals, weights, atlas uvs"""
    def __init__(self, d, src, joint=None):
        self.name = d['name']; self.I = d['I']; self.uv = d['uv']; self.img = d['img']
        if d['J'] is not None:
            self.P, self.N = skin_repose(src, d['P'], d['N'], d['J'], d['W'])
            self.KW = weights22(src, d['J'], d['W'])
        else:  # rigid: all on one game joint (the Mixamo node of that joint)
            node = src.idx[MIX[joint]]
            J = np.full((len(d['P']), 1), node); W = np.ones((len(d['P']), 1))
            self.P, self.N = skin_repose(src, d['P'], d['N'], J, W)
            self.KW = np.zeros((len(d['P']), 22)); self.KW[:, joint] = 1.0

    def select(self, keep_faces):
        self.I = self.I[keep_faces]
        return self


def finalize_n(parts, kinds):
    """vertex arrays straight from the glb vertices (their own normals: hard edges stay hard): parts = list of
    (Part, atlas uv per vertex (n,2), kind) -> mesh dict as build.finalize makes"""
    P, N, UV, KW, KWF, R, Acc, I, FK = [], [], [], [], [], [], [], [], []
    base = 0
    for part, uv, kind in parts:
        used = np.unique(part.I.reshape(-1)); remap = -np.ones(len(part.P), int); remap[used] = np.arange(len(used))
        P.append(part.P[used]); N.append(part.N[used]); UV.append(uv[used]); KW.append(part.KW[used])
        KWF.append(getattr(part, 'KWF', part.KW)[used])   # (the weights it was re-posed with, where the game's differ: apose)
        r = np.full(len(used), B.KIND_REG[kind], np.uint8); a = np.full(len(used), B.ACC_REG.get(kind, B.KIND_REG[kind]), np.uint8)
        R.append(r); Acc.append(a); I.append(remap[part.I] + base); FK += [kind] * len(part.I); base += len(used)
    return dict(P=np.concatenate(P), N=np.concatenate(N), UV=np.concatenate(UV), KW=np.concatenate(KW), R=np.concatenate(R),
                A=np.concatenate(Acc), I=np.concatenate(I), FK=np.array(FK), IH=np.zeros((0, 3), int), KWF=np.concatenate(KWF))


def build(repo, A, Q, rect, crew=False):
    """the new driver into atlas A (the driver's area: rect = (x, y, w, h), 1024^2 of the atlas = suit; gloves / boots /
    shell / solid tiles below it); returns (src, [mesh dict per LOD], height)"""
    # new kinds -> palette regions
    B.KIND_REG.update({'dneck': B.RNeck, 'dtrim': B.RBelt, 'dglove': B.RGlove, 'dboot': B.RBoot, 'dframe': B.RHelmetTop})
    B.ACC_REG['dsuit'] = B.RStripe; B.ACC_REG['dhelmet'] = B.RHelmetTop; B.ACC_REG['dframe'] = B.RHelmetTop
    M = Model(f'{repo}/{ANNY_GLB}' if ANNY else f'{repo}/{SRC}/driver_suited_m.glb'); src = Src(M, 1.0); src.repose(Q)
    Mh = Model(f'{repo}/{SRC}/helmet_base.glb')
    hshift = np.zeros(3)
    if ANNY:  # the helmet was modelled round driver_new's head: move it onto this head (rest pose, Unity space)
        M0 = Model(f'{repo}/{SRC}/driver_suited_m.glb'); s0 = Src(M0, 1.0)
        hshift = src.P[src.idx['Head']] - s0.P[s0.idx['Head']] + np.array([0.0, -0.015 - 0.0125 - 0.032, 0.0])  # (sits 1.5 cm lower: the Anny neck is longer; 1.25 cm more: the head was lowered, anny_glb NECK_DROP; 3.2 cm more (Adi: it sat high, the chin showing under it): the eyes mid-visor, ~2.5 cm of shell over the scalp, the chin bar down over the jaw)
        print('  anny head shift', np.round(hshift, 3))
    byname = {}
    for d in M.prims: byname.setdefault(d['name'], d)
    # ---- parts per LOD
    def lod(name, k): return byname[f'{name}_LOD{k}']
    suit = [Part(lod('Suit', k), src) for k in range(4)]
    boots = [Part(lod('Boots', k), src) for k in range(4)]
    gloves = [Part(lod('Gloves', k), src) for k in range(4)]
    bare = ANNY and BARE and 'Head_LOD0' in byname   # the helmet-off head (face, eyes, hair / beard shells)
    if bare:
        headp = [Part(lod('Head', k), src) for k in range(4)]
        eyes = [Part(lod('Eyes', k), src) for k in range(4)]
        hair = [Part(lod('Hair', k), src) for k in range(4)]
    neck = []
    for k in range(4):
        p = Part(lod('Body_Suited', k), src)
        c = p.P[p.I].mean(1)
        neck.append(p if ANNY else p.select(c[:, 1] < NECK_Y))
    if ANNY:   # (Adi: "his chin is visible below" the helmet): the neck piece is a balaclava going straight up into the
        # helmet: above the collar its jaw and chin are drawn in to the neck's own round (no chin under the chin bar)
        for p in neck:
            y = p.P[:, 1]; ring = (y > 1.43) & (y < 1.47)
            cxz = np.median(p.P[ring][:, [0, 2]], axis=0)
            d = p.P[:, [0, 2]] - cxz; r = np.linalg.norm(d, axis=1) + 1e-9
            lim = 1.06 * np.percentile(r[ring], 90)
            t = smooth(y, 1.47, 1.50)
            rn = np.where(r > lim, r + (lim - r) * t, r)
            p.P = p.P.copy(); p.P[:, [0, 2]] = cxz + d * (rn / r)[:, None]
            n0 = B.vnormals(p.P, p.I)
            if np.sum(n0 * p.N) < 0: n0 = -n0
            p.N = n0
    pip, cedge = collar_fit(suit) if ANNY else (None, None)
    hp = {}
    for d in Mh.prims:
        key = d['name'] + ':' + d['mat']
        hp[key] = d
    shell = Part(hp['Helmet_Shell:Helmet_Shell'], src, HEAD)
    frame = Part(hp['Helmet_Visor:Helmet_Shell'], src, HEAD)
    visor = Part(hp['Helmet_Visor:Helmet_Visor'], src, HEAD)
    trim = Part(hp['Helmet_Trim:Helmet_Trim'], src, HEAD)
    seal = Part(hp['Helmet_VisorSeal:Helmet_Rubber'], src, HEAD)
    hans = Part(hp['HANS:HANS_Carbon'], src, SPINE3)
    tether = Part(hp['HANS:HANS_Tether'], src, SPINE3)
    # the helmet reads small over the narrow shoulders: 8% bigger about its centre (the model's own proportions otherwise)
    hc = np.array([0.0, 1.62, 0.04])
    hs = 0.985 if ANNY else HELMET_SCALE  # (ANNY: a real helmet to body ratio, ~27.5 cm wide on a 1.75 m driver; was 0.94: Adi saw it sit high, the chin showing under it)
    for hpart in (shell, frame, visor, trim, seal): hpart.P = hc + (hpart.P - hc) * hs + hshift
    # ---- atlas tiles (atlas = 2048 x 1024: the suit 1024^2 at rect, gloves / boots / shell / solid tiles to its right)
    x, y, w, h = rect
    # (ANNY: atlas 4096 x 2048: the suit 2048^2 in the right half, its sharp decal page where the suit was)
    simg = Image.open(f'{repo}/{CREW_ALBEDO}') if crew else suit[0].img   # (the pit crew's overalls: anny/suit_paint.py SUIT_DESIGN=crew)
    A.place('suit', simg, (x + 2048, y, 2048, 2048) if ANNY else (x, y, 1024, 1024))
    if ANNY and os.path.exists(f'{repo}/Art/People3/driver_anny/suit_nrm.png'):   # (Tools/People2/anny/suit_normal.py)
        A.place_nrm('suit', f'{repo}/Art/People3/driver_anny/suit_nrm.png')
    # (ANNY + bare: the boots get the lower right 1024^2 (laces, stripes, the number: gear_paint.py), the hair moves up)
    big = ANNY
    A.place('gloves', gloves[0].img, (x + 1024, y, 512, 512))
    if ANNY and GLOVE_FIX:   # (no black "nails" on the fingertips; seams, topstitch and palm grip in the detail normals)
        sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), 'anny'))
        import gloves as gl
        gl.fix(A, gloves[0])
    A.place('boots', boots[0].img, (x + 1024, y + 1024, 1024, 1024) if big else (x + 1536, y, 512, 512))
    A.place('shell', shell.img, (x, y + 1024, 1024, 1024) if ANNY and not bare else (x + 1024, y + 512, 512, 512))
    so = (x + 1792, y) if big else (x + 1536, y + 512)
    sol = {'dark': (so[0], so[1], 32, 32), 'visor': (so[0] + 32, so[1], 32, 32), 'frame': (so[0] + 64, so[1], 32, 32),
           'neck': (so[0] + 96, so[1], 32, 32)}
    for k, r in sol.items(): A.place(k, None, r, solid=(0.5, 0.5, 0.5) if k in ('frame', 'neck') else (0.03, 0.03, 0.035) if k != 'visor' else (0.02, 0.025, 0.04))
    if bare:  # (atlas 2048 x 2048: the head's tiles in the lower half) their own colours: no tint
        A.place('head', headp[0].img, (x, y + 1024, 1024, 1024))
        A.place('hair', hair[0].img, (x + 1536, y + 512, 512, 512) if big else (x + 1024, y + 1024, 512, 512))
        A.place('eyes', eyes[0].img, (x + 1536, y, 256, 256) if big else (x + 1536, y + 1024, 256, 256))
        for key in ('head', 'hair', 'eyes'):
            tx, ty, tw, th, *_ = A.tiles[key]; A.tint[ty:ty + th, tx:tx + tw] = 0.0; A.acc[ty:ty + th, tx:tx + tw] = 0.0
        # hair / beard shells: alpha clip by strand coverage (People2Hair)
        tx, ty, tw, th, *_ = A.tiles['hair']
        al = np.asarray(hair[0].img.convert('RGBA'), np.float32)[..., 3] / 255.0
        A.cutm[ty:ty + th, tx:tx + tw] = 1; A.cut[ty:ty + th, tx:tx + tw] = cv2.resize(al, (tw, th), interpolation=cv2.INTER_AREA)

    def tile_uv(key, n): rx, ry, rw, rh = A.tiles[key][:4]; return np.tile([(rx + rw / 2) / A.w, (ry + rh / 2) / A.h], (n, 1))
    if ANNY:   # (Adi: a suit for every team: the suit's red takes the team colour, its white the trim; gloves and boots too)
        B.ACC_REG['dglove'] = B.RStripe; B.ACC_REG['dboot'] = B.RStripe
        A.sep_acc = True
        for key in ('suit', 'gloves', 'boots'):
            tx, ty, tw, th, *_ = A.tiles[key]
            A.tint[ty:ty + th, tx:tx + tw], A.acc[ty:ty + th, tx:tx + tw] = team_masks(A.rgb[ty:ty + th, tx:tx + tw])
            band = getattr(A, 'glove_band', None) if key == 'gloves' else None
            if band is not None:   # (the glove's black at its edge with the red: a tinted near-black, anny/gloves.py)
                A.tint[ty:ty + th, tx:tx + tw][band] = 1.0; A.acc[ty:ty + th, tx:tx + tw][band] = 0.0
    # ---- sponsor logos / text as sharp decal patches on the suit (LOD 0): Tools/People2/anny/decals.py
    dec = {}
    if ANNY and os.path.exists(DECAL_OBJ):
        sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), 'anny'))
        import decals
        dec = decals.build(A, [lod('Suit', k) for k in range(4)], suit, DECAL_OBJ, (x, y, 1024, 1024), lods=(1,) if crew else (0,),
                           skip=CREW_SKIP if crew else (), hi=0 if crew else DECAL_HI)   # (the crew: sponsors on their top LOD, no driver name / number)
    # ---- seams / quilting: cavity from the normal map + the ORM occlusion, multiplied into the colour (no shader cost)
    for key, nm in (('suit', 'Suit'), ('gloves', 'Gloves'), ('boots', 'Boots')):
        if not ANNY: bake_relief(A, key, M, byname[f'{nm}_LOD0'])
    # ---- tint / accent masks from the textures and from the surface itself (stripes by position / normal)
    for key, part, thr, reg in (('suit', suit[0], 0.45, None), ('gloves', gloves[0], 0.55, None), ('boots', boots[0], 0.45, None)):
        tx, ty, tw, th, *_ = A.tiles[key]
        lum = lum_of(part.img.convert('RGB').resize((tw, th), Image.LANCZOS))
        if not ANNY: A.tint[ty:ty + th, tx:tx + tw] = smooth(lum, thr, thr + 0.2)
    tx, ty, tw, th, *_ = A.tiles['shell']; A.tint[ty:ty + th, tx:tx + tw] = 1.0
    for k in ('frame', 'neck', 'dark'):
        rx, ry, rw, rh, *_ = A.tiles[k]; A.tint[ry:ry + rh, rx:rx + rw] = 1.0
    rx, ry, rw, rh, *_ = A.tiles['frame']; A.acc[ry:ry + rh, rx:rx + rw] = 1.0
    # accent: suit side-seam stripes (outer sides of torso and legs) and the tops of the sleeves
    s0 = suit[0]; uvc = A.map('suit', s0.uv)[s0.I]  # (F,3,2)
    at = np.concatenate([s0.P[s0.I], s0.N[s0.I]], axis=2)  # position + normal per corner
    v, cov = raster_attr(A, uvc, at)
    p, n = v[..., :3], v[..., 3:]
    nn = n / (np.linalg.norm(n, axis=2, keepdims=True) + 1e-6)
    out = nn[..., 0] * np.sign(p[..., 0] + 1e-6)   # how far the surface faces outward (sideways)
    side = smooth(out, 0.50, 0.57) * (1 - smooth(out, 0.74, 0.81)) * smooth(np.abs(p[..., 0]), 0.045, 0.06) * smooth(p[..., 1], 0.12, 0.2) * smooth(1.40 - p[..., 1], 0.0, 0.05)
    sleeve = smooth(nn[..., 1], 0.82, 0.9) * smooth(np.abs(p[..., 0]), 0.2, 0.24) * smooth(p[..., 1], 1.0, 1.05) * smooth(np.abs(p[..., 0]), 0.0, 0.02)
    # (the stripes are 1-2 cm wide bands: by the normal on the legs / torso, the top of the arm on the sleeves)
    acc = np.maximum(side, sleeve) * cov
    if cedge is not None and COLLAR_TRIM:   # (the collar stands proud of the suit, its own piece: a soft contact shadow on the cloth below its foot)
        ccx, ccz, ta, ty, rb, cuv = cedge
        a_ = np.arctan2(p[..., 0] - ccx, p[..., 2] - ccz)
        dn = np.interp(a_, np.r_[ta - 2 * np.pi, ta, ta + 2 * np.pi], np.r_[ty, ty, ty]) - p[..., 1]
        sd = (np.hypot(p[..., 0] - ccx, p[..., 2] - ccz) < rb + 0.03) * (cov > 0) * (dn > -0.003) * (1 - smooth(dn, 0.0, 0.012))
        su, sv = (A.map('suit', np.array([cuv])) * [A.w, A.h])[0].astype(int)   # (not on the collar's own white texel)
        sd[max(sv - 6, 0):sv + 7, max(su - 6, 0):su + 7] = 0
        sx, sy, sw, sh = A.tiles['suit'][:4]
        A.rgb[sy:sy + sh, sx:sx + sw] *= (1 - 0.4 * sd[sy:sy + sh, sx:sx + sw])[..., None]
        print('  collar shadow texels', int((sd > 0.05).sum()))
    sx, sy, sw, sh, *_ = A.tiles['suit']
    acc = grow(acc.astype(np.float32), cov, 5)
    if not ANNY: A.acc = np.maximum(A.acc, acc * (A.tint > 0.5))
    # accent on the shell: centre stripe over the top + the chin
    uvh = A.map('shell', shell.uv)[shell.I]
    vh, covh = raster_attr(A, uvh, np.concatenate([shell.P[shell.I], shell.N[shell.I]], axis=2))
    ph = vh[..., :3]
    stripe = smooth(0.026 - np.abs(ph[..., 0]), 0.0, 0.01) * smooth(ph[..., 1], 1.706, 1.726)
    chin = smooth(1.578 - ph[..., 1], 0.0, 0.01) * smooth(ph[..., 2], 0.02, 0.04)
    accs = grow((np.maximum(stripe, chin) * covh).astype(np.float32), covh, 5)
    tx, ty, tw, th, *_ = A.tiles['shell']
    if ANNY:   # (Adi: "make the helmet texture more realistic": a painted race-helmet livery, sponsor strip, number)
        paint_helmet(A, shell, frame, hc, hs, hshift, crew)
    else:
        m = np.zeros((A.h, A.w), np.float32); m[ty:ty + th, tx:tx + tw] = accs[ty:ty + th, tx:tx + tw]
        A.acc = np.maximum(A.acc, m)
    if not ANNY: paint_decals(A, suit[0])
    # ---- helmet group as faces with atlas uvs
    def hgroup():
        rows = []
        rows.append((shell, A.map('shell', shell.uv), 'dhelmet'))
        rows.append((frame, A.map('shell', frame.uv) if ANNY else tile_uv('frame', len(frame.P)), 'dframe'))
        rows.append((visor, tile_uv('visor', len(visor.P)), 'dvisor'))
        rows.append((trim, tile_uv('dark', len(trim.P)), 'dtrim'))
        rows.append((seal, tile_uv('dark', len(seal.P)), 'dtrim'))
        return rows
    H = hgroup()
    lods = []
    for k in range(4):
        parts = [(suit[k], A.map('suit', suit[k].uv), 'dsuit')] + dec.get(k, []) + [(boots[k], A.map('boots', boots[k].uv), 'dboot'),
                 (gloves[k], A.map('gloves', gloves[k].uv), 'dglove'), (neck[k], tile_uv('neck', len(neck[k].P)), 'dneck')]
        if k == 0 and pip is not None and COLLAR_TRIM: parts.append((pip, tile_uv('dark', len(pip.P)), 'dtrim'))
        if HELMET_LODS[k] is None:
            parts += H
            m = finalize_n(parts, None)
        else:
            m = finalize_n(parts, None)
            hm = decimated_helmet(H, HELMET_LODS[k])
            m = concat(m, hm)
        lods.append(m)
    allp = np.concatenate([lods[0]['P']])
    height = float(allp[:, 1].max() - allp[:, 1].min())
    if crew: lods = lods[1:]   # (the crew: no 20k hero LOD; up to six on screen)
    if ANNY and AO_BAKE: bake_ao(A, lods[0])
    if not bare:
        if APOSE: apose(src, [lods])
        if ANNY and HERO_AO and not crew: hero_ao(lods[0])
        if os.environ.get('F2_DUMP') and not crew:
            np.savez(os.environ['F2_DUMP'], **{f'helm_{k}': lods[0][k] for k in ('P', 'N', 'UV', 'I', 'KW', 'R', 'A', 'AO') if k in lods[0]},
                     J=np.array([src.P[src.idx[n]] for n in MIX]), PAR=np.array(Q.parent[:len(MIX)]))   # (the bind's joints: pose_dump.py)
        if os.environ.get('F2_DUMP_REST') and APOSE and not crew:   # (the hero LOD skinned to the T-pose rest with the game's weights: a far pose from the bind, to look at the logos bending)
            m = dict(lods[0]); bi, bw = B.quant_weights(m['KW'])
            Mx = np.einsum('vk,vkab->vab', bw / 255.0, src.T_rest[bi.astype(int)])
            m['P'] = np.einsum('vab,vb->va', Mx[:, :, :3], m['P']) + Mx[:, :, 3]
            n = np.einsum('vab,vb->va', Mx[:, :, :3], m['N']); m['N'] = n / (np.linalg.norm(n, axis=1, keepdims=True) + 1e-12)
            np.savez(os.environ['F2_DUMP_REST'], **{f'helm_{k}': m[k] for k in ('P', 'N', 'UV', 'I', 'KW', 'R', 'A')})
        return src, [lods], height
    # variant 1 (People.GBare): helmet off: the suit with the head, eyes and the hair / beard shells (second sub-mesh)
    B.KIND_REG.update({'dskin': B.RNeck, 'deye': B.RNeck})
    blods, hlods = [], []
    for k in range(4):
        m = finalize_n([(suit[k], A.map('suit', suit[k].uv), 'dsuit')] + dec.get(k, []) + [(boots[k], A.map('boots', boots[k].uv), 'dboot'),
                        (gloves[k], A.map('gloves', gloves[k].uv), 'dglove'), (headp[k], A.map('head', headp[k].uv), 'dskin'),
                        (eyes[k], A.map('eyes', eyes[k].uv), 'deye')], None)
        hm = finalize_n([(hair[k], A.map('hair', hair[k].uv), 'shell')], None)
        n0 = len(m['P'])
        for key in ('P', 'N', 'UV', 'KW', 'R', 'A', 'KWF'): m[key] = np.concatenate([m[key], hm[key]])
        m['IH'] = hm['I'] + n0
        blods.append(m)
        # variant 2: the helmet alone (People.DriverHelmet: held in the hand, put on at the start)
        hlods.append(finalize_n(H, None) if HELMET_LODS[k] is None else decimated_helmet(H, HELMET_LODS[k]))
    if os.environ.get('F2_DUMP'):   # (a look at the finished LOD 0 meshes outside the game: Tools/People2/anny/render_pack.py)
        np.savez(os.environ['F2_DUMP'], **{f'{v}_{k}': blods[0][k] if v == 'bare' else lods[0][k] for v in ('bare', 'helm') for k in ('P', 'N', 'UV', 'I', 'KW', 'R', 'A')})
    return src, [lods, blods, hlods], height


def bake_ao(A, m):
    """(Adi: the path-traced previews looked real, the game flat and plastic: the game has no shadow in the folds)
    ambient occlusion of the LOD 0 mesh (anny/ao_bake.py, Blender ray casts; the rest pose) baked into the atlas colour
    of every face with real texture area (suit, decal pages, gloves, boots, helmet shell; not the solid swatches):
    the folds, the collar under the helmet, the crotch, the gaps between the parts darken as in the previews. In
    the colour, so every shader and LOD has it at no cost."""
    import subprocess, tempfile
    tmp = tempfile.mkdtemp()
    np.savez(f'{tmp}/in.npz', P=m['P'], N=m['N'], I=m['I'])
    r = subprocess.run(['blender', '-b', '-P', os.path.join(os.path.dirname(os.path.abspath(__file__)), 'anny', 'ao_bake.py'), '--',
                        f'{tmp}/in.npz', f'{tmp}/ao.npy', '64', str(AO_DIST)], capture_output=True, text=True)
    if not os.path.exists(f'{tmp}/ao.npy'): print('  ao bake failed:', r.stdout[-400:], r.stderr[-400:]); return
    ao = np.load(f'{tmp}/ao.npy').astype(np.float64)
    uv = m['UV'][m['I']]
    e1, e2 = uv[:, 1] - uv[:, 0], uv[:, 2] - uv[:, 0]
    keep = np.abs(e1[:, 0] * e2[:, 1] - e1[:, 1] * e2[:, 0]) * A.w * A.h > 0.5   # (faces with texels of their own)
    v, cov = raster_attr(A, uv[keep], ao[m['I'][keep]][..., None])
    occ = np.where(cov, 1.0 - v[..., 0], 0.0).astype(np.float32)
    occ = grow(occ, cov, 6)
    lin = 1.0 - AO_STRENGTH * occ                       # (linear light; the atlas colour is sRGB)
    A.rgb *= (lin ** (1 / 2.2))[..., None]
    print('  ao baked into the atlas: mean %.3f, texels %d' % (ao.mean(), int(cov.sum())))


def hero_ao(m):
    """(Adi: "why are we having it like the game when we can have it like the preview": the path-traced preview has soft
    shadow from the light all round, under the helmet, the arms, in the folds; the game's ambient is one flat sky)
    ambient occlusion of the hero LOD in its bind pose (anny/ao_bake.py, Blender ray casts against the figure without
    its helmet: collar, arms, folds), smoothed over 2 cm (no seams, no ray noise, no blotches), none on the collar, the
    balaclava and the helmet, fading in over the 5 cm below the collar (Adi: "some dirty black thing near the collar"),
    per vertex in the pack (v3, vertex colour b: 0 open .. 255 shut). Not in the colour: People2Hero takes it off the sky light (and a part of the
    key light), so a lit fold keeps its colour (the atlas bake read as a dirty suit); every other shader ignores it."""
    import subprocess, tempfile
    from scipy.spatial import cKDTree
    tmp = tempfile.mkdtemp()
    R = np.asarray(m['R']).astype(int); helm = np.isin(R, (B.RHelmet, B.RHelmetTop, B.RVisor))
    # (Adi: "some dirty black thing near the collar"): the helmet casts nothing here (its soft shadow on the suit is the
    # shader's capsule, PeopleCapsules.cs), so the white collar and the shoulders under it stay clean
    np.savez(f'{tmp}/in.npz', P=m['P'], N=m['N'], I=m['I'][~np.all(helm[m['I']], axis=1)])
    r = subprocess.run(['blender', '-b', '-P', os.path.join(os.path.dirname(os.path.abspath(__file__)), 'anny', 'ao_bake.py'), '--',
                        f'{tmp}/in.npz', f'{tmp}/ao.npy', '96', str(HERO_AO_DIST)], capture_output=True, text=True)
    if not os.path.exists(f'{tmp}/ao.npy'): print('  hero ao failed:', r.stdout[-400:], r.stderr[-400:]); return
    occ = 1.0 - np.load(f'{tmp}/ao.npy').astype(np.float64)
    nb = cKDTree(m['P']).query_ball_point(m['P'], 0.02)   # (2 cm: soft, no blotches on the white)
    occ = np.array([occ[j].mean() for j in nb])
    # none on the collar, the balaclava and the helmet itself, fading in over the 5 cm below the collar (a clean neck line)
    hi = m['P'][:, 1] > 1.40; uvr = np.round(m['UV'], 5)
    u_, c_ = np.unique(uvr[hi & (R == B.RSuit)], axis=0, return_counts=True)
    col = hi & (R == B.RSuit) & np.all(uvr == u_[np.argmax(c_)], axis=1)
    dcol = cKDTree(m['P'][col]).query(m['P'])[0] if col.sum() else np.full(len(R), 1.0)
    occ *= smooth(dcol, 0.01, 0.05) * ~(col | helm | (R == B.RNeck))
    m['AO'] = np.clip(np.round(occ * 255), 0, 255).astype(np.uint8)
    print('  hero ao: mean occlusion %.3f, 90%% %.3f' % (occ.mean(), np.percentile(occ, 90)))


def apose(src, rows):
    """the finished meshes back into the fitted suit's own pose (Anny's A-pose: the arms ~48 deg down). They were re-posed
    up to the game's T-pose by a linear blend (skin_repose) and every clip then turns the arms down again by a second
    blend: at the shoulder the two compound (Adi: "the arms feel disconnected", "the shoulder and arm joint is very narrow
    and the dress is very tight there"). Each vertex is put back by the exact inverse of its re-pose blend with the pack's
    own four weights (so the T-pose rest is unchanged), and body_record binds at the A-pose (src.apose): a clip's
    arms-down pose is then one ~35 deg blend from the shape the cloth was fitted in. In place."""
    T = np.zeros((22, 3, 4))
    for j in range(22):
        node = src.idx[MIX[j]]; D = src.D[node]
        T[j, :, :3] = D; T[j, :, 3] = src.P2[node] - D @ src.P[node]
    for row in rows:
        for m in row:
            bi, bw = B.quant_weights(m.pop('KWF', m['KW']))   # (the logo patches: the cloth's own weights, not their rigid ones)
            Mx = np.einsum('vk,vkab->vab', bw / 255.0, T[bi.astype(int)])
            A3, c = Mx[:, :, :3], Mx[:, :, 3]
            m['P'] = np.linalg.solve(A3, (m['P'] - c)[..., None])[..., 0]
            n = np.einsum('vba,vb->va', A3, m['N']); m['N'] = n / (np.linalg.norm(n, axis=1, keepdims=True) + 1e-12)
    src.apose = True; src.T_rest = T


def collar_hem(p, cm, cx, cz):
    """(Adi: "the edges near the neck are not clear"): the collar band's lowest rings (anny/collar.py: the foot tucked
    in, a rolled hem above it) crossed over each other round the sides (a ring lower than the one under it), so its
    lower edge showed as a ragged white lip over the cloth. The foot loop and the four rings above it are laid out
    again from the foot's height and the hem's radius, both smoothed round the neck (a Gaussian of 8 deg): the
    foot 4 mm in, then 1.5, 5 and 9 mm up at the hem's radius, the fifth ring kept at least 13 mm up. LOD 0 only."""
    F = p.I[np.all(cm[p.I], axis=1)]
    E = np.sort(np.concatenate([F[:, [0, 1]], F[:, [1, 2]], F[:, [2, 0]]]), axis=1)
    ue, ce = np.unique(E, axis=0, return_counts=True)
    be = ue[ce == 1]; lab = {int(v): int(v) for v in np.unique(be)}
    def root(v):
        while lab[v] != v: lab[v] = lab[lab[v]]; v = lab[v]
        return v
    for a_, b_ in be: lab[root(int(a_))] = root(int(b_))
    bv = np.unique(be); rt_ = np.array([root(int(v)) for v in bv])
    foot = bv[rt_ == min(set(rt_), key=lambda r_: p.P[bv[rt_ == r_], 1].mean())]
    ring = np.full(len(p.P), 99); ring[foot] = 0
    for k_ in range(4):
        nx = ring[ue[:, 0]] == k_; ring[ue[nx, 1]] = np.minimum(ring[ue[nx, 1]], k_ + 1)
        nx = ring[ue[:, 1]] == k_; ring[ue[nx, 0]] = np.minimum(ring[ue[nx, 0]], k_ + 1)
    a = np.arctan2(p.P[:, 0] - cx, p.P[:, 2] - cz); r = np.hypot(p.P[:, 0] - cx, p.P[:, 2] - cz)
    def round_mean(sel, val):   # (val over the verts sel, as a smooth function of the angle, at every vertex)
        d = (a[:, None] - a[sel][None, :] + np.pi) % (2 * np.pi) - np.pi
        g = np.exp(-0.5 * (d / np.radians(8)) ** 2)
        return (g @ val) / np.maximum(g.sum(1), 1e-9)
    yf = round_mean(ring == 0, p.P[ring == 0, 1])
    ro = round_mean((ring >= 1) & (ring <= 3), r[(ring >= 1) & (ring <= 3)])
    P = p.P.copy()
    for k_, dy, dr in ((0, 0.0, -0.004), (1, 0.0015, 0.0), (2, 0.005, 0.0), (3, 0.009, 0.0)):
        s_ = ring == k_
        P[s_, 1] = yf[s_] + dy; sc = (ro[s_] + dr) / np.maximum(r[s_], 1e-9)
        P[s_, 0] = cx + (P[s_, 0] - cx) * sc; P[s_, 2] = cz + (P[s_, 2] - cz) * sc
    s_ = ring == 4; P[s_, 1] = np.maximum(P[s_, 1], yf[s_] + 0.013)
    # (the band's normals again from its new shape, the side kept as the old ones face)
    n = np.zeros_like(P); fn = np.cross(P[F[:, 1]] - P[F[:, 0]], P[F[:, 2]] - P[F[:, 0]])
    for c_ in range(3): np.add.at(n, F[:, c_], fn)
    n /= np.linalg.norm(n, axis=1, keepdims=True) + 1e-12
    if np.sum(n[cm] * p.N[cm]) < 0: n = -n
    hem = cm & (ring <= 5)
    p.N = p.N.copy(); p.N[hem] = n[hem]; p.P = P
    print(f'  collar hem: foot loop {len(foot)} verts, rings 0-4 laid out again ({int((ring <= 4).sum())} verts)')


def neck_band(p, cm, binof, rad, ybot):
    """the cloth round the collar's foot: 1 under the collar and at its foot, fading out over the 4 cm below and 12-17 cm
    out from the neck (the shoulder tops)"""
    dy = ybot[binof(p.P)] - p.P[:, 1]
    return np.where(~cm & (dy > -0.03), (1 - smooth(dy, 0.015, 0.04)) * (1 - smooth(rad(p.P), 0.12, 0.17)), 0.0)


def neck_adj(p, cm):
    """the position-welded cloth round the neck: welded positions, faces, collar mask, cloth-only adjacency, degree"""
    import scipy.sparse as sp
    from scipy.spatial import cKDTree
    rep = np.array([min(j) for j in cKDTree(p.P).query_ball_point(p.P, 1e-4)])   # (copies within 0.1 mm: one vertex)
    first, inv = np.unique(rep, return_inverse=True); inv = inv.reshape(-1); I = inv[p.I]; nw = len(first)
    cw = np.zeros(nw, bool); cw[inv[np.where(cm)[0]]] = True
    E = np.concatenate([I[:, [0, 1]], I[:, [1, 2]], I[:, [2, 0]]]); E = np.concatenate([E, E[:, ::-1]])
    E = E[~cw[E[:, 0]] & ~cw[E[:, 1]]]
    Adj = sp.coo_matrix((np.ones(len(E)), (E[:, 0], E[:, 1])), shape=(nw, nw)).tocsr(); Adj.data[:] = 1.0
    deg = np.maximum(np.asarray(Adj.sum(1)).ravel(), 1)[:, None]
    return first, inv, I, cw, Adj, deg


def shoulder_ease(p, cm, binof, rad, ybot, tab, h0, nh):
    """(Adi: the collar's edge "not clear", a white spike on the shoulder in game): at the sides the shoulder tops run
    in flat against the collar, rising over its foot here and dipping under it there, so the line between them was the
    ragged cut of the cloth's folds through the collar's wall. The up-facing cloth there (normal up > 0.3) from 1 cm
    inside to 1.5 cm outside the hem's radius is levelled to 2 mm above the foot (fully up to 3 mm out, back to its
    own height 1.5 cm out; down by at most 12 mm, up by at most 6): it meets the collar's wall along one even line."""
    hb = np.clip(np.round(ybot / 0.002).astype(int) - h0, 0, nh - 3)
    NB = len(ybot); rfoot = np.max(np.stack([tab[np.arange(NB), hb + i] for i in range(3)]), axis=0)
    b = binof(p.P); r = rad(p.P); y = p.P[:, 1]
    yt = ybot[b] + 0.002
    w = (~cm) * smooth(p.N[:, 1], 0.3, 0.5) * (r > rfoot[b] - 0.01) * (1 - smooth(r - rfoot[b], 0.003, 0.015)) * (np.abs(y - yt) < 0.025)
    dy = w * np.clip(yt - y, -0.012, 0.006)
    p.P = p.P.copy(); p.P[:, 1] += dy
    print(f'  shoulder tops levelled at the collar foot: {int((np.abs(dy) > 1e-4).sum())} verts, down {-dy.min() * 1000:.1f} mm, up {dy.max() * 1000:.1f} mm')


def neck_normals(p, cm, w):
    """the cloth's normals round the collar from its new surface, smoothed (the cloth meets the collar's foot in a fan
    of long thin triangles, each tip with its own normal: they shaded as dark wedges fanning out under the collar;
    12 Laplacian passes), blended in by the band weight w; the old normals elsewhere"""
    first, inv, I, cw, Adj, deg = neck_adj(p, cm)
    W = p.P[first]; nw = len(W)
    No = np.zeros((nw, 3)); np.add.at(No, inv, p.N); No /= np.linalg.norm(No, axis=1, keepdims=True) + 1e-12
    Nw = B.vnormals(W, I)
    Nw *= np.where(np.sum(Nw * No, axis=1) < 0, -1.0, 1.0)[:, None]
    ww = np.zeros(nw); np.maximum.at(ww, inv, w); ww[cw] = 0.0
    for _ in range(12):
        Nw += 0.6 * ww[:, None] * (Adj @ Nw / deg - Nw); Nw /= np.linalg.norm(Nw, axis=1, keepdims=True) + 1e-12
    m = No * (1 - ww[:, None]) + Nw * ww[:, None]
    m /= np.linalg.norm(m, axis=1, keepdims=True) + 1e-12
    p.N = np.where(ww[inv][:, None] > 0, m[inv], p.N)


def collar_fit(suit):
    """(Adi: the collar's red / white line "not clear", "the white neck band should feel like an extra piece"): the
    stand-up collar (anny/collar.py: its own band of faces in the Suit mesh, all on the white swatch texel) gets the
    suit's cloth under it pushed in 7 mm below its surface (the cloth showed through its foot as red teeth), and on LOD 0
    a dark piping welt round its lower edge. Returns the piping part (LOD 0) and the collar's lower edge (cx, cz, the
    edge's angles round the neck and heights) for the contact shadow on the suit below it."""
    from types import SimpleNamespace
    pip, edge = None, None
    for k, p in enumerate(suit):
        hi = p.P[:, 1] > 1.40
        uvr = np.round(p.uv, 5); u, c = np.unique(uvr[hi], axis=0, return_counts=True)
        cm = hi & np.all(uvr == u[np.argmax(c)], axis=1)
        C = p.P[cm]
        if len(C) < 30: continue
        cx, cz = (C[:, 0].min() + C[:, 0].max()) / 2, (C[:, 2].min() + C[:, 2].max()) / 2
        NB = 72; bw = 2 * np.pi / NB
        def ang(Q): return np.arctan2(Q[:, 0] - cx, Q[:, 2] - cz)
        def binof(Q): return ((ang(Q) + np.pi) / bw).astype(int) % NB
        def rad(Q): return np.hypot(Q[:, 0] - cx, Q[:, 2] - cz)
        def measure():
            C = p.P[cm]; bc, rc = binof(C), rad(C)
            ybot = np.full(NB, np.inf); ytop = np.full(NB, -np.inf)
            hsl = np.round(C[:, 1] / 0.002).astype(int); h0 = hsl.min() - 2; nh = hsl.max() - h0 + 3
            tab = np.zeros((NB, nh))   # the collar's outer radius per angle bin and 2 mm of height
            for db in (-1, 0, 1):
                np.minimum.at(ybot, (bc + db) % NB, C[:, 1]); np.maximum.at(ytop, (bc + db) % NB, C[:, 1])
                for dh in (-1, 0, 1): np.maximum.at(tab, ((bc + db) % NB, hsl - h0 + dh), rc)
            return ybot, ytop, h0, nh, tab
        ybot, ytop, h0, nh, tab = measure()
        ws = neck_band(p, cm, binof, rad, ybot) if NECK_CLEAN else np.zeros(len(p.P))
        if NECK_CLEAN and k == 0:   # (LOD 0: the collar's hem laid out cleanly, the shoulder tops eased down under its foot)
            collar_hem(p, cm, cx, cz)
            ybot, ytop, h0, nh, tab = measure()
            shoulder_ease(p, cm, binof, rad, ybot, tab, h0, nh)
        S = np.where(~cm)[0]; Q = p.P[S]; b = binof(Q); r = rad(Q); hq = np.round(Q[:, 1] / 0.002).astype(int) - h0
        ok = (r < 0.2) & (Q[:, 1] > ybot[b] - 0.001) & (Q[:, 1] < ytop[b] + 0.004) & (hq >= 0) & (hq < nh)
        rt = np.where(ok, tab[b, np.clip(hq, 0, nh - 1)] - 0.007, np.inf)
        sc = np.where(ok & (rt > 0) & (r > rt), rt / np.maximum(r, 1e-9), 1.0)
        wc = np.zeros(len(p.P))
        if NECK_CLEAN:   # (below the foot: the cloth 3 mm inside the collar's surface there, opening out over ~1.5 cm,
            # where it hangs close under the foot (front, back); the shoulder tops standing out at the sides keep their place)
            hb = np.clip(np.round(ybot / 0.002).astype(int) - h0, 0, nh - 3)
            rfoot = np.max(np.stack([tab[np.arange(NB), hb + i] for i in range(3)]), axis=0)
            dy = ybot[b] - Q[:, 1]
            rl = rfoot[b] - 0.003 + np.maximum(dy, 0.0) * 0.6
            w = (1 - smooth(r - rfoot[b], 0.008, 0.02)) * (1 - smooth(dy, 0.008, 0.018)) * (dy >= 0.001) * (r < 0.2)
            rn = r - w * np.maximum(r - rl, 0.0)
            sc = np.where(w > 0, rn / np.maximum(r, 1e-9), sc); wc[S] = w * (r > rl)
        p.P = p.P.copy(); p.P[S, 0] = cx + (Q[:, 0] - cx) * sc; p.P[S, 2] = cz + (Q[:, 2] - cz) * sc
        if NECK_CLEAN: neck_normals(p, cm, np.maximum(ws, wc))
        print(f'  collar LOD{k}: {int(cm.sum())} verts, cloth pushed under it at {int((sc < 1).sum())}, normals smoothed {int((ws > 0.05).sum())}, kept inside below its foot {int((wc > 0.05).sum())}')
        if k: continue
        # the collar's lower edge: its open boundary loop low down (the folded-under foot)
        F = p.I[np.all(cm[p.I], axis=1)]
        E = np.sort(np.concatenate([F[:, [0, 1]], F[:, [1, 2]], F[:, [2, 0]]]), axis=1)
        ue, ce = np.unique(E, axis=0, return_counts=True)
        be = ue[ce == 1]; lab = {int(v): int(v) for v in np.unique(be)}   # (two open loops: the foot and the lip's inner end)
        def root(v):
            while lab[v] != v: lab[v] = lab[lab[v]]; v = lab[v]
            return v
        for a_, b_ in be: lab[root(int(a_))] = root(int(b_))
        bv = np.unique(be); rt_ = np.array([root(int(v)) for v in bv])
        bv = bv[rt_ == min(set(rt_), key=lambda r_: p.P[bv[rt_ == r_], 1].mean())]
        ta = ang(p.P[bv]); o = np.argsort(ta); ta, ty = ta[o], p.P[bv, 1][o]
        edge = (cx, cz, ta, ty, float(np.median(rad(p.P[bv]))), u[np.argmax(c)])
        # the piping: the collar's two lowest bands of faces (its folded foot and the 4 mm above it: edge rings 0..2 out
        # from that loop), 0.7 mm proud
        ring = np.full(len(p.P), 99); ring[bv] = 0; ue2 = ue
        for k_ in range(2):
            nx = ring[ue2[:, 0]] == k_; ring[ue2[nx, 1]] = np.minimum(ring[ue2[nx, 1]], k_ + 1)
            nx = ring[ue2[:, 1]] == k_; ring[ue2[nx, 0]] = np.minimum(ring[ue2[nx, 0]], k_ + 1)
        low = ring <= 2
        PF = F[np.all(low[F], axis=1)]
        used = np.unique(PF); rm = -np.ones(len(p.P), int); rm[used] = np.arange(len(used))
        pip = SimpleNamespace(P=p.P[used] + p.N[used] * 0.0007, N=p.N[used].copy(), I=rm[PF], KW=p.KW[used].copy(), uv=p.uv[used])
        print(f'  collar piping: {len(PF)} faces')
    return pip, edge


def decimated_helmet(H, target):
    """the helmet group welded and decimated (pymeshlab, vertices kept): smooth-normal mesh like the other LODs"""
    Pall, Iall, UVall, KWall, kind = [], [], [], [], []; base = 0
    for part, uv, k in H:
        Pall.append(part.P); UVall.append(uv[part.I]); KWall.append(part.KW); Iall.append(part.I + base); kind += [k] * len(part.I); base += len(part.P)
    P = np.concatenate(Pall); I = np.concatenate(Iall); UV = np.concatenate(UVall); KW = np.concatenate(KWall); kind = np.array(kind)
    first, inv = B.weld(P)
    P, I, KW = P[first], inv[I], KW[first]
    import people3
    P2, I2, UV2, KW2, kind2 = people3.lod_exact(P, I, UV, KW, kind, target)
    return B.finalize(P2, I2, UV2, KW2, kind2)


def concat(a, b):
    n0 = len(a['P']); out = {}
    for k in ('P', 'N', 'UV', 'KW', 'R', 'A'): out[k] = np.concatenate([a[k], b[k]])
    out['KWF'] = np.concatenate([a.get('KWF', a['KW']), b.get('KWF', b['KW'])])
    out['I'] = np.concatenate([a['I'], b['I'] + n0]); out['FK'] = np.concatenate([a['FK'], b['FK']]); out['IH'] = np.zeros((0, 3), int)
    return out
