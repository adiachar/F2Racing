// MenuChallenges.cs — the CHALLENGES page (Adi, Dec 13): three daily and three weekly challenges with their progress and a
// CLAIM button (XP), the streak at the top right. The logic and the save keys are in Career/Challenges.cs. The Home chip
// ("Today 1 / 3") is drawn by MenuHome (ChallengeChip). Nothing is built per frame: the strings live in the Items.
using UnityEngine;

public sealed partial class MenuUI
{
    const string KeyChallenges = "challenges";
    // the icons (Resources/Ui/UiChallenges.png, 4x4 cells, white; Tools/UiIcons/build_challenge_icons.py): a challenge's kind is its cell
    const int IcFlame = 8, IcSun = 9, IcCalendar = 10, IcCheck = 11, IcBolt = 12;
    static Texture2D icTex;
    static void ChIcon(Rect r, int cell, Color ink)
    {
        var ev = Event.current; if (ev != null && ev.type != EventType.Repaint) return;
        if (icTex == null) { icTex = Resources.Load<Texture2D>("Ui/UiChallenges"); if (icTex == null) return; }
        var oc = GUI.color; GUI.color = UiKit.TintOf(ink);
        GUI.DrawTextureWithTexCoords(r, icTex, new Rect((cell % 4) * 0.25f, 1f - (cell / 4 + 1) * 0.25f, 0.25f, 0.25f));
        GUI.color = oc;
    }
    static readonly Color ChGreen = new Color(0.37f, 0.62f, 0.43f), ChGreenDim = new Color(0.24f, 0.36f, 0.28f);

    // (Dec 14, Adi: the canvas v2 design) the title with the day's count; on the left YOUR LEVEL and NEXT REWARDS (the next
    // driver-card statuses and the backgrounds they open, MenuCard.cs); the three daily challenges as tall cards; the weekly
    // three on a wide banner with the trophy render. The streak chip stays top right. Strings change only when a key does.
    int chKey = -1; string chKick = "", chLvl = "", chXp = "";
    readonly string[] chRewLv = new string[2], chRewName = new string[2]; readonly int[] chRewStatus = { -1, -1 };
    void ChallengeStrings()
    {
        MenuProfile.Load();
        int k = (MenuProfile.Xp * 8 + Challenges.DoneToday) * 3 + (Challenges.HasReward ? 1 : 0);
        if (k == chKey) return; chKey = k;
        int lv = MenuProfile.Level, st = StatusOf(lv);
        chKick = "Today  \u00b7  " + (Challenges.DoneToday >= Challenges.Count ? "all done" : Challenges.DoneToday + " of " + Challenges.Count + " done");
        chLvl = "LEVEL " + lv;
        int nextLv = st < 5 ? StatusLevel[st + 1] : 0;
        chXp = MenuProfile.XpStr + (nextLv > 0 ? "  \u00b7  next reward at Level " + nextLv : "");
        for (int i = 0; i < 2; i++)
        {
            int s2 = st + 1 + i;
            if (s2 > 5) { chRewStatus[i] = -1; continue; }
            chRewStatus[i] = s2; chRewLv[i] = "LV " + StatusLevel[s2];
            string bg = null;
            for (int b = 0; b < BackgroundNames.Length; b++) if (BackgroundStatus[b] == s2) bg = BackgroundNames[b];
            string nm = StatusNames[s2].Substring(0, 1) + StatusNames[s2].Substring(1).ToLowerInvariant() + " status";
            chRewName[i] = bg != null ? nm + "  \u00b7  " + bg + " card" : nm;
        }
    }

