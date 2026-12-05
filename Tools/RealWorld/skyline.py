#!/usr/bin/env python3
"""skyline.py - the far horizon of every circuit, beyond the real terrain -> Assets/Resources/World/<Name>_Sky.bytes

Usage:  python3 -I Tools/RealWorld/skyline.py [Name ...]      (default: all circuits)
        writes Tools/RealWorld/skyline_<Name>.png (panorama check) and Tools/RealWorld/skyline.json (summary)

The game draws the real surroundings out to the terrain grid (track bbox + 2 km, build_world.MARGIN); the far clip
and the fog end there too. Beyond it the real land (Montseny, the Styrian Alps, the Ardennes ...) is drawn by
FarSkyline.cs as one band round the camera whose top edge follows the real horizon computed here.

Per circuit:
  1. centre = centre of the game centreline's bounding box (TrackDump; WorldBuilder uses the same), eye = mean track
     height + 5 m, in the game's vertical frame (game Y = DEM metres above sea + offset, as build_world.py)
  2. georeference: results.json when the circuit's World file is built (exactly that transform), else the same ICP fit
     build_world.py runs (georef.fit; the near-track warp is irrelevant this far out)
  3. 720 rays (every 0.5 degree of game bearing: 0 = +Z, 90 = +X) from D0 (where the drawn terrain grid ends along the
     ray) out to 120 km, steps growing with distance (20 m + 0.6 %); Terrarium DEM at z12 (< 12 km), z10 (< 40 km),
     z9 (beyond), sea clamped to 0 m; Earth curvature with refraction: drop = d^2 / (2 * 6371 km) * 0.87
  4. per ray: the foot (the angle of the land at D0), layer b = the highest angle (far mountains), layer a = the
     highest land in front of the far ridge (up to 0.6 x the nearest far-ridge distance within +-2 degrees: the
     foreground ridge line, mid-distance hills; = layer b when there is none, and runs shorter than 1.5 degrees are
     dropped). Each layer: angle, distance (real km), height above sea, ground slope.

Binary format (little-endian), read by Assets/Scripts/World/FarSkyline.cs (the documentation there is the reference):
  "F2S1", int32 version (1), int32 n (720), int32 layers (2),
  float cx, cz (game x, z the rays start from), eyeY (game Y of the eye), heightOffset (game Y = metres above sea +
  this), northDeg (game bearing of true north), maxKm,
  then n records (game bearing i * 360 / n): float footDeg, d0Km, then per layer (a, b): angleDeg, distKm, heightM, slope
"""
import json
import math
import os
import struct
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import numpy as np  # noqa: E402

import georef  # noqa: E402
import terrain  # noqa: E402
from build_world import CIRCUITS, MARGIN, OUT_DIR, load_track  # noqa: E402

N_AZ = 720
MAX_M = 120000.0          # real metres
EYE_UP = 5.0              # eye above the mean track height
R_EARTH = 6371000.0
REFRACTION = 0.87         # standard refraction: curvature drop x 0.87
NEAR_SPLIT = 0.6          # layer a: the highest land in front of the far ridge, up to this share of its distance
TIERS = ((12000.0, 12), (40000.0, 10), (MAX_M, 9))  # (outer real distance m, Terrarium zoom)
STEP0, STEP_K, K = 20.0, 0.006, 560


def log(*a):
    print(*a, flush=True)


def georef_for(name, cfg, P):
    rp = os.path.join(HERE, "results.json")
    res = json.load(open(rp)) if os.path.exists(rp) else {}
    if name in res and "georef" in res[name]:
        g = res[name]["georef"]
        a = math.radians(g["rot_deg"])
        R = np.array([[math.cos(a), -math.sin(a)], [math.sin(a), math.cos(a)]])
        geo = georef.Georef(g["lon0"], g["lat0"], g["scale"], R, np.array([g["tx"], g["ty"]]), bool(g["mirror"]))
        return geo, res[name].get("terrain", {}).get("offset"), "results.json"
    outline = georef.load_outline(cfg["f1"])
    geo, st, _ = georef.fit(P, outline, warp=False)
    return geo, None, "ICP fit RMS %.2f m, scale %.4f, rot %.2f, mirror %s" % (st["rms"], st["scale"], st["rot_deg"], st["mirror"])


