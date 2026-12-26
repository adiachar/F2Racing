#!/usr/bin/env python3
"""Structure step 6 (a2): the race HUD's shared colours leave GameManager for HudPalette.

    python3 Docs/refactor/step6a2-hud-palette.py [--dry]        (run from the repository root, after step 6a)

What it does, text for text, so it can be run again on any newer main (it stops, writing nothing, when a line it
expects is not there exactly once):
  1. takes the lines that declare the 16 colours out of UI/RaceHud.cs (they were private static readonly fields of
     GameManager);
  2. puts the same lines, as "internal static readonly", at the end of UI/HudPalette.cs, in the same order (the order
     is the order they are made in, and the proof compares it);
  3. adds "using static HudPalette;" to every file with a part of GameManager that names one of them and does not
     have the line yet. No use changes its text: HudGrey still reads HudGrey.
Colours only one file uses (MateLeft, MateRight) and the tables (SectorCols, SetCol, SetLetter, SectorWords) stay:
they belong to one feature and move with it.
Proof: Docs/refactor/step6a2-hud-palette.md.
"""
import os, re, sys

ROOT = "Assets/Scripts"
DRY = "--dry" in sys.argv
SRC = "UI/RaceHud.cs"
DST = "UI/HudPalette.cs"
USING = "using static HudPalette;"

# the declaration lines, by the names each one must declare (in this order)
LINES = [
    ["HudAccent"],
    ["HudPanel", "HudPanel2"],
    ["HudPurple", "HudGreen", "HudYellow"],
    ["HudGrey", "HudBlue", "HudCyan"],
    ["HudRed", "HudAmber", "HudFaint"],
    ["MeLeft", "MeRight"],
    ["DimSeg", "Hair"],
]
NAMES = [n for l in LINES for n in l]


def die(msg):
    print("STOP: " + msg)
    print("nothing written")
    sys.exit(2)


def strip_comments(src):
    src = re.sub(r"/\*.*?\*/", "", src, flags=re.S)
    src = re.sub(r'"(?:\\.|[^"\\])*"', '""', src)
    return re.sub(r"//[^\n]*", "", src)


def add_using(src):
    """the new using line goes after the file's last leading using line (the same rule as step 6a)"""
    out = src.split("\n"); last = -1; first_code = None
    for i, l in enumerate(out):
        s = l.strip()
        if s.startswith("using ") and s.endswith(";") and "(" not in s: last = i; continue
        if s == "" or s.startswith("//"): continue
        if first_code is None: first_code = i
        if not (s.startswith("using ") or s.startswith("#")): break
    out.insert(last + 1 if last >= 0 else first_code, USING)
    return "\n".join(out)


def read(rel):
    with open(os.path.join(ROOT, rel), encoding="utf-8", newline="") as f:
        return f.read()


def main():
    if not os.path.isdir(ROOT):
        die("run from the repository root")
    writes = {}
    src = read(SRC)
    if not os.path.exists(os.path.join(ROOT, DST)):
        die(DST + " is not there: run step 6a first")
    dst = read(DST)
    nl = "\r\n" if "\r\n" in src else "\n"

    # 1. the declaration lines
    moved = []
    for names in LINES:
        head = "    static readonly Color " + names[0] + " = "
        hits = [l for l in src.split(nl) if l.startswith(head)]
        if len(hits) != 1:
            die("%s: expected one line starting '%s', found %d" % (SRC, head.strip(), len(hits)))
        line = hits[0]
        declared = re.findall(r"(?:static readonly Color |, )(\w+) = new Color\(", line)
        if declared != names:
            die("%s: the line of %s declares %s, expected %s" % (SRC, names[0], declared, names))
        if src.count(line + nl) != 1:
            die("%s: the line of %s is not there exactly once" % (SRC, names[0]))
        src = src.replace(line + nl, "")
        moved.append("    internal" + line[3:])
    for n in NAMES:
        if re.search(r"\b" + n + r"\b\s*=\s*new Color", src):
            die("%s still declares %s" % (SRC, n))
        if re.search(r"\b" + n + r"\b", dst):
            die("%s already names %s" % (DST, n))
    writes[SRC] = src

    # 2. into HudPalette, after its own fields
    tail = "}" + ("\r\n" if dst.endswith("\r\n") else "\n")
    if not dst.endswith(tail) or dst.count("static class HudPalette") != 1:
        die(DST + " does not end with the class's closing brace")
    dnl = "\r\n" if "\r\n" in dst else "\n"
    block = "    // the HUD's colours (they were GameManager's, declared in RaceHud.cs)" + dnl + dnl.join(moved) + dnl
    writes[DST] = dst[: -len(tail)] + block + tail

    # 3. the using line, in every file with a part of GameManager that names a colour
    word = re.compile(r"(?<![\w.])(?:%s)\b" % "|".join(NAMES))
    added = []
    for base, _, files in os.walk(ROOT):
        for fn in sorted(files):
            if not fn.endswith(".cs"):
                continue
            rel = os.path.relpath(os.path.join(base, fn), ROOT).replace(os.sep, "/")
            if rel == DST or "/Editor/" in "/" + rel:
                continue
            text = writes[rel] if rel in writes else read(rel)
            if not re.search(r"partial\s+class\s+GameManager\b", text):
                continue
            if not word.search(strip_comments(text)) or re.search(r"^using static HudPalette;\s*$", text, re.M):
                continue
            eol = "\r\n" if "\r\n" in text else "\n"
            writes[rel] = add_using(text.replace("\r\n", "\n")).replace("\n", eol)
            added.append(rel)

    for rel in sorted(added):
        print("  using line: " + rel)
    print("%d colours from %s to %s; %d files get the using line" % (len(NAMES), SRC, DST, len(added)))
    if DRY:
        print("(dry run: nothing written)")
        return
    for rel, text in writes.items():
        with open(os.path.join(ROOT, rel), "w", encoding="utf-8", newline="") as f:
            f.write(text)


main()
