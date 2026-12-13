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

    void DrawChallengesPage()
    {
        Challenges.Refresh();
        var f = Masthead(UiKit.NavChallenges);
        float x0 = f.x0, x1 = f.x1, W = f.w;
        float e0 = UiKit.Enter(KeyChallenges, 0, 0.05f, 0.45f);
        UiKit.PushAlpha(e0);

        // ---- the heading and the streak
        float y = f.top;
        UiKit.Kicker(new Rect(x0, y, U(200), U(14)), "Challenges", UiKit.Team, 8.6f);
        UiKit.Text(new Rect(x0, y + U(13), W * 0.5f, U(30)), "Daily and weekly", UiKit.HeavyItalic, 21f, UiKit.Fg);
        float cw = Mathf.Clamp(W * 0.28f, U(170), U(200)), ch = U(30);   // 4:3: at least room for the days and the five steps
        var chip = new Rect(x1 - cw, y + U(8), cw, ch);
        UiKit.Slant(chip, UiKit.Chip);
        float sk = UiKit.SlantW(ch), cx = chip.x + sk + U(8);
        ChIcon(new Rect(cx - U(2), chip.center.y - U(11), U(22), U(22)), IcFlame, Challenges.Streak > 0 ? new Color(0.89f, 0.55f, 0.27f) : UiKit.InkMuted);
        string ss = Challenges.StreakStr; float sw = UiKit.Width(ss, UiKit.HeavyItalic, 12.5f);
        UiKit.Text(new Rect(cx + U(24), chip.y, sw + U(4), ch), ss, UiKit.HeavyItalic, 12.5f, UiKit.Fg);
        // five steps to the full bonus: one lit per day (2 % XP each)
        float px = chip.xMax - sk - U(8) - 5f * U(11) + U(3);
        for (int i = 0; i < 5; i++) UiKit.Slant(new Rect(px + i * U(11), chip.center.y - U(3), U(8), U(6)), i < Challenges.Streak ? ChGreen : UiKit.PaperTrack);

        // ---- the two columns
        float gap = U(24), dw = Mathf.Round(W * 0.40f), ww = W - dw - gap;
        float hy = f.top + U(52), cy = hy + U(18), chH = U(48), cg = U(7);
        ChIcon(new Rect(x0, hy - U(1), U(16), U(16)), IcSun, UiKit.InkSub);
        UiKit.Kicker(new Rect(x0 + U(21), hy, dw * 0.5f, U(14)), "Daily", 8.6f);
        UiKit.Text(new Rect(x0, hy, dw, U(14)), Challenges.DailyLeft, UiKit.Medium, 8.6f, UiKit.InkSub, TextAnchor.MiddleRight);
        ChIcon(new Rect(x0 + dw + gap, hy - U(1), U(16), U(16)), IcCalendar, UiKit.InkSub);
        UiKit.Kicker(new Rect(x0 + dw + gap + U(21), hy, ww * 0.5f, U(14)), "Weekly", 8.6f);
        UiKit.Text(new Rect(x0 + dw + gap, hy, ww, U(14)), Challenges.WeeklyLeft, UiKit.Medium, 8.6f, UiKit.InkSub, TextAnchor.MiddleRight);
        // the order: a reward waiting first, then the closest to done, the claimed ones last (goal gradient: the nearest win on top)
        Order(Challenges.Daily, ordD); Order(Challenges.Weekly, ordW);
        for (int i = 0; i < Challenges.Count; i++)
        {
            float ei = UiKit.Enter(KeyChallenges, 1 + i, 0.06f, 0.4f);
            ChallengeCard(UiKit.Slide(new Rect(x0, cy + i * (chH + cg), dw, chH), ei, -10f), Challenges.Daily[ordD[i]], false, ordD[i]);
            ChallengeCard(UiKit.Slide(new Rect(x0 + dw + gap, cy + i * (chH + cg), ww, chH), ei, 12f), Challenges.Weekly[ordW[i]], true, ordW[i]);
        }
        UiKit.Text(new Rect(x0, cy + 3 * (chH + cg) + U(2), W, U(14)), "Rewards are XP. Only races against rivals count, and a clean day keeps your streak going.", UiKit.Body, 9f, UiKit.InkMuted);
        UiKit.PopAlpha();

        if (UiKit.Link(new Rect(x0, f.actY - U(22), U(96), U(44)), "‹  Back", "Home")) Back();
    }

    readonly int[] ordD = { 0, 1, 2 }, ordW = { 0, 1, 2 };
    static float OrderKey(Challenges.Item it) => it.Claimable ? -1f : it.claimed ? 2f : 1f - (it.target > 0 ? (float)it.prog / it.target : 0f);
    static void Order(Challenges.Item[] set, int[] ord)
    {
        for (int i = 0; i < ord.Length; i++) ord[i] = i;
        for (int i = 1; i < ord.Length; i++)
            for (int j = i; j > 0 && OrderKey(set[ord[j]]) < OrderKey(set[ord[j - 1]]); j--) { int t = ord[j]; ord[j] = ord[j - 1]; ord[j - 1] = t; }
    }

    // one challenge: the title and what it counts, the bar and the count, and the reward / CLAIM at the right
    void ChallengeCard(Rect r, Challenges.Item it, bool weekly, int idx)
    {
        bool done = it.Done, claimed = it.claimed;
        // states: waiting for the reward = lifted, with a green edge (the one place green draws the eye); claimed = sunk; else plain
        UiKit.Slant(r, claimed ? Color.Lerp(UiKit.Chip, UiKit.Paper, 0.35f) : it.Claimable ? Color.Lerp(UiKit.Chip, ChGreen, 0.14f) : UiKit.Chip);
        if (it.Claimable) UiKit.Rect(new Rect(r.x + UiKit.SlantW(r.height) * 0.5f - U(1), r.y + U(8), Mathf.Max(2f, Mathf.Round(U(2.5f))), r.height - U(16)), ChGreen);
        float sk = UiKit.SlantW(r.height), bw = U(78), bh = U(26), ts = r.height - U(14);
        var tile = new Rect(r.x + sk + U(8), r.y + U(7), ts, ts);   // the icon tile: the kind, green and a check once finished
        UiKit.Rect(tile, claimed ? ChGreenDim : done ? ChGreen : UiKit.Chosen, U(5));
        ChIcon(new Rect(tile.x + U(6), tile.y + U(6), ts - U(12), ts - U(12)), done ? IcCheck : it.kind, claimed ? UiKit.InkSub : UiKit.Fg);
        float tx = tile.xMax + U(10);
        float rx = r.xMax - sk - U(10) - bw, tw = rx - tx - U(10);
        // narrow (4:3 tablets): the reward drops to a small pill in the bottom-right corner, the title gets the full width
        bool narrow = tw < U(120);
        float subW = tw;
        if (narrow) { bw = U(62); bh = U(17); rx = r.xMax - sk * 0.25f - U(8) - bw; tw = r.xMax - sk - U(8) - tx; subW = rx - tx - U(6); }
        Color ink = claimed ? UiKit.InkSub : UiKit.Fg;
        UiKit.Text(new Rect(tx, r.y + U(4), tw, U(18)), it.title, UiKit.HeavyItalic, UiKit.Fit(it.title, UiKit.HeavyItalic, 12f, tw, 9f), ink);
        UiKit.Text(new Rect(tx, r.y + U(21), subW, U(13)), it.sub, UiKit.Body, UiKit.Fit(it.sub, UiKit.Body, 8.8f, subW, 7f), UiKit.InkSub);
        float mw = (narrow ? subW - U(34) : tw * 0.62f), frac = it.target > 0 ? (float)it.prog / it.target : 0f;
        UiKit.Meter(new Rect(tx, r.y + U(38.5f), mw, Mathf.Max(2f, Mathf.Round(U(4f)))), frac, done ? ChGreen : UiKit.Team);
        UiKit.Text(new Rect(tx + mw + U(8), r.y + U(33), U(60), U(14)), it.count, UiKit.Heavy, 8.8f, UiKit.InkSub);
        var br = narrow ? new Rect(rx, r.yMax - U(6) - bh, bw, bh) : new Rect(rx, r.center.y - bh * 0.5f, bw, bh);
        if (it.Claimable)
        {
            float gs = bh * 3.2f; UiKit.Rays(new Rect(br.center.x - gs * 0.5f, br.center.y - gs * 0.5f, gs, gs), ChGreen, 0.5f, true);   // a soft glow round the reward
            if (UiKit.SlantButton(br, "Claim", ChGreen, false, narrow ? 8.4f : 10f)) Challenges.Claim(weekly, idx);
        }
        else if (claimed) { UiKit.Slant(br, ChGreenDim); UiKit.Text(br, "CLAIMED", UiKit.Heavy, 8.2f, UiKit.InkSub, TextAnchor.MiddleCenter); }
        else
        {
            UiKit.Slant(br, UiKit.Chosen);
            ChIcon(new Rect(br.x + UiKit.SlantW(bh) + U(2), br.center.y - U(6), U(12), U(12)), IcBolt, new Color(0.95f, 0.80f, 0.35f));
            UiKit.Text(new Rect(br.x + U(14), br.y, br.width - U(14), br.height), it.reward, UiKit.HeavyItalic, narrow ? 8.4f : weekly ? 10.5f : 9.5f, UiKit.Fg, TextAnchor.MiddleCenter);
        }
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