def grid_rect(name, P):
    """The drawn terrain grid (x0, z0, x1, z1): the World file's TERR section when built, else bbox +- MARGIN."""
    p = os.path.join(OUT_DIR, name + ".bytes")
    if os.path.exists(p):
        d = open(p, "rb").read()
        if d[:4] == b"F2W1":
            n = struct.unpack_from("<i", d, 8)[0]
            o = 12
            for _ in range(n):
                tag, ln = d[o:o + 4], struct.unpack_from("<i", d, o + 4)[0]
                if tag == b"TERR":
                    nx, nz, x0, z0, cell = struct.unpack_from("<iifff", d, o + 8)
                    return (x0, z0, x0 + (nx - 1) * cell, z0 + (nz - 1) * cell), "TERR"
                o += 8 + ln
    x0, z0 = P.min(0) - MARGIN
    x1, z1 = P.max(0) + MARGIN
    return (x0, z0, x1, z1), "bbox+%.0f" % MARGIN


class Dems:
    def __init__(self, lon, lat):
        self.t = []
        for rad, z in TIERS:
            dlat = rad * 1.03 / 111320.0
            dlon = rad * 1.03 / (111320.0 * math.cos(math.radians(lat)))
            self.t.append((rad, terrain.Dem((lon - dlon, lat - dlat, lon + dlon, lat + dlat), z=z)))

    def sample(self, lon, lat, dist):
        h = np.zeros(len(lon))
        lo = -1.0
        for rad, dem in self.t:
            m = (dist > lo) & (dist <= rad)
            if m.any():
                h[m] = dem.sample(lon[m], lat[m])
            lo = rad
        return np.maximum(h, 0.0)  # the sea surface (Terrarium has the sea bed)


def ridges(th, rr, split):
    """th: angle profile along one ray (valid part), rr: its distances. Returns (kA, kB): kB = the highest angle (the
    far ridge), kA = the highest land in front of it, up to `split` (the foreground ridge line seen
    against the far mountains: a local maximum of the profile, but the highest of the near ones rather than the very
    nearest, which flickered from one small bump to another between neighbouring bearings). kA = kB when there is no
    such ridge: nothing in front stands 0.05 degree above the foot, or it is within 0.1 degree of the far ridge."""
    kB = int(np.argmax(th))
    m = rr <= split
    m[0] = False  # (the land at the grid edge is the real terrain's own skyline)
    if not m.any():
        return kB, kB
    k = int(np.argmax(np.where(m, th, -np.inf)))
    if th[k] - th[0] < 0.05 or th[kB] - th[k] < 0.1:
        return kB, kB
    return k, kB


