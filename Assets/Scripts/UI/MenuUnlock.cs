// MenuUnlock.cs — the badge unlock (Adi, Dec 19: "after unlocking each badge i want that animation after the race ...
// only that animation of transitioning from old badge to the new badge"). After the progress reveal, before the results
// table, once per badge won in that race (a driver rating grade up, a safety rating grade up): the old badge settles in,
// charges up (a glow, a small shake), a white flash, the old badge breaks away and the new one punches in and settles,
// light rays turn slowly behind it, then NEW BADGE, its name and what comes next. A tap skips to the end, the next tap
// goes on. Menu only (the results page): nothing of it runs in a race. Strings are made once when it starts.
using UnityEngine;

public sealed partial class MenuUI
{
    const float UnlockEnd = 2.2f;
    int unlockN, unlockI; float unlockAt, unlockFixed = -1f;
    readonly int[] unlockOld = new int[2], unlockNew = new int[2];
    readonly string[] unlockKick = new string[2], unlockName = new string[2], unlockNext = new string[2];
    const string UnlockTag = "NEW BADGE", UnlockTap = "Tap to continue";

    // after the reveal: queue a badge for each rating that went up a grade in this race
    void StartUnlocks()
    {
        unlockN = 0; unlockI = 0; unlockFixed = -1f;
        var o = MenuProfile.Last; if (o == null) return;
        if (o.drGradeAfter > o.drGradeBefore) AddUnlock(0, o.drGradeBefore, o.drGradeAfter);
        if (o.gradeAfter < o.gradeBefore) AddUnlock(1, 5 - o.gradeBefore, 5 - o.gradeAfter);   // (Progression.Grades runs S6 .. S1)
        unlockAt = Time.unscaledTime;
    }
    void AddUnlock(int row, int from, int to)
    {
        if (unlockN >= 2) return;
        BadgeStrings();
        int i = unlockN++;
        from = Mathf.Clamp(from, 0, 5); to = Mathf.Clamp(to, 0, 5);
        unlockOld[i] = (row == 0 ? UiKit.BadgeDr : UiKit.BadgeSr) + from;
        unlockNew[i] = (row == 0 ? UiKit.BadgeDr : UiKit.BadgeSr) + to;
        unlockKick[i] = BadgeRowKick[row];
        unlockName[i] = row == 0 ? DrNames[to] + "  " + DriverRating.Grades[to] : SrNames[to];
        unlockNext[i] = to >= 5 ? "Top badge. You made it."
                      : row == 0 ? "Next:  " + DrNames[to + 1] + "  " + DriverRating.Grades[to + 1] + "  at  " + drNeed[to + 1]
                      : "Next:  " + SrNames[to + 1] + "  at  " + SrNeed[to + 1];
    }

    static float Ease3(float x) { x = Mathf.Clamp01(x); float y = 1f - x; return 1f - y * y * y; }

