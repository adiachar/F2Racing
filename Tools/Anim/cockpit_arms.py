# cockpit_arms.py — the player's arms in the car from the menu driver (Adi: the cockpit's grey blocky gloves -> the real
# red gloves and suit sleeves). The People2 "Driver" (people2.bytes, Anny) arms, posed on DriverModel's arm bones at the
# rest wheel, the fingers closed round the steering wheel's grips, and its helmet -> Assets/Resources/People2/arms.bytes
# (DriverArms.cs).
#  * the gloves keep the pack's own vertices (its fingertip smoothing and closed hand: anny/gloves.py, relax_hands.py),
#    the fingers bent with the source glb's finger bones (driver_anny.glb: the pack glove block is that glb's Gloves
#    vertices in the same order and frame), each joint closing until its segment meets the grip (a rounded box a little
#    slimmer than the wheel's 30 x 24 mm rubber grip: the fingers' far side is hidden behind the wheel), knuckles out,
#    the thumb on the wheel's face;
#  * the hand frame: palm to the wheel's centre, the grip along the knuckle line tilted 18 deg (a power grip), so the
#    grip point in the hand differs from the code-built fist's (DriverGeo.GripInHand): it is written to the file and
#    DriverModel's IK puts the wrist there;
#  * sleeves: the pack's upper arm / forearm, mapped joint by joint onto DriverGeo's shoulder / elbow / wrist (stretched
#    along each bone to its length, the forearm's twist halfway between the upper arm's and the hand's, as DriverGeo);
#  * three meshes: [0] the cockpit view (glove LOD 0, sleeves LOD 1, ~4.2k triangles), [1] every other view (LOD 2 of
#    both, ~0.4k), [2] the open right glove for the win wave (DriverWave.cs; LOD 0 as it is, in its own frame, unskinned),
#    [3] / [4] the menu driver's helmet near / far (LOD 0 / 1, unskinned, in the helmet stand-in's frame); vertex attributes as People2 / People2Hero read them (atlas uv, region, accent, occlusion = how deep in
#    the cockpit, 4 bones as DriverGeo's ids, the bind pose in the file).
# The uvs index people2_atlas.png: after a rebuild of people2.bytes (Tools/People2, then relax_hands.py) run this again.
# The file carries the Driver body's LOD 0 vertex count; DriverArms.cs refuses a file that does not match the pack.
#   python3 Tools/Anim/cockpit_arms.py                  (writes arms.bytes)
#   python3 Tools/Anim/cockpit_arms.py preview out.png  (the cockpit view, off-line: car.bytes, wheel.bytes, the arms)
import os, sys, struct
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__)); ROOT = os.path.abspath(os.path.join(HERE, '..', '..'))
sys.path.insert(0, os.path.join(ROOT, 'Tools', 'People2')); sys.path.insert(0, os.path.join(ROOT, 'Tools'))
PACK = os.path.join(ROOT, 'Assets', 'Resources', 'People2', 'people2.bytes')
OUT = os.path.join(ROOT, 'Assets', 'Resources', 'People2', 'arms.bytes')
GLB = os.path.join(ROOT, 'Art', 'People3', 'driver_anny', 'driver_anny.glb')
RGlove = 5

# ---------------------------------------------------------------- DriverGeo (DriverModel.cs), driver frame metres
K = 3.40 / 3.135
SHOULDER_L = np.array([-0.18, 0.605, 0.245]); UPPER, FORE = 0.29, 0.265
POLE_L = np.array([-0.55, -0.83, -0.1])
HEAD_PIVOT = np.array([0.0, 0.745, 0.215])
WHEEL_PIVOT_BODY = np.array([0.0, 0.6039, 0.7995]); WHEEL_PITCH = -16.34
HAND_FWD_L = np.array([0.1, 0.0, 1.0])
GRIP_L = np.array([-0.1246, -0.0057, -0.0333])        # WheelGeo.GripL
EYE = np.array([0.0, 0.824, 0.325])
UP = np.array([0.0, 1.0, 0.0])


def nz(v): return v / (np.linalg.norm(v) + 1e-12)


