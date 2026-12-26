#!/usr/bin/env python3
"""Structure step 6 (a): the HUD drawing helpers leave GameManager.

    python3 Docs/refactor/step6a-hud-helpers.py [--dry]        (run from the repository root)

What it does, text for text, so it can be run again on any newer main (it stops, writing nothing, when a line it
expects is not there exactly once):
  1. takes S and Panel out of Core/GameManager.cs, and T, TF, RR, Glass, Disc, Fade, Para, Tex and the three glass
     colours out of UI/RaceHud.cs;
  2. writes UI/HudDraw.cs (the helpers, a static class with NO fields, so it has no static constructor) and
     UI/HudPalette.cs (the glass colours);
  3. in the nested classes that hold the GameManager as "g", g.S(2) and g.RR(...) become S(2) and RR(...);
  4. adds "using static HudDraw;" (and "using static HudPalette;" where a glass colour is named) to every file with a
     part of GameManager that calls a helper. No call site changes: S(4) still reads S(4).
Proof and what the compiled code may differ in: Docs/refactor/step6a-hud-helpers.md.
"""
import os, re, sys

ROOT = "Assets/Scripts"
DRY = "--dry" in sys.argv

# (file, exact text to remove) -- every entry must be found exactly once
REMOVE = [
    ("Core/GameManager.cs",
     "    float S(float v) => v * UiKit.K; // layout units match the web version (390 px tall landscape phone)\n"),
    ("Core/GameManager.cs",
     "    void Panel(Rect r) => Glass(r, 10f);\n"),
    ("UI/RaceHud.cs",
     "    // text in layout units (same unit as S): bold = Titillium Bold, else SemiBold\n"
     "    void T(Rect r, string s, float size, TextAnchor a, Color c, bool bold = true)\n"
     "    {\n"
     "        if (string.IsNullOrEmpty(s)) return;\n"
     "        UiKit.Text(r, s, bold ? UiKit.Bold : UiKit.Semi, size, c, a);\n"
     "    }\n"
     "    static void TF(Rect r, string s, Font f, float size, Color c, TextAnchor a = TextAnchor.MiddleLeft)\n"
     "    {\n"
     "        if (string.IsNullOrEmpty(s)) return;\n"
     "        UiKit.Text(r, s, f, size, c, a);\n"
     "    }\n"
     "    // rounded rect with its own radius per corner (layout units): top-left, top-right, bottom-right, bottom-left\n"
     "    void RR(Rect r, Color c, float tl, float tr, float br, float bl)\n"
     "    {\n"
     "        if (c.a <= 0.001f || r.width <= 0 || r.height <= 0) return;\n"
     "        float m = Mathf.Min(r.width, r.height) * 0.5f;\n"
     "        GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, c * GUI.color, new Vector4(0f, 0f, 0f, 0f),\n"
     "            new Vector4(Mathf.Min(S(tl), m), Mathf.Min(S(tr), m), Mathf.Min(S(br), m), Mathf.Min(S(bl), m)));\n"
     "    }\n"
     "    // HUD glass: gradient body and a hairline, two draws\n"
     "    static void Glass(Rect r, float radius)\n"
     "    {\n"
     "        UiKit.Gradient(r, GlassTop, GlassBot, radius);\n"
     "        UiKit.Outline(r, GlassLine, radius, 0.6f);\n"
     "    }\n"
     "    static void Disc(Rect r, Color c) => UiKit.Rect(r, c, 999f);\n"
     "    static Color Fade(float a) { var o = GUI.color; GUI.color = new Color(o.r, o.g, o.b, o.a * a); return o; }\n"
     "    // F1 TV style block (kept for GameManagerRaceControl.cs): a flat colour block, rounded on the ends asked for\n"
     "    void Para(Rect r, Color c, bool left = true, bool right = true)\n"
     "    {\n"
     "        float k = 6f;\n"
     "        RR(r, c, left ? k : 0, right ? k : 0, right ? k : 0, left ? k : 0);\n"
     "    }\n"),
    ("UI/RaceHud.cs",
     "    void Tex(Rect r, Texture2D t, Color c) { if (t == null) return; var o = GUI.color; GUI.color = c * o; GUI.DrawTexture(r, t); GUI.color = o; }\n"),
    ("UI/RaceHud.cs",
     "    // glass: a vertical gradient (cached texture: colours never change) and a hairline\n"
     "    static readonly Color GlassTop = new Color(0.085f, 0.095f, 0.122f, 0.80f), GlassBot = new Color(0.03f, 0.035f, 0.05f, 0.86f), GlassLine = new Color(1f, 1f, 1f, 0.09f);\n"),
]