def build(name, cfg):
    log("== %s" % name)
    trk, meta = load_track(cfg["id"])
    P, H = trk[:, :2], trk[:, 2]
    geo, offset, how = georef_for(name, cfg, P)
    log("  georef: " + how)
    bb0, bb1 = P.min(0), P.max(0)
    cx, cz = (bb0 + bb1) / 2
    (gx0, gz0, gx1, gz1), rect_src = grid_rect(name, P)
    lonc, latc = geo.game_to_ll(np.array([[cx, cz]]))[0]
    dems = Dems(lonc, latc)
    if offset is None:  # game height = DEM + offset (median along the lap, as build_world.build_terrain)
        llt = geo.game_to_ll(P)
        dt = dems.sample(llt[:, 0], llt[:, 1], np.zeros(len(P)))
        offset = float(np.median(H - dt))
    eye_y = float(H.mean() + EYE_UP)
    eye = eye_y - offset  # metres above sea
    s = geo.s
    az = np.arange(N_AZ) * (2 * math.pi / N_AZ)
    sa, ca = np.sin(az), np.cos(az)
    # D0: where the ray leaves the terrain grid
    with np.errstate(divide="ignore"):
        tx = np.where(sa > 1e-9, (gx1 - cx) / sa, np.where(sa < -1e-9, (gx0 - cx) / sa, np.inf))
        tz = np.where(ca > 1e-9, (gz1 - cz) / ca, np.where(ca < -1e-9, (gz0 - cz) / ca, np.inf))
    d0 = np.minimum(tx, tz)  # game metres
    c = STEP0 / STEP_K
    r = (d0[:, None] + c) * (1.0 + STEP_K) ** np.arange(K)[None, :] - c  # game metres
    rr = r / s  # real metres
    valid = rr <= MAX_M
    X = cx + r * sa[:, None]
    Z = cz + r * ca[:, None]
    ll = geo.game_to_ll(np.column_stack([X.ravel(), Z.ravel()]))
    h = dems.sample(ll[:, 0], ll[:, 1], rr.ravel()).reshape(r.shape)
    happ = h - rr ** 2 / (2 * R_EARTH) * REFRACTION
    th = np.degrees(np.arctan2(happ - eye, rr))
    th[~valid] = -90.0
    rec = np.zeros((N_AZ, 2 + 2 * 4), np.float32)
    kk = np.zeros((N_AZ, 2), int)
    kb = np.argmax(th, axis=1)
    db = rr[np.arange(N_AZ), kb]
    # the near / far split: NEAR_SPLIT x the nearest far ridge within +-2 degrees (where the far ridge flickers between
    # a near and a far mountain, the near one's flank must not become a one-bearing spike of layer a)
    W = 4
    split = NEAR_SPLIT * np.min(np.stack([np.roll(db, j) for j in range(-W, W + 1)]), axis=0)
    for i in range(N_AZ):
        kk[i] = ridges(th[i][valid[i]], rr[i][valid[i]], split[i])
    # layer a: drop runs shorter than 3 bearings (1.5 degrees: a flickering near bump is no ridge line)
    sep = kk[:, 0] != kk[:, 1]
    if sep.any() and not sep.all():
        st = int(np.where(~sep)[0][0])
        run = []
        for q in range(1, N_AZ + 1):
            i = (st + q) % N_AZ
            if sep[i]:
                run.append(i)
            else:
                if 0 < len(run) < 3:
                    kk[run, 0] = kk[run, 1]
                run = []
    # ground slope at each ridge point (finite differences over +-150 m in the tier's DEM)
    for L, col in ((0, 2), (1, 6)):
        k = kk[:, L]
        ri = rr[np.arange(N_AZ), k]
        xi, zi = X[np.arange(N_AZ), k], Z[np.arange(N_AZ), k]
        e = 150.0 * s
        pts = np.concatenate([np.column_stack([xi + e, zi]), np.column_stack([xi - e, zi]),
                              np.column_stack([xi, zi + e]), np.column_stack([xi, zi - e])])
        lq = geo.game_to_ll(pts)
        hq = dems.sample(lq[:, 0], lq[:, 1], np.tile(ri, 4)).reshape(4, N_AZ)
        slope = np.hypot(hq[0] - hq[1], hq[2] - hq[3]) / 300.0
        rec[:, col] = th[np.arange(N_AZ), k]
        rec[:, col + 1] = ri / 1000.0
        rec[:, col + 2] = h[np.arange(N_AZ), k]
        rec[:, col + 3] = slope
    rec[:, 0] = th[:, 0]
    rec[:, 1] = rr[:, 0] / 1000.0
    # true north as a game bearing; the true bearing of every ray (for the preview: handles a mirrored frame)
    pn = geo.ll_to_game(np.array([lonc]), np.array([latc + 0.02]))[0]
    north = math.degrees(math.atan2(pn[0] - cx, pn[1] - cz)) % 360
    l10 = geo.game_to_ll(np.column_stack([cx + 10000 * sa, cz + 10000 * ca]))
    brg = np.degrees(np.arctan2((l10[:, 0] - lonc) * math.cos(math.radians(latc)), l10[:, 1] - latc)) % 360
    path = os.path.join(OUT_DIR, name + "_Sky.bytes")
    with open(path + ".tmp", "wb") as f:
        f.write(b"F2S1" + struct.pack("<iii", 1, N_AZ, 2))
        f.write(struct.pack("<6f", cx, cz, eye_y, offset, north, MAX_M / 1000.0))
        f.write(rec.astype("<f4").tobytes())
    os.replace(path + ".tmp", path)
    info = dict(lon=float(lonc), lat=float(latc), cx=float(cx), cz=float(cz), eye_y=eye_y, eye_asl=eye, offset=offset,
                north_deg=north, rect=rect_src, d0_km=[float(rr[:, 0].min() / 1000), float(rr[:, 0].max() / 1000)], georef=how,
                bytes=os.path.getsize(path))
    # summary: the highest far ridge and the main peaks by sector (true compass)
    jb = int(np.argmax(rec[:, 6]))
    info["max_b"] = dict(deg=float(rec[jb, 6]), brg=float(brg[jb]), km=float(rec[jb, 7]), h=float(rec[jb, 8]))
    sect = {}
    for nm, a0 in (("N", 0), ("NE", 45), ("E", 90), ("SE", 135), ("S", 180), ("SW", 225), ("W", 270), ("NW", 315)):
        m = np.abs(((brg - a0 + 180) % 360) - 180) <= 22.5
        j = np.where(m)[0][np.argmax(rec[m, 6])]
        sect[nm] = "%.1f deg %.0f km %.0f m" % (rec[j, 6], rec[j, 7], rec[j, 8])
    info["sectors"] = sect
    log("  eye %.0f m asl, D0 %.1f-%.1f km (%s), north at game bearing %.1f, %d bytes" % (
        eye, info["d0_km"][0], info["d0_km"][1], rect_src, north, info["bytes"]))
    log("  far ridge max %.2f deg at %.0f (true) %.1f km %.0f m" % (rec[jb, 6], brg[jb], rec[jb, 7], rec[jb, 8]))
    log("  " + ", ".join("%s %s" % kv for kv in sect.items()))
    preview(name, rec, np.degrees(az), brg, cfg["id"], eye, os.path.join(HERE, "skyline_%s.png" % name))
    return info


