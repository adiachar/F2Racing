// MenuRanked.cs — Home's Ranked card (Adi, Dec 13: "Ranked feels hidden inside the Multiplayer menu"): it takes the right-hand
// card in place of the next-race card. The player's medal (UiKit.Badge, the hexagon set), the rank, the points and the bar
// to the next division, the season and its days left, and a button into Ranked (MpMenu.OpenRanked). Colours: the tier's own
// (never the brand red: RACE is the one red block). The data is MpRank (the Multiplayer lane); strings are rebuilt when its
// Version moves. The track line above RACE (the old next-race card's job) is TrackLine.
using UnityEngine;

public sealed partial class MenuUI
{
    static readonly Color[] RankCol =
    {
        new Color(0.66f, 0.42f, 0.27f), new Color(0.60f, 0.63f, 0.67f), new Color(0.76f, 0.63f, 0.27f),
        new Color(0.31f, 0.62f, 0.60f), new Color(0.44f, 0.66f, 0.85f), new Color(0.82f, 0.19f, 0.16f),
    };
    static readonly string[] RankNames = { "Bronze", "Silver", "Gold", "Platinum", "Diamond", "Champion" }, RankDiv = { "III", "II", "I" };
    int rankInfoKey = int.MinValue; string rankTitle = "", rankPts = "", rankNext = "", rankSub = "", rankButton = "Play ranked";

    void RankStrings()
    {
        int k = MpRank.Version * 64 + (MpRank.Available ? 1 : 0) + (MpRank.Placed ? 2 : 0) + MpRank.PlacementLeft * 4;
        if (k == rankInfoKey) return;
        rankInfoKey = k;
        if (!MpRank.Available) { rankTitle = "RANKED"; rankSub = "Sign in to play"; rankPts = rankNext = ""; rankButton = "Play ranked"; return; }
        if (!MpRank.Placed)
        {
            rankTitle = "UNRANKED"; rankSub = MpRank.PlacementLeft == 1 ? "1 placement race left" : MpRank.PlacementLeft + " placement races left";
            rankPts = rankNext = ""; rankButton = "Start placement"; return;
        }
        rankTitle = string.IsNullOrEmpty(MpRank.TierName) ? RankNames[Mathf.Clamp(MpRank.Tier, 0, 5)].ToUpperInvariant() : MpRank.TierName;
        rankPts = MpRank.Points.ToString("N0") + " RP"; rankButton = "Play ranked"; rankSub = "";
        if (MpRank.NextPoints <= 0 || MpRank.Tier >= 5) rankNext = "Top rank";
        else
        {
            int nt = MpRank.Division >= 2 ? MpRank.Tier + 1 : MpRank.Tier, nd = MpRank.Division >= 2 ? 0 : MpRank.Division + 1;
            rankNext = Mathf.Max(0, MpRank.NextPoints - MpRank.Points) + " RP to " + RankNames[Mathf.Clamp(nt, 0, 5)] + (nt >= 5 ? "" : " " + RankDiv[nd]);
        }
    }