HUD_DRAW = '''// HudDraw.cs: the small drawing helpers every part of the race HUD uses (layout units, text, glass, discs). They were
// private members of GameManager; a feature that draws needs them and may not reach back into GameManager
// (Docs/STRUCTURE.md, rule 3), so they live here. A file that draws writes "using static HudDraw;" and calls S(4),
// TF(...), Glass(...) as before.
// KEEP THIS CLASS WITHOUT FIELDS. A static class with no field initialisers has no static constructor, so a call
// into it carries no "is the class set up yet" check; S alone is called over a thousand times a frame. Colours and
// other data belong in HudPalette.cs.
using UnityEngine;
using static HudPalette;

static class HudDraw
{
    internal static float S(float v) => v * UiKit.K; // layout units match the web version (390 px tall landscape phone)

    // text in layout units (same unit as S): bold = Titillium Bold, else SemiBold
    internal static void T(Rect r, string s, float size, TextAnchor a, Color c, bool bold = true)
    {
        if (string.IsNullOrEmpty(s)) return;
        UiKit.Text(r, s, bold ? UiKit.Bold : UiKit.Semi, size, c, a);
    }
    internal static void TF(Rect r, string s, Font f, float size, Color c, TextAnchor a = TextAnchor.MiddleLeft)
    {
        if (string.IsNullOrEmpty(s)) return;
        UiKit.Text(r, s, f, size, c, a);
    }
    // rounded rect with its own radius per corner (layout units): top-left, top-right, bottom-right, bottom-left
    internal static void RR(Rect r, Color c, float tl, float tr, float br, float bl)
    {
        if (c.a <= 0.001f || r.width <= 0 || r.height <= 0) return;
        float m = Mathf.Min(r.width, r.height) * 0.5f;
        GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, c * GUI.color, new Vector4(0f, 0f, 0f, 0f),
            new Vector4(Mathf.Min(S(tl), m), Mathf.Min(S(tr), m), Mathf.Min(S(br), m), Mathf.Min(S(bl), m)));
    }
    // HUD glass: gradient body and a hairline, two draws
    internal static void Glass(Rect r, float radius)
    {
        UiKit.Gradient(r, GlassTop, GlassBot, radius);
        UiKit.Outline(r, GlassLine, radius, 0.6f);
    }
    internal static void Panel(Rect r) => Glass(r, 10f);
    internal static void Disc(Rect r, Color c) => UiKit.Rect(r, c, 999f);
    internal static Color Fade(float a) { var o = GUI.color; GUI.color = new Color(o.r, o.g, o.b, o.a * a); return o; }
    // F1 TV style block (kept for GameManagerRaceControl.cs): a flat colour block, rounded on the ends asked for
    internal static void Para(Rect r, Color c, bool left = true, bool right = true)
    {
        float k = 6f;
        RR(r, c, left ? k : 0, right ? k : 0, right ? k : 0, left ? k : 0);
    }
    internal static void Tex(Rect r, Texture2D t, Color c) { if (t == null) return; var o = GUI.color; GUI.color = c * o; GUI.DrawTexture(r, t); GUI.color = o; }
}
'''

HUD_PALETTE = '''// HudPalette.cs: the race HUD's colours that more than one class draws with. They were fields of GameManager (the
// lock lets no class reach back into it). A file that uses them writes "using static HudPalette;".
using UnityEngine;

static class HudPalette
{
    // glass: a vertical gradient (cached texture: colours never change) and a hairline
    internal static readonly Color GlassTop = new Color(0.085f, 0.095f, 0.122f, 0.80f), GlassBot = new Color(0.03f, 0.035f, 0.05f, 0.86f), GlassLine = new Color(1f, 1f, 1f, 0.09f);
}
'''

