#!/usr/bin/env python3
"""trim.py - the shorter laps (Adi, Dec 18: "shorter maps ... slightly cut some of the parts ... not cutting too much").

  python3 Tools/TrackLayouts/trim.py            (rewrites layouts/<id>.csv for every id in CUTS, from layouts/full/<id>.csv)

Each cut (i, j, k) drops the rows i+1 .. j-1 of the full layout and joins row i to row j with a cubic Bezier whose
handles follow the road's own direction at both ends (k = handle length / gap). The joined lap is resampled to 5 m;
the height runs linearly along the new piece. Row 0 (start of the main straight) never moves.
The plan Adi approved (Dec 18): /mnt/project-files/tracks/shorter/plan-shorter-tracks.png
"""
import os
import numpy as np
HERE = os.path.dirname(os.path.abspath(__file__))
CUTS = {
    "greenwood":         [(268, 420, .45), (442, 650, .45), (840, 980, .45)],  # Greenwood 7.0 -> 6.6 km, left side straightened
    "parkside":       [(72, 450, .33)],                                      # Parkside 5.8 -> 4.7 km, long straight turns early
    "airfield": [(196, 372, .45)],                                     # Airfield 5.9 -> 5.3 km
    "thunderhills":      [(348, 612, .45)],                                     # Thunder Hills 5.8 -> 4.9 km
    "redhill":      [(192, 368, .33)],                                     # Red Hill 5.5 -> 5.0 km
    "redsun":   [(212, 396, .33)],                                     # Red Sun 4.7 -> 4.2 km
}

def bez(p0, t0, p1, t1, k):
    d = np.linalg.norm(p1 - p0); a = p0 + t0 * d * k; b = p1 - t1 * d * k
    u = np.linspace(0, 1, max(8, int(d * 1.6 / 5)))[:, None]
    return (1 - u) ** 3 * p0 + 3 * (1 - u) ** 2 * u * a + 3 * (1 - u) * u ** 2 * b + u ** 3 * p1

def trim(P, cuts):
    xy = P[:, :2]; h = P[:, 2]
    T = np.roll(xy, -1, 0) - np.roll(xy, 1, 0); T /= np.linalg.norm(T, axis=1)[:, None]
    parts = []; last = 0
    for i, j, k in sorted(cuts):
        parts.append(P[last:i + 1])
        C = bez(xy[i], T[i], xy[j], T[j], k)[1:-1]
        s = np.r_[0, np.cumsum(np.linalg.norm(np.diff(np.vstack([xy[i], C, xy[j]]), axis=0), axis=1))]
        hc = h[i] + (h[j] - h[i]) * s[1:-1] / s[-1]
        parts.append(np.c_[C, hc]); last = j
    parts.append(P[last:])
    Q = np.vstack(parts + [P[:1]])
    d = np.r_[0, np.cumsum(np.linalg.norm(np.diff(Q[:, :2], axis=0), axis=1))]
    n = int(round(d[-1] / 5.0)); s = np.arange(n) * d[-1] / n          # exact closure, ~5 m spacing
    return np.c_[np.interp(s, d, Q[:, 0]), np.interp(s, d, Q[:, 1]), np.interp(s, d, Q[:, 2])]

def main():
    for cid, cuts in CUTS.items():
        src = os.path.join(HERE, "layouts", "full", cid + ".csv")
        head = [l for l in open(src) if l.startswith("#")]
        P = np.loadtxt(src, delimiter=",", comments="#")
        Q = trim(P, cuts)
        with open(os.path.join(HERE, "layouts", cid + ".csv"), "w") as f:
            f.writelines(head)
            f.write("# trimmed by trim.py (Adi, Dec 18): %d -> %d m\n" % (len(P) * 5, len(Q) * 5))
            for r in Q: f.write("%.3f,%.3f,%.3f\n" % tuple(r))
        print(cid, len(P) * 5, "->", len(Q) * 5)

if __name__ == "__main__":
    main()