    void DrawChallengesPage()
    {
        Challenges.Refresh();
        ChallengeStrings();
        var f = Masthead(UiKit.NavChallenges);
        float x0 = f.x0, x1 = f.x1, W = f.w;
        float e0 = UiKit.Enter(KeyChallenges, 0, 0.05f, 0.45f);
        UiKit.PushAlpha(e0);
        const float sk8 = UiKit.SkewPanel;

        // ---- the heading (kicker, the big italic title with the accent slash) and the streak
        float y = f.top - U(6);
        UiKit.Kicker(new Rect(x0 + U(2), y, U(260), U(14)), chKick, 8.6f);
        float tw0 = UiKit.Width("CHALLENGES", UiKit.HeavyItalic, 26f);
        UiKit.Text(new Rect(x0, y + U(12), tw0 + U(8), U(34)), "CHALLENGES", UiKit.HeavyItalic, 26f, UiKit.Fg);
        UiKit.Slant(new Rect(x0 + tw0 + U(6), y + U(19), U(7), U(20)), UiKit.Team);
        float cw = Mathf.Clamp(W * 0.28f, U(170), U(200)), ch = U(30);   // 4:3: at least room for the days and the five steps
        var chip = new Rect(x1 - cw, y + U(10), cw, ch);
        UiKit.Slant(chip, UiKit.Chip);
        float sk = UiKit.SlantW(ch), cx = chip.x + sk + U(8);
        ChIcon(new Rect(cx - U(2), chip.center.y - U(11), U(22), U(22)), IcFlame, Challenges.Streak > 0 ? new Color(0.89f, 0.55f, 0.27f) : UiKit.InkMuted);
        string ss = Challenges.StreakStr; float sw = UiKit.Width(ss, UiKit.HeavyItalic, 12.5f);
        UiKit.Text(new Rect(cx + U(24), chip.y, sw + U(4), ch), ss, UiKit.HeavyItalic, 12.5f, UiKit.Fg);
        // five steps to the full bonus: one lit per day (2 % XP each)
        float px = chip.xMax - sk - U(8) - 5f * U(11) + U(3);
        for (int i = 0; i < 5; i++) UiKit.Slant(new Rect(px + i * U(11), chip.center.y - U(3), U(8), U(6)), i < Challenges.Streak ? ChGreen : UiKit.PaperTrack);

        // ---- the body: the level column on the left, the daily cards, the weekly banner
        float by = f.top + U(46), bb = f.foot - U(10), bh = bb - by, gap = Mathf.Max(3f, U(8f));
        float lw = Mathf.Clamp(W * 0.23f, U(128), U(196));
        float lh1 = Mathf.Round(bh * 0.52f);
        LevelTile(new Rect(x0, by, lw, lh1 - gap * 0.5f));
        RewardsTile(new Rect(x0, by + lh1 + gap * 0.5f, lw, bh - lh1 - gap * 0.5f));
        float rx0 = x0 + lw + U(14), RW = x1 - rx0;
        float dh = Mathf.Round(bh * 0.54f), wy = by + dh + gap;
        Order(Challenges.Daily, ordD); Order(Challenges.Weekly, ordW);
        float dsl = UiKit.SlantW(dh, sk8), dcw = (RW + 2f * (dsl - gap)) / 3f;
        for (int i = 0; i < Challenges.Count; i++)
        {
            float ei = UiKit.Enter(KeyChallenges, 1 + i, 0.06f, 0.4f);
            DailyCard(UiKit.Rise(new Rect(rx0 + i * (dcw - dsl + gap), by, dcw, dh), ei, 10f), Challenges.Daily[ordD[i]], ordD[i], i);
        }
        WeeklyBanner(new Rect(rx0, wy, RW, bb - wy));
        UiKit.PopAlpha();

        if (UiKit.Link(new Rect(x0, f.actY - U(22), U(96), U(44)), "\u2039  Back", "Home")) Back();
        UiKit.Text(new Rect(x0 + U(120), f.actY - U(8), x1 - x0 - U(120), U(16)), "Rewards are XP. Only races against rivals count, and a clean day keeps your streak going.", UiKit.Body, 8.4f, UiKit.InkMuted, TextAnchor.MiddleRight);
    }

    // a leaning tile's left edge at height y (the lean of the tall panels)
    static float LeanL(Rect r, float y) => r.x + UiKit.SlantW(r.yMax - y, UiKit.SkewPanel);

    void LevelTile(Rect r)
    {
        const float sk = UiKit.SkewPanel;
        UiKit.Slant(r, UiKit.Chip, sk);
        float iw = r.width - UiKit.SlantW(r.height, sk) - U(26);
        float y = r.y + U(12);
        UiKit.Kicker(new Rect(LeanL(r, y + U(7)) + U(14), y, iw, U(14)), "Your level", 8.2f);
        y += U(14);
        UiKit.Text(new Rect(LeanL(r, y + U(14)) + U(13), y, iw + U(8), U(30)), chLvl, UiKit.HeavyItalic, UiKit.Fit(chLvl, UiKit.HeavyItalic, 22f, iw, 14f), UiKit.Fg);
        y = r.yMax - U(34);
        UiKit.Meter(new Rect(LeanL(r, y) + U(14), y, iw * 0.92f, Mathf.Max(2f, Mathf.Round(U(3.5f)))), MenuProfile.XpFrac, UiKit.Fg);
        y += U(9);
        UiKit.Text(new Rect(LeanL(r, y + U(7)) + U(14), y, iw, U(14)), chXp, UiKit.Body, UiKit.Fit(chXp, UiKit.Body, 8.4f, iw, 6f), UiKit.InkSub);
    }

