// MenuCustomize.cs — first launch, after the driver ID: dress the driver (Adi, Dec 9: "make it better, it looks boring").
//  * Left, a rail of five categories (Suit, Helmet, Visor, Gloves, Boots): an icon, the name, the current choice and its colour;
//    the chosen one raised grey with an accent bar. Middle, the 3D driver; the camera moves to the part being dressed (body,
//    head, hands, feet: MenuStudio.CustomFocus) and he can be turned by a drag. Right, the options of the category as big
//    visual cards: liveries as colour cards, helmet styles with their colours, visors and kit colours as swatches.
//  * Next walks through the five; Done (or Next on the last) saves `customDone` and opens Home.
//  * Everything goes through the Drivers lane's API (Livery.PlayerIndex, PlayerHelmet.SetChoice / SetVisor, PlayerKit) and
//    `restyleDue` redraws the studio. Strings are constants or the API's own arrays; nothing is allocated per frame.
using UnityEngine;

public sealed partial class MenuUI
{
    // helmet styles in the order shown: Auto (follows the suit), Classic, the four designs
    static readonly string[] HelmetStyles = { "Auto", "Classic", "Apex", "Topo", "Slipstream", "Stealth" };
    static readonly string[] HelmetStyleSub = { "Follows your suit", "One clean colour", "Design", "Design", "Design", "Design" };
    static int HelmetStyleIndex(int choice) => choice < 0 ? 0 : choice == 0 ? 1 : (choice >= 1 && choice <= 4) ? choice + 1 : 0;
    static int HelmetStyleChoice(int idx) => idx == 0 ? -1 : idx == 1 ? 0 : idx - 1;
    string[] visorLabels;

    const int CatSuit = 0, CatHelmet = 1, CatVisor = 2, CatGloves = 3, CatBoots = 4, CatCount = 5;
    static readonly string[] CatName = { "Suit", "Helmet", "Visor", "Gloves", "Boots" };
    static readonly string[] CatTitle = { "SUIT", "HELMET", "VISOR", "GLOVES", "BOOTS" };
    static readonly string[] CatStep = { "STEP 1 OF 5", "STEP 2 OF 5", "STEP 3 OF 5", "STEP 4 OF 5", "STEP 5 OF 5" };
    static readonly string[] CatHint =
    {
        "Your colours, on the suit and on the car.",
        "Auto wears a design in your suit colours.",
        "Smoked glass or a mirror coat.",
        "Match the suit or pick a colour.",
        "Match the suit or pick a colour.",
    };
    static readonly string[] CatGlyphName = { "suit", "helmet", "visor", "glove", "boot" };
    static readonly int[] CatFocus = { 0, 1, 1, 2, 3 };
    static readonly int[] catGlyph = { -2, -2, -2, -2, -2 };
    bool revisitKit; int custCat; float custCatT = -9f;

    // ---- the current choice of a category, as a name and a colour (for the rail)
    string CatValue(int c)
    {
        switch (c)
        {
            case CatSuit: return Livery.Player[Livery.PlayerIndex].name;
            case CatHelmet: return HelmetStyles[HelmetStyleIndex(PlayerHelmet.Choice)];
            case CatVisor: return visorLabels[Mathf.Clamp(PlayerHelmet.Visor + 1, 0, visorLabels.Length - 1)];
            case CatGloves: return PlayerKit.Name(PlayerKit.Gloves);
            default: return PlayerKit.Name(PlayerKit.Boots);
        }
    }
    Color CatColour(int c)
    {
        var liv = Livery.Player[Livery.PlayerIndex];
        switch (c)
        {
            case CatSuit: return liv.primary;
            case CatHelmet: { int hs = HelmetStyleIndex(PlayerHelmet.Choice); return hs == 0 ? liv.primary : PlayerHelmet.Swatches[PlayerHelmet.Swatch(0)]; }
            case CatVisor: return PlayerHelmet.VisorColor(PlayerHelmet.Visor, true);
            case CatGloves: return PlayerKit.Gloves < 0 ? liv.primary : PlayerKit.Colour(PlayerKit.Gloves);
            default: return PlayerKit.Boots < 0 ? liv.primary : PlayerKit.Colour(PlayerKit.Boots);
        }
    }

