// MenuMyTeam.cs — the My Team page (Adi, Dec 23: "I can give my team a name, a color, and also I can customize the car for
// my team"). The data is PlayerTeam.cs; this only edits it.
//  * Left: the team's name (typed; it goes on the car too) over the 3D car, which a drag turns (MenuStudio.ShotCar). Under
//    it the six ready-made liveries: a tap puts one on.
//  * Right: the car's three colours (main, second, detail: pick one, then a swatch), the paint pattern and the finish.
//    Changing anything on a ready-made livery starts his own design from it. Every change shows on the car at once and is
//    saved at once; the menus' accent, the suit and the pit crew follow, as for any livery.
//  * Opened with OpenMyTeam(back): the Driver page, a second tap on MY TEAM in Play's team step, later the career.
// Strings are constants or made on a change; nothing is allocated per frame.
using UnityEngine;

public sealed partial class MenuUI
{
    const string KeyMyTeam = "myteam";
    static readonly string[] TeamPart = { "MAIN", "SECOND", "DETAIL" }, TeamPattern = { "COVER", "NOSE", "PODS", "STRIPE" }, TeamFinish = { "GLOSS", "MATTE" };
    // deep mid-tones, as the liveries' own (Livery.cs: light ones wash out in the sun)
    static readonly Color[] TeamSwatch =
    {
        H3(0x9E0524), H3(0xE0202A), H3(0xFF6B0A), H3(0xFFB000), H3(0xF9CC05), H3(0x8CC008),
        H3(0x0B7A3B), H3(0x007A5C), H3(0x006B75), H3(0x00A5DB), H3(0x0A5CE0), H3(0x081F6B),
        H3(0x4A1291), H3(0xC70570), H3(0x8C4012), H3(0xF0F0EC), H3(0x8A8F98), H3(0x08080A),
    };
    static readonly int[] teamSwatchRgb = new int[18];
    static Color H3(int v) => new Color32((byte)(v >> 16), (byte)(v >> 8), (byte)v, 255);

    int teamPart; string teamTyped; string teamNameLine = ""; bool teamFocus, teamAsking, teamCloses; int teamAsk; float teamAskAt; Page teamBack = Page.Driver; int teamBackStep;
    bool liveryDue;   // the car's colours changed on a page that returns no Choice: Draw hands GameManager Choice.Livery

    internal void OpenMyTeam(Page back)
    {
        teamBack = back; teamBackStep = step; teamTyped = null; teamNameLine = ""; teamAsking = teamCloses = false; teamPart = 0; MpTeamName.Open();
        for (int i = 0; i < TeamSwatch.Length; i++) teamSwatchRgb[i] = PlayerTeam.ToRgb(TeamSwatch[i]);
        GoPage(Page.MyTeam);
    }
    void CloseMyTeam()
    {
        TeamNameDone(); GUIUtility.keyboardControl = 0;
        if (teamAsking) { teamCloses = true; return; }      // the page waits for the server's answer (4 s at most)
        if (teamRefused) { teamRefused = false; return; }   // it says why; the next tap leaves
        MpTeamName.Close(); PlayerPrefs.Save(); restyleDue = true;
        if (teamBack == Page.Play) GoPlay(teamBackStep, -1); else GoPage(teamBack);
    }

    // the typed name is taken when the field is left (the stickers are redrawn then, not at every letter)
    void TeamNameDone()
    {
        if (teamAsking || teamTyped == null || teamTyped == PlayerTeam.Name) return;
        int my = ++teamAsk; string asked = teamTyped;
        teamAsking = true; teamAskAt = Time.unscaledTime; teamNameLine = "Checking...";
        MpTeamName.Ask(asked, why => { if (my == teamAsk) TeamNameAnswer(why); });
    }
    bool teamRefused;
    void TeamNameAnswer(string why)
    {
        teamAsking = false; teamAsk++;
        teamRefused = why != "" && why != "net";
        teamNameLine = why == "" && !PlayerTeam.HasName ? "" : F2Online.MpNames.SayTeam(why);
        teamTyped = PlayerTeam.Name;                        // (refused: the name he had)
        if (!teamRefused) TeamCarChanged();
        if (teamCloses) { teamCloses = false; if (teamRefused) teamRefused = false; else CloseMyTeam(); }
    }
    void TeamCarChanged()
    {
        QuickTeam.Index = -1; PlayerSuit.SetOwn(Livery.PlayerIndex);
        accentFrame = -100; liveryDue = true; restyleDue = true; studio.PaintCar(Livery.Player[Livery.PlayerIndex]);
    }
    // a change to the design in view: his own from here on
    void TeamDesign(Livery l, bool matte)
    {
        PlayerTeam.SetLook(l, matte);
        if (Livery.PlayerIndex != Livery.Custom) Livery.PlayerIndex = Livery.Custom;
        TeamCarChanged();
    }