    void RewardsTile(Rect r)
    {
        const float sk = UiKit.SkewPanel;
        UiKit.Slant(r, UiKit.Chip, sk);
        float iw = r.width - UiKit.SlantW(r.height, sk) - U(26);
        float y = r.y + U(12);
        UiKit.Kicker(new Rect(LeanL(r, y + U(7)) + U(14), y, iw, U(14)), "Next rewards", 8.2f);
        y += U(22);
        float rowH = Mathf.Min(U(32), (r.yMax - U(8) - y) / 2f);
        for (int i = 0; i < 2; i++)
        {
            if (chRewStatus[i] < 0) { if (i == 0) UiKit.Text(new Rect(LeanL(r, y + U(10)) + U(14), y, iw, U(20)), "Every reward is yours", UiKit.Body, 9f, UiKit.InkSub); break; }
            float lx = LeanL(r, y + rowH * 0.5f) + U(12), es = rowH * 0.95f;
            StatusEmblem(new Rect(lx, y + (rowH - es) * 0.5f, es, es), chRewStatus[i]);
            float tx = lx + es + U(6), lvw = UiKit.Width(chRewLv[i], UiKit.HeavyItalic, 10f);
            UiKit.Text(new Rect(tx, y, lvw + U(4), rowH), chRewLv[i], UiKit.HeavyItalic, 10f, CardGold);
            float nx = tx + lvw + U(7), nw = r.xMax - nx - U(14) - UiKit.SlantW(r.height, sk) * 0.5f;
            UiKit.Text(new Rect(nx, y, nw, rowH), chRewName[i], UiKit.Body, UiKit.Fit(chRewName[i], UiKit.Body, 8.8f, nw, 5.4f), UiKit.InkSoft);
            y += rowH;
        }
    }

    static readonly string[] DailyNum = { "Daily 1", "Daily 2", "Daily 3" };
    // a daily challenge as a tall card: DAILY n and its state, the icon, the title (two lines), the bar and the count, the reward / CLAIM
    void DailyCard(Rect r, Challenges.Item it, int idx, int pos)
    {
        const float sk = UiKit.SkewPanel;
        bool done = it.Done, claimed = it.claimed, ready = it.Claimable;
        UiKit.Slant(r, claimed ? Color.Lerp(UiKit.Chip, UiKit.Paper, 0.35f) : ready ? Color.Lerp(UiKit.ChosenPanel, ChGreen, 0.12f) : UiKit.Chip, sk);
        if (ready)
        {   // the lifted card: a bar along its top in green (the reward waiting)
            float bh = Mathf.Max(3f, Mathf.Round(U(3.5f))), sl0 = UiKit.SlantW(r.height, sk), sb = UiKit.SlantW(bh, sk);
            UiKit.Slant(new Rect(r.x + sl0 - sb, r.y, r.width - sl0 + sb, bh), ChGreen, sk);
        }
        float iw = r.width - UiKit.SlantW(r.height, sk) - U(24);
        float y = r.y + U(12);
        float kx = LeanL(r, y + U(7)) + U(13);
        UiKit.Kicker(new Rect(kx, y, iw, U(14)), DailyNum[pos], 7.8f);
        string state = claimed ? "\u2713  CLAIMED" : done ? "\u2713  DONE" : null;
        if (state != null) UiKit.Text(new Rect(LeanL(r, y + U(21)) + U(13), y + U(14), iw, U(12)), state, UiKit.Heavy, 7.4f, claimed ? UiKit.InkSub : ChGreen);
        // the kind's icon, big, in the top right corner (clear of the title)
        float is0 = Mathf.Clamp(r.height * 0.3f, U(22), U(34)), ix = r.xMax - UiKit.SlantW(U(12) + is0 * 0.5f, sk) - U(12) - is0;
        ChIcon(new Rect(ix, r.y + U(10), is0, is0), done ? IcCheck : it.kind, claimed ? UiKit.InkSub : done ? ChGreen : UiKit.Fg);
        // the title (up to two lines) sits above the bar row; the reward row at the bottom
        float ry = r.yMax - U(26), my = ry - U(14), ty = my - U(34);
        Color ink = claimed ? UiKit.InkSub : UiKit.Fg;
        float tsz = 11.5f; while (tsz > 8.5f && UiKit.Height(it.title, UiKit.HeavyItalic, tsz, iw) > U(32)) tsz -= 0.5f;
        UiKit.Text(new Rect(LeanL(r, ty + U(16)) + U(13), ty, iw, U(33)), it.title, UiKit.HeavyItalic, tsz, ink, TextAnchor.LowerLeft, true);
        float frac = it.target > 0 ? (float)it.prog / it.target : 0f, mx = LeanL(r, my) + U(13), mw = iw * 0.62f;
        UiKit.Meter(new Rect(mx, my + U(4), mw, Mathf.Max(2f, Mathf.Round(U(3.5f)))), frac, done ? ChGreen : UiKit.Fg);
        UiKit.Text(new Rect(mx + mw + U(6), my - U(3), iw - mw - U(4), U(16)), it.count, UiKit.HeavyItalic, 8.8f, UiKit.InkSoft);
        float rlx = LeanL(r, ry + U(9)) + U(13);
        if (ready)
        {
            var br = new Rect(rlx - U(2), ry - U(3), Mathf.Min(iw, U(88)), U(22));
            float gs = br.height * 3.2f; UiKit.Rays(new Rect(br.center.x - gs * 0.5f, br.center.y - gs * 0.5f, gs, gs), ChGreen, 0.45f, true);
            if (UiKit.SlantButton(br, "Claim", ChGreen, false, 9f)) Challenges.Claim(false, idx);
        }
        else UiKit.Text(new Rect(rlx, ry, iw, U(16)), it.reward, UiKit.Heavy, 8.4f, claimed ? UiKit.InkMuted : CardGold);
    }