    void DrawCustomize()
    {
        if (visorLabels == null)
        {
            var vn = PlayerHelmet.VisorNames; visorLabels = new string[vn.Length + 1]; visorLabels[0] = "Black";
            for (int i = 0; i < vn.Length; i++) visorLabels[i + 1] = vn[i];
        }
        if (catGlyph[0] == -2) for (int i = 0; i < CatCount; i++) catGlyph[i] = UiKit.GlyphIndex(CatGlyphName[i]);
        float now = Time.unscaledTime, age = UiKit.Opened("custom");
        var f = UiKit.PaperFrame(72f);
        UiKit.Masthead(f, UiKit.NavNone, false, revisitKit ? "Wardrobe" : "Your driver");

        // ---- layout: the rail (left), the options (right), the driver between them
        float railW = Mathf.Clamp(f.w * 0.21f, U(150), U(186));
        float PW = Mathf.Clamp(f.w * 0.37f, U(270), U(340));
        var rail = new Rect(f.x0, f.top, railW, f.bottom - U(16) - f.top);
        var panel = new Rect(f.x1 - PW, f.top, PW, f.foot - f.top);
        float midL = rail.xMax + U(10), midR = panel.x - U(10);
        studio.CustomFx = Screen.width > 0 ? (midL + midR) * 0.5f / Screen.width : 0.5f;
        studio.CustomFocus = CatFocus[custCat];
        studio.Spin(new Rect(midL, f.head + U(4), midR - midL, f.bottom - f.head - U(8)));

        // ---- the rail
        float gap = U(7), ih = Mathf.Min(U(50), (rail.height - (CatCount - 1) * gap) / CatCount);
        for (int c = 0; c < CatCount; c++)
        {
            float e = UiKit.EaseOut((age - 0.02f - 0.035f * c) / 0.31f);
            var r = UiKit.Slide(new Rect(rail.x, rail.y + c * (ih + gap), rail.width, ih), e, -26f);
            UiKit.PushAlpha(e);
            if (RailItem(r, c, c == custCat) && c != custCat) { custCat = c; custCatT = now; }
            UiKit.PopAlpha();
        }

        // ---- the options panel
        float ep = UiKit.EaseOut((age - 0.12f) / 0.5f);
        float ec = UiKit.EaseOut((now - custCatT) / 0.28f);
        if (ep < 1f || ec < 1f) UiKit.Busy(0.1f);
        var pr = UiKit.Slide(panel, ep, 30f);
        UiKit.PushAlpha(ep);
        float px = pr.x, pw = pr.width, y = pr.y;
        UiKit.Text(new Rect(px, y, pw, U(14)), CatStep[custCat], UiKit.Heavy, 8.6f, UiKit.RedOnInk);
        y += U(16);
        UiKit.PushAlpha(ec);
        float sx = U(12) * (1f - ec);
        UiKit.Text(new Rect(px + sx, y, pw, U(32)), CatTitle[custCat], UiKit.HeavyItalic, 27f, UiKit.Fg);
        y += U(33);
        UiKit.Text(new Rect(px + sx, y, pw, U(14)), CatHint[custCat], UiKit.Body, 9.4f, UiKit.InkSub);
        y += U(24);
        var area = new Rect(px + sx, y, pw, f.foot - U(10) - y);
        switch (custCat)
        {
            case CatSuit: SuitCards(area); break;
            case CatHelmet: HelmetCards(area); break;
            case CatVisor: VisorSwatches(area); break;
            default: KitSwatches(area, custCat == CatGloves); break;
        }
        UiKit.PopAlpha();

        // ---- Next / Done
        bool last = revisitKit || custCat == CatCount - 1;
        string label = last ? "Done" : "Next";
        float bw = Mathf.Min(UiKit.BlackButtonWidth(label, 18f) + U(24), pw);
        if (UiKit.BlackButton(new Rect(pr.xMax - bw, f.actY - U(23), bw, U(46)), label, 18f))
        {
            if (!last) { custCat++; custCatT = now; }
            else if (revisitKit) { PlayerPrefs.Save(); revisitKit = false; GoPage(Page.Driver); }
            else { PlayerPrefs.SetInt("customDone", 1); PlayerPrefs.Save(); GoHome(); }
        }
        if (!last && UiKit.Link(new Rect(pr.xMax - bw - U(96), f.actY - U(23), U(86), U(46)), "Finish", null, true, 11f, TextAnchor.MiddleRight))
        { PlayerPrefs.SetInt("customDone", 1); PlayerPrefs.Save(); GoHome(); }
        UiKit.PopAlpha();
    }

