// MenuCredits.cs — the licence credits as a splash before Home (Adi, Dec 6: "show it like a loading page before moving into
// the game instead of cluttering the home page"). Shown once per launch (MenuUI.Draw: Page.Start -> Page.Credits), about 4 s or
// until a tap, then Home. Nothing is drawn per frame beyond one wrapped text block and a bar; the text is a constant.
using UnityEngine;

public sealed partial class MenuUI
{
    static bool creditsDone;   // the splash was shown (or skipped) in this launch
    float creditsT0 = -1f;
    const float CreditsSecs = 3f, CreditsMinSecs = 1.2f; // the logo stays at least ~1 s, a tap skips after that
    const string CreditsText = People.Credit + "\n\n" + CarModel.CarCredit + "\n\n" + CarModel.WheelCredit + "\n\n" + RealWorld.Attribution
        + "\n\nIcons: Phosphor Icons (MIT licence), Lucide (ISC licence) and Material Symbols (Apache 2.0 licence). Flags: flag-icons by Panayiotis Lipiridis (MIT licence).";

    float introEnd = -1f, introT = -1f; int introClockFrame = -1;   // when the logo intro ended (or was skipped): the credits run from then
    void DrawCredits()
    {
        float sw = Screen.width, sh = Screen.height, now = Time.unscaledTime;
        // (Adi, Dec 17) first the RGG logo intro, slow enough to remember (RggLogo.cs; a tap skips it from 3 s)
        if (introEnd < 0f)
        {
            // the intro's own clock: real time, but no more than 1/20 s a frame, so the launch's slow first frames (the
            // studio, shaders) slow it down instead of eating it (a 5 s hitch had skipped the whole intro)
            if (Event.current.type == EventType.Repaint && introClockFrame != Time.frameCount)
            {
                introClockFrame = Time.frameCount;
                if (introT < 0f) introT = 0f; else introT += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            }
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
        float c0 = introEnd;   // (the credits' own timing, from the end of the intro)
        UiKit.PaperPage();
        var f = UiKit.PaperFrame(72f);
        float a = UiKit.EaseOut((now - c0) / 0.4f);
        UiKit.Busy(0.1f);
        UiKit.PushAlpha(a);
        // the game's name: the RGG one-line lockup
        float ty = f.head - U(34) + U(10) * (1f - a), lh = U(30), lw = RggLogo.SideWidth(lh);
        RggLogo.Side(new Rect(sw * 0.5f - lw * 0.5f, ty + U(12), lw, lh));
        float w = Mathf.Min(f.w * 0.78f, U(560)), size = 8.4f, h = UiKit.Height(CreditsText, UiKit.Body, size, w);
        float maxH = f.foot - f.head - U(90);
        while (size > 5f && h > maxH) { size -= 0.2f; h = UiKit.Height(CreditsText, UiKit.Body, size, w); }
        float top = (f.head + f.foot) * 0.5f - h * 0.5f + U(24);
        UiKit.Text(new Rect(sw * 0.5f - w * 0.5f, top, w, h + U(2)), CreditsText, UiKit.Body, size, UiKit.InkSub, TextAnchor.UpperCenter, true);
        // a thin bar filling over the splash, and the way out
        float bw = U(200), bx = sw * 0.5f - bw * 0.5f, by = f.actY - U(4), bh = Mathf.Round(U(4f));
        UiKit.Slant(new Rect(bx, by, bw, bh), UiKit.Chip);
        UiKit.Slant(new Rect(bx, by, Mathf.Max(bh, bw * Mathf.Clamp01((now - c0) / CreditsSecs)), bh), UiKit.Fg);
        UiKit.Text(new Rect(f.x0, by + U(10), f.w, U(16)), "Tap to continue", UiKit.Body, 9f, UiKit.A(UiKit.InkMuted, Mathf.Clamp01((now - c0 - CreditsMinSecs) * 4f)), TextAnchor.MiddleCenter);
        UiKit.PopAlpha();
        var e = Event.current;
        bool tap = now - c0 > CreditsMinSecs && e != null && (e.type == EventType.MouseDown || e.type == EventType.TouchDown);
        if (tap) e.Use();
        if (tap || now - c0 > CreditsSecs) AfterSplash();
    }
}
