// PlayerSuit.cs — which team's colours the player's race suit is in: ONE place decides, every screen asks it (Adi, Dec 6:
// "when I start a championship I should be wearing my team dress ... inside the car the same, not redone ... after leaving
// the championship the same in the home screen ... quick race, practice: the correct order"). No cost per frame: the livery
// is a cached struct, changed only by the events below.
//   * joining a championship team (Season.New) and starting a championship session / opening the career hub: the team's
//   * picking a livery for quick race / practice (Livery.PlayerIndex, the Settings choice): his own livery, and a quick
//     race / practice session starts in the livery the car wears (ForSession), so car and driver always match
//   * it is saved ("suit") and never reset by itself: after a race, or after leaving the championship, the home screen,
//     the menus and the next walk-to-car keep that suit until he joins a team or picks another livery
// Readers: MenuUI (home studio), PreRace (walk-to-car, pit crew), StoryFilm, PostRace (podium), the in-car driver
// (CarModel.SetLivery -> DriverModel.SetColours gets the car's livery, which ForSession has just set).
using UnityEngine;

public static class PlayerSuit
{
    const string Key = "suit";          // saved: -1 / unset = his own livery (Livery.PlayerIndex); 0..6 = Livery.Player[i]; 100 + t = championship team t
    const int TeamBase = 100;
    static int code = int.MinValue; static Livery cur;

    public static Livery Current { get { if (code == int.MinValue) Load(); return cur; } }
    // counts every change of the suit (PlayerHelmet.cs rebuilds its look when it moves); TeamIndex: the championship team he drives
    // for (-1 = his own livery)
    public static int Version { get; private set; }
    public static int TeamIndex { get { if (code == int.MinValue) Load(); return code >= TeamBase ? code - TeamBase : -1; } }
    public static int OwnIndex { get { if (code == int.MinValue) Load(); return Mathf.Clamp(code < 0 ? Livery.PlayerIndex : code, 0, Livery.Player.Length - 1); } }

    static void Load() { code = PlayerPrefs.GetInt(Key, -1); Apply(); }
    static void Apply()
    {
        if (code >= TeamBase) { int t = code - TeamBase; cur = Livery.ForTeam(t, Season.TeamColour(t)); }
        else cur = Livery.Player[Mathf.Clamp(code < 0 ? Livery.PlayerIndex : code, 0, Livery.Player.Length - 1)];
    }
    static void Set(int c) { if (code == int.MinValue) Load(); if (c == code) return; code = c; PlayerPrefs.SetInt(Key, c); Apply(); Version++; }

    // he joined (or plays for) championship team t / picked his own livery i
    public static void SetTeam(int t) => Set(TeamBase + Mathf.Max(0, t));
    public static void SetOwn(int i) => Set(Mathf.Clamp(i, 0, Livery.Player.Length - 1));

    // the colours of his own design changed (PlayerTeam.SetLook)
    public static void OwnChanged() { if (code == int.MinValue) Load(); if (code >= TeamBase) return; Apply(); Version++; }

    // a session starts: the livery the player's car wears now (a championship round: the team's, else his own pick)
    public static Livery ForSession(bool season, int team, int own)
    {
        if (season) SetTeam(team); else SetOwn(own);
        return Current;
    }
}
