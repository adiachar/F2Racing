// CareerScreens.cs — the career's chapter page in the Earth menu's look (Adi, Dec 22-25: career mode with chapters,
// events and a rival; "premium, visual, not text heavy"; restrained celebrations). One page: the chapter on the left
// (its circuit's outline, the rival, the stars won), its events as plates on the right (three marks each, gold when
// won; the rival race locked until enough are), and the bottom row of the family: back in its fixed place, a bar with
// the chosen event's targets (or the result just driven), the one coloured block (START / CONTINUE).
//  * The rules, the data and the saves are Career/CareerMode.cs (AI and race flow lane). This class only reads them.
//  * MenuUI owns the navigation: Draw() says what was tapped (Tap*). Nothing here knows MenuUI.
//  * No allocation per frame: every string is built in Open() / Read(), when the page opens or a result comes in.
using UnityEngine;

public sealed class CareerScreens
{
    public const int TapNone = 0, TapBack = 1, TapStart = 2, TapRetry = 3;
    static readonly Color Gold = new Color(0.85f, 0.69f, 0.33f);
    static readonly string[] ChapterNo = { "Chapter 1", "Chapter 2", "Chapter 3", "Chapter 4", "Chapter 5", "Chapter 6", "Chapter 7", "Chapter 8", "Chapter 9" };

    int ch, sel; bool result; float resT0;
    string[] title, target, best; int[] stars; bool[] open;
    string rivalLine = "", starsLine = "", needLine = "", resLine = "", resSub = "";
    int chStars, chMax, chNeed;

    public int Chapter => ch;
    public int Selected => sel;

    // the page opens; withResult: an event has just ended (CareerMode.LastResult)
    public void Open(bool withResult)
    {
        var r = withResult ? CareerMode.LastResult : null;
        if (r != null) { ch = Mathf.Clamp(r.chapter, 0, CareerMode.Chapters.Length - 1); sel = r.ev; }
        else { ch = 0; for (int c = 0; c < CareerMode.Chapters.Length; c++) if (CareerMode.ChapterOpen(c)) ch = c; }
        Read();
        if (r == null)
        {   // the first event that still has stars to win (the rival race once it is open)
            sel = 0;
            for (int e = 0; e < stars.Length; e++) if (open[e] && stars[e] < (e == stars.Length - 1 ? 1 : 3)) { sel = e; break; }
        }
        sel = Mathf.Clamp(sel, 0, stars.Length - 1);
        result = r != null; resT0 = Time.unscaledTime;
        if (r != null)
        {
            var ev = CareerMode.Events(ch)[sel];
            resLine = r.why != null ? r.why : ev.IsRival ? (r.won ? "Rival beaten" : "Not this time") : r.value + (r.newBest ? "   New best" : "");
            resSub = r.chapterWon ? "Chapter won" : r.rivalOpened ? "The rival race is open" : r.xp > 0 ? "+" + r.xp + " XP" : r.best != null && !ev.IsRival ? "Best " + r.best : "";
        }
    }

    void Read()
    {
        var evs = CareerMode.Events(ch); int n = evs.Length;
        if (title == null || title.Length != n) { title = new string[n]; target = new string[n]; best = new string[n]; stars = new int[n]; open = new bool[n]; }
        for (int e = 0; e < n; e++)
        {
            title[e] = evs[e].Title.ToUpperInvariant();
            stars[e] = CareerMode.Stars(ch, e); open[e] = CareerMode.Open(ch, e);
            var t = CareerMode.Targets(ch, e);
            target[e] = t.Length == 0 ? "Beat " + CareerMode.Chapters[ch].rival : string.Join("   ", t) + "   " + evs[e].Unit;
            string b = CareerMode.Best(ch, e);
            best[e] = b != null ? "Best " + b : "";
        }
        var c = CareerMode.Chapters[ch];
        chStars = CareerMode.ChapterStars(ch); chMax = c.MaxStars; chNeed = c.StarsForRival;
        rivalLine = "Rival  \u00b7  " + c.rival;
        starsLine = chStars + " / " + chMax;
        needLine = CareerMode.Won(ch) ? "Chapter won" : chStars >= chNeed ? "The rival race is open" : (chNeed - chStars) + " more to race " + c.rival;
    }

    static float In(float since, int n) => UiKit.EaseOut((since - 0.09f * n - 0.05f) / 0.95f);