def rotx(a):
    a = np.radians(a); c, s = np.cos(a), np.sin(a); return np.array([[1, 0, 0], [0, c, -s], [0, s, c]])


def rotz(a):
    a = np.radians(a); c, s = np.cos(a), np.sin(a); return np.array([[c, -s, 0], [s, c, 0], [0, 0, 1]])


def look(f, u):
    """Quaternion.LookRotation as a matrix (columns x, y, z)"""
    z = nz(f); x = nz(np.cross(u, z)); y = np.cross(z, x); return np.stack([x, y, z], 1)


def mir(v, side): return v if side == 0 else v * np.array([-1.0, 1, 1])


def wrist_for(g, gih):
    z = nz(HAND_FWD_L); x = nz(np.cross(UP, z))
    return g - (x * gih[0] + UP * gih[1] + z * gih[2])


def rest_wheel(): return WHEEL_PIVOT_BODY * K, rotx(WHEEL_PITCH)


def solve_arm(side, wp, wr, gih):
    """DriverGeo.Arm: {upper, fore, hand: (position, rotation)} in the driver frame"""
    hand = wr @ look(mir(HAND_FWD_L, side), UP)
    s = mir(SHOULDER_L, side); w = wp + wr @ mir(wrist_for(GRIP_L, gih), side)
    d = w - s; dist = np.linalg.norm(d); ax = d / dist if dist > 1e-4 else np.array([0, 0, 1.0])
    dist = np.clip(dist, 0.12, (UPPER + FORE) * 0.999); w = s + ax * dist
    x = (UPPER ** 2 - FORE ** 2 + dist ** 2) / (2 * dist); h = np.sqrt(max(0.0, UPPER ** 2 - x * x))
    pole = mir(POLE_L, side); bend = pole - ax * (pole @ ax); bend = nz(bend) if bend @ bend > 1e-8 else -UP
    e = s + ax * x + bend * h
    fu = UP + hand @ UP
    if fu @ fu < 0.01: fu = hand @ (np.array([-1.0, 0, 0]) if side == 0 else np.array([1.0, 0, 0]))
    return dict(upper=(s, look(e - s, UP)), fore=(e, look(w - e, nz(fu))), hand=(w, hand))


# ---------------------------------------------------------------- the pack (People.cs ReadMesh2 layout, v3)
def read_pack(path=PACK, body='Driver'):
    d = open(path, 'rb').read(); o = [4]
    def rd(f):
        v = struct.unpack_from('<' + f, d, o[0]); o[0] += struct.calcsize('<' + f); return v
    ver, nj = rd('ii'); n1, = rd('I'); o[0] += n1; n2, = rd('I'); o[0] += n2
    nb, = rd('i'); out = None
    for b in range(nb):
        ln, = rd('B'); name = d[o[0]:o[0] + ln].decode(); o[0] += ln; rd('B'); rd('ff')
        o[0] += 22 * 28
        bind = np.array([np.array(rd('16f')).reshape(4, 4) for _ in range(22)])
        nv_, nl_ = rd('ii'); lods = []
        for vi in range(nv_):
            for l_ in range(nl_):
                nv, nt = rd('ii'); nh = rd('i')[0] if ver >= 2 else 0
                m = {}; po = o[0]
                m['P'] = np.frombuffer(d, '<f4', nv * 3, po).reshape(nv, 3).astype(float); po += nv * 12
                m['N'] = np.frombuffer(d, 'i1', nv * 3, po).reshape(nv, 3) / 127.0; po += nv * 3
                m['UV'] = np.frombuffer(d, '<u2', nv * 2, po).reshape(nv, 2).copy(); po += nv * 4
                m['reg'] = np.frombuffer(d, 'u1', nv, po).copy(); po += nv
                m['acc'] = np.frombuffer(d, 'u1', nv, po).copy() if ver >= 2 else m['reg'].copy(); po += nv if ver >= 2 else 0
                m['ao'] = np.frombuffer(d, 'u1', nv, po).copy() if ver >= 3 else np.zeros(nv, np.uint8); po += nv if ver >= 3 else 0
                m['BI'] = np.frombuffer(d, 'u1', nv * 4, po).reshape(nv, 4).astype(int); po += nv * 4
                m['BW'] = np.frombuffer(d, 'u1', nv * 4, po).reshape(nv, 4).astype(float); po += nv * 4
                m['I'] = np.frombuffer(d, '<u2', nt * 3, po).reshape(nt, 3).astype(int); po += nt * 6 + nh * 6
                o[0] = po
                if name == body and vi == 0: lods.append(m)
        if name == body: out = dict(ver=ver, bind=bind, lods=lods)
    if out is None: raise SystemExit('no %s in %s' % (body, path))
    return out


