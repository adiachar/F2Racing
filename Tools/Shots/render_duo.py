#!/usr/bin/env python3
"""Top-down duel video from PhysicsCheck duo DUMP csvs.
usage: render_duo.py <dumpdir> <circuit> <out.mp4> <t0:t1>[,<t0:t1>...] [fps]"""
import sys, os, csv, math, subprocess, tempfile
from multiprocessing import Pool
import numpy as np
import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
from matplotlib.patches import Polygon, FancyArrow

d, cid, out, segs = sys.argv[1], sys.argv[2], sys.argv[3], sys.argv[4]
FPS = int(sys.argv[5]) if len(sys.argv) > 5 else 30
NAMES = ["K. Arden (pace 1.00)", "L. Strand (pace 0.81, P11)"]
COL = ["#e8463a", "#3a8be8"]

tr = np.genfromtxt(os.path.join(d, cid + "_track.csv"), delimiter=",", names=True)
x, y, nx, ny, hw, lo = tr["x"], tr["y"], tr["nx"], tr["ny"], tr["half"], tr["lineoff"]
lx, ly = x + nx * hw, y + ny * hw
rx, ry = x - nx * hw, y - ny * hw
linex, liney = x + nx * lo, y + ny * lo

rows = list(csv.DictReader(open(os.path.join(d, cid + "_cars.csv"))))
T = {0: [], 1: []}
for r in rows:
    T[int(r["car"])].append(r)
A = {}
for c in (0, 1):
    keys = ["t", "x", "y", "hd", "kmh", "thr", "brk", "steer", "lap", "s", "lat", "lineoff", "plan", "drs", "tow", "cap", "path"]
    A[c] = {k: np.array([float(r[k]) for r in T[c]]) for k in keys}
    A[c]["mode"] = [r["mode"] for r in T[c]]
tt = A[0]["t"]
L = float(tr["s"][-1]) + (tr["s"][1] - tr["s"][0])

def at(c, t):
    i = int(np.clip(np.searchsorted(A[c]["t"], t), 0, len(A[c]["t"]) - 1))
    return i

def gap_m(i0, i1):
    # + = Arden behind Strand (m along the lap)
    p0 = A[0]["lap"][i0] * L + A[0]["s"][i0]
    p1 = A[1]["lap"][i1] * L + A[1]["s"][i1]
    return p1 - p0

MODE = {"0": "follow", "1": "ATTACK", "2": "defend", "?": "-"}
times = []
for sg in segs.split(","):
    a, b = (float(v) for v in sg.split(":"))
    times += list(np.arange(a, b, 1.0 / FPS))

