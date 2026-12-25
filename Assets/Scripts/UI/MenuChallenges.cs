// MenuChallenges.cs — the CHALLENGES page (Adi, Dec 13): three daily and three weekly challenges with their progress and a
// CLAIM button (XP), the streak at the top right. The logic and the save keys are in Career/Challenges.cs. The Home chip
// ("Today 1 / 3") is drawn by MenuHome (ChallengeChip). Nothing is built per frame: the strings live in the Items.
using UnityEngine;

public sealed partial class MenuUI
{
    const string KeyChallenges = "challenges";
    // the icons (Resources/Ui/UiChallenges.png, 4x4 cells, white; Tools/UiIcons/build_challenge_icons.py): a challenge's kind is its cell
    const int IcFlame = 8, IcSun = 9, IcCalendar = 10, IcCheck = 11, IcBolt = 12;
    static Texture2D icTex;
    static void ChIcon(Rect r, int cell, Color ink)
    {
        var ev = Event.current; if (ev != null && ev.type != EventType.Repaint) return;
        if (icTex == null) { icTex = Resources.Load<Texture2D>("Ui/UiChallenges"); if (icTex == null) return; }
        var oc = GUI.color; GUI.color = UiKit.TintOf(ink);
        GUI.DrawTextureWithTexCoords(r, icTex, new Rect((cell % 4) * 0.25f, 1f - (cell / 4 + 1) * 0.25f, 0.25f, 0.25f));
        GUI.color = oc;
    }
    static readonly Color ChGreen = new Color(0.37f, 0.62f, 0.43f), ChGreenDim = new Color(0.24f, 0.36f, 0.28f);

    // (Dec 25, Adi: the Earth menu's family) the page: CHALLENGES and the day's count, the three daily challenges as
    // plates of the dock's surface, the week's three on one plate under them, and the bottom row every page of the
    // family has: back (bottom left, its fixed place), a bar with the streak, the one coloured block (RACE NOW). The
    // Earth is the horizon behind (EarthHome.Backdrop). Rewards are gold, the rest follows the team colour.
    // Strings change only when a key does; nothing is built per frame.
    int chKey = -1; string chKick = "";
    static readonly string[] DailyNum = { "Today  \u00b7  1 of 3", "Today  \u00b7  2 of 3", "Today  \u00b7  3 of 3" };
    void ChallengeStrings()
    {
        int k = Challenges.DoneToday;
        if (k == chKey) return; chKey = k;
        chKick = Challenges.DoneToday >= Challenges.Count ? "Today  \u00b7  all done" : "Today  \u00b7  " + Challenges.DoneToday + " of " + Challenges.Count + " done";
    }
    internal void ShotChallenges() { GoPage(Page.Challenges); }   // DebugShots menu=challenges

    // one part's entry (0..1), parts one after another: slow enough to be felt (the same pace as Home's)
    static float ChIn(float since, int n) => UiKit.EaseOut((since - 0.09f * n - 0.05f) / 0.95f);

