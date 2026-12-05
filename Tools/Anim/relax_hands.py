# relax_hands.py — open the Driver's glove fingers into a relaxed hand, in the pack itself (Adi: "it feels like he is holding
# something in his fingers"). The game's rig has no finger bones, so the glove mesh (Tools/People2/anny/glove_tuck.py, curl 12-29
# deg at each of three finger joints) is one rigid piece: the fingers were modelled curled round a wheel and stayed that way when
# he walks. This bends them straighter IN THE MESH: every finger vertex is turned about the knuckle line (the hand's side axis)
# by an angle that grows with its distance from the knuckles (a rigid turn per shell, so the fingers keep their thickness), the
# normals turned with them. Position-only, so it applies to every LOD and variant alike. In place (same sizes).
#   python3 Tools/Anim/relax_hands.py [psi_deg=50]       (patches Assets/Resources/People2/people2.bytes; a second run does nothing)
# If people2.bytes is rebuilt from the sources (Tools/People2), run this again afterwards.
import os, sys, struct
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
PACK = os.path.join(HERE, '..', '..', 'Assets', 'Resources', 'People2', 'people2.bytes')
# the right hand's frame in the mesh's bind space (u along the fingers, n to the palm side), from the glove's own geometry; the left is the mirror
FRAME_R = (np.array([0.257, -0.483, 0.837]), np.array([-0.672, -0.712, -0.205]))
HANDS = {13: (1.0, 'R'), 9: (-1.0, 'L')}
A = (0.092, 0.012)      # the knuckle line (u, n) from the wrist joint, m
R0, R1 = 0.012, 0.085   # the turn grows from 0 at R0 to the full angle at R1 (distance from the knuckles)
U0, DU = 0.080, 0.012   # nothing turns before the knuckles (the palm and the back of the hand stay)
CURLED = 0.05           # the tips are ~0.055 m to the palm side when curled (0.02 once relaxed): a pack above this still needs it


def sm(x): t = np.clip(x, 0, 1); return t * t * (3 - 2 * t)


def frame(sg):
    u, n = FRAME_R; u = u.copy(); n = n.copy()
    if sg < 0: u[0] *= -1; n[0] *= -1
    u /= np.linalg.norm(u); n -= (n @ u) * u; n /= np.linalg.norm(n); return u, n, np.cross(u, n)


def relax(P, Nn, W, w, u, n, l, mask, psimax):
    """turned P (nv, 3) and normals Nn (nv, 3 float), only where mask"""
    P2 = P.copy(); N2 = Nn.copy(); rel = P[mask] - w
    U = rel @ u; Nv = rel @ n; L = rel @ l
    dU = U - A[0]; dN = Nv - A[1]; r = np.hypot(dU, dN); th = np.arctan2(dN, dU)
    psi = psimax * sm((r - R0) / (R1 - R0)) * sm((U - U0) / DU)
    th2 = th - psi
    P2[mask] = w + np.outer(A[0] + r * np.cos(th2), u) + np.outer(A[1] + r * np.sin(th2), n) + np.outer(L, l)
    nn = Nn[mask]; nu = nn @ u; nnn = nn @ n; nl = nn @ l; c, s = np.cos(-psi), np.sin(-psi)
    N2[mask] = np.outer(nu * c - nnn * s, u) + np.outer(nu * s + nnn * c, n) + np.outer(nl, l)
    return P2, N2


def main(psi_deg=50.0):
    d = bytearray(open(PACK, 'rb').read()); o = [4]
    def rd(fmt):
        v = struct.unpack_from('<' + fmt, d, o[0]); o[0] += struct.calcsize('<' + fmt); return v
    ver, nj = rd('ii'); n1, = rd('I'); o[0] += n1; n2, = rd('I'); o[0] += n2
    nb, = rd('i'); done = 0; skipped = 0
    for b in range(nb):
        ln, = rd('B'); name = bytes(d[o[0]:o[0] + ln]).decode(); o[0] += ln; rd('B'); rd('ff'); o[0] += 22 * 28
        bind = np.array([np.array(rd('16f')).reshape(4, 4) for _ in range(22)])
        nv_, nl = rd('ii')
        for vi in range(nv_):
            for l_ in range(nl):
                nv, nt = rd('ii'); nh = rd('i')[0] if ver >= 2 else 0
                po = o[0]; no = po + nv * 12; uo = no + nv * 3; ro = uo + nv * 4; bo = ro + nv + (nv if ver >= 2 else 0); wo = bo + nv * 4
                if name == 'Driver':
                    P = np.frombuffer(d, '<f4', nv * 3, po).reshape(nv, 3).astype(float); Nn = np.frombuffer(d, 'i1', nv * 3, no).reshape(nv, 3) / 127.0
                    BI = np.frombuffer(d, 'u1', nv * 4, bo).reshape(nv, 4).astype(int); BW = np.frombuffer(d, 'u1', nv * 4, wo).reshape(nv, 4)
                    dom = BI[np.arange(nv), np.argmax(BW, 1)]; P2 = P; N2 = Nn; touch = np.zeros(nv, bool)
                    for hj, (sg, side) in HANDS.items():
                        w = np.linalg.inv(bind[hj])[:3, 3]; u, n, l = frame(sg)
                        mask = dom == hj
                        if not mask.any(): continue
                        tip = ((P[mask] - w) @ n)[((P[mask] - w) @ u) > 0.13]
                        if len(tip) == 0 or tip.max() < CURLED: skipped += 1; continue          # (relaxed already)
                        P2, N2 = relax(P2, N2, None, w, u, n, l, mask, np.radians(psi_deg)); touch |= mask; done += 1
                    if touch.any():
                        Pb = np.frombuffer(d, '<f4', nv * 3, po).reshape(nv, 3).copy(); Pb[touch] = P2[touch]; d[po:po + nv * 12] = Pb.astype('<f4').tobytes()
                        nrm = N2[touch]; nrm = nrm / (np.linalg.norm(nrm, axis=1, keepdims=True) + 1e-12)
                        Nb = np.frombuffer(d, 'i1', nv * 3, no).reshape(nv, 3).copy(); Nb[touch] = np.clip(np.round(nrm * 127), -127, 127).astype(np.int8)
                        d[no:no + nv * 3] = Nb.tobytes()
                o[0] += nv * 12 + nv * 3 + nv * 4 + nv + (nv if ver >= 2 else 0) + nv * 8 + nt * 6 + nh * 6
    if done: open(PACK, 'wb').write(d)
    print('relaxed %d hand meshes by %.0f deg (%d already relaxed)%s' % (done, psi_deg, skipped, '' if done else ': pack unchanged'))


if __name__ == '__main__':
    main(float(sys.argv[1]) if len(sys.argv) > 1 else 50.0)
