#!/usr/bin/env python3
"""audit.py - groups the pose audit's console lines (PoseAudit.cs, shot param audit=STEP) into spans.

  python3 Tools/Shots/shoot.py --out /tmp/a --w 320 --h 180 --shot-timeout 5000 --param audit=0.1 --param story=all
  python3 Tools/Shots/audit.py /tmp/a/console.log

Prints, per film, every person and problem with the time span it lasts and the closest distance (m).
"""
import re
import sys
from collections import OrderedDict

LINE = re.compile(r"AUDIT (\S+) t=([\d.]+) (\S+) (\S+) d=([\d.]+)")
FILM = re.compile(r"AUDIT_FILM (\S+) len=([\d.]+)")


def main(path, gap=0.25):
    films, spans = OrderedDict(), OrderedDict()
    for ln in open(path, encoding="utf-8", errors="replace"):
        m = FILM.search(ln)
        if m:
            films[m.group(1)] = float(m.group(2))
            continue
        m = LINE.search(ln)
        if not m:
            continue
        film, t, who, what, d = m.group(1), float(m.group(2)), m.group(3), m.group(4), float(m.group(5))
        lst = spans.setdefault((film, who, what), [])
        if lst and t - lst[-1][1] <= gap:
            lst[-1][1] = t
            lst[-1][2] = min(lst[-1][2], d)
            if d <= lst[-1][2]:
                lst[-1][3] = t
        else:
            lst.append([t, t, d, t])
    for film, ln in films.items():
        rows = [(k, v) for k, v in spans.items() if k[0] == film]
        print(f"== {film} ({ln:.1f} s): {'clean' if not rows else str(sum(len(v) for _, v in rows)) + ' span(s)'}")
        for (f, who, what), lst in rows:
            for t0, t1, d, tw in lst:
                print(f"   {t0:6.2f}-{t1:6.2f} s  {who:16s} {what:40s} min {d:.3f} m at {tw:.2f}")
    missing = [k[0] for k in spans if k[0] not in films]
    if missing:
        print("lines for films without AUDIT_FILM:", sorted(set(missing)))


if __name__ == "__main__":
    main(sys.argv[1])
