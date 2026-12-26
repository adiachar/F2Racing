#!/usr/bin/env python3
"""Structure step 6 (b), first feature: the corner coach's card leaves GameManager and becomes the class CoachCard.

    python3 Docs/refactor/step6b-coach-card.py [--dry]        (run from the repository root, after steps 6a and 6a2)

What it does, text for text, so it can be run again on any newer main (it stops, writing nothing, when something it
expects is not there exactly as often as it should be):
  1. Core/GameManagerCoach.cs becomes UI/CoachCard.cs: the same lines, with
       "public partial class GameManager"   ->  "sealed class CoachCard"
       "void CoachLap(... double lap)"      ->  "internal void CoachLap(... double lap, RacingLine line, Track track)"
       "void DrawCoachCard()"               ->  "internal void DrawCoachCard(bool Paused, float hudT)"
       "float coachT;"                      ->  "internal float coachT;"
     and one new method, SettingsChanged() (it sets coachOn = -1, which GameManagerSettings.cs did itself).
     The bodies are not touched: the names line, track, Paused and hudT in them now mean the arguments.
  2. GameManager gets ONE field, "readonly CoachCard coach = new CoachCard();" (Core/GameManager.cs), and its other
     parts reach the card through it:
       coachT = 0f                 ->  coach.coachT = 0f                          (3 places)
       CoachLap(a, b, lap)         ->  coach.CoachLap(a, b, lap, line, track)     (1 place)
       coachOn = -1                ->  CoachCard.SettingsChanged()                (1 place)
       DrawCoachCard();            ->  if (!(coach.coachT <= 0f)) coach.DrawCoachCard(Paused, hudT);   (1 place)
     The test in the last one is the card's own first line turned around, so while no card is up nothing is passed
     and nothing is called.
Proof: Docs/refactor/step6b-coach-card.md.
"""
import os, re, sys

ROOT = "Assets/Scripts"
DRY = "--dry" in sys.argv
OLD = "Core/GameManagerCoach.cs"
NEW = "UI/CoachCard.cs"
HUB = "Core/GameManager.cs"

HOLD = (
    "    // ---- the features GameManager holds (structure step 6). A feature is a class of its own: GameManager makes it,\n"
    "    // keeps it in ONE field here and gives it what it needs; the feature never reaches back into GameManager.\n"
    "    readonly CoachCard coach = new CoachCard();   // practice: the corner coach's card (UI/CoachCard.cs)\n"
    "\n"
)
HUB_OPEN = "public partial class GameManager : MonoBehaviour\n{\n"

# in the moved file: (old text, new text), each exactly once
IN_FILE = [
    ("public partial class GameManager\n{\n", "sealed class CoachCard\n{\n"),
    ("    float coachT; static float[] cxT,", "    internal float coachT; static float[] cxT,"),
    ("    void CoachLap(GhostLap cur, GhostLap reference, double lap)\n",
     "    internal void CoachLap(GhostLap cur, GhostLap reference, double lap, RacingLine line, Track track)\n"),
    ("    void DrawCoachCard()\n",
     "    // Paused: the game is paused (the card's clock stops); hudT: the top edge of the HUD (GameManager's safe area)\n"
     "    internal void DrawCoachCard(bool Paused, float hudT)\n"),
    ("    static bool CoachOn => (coachOn < 0 ? (coachOn = Prefs.GetInt(\"coach\", 1)) : coachOn) == 1;\n",
     "    static bool CoachOn => (coachOn < 0 ? (coachOn = Prefs.GetInt(\"coach\", 1)) : coachOn) == 1;\n"
     "    internal static void SettingsChanged() => coachOn = -1; // the settings were saved: read \"coach\" again when it is next needed\n"),
    ("// GameManagerCoach.cs — the corner coach's glue (CornerCoach.cs holds the maths):",
     "// CoachCard.cs — the corner coach's card (CornerCoach.cs holds the maths):"),
    ("// medals), so there is one data path. Settings: PlayerPrefs \"coach\" (1 = on, default).\n",
     "// medals), so there is one data path. Settings: PlayerPrefs \"coach\" (1 = on, default).\n"
     "// A class of its own since structure step 6b (it was a part of GameManager). GameManager holds one (its field\n"
     "// \"coach\") and gives it what it needs: the track and the racing line for a lap's compare, \"paused\" and the HUD's\n"
     "// top edge for the card. It never reaches back into GameManager.\n"),
]

