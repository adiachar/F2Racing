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

    void DrawCredits()
    {
        float sw = Screen.width, sh = Screen.height, now = Time.unscaledTime;
        UiKit.PaperPage();
        var f = UiKit.PaperFrame(72f);
        float a = UiKit.EaseOut((now - creditsT0) / 0.4f);
        UiKit.Busy(0.1f);
        UiKit.PushAlpha(a);
        // the game's name, big, with a short brand-red rule
        float ty = f.head - U(34) + U(10) * (1f - a);
        UiKit.Text(new Rect(f.x0, ty, f.w, U(50)), "REAL GRID GP", UiKit.HeavyItalic, 40f, UiKit.Fg, TextAnchor.MiddleCenter);
        UiKit.Slant(new Rect(sw * 0.5f - U(36), ty + U(54), U(72), Mathf.Round(U(3f))), UiKit.Red);
        float w = Mathf.Min(f.w * 0.78f, U(560)), size = 8.4f, h = UiKit.Height(CreditsText, UiKit.Body, size, w);
        float maxH = f.foot - f.head - U(90);
        while (size > 5f && h > maxH) { size -= 0.2f; h = UiKit.Height(CreditsText, UiKit.Body, size, w); }
        float top = (f.head + f.foot) * 0.5f - h * 0.5f + U(24);
        UiKit.Text(new Rect(sw * 0.5f - w * 0.5f, top, w, h + U(2)), CreditsText, UiKit.Body, size, UiKit.InkSub, TextAnchor.UpperCenter, true);
        // a thin bar filling over the splash, and the way out
        float bw = U(200), bx = sw * 0.5f - bw * 0.5f, by = f.actY - U(4), bh = Mathf.Round(U(4f));
        UiKit.Slant(new Rect(bx, by, bw, bh), UiKit.Chip);
        UiKit.Slant(new Rect(bx, by, Mathf.Max(bh, bw * Mathf.Clamp01((now - creditsT0) / CreditsSecs)), bh), UiKit.Fg);
        UiKit.Text(new Rect(f.x0, by + U(10), f.w, U(16)), "Tap to continue", UiKit.Body, 9f, UiKit.A(UiKit.InkMuted, Mathf.Clamp01((now - creditsT0 - CreditsMinSecs) * 4f)), TextAnchor.MiddleCenter);
        UiKit.PopAlpha();
        var e = Event.current;
        bool tap = now - creditsT0 > CreditsMinSecs && e != null && (e.type == EventType.MouseDown || e.type == EventType.TouchDown);
        if (tap) e.Use();
        if (tap || now - creditsT0 > CreditsSecs) AfterSplash();
    }
}