    // a category on the rail: icon, name, current choice, its colour; true when tapped
    bool RailItem(Rect r, int c, bool on)
    {
        bool hit = UiKit.Press(r, true, out float p);
        float s = UiKit.Smooth(0x6E00 + c, on ? 1f : 0f, 14f);
        const float sk = UiKit.SkewPanel;
        UiKit.Slant(r, Color.Lerp(Color.Lerp(UiKit.Chip, UiKit.ChipHi, p), UiKit.ChosenPanel, s), sk);
        float sl = UiKit.SlantW(r.height, sk);
        if (s > 0.01f)
        {
            // the accent bar along the left edge
            UiKit.PushAlpha(s);
            UiKit.Slant(new Rect(r.x, r.y, sl + Mathf.Max(3f, Mathf.Round(U(4f))), r.height), UiKit.Team, sk, true, false);
            UiKit.PopAlpha();
        }
        float x = r.x + sl + U(12), isz = U(22);
        UiKit.Glyph(new Rect(x, r.center.y - isz * 0.5f, isz, isz), catGlyph[c], Color.Lerp(UiKit.InkSub, UiKit.Fg, s));
        x += isz + U(11);
        float tw = r.xMax - sl - U(26) - x;
        UiKit.Text(new Rect(x, r.y + r.height * 0.5f - U(15), tw, U(16)), CatTitle[c], UiKit.HeavyItalic, 12.5f, Color.Lerp(UiKit.InkSoft, UiKit.Fg, s));
        UiKit.Text(new Rect(x, r.y + r.height * 0.5f + U(1), tw, U(14)), CatValue(c), UiKit.Body, 8.8f, UiKit.InkSub);
        UiKit.Dot(new Vector2(r.xMax - sl * 0.5f - U(16), r.center.y), 5.5f, UiKit.PaperTrack);
        UiKit.Dot(new Vector2(r.xMax - sl * 0.5f - U(16), r.center.y), 4.5f, CatColour(c));
        return hit;
    }

    // the six liveries as colour cards: the primary, the secondary band with its accent edge, the name
    void SuitCards(Rect a)
    {
        int n = Livery.Player.Length, cols = 2, rows = (n + cols - 1) / cols, cur = Livery.PlayerIndex;
        float g = U(10), cw = (a.width - g) / cols, ch = Mathf.Min(U(58), (a.height - (rows - 1) * g) / rows);
        for (int i = 0; i < n; i++)
        {
            var r = new Rect(a.x + (i % cols) * (cw + g), a.y + (i / cols) * (ch + g), cw, ch);
            var lv = Livery.Player[i];
            bool hit = UiKit.Press(r, true, out float p);
            if (i == cur) UiKit.SlantRing(r, UiKit.Fg, U(2.5f), Mathf.Max(2f, U(1.8f)));
            UiKit.Slant(r, lv.primary);
            float bx = r.x + r.width * 0.62f;
            UiKit.Slant(new Rect(bx - U(4), r.y, U(9), r.height), lv.accent);
            UiKit.Slant(new Rect(bx, r.y, r.xMax - bx, r.height), lv.secondary, UiKit.Skew, true, true);
            if (p > 0.01f) UiKit.Slant(r, UiKit.A(Color.black, 0.18f * p));
            float sl = UiKit.SlantW(r.height);
            float nw = bx - U(10) - (r.x + sl * 0.5f + U(12));
            UiKit.TextShadow(new Rect(r.x + sl * 0.5f + U(12), r.yMax - U(22), nw, U(18)), lv.name, UiKit.HeavyItalic, UiKit.Fit(lv.name, UiKit.HeavyItalic, 11f, nw, 8f), Color.white);
            if (hit && i != cur) { Livery.PlayerIndex = i; restyleDue = true; }
        }
    }