    void DrawUnlock()
    {
        float sw = Screen.width, sh = Screen.height;
        UiKit.PaperPage();
        var f = UiKit.PaperFrame(72f);
        int i = unlockI;
        float t = unlockFixed >= 0f ? unlockFixed : Time.unscaledTime - unlockAt;
        if (t < UnlockEnd + 0.4f) UiKit.Busy(0.1f);   // (60 Hz while it moves)
        float cx = sw * 0.5f, top = f.safe.y;
        float bs = U(118), by = top + U(84);
        var c = new Vector2(cx, by + bs * 0.5f);

        // the rays behind the new badge (UiKit.Rays: the game's own texture), turning slowly
        // (8 soft beams through the centre, the glow texture stretched thin, so 16 rays; a soft glow under them)
        if (t >= 1f)
        {
            float ra = Mathf.Min(1f, (t - 1f) / 0.5f), len = bs * 3.4f, th = bs * 0.22f;
            UiKit.Rays(Sq(c, bs * 2.4f), UiKit.Fg, 0.22f * ra, true);
            var m = GUI.matrix;
            GUIUtility.RotateAroundPivot(t * 8f, c);
            for (int k = 0; k < 8; k++)
            {
                UiKit.Rays(new Rect(c.x - len * 0.5f, c.y - th * 0.5f, len, th), UiKit.Fg, 0.2f * ra, true);
                GUIUtility.RotateAroundPivot(22.5f, c);
            }
            GUI.matrix = m;
        }
        // the old badge: in, charging up (glow, shake), then breaking away bigger and fading
        float oa = Mathf.Min(1f, t / 0.3f), os = 0.85f + 0.15f * Ease3(t / 0.5f), shake = 0f, glow = 0f;
        if (t > 0.5f && t < 1f) { float k = (t - 0.5f) / 0.5f; shake = Mathf.Sin(t * 70f) * U(3f) * k; glow = k; os = 1f + 0.06f * k; }
        if (t >= 1f) { float k = (t - 1f) / 0.35f; oa = Mathf.Max(0f, 1f - k * 1.4f); os = 1f + 0.5f * Ease3(k); }
        if (oa > 0.001f)
        {
            if (glow > 0.001f) UiKit.Rays(Sq(c, bs * 1.6f), Color.white, 0.5f * glow, true);
            UiKit.PushAlpha(oa);
            UiKit.Badge(Sq(new Vector2(c.x + shake, c.y), bs * os), unlockOld[i]);
            UiKit.PopAlpha();
        }
        // the new badge: punches in at 1.35x and settles
        if (t >= 1f)
        {
            float k = (t - 1f) / 0.45f, na = Mathf.Min(1f, k * 3f), ns = 1.35f - 0.35f * Ease3(k);
            UiKit.PushAlpha(na);
            UiKit.Badge(Sq(c, bs * ns), unlockNew[i]);
            UiKit.PopAlpha();
        }
        // the flash
        if (t >= 1f && t < 1.25f) UiKit.Rect(new Rect(0f, 0f, sw, sh), UiKit.A(Color.white, 0.55f * (1f - (t - 1f) / 0.25f)));

        // the words: the ladder at once, NEW BADGE with the new one, then its name, what is next, and the hint
        UiKit.PushAlpha(Mathf.Clamp01(t / 0.4f));
        UiKit.Text(new Rect(f.x0, top + U(46), f.w, U(14)), unlockKick[i], UiKit.Heavy, 7.8f, UiKit.InkSub, TextAnchor.MiddleCenter);
        UiKit.PopAlpha();
        float ta = Mathf.Clamp01((t - 1.2f) / 0.25f);
        if (ta > 0.001f)
        {
            UiKit.PushAlpha(ta);
            float tw = U(78), th = U(15), pop = 1f + 0.4f * (1f - Ease3((t - 1.2f) / 0.3f));
            var tr = UiKit.Scale(new Rect(cx - tw * 0.5f, top + U(64), tw, th), pop);
            UiKit.Slant(tr, UiKit.Red);
            UiKit.Text(tr, UnlockTag, UiKit.HeavyItalic, 8f, Color.white, TextAnchor.MiddleCenter);
            UiKit.PopAlpha();
        }
        float ny = by + bs + U(22);
        UiKit.PushAlpha(Mathf.Clamp01((t - 1.3f) / 0.3f));
        UiKit.Text(new Rect(f.x0, ny, f.w, U(30)), unlockName[i], UiKit.HeavyItalic, 22f, UiKit.Fg, TextAnchor.MiddleCenter);
        UiKit.PopAlpha();
        UiKit.PushAlpha(Mathf.Clamp01((t - 1.6f) / 0.3f));
        UiKit.Text(new Rect(f.x0, ny + U(30), f.w, U(16)), unlockNext[i], UiKit.Body, 10f, UiKit.InkSub, TextAnchor.MiddleCenter);
        UiKit.PopAlpha();
        UiKit.PushAlpha(Mathf.Clamp01((t - 2f) / 0.3f));
        UiKit.Text(new Rect(f.x0, f.actY - U(8), f.w, U(16)), UnlockTap, UiKit.Body, 9f, UiKit.InkMuted, TextAnchor.MiddleCenter);
        UiKit.PopAlpha();

        // a tap: to the end, then the next badge (or the results table)
        if (UiKit.Press(new Rect(0, 0, sw, sh), true, out _))
        {
            GUIUtility.hotControl = 0;
            if (t < UnlockEnd) { if (unlockFixed >= 0f) unlockFixed = UnlockEnd; else unlockAt = Time.unscaledTime - UnlockEnd; }
            else { unlockI++; unlockAt = Time.unscaledTime; unlockFixed = -1f; }
        }
    }
    static Rect Sq(Vector2 c, float s) => new Rect(c.x - s * 0.5f, c.y - s * 0.5f, s, s);

    // shot mode (DebugShots menu=unlock ut=seconds urow=0|1): the unlock frozen ut seconds in, on a made-up grade up
    internal void ShotUnlock(float t, int row)
    {
        page = Page.Results; reveal = false; SessionFade.Cancel();
        unlockN = 0; unlockI = 0;
        if (row == 1) AddUnlock(1, 3, 4); else AddUnlock(0, 0, 1);
        unlockAt = Time.unscaledTime; unlockFixed = t;
    }
}