# ---------------------------------------------------------------- the source glb's gloves and finger bones
_glb = None
def glb():
    global _glb
    if _glb is None:
        from p2io import Model
        _glb = Model(GLB)
    return _glb


def jp(name): M = glb(); return M.world_u(M.byname[name])[:3, 3]


def glb_gloves(lod): return [p for p in glb().prims if p['name'] == 'Gloves_LOD%d' % lod][0]


FING = ['Index', 'Middle', 'Ring', 'Pinky']


def rodrigues(axis, ang):
    a = nz(axis); c, s = np.cos(ang), np.sin(ang)
    Km = np.array([[0, -a[2], a[1]], [a[2], 0, -a[0]], [-a[1], a[0], 0]])
    return np.eye(3) + s * Km + (1 - c) * Km @ Km


def rot_about(p, R):
    M = np.eye(4); M[:3, :3] = R; M[:3, 3] = p - R @ p; return M


class Grip:
    """one glove (glb space = the pack's mesh space) round a grip: a rounded box along an axis through the palm"""
    HX, HZ, RC, CLEAR, FOLD = 0.011, 0.009, 0.006, 0.0015, 0.012   # half sizes across the palm / along the fingers, corner, clearance, crease

    def __init__(self, side, lod=0, uc=0.085, tilt=18.0):
        self.side = side; g = glb_gloves(lod); M = glb()
        self.sel = (g['P'][:, 0] < 0) if side == 'Left' else (g['P'][:, 0] > 0)
        self.P = g['P'][self.sel]; self.J = g['J'][self.sel]; self.Wt = g['W'][self.sel]
        self.jid = dict(M.byname)
        W = jp(side + 'Hand'); Kn = {f: jp(side + 'Hand' + f + '1') for f in FING}
        u = nz(Kn['Middle'] - W); t = Kn['Index'] - Kn['Pinky']; t = nz(t - (t @ u) * u); n = nz(np.cross(u, t))
        if (jp(side + 'HandMiddle3') - jp(side + 'HandMiddle2')) @ n < 0: n = -n
        self.W, self.u, self.n, self.t = W, u, n, t
        a = np.cos(np.radians(tilt)) * t + np.sin(np.radians(tilt)) * u; self.a = nz(a)    # the grip's axis
        en = nz(n - (n @ self.a) * self.a); eu = np.cross(en, self.a); eu = eu if eu @ u > 0 else -eu
        self.en, self.eu = en, eu
        dom = self.J[np.arange(len(self.J)), np.argmax(self.Wt, 1)]
        L = self.P[dom == self.jid[side + 'Hand']] - W
        near = (L @ n)[np.abs(L @ u - uc) < 0.015]
        palm = np.percentile(near if len(near) else L @ n, 97)                        # the palm's surface there
        self.C = W + uc * u + (palm + self.HX + 0.001) * n

    def sdf(self, X):
        d = X - self.C; x = d @ self.en; z = d @ self.eu
        qx = np.abs(x) - (self.HX - self.RC); qz = np.abs(z) - (self.HZ - self.RC)
        return np.sqrt(np.maximum(qx, 0) ** 2 + np.maximum(qz, 0) ** 2) + np.minimum(np.maximum(qx, qz), 0) - self.RC

    def skin(self, D, P=None, N=None):
        P = self.P if P is None else P; Ph = np.c_[P, np.ones(len(P))]
        out = np.zeros((len(P), 3)); nout = None if N is None else np.zeros((len(P), 3))
        for k in range(self.J.shape[1]):
            w = self.Wt[:, k:k + 1]; Ms = np.array([D.get(j, np.eye(4)) for j in self.J[:, k]])
            out += w * np.einsum('vab,vb->va', Ms, Ph)[:, :3]
            if N is not None: nout += w * np.einsum('vab,vb->va', Ms[:, :3, :3], N)
        out /= self.Wt.sum(1, keepdims=True)
        if N is not None: nout /= np.linalg.norm(nout, axis=1, keepdims=True) + 1e-12
        return out, nout

    def chain(self, finger, th):
        ax = self.a if np.cross(self.u, self.n) @ self.a > 0 else -self.a   # + bends towards the palm
        D = {}; Dp = np.eye(4)
        for i in range(3):
            nm = self.side + 'Hand' + finger + str(i + 1)
            Dp = Dp @ rot_about(jp(nm), rodrigues(ax, th[i])); D[self.jid[nm]] = Dp
        return D

    def close(self, finger, step=np.radians(1.0), maxa=np.radians([100, 105, 80])):
        """each joint closes until its segment (or a later one) meets the grip; then it and the joints before it stop"""
        dom = self.J[np.arange(len(self.J)), np.argmax(self.Wt, 1)]
        jn = [self.side + 'Hand' + finger + str(i + 1) for i in range(3)]
        lim = np.minimum(self.sdf(self.P) - 0.0005, self.CLEAR)
        masks = [(dom == self.jid[jn[k]]) & (np.linalg.norm(self.P - jp(jn[k]), axis=1) > self.FOLD) for k in range(3)]
        def hits(th):
            Pp, _ = self.skin(self.chain(finger, th)); h = -1
            for k in range(3):
                if masks[k].any() and (self.sdf(Pp[masks[k]]) < lim[masks[k]]).any(): h = k
            return h
        th = np.zeros(3); active = [True, True, True]
        for _ in range(400):
            if not any(active): break
            trial = th.copy()
            for i in range(3):
                if active[i]: trial[i] = min(trial[i] + step, maxa[i])
            if np.allclose(trial, th): break
            h = hits(trial)
            if h < 0: th = trial; continue
            for i in range(h + 1): active[i] = False
            t2 = th.copy()
            for i in range(h + 1, 3):
                if active[i]: t2[i] = trial[i]
            if hits(t2) < 0: th = t2
        return th

    def pose(self):
        D = {}; self.angles = {}
        for f in FING:
            th = self.close(f); self.angles[f] = np.degrees(th).round(1); D.update(self.chain(f, th))
        return D

    def mount(self):
        """glove space -> the hand bone's frame (x: palm for the left hand, -x for the right; y: the grip; z: forward)"""
        sx = 1.0 if self.side == 'Left' else -1.0
        R = np.diag([sx, 1.0, 1.0]) @ np.stack([self.en, self.a, self.eu], 1).T
        M = np.eye(4); M[:3, :3] = R; M[:3, 3] = -R @ self.W
        return M

    def grip_in_hand(self):
        """the grip point in the LEFT hand's frame (DriverGeo.GripInHand convention; the right is the mirror)"""
        M = self.mount(); c = M[:3, :3] @ self.C + M[:3, 3]
        return c * np.array([1.0 if self.side == 'Left' else -1.0, 1, 1])


