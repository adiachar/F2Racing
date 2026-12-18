// MenuMulti.cs — the Multiplayer hub (Adi, Dec 9): left, "Play multiplayer" (host / join / quick match); right, the events,
// listed but locked for now. No netcode here: the buttons call MpMenu (the Multiplayer lane fills it). Strings are constants;
// nothing is allocated per frame.
using UnityEngine;

public sealed partial class MenuUI
{
    static readonly string[] EventName = { "Weekend Cup", "Thunder Hills Sprint", "Night Series", "Rookie Open", "Endurance Hour", "Grid Masters" };
    static readonly string[] EventSub = { "Weekly  ·  all drivers", "Sprint  ·  8 laps", "Lights on  ·  rain", "Level 1 to 10", "One hour  ·  pit stops", "Top 100 drivers" };
    float multiToastT = -9f;

    void DrawMulti()
    {
        var f = Masthead(UiKit.NavPlay);
        float now = Time.unscaledTime;
        float e = UiKit.Enter("multi", 0);
        UiKit.PushAlpha(e);
        float x0 = f.x0 + U(8), x1 = f.x1 - U(8), top = f.top, bottom = f.foot - U(6), gap = U(14);
        float lw = (x1 - x0 - gap) * 0.44f;

        // ---- left: play multiplayer
        var lr = new Rect(x0, top, lw, bottom - top);
        UiKit.Slant(lr, UiKit.ChosenPanel, UiKit.SkewPanel);
        float sl = UiKit.SlantW(lr.height, UiKit.SkewPanel), pw = lr.width - sl - U(36), lean = sl / lr.height;
        // (Adi, Dec 18) each line starts the same distance in from the slanted edge: lower lines sit further left
        float L(float yy) => lr.x + (lr.yMax - yy) * lean + U(18);
        float px = L(lr.y + U(23));
        float y = lr.y + U(16);
        UiKit.Text(new Rect(L(y + U(7)), y, pw, U(14)), "REAL DRIVERS  ·  REAL RACES", UiKit.Heavy, 8.7f, UiKit.RedOnInk);
        y += U(20);
        UiKit.Text(new Rect(L(y + U(15)), y, pw, U(30)), "PLAY MULTIPLAYER", UiKit.HeavyItalic, 21f, UiKit.Fg);
        y += U(34);
        UiKit.Text(new Rect(L(y + U(12)), y, pw, U(34)), "Host your own room or jump into one that is open right now.", UiKit.Body, 9.2f, UiKit.InkSub, TextAnchor.UpperLeft, true);
        y += U(44);
        float bh = U(40), bg = U(10);
        if (UiKit.SlantButton(new Rect(L(y + bh * 0.5f), y, pw, bh), "Quick match", UiKit.Team, true, 14f)) MultiTap(0);
        y += bh + bg;
        if (UiKit.SlantButton(new Rect(L(y + bh * 0.5f), y, pw, bh), "Join a room", UiKit.Chosen, true, 14f)) MultiTap(1);
        y += bh + bg;
        if (UiKit.SlantButton(new Rect(L(y + bh * 0.5f), y, pw, bh), "Host a room", UiKit.Chosen, true, 14f)) MultiTap(2);
        if (now - multiToastT < 2.2f)
        {
            UiKit.Busy(0.1f);
            UiKit.Text(new Rect(L(lr.yMax - U(22)), lr.yMax - U(30), pw, U(16)), "Servers open soon. Your driver is ready.", UiKit.Heavy, 8.7f, UiKit.InkSoft);
        }

        // ---- right: events (locked for now)
        float rx = lr.xMax + gap, rw = x1 - rx;
        UiKit.Text(new Rect(rx, top, rw, U(16)), "EVENTS", UiKit.Heavy, 9.5f, UiKit.InkSub);
        float ey = top + U(22), rowH = Mathf.Min(U(44), (bottom - ey) / EventName.Length - U(6));
        for (int i = 0; i < EventName.Length; i++)
        {
            var rr = new Rect(rx, ey + i * (rowH + U(6)), rw, rowH);
            UiKit.Slant(rr, UiKit.Chip);
            float rsl = UiKit.SlantW(rr.height), tx = rr.x + rsl * 0.5f + U(14);
            UiKit.PushAlpha(e * 0.6f);
            UiKit.Text(new Rect(tx, rr.y + U(5), rr.width - U(110), rr.height * 0.5f), EventName[i], UiKit.HeavyItalic, 13f, UiKit.Fg);
            UiKit.Text(new Rect(tx, rr.y + rr.height * 0.5f, rr.width - U(110), rr.height * 0.45f - U(2)), EventSub[i], UiKit.Body, 8.6f, UiKit.InkSub);
            UiKit.Glyph(new Rect(rr.xMax - rsl * 0.5f - U(86), rr.center.y - U(9), U(18), U(18)), UiKit.GlyphIndex("lockc"), UiKit.InkSub);
            UiKit.Text(new Rect(rr.xMax - rsl * 0.5f - U(64), rr.y, U(58), rr.height), "SOON", UiKit.Heavy, 8.7f, UiKit.InkSub);
            UiKit.PopAlpha();
        }
        UiKit.PopAlpha();
    }

    void MultiTap(int what)
    {
        if (!MpMenu.Ready) { multiToastT = Time.unscaledTime; return; }
        if (what == 0) MpMenu.QuickJoin(); else if (what == 1) MpMenu.OpenBrowser(); else MpMenu.OpenCreateRoom();
    }
}
