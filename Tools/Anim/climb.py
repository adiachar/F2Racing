# climb.py — the driver climbing into his car (PreRace, after the cockpit edge), keyed on the game's skeleton (posekit)
# in the car's frame: the driver frame, metres in the car root's space (x right, y up from the road, z forward), as
# DriverModel / car.bytes x RootScale. He enters from the car's right side (DClimbR; DClimbL is the mirror image):
#   he steps up to the sidepod and takes the halo's near tube with both hands, wide apart; lifts his right leg high over
#   the tube (the halo sits only a few cm above the cockpit rim at the sides: the way in is over it) and puts the foot
#   on the seat inside the halo; pushes up on his arms, his weight onto that foot, brings the left leg over, turns to
#   face forward standing on the seat with a hand on each tube, slides his feet forward into the footwell under the
#   front of the halo and the dash and lowers himself into the seat, the arms taking his weight; then his hands go to
#   the cockpit rim. ~4.4 s.
# The hands GRIP: the glove's own (loosely curled) shape is fitted once to a 27.5 mm tube (the halo's): the tube lies
# across the palm, the fingers over it. A grip key puts that fit on the tube (its centre line from car.bytes), the palm
# towards the side asked, the fingers pointing away from his shoulder; the arm reaches it by IK and the forearm turns
# with the hand (posekit twist), so the wrist only bends. Hand rotations are slerped between keys, positions Catmull.
#   python3 Tools/Anim/climb.py report [R|L]       (reach and wrist bend per key)
#   python3 Tools/Anim/climb_mesh.py check|preview  (the real mesh against the car)
import numpy as np
import retarget_bvh as R, posekit as K

FPS = 30.0
# ---------------------------------------------------------------- the car (driver frame), measured on car.bytes
HALO_X = (-0.0279, -0.0197, 0.2873)      # the halo's right tube: centre line x(z), y(z) (z 0.06 .. 0.52), radius
HALO_Y = (-0.0281, 0.1788, 0.7794)
HALO_R = 0.0275
SEAT_Y = 0.40                             # ankle height standing on the seat (its top ~0.30 at z 0.4-0.5)
RIM = (0.168, 0.703, 0.020)               # the cockpit rim's inner edge (z 0.55-0.8): x, y of a 20 mm round edge, radius

# ---------------------------------------------------------------- the glove's grip (bone-local, right hand; left = x mirrored)
GRIP_C = np.array([0.064, 0.056, 0.007])  # the tube's centre in the hand's frame (x palm side, y fingers, z thumb)
GRIP_D = np.array([0.17, -0.25, 0.95])    # the tube's axis across the palm
GRIP_GAP = 0.006                          # kept off the tube (the skinned glove bulges a little at the wrist)
APPROACH = 0.07                           # a hand comes onto a grip (and leaves it) along the grip's side, from this far


def nz(v): return v / (np.linalg.norm(v) + 1e-12)


def halo(z, sg=1):
    """the halo tube's centre at z on side sg (+1 right, -1 left) and its direction (forward)"""
    x = np.polyval(HALO_X, z); y = np.polyval(HALO_Y, z)
    dx = np.polyval(np.polyder(HALO_X), z); dy = np.polyval(np.polyder(HALO_Y), z)
    return np.array([x * sg, y, z]), nz(np.array([dx * sg, dy, 1.0]))


# the halo's front arc (right half): its centre line by the angle about (x 0, z 0.40) from straight ahead (deg), as
# measured on car.bytes (5 .. 65 deg: from beside the centre pillar round to the side tube)
ARC_T = np.arange(5, 70, 5)
ARC_P = np.array([(0.035, 0.918, 0.791), (0.068, 0.917, 0.782), (0.099, 0.915, 0.768), (0.128, 0.912, 0.752),
                  (0.155, 0.908, 0.734), (0.180, 0.903, 0.712), (0.202, 0.898, 0.689), (0.221, 0.893, 0.664),
                  (0.237, 0.887, 0.637), (0.249, 0.882, 0.610), (0.259, 0.876, 0.582), (0.266, 0.871, 0.554),
                  (0.270, 0.866, 0.526)])


def halo_arc(theta, sg=1):
    """the halo's front arc at theta (deg) on side sg: centre, direction (from the side tube round to the front)"""
    c = np.array([np.interp(theta, ARC_T, ARC_P[:, i]) for i in range(3)])
    c2 = np.array([np.interp(theta - 1, ARC_T, ARC_P[:, i]) for i in range(3)])
    return c * [sg, 1, 1], nz((c2 - c) * [sg, 1, 1] * -1)


def grip_rot(hs, t, n, f):
    """the hand's world rotation gripping a tube of direction t with the hand on side n of it (unit, normal to t), the
    fingers towards f; hs +1 right hand, -1 left"""
    c = GRIP_C * [hs, 1, 1]; d = nz(GRIP_D * [hs, 1, 1])
    nl = np.array([-hs, 0.0, 0.0]); nl = nz(nl - d * (nl @ d))
    Bl = np.stack([d, nl, np.cross(d, nl)], 1)
    best = None
    for s in (1, -1):
        tw = s * nz(t); nw = nz(n - tw * (n @ tw))
        Bw = np.stack([tw, nw, np.cross(tw, nw)], 1); Wh = Bw @ Bl.T
        score = (Wh @ np.array([0, 1.0, 0])) @ f
        if best is None or score > best[0]: best = (score, Wh)
    return best[1], c


