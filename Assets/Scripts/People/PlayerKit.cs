// PlayerKit.cs — the colour of the player's race gloves and boots (Adi, Dec 9: on first launch, after the driver ID and
// before the home page, a page to dress the driver: "adding costumes and helmet"). -1 = match the suit (the default: the
// suit's colour, as every driver on the grid wears), else one of PlayerHelmet.Swatches, worn as cloth (People.Cloth).
// Saved as "kitGlove" and "kitBoot". No cost per frame: two palette writes in each dress-up of his driver, which all go
// through People.HeroHelmet (menu studio, walk to car, podium, story film) or DriverModel.SetColours (the in-car arms).
// The first-launch Customize page and the Driver menu are its only writers.
using UnityEngine;

public static class PlayerKit
{
    const string KeyGlove = "kitGlove", KeyBoot = "kitBoot";
    public const int MatchSuit = -1;
    static int glove = int.MinValue, boot = MatchSuit;

    // counts every change (a page redraws its 3D driver when it moves)
    public static int Version { get; private set; }
    public static int Gloves { get { Load(); return glove; } }
    public static int Boots { get { Load(); return boot; } }
    public static void SetGloves(int i) { Load(); i = Clamp(i); if (i == glove) return; glove = i; PlayerPrefs.SetInt(KeyGlove, i); Version++; }
    public static void SetBoots(int i) { Load(); i = Clamp(i); if (i == boot) return; boot = i; PlayerPrefs.SetInt(KeyBoot, i); Version++; }
    // a choice in words, for a row: "Match suit" or the swatch's name
    public static string Name(int i) => i < 0 ? "Match suit" : PlayerHelmet.SwatchNames[Clamp(i)];
    public static int Count => PlayerHelmet.Swatches.Length;

    static int Clamp(int i) => Mathf.Clamp(i, MatchSuit, PlayerHelmet.Swatches.Length - 1);
    static void Load()
    {
        if (glove != int.MinValue) return;
        glove = Clamp(PlayerPrefs.GetInt(KeyGlove, MatchSuit));
        boot = Clamp(PlayerPrefs.GetInt(KeyBoot, MatchSuit));
    }

    // over a People.DriverPalette: his gloves (region RGlove) and boots (RBoot) in the colours he picked; "match suit"
    // keeps what DriverPalette gave them (the palm and sole details stay as the atlas paints them)
    public static void Apply(Vector4[] pal)
    {
        Load();
        if (glove >= 0) Put(pal, People.RGlove, PlayerHelmet.Swatches[glove], 0.2f);
        if (boot >= 0) Put(pal, People.RBoot, PlayerHelmet.Swatches[boot], 0.3f);
    }
    static void Put(Vector4[] pal, int r, Color c, float gloss) { var lc = People.Cloth(c).linear; pal[r] = new Vector4(lc.r, lc.g, lc.b, gloss); }
}