    // the card (the same slanted plate as the old next-race card); true when it, or its button, is tapped
    // Ranked opens at driver level 7 (Adi, Dec 14): below it the card shows a small lock top right and does not open
    public const int RankedLevel = 7;
    const int KeyRankShake = 0x5A7C;
    const string RankedLockedSub = "Unlocks at level 7";
    static int lockGlyphR = -2;
    public static bool RankedLocked { get { MenuProfile.Load(); return MenuProfile.Level < RankedLevel; } }
    bool RankedCard(Rect card)
    {
        RankStrings();
        bool locked = RankedLocked;
        bool placed = MpRank.Available && MpRank.Placed;
        Color tc = placed ? RankCol[Mathf.Clamp(MpRank.Tier, 0, 5)] : UiKit.InkSub;
        // (Adi, Dec 17) locked: a tap makes the card shake a little, as if it resists (0.35 s, fading; a short buzz)
        float shakeT = UiKit.Since(KeyRankShake);
        if (shakeT < 0.35f) { float u = 1f - shakeT / 0.35f; card.x += Mathf.Round(U(4f) * u * u * Mathf.Sin(shakeT * 62f)); UiKit.Busy(0.1f); }
        bool hit = UiKit.Press(card, true, out float pn);
        if (locked) { if (hit) { UiKit.Mark(KeyRankShake); Haptics.Pulse(18, 90); } hit = false; pn = 0f; }
        UiKit.Slant(UiKit.SlantGrow(card, U(3.6f)), UiKit.Paper);
        UiKit.Slant(card, Color.Lerp(UiKit.Chip, UiKit.ChipHi, pn));
        float sk = UiKit.SlantW(card.height), px = card.x + sk * 0.5f + U(24), pw = card.xMax - sk * 0.5f - U(22) - px;
        // the kicker and the season's days left
        UiKit.Kicker(new Rect(px, card.y + U(10), pw * 0.7f, U(13)), MpRank.SeasonName.Length > 0 ? "Ranked  ·  " + MpRank.SeasonName : "Ranked", tc, 8.2f);
        if (locked)
        {
            if (lockGlyphR == -2) lockGlyphR = UiKit.GlyphIndex("lockc");
            float ls = U(15);
            UiKit.Glyph(new Rect(card.xMax - UiKit.SlantW(U(18)) - U(14) - ls, card.y + U(9), ls, ls), lockGlyphR, UiKit.InkSoft);
        }
        else if (MpRank.Available && MpRank.DaysLeftText.Length > 0) UiKit.Text(new Rect(px, card.y + U(10), pw, U(13)), MpRank.DaysLeftText, UiKit.Medium, 8.2f, UiKit.InkSub, TextAnchor.MiddleRight);
        // the medal (dim until there is a rank), the pips of the division under it
        float ms = U(74); var mr = new Rect(px - U(4), card.y + U(26), ms, ms);
        // the rank-up look under the medal: light rays and a glow in the tier's colour (a pre-baked texture: no per-frame cost)
        // kept inside the card (Adi, Dec 14: the glow spilled past its edge): no bigger than twice the medal's distance to the
        // nearest edge (the slanted left one measured at the medal's height)
        float edgeL = card.x + sk * (1f - (mr.center.y - card.y) / card.height);
        float rs = 2f * Mathf.Min(Mathf.Min(mr.center.x - edgeL, mr.center.y - card.y), card.yMax - mr.center.y) * 0.96f;
        // idle motion (Adi, Dec 17): the rays turn slowly (a turn a minute), the glow breathes, the medal floats a little and
        // pops now and then, and a faint light crosses the card every 9 s
        // (the light band that crossed the card is gone: Adi, Dec 17, "what is this thing?": it read as a fault)
        var rr = new Rect(mr.center.x - rs * 0.5f, mr.center.y - rs * 0.5f, rs, rs);
        float ra = (placed ? 0.55f : 0.32f) * (0.85f + 0.15f * UiKit.Wave(4.6f, 0.1f) + 0.35f * UiKit.PopAmount(0.15f));
        if (Event.current == null || Event.current.type == EventType.Repaint)
        {
            var gm = GUI.matrix;
            GUIUtility.RotateAroundPivot((Time.unscaledTime * 14f) % 360f, rr.center);   // (Adi, Dec 17: "it should always animate": faster and brighter, so the turning is seen at once)
            UiKit.Rays(rr, tc, ra);
            GUI.matrix = gm;
        }
        mr.y += U(1.6f) * UiKit.Wave(3.8f, 0.2f);
        // no rank yet: the medal is dimmed but solid (Adi, Dec 17: the rays showed through it and hid it), so it sits in front of the rays
        var mc = GUI.color; if (!placed) GUI.color = new Color(mc.r * 0.6f, mc.g * 0.6f, mc.b * 0.6f, mc.a);
        UiKit.Badge(UiKit.Pop(mr, 0.15f), UiKit.BadgeRank + (placed ? Mathf.Clamp(MpRank.Tier, 0, 5) : 0), placed && MpRank.Tier < 5 ? Mathf.Clamp(MpRank.Division, 0, 2) + 1 : -1);
        GUI.color = mc;
        float tx = mr.xMax + U(8), tw = card.xMax - sk * 0.5f - U(22) - tx;
        UiKit.Text(new Rect(tx, card.y + U(26), tw, U(28)), rankTitle, UiKit.HeavyItalic, UiKit.Fit(rankTitle, UiKit.HeavyItalic, 21f, tw, 12f), UiKit.Fg);
        if (placed)
        {
            UiKit.Text(new Rect(tx, card.y + U(52), tw, U(16)), rankPts, UiKit.HeavyItalic, 11f, UiKit.InkSub);
            UiKit.Meter(new Rect(tx, card.y + U(74), tw, Mathf.Max(2f, Mathf.Round(U(4f)))), MpRank.Progress01, tc);
            UiKit.Text(new Rect(tx, card.y + U(80), tw, U(15)), rankNext, UiKit.HeavyItalic, UiKit.Fit(rankNext, UiKit.HeavyItalic, 9.5f, tw, 7f), UiKit.Fg);
        }
        else
        {
            // (Adi, Dec 17) locked: the one line says when it opens
            string sub = locked ? RankedLockedSub : rankSub;
            UiKit.Text(new Rect(tx, card.y + U(54), tw, U(15)), sub, UiKit.Medium, UiKit.Fit(sub, UiKit.Medium, 9.2f, tw, 7f), locked ? UiKit.Fg : UiKit.InkSub);
            if (MpRank.Available && !locked)   // five steps, one lit per placement race done
            {
                float sw = Mathf.Min(U(22), (tw - 4f * U(3)) / 5f);
                for (int i = 0; i < 5; i++) UiKit.Slant(new Rect(tx + i * (sw + U(3)), card.y + U(76), sw, U(5)), i < 5 - MpRank.PlacementLeft ? UiKit.Fg : UiKit.PaperTrack);
            }
        }
        // the button: outlined in the tier's colour, not red
        var br = new Rect(px, card.yMax - U(42), pw, U(30));
        bool bh = UiKit.Press(br, !locked, out float bp);
        if (locked) UiKit.PushAlpha(0.45f);
        UiKit.SlantFrame(br, tc, Color.Lerp(UiKit.Chosen, UiKit.ChipHi, bp), Mathf.Max(2f, Mathf.Round(U(1.6f))));
        string bt = UiKit.Upper(rankButton); float bs = UiKit.Fit(bt, UiKit.HeavyItalic, 12f, br.width - U(60), 8f);
        float bw2 = UiKit.Width(bt, UiKit.HeavyItalic, bs), bx = br.center.x - (bw2 + U(24)) * 0.5f;
        UiKit.Text(new Rect(bx, br.y, bw2 + U(4), br.height), bt, UiKit.HeavyItalic, bs, UiKit.Fg);
        UiKit.Icon(new Rect(bx + bw2 + U(10), br.center.y - U(5), U(10), U(10)), UiKit.IconArrow, UiKit.Fg);
        if (locked) UiKit.PopAlpha();
        return !locked && (hit || bh);
    }