# ---------------------------------------------------------------- the arms on DriverGeo's bones
JU, JL, JH, JC = {'Left': 7, 'Right': 11}, {'Left': 8, 'Right': 12}, {'Left': 9, 'Right': 13}, {'Left': 6, 'Right': 10}
BONE = {'Left': (2, 3, 4), 'Right': (5, 6, 7)}   # DriverGeo.UpperL, ForeL, HandL / UpperR, ForeR, HandR


def frame(d, n): d = nz(d); n = nz(n - (n @ d) * d); return np.stack([d, n, np.cross(d, n)], 1)


def swing(a, b):
    a, b = nz(a), nz(b); v = np.cross(a, b); c = a @ b
    Km = np.array([[0, -v[2], v[1]], [v[2], 0, -v[0]], [-v[1], v[0], 0]])
    return np.eye(3) + Km + Km @ Km / (1 + c)


def slerp_rot(R0, R1, t):
    from scipy.spatial.transform import Rotation, Slerp
    return Slerp([0, 1], Rotation.from_matrix([R0, R1]))(t).as_matrix()


def stretch(d, s): d = nz(d); return np.eye(3) + (s - 1) * np.outer(d, d)


def cockpit_occ(P):
    """0 open .. 1 shut: how deep in the cockpit (the code-built driver's Ao(), as occlusion: People2Hero darkens the sky
    light by it and the key light by 30 % of it)"""
    a = 0.42 + 0.58 * np.clip((P[:, 1] - 0.36) / 0.3, 0, 1)
    return np.clip(1.0 - a, 0, 1)


