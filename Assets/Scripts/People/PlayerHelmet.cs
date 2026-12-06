// PlayerHelmet.cs — which helmet the player's driver wears (Adi, Dec 6: "different helmet designs which match the teams, and
// others I can choose from, in a Helmet section of the Driver menu"). The look is a design (a mask cell in
// Resources/People2/people2_helm.png, Tools/People2/helmets.py; People2Helm.cginc paints it) in four colours:
//   Auto      (default) the helmet of the suit he wears (PlayerSuit): a championship team's helmet, or one in his own
//             livery's colours: it follows the team like the suit does
//   Classic   the original red helmet with the white band (the atlas' own design)
//   Team t    team t's helmet, whatever he drives for
//   Design n  one of the 15 patterns in three colours of his choice (shell, main, detail)
// Saved as "helmet" (-1 Auto, 0 Classic, 1..15 Design, 100 + t Team) and "helmCol" (shell + 12 main + 144 detail, swatch
// indices). The look is a cached struct, rebuilt only when the choice or the suit changes; every dress-up of his driver
// calls People.HeroHelmet(pal) -> Apply (a few palette writes, never per frame). The menu's Helmet page (MenuHelmet.cs) is
// the only writer.
using UnityEngine;

public static class PlayerHelmet
{
    const string KeyChoice = "helmet", KeyCol = "helmCol";
    public const int Auto = -1, Classic = 0, DesignFirst = 1, TeamBase = 100;

    public static readonly string[] Patterns =
    {
        "Classic", "Pinstripe", "Racing", "Split", "Swoosh", "Chevron", "Roundel", "Chequer", "Flames", "Sash", "Hoops", "Wave", "Dots", "Sunset", "Wings", "Dart",
    };
    public const int PatternCount = 15;
    // the mask cell of each team's helmet (Livery.Teams order) and of his own liveries (Livery.Player order)
    static readonly int[] TeamCell = { 4, 5, 1, 9, 2, 14, 3, 10, 11, 15, 7 };
    static readonly int[] OwnCell = { 1, 2, 4, 5, 9, 15 };

    // the colour swatches of the custom designs
    public static readonly string[] SwatchNames = { "White", "Black", "Silver", "Red", "Orange", "Yellow", "Lime", "Teal", "Blue", "Navy", "Violet", "Pink" };
    public static readonly Color[] Swatches =
    {
        new Color(0.95f, 0.95f, 0.95f), new Color(0.06f, 0.06f, 0.07f), new Color(0.62f, 0.65f, 0.68f), new Color(0.80f, 0.06f, 0.09f),
        new Color(1.00f, 0.45f, 0.04f), new Color(1.00f, 0.80f, 0.06f), new Color(0.50f, 0.82f, 0.08f), new Color(0.04f, 0.58f, 0.58f),
        new Color(0.08f, 0.35f, 0.88f), new Color(0.04f, 0.09f, 0.30f), new Color(0.40f, 0.14f, 0.66f), new Color(0.95f, 0.35f, 0.65f),
    };

    struct Look { public int cell; public Color shell, a1, a2, a3; }
    static Look look; static bool built, builtReady; static int builtChoice = int.MinValue, builtCol = -1, builtSuit = -1;
    static int choice = int.MinValue, col = -1;

    // ------------------------------------------------------------------ the choice
    public static int Choice { get { Load(); return choice; } }
    public static void SetChoice(int c) { Load(); if (c == choice) return; choice = c; PlayerPrefs.SetInt(KeyChoice, c); }
    // slot 0 = shell, 1 = main, 2 = detail
    public static int Swatch(int slot) { Load(); return slot == 0 ? col % 12 : slot == 1 ? (col / 12) % 12 : col / 144; }
    public static void SetSwatch(int slot, int i)
    {
        Load(); i = Mathf.Clamp(i, 0, Swatches.Length - 1);
        int s = Swatch(0), m = Swatch(1), d = Swatch(2);
        if (slot == 0) s = i; else if (slot == 1) m = i; else d = i;
        int n = s + 12 * m + 144 * d; if (n == col) return;
        col = n; PlayerPrefs.SetInt(KeyCol, n);
    }
    static void Load()
    {
        if (choice != int.MinValue) return;
        choice = PlayerPrefs.GetInt(KeyChoice, Auto);
        col = PlayerPrefs.GetInt(KeyCol, 1 + 12 * 3 + 144 * 0);   // black shell, red main, white detail
        if (col < 0 || col >= 12 * 12 * 12) col = 1 + 12 * 3;
    }

    // what is worn now, in words (the Helmet page's headline)
    public static string Name()
    {
        Load();
        int c = Resolve();
        if (c == Classic) return "Classic";
        if (c >= TeamBase) { int t = c - TeamBase; return t < Livery.Teams.Length ? Livery.Teams[t].name : "Team " + (t + 1); }
        return Patterns[Mathf.Clamp(c, 0, PatternCount)];
    }
    // Auto resolves to his team's helmet (TeamBase + t) or to his own livery's design (a pattern number)
    public static int Resolve()
    {
        Load();
        if (choice != Auto) return choice;
        int t = PlayerSuit.TeamIndex;
        return t >= 0 ? TeamBase + t : OwnCell[PlayerSuit.OwnIndex % OwnCell.Length];
    }

    // ------------------------------------------------------------------ the look
    static void Build()
    {
        Load();
        int c = Resolve();
        builtChoice = choice; builtCol = col; builtSuit = PlayerSuit.Version; builtReady = People.HelmReady; built = true;
        look = default;
        if (!People.HelmReady || c == Classic) return;                       // (cell 0 = the classic look)
        if (c >= TeamBase)
        {
            int t = c - TeamBase; var l = Livery.ForTeam(t, Season.TeamColour(t));
            look.cell = t < TeamCell.Length ? TeamCell[t] : 1 + (t * 7) % PatternCount;
            look.shell = l.primary; look.a1 = l.secondary; look.a2 = l.accent; look.a3 = l.secondary;
        }
        else if (choice == Auto)                                              // his own livery's design
        {
            var l = PlayerSuit.Current;
            look.cell = c; look.shell = l.primary; look.a1 = l.secondary; look.a2 = l.accent; look.a3 = l.secondary;
        }
        else
        {
            look.cell = Mathf.Clamp(c, 1, PatternCount);
            look.shell = Swatches[Swatch(0)]; look.a1 = Swatches[Swatch(1)]; look.a2 = look.a3 = Swatches[Swatch(2)];
        }
    }

    // the palette of his driver: the helmet regions (and the design's slots) for a dress-up (People.HeroHelmet)
    public static void Apply(Vector4[] pal)
    {
        Load();
        if (!built || builtChoice != choice || builtCol != col || builtSuit != PlayerSuit.Version || builtReady != People.HelmReady) Build();
        if (look.cell <= 0) People.ClassicHelmet(pal);
        else People.HelmetDesign(pal, look.cell, look.shell, look.a1, look.a2, look.a3);
    }
}
