#!/usr/bin/env python3
"""Tools/PerfAudit/lowend.py - the low-end phone profile check for UI work (standing rule, Adi Dec 13: premium UI, but
performance is never compromised; every UI test build is measured here before it merges).

Profile: the WebGL build at Low graphics, 1280x576, with the page's CPU slowed x4 (Chrome's CPU throttling; checked:
the game's own CPU time rises x4.3), so the script and UI times are about what a low-end phone CPU spends. It opens
the menu pages (DebugShots menu=...) and a race with the HUD (Parkside, 21 rivals) with stats=1, and reads the PERF_STATS
lines (PerfStats.cs): UI time (the game's OnGUI: menus or race HUD), scripts' Update, draw calls, texture / mesh
memory, the managed heap and the GC count. The GPU frame rate is not measurable here (software GPU); draws and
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
    ("Race + HUD", ["--track", "Parkside", "--cars", "21", "--s", "300,1450,3000", "--cam", "chase", "--param", "hud=1"]),
]
NUM = {"ui": r" hud=([\d.]+)", "scripts": r"update=([\d.]+)", "draws": r"gpu draws=(\d+)", "setpass": r"setpass=(\d+)",
       "tex": r"tex=([\d.]+)MB", "mesh": r"mesh=([\d.]+)MB", "heap": r"heap=([\d.]+)", "gcs": r"gcs=(\d+)"}

def run(args, name, extra, k):
    out = os.path.join(args.out, f"{re.sub(r'[^a-z0-9]+', '_', name.lower())}_{k}")
    cmd = [sys.executable, "-I", SHOOT, "--out", out, "--quality", "Low", "--w", "1280", "--h", "576", "--settle", "8",
           "--cpu-throttle", str(args.throttle), "--param", "stats=1"] + extra + (["--build", args.build] if args.build else [])
    os.makedirs(out, exist_ok=True)
    with open(out + ".log", "w") as lf:  # shoot.py's own output, for when a screen gives no numbers (the cloud build's check)
        subprocess.run(cmd, stdout=lf, stderr=subprocess.STDOUT, timeout=1800)
    rows = []
    try:
        for line in open(os.path.join(out, "console.log"), encoding="utf-8", errors="replace"):
            if "PERF_STATS" not in line: continue
            r = {}
            for key, pat in NUM.items():
                m = re.search(pat, line); r[key] = float(m.group(1)) if m else None
            m = re.search(r"PERF_STATS s=(\d+).*?world drawn=(\d+)", line)
            if m: r["_spot"] = f"s={m.group(1)} draws={r['draws']:.0f} world={m.group(2)} gcs={r['gcs']:.0f}" if r.get("draws") is not None and r.get("gcs") is not None else None
            rows.append(r)
    except FileNotFoundError:
        pass
    return rows

def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--build", help="WebGL build zip or folder (default: shoot.py's latest release)")
    ap.add_argument("--out", default="lowend_out")
    ap.add_argument("--throttle", type=float, default=4)
    ap.add_argument("--runs", type=int, default=1, help="passes, averaged")
    ap.add_argument("--base", help="lowend.json of a baseline run: adds the change")
    args = ap.parse_args()
    os.makedirs(args.out, exist_ok=True)
    res = {}
    for name, extra in RUNS:
        runs = [run(args, name, extra, k) for k in range(args.runs)]
        got = [r for rows in runs for r in rows]
        avg = {}
        for key in NUM:
            v = [r[key] for r in got if r.get(key) is not None]
            avg[key] = sum(v) / len(v) if v else None
        # collections between the second and the last sample of one run (the race: s=1450 to s=3000): garbage made while
        # driving, apart from the load's (gcs counts from the app's start; the load's last collection can still land
        # after s=300, so the first sample is left out of it: Parkside lane, Dec 18, main measured 0, 1, 1 from s=300)
        d = [rows[-1]["gcs"] - rows[1]["gcs"] for rows in runs if len(rows) >= 3 and rows[1].get("gcs") is not None and rows[-1].get("gcs") is not None]
        avg["gcdrive"] = max(d) if d else None
        res[name] = avg
        spots = [r["_spot"] for rows in runs for r in rows if r.get("_spot")]
        if len(spots) > 1: print(f"{name} per spot: " + " | ".join(spots))   # (Dec 18: which view costs what)
    json.dump(res, open(os.path.join(args.out, "lowend.json"), "w"), indent=1)
    base = json.load(open(args.base)) if args.base else {}
    f = lambda v, d=1: "n/a" if v is None else f"{v:.{d}f}"
    def ch(name, key, d=1):
        b = base.get(name, {}).get(key); v = res[name].get(key)
        return "" if b is None or v is None else f" ({v - b:+.{d}f})"
    print(f"Low-end profile: Low graphics, 1280x576, CPU x{args.throttle:g}" + (" (change vs base in brackets)" if base else ""))
    print("| Screen | UI ms | Scripts ms | Draws | Textures MB | Meshes MB | Heap MB | GCs |\n|---|---|---|---|---|---|---|---|")
    for name in res:
        r = res[name]
        print(f"| {name} | {f(r['ui'])}{ch(name,'ui')} | {f(r['scripts'])}{ch(name,'scripts')} | {f(r['draws'],0)}{ch(name,'draws',0)} | "
              f"{f(r['tex'])}{ch(name,'tex')} | {f(r['mesh'])}{ch(name,'mesh')} | {f(r['heap'],0)}{ch(name,'heap',0)} | {f(r['gcs'],0)}{ch(name,'gcs',0)} |")
    print("UI ms: the game's OnGUI (menus or race HUD; the multiplayer screens draw in their own OnGUI: n/a). A 30 fps frame is 33 ms.")

if __name__ == "__main__":
    main()