def grip(hs, centre, t, deg, fdir):
    """(wrist, hand rotation) for a tube grip: the fingers over the tube towards fdir (in / out across the car), the
    hand turned deg about the tube from its top towards that side (so the wrist bends less: the forearm comes from the
    other side)"""
    t = nz(t); up = np.array([0, 1.0, 0]); up = nz(up - t * (up @ t))
    o = fdir - t * (fdir @ t) - up * (fdir @ up); o = nz(o)
    a = np.radians(deg); n = np.cos(a) * up + np.sin(a) * o
    f = np.cross(t, n); f = f if f @ o >= 0 else -f
    Wh, c = grip_rot(hs, t, n, f)
    return centre - Wh @ c + n * GRIP_GAP, Wh


# the steering wheel (DriverGeo / cockpit_arms: car.bytes' "steer" part, its pivot and tilt; WheelGeo.GripL)
WHEEL_PIVOT = np.array([0.0, 0.6039, 0.7995]) * (3.40 / 3.135); WHEEL_PITCH = -16.34
GRIP_L = np.array([-0.1246, -0.0057, -0.0333])


def wheel_rot():
    a = np.radians(WHEEL_PITCH); c, s = np.cos(a), np.sin(a); return np.array([[1, 0, 0], [0, c, -s], [0, s, c]])


