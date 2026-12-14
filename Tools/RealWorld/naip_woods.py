#!/usr/bin/env python3
"""naip_woods.py - trace the real woods round a US circuit from USDA NAIP aerial photos (public domain).

OpenStreetMap / Overture map only a few of the woods round the Circuit of the Americas: the live oak and cedar belts along
every creek, the copses and the brushy pastures that make the land read dark green and tan from above were open grass in
the game. NAIP (USDA Farm Service Agency, 0.6 m, red / green / blue / near infrared, public domain) shows every one of
them: a tree canopy is green in the near infrared (NDVI) AND darker than the grass round it.

  python3 -I Tools/RealWorld/naip_woods.py Austin            # writes Tools/RealWorld/extra/Austin_woods.geojson
  python3 -I Tools/RealWorld/naip_woods.py Austin --preview  # also /tmp/<Name>_woods_overlay.jpg

Steps: the circuit's terrain region (META georef of Assets/Resources/World/<Name>.bytes) -> lon / lat box -> NAIP
ImageServer exportImage (bands 1-3 and 4, raw values, ~2 m pixels) -> canopy pixels (NDVI > 0.22 and brightness
< 105 of 255) -> canopy density over ~6 m (Gaussian) > 0.42 -> opened / closed / holes filled -> blobs of 0.25 ha and
up -> outlines (lon / lat, 2 m simplified). build_world.py merges the file as forest areas (kind 1) where the map has
grass, farmland or nothing (never over buildings, paving, water, homes or the circuit). Reference data only: the photos
are not shipped, only the traced outlines.
"""
import json
import os
import struct
import sys
import urllib.parse
import urllib.request

import numpy as np
from PIL import Image
from scipy import ndimage as ndi
from skimage import measure
import shapely

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import georef  # noqa: E402

REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
SERVICE = "https://imagery.nationalmap.gov/arcgis/rest/services/USGSNAIPImagery/ImageServer/exportImage"
CREDIT = "USDA Farm Service Agency, National Agriculture Imagery Program (NAIP), via USGS The National Map; public domain"
NDVI_MIN, BRIGHT_MAX, DENS_SIGMA, DENS_MIN, MIN_HA = 0.22, 105.0, 3.0, 0.42, 0.25


def world_meta(name):
    b = open(os.path.join(REPO, "Assets", "Resources", "World", name + ".bytes"), "rb").read()
    ver, n = struct.unpack_from("<ii", b, 4)
    off, secs = 12, {}
    for _ in range(n):
        tag = b[off:off + 4].decode()
        ln = struct.unpack_from("<i", b, off + 4)[0]
        secs[tag] = b[off + 8:off + 8 + ln]
        off += 8 + ln
    nx, nz, x0, z0, cell = struct.unpack_from("<iifff", secs["TERR"], 0)
    meta = dict(l.split("=", 1) for l in secs["META"].decode().splitlines() if "=" in l)
    return (x0, z0, x0 + (nx - 1) * cell, z0 + (nz - 1) * cell), meta


def geo_of(meta):
    rot = np.radians(float(meta["rot_deg"]))
    R = np.array([[np.cos(rot), -np.sin(rot)], [np.sin(rot), np.cos(rot)]])
    return georef.Georef(float(meta["lon0"]), float(meta["lat0"]), float(meta["scale"]), R,
                         np.array([float(meta["tx"]), float(meta["ty"])]), meta.get("mirror", "0") == "1")


def export(box, size, bands):
    q = dict(bbox="%.6f,%.6f,%.6f,%.6f" % box, bboxSR=4326, imageSR=4326, size="%d,%d" % size, format="tiff",
             pixelType="U8", bandIds=bands, renderingRule=json.dumps({"rasterFunction": "None"}),
             interpolation="RSP_BilinearInterpolation", f="json")
    info = json.load(urllib.request.urlopen(SERVICE + "?" + urllib.parse.urlencode(q), timeout=120))
    data = urllib.request.urlopen(info["href"], timeout=300).read()
    path = "/tmp/naip_%s.tif" % bands.replace(",", "")
    open(path, "wb").write(data)
    e = info["extent"]
    return np.array(Image.open(path)).astype(float), (e["xmin"], e["ymin"], e["xmax"], e["ymax"])


