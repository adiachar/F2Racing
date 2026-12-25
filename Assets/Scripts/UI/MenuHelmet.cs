// MenuHelmet.cs — the Helmet page of the Driver section (Adi, Dec 6: "different helmet designs which match the teams, and
// others I can choose from, in a Helmet section inside the Driver menu"). Opened from the Driver page's Helmet link; the
// masthead keeps DRIVER lit. The 3D driver (MenuStudio, drag to turn him) is framed on his head with the helmet on;
// every tap shows at once (studio.Restyle). Right column, as the Driver page's profile:
//   a pill row  Auto | Classic | Team | Design
//     Auto    his helmet follows his suit (a championship team's, else his own livery's: PlayerSuit.cs)
//     Classic the original red helmet with the white band
//     Team    ‹ team ›       the 11 team helmets, each in its own colours
//     Design  ‹ design ›     4 designs in three colours of his choice: swatch rows for the shell, the main and the detail colour
// and, in the left column under the name, a Visor stepper (Black | 9 mirror visors) for every helmet but the Classic.
// All saved by PlayerHelmet.cs ("helmet", "helmCol", "helmVisor"). Nothing allocates per frame: the headline is rebuilt when the choice moves.
using UnityEngine;

public sealed partial class MenuUI
{
    const string KeyHelmet = "helmet";
    static readonly string[] HelmetModes = { "Auto", "Classic", "Team", "Design" };
    static readonly string[] HelmetSwatchRows = { "Shell", "Main", "Detail" };
    static string[] helmetTeamNames, helmetDesignNames, helmetVisorNames;
    int helmetLastTeam = -1, helmetLastDesign = -1;
    int helmetNameKey = int.MinValue; string helmetName = "", helmetSub = "";
    internal static bool ShotHelmetFlag;                      // DebugShots menu=helmet

    internal void ShotHelmet() { GoPage(Page.Helmet); }

    static int HelmetMode(int c) => c == PlayerHelmet.Auto ? 0 : c == PlayerHelmet.Classic ? 1 : c >= PlayerHelmet.TeamBase ? 2 : 3;

    void HelmetStrings()
    {
        if (helmetTeamNames == null)
        {
            helmetTeamNames = new string[Livery.Teams.Length];
            for (int i = 0; i < helmetTeamNames.Length; i++) helmetTeamNames[i] = Livery.Teams[i].name;
            helmetDesignNames = new string[PlayerHelmet.PatternCount];
            for (int i = 0; i < helmetDesignNames.Length; i++) helmetDesignNames[i] = PlayerHelmet.Patterns[i + 1];
            helmetVisorNames = new string[PlayerHelmet.VisorCount + 1];
            helmetVisorNames[0] = "Black";
            for (int i = 0; i < PlayerHelmet.VisorCount; i++) helmetVisorNames[i + 1] = PlayerHelmet.VisorNames[i];
        }
        int key = PlayerHelmet.Choice * 100003 + PlayerSuit.Version * 7 + PlayerHelmet.Swatch(0);
        if (key == helmetNameKey) return;
        helmetNameKey = key;
        int c = PlayerHelmet.Choice;
        helmetName = UiKit.Upper(PlayerHelmet.Name());
        helmetSub = c == PlayerHelmet.Auto ? (PlayerSuit.TeamIndex >= 0 ? "Follows your team" : "Follows your livery")
                  : c == PlayerHelmet.Classic ? "The original" : c >= PlayerHelmet.TeamBase ? "Team helmet" : "Your design";
    }

