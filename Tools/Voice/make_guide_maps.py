#!/usr/bin/env python3
"""make_guide_maps.py - the track guide's real top-down maps (Adi, Dec 17: "the race track ... from the top, high
quality, zoom in and out, realistic lighting").

Renders each circuit straight down from a WebGL shot build in the Tracks lane's bake mode (tile=x,z,size bake=1: full
detail, the cars, sky and skyline hidden, the land's edge faded to black), then packs it as a small image pyramid of
1024 px JPEG tiles, keeping only tiles near the road, into Assets/Resources/GuideMap/<id>.bytes (MenuGuideMap.cs reads
it, loading only the tiles on screen).

  python3 Tools/Voice/make_guide_maps.py --build <F2Racing-WebGL.zip> [--tracks monaco,spa] [--workers 2]
  python3 Tools/Voice/make_guide_maps.py --pack-only            # re-pack from the cached renders

File: "GMP2", cx, cz, size (float32: the square's centre and side, world m, +x right +z up), levels (int32), each
level's n (int32: n x n tiles of 1024 px; 1, 2, 4 ... and the sharpest), then per level n*n int32 tile lengths (0 = not
kept, row 0 the top), then all the JPEG bytes in that order.
"""
import argparse, io, json, os, struct, subprocess, sys
from concurrent.futures import ThreadPoolExecutor

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
CACHE = os.path.expanduser("~/.cache/f2racing-maps")
TILE = 1024
SHOT = 4096          # the largest frame the shot build renders (8192 runs out of memory)
RENDER_DENSITY = 2.6 # px per m rendered (the renders are cached; packs can be made less sharp from them)
DENSITY = 2.1        # px per m at the sharpest level (app size: each 1 px/m more is ~+60 %; a turn's view is ~140 m tall)
MARGIN = 500         # m added round the lap's bounding box
KEEP = 90           # m: a tile is kept when the road passes within this of it (a turn view is ~140 m tall)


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