def build_part(pk, lod, part, grips, steer=0.0):
    """the arm vertices of one pack LOD (part 'glove' or 'sleeve'), posed in the driver frame; grips: side -> Grip"""
    m = pk['lods'][lod]; inv = np.linalg.inv(pk['bind']); J = {j: inv[j][:3, 3] for j in range(22)}
    nv = len(m['P']); dom = m['BI'][np.arange(nv), np.argmax(m['BW'], 1)]
    gl = np.where(m['reg'] == RGlove)[0]
    gsrc = glb_gloves(lod)
    if len(gl) != len(gsrc['P']) or gl.max() - gl.min() + 1 != len(gl):
        raise SystemExit('LOD %d: the pack glove block (%d) is not the glb glove (%d)' % (lod, len(gl), len(gsrc['P'])))
    P = np.zeros((nv, 3)); N = np.zeros((nv, 3)); bone = np.zeros((nv, 4), int); bw = np.zeros((nv, 4)); keep = np.zeros(nv, bool)
    for side, G in grips.items():
        s = 0 if side == 'Left' else 1
        # the fingers bent (the glb weights on this LOD's glove vertices of this side)
        Gl = Grip(side, lod=lod) if lod != 0 else G      # (this LOD's glove: its own finger weights)
        gi = gl[Gl.sel]
        P0 = m['P'].copy(); N0 = m['N'].copy()
        P0[gi], N0[gi] = Gl.skin(G.D, m['P'][gi], m['N'][gi])
        # the bones
        wp, wr = rest_wheel(); wr = wr @ rotz(-steer)
        bones = solve_arm(s, wp, wr, G.gih)
        (sp, _), (ep, _), (wq, hR) = bones['upper'], bones['fore'], bones['hand']
        U, L, Hh = J[JU[side]], J[JL[side]], J[JH[side]]
        RU = frame(ep - sp, np.cross(ep - sp, wq - ep)) @ frame(L - U, np.cross(L - U, Hh - L)).T
        Mh = G.mount(); RH = hR @ Mh[:3, :3]
        RL = slerp_rot(swing(RU @ (Hh - L), wq - ep) @ RU, swing(RH @ (Hh - L), wq - ep) @ RH, 0.5)
        SU = stretch(L - U, np.linalg.norm(ep - sp) / np.linalg.norm(L - U))
        SL = stretch(Hh - L, np.linalg.norm(wq - ep) / np.linalg.norm(Hh - L))
        def aff(R, S, src, dst):
            A = np.eye(4); A[:3, :3] = R @ S; A[:3, 3] = dst - R @ S @ src; return A
        T = {JU[side]: aff(RU, SU, U, sp), JL[side]: aff(RL, SL, L, ep)}
        Ah = np.eye(4); Ah[:3, :3] = RH; Ah[:3, 3] = wq + hR @ Mh[:3, 3]; T[JH[side]] = Ah
        arm = [JU[side], JL[side], JH[side]]
        sel = np.isin(dom, arm + [JC[side]]) & ((m['P'][:, 0] < 0) if side == 'Left' else (m['P'][:, 0] > 0))
        sel &= (m['reg'] == RGlove) if part == 'glove' else (m['reg'] != RGlove)
        for v in np.where(sel)[0]:
            ap = np.zeros(3); an = np.zeros(3); ws = 0.0; bl = {}
            for k in range(4):
                w = m['BW'][v, k]
                if w <= 0: continue
                j = m['BI'][v, k]; j = j if j in arm else JU[side]       # (shoulder / clavicle weights: the upper arm)
                A = T[j]; ap += w * (A[:3, :3] @ P0[v] + A[:3, 3]); an += w * (A[:3, :3] @ N0[v]); ws += w
                bl[j] = bl.get(j, 0.0) + w
            P[v] = ap / ws; N[v] = nz(an)
            for k, (j, w) in enumerate(sorted(bl.items(), key=lambda kv: -kv[1])[:4]):
                bone[v, k] = BONE[side][arm.index(j)]; bw[v, k] = w / ws
        keep |= sel
    ids = np.where(keep)[0]; remap = -np.ones(nv, int); remap[ids] = np.arange(len(ids))
    tri = remap[m['I'][keep[m['I']].all(1)]]
    return dict(P=P[ids], N=N[ids], UV=m['UV'][ids], reg=m['reg'][ids], acc=m['acc'][ids], bone=bone[ids], bw=bw[ids], I=tri)


