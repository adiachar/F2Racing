#!/usr/bin/env python3
"""Adds the missing rear-view mirror glass to the car models (Assets/Resources/Car/car.bytes and car_lod.bytes).

Why: the source model's mirror glass material was not mapped by convert_car_model.py, so each mirror pod was an open
red rim with a hole where the glass should be (you could see the track straight through it from the cockpit). This
adds one curved glass panel per side to the "metal" part (mid 3), which CarPaint.shader already treats as mirror glass
at |x| > 0.45 (dark tinted glass; the live picture on Ultra, CarMirrors.cs). The panel follows the pod's curved back
seat (the inner edge of the rim's 1 cm deep lip, fitted from the model), just past that edge so the lip hides its
border, with small chamfered corners. Cost: 2 x 16 triangles (car), 2 x 8 (car_lod). car_far is skipped:
its mirror pods are collapsed into the stalks at that distance.

Run from the repo root: python3 Tools/add_mirror_glass.py   (safe to run twice: a file that has the glass is skipped)
"""
import os
import struct
import sys

import numpy as np

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "Resources", "Car")

# the hole in the full model (model units, right side; the left is mirrored): x 0.4525..0.6285, y 0.7017..0.7449 at
# its inner edge; the glass seat runs from z 0.802 at the inner end to 0.741 at the outer end, facing back and in
# (normal (-0.43, 0, -0.90) inner .. (-0.20, 0, -0.98)), 1 cm inside the rim
X0, X1, Y0, Y1 = 0.4525, 0.6285, 0.7017, 0.7449
CH = 0.004       # corner chamfer (less than the lip's ~6..9 mm corner rounding: no gap at the corners)
RECESS = 0.0005  # just past the lip's inner edge (into the pod), so the lip hides the panel's border


def read(path):
    d = open(path, "rb").read()
    assert d[:3] == b"F2M" and d[3:4] in (b"1", b"2"), path
    has_col = d[3:4] == b"2"
    o = 4
    n = struct.unpack_from("<i", d, o)[0]; o += 4
    parts = []
    for _ in range(n):
        ln = struct.unpack_from("<i", d, o)[0]; o += 4
        name = d[o:o + ln]; o += ln
        mid = struct.unpack_from("<i", d, o)[0]; o += 4
        piv = d[o:o + 12]; o += 12
        nv, ni = struct.unpack_from("<2i", d, o); o += 8
        pos = np.frombuffer(d, np.float32, nv * 3, o).reshape(-1, 3).copy(); o += nv * 12
        nrm = np.frombuffer(d, np.float32, nv * 3, o).reshape(-1, 3).copy(); o += nv * 12
        col = None
        if has_col:
            col = np.frombuffer(d, np.uint8, nv * 4, o).reshape(-1, 4).copy(); o += nv * 4
        idx = np.frombuffer(d, np.int32, ni, o).copy(); o += ni * 4
        parts.append(dict(name=name, mid=mid, piv=piv, pos=pos, nrm=nrm, col=col, idx=idx))
    assert o == len(d), (path, o, len(d))
    return d[:4], parts


def write(path, magic, parts):
    out = bytearray(magic)
    out += struct.pack("<i", len(parts))
    for p in parts:
        out += struct.pack("<i", len(p["name"])) + p["name"]
        out += struct.pack("<i", p["mid"]) + p["piv"]
        out += struct.pack("<2i", len(p["pos"]), len(p["idx"]))
        out += p["pos"].astype("<f4").tobytes() + p["nrm"].astype("<f4").tobytes()
        if p["col"] is not None:
            out += p["col"].astype(np.uint8).tobytes()
        out += p["idx"].astype("<i4").tobytes()
    open(path, "wb").write(bytes(out))


def back_face_z():
    """z(x) of the glass seat: the pod's rim has a 1 cm deep lip, and its inner edge (where the glass sat) lies on
    z = 1.1643 - 1.1348 x + 0.735 x^2 (least squares over the inner edge of both pods in car.bytes, rms 0.2 mm)"""
    a, b, c = 1.1643, -1.1348, 0.735
    return lambda x: a + b * x + c * x * x, lambda x: b + 2 * c * x