    void DrawChallengesPage()
    {
        Challenges.Refresh();
        ChallengeStrings();
        var f = Masthead(UiKit.NavChallenges);
        float since = UiKit.Since(KeyNav);
        earth.Backdrop(f, since, !CarModel.LowDetail);
        if (since < 2.6f) UiKit.Busy(0.1f);
        float x0 = f.x0 + U(14), x1 = f.x1 - U(14), W = x1 - x0, top = f.safe.y;

        // ---- the heading: the title, the day's count beside it, the time left on the right
        float e0 = ChIn(since, 0);
        UiKit.PushAlpha(e0);
        float hy = top + U(64) + (1f - e0) * U(10);
        float tw0 = UiKit.Width("CHALLENGES", UiKit.HeavyItalic, 22f);
        UiKit.Text(new Rect(x0 - U(1), hy, tw0 + U(8), U(28)), "CHALLENGES", UiKit.HeavyItalic, 22f, UiKit.Fg);
        UiKit.Text(new Rect(x0 + tw0 + U(14), hy + U(5), U(200), U(20)), chKick, UiKit.Semi, 10.5f, UiKit.InkSub);
        UiKit.Text(new Rect(x1 - U(200), hy + U(5), U(200), U(20)), Challenges.DailyLeft, UiKit.Semi, 10.5f, UiKit.InkSub, TextAnchor.MiddleRight);
        UiKit.PopAlpha();

        // ---- the bottom row first (its place is fixed), then the two bands share what is between
        float bh = U(52), by = f.bottom - U(38) - bh, sq = U(44), mw = Mathf.Min(U(170), W * 0.24f);
        float cy0 = top + U(98), cy1 = by - U(10), gap = U(8);
        float wh = Mathf.Clamp((cy1 - cy0) * 0.36f, U(56), U(74)), dh = cy1 - cy0 - gap - wh;
        Order(Challenges.Daily, ordD); Order(Challenges.Weekly, ordW);
        float dcw = (W - 2f * gap) / 3f;
        for (int i = 0; i < Challenges.Count; i++)
        {
            float ei = ChIn(since, 1 + i);
            UiKit.PushAlpha(ei);
            DailyCard(UiKit.Rise(new Rect(x0 + i * (dcw + gap), cy0, dcw, dh), ei, 14f), Challenges.Daily[ordD[i]], ordD[i], i, UiKit.EaseOut((since - 0.55f - 0.12f * i) / 0.9f));
            UiKit.PopAlpha();
        }
        float ew = ChIn(since, 4);
        UiKit.PushAlpha(ew);
        WeeklyBand(UiKit.Rise(new Rect(x0, cy0 + dh + gap, W, wh), ew, 14f), UiKit.EaseOut((since - 0.9f) / 0.9f));
        UiKit.PopAlpha();

        float eb = ChIn(since, 5);
        UiKit.PushAlpha(eb);
        float sy = by + (bh - sq) * 0.5f;
        if (EarthHome.Square(new Rect(x0, sy, sq, sq), UiKit.IconBack)) Back();
        StreakBar(UiKit.Rise(new Rect(x0 + sq + gap, by, W - sq - gap - mw - gap, bh), eb, 16f));
        if (EarthHome.Block(UiKit.Rise(new Rect(x1 - mw, by, mw, bh), eb, 16f), "RACE NOW")) GoPlay(StepMode, 1);
        UiKit.PopAlpha();
    }

    // the streak on the bottom bar: the flame, the days, what it gives; five steps to the full bonus (one lit per day)
    void StreakBar(Rect r)
    {
        if (Event.current.type != EventType.Repaint) return;
        UiKit.Shadow(r, 0f, 10f, 0.45f, 5f);
        EarthHome.Plate(r);
        bool on = Challenges.Streak > 0;
        float b = U(34);
        var box = new Rect(r.x + U(10), r.center.y - b * 0.5f, b, b);
        UiKit.Rect(box, UiKit.A(on ? CardGold : UiKit.Fg, on ? 0.16f : 0.07f));
        ChIcon(UiKit.Scale(box, 0.62f), IcFlame, on ? CardGold : UiKit.InkSub);
        float tx = box.xMax + U(9), px = r.xMax - U(14) - 5f * U(13) + U(4), tw = px - U(10) - tx;
        string ss = Challenges.StreakStr;
        UiKit.Text(new Rect(tx, r.center.y - U(15), tw, U(16)), on ? ss : "No streak yet", UiKit.HeavyItalic, 12.5f, UiKit.Fg);
        string sub = on ? "Day streak" : "A challenge a day starts one";
        UiKit.Text(new Rect(tx, r.center.y + U(1), tw, U(13)), sub, UiKit.Body, 9.4f, UiKit.InkSub);
        if (on && Challenges.StreakBonusStr.Length > 0) UiKit.Text(new Rect(tx + UiKit.Width(sub, UiKit.Body, 9.4f) + U(8), r.center.y + U(1), U(80), U(13)), Challenges.StreakBonusStr, UiKit.Heavy, 9f, CardGold);
        for (int i = 0; i < 5; i++) UiKit.Rect(new Rect(px + i * U(13), r.center.y - U(3), U(9), U(6)), i < Challenges.Streak ? CardGold : UiKit.PaperTrack);
    }