    void DrawHelmetPage()
    {
        var f = Masthead(UiKit.NavDriver);
        float y0 = f.safe.y, x0 = f.x0, x1 = f.x1, W = f.w;
        HelmetStrings();
        int choice = PlayerHelmet.Choice, mode = HelmetMode(choice);

        // ---- left: the name of the helmet he wears
        float lw = Mathf.Min(U(262), W * 0.32f);
        float e0 = UiKit.Enter(KeyHelmet, 0, 0.05f, 0.45f);
        UiKit.PushAlpha(e0);
        var left = UiKit.Slide(new Rect(x0, y0 + U(62), lw, U(196)), e0, -10f);
        UiKit.Kicker(new Rect(left.x + U(1), left.y + U(60), lw, U(14)), "Helmet", 9.4f);
        UiKit.Text(new Rect(left.x, left.y + U(76), lw, U(40)), helmetName, UiKit.HeavyItalic, UiKit.Fit(helmetName, UiKit.HeavyItalic, 30f, lw - U(6), 14f), UiKit.Fg);
        UiKit.Text(new Rect(left.x + U(1), left.y + U(118), lw, U(18)), helmetSub, UiKit.Medium, 11f, UiKit.InkSub);
        if (mode != 1)                                       // the visor: any helmet but the Classic
        {
            UiKit.Kicker(new Rect(left.x + U(1), left.y + U(150), lw, U(13)), "Visor", 8.5f);
            int vi = PlayerHelmet.Visor + 1;
            int nv = UiKit.Stepper(new Rect(left.x, left.y + U(165), lw, U(38)), helmetVisorNames[vi], vi, helmetVisorNames.Length, true, 13f);
            if (nv != vi) { PlayerHelmet.SetVisor(nv - 1); restyleDue = true; }
        }
        UiKit.PopAlpha();

        // ---- right: the choices
        float PW = Mathf.Clamp(W * 0.36f, U(250), U(320));
        float ep = UiKit.Enter(KeyHelmet, 1, 0.04f, 0.45f);
        UiKit.PushAlpha(ep);
        var col = UiKit.Slide(new Rect(x1 - PW, f.top - U(8), PW, f.foot - U(10) - f.top), ep, 16f);
        float ix = col.x, iw = col.width, y = col.y;
        studio.Spin(new Rect(left.xMax + U(8), f.head + U(4), ix - U(16) - left.xMax, f.foot - U(4) - f.head - U(4)));

        UiKit.Kicker(new Rect(ix, y, iw, U(13)), "Choose", 8.5f);
        int m = UiKit.PillTabs(new Rect(ix, y + U(15), iw, U(34)), HelmetModes, mode, 9.2f, true, false, 0x48454C);
        y += U(62);
        if (m != mode)
        {
            if (m == 0) PlayerHelmet.SetChoice(PlayerHelmet.Auto);
            else if (m == 1) PlayerHelmet.SetChoice(PlayerHelmet.Classic);
            else if (m == 2) PlayerHelmet.SetChoice(PlayerHelmet.TeamBase + (helmetLastTeam >= 0 ? helmetLastTeam : Mathf.Max(0, PlayerSuit.TeamIndex)) % Livery.Teams.Length);
            else PlayerHelmet.SetChoice(helmetLastDesign >= 1 ? helmetLastDesign : PlayerHelmet.DesignFirst);
            restyleDue = true; choice = PlayerHelmet.Choice; mode = m;
        }
        if (mode == 0)
            UiKit.Text(new Rect(ix, y, iw, U(64)), "Your helmet follows your suit: your team's helmet in a championship, a design in your livery's colours otherwise.", UiKit.Body, 10.5f, UiKit.InkSub, TextAnchor.UpperLeft, true);
        else if (mode == 1)
            UiKit.Text(new Rect(ix, y, iw, U(64)), "The original helmet: red with a white band.", UiKit.Body, 10.5f, UiKit.InkSub, TextAnchor.UpperLeft, true);
        else if (mode == 2)
        {
            UiKit.Kicker(new Rect(ix, y, iw, U(13)), "Team", 8.5f);
            int t = Mathf.Clamp(choice - PlayerHelmet.TeamBase, 0, helmetTeamNames.Length - 1);
            int nt = UiKit.Stepper(new Rect(ix, y + U(15), iw, U(40)), helmetTeamNames[t], t, helmetTeamNames.Length);
            if (nt != t) { helmetLastTeam = nt; PlayerHelmet.SetChoice(PlayerHelmet.TeamBase + nt); restyleDue = true; }
            else if (helmetLastTeam < 0) helmetLastTeam = t;
            UiKit.Text(new Rect(ix, y + U(62), iw, U(40)), "Each team's helmet in its own colours.", UiKit.Body, 10.5f, UiKit.InkSub, TextAnchor.UpperLeft, true);
        }
        else
        {
            UiKit.Kicker(new Rect(ix, y, iw, U(13)), "Design", 8.5f);
            int d = Mathf.Clamp(choice - 1, 0, helmetDesignNames.Length - 1);
            int nd = UiKit.Stepper(new Rect(ix, y + U(15), iw, U(40)), helmetDesignNames[d], d, helmetDesignNames.Length);
            if (nd != d) { helmetLastDesign = nd + 1; PlayerHelmet.SetChoice(nd + 1); restyleDue = true; }
            else if (helmetLastDesign < 1) helmetLastDesign = d + 1;
            y += U(66);
            // the colours: a caption and a row of swatches for the shell, the main and the detail colour
            float capW = U(44), n = PlayerHelmet.Swatches.Length, gap = U(3);
            float sw = Mathf.Min(U(24), (iw - capW - gap * (n - 1)) / n);
            for (int row = 0; row < 3; row++)
            {
                float ry = y + row * U(30);
                UiKit.Kicker(new Rect(ix, ry, capW, sw), HelmetSwatchRows[row], 8f);
                int cur = PlayerHelmet.Swatch(row);
                for (int s = 0; s < PlayerHelmet.Swatches.Length; s++)
                {
                    var r = new Rect(ix + capW + s * (sw + gap), ry, sw, sw);
                    if (UiKit.Press(new Rect(r.x - gap * 0.5f, r.y - U(3), r.width + gap, r.height + U(6)), true, out float pr)) { PlayerHelmet.SetSwatch(row, s); restyleDue = true; }
                    UiKit.Rect(r, PlayerHelmet.Swatches[s], 999f);
                    UiKit.Outline(r, s == cur ? UiKit.Fg : UiKit.A(UiKit.Fg, 0.18f), 999f, s == cur ? Mathf.Max(2f, U(2f)) : 1f);
                }
            }
        }
        UiKit.PopAlpha();

        // ---- the action row
        if (EarthHome.Square(new Rect(f.x0 + U(14), f.bottom - U(38) - U(48), U(44), U(44)), UiKit.IconBack)) GoPage(Page.Driver);
    }
}
