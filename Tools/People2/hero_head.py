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


def hero_lod(body, body_target=BODY_TARGET):
    P, I, UV, KW, kind = body
    hy = P[:, 1].max(); head = P[I].mean(1)[:, 1] > hy - HEAD_DROP
    Pr, Ir, UVr, KWr, kr = P3.lod_exact(*P3.compact(P, I[~head], UV[~head], KW, kind[~head]), body_target)
    Ph, Ih, UVh, KWh, kh = P3.compact(P, I[head], UV[head], KW, kind[head])
    Pm = np.concatenate([Pr, Ph]); Im = np.concatenate([Ir, Ih + len(Pr)]); UVm = np.concatenate([UVr, UVh])
    KWm = np.concatenate([KWr, KWh]); km = np.concatenate([kr, kh])
    first, inv = B.weld(Pm)            # (the neck ring is one set of vertices: smooth normals across the cut)
    print('  hero: head', int(head.sum()), 'tris + body', len(Ir), '= ', len(Im))
    return Pm[first], inv[Im], UVm, KWm[first], km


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
    return B.finalize(*hero_lod(body)), crd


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
    print(new, 'appended to the pack:', len(d), '->', len(res), 'bytes ->', out)


if __name__ == '__main__':
    main()
