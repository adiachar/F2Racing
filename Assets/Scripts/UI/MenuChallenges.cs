// MenuChallenges.cs — the CHALLENGES page (Adi, Dec 13): three daily and three weekly challenges with their progress and a
// CLAIM button (XP), the streak at the top right. The logic and the save keys are in Career/Challenges.cs. The Home chip
// ("Today 1 / 3") is drawn by MenuHome (ChallengeChip). Nothing is built per frame: the strings live in the Items.
using UnityEngine;

public sealed partial class MenuUI
{
    const string KeyChallenges = "challenges";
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
        float cw = Mathf.Min(U(230), W * 0.3f), ch = U(30);
        var chip = new Rect(x1 - cw, y + U(8), cw, ch);
        UiKit.Slant(chip, UiKit.Chip);
        float sk = UiKit.SlantW(ch), cx = chip.x + sk + U(8);
        UiKit.Kicker(new Rect(cx, chip.y, U(50), ch), "Streak", 8.2f);
        string ss = Challenges.StreakStr; float sw = UiKit.Width(ss, UiKit.HeavyItalic, 12.5f);
        UiKit.Text(new Rect(cx + U(52), chip.y, sw + U(4), ch), ss, UiKit.HeavyItalic, 12.5f, UiKit.Fg);
        if (Challenges.StreakBonusStr.Length > 0) UiKit.Text(new Rect(chip.xMax - sk - U(8) - U(70), chip.y, U(70), ch), Challenges.StreakBonusStr, UiKit.Heavy, 9f, UiKit.InkSub, TextAnchor.MiddleRight);

        // ---- the two columns
        float gap = U(24), dw = Mathf.Round(W * 0.40f), ww = W - dw - gap;
        float hy = f.top + U(52), cy = hy + U(18), chH = U(48), cg = U(7);
        UiKit.Kicker(new Rect(x0, hy, dw * 0.5f, U(14)), "Daily", 8.6f);
        UiKit.Text(new Rect(x0, hy, dw, U(14)), Challenges.DailyLeft, UiKit.Medium, 8.6f, UiKit.InkSub, TextAnchor.MiddleRight);
        UiKit.Kicker(new Rect(x0 + dw + gap, hy, ww * 0.5f, U(14)), "Weekly", 8.6f);
        UiKit.Text(new Rect(x0 + dw + gap, hy, ww, U(14)), Challenges.WeeklyLeft, UiKit.Medium, 8.6f, UiKit.InkSub, TextAnchor.MiddleRight);
        for (int i = 0; i < Challenges.Count; i++)
        {
            float ei = UiKit.Enter(KeyChallenges, 1 + i, 0.06f, 0.4f);
            ChallengeCard(UiKit.Slide(new Rect(x0, cy + i * (chH + cg), dw, chH), ei, -10f), Challenges.Daily[i], false, i);
            ChallengeCard(UiKit.Slide(new Rect(x0 + dw + gap, cy + i * (chH + cg), ww, chH), ei, 12f), Challenges.Weekly[i], true, i);
        }
        UiKit.Text(new Rect(x0, cy + 3 * (chH + cg) + U(2), W, U(14)), "Rewards are XP. Only races against rivals count, and a clean day keeps your streak going.", UiKit.Body, 9f, UiKit.InkMuted);
        UiKit.PopAlpha();

        if (UiKit.Link(new Rect(x0, f.actY - U(22), U(96), U(44)), "‹  Back", "Home")) Back();
    }

    // one challenge: the title and what it counts, the bar and the count, and the reward / CLAIM at the right
    void ChallengeCard(Rect r, Challenges.Item it, bool weekly, int idx)
    {
        bool done = it.Done, claimed = it.claimed;
        UiKit.Slant(r, claimed ? Color.Lerp(UiKit.Chip, UiKit.Paper, 0.35f) : UiKit.Chip);
        float sk = UiKit.SlantW(r.height), tx = r.x + sk + U(12), bw = U(78), bh = U(26);
        float rx = r.xMax - sk - U(10) - bw, tw = rx - tx - U(10);
        Color ink = claimed ? UiKit.InkSub : UiKit.Fg;
        UiKit.Text(new Rect(tx, r.y + U(4), tw, U(18)), it.title, UiKit.HeavyItalic, UiKit.Fit(it.title, UiKit.HeavyItalic, 12f, tw, 9f), ink);
        UiKit.Text(new Rect(tx, r.y + U(21), tw, U(13)), it.sub, UiKit.Body, 8.8f, UiKit.InkSub);
        float mw = tw * 0.62f, frac = it.target > 0 ? (float)it.prog / it.target : 0f;
        UiKit.Meter(new Rect(tx, r.y + U(39), mw, Mathf.Max(2f, Mathf.Round(U(3f)))), frac, done ? ChGreen : UiKit.Team);
        UiKit.Text(new Rect(tx + mw + U(8), r.y + U(33), U(60), U(14)), it.count, UiKit.Heavy, 8.8f, UiKit.InkSub);
        var br = new Rect(rx, r.center.y - bh * 0.5f, bw, bh);
        if (it.Claimable) { if (UiKit.SlantButton(br, "Claim", ChGreen, false, 10f)) Challenges.Claim(weekly, idx); }
        else if (claimed) { UiKit.Slant(br, ChGreenDim); UiKit.Text(br, "CLAIMED", UiKit.Heavy, 8.2f, UiKit.InkSub, TextAnchor.MiddleCenter); }
        else { UiKit.Slant(br, UiKit.Chosen); UiKit.Text(br, it.reward, UiKit.Heavy, 9f, UiKit.Fg, TextAnchor.MiddleCenter); }
    }

    // Home: a small chip under the next-race card, "TODAY  Daily challenges  1 / 3" (tap: the Challenges page)
    bool ChallengeChip(Rect r)
    {
        bool hit = UiKit.Press(r, true, out float pd);
        Challenges.Refresh();
        UiKit.Slant(r, Color.Lerp(UiKit.Chip, UiKit.ChipHi, pd));
        float sk = UiKit.SlantW(r.height), x = r.x + sk + U(12);
        UiKit.Rect(new Rect(x - U(2), r.y + U(9), Mathf.Max(2f, Mathf.Round(U(2.5f))), r.height - U(18)), Challenges.HasReward ? UiKit.Team : UiKit.PaperTrack);
        UiKit.Kicker(new Rect(x + U(8), r.y, U(40), r.height), "Today", 8.2f);
        UiKit.Text(new Rect(x + U(48), r.y, r.width * 0.5f, r.height), "Daily challenges", UiKit.HeavyItalic, 11f, UiKit.Fg);
        UiKit.Text(new Rect(r.xMax - sk - U(30) - U(70), r.y, U(70), r.height), Challenges.TodayStr, UiKit.HeavyItalic, 11.5f, UiKit.Fg, TextAnchor.MiddleRight);
        UiKit.Icon(new Rect(r.xMax - sk - U(22), r.center.y - U(5), U(10), U(10)), UiKit.IconNext, UiKit.InkSub);
        return hit;
    }
}
