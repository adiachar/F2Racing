// CareerMode.cs — career mode's rules and progress: the stars of every event, what is open, the event being played and its
// result. The chapters are data (CareerChapters.cs); CareerSession.cs runs an event on the track and calls Finish here; the
// screens read the small API below and never change anything but the event chosen (Start).
//  * Locks are worked out from the stars, never saved, so they cannot go out of step with them: the events of an open chapter
//    are open, its rival race opens at StarsForRival, and a chapter opens when the rival of the one before is beaten.
//  * Saved (Docs/SAVE-KEYS.md): careerStars, one string: "season.chapter.event=stars:best;...", by id. An entry of an event
//    this build does not know is kept as it is.
//  * Between the events of a session nothing here runs: no per-frame code; in a race that is no career event Now is null.
// Pure C# but for Prefs: Tools/CareerCheck runs the same code.
using System.Collections.Generic;
using System.Globalization;

// what an event ended with (the result screen reads it)
public sealed class CareerResult
{
    public int chapter, ev;
    public int stars, starsBefore;        // of this run, and the event's best before it (the rival race: 0)
    public bool newBest, won;             // better than ever before; the rival beaten
    public bool rivalOpened, chapterWon;  // this run opened the rival race; beat the rival for the first time
    public string value, best, why;       // "0.241", "0.198", why nothing counted ("Jump start") or null
    public int xp;                        // for the stars won for the first time (a race's own XP comes on top)
}

public static class CareerMode
{
    const string Key = "careerStars";
    const int XpPerStar = 60, XpRival = 250;

    sealed class Mark { public int stars; public double best = double.NaN; }
    static Dictionary<string, Mark> marks;                 // by "season.chapter.event"; null = not read yet
    static readonly List<string> kept = new List<string>();  // entries this build cannot read: written back unchanged

    // ---------------------------------------------------------------- what there is
    public static ChapterSeason Season => ChapterSeasons.All[0];
    public static CareerChapter[] Chapters => Season.chapters;
    public static CareerEvent[] Events(int ch) => Chapters[ch].events;   // the last one is the rival race

    // ---------------------------------------------------------------- progress
    public static int Stars(int ch, int ev) => Get(ch, ev)?.stars ?? 0;                       // 0..3 (the rival race: 0 or 1)
    public static bool Won(int ch) => Stars(ch, Chapters[ch].events.Length - 1) > 0;
    public static int ChapterStars(int ch) { int n = 0; for (int e = 0; e < Chapters[ch].events.Length - 1; e++) n += Stars(ch, e); return n; }
    public static bool ChapterOpen(int ch) => ch == 0 || Won(ch - 1);
    public static bool Open(int ch, int ev) => ChapterOpen(ch) && (!Events(ch)[ev].IsRival || ChapterStars(ch) >= Chapters[ch].StarsForRival || Won(ch));
    // the event's best result ever, or null
    public static string Best(int ch, int ev) { var m = Get(ch, ev); return m == null || double.IsNaN(m.best) ? null : Events(ch)[ev].ResultText(m.best); }
    // the three targets as text, one star first; empty for the rival race. Makes strings: read them once when a page opens
    public static string[] Targets(int ch, int ev)
    {
        var e = Events(ch)[ev]; var s = new string[e.targets == null ? 0 : e.targets.Length];
        for (int i = 0; i < s.Length; i++) s[i] = e.Text(e.targets[i]);
        return s;
    }

    // ---------------------------------------------------------------- playing an event
    static int pendCh = -1, pendEv = -1;
    public static CareerEvent Now { get; private set; }      // the event of the running session; null = no career event
    public static int NowChapter { get; private set; } = -1;
    public static int NowEvent { get; private set; } = -1;
    internal static bool Ended { get; private set; }         // the session before this one was an event (its dry weather goes)
    public static bool Task => Now != null && !Now.IsRace;   // a small task: no intro, no start card
    public static CareerResult LastResult { get; private set; }