def main():
    name = [a for a in sys.argv[1:] if not a.startswith("--")][0]
    region, meta = world_meta(name)
    geo = geo_of(meta)
    x0, z0, x1, z1 = region
    ll = geo.game_to_ll(np.array([[x0, z0], [x1, z0], [x1, z1], [x0, z1]], float))
    box = (ll[:, 0].min() - 0.0005, ll[:, 1].min() - 0.0005, ll[:, 0].max() + 0.0005, ll[:, 1].max() + 0.0005)
    # ~2 m pixels (the service gives at most 4000 x 4000)
    w_m = (box[2] - box[0]) * 111320 * np.cos(np.radians(box[1])); h_m = (box[3] - box[1]) * 110570
    size = (min(4000, int(w_m / 2)), min(4000, int(h_m / 2)))
    rgb, ext = export(box, size, "0,1,2")
    nir, ext2 = export(box, size, "3")
    assert np.allclose(ext, ext2), (ext, ext2)
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    ndvi = (nir - r) / (nir + r + 1e-6)
    canopy = (ndvi > NDVI_MIN) & ((r + g + b) / 3 < BRIGHT_MAX)
    m = ndi.gaussian_filter(canopy.astype(float), DENS_SIGMA) > DENS_MIN
    m = ndi.binary_fill_holes(ndi.binary_closing(ndi.binary_opening(m, iterations=2), iterations=3))
    H, W = m.shape
    px = (ext[2] - ext[0]) / W * 111320 * np.cos(np.radians(ext[1])); py = (ext[3] - ext[1]) / H * 110570
    lab, n = ndi.label(m)
    sizes = ndi.sum(m, lab, range(1, n + 1)) * px * py
    keep = np.zeros(n + 1, bool); keep[1:] = sizes >= MIN_HA * 1e4
    m = keep[lab]
    feats = []
    for c in measure.find_contours(np.pad(m, 1).astype(float), 0.5):
        rows, cols = c[:, 0] - 1, c[:, 1] - 1
        lon = ext[0] + (cols + 0.5) / W * (ext[2] - ext[0]); lat = ext[3] - (rows + 0.5) / H * (ext[3] - ext[1])
        gxy = geo.ll_to_game(lon, lat)
        p = shapely.Polygon(gxy).buffer(0)
        if p.is_empty or p.area < MIN_HA * 1e4:
            continue
        p = shapely.simplify(p, 2.0)
        for q in shapely.get_parts(p):
            if q.geom_type != "Polygon" or q.area < MIN_HA * 1e4:
                continue
            xy = np.asarray(q.exterior.coords)
            back = geo.game_to_ll(xy)
            feats.append({"type": "Feature", "properties": {"kind": "forest", "ha": round(q.area / 1e4, 2)},
                          "geometry": {"type": "Polygon", "coordinates": [[[round(a, 7), round(b, 7)] for a, b in back]]}})
    out = {"type": "FeatureCollection",
           "properties": {"circuit": name, "source": CREDIT, "method": __doc__.split("\n\n")[2].replace("\n", " "),
                          "box": box, "ndvi_min": NDVI_MIN, "bright_max": BRIGHT_MAX, "dens_sigma_px": DENS_SIGMA,
                          "dens_min": DENS_MIN, "min_ha": MIN_HA},
           "features": feats}
    os.makedirs(os.path.join(HERE, "extra"), exist_ok=True)
    path = os.path.join(HERE, "extra", name + "_woods.geojson")
    json.dump(out, open(path, "w"), separators=(",", ":"))
    tot = sum(f["properties"]["ha"] for f in feats)
    print("%s: %d woods, %.0f ha (%.0f %% of the region), %s (%.0f KB)" % (
        name, len(feats), tot, 100 * tot / ((x1 - x0) * (z1 - z0) / 1e4), os.path.relpath(path, REPO), os.path.getsize(path) / 1024))
    if "--preview" in sys.argv:
        ov = rgb.copy(); ov[m] = ov[m] * 0.45 + np.array([255, 0, 255]) * 0.55
        Image.fromarray(ov.astype(np.uint8)).resize((W // 2, H // 2)).save("/tmp/%s_woods_overlay.jpg" % name, quality=85)


if __name__ == "__main__":
    main()