def merge(*parts):
    out = {k: np.concatenate([p[k] for p in parts]) for k in ('P', 'N', 'UV', 'reg', 'acc', 'bone', 'bw')}
    o = 0; tris = []
    for p in parts: tris.append(p['I'] + o); o += len(p['P'])
    out['I'] = np.concatenate(tris); out['occ'] = cockpit_occ(out['P'])
    return out


def build(steer=0.0):
    pk = read_pack()
    grips = {}
    for side in ('Left', 'Right'):
        G = Grip(side, lod=0); G.D = G.pose(); G.gih = G.grip_in_hand(); grips[side] = G
        print(side, 'fingers (MCP, PIP, DIP deg):', {f: a.tolist() for f, a in G.angles.items()}, 'grip in hand', G.gih.round(4))
    gih = (grips['Left'].gih + grips['Right'].gih) * 0.5
    for G in grips.values(): G.gih = gih
    near = merge(build_part(pk, 0, 'glove', grips, steer), build_part(pk, 1, 'sleeve', grips, steer))
    far = merge(build_part(pk, 2, 'glove', grips, steer), build_part(pk, 2, 'sleeve', grips, steer))
    print('cockpit mesh: %d vertices, %d triangles; far mesh: %d vertices, %d triangles' % (len(near['P']), len(near['I']), len(far['P']), len(far['I'])))
    # the bind pose (rest wheel, the arms' grip point): DriverGeo's 8 bones
    wp, wr = rest_wheel(); bind = [(np.zeros(3), np.eye(3)), (HEAD_PIVOT, np.eye(3))]
    for s in (0, 1):
        b = solve_arm(s, wp, wr, gih); bind += [b['upper'], b['fore'], b['hand']]
    wave = wave_glove(pk)
    print('wave glove: %d vertices, %d triangles' % (len(wave['P']), len(wave['I'])))
    hn, hf = helmet_part(pk, 0), helmet_part(pk, 1)
    print('helmet: near %d vertices, %d triangles; far %d vertices, %d triangles' % (len(hn['P']), len(hn['I']), len(hf['P']), len(hf['I'])))
    return dict(pk=pk, gih=gih, meshes=[near, far, wave, hn, hf], bind=bind)


HELMET_CENTRE = np.array([0.0, 0.835, 0.262])                 # DriverGeo.HelmetCentre (the helmet stand-in's place)
HELMET_BOX = np.array([0.0, 0.006, -0.013])                    # the built helmet's box centre from HelmetCentre
RHelmetRegions = (14, 15, 16)                                  # People.RHelmet, RHelmetTop, RVisor


