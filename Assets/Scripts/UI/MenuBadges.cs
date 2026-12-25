// MenuBadges.cs — the Badges page (Adi, Dec 19: tapping a badge on the Driver page "should open a page to show all the
// badges and the top tier badges, so that I have the reason to chase something"). Three ladders, one row each: the driver
// rating (E .. A+), the safety rating (S1 .. S6) and the ranked tiers (Bronze .. Champion), every badge of
// UiKit.Badge's sheet with what it takes. The one the player holds is marked YOU, those above are dimmed, the last of
// each ladder is marked TOP. Menu only: nothing of it runs in a race. Strings are made once, the row heads again only
// when their rating moves (no per-frame allocation).
using UnityEngine;

public sealed partial class MenuUI
{
    const string KeyBadges = "badges";
    internal static bool ShotBadgesFlag;   // DebugShots menu=badges
    static readonly string[] DrNames = { "ROOKIE", "CLUB", "CONTENDER", "PRO", "ELITE", "LEGEND" };
    static readonly string[] SrNames = { "S1", "S2", "S3", "S4", "S5", "S6" };
    static readonly string[] SrNeed = { "Start", "30 SR", "45 SR", "60 SR", "75 SR", "90 SR" };
    static readonly string[] RankUp = { "BRONZE", "SILVER", "GOLD", "PLATINUM", "DIAMOND", "CHAMPION" };
    static readonly string[] RankNeed = { "Placement", "III \u00b7 II \u00b7 I", "III \u00b7 II \u00b7 I", "III \u00b7 II \u00b7 I", "III \u00b7 II \u00b7 I", "Top of the season" };
    static readonly string[] BadgeRowKick = { "D R I V E R   R A T I N G", "S A F E T Y   R A T I N G", "R A N K E D" };
    static readonly string[] BadgeRowSub = { "Win races and beat faster drivers to climb.", "Clean laps, no contact, no cutting.", "Season ranks, online. Each has III, II and I." };
    const string BadgesKick = "B A D G E S", BadgesTitle = "CHASE THE TOP", YouTag = "YOU", TopTag = "TOP";
    static readonly Color TopGold = new Color(0.85f, 0.71f, 0.29f);
    static string[] drNames2, drNeed;
    int drHeadKey = int.MinValue, srHeadKey = int.MinValue, rkHeadKey = int.MinValue;
    string drHead = "", srHead = "", rkHead = "";

    void BadgeStrings()
    {
        if (drNeed == null)
        {
            drNeed = new string[6]; drNames2 = new string[6];
            for (int g = 0; g < 6; g++)
            {
                drNeed[g] = g == 0 ? "Start" : DriverRating.Pts(DriverRating.Floor[g]) + " DR";
                drNames2[g] = DrNames[g] + "  " + DriverRating.Grades[g];
            }
        }
        if (drHeadKey != MenuProfile.Dr) { drHeadKey = MenuProfile.Dr; drHead = MenuProfile.DrStr + " DR  \u00b7  " + RankLabel(); }
        int sk = Mathf.RoundToInt(MenuProfile.Sr * 10f);
        if (srHeadKey != sk) { srHeadKey = sk; srHead = MenuProfile.SrStr + " SR  \u00b7  " + MenuProfile.Safety; }
        RankStrings();
        int rk = rankInfoKey * 2 + (RankedLocked ? 1 : 0);
        if (rkHeadKey != rk)
        {
            rkHeadKey = rk;
            rkHead = RankedLocked ? RankedLockedSub : !MpRank.Available ? "Sign in to play" : !MpRank.Placed ? rankSub
                   : rankTitle + "  \u00b7  " + rankPts;
        }
    }

