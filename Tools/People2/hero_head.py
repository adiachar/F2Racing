# hero_head.py — "Lena" for people3.bytes: Eng3's body with a hero head (Adi: "fix the face of the woman in the story").
#
# The pack's LOD 0 is the whole body cut to ~4000 triangles, which leaves the head ~1200: the nose lumpy, the lips
# bent, the headset band shredded into saw teeth. The story's team principal (StoryFilm.Lena) now has a body of her
# own, "Lena" (a copy of Eng3, appended to the pack; People.LenaBody; not in the race crews' lists, so no race gets
# heavier): ONE variant (hair and headset), LODs = [hero, Eng3's LOD 1, Eng3's LOD 2]. The hero keeps the head and its
# headset at the source's full detail, and the body below the neck cut like LOD 0 (decimation that keeps the border, so
# head and body share the neck ring and every vertex stays where it was), hair cards up to 1200 triangles.
# Everything else in the pack, the atlas included, stays byte for byte as it is: the new body is appended.
#   python3 -I hero_head.py <repo root> [Eng3 [Lena [out pack (default: the pack itself)]]]
# The atlas rect of the person is the one build.py gave it (slot order of people3.ROCKETBOX).
import os, sys, struct
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import build as B
import people3 as P3
from qskel import QSkel

FOLDERS = {name: (folder, slot) for slot, (folder, name, female, role) in enumerate(
    [r for r in P3.ROCKETBOX if r[3] in ('eng', 'marshal')])}
HEAD_DROP = 0.27      # the head part: faces above (top of the body - 0.27 m): head, hair, headset, neck collar
BODY_TARGET = 2600    # the rest of the body (LOD 0 has the whole body in 4000, of which ~1200 are the head)
CARDS = 1200          # hair-card triangles of the hero


def hero_lod(body, body_target=BODY_TARGET, vsrc=None):
    """vsrc: per face, the v of its source texture (the Rocketbox headset is the swatch row, v > 0.86): dropped, and the
    new headset (headset()) added"""
    P, I, UV, KW, kind = body
    hy = P[:, 1].max(); head = P[I].mean(1)[:, 1] > hy - HEAD_DROP
    if vsrc is not None:
        c = P[I].mean(1)
        old = head & (vsrc > 0.86)    # (cups, band, yokes, boom: the head's only swatch faces; the earrings are textured)
        print('  the Rocketbox headset:', int(old.sum()), 'faces dropped; swatch faces kept in the head:', int((head & (vsrc > 0.86) & ~old).sum()))
        keep = ~old; I, UV, kind, head, vsrc = I[keep], UV[keep], kind[keep], head[keep], vsrc[keep]
    Pr, Ir, UVr, KWr, kr = P3.lod_exact(*P3.compact(P, I[~head], UV[~head], KW, kind[~head]), body_target)
    Ph, Ih, UVh, KWh, kh = P3.compact(P, I[head], UV[head], KW, kind[head])
    Pm = np.concatenate([Pr, Ph]); Im = np.concatenate([Ir, Ih + len(Pr)]); UVm = np.concatenate([UVr, UVh])
    KWm = np.concatenate([KWr, KWh]); km = np.concatenate([kr, kh])
    first, inv = B.weld(Pm)            # (the neck ring is one set of vertices: smooth normals across the cut)
    Pm, Im, KWm = Pm[first], inv[Im], KWm[first]
    if vsrc is not None:               # (after the weld: the headset's hard edges keep their own vertices)
        Hp, Hi, Huv = headset(); Hk = np.zeros((len(Hp), 22)); Hk[:, 5] = 1.0
        Im = np.concatenate([Im, Hi + len(Pm)]); Pm = np.concatenate([Pm, Hp]); UVm = np.concatenate([UVm, Huv])
        KWm = np.concatenate([KWm, Hk]); km = np.concatenate([km, np.array(['body'] * len(Hi))])
        print('  headset:', len(Hi), 'tris')
    print('  hero: head', int(head.sum()), 'tris + body', len(Ir), '= ', len(Im))
    return Pm, Im, UVm, KWm, km