# ---------------------------------------------------------------- keys (entering from the right; L mirrors them)
HEAD_RATE = (45.0, 70.0)   # the head turns no faster than this relative to his chest (deg/s: sideways, up / down)
H0 = 35   # the grips' turn about the tube towards the fingers' side (deg): from outside (fingers in) and inside (out)
H1 = 35
# pelvis (m), body (yaw, pitch, roll deg; yaw -90 = facing -x, into the car from its right), chest (pitch, yaw),
# hands: ('b', wrist offset in the body frame: hanging) | ('h', tube side, z, turn deg, fingers 'in' / 'out': a halo
# grip, held exactly while it repeats; a new grip lifts the hand clear on the way) | ('wtop', x): on the wheel's top |
# feet: (ankle, foot yaw, pitch, toe bend), look: a point; optional poles eL/eR (elbows), kL/kR (knees) in the body frame
KEYS = [
    dict(t=0.00, pelvis=(1.2, 0.925, 0.375), body=(-90, 3, 0), chest=(0, 0),
         hL=('b', (-0.20, -0.07, 0.04)), hR=('b', (0.20, -0.07, 0.04)),
         fL=((1.20, 0.095, 0.26), -90, 0, 0), fR=((1.20, 0.095, 0.49), -90, 0, 0), look=(0.0, 0.75, 0.45)),
    dict(t=0.35, pelvis=(1.07, 0.91, 0.4), body=(-84, 14, 0), chest=(4, 0),
         hL=('b', (-0.22, 0.10, 0.30)), hR=('b', (0.22, 0.10, 0.30)),
         fL=((1.08, 0.095, 0.29), -92, 0, 0), fR=((1.02, 0.095, 0.53), -80, 0, 0), look=(0.2, 0.8, 0.55)),
    dict(t=0.65, pelvis=(1.0, 0.89, 0.42), body=(-78, 30, 0), chest=(8, 0),
         hL=('h', 1, 0.39, 8, 'in'), hR=('h', 1, 0.50, H0, 'in'),
         fL=((1.06, 0.095, 0.30), -92, 0, 0), fR=((1.02, 0.095, 0.53), -80, 0, 0), look=(0.2, 0.75, 0.5)),
    dict(t=0.90, pelvis=(0.99, 0.9, 0.42), body=(-78, 28, 0), chest=(8, 0),
         hL=('h', 1, 0.39, 8, 'in'), hR=('h', 1, 0.50, H0, 'in'),
         fL=((1.06, 0.095, 0.30), -92, 0, 0), fR=((0.90, 0.62, 0.49), -80, 25, 0), look=(0.0, 0.62, 0.50)),
    dict(t=1.05, pelvis=(0.97, 0.93, 0.42), body=(-78, 28, 0), chest=(8, 0),
         hL=('h', 1, 0.39, 8, 'in'), hR=('h', 1, 0.50, H0, 'in'),
         fL=((1.06, 0.095, 0.30), -92, 0, 0), fR=((0.70, 0.90, 0.49), -80, 10, 0), look=(0.0, 0.62, 0.50)),
    dict(t=1.22, pelvis=(0.93, 0.97, 0.42), body=(-78, 30, 0), chest=(8, 0),
         hL=('h', 1, 0.39, 8, 'in'), hR=('h', 1, 0.50, H0, 'in'),
         fL=((1.06, 0.095, 0.30), -92, 0, 0), fR=((0.56, 0.795, 0.49), -80, 0, 0), look=(0.0, 0.62, 0.50)),
    dict(t=1.50, pelvis=(0.78, 1.18, 0.41), body=(-78, 36, 0), chest=(8, 0),
         hL=('h', 1, 0.39, 8, 'in'), hR=('h', 1, 0.50, H0, 'in'),
         fL=((0.94, 0.50, 0.31), -90, 20, 10), fR=((0.56, 0.795, 0.49), -80, 0, 0), look=(0.0, 0.62, 0.48)),
    dict(t=1.62, pelvis=(0.74, 1.21, 0.4), body=(-78, 37, 0), chest=(8, 0),
         hL=('h', 1, 0.39, 8, 'in'), hR=('h', 1, 0.50, H0, 'in'),
         fL=((0.72, 0.90, 0.31), -90, 10, 0), fR=((0.56, 0.795, 0.49), -80, 0, 0), look=(0.0, 0.62, 0.48)),
    dict(t=1.78, pelvis=(0.68, 1.22, 0.4), body=(-78, 38, 0), chest=(8, 0),
         hL=('h', 1, 0.39, 8, 'in'), hR=('h', 1, 0.50, H0, 'in'),
         fL=((0.60, 0.795, 0.31), -92, 0, 0), fR=((0.56, 0.795, 0.49), -80, 0, 0), look=(0.0, 0.60, 0.50)),
    dict(t=2.05, maxlow=0.12, pelvis=(0.6, 1.26, 0.4), body=(-74, 36, 0), chest=(8, 0),
         hL=('h', 1, 0.39, 8, 'in'), hR=('h', 1, 0.50, H0, 'in'),
         fL=((0.60, 0.795, 0.31), -92, 0, 0), fR=((0.31, 1.12, 0.40), -70, 15, 0), kR=(0.0, 1.0, 0.6), look=(0.0, 0.58, 0.55)),
    dict(t=2.25, maxlow=0.12, pelvis=(0.52, 1.26, 0.41), body=(-70, 36, 0), chest=(8, 0),
         hL=('h', 1, 0.39, 8, 'in'), hR=('h', 1, 0.50, H0, 'in'),
         fL=((0.84, 0.86, 0.30), -92, 30, 20), kL=(0.0, -0.6, 1.0), fR=((0.09, 0.82, 0.44), -35, 0, 0), kR=(0.0, 1.0, 0.6), look=(0.0, 0.58, 0.60)),
    dict(t=2.45, maxlow=0.12, pelvis=(0.40, 1.24, 0.41), body=(-66, 36, 0), chest=(8, 0),
         hL=('b', (-0.24, 0.24, 0.20)), hR=('h', 1, 0.50, H0, 'in'),
         fL=((0.90, 0.85, 0.30), -92, 40, 30), fR=((0.03, 0.50, 0.45), -20, 0, 0), kL=(0.0, -0.6, 1.0), kR=(0.0, 1.0, 0.6), look=(0.0, 0.4, 0.45)),
    dict(t=2.58, maxlow=0.12, pelvis=(0.36, 1.24, 0.41), body=(-62, 34, 0), chest=(8, 0),
         hL=('b', (-0.25, 0.25, 0.20)), hR=('h', 1, 0.50, H0, 'in'),
         fL=((0.84, 0.92, 0.30), -90, 35, 25), fR=((0.03, 0.44, 0.45), -20, 0, 0), kL=(0.0, -0.3, 1.0), kR=(0.0, 1.0, 0.6), look=(0.0, 0.4, 0.5)),
    dict(t=2.70, pelvis=(0.3, 1.22, 0.41), body=(-55, 32, 0), chest=(8, 0),
         hL=('b', (-0.26, 0.26, 0.20)), hR=('h', 1, 0.50, H0, 'in'),
         fL=((0.50, 1.10, 0.31), -80, 25, 0), fR=((0.03, 0.44, 0.45), -20, 0, 0), eL=(-0.3, -0.2, -1.0), eR=(0.3, -0.2, -1.0), kL=(0.0, 1.0, 0.4), kR=(0.0, 1.0, 0.5), look=(0.0, 0.45, 0.6)),
    dict(t=2.90, pelvis=(0.2, 1.18, 0.41), body=(-42, 30, 0), chest=(8, 0),
         hL=('b', (-0.26, 0.26, 0.20)), hR=('h', 1, 0.52, H1, 'out'),
         fL=((0.29, 1.11, 0.33), -60, 15, 0), fR=((0.05, 0.44, 0.45), -20, 0, 0), eL=(-0.3, -0.2, -1.0), eR=(0.3, -0.2, -1.0), kL=(0.0, 1.0, 0.4), kR=(0.0, 1.0, 0.5), look=(0.0, 0.55, 1.0)),
    dict(t=3.05, pelvis=(0.1, 1.1, 0.42), body=(-28, 30, 0), chest=(8, 0),
         hL=('b', (-0.30, 0.20, 0.24)), hR=('h', 1, 0.52, H1, 'out'),
         fL=((-0.03, 0.84, 0.38), -30, 0, 0), fR=((0.05, 0.44, 0.45), -20, 0, 0), eL=(-0.3, -0.2, -1.0), eR=(0.3, -0.2, -1.0), kL=(0.0, 1.0, -0.1), kR=(0.0, 1.0, 0.5), look=(0.0, 0.7, 1.6)),
    dict(t=3.20, pelvis=(0.04, 1.0, 0.43), body=(-14, 28, 0), chest=(8, 0),
         hL=('h', -1, 0.48, H1, 'out'), hR=('h', 1, 0.52, H1, 'out'),
         fL=((-0.05, 0.45, 0.42), -10, 0, 0), fR=((0.05, 0.44, 0.45), -20, 0, 0), eL=(-0.3, -0.2, -1.0), eR=(0.3, -0.2, -1.0), kL=(0.1, 0.5, 1.0), kR=(-0.1, 0.5, 1.0), look=(0.0, 0.8, 2.2)),
    dict(t=3.40, pelvis=(0.0, 0.94, 0.45), body=(-2, 26, 0), chest=(8, 0),
         hL=('h', -1, 0.48, H1, 'out'), hR=('h', 1, 0.52, H1, 'out'),
         fL=((-0.05, 0.45, 0.42), -4, 0, 0), fR=((0.05, 0.44, 0.45), -4, 0, 0), eL=(-0.3, -0.2, -1.0), eR=(0.3, -0.2, -1.0), kL=(0.1, 0.5, 1.0), kR=(-0.1, 0.5, 1.0), look=(0.0, 0.85, 3.0)),
    dict(t=3.70, pelvis=(0.0, 0.97, 0.22), body=(0, -2, 0), chest=(8, 0),
         hL=('h', -1, 0.48, H1, 'out'), hR=('h', 1, 0.52, H1, 'out'),
         fL=((-0.06, 0.44, 0.6), 0, -5, 0), fR=((0.06, 0.44, 0.62), 0, -5, 0), eL=(-0.3, -0.2, -1.0), eR=(0.3, -0.2, -1.0), kL=(0.0, 0.25, 1.0), kR=(0.0, 0.25, 1.0), look=(0.0, 0.85, 3.0)),
    dict(t=3.95, pelvis=(0.0, 0.96, 0.23), body=(0, -4, 0), chest=(8, 0),
         hL=('h', -1, 0.48, H1, 'out'), hR=('h', 1, 0.52, H1, 'out'),
         fL=((-0.07, 0.42, 0.9), 0, -15, 0), fR=((0.07, 0.42, 0.92), 0, -15, 0), eL=(-0.3, -0.2, -1.0), eR=(0.3, -0.2, -1.0), kL=(0.0, 0.25, 1.0), kR=(0.0, 0.25, 1.0), look=(0.0, 0.85, 3.0)),
    dict(t=4.18, pelvis=(0.0, 0.72, 0.36), body=(0, -14, 0), chest=(8, 0),
         hL=('h', -1, 0.48, H1, 'out'), hR=('h', 1, 0.52, H1, 'out'),
         fL=((-0.08, 0.43, 1.14), 0, -22, 0), fR=((0.08, 0.43, 1.16), 0, -22, 0), eL=(-0.3, -0.2, -1.0), eR=(0.3, -0.2, -1.0), kL=(0.0, 0.25, 1.0), kR=(0.0, 0.25, 1.0), look=(0.0, 0.85, 3.0)),
    dict(t=4.40, pelvis=(0.0, 0.45, 0.48), body=(0, -30, 0), chest=(10, 0),
         hL=('d', (-0.11, 0.86, 0.61), (0, -1.0, -0.05), (-1.0, 0, 0)), hR=('d', (0.11, 0.86, 0.61), (0, -1.0, -0.05), (1.0, 0, 0)),
         fL=((-0.1, 0.45, 1.28), 0, -28, 0), fR=((0.1, 0.45, 1.3), 0, -28, 0), eL=(-0.3, -0.2, -1.0), eR=(0.3, -0.2, -1.0), kL=(0.0, 0.25, 1.0), kR=(0.0, 0.25, 1.0), look=(0.0, 0.82, 3.0)),
    dict(t=4.58, pelvis=(0.0, 0.29, 0.54), body=(0, -40, 0), chest=(10, 0),
         hL=('d', (-0.095, 0.78, 0.68), (0, -1.0, 0.3), (-1.0, 0, 0)), hR=('d', (0.095, 0.78, 0.68), (0, -1.0, 0.3), (1.0, 0, 0)),
         fL=((-0.11, 0.46, 1.3), 0, -30, 0), fR=((0.11, 0.46, 1.32), 0, -30, 0), eL=(-0.3, -0.2, -1.0), eR=(0.3, -0.2, -1.0), kL=(0.0, 0.25, 1.0), kR=(0.0, 0.25, 1.0), look=(0.0, 0.80, 3.0)),
    dict(t=4.74, pelvis=(0.0, 0.25, 0.55), body=(0, -42, 0), chest=(10, 0),
         hL=('d', (-0.095, 0.68, 0.69), (0, -1.0, 0.3), (-1.0, 0, 0)), hR=('d', (0.095, 0.68, 0.69), (0, -1.0, 0.3), (1.0, 0, 0)),
         fL=((-0.11, 0.46, 1.3), 0, -30, 0), fR=((0.11, 0.46, 1.32), 0, -30, 0), eL=(-0.3, -0.2, -1.0), eR=(0.3, -0.2, -1.0), kL=(0.0, 0.25, 1.0), kR=(0.0, 0.25, 1.0), look=(0.0, 0.80, 3.0)),
    dict(t=4.86, pelvis=(0.0, 0.25, 0.55), body=(0, -42, 0), chest=(10, 0),
         hL=('p', (-0.117, 0.615, 0.685), ('wheel', 1.5)), hR=('p', (0.117, 0.615, 0.685), ('wheel', 1.5)),
         fL=((-0.11, 0.46, 1.3), 0, -30, 0), fR=((0.11, 0.46, 1.32), 0, -30, 0), eL=(-0.3, -0.2, -1.0), eR=(0.3, -0.2, -1.0), kL=(0.0, 0.25, 1.0), kR=(0.0, 0.25, 1.0), look=(0.0, 0.80, 3.0)),
    dict(t=5.00, seated=True, pelvis=(0.0, 0.25, 0.55), body=(0, -42, 0), chest=(10, 0),
         hL=('wheel', 1.5), hR=('wheel', 1.5),
         fL=((-0.11, 0.46, 1.3), 0, -30, 0), fR=((0.11, 0.46, 1.32), 0, -30, 0), look=(0.0, 0.80, 3.0)),
    dict(t=5.25, seated=True, pelvis=(0.0, 0.25, 0.55), body=(0, -42, 0), chest=(10, 0),
         hL=('wheel', 1.5), hR=('wheel', 1.5),
         fL=((-0.11, 0.46, 1.3), 0, -30, 0), fR=((0.11, 0.46, 1.32), 0, -30, 0), look=(0.0, 0.80, 3.0)),
]


