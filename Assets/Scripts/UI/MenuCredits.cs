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
    static readonly string[] CreditLabel = { "PEOPLE", "CAR", "WHEEL", "MAP", "ICONS" };
    static readonly string[] CreditLine =
    {
        People.Credit.StartsWith("People: ") ? People.Credit.Substring(8) : People.Credit,
        CarModel.CarCredit, CarModel.WheelCredit, RealWorld.Attribution,
        "Phosphor Icons (MIT licence), Lucide (ISC licence) and Material Symbols (Apache 2.0 licence). Flags: flag-icons by Panayiotis Lipiridis (MIT licence).",
    };
    readonly float[] creditH = new float[5]; float creditHW = -1f, creditHSize, creditHSum;

    float introEnd = -1f, introT = -1f, introWait0 = -1f; int introClockFrame = -1, introWaitFrame = -1, introCalm; bool introGo;   // when the logo intro ended (or was skipped): the credits run from then
    void DrawCredits()
    {
        float sw = Screen.width, sh = Screen.height, now = Time.unscaledTime;
        // (Adi, Dec 17) first the RGG logo intro, at the approved cut's speed, held a second longer (RggLogo.cs; a tap skips it from 2 s)
        if (introEnd < 0f)
        {
            // the intro's own clock (RggLogo.Tick: never more than 1/30 s a frame). It starts only once the launch has
            // settled (Adi, Dec 17: "too slow and laggy"): the logo's textures are decoded and two frames in a row
            // came in under 40 ms, or 1.5 s have gone by; until then the plain dark page shows
            if (!introGo && Event.current.type == EventType.Repaint && introWaitFrame != Time.frameCount)
            {
                introWaitFrame = Time.frameCount;
                if (introWait0 < 0f) introWait0 = now;
                introCalm = RggLogo.Ready && Time.unscaledDeltaTime < 0.04f ? introCalm + 1 : 0;
                if (RggLogo.Ready && (introCalm >= 2 || now - introWait0 > 1.5f)) introGo = true;
            }
            if (introGo) RggLogo.Tick(ref introT, ref introClockFrame);
            float it = Mathf.Max(0f, introT);
            var ie = Event.current;
            bool skip = it > RggLogo.IntroSkipFrom && ie != null && (ie.type == EventType.MouseDown || ie.type == EventType.TouchDown);
            if (skip) ie.Use();
            if (it < RggLogo.IntroSecs && !skip)
            {
                RggLogo.Intro(new Rect(0f, 0f, sw, sh), it);
                UiKit.Busy(0.1f);   // (60 Hz: the car and the words move)
                return;
            }
            introEnd = now; RggLogo.Release();
        }
        // the credits' own clock (RggLogo.Tick: at most 1/30 s a frame, so the Home studio loading behind cannot skip them)
        RggLogo.Tick(ref creditsT, ref creditsTickFrame);
        float ct = Mathf.Max(0f, creditsT);
        // (Adi, Dec 17: "not formatted properly ... not professional") black like the intro before it; one block in the
        // middle of the screen: the logo and a CREDITS kicker, a hairline, then a row per credit (label left, line right),
        // all on one left edge
        UiKit.PaperPage();
        UiKit.Rect(new Rect(0f, 0f, sw, sh), Color.black);
        var f = UiKit.PaperFrame(72f);
        float a = UiKit.EaseOut(ct / 0.4f);
        UiKit.Busy(0.1f);
        UiKit.PushAlpha(a);
        float w = Mathf.Min(f.w * 0.86f, U(520)), labW = U(64), gap = U(11), headH = U(44);
        float availH = sh - f.safe.y * 2f - U(70) - headH;
        if (creditHW != w)
        {
            // the rows' heights for this width (once; smaller type only if the block would not fit)
            creditHW = w; creditHSize = 9.6f;
            while (true)
            {
                creditHSum = 0f;
                for (int i = 0; i < CreditLine.Length; i++) { creditH[i] = UiKit.Height(CreditLine[i], UiKit.Body, creditHSize, w - labW); creditHSum += creditH[i] + gap * 2f; }
                if (creditHSum <= availH || creditHSize <= 6f) break;
                creditHSize -= 0.3f;
            }
        }
        float x = Mathf.Round(sw * 0.5f - w * 0.5f), top = Mathf.Round((sh - U(40)) * 0.5f - (headH + creditHSum) * 0.5f) + U(8) * (1f - a);
        float lh = U(22), lw = RggLogo.SymbolWidth(lh);
        RggLogo.Symbol(new Rect(x, top, lw, lh));
        UiKit.Text(new Rect(x, top, w, lh), "CREDITS", UiKit.Heavy, 8.6f, UiKit.InkMuted, TextAnchor.MiddleRight);
        float y = top + headH - gap;
        for (int i = 0; i < CreditLine.Length; i++)
        {
            UiKit.Rect(new Rect(x, Mathf.Round(y), w, 1f), UiKit.PaperTrack);
            y += gap;
            UiKit.Text(new Rect(x, y, labW, U(14)), CreditLabel[i], UiKit.Heavy, 7.8f, UiKit.InkMuted, TextAnchor.UpperLeft);
            UiKit.Text(new Rect(x + labW, y - U(1), w - labW, creditH[i] + U(2)), CreditLine[i], UiKit.Body, creditHSize, UiKit.InkSub, TextAnchor.UpperLeft, true);
            y += creditH[i] + gap;
        }
        // a thin bar filling over the splash, and the way out
        float bw = w, bx = x, by = sh - f.safe.y - U(34), bh = Mathf.Max(2f, Mathf.Round(U(2f)));
        UiKit.Slant(new Rect(bx, by, bw, bh), UiKit.Chip);
        UiKit.Slant(new Rect(bx, by, Mathf.Max(bh, bw * Mathf.Clamp01(ct / CreditsSecs)), bh), UiKit.Fg);
        UiKit.Text(new Rect(x, by + U(8), w, U(16)), "Tap to continue", UiKit.Body, 8.6f, UiKit.A(UiKit.InkMuted, Mathf.Clamp01((ct - CreditsMinSecs) * 4f)), TextAnchor.MiddleCenter);
        UiKit.PopAlpha();
        var e = Event.current;
        bool tap = ct > CreditsMinSecs && e != null && (e.type == EventType.MouseDown || e.type == EventType.TouchDown);
        if (tap) e.Use();
        if (tap || ct > CreditsSecs) AfterSplash();
    }
}