    // the screen's choice: the next session loaded is this event. False: it is locked
    public static bool Start(int ch, int ev)
    {
        if (ch < 0 || ch >= Chapters.Length || ev < 0 || ev >= Events(ch).Length || !Open(ch, ev)) return false;
        pendCh = ch; pendEv = ev; LastResult = null;
        return true;
    }
    public static void Cancel() { pendCh = pendEv = -1; }

    // a session starts (GameManager, any session): the event chosen, or none
    internal static void SessionBegins(bool online)
    {
        Ended = Now != null;
        Now = online || pendCh < 0 ? null : Events(pendCh)[pendEv];
        NowChapter = Now == null ? -1 : pendCh; NowEvent = Now == null ? -1 : pendEv;
        Cancel();
    }

    // stars for a result of this event
    public static int StarsFor(CareerEvent e, double v)
    {
        if (double.IsNaN(v)) return 0;
        if (e.IsRival) return v == 1 ? 1 : 0;
        int n = 0;
        for (int i = 0; i < e.targets.Length; i++) if (e.HighWins ? v >= e.targets[i] : v <= e.targets[i]) n = i + 1;
        return n;
    }

    // the running event ended. v: its result (NaN = nothing counted, why says it). Saved here; the caller gives the XP
    internal static CareerResult Finish(double v, string why = null)
    {
        var e = Now; if (e == null) return null;
        int ch = NowChapter, ev = NowEvent; var m = Get(ch, ev);
        bool rivalWasOpen = Open(ch, Events(ch).Length - 1);
        var r = new CareerResult { chapter = ch, ev = ev, starsBefore = m?.stars ?? 0, stars = StarsFor(e, v), why = why };
        r.newBest = !double.IsNaN(v) && (m == null || double.IsNaN(m.best) || (e.HighWins ? v > m.best : v < m.best));
        r.won = e.IsRival && r.stars > 0;
        r.chapterWon = r.won && r.starsBefore == 0;
        int more = System.Math.Max(0, r.stars - r.starsBefore);
        r.xp = e.IsRival ? (r.chapterWon ? XpRival : 0) : more * XpPerStar;
        if (r.newBest || more > 0)
        {
            if (m == null) marks[Id(ch, ev)] = m = new Mark();
            if (r.newBest) m.best = v;
            m.stars += more;
            Save();
        }
        r.rivalOpened = !rivalWasOpen && Open(ch, Events(ch).Length - 1);
        r.value = double.IsNaN(v) ? "\u2014" : e.ResultText(v);
        r.best = Best(ch, ev);
        return LastResult = r;
    }

    // Settings > Game > Reset progress
    public static void ResetAll() { marks = new Dictionary<string, Mark>(); kept.Clear(); LastResult = null; Cancel(); Save(); }

    // ---------------------------------------------------------------- the save
    static string Id(int ch, int ev) => Season.id + "." + Chapters[ch].id + "." + Events(ch)[ev].id;
    static Mark Get(int ch, int ev) { if (marks == null) Load(); return marks.TryGetValue(Id(ch, ev), out var m) ? m : null; }

    internal static void Load()
    {
        marks = new Dictionary<string, Mark>(); kept.Clear();
        foreach (var part in Prefs.GetString(Key, "").Split(';'))
        {
            if (part.Length == 0) continue;
            int q = part.IndexOf('='), c = part.IndexOf(':');
            if (q > 0 && c > q && int.TryParse(part.Substring(q + 1, c - q - 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int s))
            {
                if (!double.TryParse(part.Substring(c + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out double b)) b = double.NaN;
                marks[part.Substring(0, q)] = new Mark { stars = System.Math.Max(0, System.Math.Min(3, s)), best = b };
            }
            else kept.Add(part);
        }
    }

    static void Save()
    {
        var sb = new System.Text.StringBuilder();
        foreach (var p in marks) sb.Append(p.Key).Append('=').Append(p.Value.stars).Append(':').Append(double.IsNaN(p.Value.best) ? "" : p.Value.best.ToString("R", CultureInfo.InvariantCulture)).Append(';');
        foreach (var k in kept) sb.Append(k).Append(';');
        Prefs.SetString(Key, sb.ToString()); Prefs.Save();
    }
}