def has_glass(pos, idx):
    """True if the metal part already covers the hole (rear-facing area > half the glass)"""
    t = pos[idx.reshape(-1, 3)]
    c = t.mean(1)
    m = (np.abs(c[:, 0]) > 0.46) & (np.abs(c[:, 0]) < 0.62) & (c[:, 1] > 0.705) & (c[:, 1] < 0.742) & (c[:, 2] > 0.7) & (c[:, 2] < 0.82)
    if not m.any():
        return False
    fn = np.cross(t[m, 1] - t[m, 0], t[m, 2] - t[m, 0])
    area = 0.5 * np.linalg.norm(fn, axis=1)
    return area.sum() > 0.5 * (X1 - X0) * (Y1 - Y0) * 2  # both sides


def panel(cols, zf, dzf, side):
    """vertices (pos, nrm) and triangles of one side's glass; cols = columns along x (chamfer columns added)"""
    xs = [X0, X0 + CH] + list(np.linspace(X0 + CH, X1 - CH, cols + 1)[1:-1]) + [X1 - CH, X1]
    P, N, T = [], [], []
    for i, x in enumerate(xs):
        ch = CH if i in (0, len(xs) - 1) else 0.0
        z, dz = zf(x), dzf(x)
        n = np.array([dz, 0.0, -1.0]); n /= np.linalg.norm(n)       # facing back (and in, towards the driver)
        p = np.array([x, 0.0, z]) - n * RECESS
        for y in (Y0 + ch, Y1 - ch):
            P.append([side * p[0], y, p[2]]); N.append([side * n[0], 0.0, n[2]])
    for i in range(len(xs) - 1):
        a, b, c, d = 2 * i, 2 * i + 1, 2 * i + 2, 2 * i + 3   # a bottom, b top at column i; c, d at i + 1
        T += [(a, b, c), (b, d, c)]
    P, N, T = np.array(P, np.float32), np.array(N, np.float32), np.array(T, np.int32)
    # same winding as the model: the cross product of the edges points along the face normal (out of the glass)
    tri = P[T]
    fn = np.cross(tri[:, 1] - tri[:, 0], tri[:, 2] - tri[:, 0])
    flip = (fn * N[T[:, 0]]).sum(1) < 0
    T[flip] = T[flip][:, [0, 2, 1]]
    return P, N, T


def patch(fname, cols):
    path = os.path.join(ROOT, fname)
    magic, parts = read(path)
    metal = next(p for p in parts if p["mid"] == 3 and p["name"] == b"metal")
    if has_glass(metal["pos"], metal["idx"]):
        print(fname, "already has the mirror glass: skipped")
        return
    zf, dzf = back_face_z()
    # colour of the new vertices: the model's own glass slivers at the pod ends (AO in R and B, part data in G / A)
    col = None
    if metal["col"] is not None:
        p = metal["pos"]
        g = (np.abs(p[:, 0]) > 0.45) & (np.abs(p[:, 0]) < 0.64) & (p[:, 1] > 0.70) & (p[:, 1] < 0.75) & (p[:, 2] > 0.72) & (p[:, 2] < 0.81)
        col = np.median(metal["col"][g], axis=0).astype(np.uint8) if g.any() else np.array([235, 0, 235, 255], np.uint8)
    added = 0
    for side in (1.0, -1.0):
        P, N, T = panel(cols, zf, dzf, side)
        base = len(metal["pos"])
        metal["pos"] = np.vstack([metal["pos"], P])
        metal["nrm"] = np.vstack([metal["nrm"], N])
        if metal["col"] is not None:
            metal["col"] = np.vstack([metal["col"], np.tile(col, (len(P), 1))])
        metal["idx"] = np.concatenate([metal["idx"], (T + base).ravel()])
        added += len(T)
    write(path, magic, parts)
    print(fname, "+%d triangles (mirror glass), vertex colour %s" % (added, None if col is None else col.tolist()))


if __name__ == "__main__":
    patch("car.bytes", 6)      # 8 columns incl. chamfers -> 16 triangles a side
    patch("car_lod.bytes", 2)  # 4 columns -> 8 triangles a side
    sys.exit(0)