# the halo lean (PreRace's rival moment: Adi, Dec 19, "the hand feels not realistic ... he makes the hand too straight"):
# he steps up as the climb does, then rests both hands on top of the halo's near tube, a little closer to the car than the
# climb's first grip (that one hangs at full stretch, the hands turned in over the tube, fingers down), the palms on the
# tube's top (turned 13 / 20 deg to his side of it: the wrists bent back under 70 deg), the fingers curled over it, the
# elbows bent and a little out; he bows over the cockpit and settles
def _lean(t, py, pitch, cp, x=0.92, degL=-13, degR=-20):
    return dict(t=t, pelvis=(x, py, 0.42), body=(-82, pitch, 0), chest=(cp, 0),
                hL=('h', 1, 0.35, degL, 'in'), hR=('h', 1, 0.52, degR, 'in'),
                fL=((1.03, 0.095, 0.29), -92, 0, 0), fR=((0.99, 0.095, 0.54), -80, 0, 0), look=(0.05, 0.45, 0.45),
                eL=(-0.9, -0.3, -0.5), eR=(0.9, -0.3, -0.5))
LEAN_KEYS = [KEYS[0], KEYS[1], _lean(0.75, 0.89, 34, 10), _lean(1.7, 0.885, 36, 12), _lean(2.8, 0.885, 35, 11)]


