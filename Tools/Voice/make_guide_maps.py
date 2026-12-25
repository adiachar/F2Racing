#!/usr/bin/env python3
"""make_guide_maps.py - the track guide's real top-down maps (Adi, Dec 17: "the race track ... from the top, high
quality, zoom in and out, realistic lighting").

Renders each circuit straight down from a WebGL shot build in the Tracks lane's bake mode (tile=x,z,size bake=1: full
detail, the cars, sky and skyline hidden, the land's edge faded to black) over a square that covers the whole-lap view
on every panel shape (a tall lap turned on its side), and packs it as one 2048 px JPEG into
Assets/Resources/GuideMap/<id>.bytes (GuideMap.cs). Adi, Dec 18: lighter, one picture per circuit (was a tile pyramid).

  python3 Tools/Voice/make_guide_maps.py --build <F2Racing-WebGL.zip> [--tracks marina,greenwood] [--workers 2]
  python3 Tools/Voice/make_guide_maps.py --pack-only            # re-pack from the cached renders

File: "GMP4", cx, cz, size (float32: the square's centre and side in view coordinates, m), rot (int32: 1 = turned a
quarter clockwise, view (u, v) = (z, -x)), then the JPEG.
"""
import argparse, io, json, os, struct, subprocess, sys
from concurrent.futures import ThreadPoolExecutor

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
CACHE = os.path.expanduser("~/.cache/f2racing-maps")
SHOT = 2048          # the render (px square)
PX = 2048            # the packed picture (px square): one texture while the guide is open, ~16 MB with its mips
QUALITY = 82         # JPEG
EDGE = 300           # m beyond the whole-lap view on its widest panel


def lap_data():
    gl = os.path.join(ROOT, "Tools", "Voice", "GuideLines")
    out = subprocess.run(["dotnet", "run", "-c", "Release", "--", "bbox"], cwd=gl, check=True, capture_output=True, text=True).stdout
    boxes = {}
    for ln in out.splitlines():
        p = ln.split()
        if len(p) == 5:
            boxes[p[0]] = tuple(float(v) for v in p[1:])
    pj = "/tmp/guide_map_pts.json"
    subprocess.run(["dotnet", "run", "-c", "Release", "--", "pts", pj], cwd=gl, check=True, capture_output=True)
    return boxes, json.load(open(pj))


ASPECTS = (1.6, 2.0, 2.3, 2.6)   # the guide's map panel, width / height, from 4:3 tablets to 20:9 phones
FIT = 0.82                       # MenuGuide.ViewFor: the whole lap fills 82 % of the panel


def to_view(x, z, rot):
    # rot 1: the map turned a quarter clockwise (a tall lap laid on its side, to fill the wide panel)
    return (z, -x) if rot else (x, z)


def to_world(u, v, rot):
    return (-v, u) if rot else (u, v)


