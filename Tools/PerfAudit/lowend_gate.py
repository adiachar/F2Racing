#!/usr/bin/env python3
"""Tools/PerfAudit/lowend_gate.py - the cloud build's low-end phone gate (Dec 17, Adi: "nothing may break"; the low-end
check runs inside the build and a failing check blocks it).

Compares a lowend.py result with the baseline (the lowend.json published with the last main build) on the numbers that
are exact on the WebGL profile: draw calls, texture and mesh memory, and the race's garbage collections. A screen that
measured on the baseline but gave no numbers now (a page that broke) fails too. Times (UI ms, scripts ms) vary on a
shared machine, so they are printed, not gated.

An intended cost that Adi has OK'd goes through with "[lowend-ok]" in the head commit's message (the Builds lane writes
it there with the reason). No baseline yet (the first run): passes and says so.

  python3 Tools/PerfAudit/lowend_gate.py new/lowend.json base/lowend.json
"""
import json, os, sys

# per screen: how much more is still noise or rounding (draws: a blinking quad, a chip; memory in MB)
DRAWS_ABS, DRAWS_REL, MB = 4, 0.04, 2.0  # race: 21 cars move differently each run, 211-217 draws on the same code (Dec 18)
GC_DRIVE = 1  # one GC while driving can be the shot tool's own garbage (its memory scan; WebGL collects only between frames, Dec 18)
GC_LOAD = 2  # CI: main's race measured 4, 5, 6 and 6 with the same code (Dec 17); the count includes start-up and load

def main():
    if len(sys.argv) < 2:
        print(__doc__); return 2
    new = json.load(open(sys.argv[1]))
    if len(sys.argv) < 3 or not os.path.exists(sys.argv[2]):
        if (new.get("Race + HUD") or {}).get("draws") is None:
            print("low-end gate: FAIL: the race gave no numbers (it did not start or measure)"); return 1
        print("low-end gate: no baseline yet (first run): PASS, this run becomes the baseline")
        return 0
    base = json.load(open(sys.argv[2]))
    fails = []
    for name, b in base.items():
        n = new.get(name) or {}
        if b.get("draws") is not None and n.get("draws") is None:
            fails.append(f"{name}: no numbers (the page did not open or measure)")
            continue
        if b.get("draws") is not None:
            lim = b["draws"] + max(DRAWS_ABS, b["draws"] * DRAWS_REL)
            if n["draws"] > lim: fails.append(f"{name}: draw calls {b['draws']:.0f} -> {n['draws']:.0f}")
        for k, label in (("tex", "textures"), ("mesh", "meshes")):
            if b.get(k) is not None and n.get(k) is not None and n[k] > b[k] + MB:
                fails.append(f"{name}: {label} {b[k]:.1f} -> {n[k]:.1f} MB")
        # while driving (between the race's samples at s=1450 and s=3000): none more than the baseline, ever (no per-frame garbage)
        if name.startswith("Race") and n.get("gcdrive") is not None and b.get("gcdrive") is not None and n["gcdrive"] > b["gcdrive"] + GC_DRIVE:
            fails.append(f"{name}: {n['gcdrive']:.0f} garbage collections while driving (baseline {b['gcdrive']:.0f}): something allocates every frame")
        # since the app's start (start-up + load): the load's timing moves it by one or two, so GC_LOAD more is noise
        if b.get("gcs") is not None and n.get("gcs") is not None and n["gcs"] > b["gcs"] + GC_LOAD:
            fails.append(f"{name}: garbage collections {b['gcs']:.0f} -> {n['gcs']:.0f} (more garbage at start-up or load)")
    for name, n in new.items():
        b = base.get(name, {})
        for k in ("ui", "scripts"):
            if b.get(k) and n.get(k) and n[k] > b[k] * 1.3:
                print(f"note: {name} {k} ms {b[k]:.1f} -> {n[k]:.1f} (times vary on a shared machine; not gated)")
    if not fails:
        print("low-end gate: PASS (draws, memory and race GCs within noise of the last main build)")
        return 0
    ok = os.environ.get("LOWEND_OK") == "1"
    print("low-end gate: " + ("costs allowed by [lowend-ok] in the commit message:" if ok else "FAIL:"))
    for f in fails: print("  - " + f)
    return 0 if ok else 1

if __name__ == "__main__":
    sys.exit(main())