    // the helmet styles: name, a line about it, the colours it will wear
    void HelmetCards(Rect a)
    {
        int n = HelmetStyles.Length, cols = 2, rows = (n + cols - 1) / cols, cur = HelmetStyleIndex(PlayerHelmet.Choice);
        float g = U(10), cw = (a.width - g) / cols, ch = Mathf.Min(U(58), (a.height - (rows - 1) * g) / rows);
        var liv = Livery.Player[Livery.PlayerIndex];
        for (int i = 0; i < n; i++)
        {
            var r = new Rect(a.x + (i % cols) * (cw + g), a.y + (i / cols) * (ch + g), cw, ch);
            bool hit = UiKit.Press(r, true, out float p);
            bool on = i == cur;
            if (on) UiKit.SlantRing(r, UiKit.Fg, U(2.5f), Mathf.Max(2f, U(1.8f)));
            UiKit.Slant(r, on ? UiKit.ChosenPanel : Color.Lerp(UiKit.Chip, UiKit.ChipHi, p));
            float sl = UiKit.SlantW(r.height), tx = r.x + sl * 0.5f + U(12), tw = r.width - sl - U(50);
            UiKit.Text(new Rect(tx, r.center.y - U(15), tw, U(17)), HelmetStyles[i], UiKit.HeavyItalic, 13f, UiKit.Fg);
            UiKit.Text(new Rect(tx, r.center.y + U(2), tw, U(13)), HelmetStyleSub[i], UiKit.Body, 8.4f, UiKit.InkSub);
            // its colours: the suit's for Auto, the shell for Classic, shell / main / detail for a design
            float dx = r.xMax - sl * 0.5f - U(16), dy = r.center.y;
            if (i == 0) { HelmDot(dx, dy - U(8), liv.accent); HelmDot(dx, dy, liv.secondary); HelmDot(dx, dy + U(8), liv.primary); }
            else if (i == 1) HelmDot(dx, dy, PlayerHelmet.Swatches[PlayerHelmet.Swatch(0)]);
            else
            {
                HelmDot(dx, dy - U(8), PlayerHelmet.Swatches[PlayerHelmet.Swatch(2)]);
                HelmDot(dx, dy, PlayerHelmet.Swatches[PlayerHelmet.Swatch(1)]);
                HelmDot(dx, dy + U(8), PlayerHelmet.Swatches[PlayerHelmet.Swatch(0)]);
            }
            if (hit && !on) { PlayerHelmet.SetChoice(HelmetStyleChoice(i)); restyleDue = true; }
        }
    }
    static void HelmDot(float x, float y, Color c) { UiKit.Dot(new Vector2(x, y), 4.6f, UiKit.PaperTrack); UiKit.Dot(new Vector2(x, y), 3.7f, c); }

    // a round swatch: a ring when chosen; true when tapped
    static bool Swatch(Rect r, Color top, Color bottom, bool on)
    {
        bool hit = UiKit.Press(r, true, out float p);
        float d = Mathf.Min(r.width, r.height);
        var c = new Rect(r.center.x - d * 0.5f, r.center.y - d * 0.5f, d, d);
        if (on) UiKit.Outline(new Rect(c.x - U(4), c.y - U(4), c.width + U(8), c.height + U(8)), UiKit.Fg, 999f, Mathf.Max(2f, U(1.8f)));
        UiKit.Rect(new Rect(c.x - 1f, c.y - 1f, c.width + 2f, c.height + 2f), UiKit.PaperTrack, 999f);
        UiKit.Gradient(c, top, bottom, 999f);
        if (p > 0.01f) UiKit.Rect(c, UiKit.A(Color.black, 0.2f * p), 999f);
        return hit;
    }