# ---------------------------------------------------------------- the headset (Adi: "the headphone looks very fake")
# The Rocketbox headset is a few hundred flat grey faces. Hers is built here: oval over-ear cups (a leatherette cushion,
# a charcoal shell with a team-colour ring, a rounded back), a padded band over the head with metal sliders, and a boom
# mic from the left cup to the corner of the mouth with a foam windscreen. All on the head joint; solid colours from
# swatches drawn into an unused corner of the atlas (SWATCH), the ring tinted in the team colour (tint alpha).
CUP_C = np.array([0.0, 1.600, -0.083])        # cup centre (x = +-); the source headset's cups sit there
SWATCH_X, SWATCH_Y, SW = 1600, 832, 16        # atlas px of the first swatch, block size (ASTC 4x4 / mips: solid blocks)
SWATCHES = {  # name -> (sRGB, tint alpha 0..255: 128 = full tint to the palette colour)
    'cushion': ((14, 14, 16), 0), 'shell': ((40, 41, 45), 0), 'ring': ((188, 188, 188), 128),
    'band': ((24, 24, 27), 0), 'metal': ((150, 152, 156), 0), 'boom': ((18, 18, 20), 0), 'foam': ((10, 10, 11), 0)}


def swatch_uv(name):
    k = list(SWATCHES).index(name); x = SWATCH_X + (k % 8) * SW * 2 + SW / 2; y = SWATCH_Y + (k // 8) * SW * 2 + SW / 2
    return np.array([x / 2048.0, y / 1024.0])      # (glTF orientation, v down, as the builder's UVc)


def paint_swatches(png):
    from PIL import Image
    im = np.array(Image.open(png).convert('RGBA'))
    for k, (name, (rgb, a)) in enumerate(SWATCHES.items()):
        x = SWATCH_X + (k % 8) * SW * 2; y = SWATCH_Y + (k // 8) * SW * 2
        im[y - SW // 2:y + SW + SW // 2, x - SW // 2:x + SW + SW // 2] = (*rgb, a)   # (a margin of the same colour for the mips)
    Image.fromarray(im, 'RGBA').save(png, optimize=True)


class Parts:
    def __init__(self): self.P = []; self.I = []; self.UV = []; self.ref = []; self.n = 0
    def add(self, P, I, sw, ref):
        """P (n,3), I (m,3) local, swatch name, ref (m,3): a point inside the solid behind each face (orientation)"""
        P = np.asarray(P, float); I = np.asarray(I, int)
        self.P.append(P); self.I.append(I + self.n); self.UV.append(np.repeat(swatch_uv(sw)[None, None, :], len(I), 0).repeat(3, 1))
        self.ref.append(np.asarray(ref, float)); self.n += len(P)
    def mesh(self):
        P = np.concatenate(self.P); I = np.concatenate(self.I); UV = np.concatenate(self.UV); R = np.concatenate(self.ref)
        fn = np.cross(P[I[:, 1]] - P[I[:, 0]], P[I[:, 2]] - P[I[:, 0]])
        flip = (fn * (P[I].mean(1) - R)).sum(1) < 0                      # (outward as build.vnormals reads it)
        I[flip] = I[flip][:, [0, 2, 1]]; UV[flip] = UV[flip][:, [0, 2, 1]]
        return P, I, UV


def grid(rings, closed=True):
    """rings (k, n, 3) -> quads between consecutive rings as triangles"""
    k, n = rings.shape[:2]; idx = np.arange(k * n).reshape(k, n); T = []
    for i in range(k - 1):
        for j in range(n if closed else n - 1):
            a, b, c, d = idx[i, j], idx[i, (j + 1) % n], idx[i + 1, (j + 1) % n], idx[i + 1, j]
            T += [(a, b, c), (a, c, d)]
    return rings.reshape(-1, 3), np.array(T)


def oval(n, ay, az, e=2.6):
    t = np.linspace(0, 2 * np.pi, n, endpoint=False); c, s = np.cos(t), np.sin(t)
    return np.c_[np.sign(c) * np.abs(c) ** (2 / e) * ay, np.sign(s) * np.abs(s) ** (2 / e) * az]


def cup(parts, side, n=24):
    ay, az = 0.052, 0.040; o = oval(n, ay, az)
    # (|x|, scale, swatch of the band from this ring to the next)
    prof = [(0.084, 0.80, 'cushion'), (0.086, 0.95, 'cushion'), (0.091, 1.00, 'cushion'), (0.098, 0.99, 'cushion'),
            (0.101, 1.02, 'ring'), (0.1035, 1.02, 'shell'), (0.113, 1.00, 'shell'), (0.120, 0.93, 'shell'), (0.1235, 0.78, 'shell')]
    ring = lambda x, sc: np.c_[np.full(n, side * x), CUP_C[1] + o[:, 0] * sc, CUP_C[2] + o[:, 1] * sc]
    cen = np.array([side * 0.104, CUP_C[1], CUP_C[2]])
    for i in range(len(prof) - 1):
        (x0, s0, sw), (x1, s1, _) = prof[i], prof[i + 1]
        P, I = grid(np.stack([ring(x0, s0), ring(x1, s1)]))
        parts.add(P, I, sw, np.repeat(cen[None], len(I), 0))
    for x, sc, sw in (prof[0], prof[-1]):                                # the two flat ends
        r = ring(x, sc); P = np.vstack([r, [side * x, CUP_C[1], CUP_C[2]]])
        I = np.array([(j, (j + 1) % n, n) for j in range(n)])
        parts.add(P, I, sw, np.repeat(cen[None], len(I), 0))


def tube(parts, spine, rad, sw, n=8, ax=None, caps=True):
    """a tube along spine (k,3); rad: scalar or (k,) or (k,2) (half sizes across: side axis, other); ax: side axis per point"""
    k = len(spine); t = np.gradient(spine, axis=0); t /= np.linalg.norm(t, axis=1, keepdims=True)
    rad = np.asarray(rad, float)
    if rad.ndim == 0: rad = np.full((k, 2), float(rad))
    rings = []
    for i in range(k):
        a = ax[i] if ax is not None else (np.array([0, 0, 1.0]) if abs(t[i][2]) < 0.9 else np.array([1.0, 0, 0]))
        u = a - t[i] * (a @ t[i]); u /= np.linalg.norm(u); v = np.cross(t[i], u)
        ov = oval(n, rad[i][0], rad[i][1], 2.4)
        rings.append(spine[i] + ov[:, :1] * u + ov[:, 1:] * v)
    P, I = grid(np.stack(rings)); ref = np.repeat(spine, n, 0)
    fref = ref[I[:, 0]] * 0.5 + ref[I[:, 2]] * 0.5
    parts.add(P, I, sw, fref)
    if caps:
        for e in (0, k - 1):
            Pc = np.vstack([rings[e], spine[e]]); Ic = np.array([(j, (j + 1) % n, n) for j in range(n)])
            parts.add(Pc, Ic, sw, np.repeat((spine[e] - t[e] * 0.01 * (1 if e == 0 else -1))[None], n, 0))


def headset():
    parts = Parts()
    for side in (-1.0, 1.0): cup(parts, side)
    # the band: an arc over the head in the cups' plane, padded (wide, flat) in the middle, metal sliders at the ends
    th0 = np.arccos((1.640 - 1.600) / 0.155)
    for a0, a1, sw, w, t in ((-th0, -0.78 * th0, 'metal', 0.0085, 0.0028), (-0.78 * th0, 0.78 * th0, 'band', 0.016, 0.0055),
                             (0.78 * th0, th0, 'metal', 0.0085, 0.0028)):
        th = np.linspace(a0, a1, 6 if sw == 'metal' else 30)
        sp = np.c_[0.115 * np.sin(th), 1.600 + 0.155 * np.cos(th), np.full(len(th), CUP_C[2])]
        ax = np.repeat(np.array([[0, 0, 1.0]]), len(th), 0)
        tube(parts, sp, np.c_[np.full(len(th), w), np.full(len(th), t)], sw, n=10, ax=ax)
    # yokes: short metal forks from the slider into the cup's top
    for side in (-1.0, 1.0):
        sp = np.array([[side * 0.112, 1.648, CUP_C[2]], [side * 0.113, 1.630, CUP_C[2]]])
        tube(parts, sp, 0.0045, 'metal', n=8)
    # the boom: from a hub on the left cup round the cheek to the corner of the mouth (2 cm off the lips), foam on the end
    hub = np.array([-0.1255, 1.586, -0.058])
    tube(parts, np.array([hub + [0.004, 0, 0], hub - [0.006, 0, 0]]), 0.011, 'shell', n=12, ax=np.array([[0, 1.0, 0]] * 2))
    ctrl = np.array([hub - [0.003, 0, 0], [-0.122, 1.566, 0.000], [-0.092, 1.546, 0.058], [-0.050, 1.542, 0.086], [-0.034, 1.545, 0.090]])
    s = np.linspace(0, 1, 20); k = len(ctrl) - 1
    # (a smooth curve through the points: Catmull-Rom)
    pts = []
    for x in s:
        f = min(x * k, k - 1e-6); i = int(f); u = f - i
        p0, p1, p2, p3 = ctrl[max(i - 1, 0)], ctrl[i], ctrl[i + 1], ctrl[min(i + 2, k)]
        pts.append(0.5 * ((2 * p1) + (-p0 + p2) * u + (2 * p0 - 5 * p1 + 4 * p2 - p3) * u * u + (-p0 + 3 * p1 - 3 * p2 + p3) * u ** 3))
    tube(parts, np.array(pts), 0.0028, 'boom', n=6)
    c = np.array([-0.026, 1.546, 0.090]); n, m = 12, 7                      # the foam windscreen
    ph = np.linspace(0, np.pi, m + 2)[1:-1]; tt = np.linspace(0, 2 * np.pi, n, endpoint=False)
    rings = np.stack([c + np.c_[0.013 * np.cos(p) * np.ones(n), 0.0105 * np.sin(p) * np.cos(tt), 0.0105 * np.sin(p) * np.sin(tt)] for p in ph])
    P, I = grid(rings); top = len(P); P = np.vstack([P, c + [0.013, 0, 0], c - [0.013, 0, 0]])
    I = np.vstack([I, [(j, (j + 1) % n, top) for j in range(n)], [((m - 1) * n + j, (m - 1) * n + (j + 1) % n, top + 1) for j in range(n)]])
    parts.add(P, I, 'foam', np.repeat(c[None], len(I), 0))
    return parts.mesh()


def mesh_blob(m):
    """one mesh as write_pack writes it (PPL2 version 2)"""
    bi, bw = B.quant_weights(m['KW']); IH = m.get('IH', np.zeros((0, 3), int))
    assert len(m['P']) < 65535
    o = struct.pack('<iii', len(m['P']), len(m['I']), len(IH))
    o += m['P'].astype('<f4').tobytes() + np.clip(np.round(m['N'] * 127), -127, 127).astype(np.int8).tobytes()
    uv = m['UV'].copy(); uv[:, 1] = 1 - uv[:, 1]
    o += np.clip(np.round(uv * 65535), 0, 65535).astype('<u2').tobytes()
    o += m['R'].astype(np.uint8).tobytes() + m.get('A', m['R']).astype(np.uint8).tobytes()
    o += bi.tobytes() + bw.tobytes() + m['I'].astype('<u2').tobytes() + IH.astype('<u2').tobytes()
    return o


def split_pack(d):
    """-> (the bodies: name, start, header end (before the <ii), end, [variant][lod] -> (start, end) of the mesh blobs; the end of the last body; the offset of the body count)"""
    o = 4; ver, nj = struct.unpack_from('<ii', d, o); o += 8; assert ver == 2 and nj == 22, ver
    n, = struct.unpack_from('<I', d, o); o += 4 + n; n, = struct.unpack_from('<I', d, o); o += 4 + n
    nb_off = o; nb, = struct.unpack_from('<i', d, o); o += 4
    bodies = []
    for b in range(nb):
        start = o; ln = d[o]; name = d[o + 1:o + 1 + ln].decode(); o += 1 + ln
        o += struct.calcsize('<Bff') + 22 * 28 + 22 * 64; hdr_end = o
        nv_, nl = struct.unpack_from('<ii', d, o); o += 8; rows = []
        for vi in range(nv_):
            row = []
            for l in range(nl):
                s = o; nv, nt, nth = struct.unpack_from('<iii', d, o); o += 12
                o += nv * 12 + nv * 3 + nv * 4 + nv + nv + nv * 4 + nv * 4 + nt * 6 + nth * 6
                row.append((s, o))
            rows.append(row)
        bodies.append(dict(name=name, start=start, hdr_end=hdr_end, end=o, rows=rows, nv=nv_, nl=nl))
    return bodies, o, nb_off


def build_hero(repo, name):
    folder, slot = FOLDERS[name]
    Q = QSkel(f'{repo}/Assets/Resources/People/people.bytes')
    A = B.Atlas(2048, 1024)
    rect = ((slot % 4) * 512, (slot // 4) * 512, 512, 512)
    src, body, crd = P3.load(repo, folder, A, rect, Q)
    x, y, w, h, u0, v0, u1, v1 = A.tiles[(folder, 'tex')]
    vsrc = v0 + (body[2][:, :, 1].mean(1) * A.h - y) / h * (v1 - v0)
    return B.finalize(*hero_lod(body, vsrc=vsrc)), crd


def main():
    repo = os.path.abspath(sys.argv[1]); name = sys.argv[2] if len(sys.argv) > 2 else 'Eng3'; new = sys.argv[3] if len(sys.argv) > 3 else 'Lena'
    pack = f'{repo}/Assets/Resources/People2/people3.bytes'; out = sys.argv[4] if len(sys.argv) > 4 else pack
    d = open(pack, 'rb').read(); bodies, end, nb_off = split_pack(d)
    assert not any(b['name'] == new for b in bodies), new + ' is already in the pack'
    tgt = [b for b in bodies if b['name'] == name][0]
    assert tgt['nl'] == 3 and tgt['nv'] == 2, (tgt['nl'], tgt['nv'])
    hero, crd = build_hero(repo, name)
    hero = P3.with_cards(hero, P3.card_lod(crd, CARDS))
    own = tgt['rows'][1]                                    # the variant with hair and headset
    nbody = bytearray(struct.pack('<B', len(new)) + new.encode()) + d[tgt['start'] + 1 + len(name):tgt['hdr_end']]
    nbody += struct.pack('<ii', 1, 3) + mesh_blob(hero) + d[own[1][0]:own[1][1]] + d[own[2][0]:own[2][1]]
    res = bytearray(d[:end]) + nbody + d[end:]
    struct.pack_into('<i', res, nb_off, len(bodies) + 1)
    open(out, 'wb').write(bytes(res))
    atl = out[:-len('.bytes')] + '_atlas.png'
    if not os.path.exists(atl): import shutil; shutil.copy(pack[:-len('.bytes')] + '_atlas.png', atl)
    paint_swatches(atl); print('headset swatches ->', atl)
    print(new, 'appended to the pack:', len(d), '->', len(res), 'bytes ->', out)


if __name__ == '__main__':
    main()