    void DrawBadgesPage()
    {
        MenuProfile.Load();
        BadgeStrings();
        var f = Masthead(UiKit.NavDriver, 62f);
        float x0 = f.x0, x1 = f.x1, W = f.w;
        float e0 = UiKit.Enter(KeyBadges, 0, 0.05f, 0.45f);
        UiKit.PushAlpha(e0);
        float y = f.head - U(2);
        UiKit.Text(new Rect(x0, y, W, U(13)), BadgesKick, UiKit.Heavy, 7.8f, UiKit.InkSub);
        UiKit.Text(new Rect(x0, y + U(11), W, U(28)), BadgesTitle, UiKit.HeavyItalic, 20f, UiKit.Fg);
        UiKit.PopAlpha();

        // (the rows end above the back square's fixed place, bottom left)
        float top = y + U(40), rowGap = U(4), rowH = Mathf.Floor((f.bottom - U(38) - U(52) - U(4) - top - 2f * rowGap) / 3f);
        int placedTier = MpRank.Available && MpRank.Placed ? Mathf.Clamp(MpRank.Tier, 0, 5) : -1;
        for (int r = 0; r < 3; r++)
        {
            float er = UiKit.Enter(KeyBadges, 1 + r, 0.05f + 0.05f * r, 0.45f);
            UiKit.PushAlpha(er);
            var row = UiKit.Slide(new Rect(x0, top + r * (rowH + rowGap), W, rowH), er, 14f);
            int cur = r == 0 ? Mathf.Clamp(MenuProfile.DrGrade, 0, 5) : r == 1 ? 5 - Mathf.Clamp(MenuProfile.Grade, 0, 5) : placedTier;
            int pips = r == 0 ? DrPips() : r == 1 ? SafetyPips() : -1;
            BadgeRow(row, r, cur, pips, r == 0 ? drHead : r == 1 ? srHead : rkHead, r == 2 && RankedLocked);
            UiKit.PopAlpha();
        }

        if (EarthHome.Square(new Rect(f.x0 + U(14), f.bottom - U(38) - U(48), U(44), U(44)), UiKit.IconBack)) Back();
    }

    // one ladder: the slanted plate, its name, where the player is, a line on how to climb, then its six badges
    void BadgeRow(Rect row, int r, int cur, int pips, string head, bool locked)
    {
        UiKit.Slant(row, UiKit.Chip);
        float sk = UiKit.SlantW(row.height);
        float ix = row.x + sk + U(10), iw = Mathf.Min(U(168), row.width * 0.26f);
        float cy = row.y + row.height * 0.5f;
        UiKit.Text(new Rect(ix, cy - U(24), iw, U(12)), BadgeRowKick[r], UiKit.Heavy, 7f, UiKit.InkSub);
        UiKit.Text(new Rect(ix, cy - U(13), iw, U(20)), head, UiKit.HeavyItalic, UiKit.Fit(head, UiKit.HeavyItalic, 12.5f, iw, 8f), UiKit.Fg);
        UiKit.Text(new Rect(ix, cy + U(8), iw, U(24)), BadgeRowSub[r], UiKit.Medium, 7.6f, UiKit.InkSub, TextAnchor.UpperLeft, true);

        float cx0 = ix + iw + U(8), cx1 = row.xMax - sk - U(6), cw = (cx1 - cx0) / 6f;
        float bs = Mathf.Min(row.height - U(30), cw * 0.62f);
        float by = row.y + U(5);
        int baseCell = r == 0 ? UiKit.BadgeDr : r == 1 ? UiKit.BadgeSr : UiKit.BadgeRank;
        for (int i = 0; i < 6; i++)
        {
            float mx = cx0 + cw * (i + 0.5f);
            var br = new Rect(mx - bs * 0.5f, by, bs, bs);
            bool got = i <= cur, isCur = i == cur, isTop = i == 5;
            if (isCur) UiKit.BadgeIdle(br, baseCell + i, pips, 0.25f + 0.2f * r);
            else
            {
                // above the player: dimmed (the top one a little less: it is the one to chase)
                if (!got) UiKit.PushAlpha(locked ? 0.3f : isTop ? 0.7f : 0.38f);
                UiKit.Badge(br, baseCell + i);
                if (!got) UiKit.PopAlpha();
            }
            string nm = r == 0 ? drNames2[i] : r == 1 ? SrNames[i] : RankUp[i];
            string need = r == 0 ? drNeed[i] : r == 1 ? SrNeed[i] : RankNeed[i];
            float ny = by + bs + U(1);
            UiKit.Text(new Rect(mx - cw * 0.5f, ny, cw, U(12)), nm, UiKit.HeavyItalic, UiKit.Fit(nm, UiKit.HeavyItalic, 8.2f, cw - U(4), 6f), got ? UiKit.Fg : UiKit.InkMuted, TextAnchor.MiddleCenter);
            UiKit.Text(new Rect(mx - cw * 0.5f, ny + U(11), cw, U(11)), need, UiKit.Medium, UiKit.Fit(need, UiKit.Medium, 7.2f, cw - U(4), 5.5f), UiKit.InkSub, TextAnchor.MiddleCenter);
            // the tags: YOU on the held badge, TOP on the last of the ladder
            if (isCur || isTop)
            {
                string tg = isCur ? YouTag : TopTag;
                float tw = U(24), th = U(10);
                var tr = new Rect(br.xMax - tw * 0.55f, br.y - U(1), tw, th);
                UiKit.Slant(tr, isCur ? UiKit.Red : TopGold);
                UiKit.Text(tr, tg, UiKit.HeavyItalic, 6.4f, isCur ? Color.white : UiKit.Paper, TextAnchor.MiddleCenter);
            }
        }
    }
}