def mirror_keys(keys):
    """the same climb from the car's left side"""
    out = []
    for k in keys:
        m = dict(k)
        x, y, z = k['pelvis']; m['pelvis'] = (-x, y, z)
        yw, p, r = k['body']; m['body'] = (-yw, p, -r)
        cp, cy = k['chest']; m['chest'] = (cp, -cy)
        lx, ly, lz = k['look']; m['look'] = (-lx, ly, lz)
        for a, b in (('hL', 'hR'), ('hR', 'hL')):
            h = k[a]
            if h[0] == 'b': m[b] = ('b', (-h[1][0], h[1][1], h[1][2]))
            elif h[0] == 'p':
                r = h[2]; r = (r[0], -r[1], r[2], r[3], r[4]) if r[0] in ('h', 'ha') else r
                m[b] = ('p', (-h[1][0], h[1][1], h[1][2]), r)
            elif h[0] == 'd': m[b] = ('d',) + tuple((-v[0], v[1], v[2]) for v in h[1:4])
            elif h[0] in ('h', 'ha'): m[b] = (h[0], -h[1], h[2], h[3], h[4])
            elif h[0] == 'hn': m[b] = ('hn', -h[1], h[2])
            else: m[b] = h
        for a, b in (('fL', 'fR'), ('fR', 'fL')):
            (fx, fy, fz), yw, p, toe = k[a]; m[b] = ((-fx, fy, fz), -yw, p, toe)
        for a, b in (('eL', 'eR'), ('eR', 'eL'), ('kL', 'kR'), ('kR', 'kL')):
            if a in k: m[b] = (-k[a][0], k[a][1], k[a][2])
            elif b in m and b not in k: del m[b]
        out.append(m)
    return out