def frame(args):
    fi, t, path = args
    fig = plt.figure(figsize=(12.8, 7.2), dpi=100, facecolor="#101418")
    ax = fig.add_axes([0.0, 0.0, 0.62, 1.0]); ax.set_facecolor("#1d3b1d")
    i0, i1 = at(0, t), at(1, t)
    cx = 0.5 * (A[0]["x"][i0] + A[1]["x"][i1]); cy = 0.5 * (A[0]["y"][i0] + A[1]["y"][i1])
    sep = math.hypot(A[0]["x"][i0] - A[1]["x"][i1], A[0]["y"][i0] - A[1]["y"][i1])
    half = max(40.0, min(110.0, sep * 0.75 + 25))
    # track
    ax.fill(np.concatenate([lx, lx[:1], rx[::-1], rx[-1:]]), np.concatenate([ly, ly[:1], ry[::-1], ry[-1:]]), color="#3a3d42", lw=0)
    ax.plot(np.append(lx, lx[0]), np.append(ly, ly[0]), color="white", lw=1.6)
    ax.plot(np.append(rx, rx[0]), np.append(ry, ry[0]), color="white", lw=1.6)
    ax.plot(np.append(linex, linex[0]), np.append(liney, liney[0]), color="#ffd84a", lw=2.2, alpha=0.28)
    for c, i in ((1, i1), (0, i0)):
        a = A[c]; j0 = max(0, i - 90)   # 3 s trail (dump at 30 Hz)
        for j in range(j0, i, 2):
            b, th = a["brk"][j], a["thr"][j]
            col = (1.0, 0.15, 0.15, 0.25 + 0.7 * b) if b > 0.05 else ((0.2, 1.0, 0.3, 0.2 + 0.6 * th) if th > 0.05 else (0.8, 0.8, 0.8, 0.35))
            ax.plot(a["x"][j:j + 3], a["y"][j:j + 3], color=col, lw=4, solid_capstyle="round")
        hx, hy = math.cos(a["hd"][i]), math.sin(a["hd"][i])
        ax.add_patch(FancyArrow(a["x"][i] - hx * 2.8, a["y"][i] - hy * 2.8, hx * 5.6, hy * 5.6, width=1.9, head_width=3.4, head_length=2.4,
                                length_includes_head=True, color=COL[c], ec="white", lw=0.8, zorder=10))
    ax.set_xlim(cx - half, cx + half); ax.set_ylim(cy - half * 0.907, cy + half * 0.907)
    ax.set_aspect("equal", adjustable="box"); ax.set_xticks([]); ax.set_yticks([])
    ax.text(0.02, 0.97, f"Catalunya (Red Sun) {os.environ.get('TAG', '')}  t {t:6.1f} s  lap {int(A[0]['lap'][i0])}", transform=ax.transAxes, color="white", fontsize=13, va="top", weight="bold")
    ax.text(0.02, 0.92, "trail: red = brake, green = throttle, grey = coasting   yellow = racing line", transform=ax.transAxes, color="#cccccc", fontsize=9, va="top")
    # scale bar 20 m
    sx, sy = cx - half * 0.9, cy - half * 0.95
    ax.plot([sx, sx + 20], [sy, sy], color="white", lw=2); ax.text(sx + 10, sy + 2, "20 m", color="white", ha="center", fontsize=9)
    # minimap
    mm = fig.add_axes([0.68, 0.72, 0.26, 0.26]); mm.set_facecolor("#101418")
    mm.plot(np.append(x, x[0]), np.append(y, y[0]), color="#888", lw=2)
    for c, i in ((1, i1), (0, i0)): mm.plot(A[c]["x"][i], A[c]["y"][i], "o", color=COL[c], ms=7, mec="white")
    mm.add_patch(plt.Rectangle((cx - half, cy - half), 2 * half, 2 * half, fill=False, ec="white", lw=0.8))
    mm.set_aspect("equal"); mm.axis("off")
    # telemetry
    tp = fig.add_axes([0.635, 0.30, 0.35, 0.41]); tp.set_facecolor("#101418"); tp.axis("off")
    g = gap_m(i0, i1); v0 = max(10, A[0]["kmh"][i0] / 3.6)
    tp.text(0, 0.99, f"gap Arden -> Strand: {g:6.1f} m  ({g / v0:5.2f} s)", color="white", fontsize=12, va="top", weight="bold")
    for k, (c, i) in enumerate(((0, i0), (1, i1))):
        a = A[c]; yb = 0.70 - k * 0.43
        off = a["lat"][i] - a["lineoff"][i]
        tp.text(0, yb + 0.10, NAMES[c], color=COL[c], fontsize=11, weight="bold", va="center")
        tp.text(0, yb + 0.01, f"{a['kmh'][i]:5.0f} km/h  (his plan {a['plan'][i]:4.0f})  {MODE.get(a['mode'][i], a['mode'][i])}  "
                f"{'DRS ' if a['drs'][i] else ''}{'tow %.2f' % a['tow'][i] if a['tow'][i] > 0.05 else ''}", color="white", fontsize=9.5, va="center")
        tp.text(0, yb - 0.08, f"off the line {off:+5.1f} m  steer {a['steer'][i]:+.2f}", color="#bbbbbb", fontsize=9, va="center")
        cap, pth, pl, kmh = a["cap"][i], a["path"][i], a["plan"][i], a["kmh"][i]
        if cap > 0 and cap < pl - 2: why, wc = f"HELD by the car ahead: safe-gap speed {cap:.0f} km/h", "#ffb347"
        elif pth > 0 and pth < pl - 2: why, wc = f"off-line lane allows only {pth:.0f} km/h", "#ffb347"
        elif a["brk"][i] > 0.05: why, wc = "braking for the corner (his own plan)", "#dddddd"
        elif a["thr"][i] < 0.9 and kmh > pl + 1: why, wc = "over his plan: lifting", "#dddddd"
        else: why, wc = "free: driving his plan", "#88dd88"
        tp.text(0, yb - 0.17, why, color=wc, fontsize=9, va="center")
        tp.barh(yb + 0.10, a["thr"][i] * 0.22, left=0.72, height=0.06, color="#3c3"); tp.barh(yb + 0.02, a["brk"][i] * 0.22, left=0.72, height=0.06, color="#e33")
        tp.text(0.96, yb + 0.10, "gas", color="#3c3", fontsize=8, va="center"); tp.text(0.96, yb + 0.02, "brake", color="#e33", fontsize=8, va="center")
    tp.set_xlim(0, 1.05); tp.set_ylim(0, 1.0)
    # 8 s speed + brake strip
    sp = fig.add_axes([0.66, 0.05, 0.32, 0.22]); sp.set_facecolor("#181c22")
    for c in (0, 1):
        a = A[c]; m = (a["t"] > t - 8) & (a["t"] <= t)
        sp.plot(a["t"][m] - t, a["kmh"][m], color=COL[c], lw=1.6)
        sp.fill_between(a["t"][m] - t, 0, a["brk"][m] * 60, color=COL[c], alpha=0.35, lw=0)
    sp.set_xlim(-8, 0); sp.set_ylim(0, 340); sp.tick_params(colors="#aaa", labelsize=8)
    sp.set_title("speed (lines) and brake (shaded), last 8 s", color="#ccc", fontsize=9)
    for s_ in sp.spines.values(): s_.set_color("#444")
    fig.savefig(os.path.join(path, f"f{fi:05d}.png"), facecolor=fig.get_facecolor())
    plt.close(fig)

if __name__ == "__main__":
    tmp = tempfile.mkdtemp(prefix="duo_")
    with Pool(4) as p: p.map(frame, [(k, t, tmp) for k, t in enumerate(times)], chunksize=20)
    subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-framerate", str(FPS), "-i", os.path.join(tmp, "f%05d.png"), "-c:v", "libx264", "-pix_fmt", "yuv420p", "-crf", "23", out], check=True)
    print("wrote", out, len(times), "frames")
