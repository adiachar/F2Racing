#!/usr/bin/env python3
"""film_mp4.py - turn a shoot.py film=race run (one PNG per frame) into an MP4 per camera.
   python3 Tools/Shots/film_mp4.py /tmp/film --fps 30   ->  /tmp/film/film_<cam>.mp4"""
import argparse, json, os, re, subprocess, sys, tempfile
ap = argparse.ArgumentParser(); ap.add_argument("dir"); ap.add_argument("--fps", type=int, default=30); a = ap.parse_args()
shots = {}
for f in os.listdir(a.dir):
    m = re.match(r"shot_(\d+)_s([\d.]+)_(.+)\.png$", f)
    if m: shots.setdefault(m.group(3), []).append((int(m.group(1)), f))
for cam, fs in shots.items():
    fs.sort(); lst = os.path.join(a.dir, f"list_{cam}.txt")
    with open(lst, "w") as o:
        for _, f in fs: o.write(f"file '{os.path.join(a.dir, f)}'\nduration {1 / a.fps:.6f}\n")
    out = os.path.join(a.dir, f"film_{cam}.mp4")
    subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-f", "concat", "-safe", "0", "-i", lst, "-r", str(a.fps),
                    "-c:v", "libx264", "-pix_fmt", "yuv420p", "-crf", "18", out], check=True)
    print(out, len(fs), "frames")
