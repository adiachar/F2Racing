// MenuCredits.cs — the licence credits as a splash before Home (Adi, Dec 6: "show it like a loading page before moving into
// the game instead of cluttering the home page"). Shown once per launch (MenuUI.Draw: Page.Start -> Page.Credits), about 4 s or
// until a tap, then Home. Nothing is drawn per frame beyond one wrapped text block and a bar; the text is a constant.
using UnityEngine;

public sealed partial class MenuUI
{
    static bool creditsDone;   // the splash was shown (or skipped) in this launch
    float creditsT0 = -1f;
    const float CreditsSecs = 5f, CreditsMinSecs = 1.5f;   // (Adi, Dec 17: "stay more so that people can read at least one line": 3 s -> 5 s, on a clock a slow frame cannot eat)
    float creditsT = -1f; int creditsTickFrame = -1;
    // // the logo stays at least ~1 s, a tap skips after that
    // the credits as rows: who made what, a short label and its licence line (the wording the licences ask for, unchanged)
    static readonly string[] CreditLine =
    {
        People.Credit.StartsWith("People: ") ? People.Credit.Substring(8) : People.Credit,
        CarModel.CarCredit, CarModel.WheelCredit, RealWorld.Attribution,
        "Phosphor Icons (MIT licence), Lucide (ISC licence) and Material Symbols (Apache 2.0 licence). Flags: flag-icons by Panayiotis Lipiridis (MIT licence).",
    };
    // (Adi, Dec 19: "one paragraph with center align") the rows as one paragraph: "People: ...  ·  Car: ..."
    static readonly string CreditPara = "People: " + CreditLine[0] + "  \u00b7  Car: " + CreditLine[1] + "  \u00b7  Wheel: " + CreditLine[2] + "  \u00b7  Map: " + CreditLine[3] + "  \u00b7  Icons: " + CreditLine[4];
    const string CreditsKicker = "C R E D I T S";
    float creditHW = -1f, creditHSize, creditHSum;

    float introEnd = -1f, introT = -1f, introWait0 = -1f; int introClockFrame = -1, introWaitFrame = -1, introCalm; bool introGo;   // when the logo intro ended (or was skipped): the credits run from then
    void DrawCredits()
    {
        float sw = Screen.width, sh = Screen.height, now = Time.unscaledTime;
        // (Adi, Dec 17; new logo Dec 24) first the logo intro: REAL, GRID, then GP on its plate (GameLogo.cs; a tap skips it from 3 s)
        if (introEnd < 0f)
        {
            // the intro's own clock (GameLogo.Tick: never more than 1/30 s a frame). It starts only once the launch has
            // settled (Adi, Dec 17: "too slow and laggy"): the logo's textures are decoded and two frames in a row
            // came in under 40 ms, or 1.5 s have gone by; until then the plain dark page shows
            if (!introGo && Event.current.type == EventType.Repaint && introWaitFrame != Time.frameCount)
            {
                introWaitFrame = Time.frameCount;
                if (introWait0 < 0f) introWait0 = now;
                introCalm = GameLogo.Ready && Time.unscaledDeltaTime < 0.04f ? introCalm + 1 : 0;
                if (GameLogo.Ready && (introCalm >= 2 || now - introWait0 > 1.5f)) introGo = true;
            }
            if (introGo) GameLogo.Tick(ref introT, ref introClockFrame);
            float it = Mathf.Max(0f, introT);
            var ie = Event.current;
            bool skip = it > GameLogo.IntroSkipFrom && ie != null && (ie.type == EventType.MouseDown || ie.type == EventType.TouchDown);
            if (skip) ie.Use();
            if (it < GameLogo.IntroSecs && !skip)
            {
                GameLogo.Intro(new Rect(0f, 0f, sw, sh), it);
                UiKit.Busy(0.1f);   // (60 Hz: the car and the words move)
                return;
            }
            introEnd = now;   // (the logo's textures stay for the credits' top: released when they close)
        }
        // the credits' own clock (GameLogo.Tick: at most 1/30 s a frame, so the Home studio loading behind cannot skip them)
        GameLogo.Tick(ref creditsT, ref creditsTickFrame);
        float ct = Mathf.Max(0f, creditsT);
        // (Adi, Dec 19) black like the intro before it: the logo and the game's name at the top centre, then the credits as
        // one centred paragraph, the bar and the way out under it; the whole block centred on the screen
        UiKit.PaperPage();
        UiKit.Rect(new Rect(0f, 0f, sw, sh), GameLogo.Bg);   // (the logo intro's own page colour: no jump between the two)
        var f = UiKit.PaperFrame(72f);
        float a = UiKit.EaseOut(ct / 0.4f);
        UiKit.Busy(0.1f);
        UiKit.PushAlpha(a);
        float w = Mathf.Min(f.w * 0.78f, U(560)), lh0 = U(52), gapK = U(12), gapP = U(22), barGap = U(26);
        if (creditHW != w)
        {
            // the paragraph's height for this width (once; smaller type only if the block would not fit)
            creditHW = w; creditHSize = 9.2f;
            float availH = sh - f.safe.y * 2f - lh0 - gapK - gapP - barGap - U(40);
            while (true)
            {
                creditHSum = UiKit.Height(CreditPara, UiKit.Body, creditHSize, w);
                if (creditHSum <= availH || creditHSize <= 6f) break;
                creditHSize -= 0.3f;
            }
        }
        float blockH = lh0 + gapK + U(12) + gapP + creditHSum + barGap + U(26);
        float top = Mathf.Round((sh - blockH) * 0.5f) + U(6) * (1f - a), cx = sw * 0.5f;
        GameLogo.Stacked(cx, top, lh0, 1f);
        float y = top + lh0 + gapK;
        UiKit.Text(new Rect(cx - w * 0.5f, y, w, U(12)), CreditsKicker, UiKit.Heavy, 7.6f, UiKit.InkMuted, TextAnchor.MiddleCenter);
        y += U(12) + gapP;
        float pa = UiKit.EaseOut((ct - 0.2f) / 0.5f);
        UiKit.PushAlpha(pa);
        UiKit.Text(new Rect(cx - w * 0.5f, y, w, creditHSum + U(2)), CreditPara, UiKit.Body, creditHSize, UiKit.InkSub, TextAnchor.UpperCenter, true);
        UiKit.PopAlpha();
        y += creditHSum + barGap;
        // a thin bar filling over the splash, and the way out
        float bw = U(220), bx = cx - bw * 0.5f, bh = Mathf.Max(2f, Mathf.Round(U(2f)));
        UiKit.Slant(new Rect(bx, y, bw, bh), UiKit.Chip);
        UiKit.Slant(new Rect(bx, y, Mathf.Max(bh, bw * Mathf.Clamp01(ct / CreditsSecs)), bh), UiKit.Team);
        UiKit.Text(new Rect(cx - w * 0.5f, y + U(6), w, U(16)), "Tap to continue", UiKit.Body, 8.4f, UiKit.A(UiKit.InkMuted, Mathf.Clamp01((ct - CreditsMinSecs) * 4f)), TextAnchor.MiddleCenter);
        UiKit.PopAlpha();
        var e = Event.current;
        bool tap = ct > CreditsMinSecs && e != null && (e.type == EventType.MouseDown || e.type == EventType.TouchDown);
        if (tap) e.Use();
        if (tap || ct > CreditsSecs) { GameLogo.Release(); AfterSplash(); }
    }
}