    void DrawMyTeamPage()
    {
        var f = Masthead(UiKit.NavDriver, 72f);
        if (teamAsking && Time.unscaledTime - teamAskAt > 4f) { PlayerTeam.SetName(teamTyped); TeamNameAnswer("net"); if (page != Page.MyTeam) return; }
        int li = Livery.PlayerIndex; var l = Livery.Player[li]; bool own = li == Livery.Custom, matte = own && PlayerTeam.Matte;
        float PW = Mathf.Clamp(f.w * 0.37f, U(270), U(330)), px = f.x1 - PW, lw = px - U(18) - f.x0;
        studio.CarFx = Screen.width > 0 ? (f.x0 + lw * 0.5f) / Screen.width : 0.4f;
        studio.CarLivery = l;

        // ---- left: the name over the car
        float e0 = UiKit.Enter(KeyMyTeam, 0);
        UiKit.PushAlpha(e0);
        float nw = Mathf.Min(U(250), lw);
        UiKit.Kicker(new Rect(f.x0, f.top - U(6), nw, U(13)), "Team name", 8.5f);
        TeamNameField(new Rect(f.x0, f.top + U(9), nw, U(40)));
        if (teamNameLine.Length > 0) UiKit.Text(new Rect(f.x0, f.top + U(52), lw, U(14)), teamNameLine, UiKit.Semi, 9.2f, UiKit.Fg);
        studio.Spin(new Rect(f.x0, f.top + U(56), lw, f.foot - U(22) - f.top - U(56)));

        // ---- under it: Back, then the ready-made liveries
        if (UiKit.Link(new Rect(f.x0, f.actY - U(22), U(74), U(44)), "\u2039  Back", null)) { CloseMyTeam(); UiKit.PopAlpha(); return; }
        float rx = f.x0 + U(82), g = U(5), rw = (f.x0 + lw - rx - (Livery.Custom - 1) * g) / Livery.Custom, rh = U(34);
        UiKit.Kicker(new Rect(rx, f.actY - rh * 0.5f - U(16), U(160), U(13)), "Ready-made", 8f);
        for (int i = 0; i < Livery.Custom; i++)
        {
            var r = new Rect(rx + i * (rw + g), f.actY - rh * 0.5f, rw, rh); var p = Livery.Player[i];
            bool hit = UiKit.Press(new Rect(r.x, r.y - U(5), r.width, r.height + U(10)), true, out float pr);
            if (i == li) UiKit.SlantRing(r, UiKit.Fg, U(2f), Mathf.Max(2f, U(1.6f)));
            UiKit.Slant(r, p.primary);
            float bx = r.x + r.width * 0.58f;
            UiKit.Slant(new Rect(bx - U(3), r.y, U(8), r.height), p.accent);
            UiKit.Slant(new Rect(bx, r.y, r.xMax - bx, r.height), p.secondary);
            if (pr > 0.01f) UiKit.Slant(r, UiKit.A(Color.black, 0.18f * pr));
            if (hit && i != li) { TeamNameDone(); Livery.PlayerIndex = i; TeamCarChanged(); }
        }
        UiKit.PopAlpha();

        // ---- right: the three colours
        float e1 = UiKit.Enter(KeyMyTeam, 1), y = f.top - U(6);
        UiKit.PushAlpha(e1);
        UiKit.Kicker(new Rect(px, y, PW, U(13)), "Colours", 8.5f); y += U(15);
        float cg = U(6), cw = (PW - 2f * cg) / 3f, ch = U(38);
        for (int i = 0; i < 3; i++)
        {
            var r = new Rect(px + i * (cw + cg), y, cw, ch); bool on = i == teamPart;
            if (Chip(r, on) && !on) teamPart = i;
            float sl = UiKit.SlantW(ch), d = U(16), dx = r.x + sl * 0.5f + U(10);
            var c = i == 0 ? l.primary : i == 1 ? l.secondary : l.accent;
            UiKit.Dot(new Vector2(dx + d * 0.5f, r.center.y), 9f, UiKit.InkSub); UiKit.Dot(new Vector2(dx + d * 0.5f, r.center.y), 8f, c);
            UiKit.Text(new Rect(dx + d + U(7), r.y, r.xMax - sl * 0.5f - dx - d - U(9), ch), TeamPart[i], UiKit.HeavyItalic, UiKit.Fit(TeamPart[i], UiKit.HeavyItalic, 11.5f, r.xMax - sl * 0.5f - dx - d - U(9), 8f), on ? UiKit.Fg : UiKit.InkSoft);
        }
        y += ch + U(9);
        int cols = 6, cur = PlayerTeam.ToRgb(teamPart == 0 ? l.primary : teamPart == 1 ? l.secondary : l.accent);
        float sw = PW / cols, sh = U(34), sd = U(27);
        for (int i = 0; i < TeamSwatch.Length; i++)
        {
            var r = new Rect(px + (i % cols) * sw, y + (i / cols) * sh, sw, sh); var c = TeamSwatch[i]; bool on = teamSwatchRgb[i] == cur;
            bool hit = UiKit.Press(r, true, out float pr);
            var q = new Rect(r.center.x - sd * 0.5f, r.center.y - sd * 0.5f, sd, sd);
            if (on) UiKit.Outline(new Rect(q.x - U(3), q.y - U(3), sd + U(6), sd + U(6)), UiKit.Fg, 999f, Mathf.Max(2f, U(1.6f)));
            UiKit.Rect(new Rect(q.x - 1f, q.y - 1f, sd + 2f, sd + 2f), UiKit.InkSub, 999f);
            UiKit.Rect(q, pr > 0.01f ? Color.Lerp(c, Color.black, 0.2f * pr) : c, 999f);
            if (!hit || on) continue;
            var n = l; if (teamPart == 0) n.primary = c; else if (teamPart == 1) n.secondary = c; else n.accent = c;
            TeamNameDone(); TeamDesign(n, matte);
        }
        y += 3f * sh + U(8);

        // ---- the pattern and the finish
        UiKit.Kicker(new Rect(px, y, PW, U(13)), "Second colour on", 8.5f); y += U(15);
        float pw = (PW - 3f * cg) / 4f, ph = U(34);
        for (int i = 0; i < 4; i++)
        {
            bool on = l.style == i; var r = new Rect(px + i * (pw + cg), y, pw, ph);
            if (Chip(r, on) && !on) { var n = l; n.style = i; TeamNameDone(); TeamDesign(n, matte); }
            UiKit.Text(r, TeamPattern[i], UiKit.HeavyItalic, UiKit.Fit(TeamPattern[i], UiKit.HeavyItalic, 11f, pw - U(16), 7.5f), on ? UiKit.Fg : UiKit.InkSoft, TextAnchor.MiddleCenter);
        }
        y = f.actY - U(17);
        float fw = Mathf.Min(U(74), (PW - U(110)) * 0.5f);
        for (int i = 0; i < 2; i++)
        {
            bool on = (i == 1) == matte; var r = new Rect(px + i * (fw + cg), y, fw, ph);
            if (Chip(r, on) && !on) { TeamNameDone(); TeamDesign(l, i == 1); }
            UiKit.Text(r, TeamFinish[i], UiKit.HeavyItalic, 10.5f, on ? UiKit.Fg : UiKit.InkSoft, TextAnchor.MiddleCenter);
        }
        if (UiKit.BlackButton(new Rect(f.x1 - U(100), f.actY - U(22), U(100), U(44)), "Done", 17f)) CloseMyTeam();
        UiKit.PopAlpha();
    }