    // the old next-race card's job, as one line above RACE: "QUICK RACE · TEST TRACK" (tap: the circuit step, or the career hub)
    int trackLineKey = int.MinValue; string trackLine = "";
    bool TrackLine(Rect r)
    {
        if (trackLineKey != homeKey || trackLine.Length == 0)
        {
            trackLineKey = homeKey;
            int d = homeNext.IndexOf('·'); string a = d >= 0 ? homeNext.Substring(d + 1).Trim() : homeNext;
            trackLine = UiKit.Caps(a + "  ·  " + homeName);
        }
        bool hit = UiKit.Press(r, true, out float p);
        float sz = UiKit.Fit(trackLine, UiKit.Heavy, 8.4f, r.width - U(18), 6.5f), w = UiKit.Width(trackLine, UiKit.Heavy, sz);
        float x = r.xMax - w - U(18);
        UiKit.Text(new Rect(x, r.y, w + U(4), r.height), trackLine, UiKit.Heavy, sz, Color.Lerp(UiKit.InkSub, UiKit.Fg, p), TextAnchor.MiddleLeft);
        UiKit.Icon(new Rect(r.xMax - U(11), r.center.y - U(4.5f), U(9), U(9)), UiKit.IconNext, Color.Lerp(UiKit.InkSub, UiKit.Fg, p));
        return hit;
    }
}
