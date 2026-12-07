// MenuCredits.cs — the licence credits as a splash before Home (Adi, Dec 6: "show it like a loading page before moving into
// the game instead of cluttering the home page"). Shown once per launch (MenuUI.Draw: Page.Start -> Page.Credits), about 4 s or
// until a tap, then Home. Nothing is drawn per frame beyond one wrapped text block and a bar; the text is a constant.
using UnityEngine;

public sealed partial class MenuUI
{
    static bool creditsDone;   // the splash was shown (or skipped) in this launch
    float creditsT0 = -1f;
    const float CreditsSecs = 4f;
    const string CreditsText = People.Credit + "\n\n" + CarModel.CarCredit + "\n\n" + CarModel.WheelCredit + "\n\n" + RealWorld.Attribution
        + "\n\nIcons: Phosphor Icons (MIT licence) and Lucide (ISC licence).";

    void DrawCredits()
    {
        float sw = Screen.width, sh = Screen.height, now = Time.unscaledTime;
        UiKit.PaperPage();
        var f = UiKit.PaperFrame(72f);
        UiKit.Masthead(f, UiKit.NavNone, false, "Credits");
        float a = UiKit.EaseOut((now - creditsT0) / 0.25f);
        UiKit.PushAlpha(a);
        float w = Mathf.Min(f.w * 0.78f, U(560)), size = 8.4f, h = UiKit.Height(CreditsText, UiKit.Body, size, w);
        float maxH = f.foot - f.head - U(70);
        while (size > 5f && h > maxH) { size -= 0.2f; h = UiKit.Height(CreditsText, UiKit.Body, size, w); }
        float top = (f.head + f.foot) * 0.5f - h * 0.5f - U(10);
        UiKit.Text(new Rect(sw * 0.5f - w * 0.5f, top, w, h + U(2)), CreditsText, UiKit.Body, size, UiKit.InkSub, TextAnchor.UpperCenter, true);
        // a thin bar filling over the splash, and the way out
        float bw = U(200), bx = sw * 0.5f - bw * 0.5f, by = f.actY - U(4), bh = Mathf.Round(U(4f));
        UiKit.Slant(new Rect(bx, by, bw, bh), UiKit.Chip);
        UiKit.Slant(new Rect(bx, by, Mathf.Max(bh, bw * Mathf.Clamp01((now - creditsT0) / CreditsSecs)), bh), UiKit.Fg);
        UiKit.Text(new Rect(f.x0, by + U(10), f.w, U(16)), "Tap to continue", UiKit.Body, 9f, UiKit.InkMuted, TextAnchor.MiddleCenter);
        UiKit.PopAlpha();
        var e = Event.current;
        bool tap = e != null && (e.type == EventType.MouseDown || e.type == EventType.TouchDown);
        if (tap) e.Use();
        if (tap || now - creditsT0 > CreditsSecs) GoHome();
    }
}