def plan_track(pts):
    """(rot, u, v, side, view pts): the square in view coordinates that covers the whole-lap view on every panel shape"""
    xs = [p[0] for p in pts]; zs = [p[1] for p in pts]; hw = max(p[2] for p in pts)
    w = max(xs) - min(xs) + 2 * hw; h = max(zs) - min(zs) + 2 * hw
    rot = 1 if h > w * 1.05 else 0
    vp = [to_view(p[0], p[1], rot) + (p[2],) for p in pts]
    us = [p[0] for p in vp]; vs = [p[1] for p in vp]
    u0, u1, v0, v1 = min(us) - hw, max(us) + hw, min(vs) - hw, max(vs) + hw
    bw, bh = u1 - u0, v1 - v0
    W = H = 0.0
    for a in ASPECTS:
        if bw / bh > a: vw = bw / FIT; vh = vw / a
        else: vh = bh / FIT; vw = vh * a
        W = max(W, vw); H = max(H, vh)
    side = float(int((max(W, H) + 2 * EDGE + 9) // 10) * 10)
    return rot, (u0 + u1) / 2, (v0 + v1) / 2, side, vp


def shots_for(cid, rot, uc, vc, side, vp):
    """the one render: the whole square straight down (Adi, Dec 18: the guide lighter, one picture per circuit)"""
    cx, cz = to_world(uc, vc, rot)
    return [("one", cx, cz, side, SHOT, uc, vc)]


def render(build, cid, name, x, z, size, px, *_):
    d = os.path.join(CACHE, cid)
    os.makedirs(d, exist_ok=True)
    png = os.path.join(d, f"{name}_{x:.1f}_{z:.1f}_{size:.0f}_{px}.png")
    if os.path.exists(png):
        return png
    out = f"/tmp/guide_maps/{cid}_{name}"
    for attempt in range(2):
        r = subprocess.run([sys.executable, os.path.join(ROOT, "Tools", "Shots", "shoot.py"), "--build", build, "--out", out,
                            "--track", cid, "--cars", "0", "--cam", "chase", "--s", "300", "--w", str(px), "--h", str(px),
                            "--quality", "Ultra", "--param", f"tile={x:.1f},{z:.1f},{size:.1f}", "bake=1"],
                           capture_output=True, text=True)
        src = os.path.join(out, "shot_00_s300_chase.png")
        if os.path.exists(src):
            os.replace(src, png)
            print(f"  {cid} {name}: rendered", flush=True)
            return png
        print(f"  {cid} {name}: render failed (try {attempt + 1})\n{r.stdout[-800:]}", flush=True)
    raise SystemExit(f"render failed: {cid} {name}")


def full_image(cid, rot, uc, vc, side, jobs, pngs):
    from PIL import Image
    im = Image.open(pngs[0]).convert("RGB")
    im = im.rotate(-90, expand=True) if rot else im   # (a quarter clockwise: north to the right)
    return im.resize((PX, PX), Image.LANCZOS) if im.size[0] != PX else im


def pack(cid, cx, cz, s, im, pts, rot):
    b = io.BytesIO()
    im.save(b, "JPEG", quality=QUALITY, optimize=True, progressive=False)
    blob = b"GMP4" + struct.pack("<fffi", cx, cz, s, rot) + b.getvalue()
    out_dir = os.path.join(ROOT, "Assets", "Resources", "GuideMap")
    os.makedirs(out_dir, exist_ok=True)
    with open(os.path.join(out_dir, cid + ".bytes"), "wb") as f:
        f.write(blob)
    print(f"{cid}: {s:.0f} m{' turned' if rot else ''}, {PX} px ({PX / s:.2f} px/m), {len(blob) / 1e6:.2f} MB", flush=True)
    return len(blob)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--build")
    ap.add_argument("--tracks", default="")
    ap.add_argument("--workers", type=int, default=2)
    ap.add_argument("--pack-only", action="store_true")
    ap.add_argument("--preview", default="", help="also write each full map as a 2048 px JPEG to this folder")
    a = ap.parse_args()
    boxes, pts = lap_data()
    ids = [t for t in (a.tracks.split(",") if a.tracks else boxes.keys()) if t and t not in ("test", "marina")]   # (Dec 18: the Test track and Marina are out of the pickers)
    plan = {}
    jobs = []
    for cid in ids:
        rot, uc, vc, side, vp = plan_track(pts[cid])
        js = shots_for(cid, rot, uc, vc, side, vp)
        plan[cid] = (rot, uc, vc, side, vp, js)
        jobs += [(cid,) + j for j in js]
    print(f"{len(jobs)} renders", flush=True)
    if not a.pack_only:
        if not a.build:
            raise SystemExit("--build needed")
        with ThreadPoolExecutor(a.workers) as ex:
            list(ex.map(lambda j: render(a.build, *j), jobs))
    total = 0
    for cid in ids:
        rot, uc, vc, side, vp, js = plan[cid]
        pngs = [render(a.build, cid, *j) for j in js]
        im = full_image(cid, rot, uc, vc, side, js, pngs)
        if a.preview:
            os.makedirs(a.preview, exist_ok=True)
            im.resize((2048, 2048)).save(os.path.join(a.preview, cid + ".jpg"), quality=85)
        total += pack(cid, uc, vc, side, im, vp, rot)
    print(f"all: {total / 1e6:.2f} MB")


if __name__ == "__main__":
    main()