    // a daily challenge: its icon, "Today 1 of 3" and its state, the reward (or CLAIM) top right, the title, the bar
    void DailyCard(Rect r, Challenges.Item it, int idx, int pos, float grow)
    {
        bool done = it.Done, claimed = it.claimed, ready = it.Claimable;
        bool paint = Event.current.type == EventType.Repaint;
        float pad = U(12), iw = r.width - 2f * pad;
        if (paint)
        {
            EarthHome.Plate(r);
            if (ready) UiKit.Rect(new Rect(r.x, r.y, r.width, Mathf.Max(2f, Mathf.Round(U(2.5f)))), CardGold);   // the reward waiting
            float b = Mathf.Min(U(30), r.height * 0.3f);
            var box = new Rect(r.x + pad, r.y + pad, b, b);
            Color tone = done ? CardGold : UiKit.Team;
            UiKit.Rect(box, UiKit.A(claimed ? UiKit.Fg : tone, claimed ? 0.07f : 0.16f));
            ChIcon(UiKit.Scale(box, 0.66f), done ? IcCheck : it.kind, claimed ? UiKit.InkSub : tone);
            float kx = box.xMax + U(9);
            UiKit.Text(new Rect(kx, box.y - U(1), iw, U(15)), DailyNum[pos], UiKit.Semi, 9.6f, UiKit.InkSub);
            if (done) UiKit.Text(new Rect(kx, box.y + U(14), iw, U(13)), claimed ? "CLAIMED" : "DONE", UiKit.Heavy, 7.8f, claimed ? UiKit.InkMuted : CardGold);
            // the bar and the count along the bottom; the title (up to two lines) sits on them
            float my = r.yMax - pad - U(10), cw = U(46), mw = iw - cw;
            float frac = it.target > 0 ? (float)it.prog / it.target : 0f;
            UiKit.Meter(new Rect(r.x + pad, my + U(3), mw, Mathf.Max(2f, Mathf.Round(U(4f)))), frac * grow, done ? CardGold : UiKit.Fg);
            UiKit.Text(new Rect(r.x + pad + mw, my - U(3), cw, U(16)), it.count, UiKit.HeavyItalic, 9.4f, UiKit.InkSoft, TextAnchor.MiddleRight);
            float th = Mathf.Min(U(36), my - U(8) - (box.yMax + U(4))), ty = my - U(8) - th;
            float tsz = 13f; while (tsz > 9f && UiKit.Height(it.title, UiKit.HeavyItalic, tsz, iw) > th + 1f) tsz -= 0.5f;
            UiKit.Text(new Rect(r.x + pad - U(1), ty, iw, th), it.title, UiKit.HeavyItalic, tsz, claimed ? UiKit.InkSub : UiKit.Fg, TextAnchor.LowerLeft, true);
        }
        var rr = new Rect(r.xMax - pad - U(70), r.y + pad, U(70), U(24));
        if (ready) { if (ClaimBlock(rr)) Challenges.Claim(false, idx); }
        else if (paint) UiKit.Text(rr, it.reward, UiKit.HeavyItalic, 11f, claimed ? UiKit.InkMuted : CardGold, TextAnchor.UpperRight);
    }

    // CLAIM: a small block in gold (the reward's colour: the only gold button there is)
    static bool ClaimBlock(Rect r)
    {
        bool hit = UiKit.Press(r, true, out float p);
        if (Event.current.type == EventType.Repaint)
        {
            UiKit.Rect(UiKit.Scale(r, 1f - 0.04f * p), Color.Lerp(CardGold, UiKit.PressedOf(CardGold), p));
            UiKit.Text(r, "CLAIM", UiKit.HeavyItalic, 10f, UiKit.OnColor(CardGold), TextAnchor.MiddleCenter);
        }
        return hit;
    }