def square(box):
    cx, cz, w, h = box
    s = max(w, h) + MARGIN
    s = float(int((s + 9) // 10) * 10)
    return cx, cz, s


def shots_for(cx, cz, s):
    """(name, x, z, size, px) of the renders for one circuit, and the full image's side in px"""
    n = max(1, -(-int(s * RENDER_DENSITY) // TILE))
    px = n * TILE
    if px <= SHOT:
        return [("a", cx, cz, s, px)], px
    q = s / 4
    h = px // 2
    return [("tl", cx - q, cz + q, s / 2, h), ("tr", cx + q, cz + q, s / 2, h),
            ("bl", cx - q, cz - q, s / 2, h), ("br", cx + q, cz - q, s / 2, h)], px


def render(build, cid, name, x, z, size, px):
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


def full_image(cid, parts, px):
    from PIL import Image
    if len(parts) == 1:
        return Image.open(parts[0]).convert("RGB")
    im = Image.new("RGB", (px, px))
    for (i, p) in enumerate(parts):
        t = Image.open(p).convert("RGB")
        im.paste(t, ((i % 2) * (px // 2), (i // 2) * (px // 2)))
    return im


def sharp_near_road(sharp, soft, cx, cz, s, pts):
    from PIL import Image, ImageDraw, ImageFilter
    res = sharp.size[0]
    k = res / s
    mask = Image.new("L", (res, res), 0)
    d = ImageDraw.Draw(mask)
    xy = [((p[0] - (cx - s / 2)) * k, ((cz + s / 2) - p[1]) * k) for p in pts]
    w = int(2 * (max(p[2] for p in pts) + KEEP) * k)
    d.line(xy + xy[:1], fill=255, width=w, joint="curve")
    for x, y in xy:
        r = w / 2
        d.ellipse((x - r, y - r, x + r, y + r), fill=255)
    mask = mask.filter(ImageFilter.GaussianBlur(40 * k))
    return Image.composite(sharp, soft, mask)


def pack(cid, cx, cz, s, im, pts):
    from PIL import Image
    want = max(2, round(s * DENSITY / TILE)) * TILE   # (renders made at a higher density are scaled down)
    if im.size[0] > want:
        im = im.resize((want, want), Image.LANCZOS)
    px = im.size[0]
    top = px // TILE
    ns = []
    n = 1
    while n < top:
        if n == 1 or top / n >= 1.7:   # (a level close to the sharpest one is left out: it would cost nearly as much)
            ns.append(n)
        n *= 2
    ns.append(top)
    levels = len(ns)
    head = io.BytesIO()
    head.write(b"GMP2")
    head.write(struct.pack("<fffi", cx, cz, s, levels))
    for n in ns:
        head.write(struct.pack("<i", n))
    data = io.BytesIO()
    lens = []
    kept = total = 0
    for k, n in enumerate(ns):
        res = TILE * n
        lv = im if res == px else im.resize((res, res), Image.LANCZOS)
        if k >= 2:
            # far from the road the sharpest level is only the one below it, enlarged: those parts are seen only when
            # panning off the lap, and the plain blur costs a few bytes instead of a forest's worth of JPEG
            lv = sharp_near_road(lv, im.resize((TILE * ns[k - 1],) * 2, Image.LANCZOS).resize((res, res), Image.BILINEAR), cx, cz, s, pts)
        m = s / n  # m per tile
        for row in range(n):
            for col in range(n):
                x0 = cx - s / 2 + col * m
                z1 = cz + s / 2 - row * m
                keep = k == 0 or any(x0 - KEEP - hw <= p[0] <= x0 + m + KEEP + hw and z1 - m - KEEP - hw <= p[1] <= z1 + KEEP + hw
                                     for p in pts for hw in (p[2],))
                total += 1
                if not keep:
                    lens.append(0)
                    continue
                kept += 1
                b = io.BytesIO()
                lv.crop((col * TILE, row * TILE, (col + 1) * TILE, (row + 1) * TILE)).save(b, "JPEG", quality=85 if k == 0 else 70 if n < top else 64, optimize=True)
                lens.append(len(b.getvalue()))
                data.write(b.getvalue())
    for L in lens:
        head.write(struct.pack("<i", L))
    out_dir = os.path.join(ROOT, "Assets", "Resources", "GuideMap")
    os.makedirs(out_dir, exist_ok=True)
    blob = head.getvalue() + data.getvalue()
    with open(os.path.join(out_dir, cid + ".bytes"), "wb") as f:
        f.write(blob)
    print(f"{cid}: {s:.0f} m, {px} px ({px / s:.1f} px/m), {levels} levels, {kept}/{total} tiles, {len(blob) / 1e6:.2f} MB", flush=True)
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
    ids = [t for t in (a.tracks.split(",") if a.tracks else boxes.keys()) if t]
    jobs = []
    plan = {}
    for cid in ids:
        cx, cz, s = square(boxes[cid])
        parts, px = shots_for(cx, cz, s)
        plan[cid] = (cx, cz, s, parts, px)
        jobs += [(cid,) + p for p in parts]
    if not a.pack_only:
        if not a.build:
            raise SystemExit("--build needed")
        with ThreadPoolExecutor(a.workers) as ex:
            list(ex.map(lambda j: render(a.build, *j), jobs))
    total = 0
    for cid in ids:
        cx, cz, s, parts, px = plan[cid]
        pngs = [render(a.build, cid, *p) for p in parts]
        im = full_image(cid, pngs, px)
        if a.preview:
            os.makedirs(a.preview, exist_ok=True)
            im.resize((2048, 2048)).save(os.path.join(a.preview, cid + ".jpg"), quality=85)
        total += pack(cid, cx, cz, s, im, pts[cid])
    print(f"all: {total / 1e6:.2f} MB")


if __name__ == "__main__":
    main()