def key_hand(k, s):
    """(wrist, world rotation) of hand s at key k"""
    hs = 1 if s == 'R' else -1; h = k['h' + s]; B = K.ypr(*k['body'])
    if h[0] == 'b':  # free: the fingers on from the shoulder through the wrist (a straight wrist), the palm inwards
        w = np.asarray(k['pelvis'], float) + B @ np.asarray(h[1], float)
        sh = np.asarray(k['pelvis'], float) + B @ np.array([0.16 * hs, 0.455, -0.04])
        fy = nz(w - sh); px = B @ np.array([-1.0, 0, 0])   # (local +x: the right palm's side, the back of the left hand)
        lx = nz(px - fy * (px @ fy)); lz = np.cross(lx, fy)
        return w, np.stack([lx, fy, lz], 1)
    if h[0] == 'h':   # ('h', tube side, z, deg, 'in' | 'out')
        c, t = halo(h[2], h[1]); fdir = np.array([h[1] * (1.0 if h[4] == 'out' else -1.0), 0, 0])
        return grip(hs, c, t, h[3], fdir)
    if h[0] == 'hn':  # ('hn', tube side, z): the natural grip for where his shoulder is: the fingers on along his reach
        c, t = halo(h[2], h[1]); B = K.ypr(*k['body'])        # (projected across the tube), the back of the hand upwards
        sh = np.asarray(k['pelvis'], float) + B @ np.array([0.16 * hs, 0.455, -0.04])
        r = c - sh; r = nz(r - t * (r @ t)); up = np.array([0, 1.0, 0]); n = up - t * (up @ t) - r * (up @ r); n = nz(n)
        Wh, cl = grip_rot(hs, t, n, r)
        return c - Wh @ cl + n * GRIP_GAP, Wh
    if h[0] == 'ha':  # ('ha', side, theta, deg, 'in' | 'out'): on the halo's front arc
        c, t = halo_arc(h[2], h[1]); inward = np.array([-c[0], 0.0, 0.40 - c[2]])   # (towards the arc's middle)
        fdir = inward if h[4] == 'in' else -inward
        return grip(hs, c, t, h[3], fdir)
    if h[0] == 'p':     # ('p', wrist point, spec): on the way, already turned as the grip `spec` it goes to
        return np.asarray(h[1], float) * [1, 1, 1], key_hand(dict(k, **{'h' + s: h[2]}), s)[1]
    if h[0] == 'd':     # ('d', wrist point, fingers, back of the hand): a free hand held just so
        f = nz(np.asarray(h[2], float)); bk = np.asarray(h[3], float) * (-hs)     # (local +x: right palm, left back)
        lx = nz(bk - f * (bk @ f)); return np.asarray(h[1], float), np.stack([lx, f, np.cross(lx, f)], 1)
    if h[0] == 'wtop':  # ('wtop', x): resting on the wheel's top, fingers forward over it
        c = np.array([hs * h[1], 0.728, 0.852])
        return grip(hs, c, np.array([1.0, 0, 0]), 20, np.array([0, 0, 1.0]))
    if h[0] == 'wheel':   # the wheel's side grip: the hand behind it and a little outside, the fingers round its front
        Rw = wheel_rot(); c = WHEEL_PIVOT + Rw @ (GRIP_L * [-hs, 1, 1]); t = Rw @ np.array([0, 1.0, 0])
        n = Rw @ nz(np.array([hs, 0.0, -h[1]]))             # (the palm on the grip's outer side, fingers round its front)
        Wh, cl = grip_rot(hs, t, n, Rw @ np.array([0, 0, 1.0]))
        return c - Wh @ cl + n * GRIP_GAP, Wh
    raise ValueError(h)


FREE = ('b', 'p', 'd')
LEAVE = 0.3          # off a grip: the part of the segment spent coming off along the grip's side before going on


def smooth01(v):
    v = min(1.0, max(0.0, v)); return v * v * (3 - 2 * v)


def envelope(u, a):
    """0 at u = 0, up to 1 by u = a, back to 0 at u = 1 (smooth)"""
    up = np.sin(np.pi * 0.5 * min(1.0, u / a)); v = np.clip((u - a) / (1.0 - a), 0, 1)
    return up * (1.0 - v * v * (3 - 2 * v))


def slerp(Ra, Rb, u):
    q = R.mat_quat(Ra.T @ Rb); ang = 2 * np.arccos(np.clip(abs(q[3]), -1, 1))
    if ang < 1e-6: return Ra
    ax = nz(q[:3] * np.sign(q[3] if q[3] != 0 else 1)); return Ra @ K.axis_angle(ax, ang * u)