def helmet_part(pk, lod):
    """[3] / [4] the menu driver's helmet (shell, top, visor), near (LOD 0) / far (LOD 1), unskinned in the helmet stand-in's
    frame (DriverModel: under the head bone at HelmetCentre, upright, x right, z forward): its box centred where the built
    helmet's is, real size (27.8 x 27.9 x 31.8 cm); occlusion as the pack's own (baked in its bind pose)"""
    m = pk['lods'][lod]
    sel = np.where(np.isin(m['reg'], RHelmetRegions))[0]
    P = m['P'][sel]; c = (P.min(0) + P.max(0)) * 0.5
    remap = -np.ones(len(m['P']), int); remap[sel] = np.arange(len(sel))
    tri = remap[m['I'][np.isin(m['I'], sel).all(1)]]
    nv = len(sel)
    return dict(P=P - c + HELMET_BOX, N=m['N'][sel], UV=m['UV'][sel], reg=m['reg'][sel], acc=m['acc'][sel],
                occ=m['ao'][sel] / 255.0, bone=np.zeros((nv, 4), int), bw=np.c_[np.ones(nv), np.zeros((nv, 3))], I=tri)


def wave_glove(pk, lod=0):
    """[2] the open right glove for the win wave (DriverWave.cs: unskinned, its own frame: z = the fingers, y = the back of
    the hand, the thumb on -x, the wrist at 0): the pack's glove as it is (fingers together, a little curled)"""
    m = pk['lods'][lod]
    gl = np.where(m['reg'] == RGlove)[0]
    G = Grip('Right', lod=lod, tilt=0.0); sel = gl[G.sel]                              # (this LOD's glb glove = the block)
    # the four fingers a little more open than the pack's relaxed hand (about the knuckle line: a hand held up)
    D = {}
    for f in FING: D.update(G.chain(f, np.radians([-12.0, -14.0, -10.0])))
    P, N = G.skin(D, m['P'][sel], m['N'][sel])
    W = jp('RightHand'); u = nz(jp('RightHandMiddle1') - W)
    t = jp('RightHandIndex1') - jp('RightHandPinky1'); t = nz(t - (t @ u) * u); n = nz(np.cross(u, t))
    if (jp('RightHandMiddle3') - jp('RightHandMiddle2')) @ n < 0: n = -n          # (n: to the palm)
    z = u; y = -n; x = np.cross(y, z); R = np.stack([x, y, z])                       # rows: the glove frame's axes
    if (jp('RightHandThumb1') - W) @ x > 0: raise SystemExit('wave glove: the thumb is not on -x')
    remap = -np.ones(len(m['P']), int); remap[sel] = np.arange(len(sel))
    tri = remap[m['I'][np.isin(m['I'], sel).all(1)]]
    nv = len(sel)
    return dict(P=(P - W) @ R.T, N=N @ R.T, UV=m['UV'][sel], reg=m['reg'][sel], acc=m['acc'][sel],
                occ=np.zeros(nv), bone=np.zeros((nv, 4), int), bw=np.c_[np.ones(nv), np.zeros((nv, 3))], I=tri)


def write(B, path=OUT):
    pk = B['pk']; m0 = pk['lods'][0]
    out = bytearray(b'F2AR'); out += struct.pack('<iii', 1, len(m0['P']), int(np.where(m0['reg'] == RGlove)[0].min()))
    out += struct.pack('<3f', *B['gih'])
    for p, R in B['bind']:
        M = np.eye(4); M[:3, :3] = R; M[:3, 3] = p; Mi = np.linalg.inv(M)
        out += struct.pack('<16f', *Mi.ravel())      # (Matrix4x4 m[row, col] = k / 4, k % 4)
    out += struct.pack('<i', len(B['meshes']))
    for m in B['meshes']:
        nv, nt = len(m['P']), len(m['I'])
        if nv >= 65536: raise SystemExit('too many vertices')
        out += struct.pack('<ii', nv, nt)
        out += m['P'].astype('<f4').tobytes()
        out += np.clip(np.round(m['N'] * 127), -127, 127).astype('i1').tobytes()
        out += m['UV'].astype('<u2').tobytes()
        out += m['reg'].astype('u1').tobytes(); out += m['acc'].astype('u1').tobytes()
        out += np.clip(np.round(m['occ'] * 255), 0, 255).astype('u1').tobytes()
        out += m['bone'].astype('u1').tobytes()
        w = np.round(m['bw'] * 255).astype(int); w[:, 0] += 255 - w.sum(1)        # (the weights sum to 255 exactly)
        out += w.astype('u1').tobytes()
        out += m['I'].astype('<u2').tobytes()
    open(path, 'wb').write(out)
    print('wrote %s (%.1f KB)' % (os.path.relpath(path, ROOT), len(out) / 1024))