    // the visors: black and the nine mirror coats, each with its name
    void VisorSwatches(Rect a)
    {
        int n = visorLabels.Length, cols = 5, cur = PlayerHelmet.Visor + 1;
        float cw = a.width / cols, d = Mathf.Min(U(44), cw - U(16)), rh = d + U(30);
        for (int i = 0; i < n; i++)
        {
            float cx = a.x + (i % cols) * cw, cy = a.y + U(4) + (i / cols) * rh;
            var r = new Rect(cx + (cw - d) * 0.5f, cy, d, d);
            bool on = i == cur;
            if (Swatch(r, PlayerHelmet.VisorColor(i - 1, true), PlayerHelmet.VisorColor(i - 1, false), on) && !on) { PlayerHelmet.SetVisor(i - 1); restyleDue = true; }
            UiKit.Text(new Rect(cx, cy + d + U(5), cw, U(13)), visorLabels[i], on ? UiKit.Heavy : UiKit.Body, 8.6f, on ? UiKit.Fg : UiKit.InkSub, TextAnchor.MiddleCenter);
        }
    }

    // gloves or boots: "Match suit" as a wide card, then the twelve colours
    static readonly string[] KitLock = { "L2", "L4", "L7", "L10", "L25", "L40" };
    void KitSwatches(Rect a, bool gloves)
    {
        int cur = gloves ? PlayerKit.Gloves : PlayerKit.Boots;
        var liv = Livery.Player[Livery.PlayerIndex];
        var mr = new Rect(a.x, a.y, a.width * 0.62f, U(42));
        bool hitM = UiKit.Press(mr, true, out float pm);
        bool onM = cur < 0;
        if (onM) UiKit.SlantRing(mr, UiKit.Fg, U(2.5f), Mathf.Max(2f, U(1.8f)));
        UiKit.Slant(mr, onM ? UiKit.ChosenPanel : Color.Lerp(UiKit.Chip, UiKit.ChipHi, pm));
        float sl = UiKit.SlantW(mr.height);
        UiKit.Dot(new Vector2(mr.x + sl * 0.5f + U(20), mr.center.y), 8f, liv.primary);
        UiKit.Text(new Rect(mr.x + sl * 0.5f + U(36), mr.y, mr.width - sl - U(40), mr.height), "Match suit", UiKit.HeavyItalic, 12.5f, UiKit.Fg);
        if (hitM && !onM) { if (gloves) PlayerKit.SetGloves(-1); else PlayerKit.SetBoots(-1); restyleDue = true; }

        int n = PlayerKit.Count, cols = 6;
        float top = mr.yMax + U(8), cw = a.width / cols;
        float rh = Mathf.Min(U(42), (a.yMax - top - U(18)) / 3f), d = Mathf.Min(rh - U(6), cw - U(10));
        MenuProfile.Load();
        for (int i = 0; i < n; i++)
        {
            var c = PlayerKit.Colour(i);
            var r = new Rect(a.x + (i % cols) * cw + (cw - d) * 0.5f, top + (i / cols) * rh, d, d);
            bool on = i == cur;
            int level = PlayerKit.Required(i);
            if (MenuProfile.Level < level)
            {
                UiKit.Slant(r, Color.Lerp(UiKit.Chip, c, 0.26f));
                UiKit.Text(r, KitLock[i - PlayerHelmet.Swatches.Length], UiKit.Heavy, 8f, UiKit.Fg, TextAnchor.MiddleCenter);
                continue;
            }
            if (Swatch(r, c, Color.Lerp(c, Color.black, 0.25f), on) && !on) { if (gloves) PlayerKit.SetGloves(i); else PlayerKit.SetBoots(i); restyleDue = true; }
        }
        UiKit.Text(new Rect(a.x, top + 3f * rh, a.width, U(14)), cur < 0 ? (gloves ? "Earn suit trims by levelling up" : "Level up for new colours") : PlayerKit.Name(cur), UiKit.Heavy, 9f, UiKit.Fg);
    }
}