class Climb:
    def __init__(self, side='R', keys=None):
        keys = keys or KEYS
        self.keys = [dict(k) for k in (keys if side == 'R' else mirror_keys(keys))]
        self.side = side

    def hands(self):
        H = {s: [key_hand(k, s) for k in self.keys] for s in 'LR'}
        # the hand's side of its grip: from the tube towards the back of the hand (local -x right, +x left)
        self._side = {s: [-(Wh @ np.array([1.0 if s == 'R' else -1.0, 0, 0])) for _, Wh in H[s]] for s in 'LR'}
        for s in 'LR':      # (onto the wheel: from behind it and a little above, not from the tub's wall)
            for n, k in enumerate(self.keys):
                if k['h' + s][0] == 'wheel': self._side[s][n] = wheel_rot() @ nz(np.array([0, 0.3, -1.0]))
        return H

    def pose_at(self, t):
        keys = self.keys
        def ch(f): return K.catmull([(k['t'], f(k)) for k in keys], t)
        pelvis = ch(lambda k: np.array(k['pelvis'], float))
        yaw, pitch, rl = ch(lambda k: np.array(k['body'], float))
        cp, cy = ch(lambda k: np.array(k['chest'], float))
        body = K.ypr(yaw, pitch, rl); chest = K.ry(cy) @ K.rx(cp)
        P = dict(pelvis=pelvis, body=body, chest=chest)
        ts = [k['t'] for k in keys]; i = max(j for j in range(len(ts)) if ts[j] <= t) if t > ts[0] else 0
        i = min(i, len(ts) - 2); u = np.clip((t - ts[i]) / (ts[i + 1] - ts[i]), 0, 1); us = u * u * (3 - 2 * u)
        H = self._hands
        for s, sg in (('L', -1), ('R', 1)):
            (wa, Ra), (wb, Rb) = H[s][i], H[s][i + 1]
            ka, kb = keys[i]['h' + s], keys[i + 1]['h' + s]
            ga, gb = ka[0] not in FREE, kb[0] not in FREE                     # (grips; 'b' / 'p' / 'd' are free hands)
            same = ga and gb and ka[0] in ('h', 'hn') and kb[0] in ('h', 'hn') and ka[1:3] == kb[1:3]
            if same: c0, t0 = halo(ka[2], ka[1]); same = (Ra.T @ t0) @ (Rb.T @ t0) > 0
            if ka == kb and ga: wr, Wh = wa, Ra                                # a grip held: exactly where it is
            elif same:                                                         # the same spot: the hand rolls round the tube
                Wh = slerp(Ra, Rb, us); wr = c0 + Wh @ (Ra.T @ (wa - c0))
            else:
                # off a grip: the hand first comes off along its side (the curled fingers clear the tube), then goes;
                # onto one: it comes in along that grip's side; it turns to a grip before it gets there, off one
                # only once it is clear. Every offset is 0 at both ends of the segment (no jumps at the keys).
                wh = kb[0] == 'wheel'
                d0 = LEAVE if ga else 0.0
                pb = np.clip((u - d0) / (1.0 - d0), 0, 1); pbs = pb * pb * (3 - 2 * pb)
                r0 = d0 + 0.1 if ga else 0.0; r1 = (0.55 if wh else 0.7) if gb else 1.0
                ur = np.clip((u - r0) / (r1 - r0), 0, 1); ur = ur * ur * (3 - 2 * ur)
                wr = wa + (wb - wa) * pbs; Wh = slerp(Ra, Rb, ur)
                up = np.array([0, 1.0, 0])
                if gb and not wh:                                                  # onto a grip: lifted clear of the tube
                    lift = max(0.02, min(0.16, 0.07 + 0.25 * np.linalg.norm(wb - wa)) - 0.8 * max(0.0, wa[1] - wb[1]))
                    wr = wr + up * lift * np.sin(np.pi * pb)                       # (less from above: it comes down onto it)
                    if ga: wr = wr + self._side[s][i] * APPROACH * envelope(u, d0)
                elif ga and kb[0] in ('p', 'd'):                                   # off a grip into the cockpit: up and
                    hold = np.sin(np.pi * 0.5 * min(1.0, pb / 0.25)) * (1 - smooth01((pb - 0.6) / 0.4))   # over, then down
                    wr = wr + up * 0.10 * hold + self._side[s][i] * APPROACH * max(hold, envelope(u, d0))
                elif ga: wr = wr + self._side[s][i] * APPROACH * envelope(u, d0)
                if gb: wr = wr + self._side[s][i + 1] * APPROACH * envelope(1.0 - u, 0.3)
            pe = ch(lambda k, s=s, sg=sg: np.array(k.get('e' + s, (0.8 * sg, -0.5, -0.4)), float))
            pk = ch(lambda k, s=s, sg=sg: np.array(k.get('k' + s, (0.15 * sg, 0.25, 1.0)), float))
            P['hand_' + s] = (wr, body @ pe, Wh @ self.Pz.R0[9 if s == 'L' else 13].T, 1.0, True)
            a = ch(lambda k, s=s: np.array(k['f' + s][0], float))
            fy, fp, toe = ch(lambda k, s=s: np.array(k['f' + s][1:], float))
            P['foot_' + s] = (a, body @ pk, K.ry(fy) @ K.rx(fp), toe)
        look = ch(lambda k: np.array(k['look'], float))
        P['head'] = self.head_at(t, pelvis, yaw, pitch, cp, look)
        return P

    def head_raw(self, t, pelvis, yaw, pitch, cp, look):
        """(yaw, pitch) of the head relative to his chest, deg: the head turns to the point he looks at, but only as far as
        a calm head does (a lead of at most 18 deg sideways, 40 deg down / 45 up from the chest), and the sideways aim fades into the body's
        own direction when the point is almost straight below the head (there the bearing swings wildly)"""
        C = K.ypr(yaw, pitch, 0.0) @ K.ry(0.0) @ K.rx(cp)
        hpos = pelvis + C @ np.array([0, 0.62, 0.03]); d = look - hpos; hor = np.hypot(d[0], d[2]); d = d / (np.linalg.norm(d) + 1e-9)
        w = np.clip(hor / 0.45, 0, 1); w = w * w * (3 - 2 * w)
        rel = (np.degrees(np.arctan2(d[0], d[2])) - yaw + 180.0) % 360.0 - 180.0
        hy = 18.0 * np.tanh(0.45 * rel * w / 18.0)
        hp = np.degrees(np.arcsin(-d[1])) * 0.7 - (pitch + cp)
        hp = 40.0 * np.tanh(hp / 40.0) if hp > 0 else 45.0 * np.tanh(hp / 45.0)
        return hy, hp

    def head_at(self, t, pelvis, yaw, pitch, cp, look):
        if getattr(self, '_head', None) is not None:      # (build(): the smoothed track)
            i = t * FPS; a = int(np.clip(np.floor(i), 0, len(self._head) - 1)); b = min(a + 1, len(self._head) - 1); u = i - a
            hy, hp = self._head[a] * (1 - u) + self._head[b] * u
        else: hy, hp = self.head_raw(t, pelvis, yaw, pitch, cp, look)
        return K.ry(hy) @ K.rx(hp)

    def smooth_head(self, n):
        """the head's track over the whole clip: low-passed (a head does not jerk), at most HEAD_RATE deg/s"""
        self._head = None; raw = np.zeros((n, 2)); keys = self.keys
        def ch(f, t): return K.catmull([(k['t'], f(k)) for k in keys], t)
        for i in range(n):
            t = i / FPS
            raw[i] = self.head_raw(t, ch(lambda k: np.array(k['pelvis'], float), t), *ch(lambda k: np.array(k['body'], float), t)[:2],
                                   ch(lambda k: np.array(k['chest'], float), t)[0], ch(lambda k: np.array(k['look'], float), t))
        sg = 0.2 * FPS; r = np.arange(-int(3 * sg), int(3 * sg) + 1); g = np.exp(-0.5 * (r / sg) ** 2); g /= g.sum()
        sm = np.stack([np.convolve(np.pad(raw[:, c], (len(r) // 2, len(r) // 2), mode='edge'), g, mode='valid') for c in range(2)], 1)
        step = np.array(HEAD_RATE) / FPS
        for i in range(1, n): sm[i] = sm[i - 1] + np.clip(sm[i] - sm[i - 1], -step, step)
        self._head = sm

    def fit(self, verbose=False):
        """where a key's hands cannot reach their grips, he bends over more and sinks lower (the least of both that
        reaches, within 30 deg and 18 cm), feet where they are"""
        for n, k in enumerate(self.keys):
            if k.get('seated') or (k['hL'][0] == 'b' and k['hR'][0] == 'b'): continue
            y0, p0 = k['pelvis'][1], k['body'][1]; best = None
            for dp in range(0, 31, 3):
                for dy in np.arange(0, k.get('maxlow', 0.18) + 0.001, 0.02):
                    k['pelvis'] = (k['pelvis'][0], y0 - dy, k['pelvis'][2]); k['body'] = (k['body'][0], p0 + dp, k['body'][2])
                    self._hands = self.hands()
                    P = self.pose_at(k['t']); X = self.Pz.solve(P)[2]
                    short = sum(max(0.0, np.linalg.norm(X[j] - P[s][0]) - 0.01) for s, j in (('hand_L', 9), ('hand_R', 13), ('foot_L', 16), ('foot_R', 20)))
                    cost = short * 10 + dp / 30 * 0.3 + dy / 0.18 * 0.3
                    if best is None or cost < best[0]: best = (cost, dp, dy, short)
            k['pelvis'] = (k['pelvis'][0], y0 - best[2], k['pelvis'][2]); k['body'] = (k['body'][0], p0 + best[1], k['body'][2])
            if verbose and (best[1] or best[2]): print('  key %.2f s: +%d deg over, %.2f m lower, %.3f m still short' % (k['t'], best[1], best[2], best[3]))
        self._hands = self.hands()

    def build(self, Pz=None, verbose=False):
        self.Pz = Pz or K.Poser(); self._hands = self.hands(); self.fit(verbose)
        n = int(round(self.keys[-1]['t'] * FPS)) + 1; self.smooth_head(n)
        Q, Pp, Xs, info = [], [], [], []
        for i in range(n):
            P = self.pose_at(i / FPS); q, p, X = self.Pz.solve(P); Q.append(q); Pp.append(p); Xs.append(X)
            info.append({s: (np.linalg.norm(X[j] - P['hand_' + s][0])) for s, j in (('L', 9), ('R', 13))})
        Q = np.array(Q)
        for j in range(22):
            for f in range(1, n):
                if np.dot(Q[f, j], Q[f - 1, j]) < 0: Q[f, j] = -Q[f, j]
        return dict(q=Q, p=np.array(Pp), X=np.array(Xs), fps=FPS, short=info)


def clip(Pz=None, side='R', verbose=False):
    return Climb(side).build(Pz, verbose)


def lean(Pz=None, side='R', verbose=False, keys=None):
    return Climb(side, keys or LEAN_KEYS).build(Pz, verbose)


def report(side='R'):
    G = R.GameSkel(); Pz = K.Poser(G); c = Climb(side); out = c.build(Pz, True)
    for k in c.keys:
        f = int(round(k['t'] * FPS)); P = c.pose_at(k['t'])
        W = G.world(out['q'][f], out['p'][f])
        bends = []
        for s, lo, hd in (('L', 8, 9), ('R', 12, 13)):
            Wlo = W[lo, :3, :3]; Whd = W[hd, :3, :3]
            bends.append('%s wrist %3.0f deg twist %4.0f' % (s, Pz.wrist_bend(Wlo, Whd, hd), np.degrees(Pz.twist_of(Wlo, Whd, hd))))
        print('  key %.2f s  short L %.3f R %.3f  %s' % (k['t'], out['short'][f]['L'], out['short'][f]['R'], '  '.join(bends)))
    worst = max((max(s.values()), i / FPS) for i, s in enumerate(out['short']))
    print('  hands short of their grips: up to %.3f m (at %.2f s)' % worst)
    X = out['X'][-1]
    print('  seated: shoulders %s / %s (DriverModel +-0.18, 0.605, 0.245), neck top %s (HeadPivot 0, 0.745, 0.215)' % (X[11].round(3), X[7].round(3), X[5].round(3)))
    return out


if __name__ == '__main__':
    import sys
    a = sys.argv[1:]
    if a and a[0] == 'report': report(a[1] if len(a) > 1 else 'R')