# in the other parts of GameManager: (regex, replacement, how many in all)
WORD = r"(?<![\w.])"
ELSEWHERE = [
    (re.compile(WORD + r"coachT\b"), "coach.coachT", 3),
    (re.compile(WORD + r"CoachLap\(([^;()]*)\);"), r"coach.CoachLap(\1, line, track);", 1),
    (re.compile(WORD + r"coachOn = -1;"), "CoachCard.SettingsChanged();", 1),
    (re.compile(WORD + r"DrawCoachCard\(\); // practice: where the last lap lost time \(GameManagerCoach\.cs\)"),
     "if (!(coach.coachT <= 0f)) coach.DrawCoachCard(Paused, hudT); // practice: where the last lap lost time (CoachCard.cs); the test is the card's own first line, so nothing is passed or called while no card is up", 1),
]
LEFT = re.compile(WORD + r"(coachT|CoachLap|coachOn|CoachOn|DrawCoachCard|CoachShow|c[xr][TXZ])\b")


def die(msg):
    print("STOP: " + msg)
    print("nothing written")
    sys.exit(2)


def read(rel):
    with open(os.path.join(ROOT, rel), encoding="utf-8", newline="") as f:
        return f.read()


def strip_comments(src):
    src = re.sub(r"/\*.*?\*/", "", src, flags=re.S)
    src = re.sub(r'"(?:\\.|[^"\\])*"', '""', src)
    return re.sub(r"//[^\n]*", "", src)


def main():
    if not os.path.exists(os.path.join(ROOT, OLD)):
        die(OLD + " is not there (already moved?)")
    if os.path.exists(os.path.join(ROOT, NEW)):
        die(NEW + " is already there")
    writes = {}

    # 1. the file itself
    src = read(OLD)
    if "\r\n" in src:
        die(OLD + " has Windows line ends: not expected")
    for old, new in IN_FILE:
        if src.count(old) != 1:
            die("%s: expected exactly once, found %d: %r" % (OLD, src.count(old), old[:60]))
        src = src.replace(old, new)
    if "using static HudDraw;" not in src or "using static HudPalette;" not in src:
        die(OLD + " has no using static HudDraw / HudPalette: run steps 6a and 6a2 first")
    writes[NEW] = src

    # 2. the hub's one field
    hub = read(HUB)
    if hub.count(HUB_OPEN) != 1:
        die(HUB + ": the class's opening line is not there exactly once")
    if "CoachCard" in hub:
        die(HUB + " already names CoachCard")
    hub = hub.replace(HUB_OPEN, HUB_OPEN + HOLD)
    writes[HUB] = hub

    # 3. the other parts of GameManager
    counts = [0] * len(ELSEWHERE)
    touched = []
    for base, _, files in os.walk(ROOT):
        for fn in sorted(files):
            if not fn.endswith(".cs"):
                continue
            rel = os.path.relpath(os.path.join(base, fn), ROOT).replace(os.sep, "/")
            if rel == OLD or "/Editor/" in "/" + rel:
                continue
            text = writes[rel] if rel in writes else read(rel)
            if not re.search(r"partial\s+class\s+GameManager\b", text):
                if rel != NEW and LEFT.search(strip_comments(text)) and re.search(r"\bGameManager\b", text):
                    die(rel + " is not a part of GameManager but names a coach member")
                continue
            new = text
            n_here = 0
            for i, (rx, to, _) in enumerate(ELSEWHERE):
                new, n = rx.subn(to, new)
                counts[i] += n
                n_here += n
            if n_here:
                writes[rel] = new
                touched.append((rel, n_here))
            if LEFT.search(strip_comments(new).replace("coach.coachT", "").replace("coach.CoachLap", "").replace("coach.DrawCoachCard", "")):
                die(rel + ": a coach member is still named in a way the script does not know")
    for (rx, _, want), got in zip(ELSEWHERE, counts):
        if got != want:
            die("expected %d of %s, found %d" % (want, rx.pattern, got))

    for rel, n in touched:
        print("  %-36s %d place%s" % (rel, n, "" if n == 1 else "s"))
    print("%s -> %s; one field in %s; %d places in %d other files" % (OLD, NEW, HUB, sum(counts), len(touched)))
    if DRY:
        print("(dry run: nothing written)")
        return
    for rel, text in writes.items():
        with open(os.path.join(ROOT, rel), "w", encoding="utf-8", newline="") as f:
            f.write(text)
    os.remove(os.path.join(ROOT, OLD))


main()
