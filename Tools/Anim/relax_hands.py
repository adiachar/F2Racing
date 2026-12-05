# relax_hands.py — close the Driver's glove hand in the pack itself (Adi: "keep the old finger but just make it closer to each
# other"). The game's rig has no finger bones, so the glove mesh (Tools/People2/anny/glove_tuck.py) is one rigid piece with the
# thumb standing well out from the fingers (like holding a glass) and the four fingers in a loose row. Here, in the mesh:
#   * the thumb is drawn in towards the index finger (turned about its base in the palm's plane, growing along its length),
#   * the four fingers are drawn in towards the middle of the row (each finger moved as a whole, so it keeps its thickness),
#   * (optional psi_deg: bend the fingers straighter about the knuckles; Adi kept the original curl, so 0)
# Normals turned with the thumb. Position-only, so it applies to every LOD and variant alike. In place (same sizes).
#   python3 Tools/Anim/relax_hands.py [thumb_deg=26 [close=0.86 [psi_deg=0]]]    (patches Assets/Resources/People2/people2.bytes;
#   a second run does nothing). If people2.bytes is rebuilt from the sources (Tools/People2), run this again afterwards.
import os, sys, struct
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
PACK = os.path.join(HERE, '..', '..', 'Assets', 'Resources', 'People2', 'people2.bytes')
# the right hand's frame in the mesh's bind space (u along the fingers, n to the palm side), from the glove's own geometry; the left is the mirror
FRAME_R = (np.array([0.257, -0.483, 0.837]), np.array([-0.672, -0.712, -0.205]))
HANDS = {13: (1.0, 'R'), 9: (-1.0, 'L')}
# fingers (coordinates from the wrist joint: u along the hand, n to the palm side, l across; index side at -l, little finger at +l)
FING_C = np.array([-0.0158, 0.0031, 0.0228, 0.0386])    # the four fingers' centre lines (l, m) at the tips
FING_U0, FING_U1 = 0.098, 0.128                          # the fingers lean in from the knuckles (u0) and are in by u1
# thumb
TH_L, TH_U = -0.040, 0.045                               # the thumb is what sticks out past l = TH_L (beyond u = TH_U)
TH_B = (0.045, -0.032)                                   # its base (u, l)
TH_R0, TH_R1 = 0.012, 0.060                              # the turn grows along the thumb from r0 to r1 (distance from its base)
OUT = -0.062                                             # the thumb tip stands out beyond l = -0.062 until it has been drawn in
# knuckle line for the optional finger bend
A = (0.092, 0.012); R0, R1 = 0.012, 0.085; U0, DU = 0.080, 0.012


def sm(x): t = np.clip(x, 0, 1); return t * t * (3 - 2 * t)


def frame(sg):
    u, n = FRAME_R; u = u.copy(); n = n.copy()
    if sg < 0: u[0] *= -1; n[0] *= -1
    u /= np.linalg.norm(u); n -= (n @ u) * u; n /= np.linalg.norm(n)
    l = np.cross(u, n)
    return u, n, (l if sg > 0 else -l)        # (mirrored: the same coordinates as the right hand's)


def pose(P, Nn, w, u, n, l, mask, thumb_deg, close, psi_deg):
    """the hand's vertices (mask) moved: P (nv, 3), normals Nn (nv, 3 float)"""
    P2 = P.copy(); N2 = Nn.copy(); idx = np.where(mask)[0]; rel = P[idx] - w
    U = rel @ u; Nv = rel @ n; L = rel @ l; nrm = Nn[idx]; nu = nrm @ u; nn_ = nrm @ n; nl = nrm @ l
    if psi_deg:                                                   # fingers bent straighter about the knuckles (in the u-n plane)
        dU = U - A[0]; dN = Nv - A[1]; r = np.hypot(dU, dN); th = np.arctan2(dN, dU)
        psi = np.radians(psi_deg) * sm((r - R0) / (R1 - R0)) * sm((U - U0) / DU)
        U = A[0] + r * np.cos(th - psi); Nv = A[1] + r * np.sin(th - psi)
        c, s = np.cos(-psi), np.sin(-psi); nu, nn_ = nu * c - nn_ * s, nu * s + nn_ * c
    # fingers: each moved as a whole towards the middle of the row (nearest centre line), fading in from the knuckles
    fing = (L > TH_L) & (U > FING_U0 - 0.01)
    if close < 1.0 and fing.any():
        k = np.argmin(np.abs(L[:, None] - FING_C[None, :]), 1); Lc = (FING_C[0] + FING_C[-1]) / 2
        shift = (FING_C[k] - Lc) * (close - 1.0)                  # (positive for the index side, negative for the little-finger side)
        L = L + np.where(fing, shift * sm((U - FING_U0) / (FING_U1 - FING_U0)), 0.0)
    # thumb: turned about its base in the (u, l) plane towards the fingers
    if thumb_deg:
        th_ = L < TH_L + 0.004
        dU = U - TH_B[0]; dL = L - TH_B[1]; r = np.hypot(dU, dL); a = np.arctan2(-dL, dU)    # angle from the finger direction, outward = +
        ph = np.radians(thumb_deg) * sm((r - TH_R0) / (TH_R1 - TH_R0)) * (th_ & (U > TH_U))
        a2 = a - ph; U = np.where(ph != 0, TH_B[0] + r * np.cos(a2), U); L = np.where(ph != 0, TH_B[1] - r * np.sin(a2), L)
        c, s = np.cos(ph), np.sin(ph)                             # normals turned with it (in the same plane: u, -l)
        nu, nl = nu * c + nl * s, -nu * s + nl * c
    P2[idx] = w + np.outer(U, u) + np.outer(Nv, n) + np.outer(L, l)
    N2[idx] = np.outer(nu, u) + np.outer(nn_, n) + np.outer(nl, l)
    return P2, N2