    // the weekly three on one wide banner: the trophy render fades in from the right; a row each (icon, title, bar, count, reward)
    void WeeklyBanner(Rect r)
    {
        const float sk = UiKit.SkewPanel;
        UiKit.Slant(r, UiKit.Chip, sk);
        bool pic = r.width >= U(380);   // narrow (4:3): the rows take the whole banner, no picture
        if (pic) UiKit.PhotoRight(r, UiKit.PhotoWeekly, 0.9f);
        float y = r.y + U(10);
        float lx = LeanL(r, y + U(7)) + U(14), cw = pic ? Mathf.Min(r.width * 0.5f, r.width - r.height * 1000f / 260f * 0.72f) : r.width - UiKit.SlantW(r.height, UiKit.SkewPanel) - U(28);
        ChIcon(new Rect(lx, y - U(1), U(14), U(14)), IcCalendar, UiKit.InkSub);
        UiKit.Kicker(new Rect(lx + U(19), y, cw, U(14)), "Weekly", 8.2f);
        UiKit.Text(new Rect(lx + U(19), y, cw - U(19), U(14)), Challenges.WeeklyLeft, UiKit.Medium, 8.2f, UiKit.InkSub, TextAnchor.MiddleRight);
        y += U(20);
        float rh = (r.yMax - U(8) - y) / 3f;
        for (int i = 0; i < Challenges.Count; i++)
        {
            var it = Challenges.Weekly[ordW[i]];
            float ry = y + i * rh, rx = LeanL(r, ry + rh * 0.5f) + U(12);
            WeeklyRow(new Rect(rx, ry, cw - (rx - lx) + U(2), rh), it, ordW[i]);
        }
    }