    // the week's three on one plate: "THIS WEEK" and the time left on the left, then a cell each (title, bar, count, reward)
    void WeeklyBand(Rect r, float grow)
    {
        bool paint = Event.current.type == EventType.Repaint;
        float lw = Mathf.Clamp(r.width * 0.15f, U(92), U(128)), cw = (r.width - lw) / 3f;
        if (paint)
        {
            EarthHome.Plate(r);
            float b = U(26);
            var box = new Rect(r.x + U(12), r.center.y - b * 0.5f, b, b);
            UiKit.Rect(box, UiKit.A(UiKit.Team, 0.16f));
            ChIcon(UiKit.Scale(box, 0.66f), IcCalendar, UiKit.Team);
            float tx = box.xMax + U(8), tw = r.x + lw - U(6) - tx;
            UiKit.Text(new Rect(tx, r.center.y - U(14), tw, U(15)), "THIS WEEK", UiKit.HeavyItalic, UiKit.Fit("THIS WEEK", UiKit.HeavyItalic, 11f, tw, 8f), UiKit.Fg);
            UiKit.Text(new Rect(tx, r.center.y + U(1), tw, U(12)), Challenges.WeeklyLeft, UiKit.Body, UiKit.Fit(Challenges.WeeklyLeft, UiKit.Body, 8.6f, tw, 6.5f), UiKit.InkSub);
        }
        for (int i = 0; i < Challenges.Count; i++)
        {
            var it = Challenges.Weekly[ordW[i]];
            var c = new Rect(r.x + lw + i * cw, r.y, cw, r.height);
            bool done = it.Done, claimed = it.claimed;
            float pad = U(12), iw = cw - 2f * pad, rw = U(62);
            if (paint)
            {
                UiKit.Rect(new Rect(c.x, c.y + U(12), UiKit.HairPx, c.height - U(24)), UiKit.A(Color.white, 0.10f));
                float tw1 = iw - rw - U(6);
                UiKit.Text(new Rect(c.x + pad, c.center.y - U(17), tw1, U(16)), it.title, UiKit.HeavyItalic, UiKit.Fit(it.title, UiKit.HeavyItalic, 10.5f, tw1, 7f), claimed ? UiKit.InkSub : UiKit.Fg);
                float frac = it.target > 0 ? (float)it.prog / it.target : 0f, cwd = U(44), mw = iw - cwd;
                UiKit.Meter(new Rect(c.x + pad, c.center.y + U(8), mw, Mathf.Max(2f, Mathf.Round(U(3.5f)))), frac * grow, done ? CardGold : UiKit.Fg);
                UiKit.Text(new Rect(c.x + pad + mw, c.center.y + U(2), cwd, U(16)), it.count, UiKit.HeavyItalic, 8.8f, UiKit.InkSoft, TextAnchor.MiddleRight);
            }
            var rr = new Rect(c.xMax - pad - rw, c.center.y - U(19), rw, U(20));
            if (it.Claimable) { if (ClaimBlock(rr)) Challenges.Claim(true, ordW[i]); }
            else if (paint) UiKit.Text(rr, claimed ? "CLAIMED" : it.reward, UiKit.HeavyItalic, 9.6f, claimed ? UiKit.InkMuted : CardGold, TextAnchor.MiddleRight);
        }
    }

    readonly int[] ordD = { 0, 1, 2 }, ordW = { 0, 1, 2 };
    static float OrderKey(Challenges.Item it) => it.Claimable ? -1f : it.claimed ? 2f : 1f - (it.target > 0 ? (float)it.prog / it.target : 0f);
    static void Order(Challenges.Item[] set, int[] ord)
    {
        for (int i = 0; i < ord.Length; i++) ord[i] = i;
        for (int i = 1; i < ord.Length; i++)
            for (int j = i; j > 0 && OrderKey(set[ord[j]]) < OrderKey(set[ord[j - 1]]); j--) { int t = ord[j]; ord[j] = ord[j - 1]; ord[j - 1] = t; }
    }
}