HELPERS = ["S", "T", "TF", "RR", "Glass", "Panel", "Disc", "Fade", "Para", "Tex"]
CALL = re.compile(r"(?<![\w.])(?:%s)\(" % "|".join(HELPERS))
COLOUR = re.compile(r"(?<![\w.])Glass(?:Top|Bot|Line)\b")
THROUGH_G = re.compile(r"(?<![\w.])g\.(%s)\(" % "|".join(HELPERS))

def strip_comments(src):
    src = re.sub(r"/\*.*?\*/", "", src, flags=re.S)
    src = re.sub(r'"(?:\\.|[^"\\])*"', '""', src)
    return re.sub(r"//[^\n]*", "", src)

def add_usings(src, lines):
    """the new using lines go after the file's last leading using line (or before the first line of code)"""
    out = src.split("\n"); last = -1; first_code = None
    for i, l in enumerate(out):
        s = l.strip()
        if s.startswith("using ") and s.endswith(";") and "(" not in s: last = i; continue
        if s == "" or s.startswith("//"): continue
        if first_code is None: first_code = i
        if last >= 0 or first_code is not None:
            if not (s.startswith("using ") or s.startswith("#")): break
    at = last + 1 if last >= 0 else first_code
    for l in lines:
        if l not in src: out.insert(at, l); at += 1
    return "\n".join(out)

def main():
    files = {}
    def load(rel):
        if rel not in files: files[rel] = open(os.path.join(ROOT, rel), encoding="utf-8", newline="").read()
        return files[rel]
    problems = []
    for rel, text in REMOVE:
        src = load(rel); eol = "\r\n" if "\r\n" in src else "\n"
        t = text.replace("\n", eol)
        if src.count(t) != 1: problems.append("%s: expected exactly once, found %d: %r" % (rel, src.count(t), text[:70]))
        else: files[rel] = src.replace(t, "")
    for rel in ("UI/HudDraw.cs", "UI/HudPalette.cs"):
        if os.path.exists(os.path.join(ROOT, rel)): problems.append(rel + " is already there")
    if problems:
        print("NOTHING WRITTEN:\n  " + "\n  ".join(problems)); sys.exit(1)
    touched = []; through = []
    for d, _, names in os.walk(ROOT):
        for n in sorted(names):
            if not n.endswith(".cs"): continue
            rel = os.path.relpath(os.path.join(d, n), ROOT).replace(os.sep, "/")
            if "/Editor/" in "/" + rel: continue
            src = load(rel)
            if not re.search(r"partial\s+class\s+GameManager\b", src): continue
            # a nested class that holds the GameManager as "g" called the helpers through it: g.S(2) becomes S(2)
            src2, n = THROUGH_G.subn(lambda m: m.group(1) + "(", src)
            if n: through.append((rel, n)); src = src2; files[rel] = src
            code = strip_comments(src); add = []
            if CALL.search(code): add.append("using static HudDraw;")
            if COLOUR.search(code): add.append("using static HudPalette;")
            if add:
                eol = "\r\n" if "\r\n" in src else "\n"
                files[rel] = add_usings(src.replace("\r\n", "\n"), add).replace("\n", eol); touched.append((rel, add))
    files["UI/HudDraw.cs"] = HUD_DRAW; files["UI/HudPalette.cs"] = HUD_PALETTE
    for rel, add in touched: print("%-40s %s" % (rel, " ".join(add)))
    for rel, n in through: print("%-40s %d calls through g. now direct" % (rel, n))
    print("%d files get a using line; 2 new files; helpers taken out of Core/GameManager.cs and UI/RaceHud.cs" % len(touched))
    if DRY: print("(dry run: nothing written)"); return
    for rel, src in files.items():
        old = None
        p = os.path.join(ROOT, rel)
        if os.path.exists(p): old = open(p, encoding="utf-8", newline="").read()
        if old != src: open(p, "w", encoding="utf-8", newline="").write(src)

main()
