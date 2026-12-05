#!/usr/bin/env python3
"""Copy one part of a car mesh file into another, replacing the part of the same name (F2M2 files, CarModel.cs).

Used for the rear light: car_lod's simplified ring broke into dashes (seen from the chase cam on every level, and on
the near rivals), so car_lod takes the full car's light (378 instead of 112 triangles, same place and material).

Run:  python3 Tools/CarMesh/copy_part.py car.bytes car_lod.bytes light      (paths relative to Assets/Resources/Car)
"""
import os, struct, sys

RES = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'Assets', 'Resources', 'Car')


def parts(d):
    """the F2M2 file as (name, raw record bytes) in order"""
    assert d[:4] == b'F2M2', 'not an F2M2 car mesh file'
    o = 4; n = struct.unpack_from('<i', d, o)[0]; o += 4; out = []
    for _ in range(n):
        s = o
        ln = struct.unpack_from('<i', d, o)[0]; o += 4; name = d[o:o + ln].decode('utf8'); o += ln
        o += 4 + 12                                   # material id, pivot
        nv, ni = struct.unpack_from('<ii', d, o); o += 8
        o += nv * 12 + nv * 12 + nv * 4 + ni * 4      # positions, normals, RGBA8 colours, indices
        out.append((name, d[s:o]))
    assert o == len(d), 'trailing bytes'
    return out


def main():
    src, dst, name = sys.argv[1:4]
    sp = dict(parts(open(os.path.join(RES, src), 'rb').read()))
    dp = parts(open(os.path.join(RES, dst), 'rb').read())
    assert name in sp, '%s has no part %s' % (src, name)
    assert any(n == name for n, _ in dp), '%s has no part %s' % (dst, name)
    body = b''.join(sp[name] if n == name else rec for n, rec in dp)
    with open(os.path.join(RES, dst), 'wb') as f: f.write(b'F2M2' + struct.pack('<i', len(dp)) + body)
    print('%s: part %s copied from %s' % (dst, name, src))


if __name__ == '__main__':
    main()
