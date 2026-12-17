// MpRank.cs — the ranked season's state as the menus read it (Home's Ranked card, MenuHome.cs / MenuRanked.cs). The Multiplayer
// lane owns this file: it fills the fields when the hub loads and after a ranked race (nothing is computed or allocated on
// read; Version goes up on each change so a reader rebuilds its strings only then). This first version is the seam only: no
// season, so Available is false and the Home card shows "Sign in to play Ranked" until the ranked build replaces the body.
public static class MpRank
{
    public static bool Available;         // signed in and the season is live
    public static bool Placed;            // the placement races are done
    public static int PlacementLeft = 5;  // 0..5
    public static int Tier;               // 0..5: Bronze Silver Gold Platinum Diamond Champion
    public static int Division;           // 0..2: III II I (ignored for Champion)
    public static int Points, NextPoints; // NextPoints 0 at the top
    public static float Progress01;       // progress to the next division
    public static string TierName = "UNRANKED", SeasonName = "SEASON 1", DaysLeftText = "";
    public static int DaysLeft;
    public static int Version;            // +1 on each change
}
