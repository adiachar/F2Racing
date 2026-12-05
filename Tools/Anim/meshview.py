# meshview.py — the People2 "Driver" mesh (people2.bytes, as People.cs reads it) skinned by a clip pose, for previews of
# a clip on the real character before a build (Tools/People2/raster.py draws it, textured with the pack's atlas).
import os, struct, sys
import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__)); ROOT = os.path.join(HERE, '..', '..')
sys.path.insert(0, os.path.join(HERE, '..', 'People2'))
import raster  # noqa: E402


class DriverMesh:
    def __init__(self, body='Driver', row=0, lod=1):
        d = open(os.path.join(ROOT, 'Assets', 'Resources', 'People2', 'people2.bytes'), 'rb').read(); o = [4]
        def rd(fmt):
            v = struct.unpack_from('<' + fmt, d, o[0]); o[0] += struct.calcsize('<' + fmt); return v
        ver, nj = rd('ii'); n1, = rd('I'); o[0] += n1; n2, = rd('I'); o[0] += n2
        nb, = rd('i')
        for b in range(nb):
            ln, = rd('B'); name = d[o[0]:o[0] + ln].decode(); o[0] += ln; rd('B'); rd('ff')
            o[0] += 22 * 28
            bind = np.array([np.array(rd('16f')).reshape(4, 4) for _ in range(22)])  # (Unity Matrix4x4 [row, col] order k/4, k%4)
            nv_, nl = rd('ii')
            for vi in range(nv_):
                for l in range(nl):
                    nv, nt = rd('ii'); nh = rd('i')[0] if ver >= 2 else 0
                    if name == body and vi == row and l == lod:
                        P = np.frombuffer(d, '<f4', nv * 3, o[0]).reshape(nv, 3).astype(float); o[0] += nv * 12
                        o[0] += nv * 3
                        UV = np.frombuffer(d, '<u2', nv * 2, o[0]).reshape(nv, 2) / 65535.0; o[0] += nv * 4
                        o[0] += nv + (nv if ver >= 2 else 0) + (nv if ver >= 3 else 0)
                        BI = np.frombuffer(d, 'u1', nv * 4, o[0]).reshape(nv, 4).astype(int); o[0] += nv * 4
                        BW = np.frombuffer(d, 'u1', nv * 4, o[0]).reshape(nv, 4) / 255.0; o[0] += nv * 4
                        I = np.frombuffer(d, '<u2', nt * 3, o[0]).reshape(nt, 3).astype(int); o[0] += nt * 6
                        o[0] += nh * 6
                        self.P, self.UV, self.BI, self.BW, self.I, self.bind = P, UV, BI, BW, I, bind
                    else:
                        o[0] += nv * 12 + nv * 3 + nv * 4 + nv + (nv if ver >= 2 else 0) + (nv if ver >= 3 else 0) + nv * 8 + nt * 6 + nh * 6
        self.img = Image.open(os.path.join(ROOT, 'Assets', 'Resources', 'People2', 'people2_atlas.png')).convert('RGB')
        self.uvf = np.stack([self.UV[:, 0], 1 - self.UV[:, 1]], 1)

    def skin(self, W):
        """world vertex positions for the joints' world matrices W (22,4,4)"""
        M = np.einsum('jab,jbc->jac', W, self.bind)
        Ph = np.c_[self.P, np.ones(len(self.P))]
        out = np.zeros((len(self.P), 3))
        for k in range(4):
            out += self.BW[:, k:k + 1] * np.einsum('vab,vb->va', M[self.BI[:, k]], Ph)[:, :3]
        return out / np.maximum(self.BW.sum(1, keepdims=True), 1e-6)

    def render(self, W, eye, at, size=(320, 420), fov=30, extra=None):
        cam = raster.look(eye, at)
        tl = [dict(P=self.skin(W), I=self.I, uv=self.uvf, img=self.img)]
        if extra: tl += extra
        return raster.render(tl, cam, size=size, fov=fov)