    void WeeklyRow(Rect r, Challenges.Item it, int idx)
    {
        bool done = it.Done, claimed = it.claimed;
        Color ink = claimed ? UiKit.InkSub : UiKit.Fg;
        float is0 = Mathf.Min(U(16), r.height - U(4));
        ChIcon(new Rect(r.x, r.center.y - is0 * 0.5f, is0, is0), done ? IcCheck : it.kind, claimed ? UiKit.InkSub : done ? ChGreen : UiKit.InkSoft);
        float x = r.x + is0 + U(7), rw = U(70), tw = r.width - (x - r.x) - rw - U(8);
        float tw1 = tw * 0.58f;
        UiKit.Text(new Rect(x, r.y, tw1, r.height), it.title, UiKit.HeavyItalic, UiKit.Fit(it.title, UiKit.HeavyItalic, Mathf.Min(10f, r.height / U(1) * 0.55f), tw1, 6.5f), ink);
        float mx = x + tw1 + U(8), mw = tw - tw1 - U(8) - U(34), frac = it.target > 0 ? (float)it.prog / it.target : 0f;
        if (mw > U(12)) UiKit.Meter(new Rect(mx, r.center.y - U(1.5f), mw, Mathf.Max(2f, Mathf.Round(U(3f)))), frac, done ? ChGreen : UiKit.Fg);
        UiKit.Text(new Rect(mx + Mathf.Max(0f, mw) + U(5), r.y, U(34), r.height), it.count, UiKit.HeavyItalic, 8.2f, UiKit.InkSoft);
        var br = new Rect(r.xMax - rw, r.center.y - U(10), rw, U(20));
        if (it.Claimable) { if (UiKit.SlantButton(br, "Claim", ChGreen, false, 8.4f)) Challenges.Claim(true, idx); }
        else UiKit.Text(br, claimed ? "CLAIMED" : it.reward, UiKit.Heavy, 8.2f, claimed ? UiKit.InkMuted : CardGold, TextAnchor.MiddleRight);
    }

    readonly int[] ordD = { 0, 1, 2 }, ordW = { 0, 1, 2 };
    static float OrderKey(Challenges.Item it) => it.Claimable ? -1f : it.claimed ? 2f : 1f - (it.target > 0 ? (float)it.prog / it.target : 0f);
    static void Order(Challenges.Item[] set, int[] ord)
    {
        for (int i = 0; i < ord.Length; i++) ord[i] = i;
        for (int i = 1; i < ord.Length; i++)
            for (int j = i; j > 0 && OrderKey(set[ord[j]]) < OrderKey(set[ord[j - 1]]); j--) { int t = ord[j]; ord[j] = ord[j - 1]; ord[j - 1] = t; }
    }

    // Home: a small chip under the next-race card (tap: the Challenges page). Three steps = the day's three challenges (a lit
    // step per finished one); a reward waiting turns it green with "Claim" (the only time it shouts); all claimed: quiet
    bool ChallengeChip(Rect r)
    {
        bool hit = UiKit.Press(r, true, out float pd);
        Challenges.Refresh();
        bool ready = Challenges.HasReward, allDone = Challenges.DoneToday >= Challenges.Count && !ready;
        Color bg = ready ? Color.Lerp(UiKit.Chip, ChGreen, 0.20f) : UiKit.Chip;
        UiKit.Slant(r, Color.Lerp(bg, UiKit.ChipHi, pd));
        float sk = UiKit.SlantW(r.height), x = r.x + sk + U(12);
        UiKit.Kicker(new Rect(x, r.y, U(40), r.height), "Today", ready ? UiKit.Fg : UiKit.InkSub, 8.2f);
        string label = ready ? "Reward ready" : allDone ? "All done today" : "Daily challenges";
        float rx = r.xMax - sk - U(14);
        if (ready) { UiKit.Text(new Rect(rx - U(60), r.y, U(60), r.height), "CLAIM \u203a", UiKit.HeavyItalic, 10.5f, ChGreen, TextAnchor.MiddleRight); rx -= U(66); }
        else UiKit.Icon(new Rect(rx - U(10), r.center.y - U(5), U(10), U(10)), UiKit.IconNext, UiKit.InkSub);
        float stepW = U(13), px = (ready ? rx : rx - U(18)) - 3f * stepW;
        // the label ends before the steps (narrow screens: 4:3, 16:10 shrank nothing and ran into them)
        float lx = x + U(42), lw = px - U(8) - lx;
        if (lw > U(20) && UiKit.Width(label, UiKit.HeavyItalic, 7.5f) <= lw) UiKit.Text(new Rect(lx, r.y, lw, r.height), label, UiKit.HeavyItalic, UiKit.Fit(label, UiKit.HeavyItalic, 11f, lw, 7.5f), allDone ? UiKit.InkSub : UiKit.Fg);
        for (int i = 0; i < Challenges.Count; i++) UiKit.Slant(new Rect(px + i * stepW, r.center.y - U(3.5f), U(10), U(7)), i < Challenges.DoneToday ? ChGreen : UiKit.PaperTrack);
        return hit;
    }
}
