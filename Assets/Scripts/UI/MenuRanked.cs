// MenuRanked.cs — the ranked tiers' words for the menu's pages: the Badges page and the driver card (MenuBadges.cs,
// MenuCard.cs) and the Multiplayer page (Online/UI/MpUiHub.cs), which shows the rank itself: its badge, the points and
// the bar to the next division. The data is MpRank (the Multiplayer lane); strings are rebuilt when its Version moves.
// (Home's Ranked card and the track line above RACE lived here until the Earth home, Dec 25: nothing called them.)
using UnityEngine;

// the ranked tiers' words and the level Ranked opens at: one home for the menu's pages and the Multiplayer page
// (Online/UI/MpUiHub.cs), which is not a part of MenuUI
public static class RankText
{
    public static readonly string[] Names = { "Bronze", "Silver", "Gold", "Platinum", "Diamond", "Champion" }, Div = { "III", "II", "I" };
    public const int Level = 7;                      // Ranked opens at driver level 7 (Adi, Dec 14)
    public const string LockedSub = "Unlocks at level 7";
    public static bool Locked { get { MenuProfile.Load(); return MenuProfile.Level < Level; } }
}

public sealed partial class MenuUI
{
    static readonly string[] RankNames = RankText.Names;
    int rankInfoKey = int.MinValue; string rankTitle = "", rankPts = "", rankSub = "";

    void RankStrings()
    {
        int k = MpRank.Version * 64 + (MpRank.Available ? 1 : 0) + (MpRank.Placed ? 2 : 0) + MpRank.PlacementLeft * 4;
        if (k == rankInfoKey) return;
        rankInfoKey = k;
        if (!MpRank.Available) { rankTitle = "RANKED"; rankSub = "Sign in to play"; rankPts = ""; return; }
        if (!MpRank.Placed)
        {
            rankTitle = "UNRANKED"; rankSub = MpRank.PlacementLeft == 1 ? "1 placement race left" : MpRank.PlacementLeft + " placement races left";
            rankPts = ""; return;
        }
        rankTitle = string.IsNullOrEmpty(MpRank.TierName) ? RankNames[Mathf.Clamp(MpRank.Tier, 0, 5)].ToUpperInvariant() : MpRank.TierName;
        rankPts = MpRank.Points.ToString("N0") + " RP"; rankSub = "";
    }

    // Ranked opens at driver level 7 (Adi, Dec 14): below it the pages show it locked
    const string RankedLockedSub = RankText.LockedSub;
    public static bool RankedLocked => RankText.Locked;
}
