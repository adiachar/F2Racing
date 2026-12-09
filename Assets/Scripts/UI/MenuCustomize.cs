// MenuCustomize.cs — first launch, after the driver ID: dress the driver (Adi, Dec 9): suit colour and helmet style / visor, the 3D
// driver turning in the middle. Everything goes through the Drivers lane's API (Livery.PlayerIndex, PlayerHelmet.SetChoice / SetVisor)
// and `restyleDue` redraws the studio. Shown once (`customDone`), then Home.
using UnityEngine;

public sealed partial class MenuUI
{
    // helmet styles in the order shown: Auto (follows the suit), Classic, the four designs
    static readonly string[] HelmetStyles = { "Auto", "Classic", "Apex", "Topo", "Slipstream", "Stealth" };
    static int HelmetStyleIndex(int choice) => choice < 0 ? 0 : choice == 0 ? 1 : (choice >= 1 && choice <= 4) ? choice + 1 : 0;
    static int HelmetStyleChoice(int idx) => idx == 0 ? -1 : idx == 1 ? 0 : idx - 1;
    string[] visorLabels;

    void DrawCustomize()
    {
        if (visorLabels == null)
        {
            var vn = PlayerHelmet.VisorNames; visorLabels = new string[vn.Length + 1]; visorLabels[0] = "Black";
            for (int i = 0; i < vn.Length; i++) visorLabels[i + 1] = vn[i];
        }
        var f = UiKit.PaperFrame(72f);
        UiKit.Masthead(f, UiKit.NavNone, false, "Your driver");
        float W = f.w, PW = Mathf.Clamp(W * 0.38f, U(260), U(340));
        float e = UiKit.Enter("custom", 0);
        UiKit.PushAlpha(e);
        var col = new Rect(f.x1 - PW, f.top - U(2), PW, f.foot - f.top);
        studio.Spin(new Rect(f.x0, f.head + U(4), col.x - U(16) - f.x0, f.foot - f.head - U(8)));
        float y = col.y;

        UiKit.Kicker(new Rect(col.x, y, col.width, U(13)), "Suit", 8.5f);
        y += U(18);
        int cur = Livery.PlayerIndex, n = Livery.Player.Length;
        float cell = Mathf.Min(U(40), (col.width - (n - 1) * U(8)) / n);
        for (int i = 0; i < n; i++)
        {
            var r = new Rect(col.x + i * (cell + U(8)), y, cell, cell);
            bool hit = UiKit.Press(r, true, out float p);
            UiKit.Rect(r, Livery.Player[i].primary, 999f);
            UiKit.Dot(new Vector2(r.center.x + cell * 0.2f, r.center.y + cell * 0.2f), cell * 0.12f / UiKit.K, Livery.Player[i].secondary);
            if (i == cur) UiKit.Outline(new Rect(r.x - U(3), r.y - U(3), r.width + U(6), r.height + U(6)), UiKit.Fg, 999f, Mathf.Max(1.5f, U(1.6f)));
            if (hit && i != cur) { Livery.PlayerIndex = i; restyleDue = true; }
        }
        y += cell + U(14);
        UiKit.Text(new Rect(col.x, y - U(8), col.width, U(14)), Livery.Player[Livery.PlayerIndex].name, UiKit.Body, 9.4f, UiKit.InkSub);
        y += U(20);

        float hw = (col.width - U(10)) * 0.5f, x2 = col.x + hw + U(10);
        UiKit.Kicker(new Rect(col.x, y, hw, U(13)), "Helmet", 8.5f);
        UiKit.Kicker(new Rect(x2, y, hw, U(13)), "Visor", 8.5f);
        int hs = HelmetStyleIndex(PlayerHelmet.Choice);
        int nh = UiKit.Stepper(new Rect(col.x, y + U(15), hw, U(40)), HelmetStyles[hs], hs, HelmetStyles.Length, true, 11f);
        if (nh != hs) { PlayerHelmet.SetChoice(HelmetStyleChoice(nh)); restyleDue = true; }
        int vi = PlayerHelmet.Visor + 1;
        int nv = UiKit.Stepper(new Rect(x2, y + U(15), hw, U(40)), visorLabels[Mathf.Clamp(vi, 0, visorLabels.Length - 1)], vi, visorLabels.Length, true, 11f);
        if (nv != vi) { PlayerHelmet.SetVisor(nv - 1); restyleDue = true; }
        y += U(64);

        UiKit.Kicker(new Rect(col.x, y, hw, U(13)), "Gloves", 8.5f);
        UiKit.Kicker(new Rect(x2, y, hw, U(13)), "Boots", 8.5f);
        int gi = PlayerKit.Gloves + 1, bi = PlayerKit.Boots + 1;
        int ng = UiKit.Stepper(new Rect(col.x, y + U(15), hw, U(40)), PlayerKit.Name(gi - 1), gi, PlayerKit.Count + 1, true, 11f);
        if (ng != gi) { PlayerKit.SetGloves(ng - 1); restyleDue = true; }
        int nb = UiKit.Stepper(new Rect(x2, y + U(15), hw, U(40)), PlayerKit.Name(bi - 1), bi, PlayerKit.Count + 1, true, 11f);
        if (nb != bi) { PlayerKit.SetBoots(nb - 1); restyleDue = true; }

        float bw = Mathf.Min(UiKit.BlackButtonWidth("Continue", 18f) + U(24), col.width);
        if (UiKit.BlackButton(new Rect(col.xMax - bw, f.actY - U(22), bw, U(46)), "Continue", 18f))
        {
            PlayerPrefs.SetInt("customDone", 1); PlayerPrefs.Save(); GoHome();
        }
        UiKit.PopAlpha();
    }
}