# ---------------------------------------------------------------- off-line cockpit view (Tools/People2/raster.py)
def read_wheel(path):
    """Resources/Wheel/wheel.bytes (Tools/Wheel/convert.py): positions (wheel frame, m), colours, faces"""
    d = open(path, 'rb').read(); ver, nv, nt = struct.unpack_from('<III', d, 4); o = 44
    V = np.frombuffer(d, np.uint8, nv * 52, o).reshape(nv, 52); o += nv * 52
    P = V[:, 0:12].copy().view('<f4').reshape(nv, 3).astype(float); C = V[:, 24:28].astype(float) / 255
    I = np.frombuffer(d, '<u4' if nv >= 65536 else '<u2', nt * 3, o).reshape(nt, 3).astype(int)
    return P, C, I


def preview(B, path, mesh=0, W=1920, H=1080, crop=True):
    import raster
    from render_car_model import load, COL
    from PIL import Image
    tl = []
    for nm, mid, P, F in load(os.path.join(ROOT, 'Assets', 'Resources', 'Car', 'car.bytes')):
        if nm.startswith('steer'): continue
        P = P.astype(float) * K
        tl.append(dict(P=P, I=F[:, [0, 2, 1]], col=np.tile([COL.get(mid, (0.5, 0.5, 0.5))], (len(F), 1))))
    Pw, Cw, Iw = read_wheel(os.path.join(ROOT, 'Assets', 'Resources', 'Wheel', 'wheel.bytes'))
    wp, wr = rest_wheel(); tl.append(dict(P=wp + Pw @ wr.T, I=Iw[:, [0, 2, 1]], col=np.clip(Cw[Iw].mean(1)[:, :3] * 1.6 + 0.03, 0, 1)))
    a = np.asarray(Image.open(os.path.join(ROOT, 'Assets', 'Resources', 'People2', 'people2_atlas.png')).convert('RGBA'), float) / 255
    amt = np.clip(a[..., 3:] * 2, 0, 1); share = np.clip(a[..., 3:] * 2 - 1, 0, 1)
    pal = np.array([0.70, 0.07, 0.09]) * (1 - share) + np.array([0.86, 0.86, 0.86]) * share
    alb = Image.fromarray((np.clip(a[..., :3] * (1 - amt) + pal * a[..., :3] * 2 * amt, 0, 1) * 255).astype(np.uint8))
    m = B['meshes'][mesh]; uv = m['UV'] / 65535.0
    tl.append(dict(P=m['P'], I=m['I'], uv=np.stack([uv[:, 0], 1 - uv[:, 1]], 1), img=alb))
    at = np.array([0, EYE[1], 30.0]); f = nz(at - EYE); cl = []
    for t in tl:      # (near-plane clip)
        z = (t['P'] - EYE) @ f; k = (z[t['I']] > 0.06).all(1); c = dict(t); c['I'] = t['I'][k]
        if t.get('col') is not None: c['col'] = t['col'][k]
        cl.append(c)
    im = raster.render(cl, raster.look(EYE, at), size=(W, H), fov=55.0, bg=(0.62, 0.74, 0.88), light=(0.35, 0.8, 0.45))
    im = (np.clip(im, 0, 1) * 255).astype(np.uint8)
    if crop: im = im[int(H * 0.52):, int(W * 0.19):int(W * 0.81)]
    Image.fromarray(im).save(path)


if __name__ == '__main__':
    B = build()
    if len(sys.argv) > 2 and sys.argv[1] == 'preview': preview(B, sys.argv[2], mesh=int(sys.argv[3]) if len(sys.argv) > 3 else 0)
    else: write(B)
