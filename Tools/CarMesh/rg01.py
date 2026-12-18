"""Bake the RG-01 body from the three original F2M2 meshes (main d04cac58).

Run python3 Tools/CarMesh/rg01.py SOURCE_DIRECTORY with NumPy installed.
Then run bake_cockpit_keep.py and Tools/Shadow/bake_car_shadow.py.
Only positions and normals are written. The shared profile keeps paint, carbon
and trim together even where the lower detail versions have different vertices.
"""
from hashlib import sha256
from pathlib import Path
import struct
import sys

import numpy as np

DEST = Path(__file__).resolve().parents[2] / 'Assets/Resources/Car'
SOURCE = {
    'car.bytes': 'cdbe8aa6f1f3c2fe787ab22977f9cf1023797042e4f1ea3823cfd290a7c1cae7',
    'car_lod.bytes': 'e8c1c7691d78d932edff33d2faeebb7e0c9db089b3bd5270626df7b89ecb9e7a',
    'car_far.bytes': '52fcd4ed99528e7d18818315f8cceb2562328e10859eabbd1d875466d79c8c4e',
}


def ramp(x, a, b):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t*t*(3 - 2*t)


def body(p):
    x, y, z = p.T
    r = abs(x)
    # Nose: lower the bridge, pinch the middle, then broaden the upper
    # shoulders towards the tip. Blend out above the wing mounting surface.
    nose = (ramp(z, 1.88, 2.15) * ramp(z, 2.81, 2.58) *
            ramp(r, .195, .131) * ramp(y, .301, .411))
    tip = ramp(z, 2.12, 2.58)
    dx = x * nose * (.22*tip - .085)
    dy = nose * (-.024 + .036*tip - .010*ramp(r, .035, .13))

    # Sidepods: sweep the mouth back at the outer corner, bring the
    # upper lip forward and cut a deeper waist below the shoulder.
    pod = (ramp(r, .28, .56) * ramp(y, .33, .49) * ramp(y, .68, .56) *
           ramp(z, -1.14, -.56) * ramp(z, .74, .58))
    lip = ramp(z, .05, .60)
    upper = ramp(y, .35, .58)
    dx += np.sign(x)*pod*(.015*upper*lip - .029*(1-upper) - .024*(1-lip))
    dy += pod*(.022*lip - .027*(1-lip))*upper
    dz = pod*lip*(.032*upper - .053*ramp(r, .42, .69))

    # Engine cover: tighter shoulders around a narrow spine. Drop the
    # middle of the ridge and lift its tail, leaving the roll hoop clear.
    cover = (ramp(z, .005, -.37) * ramp(z, -1.35, -1.02) *
             ramp(y, .48, .78) * ramp(r, .40, .19))
    dx -= x*cover*(.09 + .105*ramp(y, .60, .84))
    dy += cover*(.051*ramp(z, -.56, -1.14) - .033)*ramp(y, .60, .84)
    return p + np.column_stack((dx, dy, dz))


def bake(data):
    count, = struct.unpack_from('<I', data, 4)
    offset, triangles, moved = 8, 0, 0
    for _ in range(count):
        size, = struct.unpack_from('<I', data, offset)
        offset += 4
        name = data[offset:offset+size].decode()
        offset += size
        _, *pivot, nv, ni = struct.unpack_from('<i3fii', data, offset)
        offset += 24
        vertices = np.frombuffer(data, '<f4', nv*6, offset).reshape(2, nv, 3)
        offset += nv*28 + ni*4
        triangles += ni//3
        if name not in ('paint_red', 'carbon', 'white', 'metal'):
            continue
        p = vertices[0] + np.array(pivot)
        q = body(p)
        mask = np.any(p != q, axis=1)
        if not mask.any():
            continue
        # Transform split normals by the inverse transpose of the local
        # derivative. This retains the authored hard edges and smooth seams.
        v = p[mask]
        eps = 1e-5
        jac = np.stack([(body(v+d)-body(v-d))/(2*eps) for d in eps*np.eye(3)], axis=1)
        if np.min(np.linalg.det(jac)) <= 0:
            raise ValueError('Folded surface in ' + name)
        n = np.linalg.solve(jac, vertices[1, mask, :, None])[:, :, 0]
        vertices[0, mask] = q[mask] - pivot
        vertices[1, mask] = n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-12)
        # A smooth local transform can still fold a long, thin triangle.
        faces = np.frombuffer(data, '<u4', ni, offset - ni*4).reshape(-1, 3)
        faces = faces[mask[faces].any(axis=1)]

        def areas(points):
            a, b, c = points[faces].transpose(1, 0, 2)
            return np.cross(b-a, c-a)

        before = areas(p)
        after = areas(vertices[0].astype(float))
        if not np.isfinite(vertices).all() or np.any(
                (np.sum(before*after, axis=1) <= 0) & np.any(before != 0, axis=1)):
            raise ValueError('Invalid surface in ' + name)
        moved += len(v)
    if offset != len(data) or not moved:
        raise ValueError('Unexpected car mesh')
    return triangles, moved


if __name__ == '__main__':
    for filename, digest in SOURCE.items():
        buf = bytearray((Path(sys.argv[1]) / filename).read_bytes())
        if sha256(buf).hexdigest() != digest:
            sys.exit('Expected the unmodified source mesh for ' + filename)
        total, changed = bake(buf)
        print(f'{filename}  {total} triangles  {changed} vertices reshaped')
        (DEST / filename).write_bytes(buf)