    // three marks (one for the rival race): gold when won
    static void Marks(float x, float y, int won, int of, float show)
    {
        float w = UiKit.U(12), h = UiKit.U(6), g = UiKit.U(4);
        for (int i = 0; i < of; i++) UiKit.Slant(new Rect(x + i * (w + g), y, w, h), i < won && show > i * 0.25f ? Gold : UiKit.PaperTrack);
    }

    // name: the circuit's name in capitals; thumb: its outline (null until it is made)
    public int Draw(UiKit.Frame f, float since, string name, Texture2D thumb)
    {
        if (title == null) Open(false);
        int tap = TapNone;
        bool paint = Event.current.type == EventType.Repaint;
        if (since < 2.6f || (result && Time.unscaledTime - resT0 < 2.6f)) UiKit.Busy(0.1f);
        float U1 = UiKit.U(1), x0 = f.x0 + 14f * U1, x1 = f.x1 - 14f * U1, W = x1 - x0, top = f.safe.y;
        float bh = 52f * U1, by = f.bottom - 38f * U1 - bh, sq = 44f * U1, gap = 8f * U1, mw = Mathf.Min(170f * U1, W * 0.24f);
        float cy0 = top + 70f * U1, cy1 = by - 10f * U1;

        // ---- left: the chapter
        float lw = Mathf.Min(250f * U1, W * 0.31f);
        float e0 = In(since, 0);
        UiKit.PushAlpha(e0);
        var box = UiKit.Rise(new Rect(x0, cy0, lw, cy1 - cy0), e0, 14f);
        if (paint)
        {
            EarthHome.Plate(box);
            float px = box.x + 14f * U1, pw = lw - 28f * U1;
            UiKit.Text(new Rect(px, box.y + 10f * U1, pw, 16f * U1), ChapterNo[Mathf.Min(ch, ChapterNo.Length - 1)], UiKit.Semi, 10.5f, UiKit.InkSub);
            UiKit.Text(new Rect(px - 1f * U1, box.y + 26f * U1, pw, 34f * U1), name, UiKit.HeavyItalic, UiKit.Fit(name, UiKit.HeavyItalic, 26f, pw, 13f), UiKit.Fg);
            UiKit.Text(new Rect(px, box.y + 60f * U1, pw, 14f * U1), rivalLine, UiKit.Body, 9.6f, UiKit.InkSoft);
            // the stars won, and how many open the rival race
            float sy = box.yMax - 44f * U1;
            float sw = UiKit.Width(starsLine, UiKit.HeavyItalic, 18f);
            UiKit.Text(new Rect(px, sy, sw + 6f * U1, 22f * U1), starsLine, UiKit.HeavyItalic, 18f, Gold);
            UiKit.Text(new Rect(px + sw + 10f * U1, sy + 3f * U1, pw - sw - 10f * U1, 18f * U1), needLine, UiKit.Body, UiKit.Fit(needLine, UiKit.Body, 9.2f, pw - sw - 10f * U1, 7f), UiKit.InkSub);
            UiKit.Meter(new Rect(px, sy + 27f * U1, pw, Mathf.Max(2f, Mathf.Round(4f * U1))), chMax > 0 ? chStars / (float)chMax * UiKit.EaseOut((since - 0.6f) / 0.9f) : 0f, Gold);
            if (thumb != null)
            {
                float ty = box.y + 80f * U1, th0 = sy - 8f * U1 - ty, a = thumb.width / (float)Mathf.Max(1, thumb.height);
                float tw = Mathf.Min(pw, th0 * a), th = tw / a;
                if (th0 > 20f * U1) GUI.DrawTexture(new Rect(box.center.x - tw * 0.5f, ty + (th0 - th) * 0.5f, tw, th), thumb, ScaleMode.StretchToFill, true, 0f, UiKit.TintOf(UiKit.Fg), 0f, 0f);
            }
        }
        UiKit.PopAlpha();

        // ---- right: the events, two to a row; the rival race last, the full width
        float rx = x0 + lw + gap, RW = x1 - rx;
        int n = title.Length, tasks = n - 1, rows = (tasks + 1) / 2;
        float rivalH = Mathf.Min(54f * U1, (cy1 - cy0) * 0.26f), eh = (cy1 - cy0 - rivalH - gap * rows) / Mathf.Max(1, rows), ew = (RW - gap) * 0.5f;
        for (int e = 0; e < n; e++)
        {
            bool rival = e == n - 1;
            float ee = In(since, 1 + e);
            UiKit.PushAlpha(ee);
            var r = rival ? new Rect(rx, cy1 - rivalH, RW, rivalH) : new Rect(rx + (e % 2) * (ew + gap), cy0 + (e / 2) * (eh + gap), ew, eh);
            r = UiKit.Rise(r, ee, 14f);
            bool hit = UiKit.Press(r, open[e], out float p);
            if (paint)
            {
                EarthHome.Plate(r, false);
                if (p > 0.01f) UiKit.Rect(r, UiKit.A(Color.white, 0.05f * p));
                if (!open[e]) UiKit.PushAlpha(0.45f);
                float px = r.x + 12f * U1, pw = r.width - 24f * U1;
                if (rival)
                {
                    UiKit.Text(new Rect(px, r.center.y - 16f * U1, pw * 0.6f, 18f * U1), title[e], UiKit.HeavyItalic, 13f, UiKit.Fg);
                    UiKit.Text(new Rect(px, r.center.y + 2f * U1, pw * 0.7f, 14f * U1), open[e] ? target[e] : needLine, UiKit.Body, 9.2f, UiKit.InkSub);
                    Marks(r.xMax - 12f * U1 - 12f * U1, r.center.y - 3f * U1, stars[e], 1, 9f);
                }
                else
                {
                    UiKit.Text(new Rect(px, r.y + 9f * U1, pw - 52f * U1, 18f * U1), title[e], UiKit.HeavyItalic, UiKit.Fit(title[e], UiKit.HeavyItalic, 12.5f, pw - 52f * U1, 9f), UiKit.Fg);
                    Marks(r.xMax - 12f * U1 - 44f * U1, r.y + 15f * U1, stars[e], 3, result && e == sel ? (Time.unscaledTime - resT0 - 0.5f) * 2f : 9f);
                    UiKit.Text(new Rect(px, r.yMax - 36f * U1, pw, 14f * U1), target[e], UiKit.Body, UiKit.Fit(target[e], UiKit.Body, 9.2f, pw, 6.5f), UiKit.InkSub);
                    UiKit.Text(new Rect(px, r.yMax - 22f * U1, pw, 14f * U1), best[e], UiKit.Semi, 9.2f, UiKit.InkSoft);
                }
                if (!open[e]) UiKit.PopAlpha();
                if (e == sel) UiKit.Rect(new Rect(r.x, r.yMax - 2.5f * U1, r.width, 2.5f * U1), UiKit.Team);
            }
            UiKit.PopAlpha();
            if (hit && open[e]) { if (e == sel && !result) tap = TapStart; sel = e; result = false; }
        }

        // ---- bottom: back in its fixed place, the chosen event (or the result just driven), the one coloured block
        float eb = In(since, 6);
        UiKit.PushAlpha(eb);
        if (EarthHome.Square(new Rect(x0, by + (bh - sq) * 0.5f, sq, sq), UiKit.IconBack)) tap = TapBack;
        float rw = result ? sq + gap : 0f;
        var bar = UiKit.Rise(new Rect(x0 + sq + gap, by, W - sq - gap - mw - gap - rw, bh), eb, 16f);
        if (paint)
        {
            EarthHome.Plate(bar);
            float px = bar.x + 14f * U1, pw = bar.width - 28f * U1;
            string a = result ? resLine : title[sel], b = result ? resSub : target[sel];
            UiKit.Text(new Rect(px, bar.center.y - 15f * U1, pw, 16f * U1), a, UiKit.HeavyItalic, UiKit.Fit(a, UiKit.HeavyItalic, 12.5f, pw, 9f), UiKit.Fg);
            UiKit.Text(new Rect(px, bar.center.y + 1f * U1, pw, 13f * U1), b, UiKit.Body, UiKit.Fit(b, UiKit.Body, 9.4f, pw, 7f), result ? Gold : UiKit.InkSub);
        }
        if (result && EarthHome.Square(new Rect(bar.xMax + gap, by + (bh - sq) * 0.5f, sq, sq), UiKit.IconArrow)) tap = TapRetry;
        if (EarthHome.Block(UiKit.Rise(new Rect(x1 - mw, by, mw, bh), eb, 16f), result ? "CONTINUE" : "START"))
        {
            if (result) { result = false; Read(); }
            else if (open[sel]) tap = TapStart;
        }
        UiKit.PopAlpha();
        return tap;
    }
}
