#!/usr/bin/env python3
"""Tools/PerfAudit/lowend.py - the low-end phone profile check for UI work (standing rule, Adi Dec 13: premium UI, but
performance is never compromised; every UI test build is measured here before it merges).

Profile: the WebGL build at Low graphics, 1280x576, with the page's CPU slowed x4 (Chrome's CPU throttling; checked:
the game's own CPU time rises x4.3), so the script and UI times are about what a low-end phone CPU spends. It opens
the menu pages (DebugShots menu=...) and a race with the HUD (Monza, 21 rivals) with stats=1, and reads the PERF_STATS
lines (PerfStats.cs): UI time (the game's OnGUI: menus or race HUD), scripts' Update, draw calls, texture / mesh
memory, the managed heap, the GC count and the managed bytes allocated a frame (statsovl=0: the stats overlay is
not drawn, because its own long text makes ~30-110 KB of garbage a frame and would hide the game's own). The GPU frame rate is not measurable here (software GPU); draws and
memory are exact, the times vary by a few tenths of a ms between runs (run twice, or use --runs 2).

  python3 Tools/PerfAudit/lowend.py --build /path/web.zip --out /tmp/le                 # table
  python3 Tools/PerfAudit/lowend.py --build new.zip --out /tmp/le --base /tmp/le0/lowend.json   # + change vs a baseline
"""
import argparse, json, os, re, subprocess, sys

HERE = os.path.dirname(os.path.abspath(__file__))
SHOOT = os.path.join(HERE, "..", "Shots", "shoot.py")
RUNS = [  # name, extra shoot.py arguments
    ("Home", ["--param", "menu=home"]),
    ("Driver page", ["--param", "menu=driver"]),
    ("Career hub", ["--param", "menu=season", "sub=hub"]),
    ("Multiplayer hub", ["--param", "menu=mp", "mpscreen=hub"]),
    ("Challenges", ["--param", "menu=challenges"]),                      # (builds with the Challenges page)
    ("Driver card", ["--param", "menu=card"]),                           # (builds with the driver card page)
    ("Players search", ["--param", "menu=mp", "mpscreen=players"]),      # (builds with the Players page)
    ("Friends", ["--param", "menu=mp", "mpscreen=friends"]),
    ("Race + HUD", ["--track", "Monza", "--cars", "21", "--s", "300,1450", "--cam", "chase", "--param", "hud=1"]),
]
NUM = {"ui": r"ongui=[\d.]+(?: physics=[\d.]+)? hud=([\d.]+)", "scripts": r"update=([\d.]+)", "draws": r"gpu draws=(\d+)", "setpass": r"setpass=(\d+)",
       "tex": r"tex=([\d.]+)MB", "mesh": r"mesh=([\d.]+)MB", "heap": r"heap=([\d.]+)", "gcs": r"gcs=(\d+)", "alloc": r"alloc=(\d+)B/f"}

def run(args, name, extra, k, build=None, tag=""):
    build = build or args.build
    out = os.path.join(args.out, f"{tag}{re.sub(r'[^a-z0-9]+', '_', name.lower())}_{k}")
    cmd = [sys.executable, "-I", SHOOT, "--out", out, "--quality", "Low", "--w", args.size.split("x")[0], "--h", args.size.split("x")[1], "--settle", "8",
           "--cpu-throttle", str(args.throttle), "--param", "stats=1", "statsovl=0"] + extra + (["--build", build] if build else [])
    subprocess.run(cmd, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=1800)
    rows = []
    try:
        for line in open(os.path.join(out, "console.log"), encoding="utf-8", errors="replace"):
            if "PERF_STATS" not in line: continue
            r = {}
            for key, pat in NUM.items():
                m = re.search(pat, line); r[key] = float(m.group(1)) if m else None
            rows.append(r)
    except FileNotFoundError:
        pass
    return rows

def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--build", help="WebGL build zip or folder (default: shoot.py's latest release)")
    ap.add_argument("--out", default="lowend_out")
    ap.add_argument("--throttle", type=float, default=4)
    ap.add_argument("--runs", type=int, default=1, help="passes (times: the median of all windows; draws / memory are exact)")
    ap.add_argument("--base", help="lowend.json of a baseline run: adds the change")
    ap.add_argument("--ab", help="baseline build zip: each screen runs on it and on --build in turn (A, B, A, B...), so the "
                                 "machine's load hits both alike; the change is against it (better than --base for times)")
    ap.add_argument("--only", help="comma list of screen names (e.g. Home,Race + HUD); default all")
    ap.add_argument("--size", default="1280x576", help="screen size WxH (odd sizes: 1024x768, 1680x720)")
    args = ap.parse_args()
    os.makedirs(args.out, exist_ok=True)
    res, resA, raw = {}, {}, {}
    only = set(x.strip() for x in args.only.split(",")) if args.only else None
    def med(got):
        avg = {}
        for key in NUM:
            v = sorted(r[key] for r in got if r.get(key) is not None)
            avg[key] = (v[len(v) // 2] if len(v) % 2 else (v[len(v) // 2 - 1] + v[len(v) // 2]) / 2) if v else None
        return avg
    for name, extra in RUNS:
        if only and name not in only: continue
        got, gotA = [], []
        for k in range(args.runs):
            if args.ab: gotA += run(args, name, extra, k, args.ab, "base_")
            got += run(args, name, extra, k)
        res[name] = med(got); raw[name] = got
        if args.ab: resA[name] = med(gotA); raw["base " + name] = gotA
    json.dump(res, open(os.path.join(args.out, "lowend.json"), "w"), indent=1)
    json.dump(raw, open(os.path.join(args.out, "lowend_raw.json"), "w"), indent=1)
    if args.ab: json.dump(resA, open(os.path.join(args.out, "lowend_base.json"), "w"), indent=1)
    base = resA if args.ab else json.load(open(args.base)) if args.base else {}
    f = lambda v, d=1: "n/a" if v is None else f"{v:.{d}f}"
    def ch(name, key, d=1):
        b = base.get(name, {}).get(key); v = res[name].get(key)
        return "" if b is None or v is None else f" ({v - b:+.{d}f})"
    print(f"Low-end profile: Low graphics, {args.size}, CPU x{args.throttle:g}" + (" (change vs base in brackets)" if base else ""))
    print("| Screen | UI ms | Scripts ms | Draws | Textures MB | Meshes MB | Heap MB | GCs | Alloc B/frame |\n|---|---|---|---|---|---|---|---|---|")
    for name in res:
        r = res[name]
        print(f"| {name} | {f(r['ui'])}{ch(name,'ui')} | {f(r['scripts'])}{ch(name,'scripts')} | {f(r['draws'],0)}{ch(name,'draws',0)} | "
              f"{f(r['tex'])}{ch(name,'tex')} | {f(r['mesh'])}{ch(name,'mesh')} | {f(r['heap'],0)}{ch(name,'heap',0)} | {f(r['gcs'],0)}{ch(name,'gcs',0)} | {f(r['alloc'],0)}{ch(name,'alloc',0)} |")
    print("UI ms: the game's OnGUI (menus or race HUD; the multiplayer screens draw in their own OnGUI: n/a). A 30 fps frame is 33 ms.")

if __name__ == "__main__":
    main()