# ------------------------------------------------------------------ preview: profile + a rough render of the band
# colours() mirrors FarSkyline.cs (Colour) and Skyline.shader for the afternoon in the dry, before the colour grade;
# keep the constants in step when tuning.

def _lin(c):
    c = np.asarray(c, float)
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def _srgb(c):
    c = np.clip(c, 0, 1)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - 0.055)


DRY = ("monaco", "catalunya", "austin")
FOG_REF = _lin([0.62, 0.76, 0.90])
ROWS = 6
FEATHER, BASE_BELOW = 0.06, 1.5
FADE = (0.0, 0.0, 0.0, 0.3, 1.0, 1.0)


def _ss(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def _hash(x, s):
    m = 0xFFFFFFFF
    h = (x * 374761393 + s * 668265263) & m
    h = ((h ^ (h >> 13)) * 1274126177) & m
    return (h ^ (h >> 16)) / 4294967296.0


def _noise(deg, s):
    """FarSkyline.Noise: slow periodic value noise round the ring, -1..1 (cells of 24, 12, 6 degrees)."""
    out = []
    for dg in np.atleast_1d(deg):
        tot, amp, norm, cells = 0.0, 1.0, 0.0, 15
        for o in range(3):
            u = dg / 360.0 * cells
            i = math.floor(u)
            f = u - i
            f = f * f * (3 - 2 * f)
            i0 = ((i % cells) + cells) % cells
            i1 = (i0 + 1) % cells
            a, b = _hash(i0, s + o * 31), _hash(i1, s + o * 31)
            tot += amp * (a + (b - a) * f)
            norm += amp
            amp *= 0.5
            cells *= 2
        out.append(tot / norm * 2 - 1)
    return np.array(out)


def _smooth_log(v, ok, w=6):
    n = len(v)
    src = np.log(np.maximum(v, 0.01))
    out = v.copy()
    for i in range(n):
        if not ok[i]:
            continue
        s_ = wt_ = 0.0
        for j in range(-w, w + 1):
            q = (i + j) % n
            if ok[q]:
                wt = w + 1 - abs(j)
                s_ += src[q] * wt
                wt_ += wt
        out[i] = math.exp(s_ / wt_)
    return out


def colours(gid, rec, eye_asl, sun_brg=145.0, sun_k=0.18):
    """FarSkyline.Build's colour part: per layer (0 = a, 1 = b) crest / body multipliers (vs FOG_REF), haze distance
    (km, smoothed), and whether the layer is drawn on that bearing."""
    n = len(rec)
    dry = gid in DRY
    forest = _lin([0.36, 0.38, 0.29]) if dry else _lin([0.20, 0.27, 0.19])
    farm = _lin([0.50, 0.46, 0.36]) if dry else _lin([0.33, 0.36, 0.24])
    rock = _lin([0.62, 0.60, 0.55]) if dry else _lin([0.50, 0.48, 0.45])
    snowV = _lin([0.92, 0.94, 0.97]) / FOG_REF
    treeline = 1400.0 if dry else 1850.0
    brg = np.arange(n) * 360.0 / n
    same = np.all(rec[:, 2:6] == rec[:, 6:10], axis=1)
    out = []
    for L in range(2):
        c0 = 2 + 4 * L
        h, dist, slp = rec[:, c0 + 2], rec[:, c0 + 1], rec[:, c0 + 3]
        ok = np.ones(n, bool) if L == 1 else ~same
        n1, n2, n3 = _noise(brg, 1 + L), _noise(brg, 7 + L), _noise(brg, 13 + L)
        rk = np.maximum(_ss(treeline - 250, treeline + 350, h), 0.6 * _ss(0.55, 1.0, slp))
        rk = np.clip(rk + 0.15 * n2, 0, 1)
        low = (1 - _ss(250, 600, h)) * (0.5 + 0.3 * n3)
        S = forest[None] + (farm - forest)[None] * low[:, None]
        S = S + (rock[None] - S) * rk[:, None]
        S = S * (1 + 0.12 * n1)[:, None]
        S = S * (1 - sun_k * np.cos(np.radians(brg - sun_brg)))[:, None]
        sn = _ss(2300, 3000, h) * np.clip(0.6 + 0.4 * n3, 0, 1)
        V = S / FOG_REF
        cr = V + (1 - V) * 0.22
        cr = cr + (snowV - cr) * sn[:, None]
        bo = V + (snowV - V) * (0.55 * sn)[:, None]
        dh = np.maximum(h - eye_asl, 1.0)
        f = np.where(dh > 1.01, 1500.0 / dh * (1 - np.exp(-dh / 1500.0)), 1.0)
        hz = _smooth_log(np.maximum(dist * f, 0.1), ok)
        out.append((cr, bo, hz, ok))
    return out


def shade(mult, hz, fade, fog_end=1900.0, fog=FOG_REF, tint=1.0):
    """Skyline.shader's vertex colour (before the grade)."""
    q = np.maximum(hz, 3.0) / (max(fog_end, 200.0) * 0.001 * 8.0)
    clear = 0.75 / (1 + q * q) * np.clip(1 - fade, 0, 1)
    return fog * (1 + (mult * tint - 1) * clear[..., None])


def preview(name, rec, gbrg, brg, gid, eye_asl, out):
    import matplotlib
    matplotlib.use("Agg")
    import matplotlib.pyplot as plt
    o = np.argsort(brg)
    b = brg[o]
    foot, aA, dA, aB, dB, hB = rec[o, 0], rec[o, 2], rec[o, 3], rec[o, 6], rec[o, 7], rec[o, 8]
    fig, ax = plt.subplots(2, 1, figsize=(16, 7.5), gridspec_kw=dict(height_ratios=[3, 1.6]))
    a = ax[0]
    a.fill_between(b, foot, aB, color="#9fb3c8", lw=0, label="b: highest (far mountains)")
    sepA = ~np.all(rec[o, 2:6] == rec[o, 6:10], axis=1)
    a.fill_between(b, foot, np.where(sepA, aA, foot), color="#4f6f6a", lw=0, label="a: foreground ridge (mid-distance hills)")
    a.plot(b, foot, color="#8d6e63", lw=0.8, label="foot (land at the edge of the terrain grid)")
    sc = a.scatter(b, aB, c=dB, s=2, cmap="viridis", vmin=0, vmax=100, zorder=3)
    snow = hB > 2000
    if snow.any():
        a.scatter(b[snow], aB[snow] + 0.05, c="w", edgecolors="k", linewidths=0.2, s=4, zorder=4, label="b above 2000 m")
    plt.colorbar(sc, ax=a, pad=0.01, label="b distance (km)")
    a.axhline(0, color="k", lw=0.5)
    a.set_ylim(min(-1.0, float(foot.min()) - 0.2), max(1.0, float(aB.max()) * 1.15 + 0.3))
    a.set_xlim(0, 360)
    ticks = np.arange(0, 361, 22.5)
    lab = ["N", "NNE", "NE", "ENE", "E", "ESE", "SE", "SSE", "S", "SSW", "SW", "WSW", "W", "WNW", "NW", "NNW", "N"]
    a.set_xticks(ticks)
    a.set_xticklabels(lab)
    a.set_ylabel("elevation angle (deg)")
    a.set_title("%s: horizon beyond the terrain grid (true bearing; eye = mean track height + 5 m)" % name)
    a.legend(loc="upper right", fontsize=7)
    a.grid(alpha=0.3)
    # rough render (afternoon, dry): the band's rows as FarSkyline.cs lays them out, coloured as Skyline.shader
    W, Hh = 1440, 170
    lo, hi = min(-1.0, float(foot.min()) - 0.3), max(2.0, float(aB.max()) + 1.0)
    ys = np.linspace(hi, lo, Hh)
    fog = FOG_REF
    sky = _lin(np.array([0.45, 0.62, 0.92]))
    img = np.zeros((Hh, W, 3))
    for yi, yv in enumerate(ys):  # the cloud dome's haze band (Clouds.shader)
        hs = math.sin(math.radians(yv))
        hz = max(1 - hs / 0.2, 0) ** 2 * 0.75 if hs < 0.2 else 0.0
        hz = max(min(hz, 1.0), min(1.0, max(-hs * 25, 0)))
        img[yi, :] = sky * (1 - hz) + fog * hz
    lay = colours(gid, rec, eye_asl)
    xs = (np.arange(W) + 0.5) * 360.0 / W
    js = np.clip(np.searchsorted(b, xs), 0, len(b) - 1)
    for L in (1, 0):
        cr, bo, hz, ok = lay[L]
        ang = rec[:, 2 + 4 * L]
        for xi in range(W):
            j = o[js[xi]]
            fo, t = rec[j, 0], ang[j]
            if not ok[j] or t - fo < 0.02:
                if L == 1:
                    m = (ys <= fo) & (ys >= min(fo, 0) - BASE_BELOW)
                    img[m, xi] = fog
                continue
            ht = t - fo
            r = [t + FEATHER, t, t - min(0.3, 0.25 * ht), min(fo + 0.5 * ht, t - min(0.3, 0.25 * ht)), fo, min(fo, 0) - BASE_BELOW]
            rows = ROWS if L == 1 else ROWS - 1
            m = (ys <= r[0]) & (ys >= r[rows - 1])
            y = ys[m]
            xp = -np.array(r[:rows])
            fade = np.interp(-y, xp, FADE[:rows])
            relief = 0.35 + 0.65 * float(_ss(0.1, 1.0, ht))
            fade = 1 - (1 - fade) * relief
            alpha = np.interp(-y, xp, [0.0] + [1.0] * (rows - 1))
            wcr = np.interp(-y, xp, [1.0, 1.0] + [0.0] * (rows - 2))
            mult = cr[j][None] * wcr[:, None] + bo[j][None] * (1 - wcr[:, None])
            c = shade(mult, np.full(len(y), hz[j]), fade)
            img[m, xi] = img[m, xi] * (1 - alpha[:, None]) + c * alpha[:, None]
    ax[1].imshow(_srgb(img), aspect="auto", extent=(0, 360, lo, hi), interpolation="bilinear")
    ax[1].set_xticks(ticks)
    ax[1].set_xticklabels(lab)
    ax[1].set_ylabel("deg")
    ax[1].set_title("rough look (afternoon, dry, before the colour grade; vertical scale stretched)", fontsize=9)
    fig.tight_layout()
    fig.savefig(out, dpi=90)
    plt.close(fig)


def main():
    names = [a for a in sys.argv[1:] if not a.startswith("--")] or list(CIRCUITS)
    sp = os.path.join(HERE, "skyline.json")
    summ = json.load(open(sp)) if os.path.exists(sp) else {}
    for n in names:
        summ[n] = build(n, CIRCUITS[n])
        json.dump(summ, open(sp, "w"), indent=1, default=float)


if __name__ == "__main__":
    main()