def main(thumb_deg=26.0, close=0.86, psi_deg=0.0):
    d = bytearray(open(PACK, 'rb').read()); o = [4]
    def rd(fmt):
        v = struct.unpack_from('<' + fmt, d, o[0]); o[0] += struct.calcsize('<' + fmt); return v
    ver, nj = rd('ii'); n1, = rd('I'); o[0] += n1; n2, = rd('I'); o[0] += n2
    nb, = rd('i'); done = 0; skipped = 0
    for b in range(nb):
        ln, = rd('B'); name = bytes(d[o[0]:o[0] + ln]).decode(); o[0] += ln; rd('B'); rd('ff'); o[0] += 22 * 28
        bind = np.array([np.array(rd('16f')).reshape(4, 4) for _ in range(22)])
        nv_, nl_ = rd('ii')
        for vi in range(nv_):
            for l_ in range(nl_):
                nv, nt = rd('ii'); nh = rd('i')[0] if ver >= 2 else 0
                po = o[0]; no = po + nv * 12; uo = no + nv * 3; ro = uo + nv * 4; bo = ro + nv + (nv if ver >= 2 else 0) + (nv if ver >= 3 else 0); wo = bo + nv * 4
                if name == 'Driver':
                    P = np.frombuffer(d, '<f4', nv * 3, po).reshape(nv, 3).astype(float); Nn = np.frombuffer(d, 'i1', nv * 3, no).reshape(nv, 3) / 127.0
                    BI = np.frombuffer(d, 'u1', nv * 4, bo).reshape(nv, 4).astype(int); BW = np.frombuffer(d, 'u1', nv * 4, wo).reshape(nv, 4)
                    dom = BI[np.arange(nv), np.argmax(BW, 1)]; P2 = P; N2 = Nn; touch = np.zeros(nv, bool)
                    for hj, (sg, side) in HANDS.items():
                        w = np.linalg.inv(bind[hj])[:3, 3]; u, n, l = frame(sg); mask = dom == hj
                        if not mask.any(): continue
                        rel = P[mask] - w; sel = (rel @ u) > TH_U
                        if not sel.any() or (rel @ l)[sel].min() > OUT: skipped += 1; continue   # (the thumb is in already)
                        P2, N2 = pose(P2, N2, w, u, n, l, mask, thumb_deg, close, psi_deg); touch |= mask; done += 1
                    if touch.any():
                        Pb = np.frombuffer(d, '<f4', nv * 3, po).reshape(nv, 3).copy(); Pb[touch] = P2[touch]; d[po:po + nv * 12] = Pb.astype('<f4').tobytes()
                        nrm = N2[touch]; nrm = nrm / (np.linalg.norm(nrm, axis=1, keepdims=True) + 1e-12)
                        Nb = np.frombuffer(d, 'i1', nv * 3, no).reshape(nv, 3).copy(); Nb[touch] = np.clip(np.round(nrm * 127), -127, 127).astype(np.int8)
                        d[no:no + nv * 3] = Nb.tobytes()
                o[0] += nv * 12 + nv * 3 + nv * 4 + nv + (nv if ver >= 2 else 0) + (nv if ver >= 3 else 0) + nv * 8 + nt * 6 + nh * 6
    if done: open(PACK, 'wb').write(d)
    print('closed %d hand meshes (thumb in %.0f deg, fingers x%.2f apart; %d already done)%s' % (done, thumb_deg, close, skipped, '' if done else ': pack unchanged'))


if __name__ == '__main__':
    main(*[float(x) for x in sys.argv[1:]])
