// MenuPlates.cs — the Driver page's plates in the Earth menu's look (Adi, Dec 25): a rating with its badge, a section
// (card, helmet, wardrobe, badges) with its icon, and the page's fixed words. Drawn on EarthHome's surface (Plate).
// Nothing is built per frame: the one string that changes ("Car 07") is rebuilt when the number does.
using UnityEngine;

public static class MenuPlates
{
    static readonly int GlyphUser = UiKit.GlyphIndex("user"), GlyphHelmet = UiKit.GlyphIndex("helmet"), GlyphSuit = UiKit.GlyphIndex("suit"), GlyphTrophy = UiKit.GlyphIndex("trophy");
    public static readonly string[] SecTitle = { "DRIVER CARD", "HELMET", "WARDROBE", "BADGES" }, SecSub = { "Name, number, flag", "Designs and colours", "Suit, gloves and boots", "Driver, safety, ranked" };
    public static readonly int[] SecGlyph = { GlyphUser, GlyphHelmet, GlyphSuit, GlyphTrophy };
    public static readonly string[] StatCap = { "Races", "Wins", "Podiums", "Poles" };
    static int carKickFor = -1; static string carKick = "Car 01";
    public static string CarKick(int num, string num2) { if (carKickFor != num) { carKickFor = num; carKick = "Car " + num2; } return carKick; }

    // one rating as a plate: its badge, the caption, the grade's name and the line to the next grade. True when tapped.
    public static bool Rating(Rect r, string cap, string val, int cell, int pips, float frac, float since)
    {
        bool tap = UiKit.Press(r, true, out float pr);
        if (Event.current.type != EventType.Repaint) return tap;
        EarthHome.Plate(r);
        if (pr > 0.01f) UiKit.Rect(r, UiKit.A(Color.white, 0.05f * pr));
        float bs = Mathf.Min(UiKit.U(44), r.height - UiKit.U(12)), tx = r.x + bs + UiKit.U(10), tw = r.xMax - UiKit.U(10) - tx;
        UiKit.BadgeIdle(new Rect(r.x + UiKit.U(5), r.center.y - bs * 0.5f, bs, bs), cell, pips, cell >= UiKit.BadgeSr ? 0.6f : 0.25f);
        UiKit.Text(new Rect(tx, r.center.y - UiKit.U(24), tw, UiKit.U(14)), cap, UiKit.Semi, UiKit.Fit(cap, UiKit.Semi, 8.8f, tw, 6.5f), UiKit.InkSub);
        UiKit.Text(new Rect(tx, r.center.y - UiKit.U(11), tw, UiKit.U(20)), val, UiKit.HeavyItalic, UiKit.Fit(val, UiKit.HeavyItalic, 14f, tw, 9f), UiKit.Fg);
        UiKit.Meter(new Rect(tx, r.center.y + UiKit.U(14), tw, Mathf.Max(2f, Mathf.Round(UiKit.U(3.5f)))), frac * UiKit.EaseOut((since - 0.8f) / 0.9f));
        return tap;
    }

    // a section of the driver as a plate: the icon in a tinted square, the title, a quiet line, the arrow. True when tapped.
    public static bool Section(Rect r, int glyph, string title, string sub)
    {
        bool hit = UiKit.Press(r, true, out float p);
        if (Event.current.type != EventType.Repaint) return hit;
        EarthHome.Plate(r);
        if (p > 0.01f) UiKit.Rect(r, UiKit.A(Color.white, 0.05f * p));
        float b = Mathf.Min(UiKit.U(32), r.height - UiKit.U(12));
        var box = new Rect(r.x + UiKit.U(9), r.center.y - b * 0.5f, b, b);
        UiKit.Rect(box, Color.Lerp(UiKit.A(UiKit.Team, 0.16f), UiKit.Team, p));
        UiKit.Glyph(UiKit.Scale(box, 0.62f), glyph, Color.Lerp(UiKit.Team, UiKit.OnColor(UiKit.Team), p));
        float tx = box.xMax + UiKit.U(9), tw = r.xMax - UiKit.U(26) - tx;
        UiKit.Text(new Rect(tx, r.center.y - UiKit.U(15), tw, UiKit.U(16)), title, UiKit.HeavyItalic, UiKit.Fit(title, UiKit.HeavyItalic, 12f, tw, 9f), UiKit.Fg);
        UiKit.Text(new Rect(tx, r.center.y + UiKit.U(1), tw, UiKit.U(13)), sub, UiKit.Body, UiKit.Fit(sub, UiKit.Body, 9.2f, tw, 7f), UiKit.InkSub);
        UiKit.Icon(new Rect(r.xMax - UiKit.U(20), r.center.y - UiKit.U(5), UiKit.U(10), UiKit.U(10)), UiKit.IconNext, UiKit.InkSub);
        if (p > 0.01f) UiKit.Rect(new Rect(r.x, r.yMax - UiKit.U(2.5f), r.width * p, UiKit.U(2.5f)), UiKit.Team);
        return hit;
    }
}
