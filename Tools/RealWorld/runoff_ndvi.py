#!/usr/bin/env python3
"""runoff_ndvi.py - where the ground beside a circuit is paved, from Sentinel-2 (10 m), for Runoffs.cs.

Samples Sentinel-2 L2A red (B04) and near-infrared (B08) 4 m and 8 m beyond the track edge, both sides, along the
game's own centreline (TrackDump CSV), mapped to lon/lat with the circuit's georef (results.json). NDVI < 0.10 =
bare / paved (tarmac run-off, concrete, pit lane), above = grass. Prints the paved runs per side (gaps < 20 m
closed, runs < 30 m dropped) in metres along the lap: the starting point for a circuit's zones in
Assets/Scripts/Physics/Runoffs.cs. Check each zone against satellite imagery (pit lane and straights' service roads
show up too) and pick the paint from it by eye.

  cd Tools/RealWorld/TrackDump && dotnet run -c Release -- /tmp/td        # the game's centrelines
  python3 -I Tools/RealWorld/runoff_ndvi.py redhill Redhill \
      https://sentinel-cogs.s3.us-west-2.amazonaws.com/sentinel-s2-l2a-cogs/14/R/PU/2025/7/S2A_14RPU_20250716_0_L2A

Args: circuit id (CSV name), results.json key, scene folder of a clear-sky L2A scene (Earth Search COGs; pick one
with no cloud over the circuit). Needs rasterio, pyproj, numpy. Data: Copernicus Sentinel data (free, open licence;
"Contains modified Copernicus Sentinel data").
"""
import json
import os
import sys

import numpy as np
import rasterio
from pyproj import Transformer
from rasterio.warp import transform_bounds
from rasterio.windows import from_bounds

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import georef  # noqa: E402

cid, key, scene = sys.argv[1], sys.argv[2], sys.argv[3].rstrip("/")
csv = sys.argv[4] if len(sys.argv) > 4 else "/tmp/td/%s.csv" % cid
head = open(csv).readline()
ds = float(head.split("ds=")[1].split()[0])
c = np.loadtxt(csv, delimiter=",", skiprows=2)
xy, hw, N = c[:, :2], c[:, 3], len(c)
g = json.load(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "results.json")))[key]["georef"]
th = np.radians(g["rot_deg"])
G = georef.Georef(g["lon0"], g["lat0"], g["scale"], np.array([[np.cos(th), -np.sin(th)], [np.sin(th), np.cos(th)]]),
                  np.array([g["tx"], g["ty"]]), g["mirror"])
ll = G.game_to_ll(xy)
box = (ll[:, 0].min() - 0.002, ll[:, 1].min() - 0.002, ll[:, 0].max() + 0.002, ll[:, 1].max() + 0.002)

bands = {}
with rasterio.Env(GDAL_DISABLE_READDIR_ON_OPEN="EMPTY_DIR", CPL_VSIL_CURL_ALLOWED_EXTENSIONS=".tif"):
    for b in ("B04", "B08"):
        with rasterio.open("/vsicurl/%s/%s.tif" % (scene, b)) as src:
            w = from_bounds(*transform_bounds("EPSG:4326", src.crs, *box), transform=src.transform)
            w = w.round_offsets().round_lengths()
            bands[b] = src.read(1, window=w).astype(float)
            T, crs = src.window_transform(w), src.crs
tr = Transformer.from_crs("EPSG:4326", crs, always_xy=True)
t = np.gradient(xy, axis=0)
t /= np.linalg.norm(t, axis=1)[:, None]
nrm = np.stack([-t[:, 1], t[:, 0]], 1)  # left normal


def sample(a, pts):
    lon_lat = G.game_to_ll(pts)
    X, Y = tr.transform(lon_lat[:, 0], lon_lat[:, 1])
    col, row = ~T * (np.asarray(X), np.asarray(Y))
    r0, c0 = np.floor(row - 0.5).astype(int), np.floor(col - 0.5).astype(int)
    fr, fc = row - 0.5 - r0, col - 0.5 - c0
    r0, c0 = np.clip(r0, 0, a.shape[0] - 2), np.clip(c0, 0, a.shape[1] - 2)
    return (a[r0, c0] * (1 - fr) * (1 - fc) + a[r0 + 1, c0] * fr * (1 - fc) + a[r0, c0 + 1] * (1 - fr) * fc
            + a[r0 + 1, c0 + 1] * fr * fc)


for name, sg in (("L", 1), ("R", -1)):
    nd = 0
    for d in (4.0, 8.0):
        p = xy + nrm * sg * (hw + d)[:, None]
        r, n = sample(bands["B04"], p), sample(bands["B08"], p)
        nd = nd + (n - r) / (n + r + 1e-6) / 2
    hard = nd < 0.10
    runs, i = [], 0
    while i < N:
        if hard[i]:
            j = i
            while j < N and hard[j]:
                j += 1
            if runs and (i - runs[-1][1]) * ds < 20:
                runs[-1][1] = j
            else:
                runs.append([i, j])
            i = j
        else:
            i += 1
    runs = [r for r in runs if (r[1] - r[0]) * ds >= 30]
    print(name, " ".join("%d-%d" % (round(a * ds), round(b * ds)) for a, b in runs))
