#!/usr/bin/env python3
"""export_cs.py - the game's own track layouts (Tools/TrackLayouts/layouts/<id>.csv) -> Assets/Scripts/Physics/TrackDataOriginal.cs

  python3 Tools/TrackLayouts/export_cs.py            (every layout listed in START below)

Each layout CSV: x, y (game X/Z, m), h (game height, m), 5 m apart in driving order, row 0 = the start of the main
straight. START: where the timing line goes, in m from row 0. The C# file holds per track
  <Name>      TUM-format rows {x, y, w_right, w_left} beginning at the timing line (what CircuitDef.metric takes)
  <Name>Elev  height keys {s from the timing line, h} every 20 m (CircuitDef.elev)
"""
import os, sys
import numpy as np
HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(REPO, "Assets", "Scripts", "Physics", "TrackDataOriginal.cs")
# id: (C# name, timing line m after row 0, half width m)
START = {"sanddunes": ("Duinwind", 150.0, 6.0),
         "greenwood": ("Sylvane", 200.0, 6.0), "parkside": ("Verdano", 200.0, 6.0), "airfield": ("Wexmoor", 200.0, 6.5),
         "thunderhills": ("Kaminari", 200.0, 6.0), "redhill": ("Bluestem", 200.0, 6.5), "goldvalley": ("Arany", 200.0, 6.0),
         "redsun": ("SolRoig", 200.0, 6.0), "alpinering": ("Edelgrat", 200.0, 5.5)}

def load(cid):
    p = os.path.join(HERE, "layouts", cid + ".csv")
    return np.loadtxt(p, delimiter=",", comments="#")

def main():
    out = ["// TrackDataOriginal.cs - the game's own circuit layouts (Adi, Dec 17: every real-world layout is replaced by an",
           "// original one with a new name). Written by Tools/TrackLayouts/export_cs.py from Tools/TrackLayouts/layouts/<id>.csv;",
           "// do not edit by hand. Rows: {x, y, w_right, w_left} in metres (TUM format, game X/Z), 5 m apart in driving order,",
           "// row 0 on the timing line. Elev: {m from the timing line, height in the game frame}.",
           "namespace FormulaSim", "{", "    public static class TrackDataOriginal", "    {"]
    for cid, (name, start, hw) in START.items():
        d = load(cid)
        n = len(d)
        seg = np.hypot(*np.diff(np.r_[d[:, :2], d[:1, :2]], axis=0).T)
        s = np.r_[0, np.cumsum(seg)][:-1]
        k = int(np.argmin(np.abs(s - start)))
        d = np.roll(d, -k, axis=0)
        seg = np.roll(seg, -k)
        s = np.r_[0, np.cumsum(seg)][:-1]; L = s[-1] + seg[-1]
        out.append("        // %s: %d rows, %.0f m" % (name, n, L))
        out.append("        public static readonly double[,] %s =" % name)
        out.append("        {")
        for i in range(0, n, 4):
            out.append("            " + " ".join("{ %.3f, %.3f, %.1f, %.1f }," % (d[j, 0], d[j, 1], hw, hw) for j in range(i, min(n, i + 4))))
        out.append("        };")
        keys = np.arange(0, L - 10, 20.0)
        hk = np.interp(keys, s, d[:, 2])
        out.append("        public static readonly double[,] %sElev =" % name)
        out.append("        {")
        for i in range(0, len(keys), 8):
            out.append("            " + " ".join("{ %.0f, %.2f }," % (keys[j], hk[j]) for j in range(i, min(len(keys), i + 8))))
        out.append("        };")
    out += ["    }", "}", ""]
    open(OUT, "w").write("\n".join(out))
    print("wrote", OUT, os.path.getsize(OUT), "bytes")

if __name__ == "__main__":
    main()