    static bool Chip(Rect r, bool on)
    {
        bool hit = UiKit.Press(r, true, out float p);
        UiKit.Slant(r, on ? UiKit.Chosen : Color.Lerp(UiKit.Chip, UiKit.ChipHi, p));
        if (on) { float h = Mathf.Max(3f, Mathf.Round(U(3f))); UiKit.Slant(new Rect(r.x, r.yMax - h, r.width - UiKit.SlantW(r.height) + UiKit.SlantW(h), h), UiKit.Team); }
        return hit;
    }

    bool teamFocusWas;
    void TeamNameField(Rect r)
    {
        EnsureNameStyle();
        if (teamTyped == null) teamTyped = PlayerTeam.Name;
        bool focused = GUIUtility.keyboardControl != 0;
        if (teamFocus && !focused) TeamNameDone();
        teamFocus = focused;
        if (focused) UiKit.SlantFrame(r, UiKit.Red, UiKit.Paper, Mathf.Max(2f, Mathf.Round(U(1.4f)))); else UiKit.Slant(r, UiKit.Chip);
        float sk = UiKit.SlantW(r.height); var fr = new Rect(r.x + sk + U(8), r.y, r.width - 2f * sk - U(12), r.height);
        teamTyped = GUI.TextField(fr, teamTyped, PlayerTeam.MaxName, nameStyle);
        if (focused && !teamAsking) { if (!teamFocusWas) teamNameLine = ""; }
        teamFocusWas = focused;
        if (!focused && teamTyped.Length == 0) UiKit.Text(fr, "Tap to name it", UiKit.HeavyItalic, 15f, UiKit.InkMuted);
    }

    internal void ShotMyTeam(int part) { OpenMyTeam(Page.Driver); teamPart = Mathf.Clamp(part, 0, 2); }   // DebugShots menu=myteam tpart=0..2
}
