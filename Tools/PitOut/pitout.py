#!/usr/bin/env python3
"""pitout.py - the race start's pull-out from the pit boxes (Assets/Scripts/Cinematics/PreRace.cs), checked in 2D.

Every car stands in its team's box on the working lane (two of a team side by side, a lone car in the middle) and pulls
out one by one from the front: the box furthest down the lane first, its lane-side car before the garage-side one, DREL
apart; each swings onto the fast lane (a smootherstep over K0 + K1 m per m across) at ACC to the limiter. This walks the
field's clock and reports the closest any two cars come, and the closest a car comes to the tyre sets at the garage
fronts (PitGarage.Lane: x +-3.2 from the box centre, 0.38 wide, 2.62..3.34 m towards the garage).

  python3 Tools/PitOut/pitout.py            (the constants below are PreRace's)
Lane frame: x along the lane from the first box's centre, q from the box centre line towards the garage (m).
"""
import itertools
import numpy as np

FRONT, REAR, HW = 3.09, 2.23, 0.93           # the car's outline from its origin (car.bytes x RootScale)
QF = -5.35                                   # the fast lane's centre (Trackside: box centre 8.6 m from its wall edge, fast lane 3.25)
QA, QB, QL, ALONG = -1.12, 1.5, 0.25, -0.45  # PreRace QLaneCar, QGarageCar, QLone, BoxAlong
PITCH = 8.0                                  # Trackside: bay = 8 m
ACC, VL, DREL, K0, K1 = 4.0, 80 / 3.6, 1.1, 8.0, 2.6


def ss(x):
    x = np.clip(x, 0, 1)
    return x * x * x * (x * (6 * x - 15) + 10)


def dist(t):
    t = max(t, 0.0); t1 = VL / ACC
    return 0.5 * ACC * t * t if t < t1 else 0.5 * ACC * t1 * t1 + VL * (t - t1)


def pose(u0, q0, rel, rc):
    d = dist(rc - rel); L = K0 + K1 * abs(QF - q0)
    q = lambda dd: q0 + (QF - q0) * ss(dd / L)
    return u0 + d, q(d), np.arctan2(q(d + 0.3) - q(d), 0.3)


def outline(u, q, h):
    c, s = np.cos(h), np.sin(h)
    return np.array([(u + a * c - b * s, q + a * s + b * c) for a, b in ((FRONT, HW), (FRONT, -HW), (-REAR, -HW), (-REAR, HW))])


def inside(P, x):
    sgn = None
    for i in range(len(P)):
        a, b = P[i], P[(i + 1) % len(P)]
        c = (b[0] - a[0]) * (x[1] - a[1]) - (b[1] - a[1]) * (x[0] - a[0])
        if sgn is None: sgn = c > 0
        elif (c > 0) != sgn: return False
    return True


def seg_pt(p, a, b):
    e = b - a; l = e @ e
    w = np.clip((p - a) @ e / l, 0, 1) if l > 0 else 0
    return np.linalg.norm(p - (a + e * w))


def gap(P, Q):
    if any(inside(P, x) for x in Q) or any(inside(Q, x) for x in P): return 0.0
    best = 1e9
    for i in range(4):
        for j in range(4):
            for t in np.linspace(0, 1, 9):
                best = min(best, seg_pt(P[i] + (P[(i + 1) % 4] - P[i]) * t, Q[j], Q[(j + 1) % 4]))
    return best


def run(occ):
    """occ: per box from upstream to downstream, 'AB' (two cars), 'A' (one) or '' (empty)"""
    cars = []
    for b, o in enumerate(occ):
        if o == 'AB': cars += [(b * PITCH + ALONG, QA, b, True), (b * PITCH + ALONG, QB, b, False)]
        elif o: cars.append((b * PITCH + ALONG, QL, b, True))
    order = sorted(range(len(cars)), key=lambda i: (-cars[i][2], not cars[i][3]))
    rel = {i: k * DREL for k, i in enumerate(order)}
    tyres = [np.array([(b * PITCH + x - 0.19, 2.62), (b * PITCH + x + 0.19, 2.62), (b * PITCH + x + 0.19, 3.34), (b * PITCH + x - 0.19, 3.34)])
             for b, o in enumerate(occ) if o for x in (-3.2, 3.2)]
    cc, ct = (9.0, None), (9.0, None)
    for rc in np.arange(0, max(rel.values()) + 12, 0.05):
        P = [outline(*pose(c[0], c[1], rel[i], rc)) for i, c in enumerate(cars)]
        for i, j in itertools.combinations(range(len(cars)), 2):
            if abs(P[i][:, 0].mean() - P[j][:, 0].mean()) < 8:
                d = gap(P[i], P[j])
                if d < cc[0]: cc = (d, (round(rc, 2), i, j))
        for i, p in enumerate(P):
            for tq in tyres:
                if abs(p[:, 0].mean() - tq[:, 0].mean()) < 6:
                    d = gap(p, tq)
                    if d < ct[0]: ct = (d, (round(rc, 2), i))
    return cc, ct


if __name__ == '__main__':
    for occ in (['AB'] * 5, ['A', 'AB', '', 'AB', 'A', 'AB'], ['AB', 'A', 'A', 'AB']):
        (dc, wc), (dt, wt) = run(occ)
        print('%-28s cars >= %.2f m %s   tyre sets >= %.2f m %s' % (occ, dc, wc, dt, wt))
