// PlayerHelmet.cs — which helmet the player's driver wears (Adi, Dec 6: "different helmet designs which match the teams, and
// others I can choose from, in a Helmet section of the Driver menu"; then: "this is how Formula One helmets look: brand,
// stickers... a professional game"). The look is a design (a cell of Resources/People2/people2_helm.png, drawn by
// Tools/People2/helm_designs.py: layered livery, the team's badge and name, the cars' invented sponsors, a name strip over the
// visor; People2Helm.cginc paints it) in four colours, under a mirror visor (two tints):
//   Auto      (default) the helmet of the suit he wears (PlayerSuit): a championship team's helmet, or a design in his own
//             livery's colours: it follows the team like the suit does
//   Classic   the original red helmet with the white band (the atlas' own design)
//   Team t    team t's helmet (cell t + 1), whatever he drives for
//   Design n  one of the 4 free designs (cells 12..15) in three colours of his choice (shell, main, detail)
// and a Visor choice on top of any of them (-1 = the helmet's own visor, else one of the Visors presets).
// Saved as "helmet" (-1 Auto, 0 Classic, 1..4 Design, 100 + t Team), "helmCol" (shell + 12 main + 144 detail, swatch indices)
// and "helmVisor" (-1 or a preset). The look is a cached struct, rebuilt only when the choice or the suit changes; every
// dress-up of his driver calls People.HeroHelmet(pal) -> Apply (a few palette writes, never per frame). The menu's Helmet page
// (MenuHelmet.cs) is the only writer.
using UnityEngine;

public static class PlayerHelmet
{
    const string KeyChoice = "helmet", KeyCol = "helmCol", KeyVisor = "helmVisor";
    public const int Auto = -1, Classic = 0, DesignFirst = 1, TeamBase = 100;

    public static readonly string[] Patterns = { "Classic", "Apex", "Topo", "Slipstream", "Stealth" };
    public const int PatternCount = 4;
    const int FreeCellBase = 11;                              // free design n (1..4) is cell 11 + n; team t is cell t + 1
    // the free design each of his own liveries (Livery.Player order) wears under Auto
    static readonly int[] OwnDesign = { 1, 3, 4, 1, 3, 4 };

    // the colour swatches of the free designs
    public static readonly string[] SwatchNames = { "White", "Black", "Silver", "Red", "Orange", "Yellow", "Lime", "Teal", "Blue", "Navy", "Violet", "Pink" };
    public static readonly Color[] Swatches =
    {
        new Color(0.95f, 0.95f, 0.95f), new Color(0.06f, 0.06f, 0.07f), new Color(0.62f, 0.65f, 0.68f), new Color(0.80f, 0.06f, 0.09f),
        new Color(1.00f, 0.45f, 0.04f), new Color(1.00f, 0.80f, 0.06f), new Color(0.50f, 0.82f, 0.08f), new Color(0.04f, 0.58f, 0.58f),
        new Color(0.08f, 0.35f, 0.88f), new Color(0.04f, 0.09f, 0.30f), new Color(0.40f, 0.14f, 0.66f), new Color(0.95f, 0.35f, 0.65f),
    };

    // the mirror visors: the upper tint (and what the sun strip sits on), the lower tint
    public static readonly string[] VisorNames = { "Smoke", "Chrome", "Gold", "Ice", "Pink", "Red", "Lime", "Blue", "Violet" };
    public const int VisorCount = 9;
    static readonly Color[] VisorTop = { H(0x5a6070), H(0xf2f4f8), H(0xffb347), H(0xa8dcff), H(0xff4fb0), H(0xff3f5e), H(0xd4ff3a), H(0x58b6ff), H(0xff6ac8) };
    static readonly Color[] VisorBot = { H(0x08090c), H(0x3a3f4a), H(0x7a1030), H(0x14243a), H(0xff8a1a), H(0x2c0a34), H(0x0c3a22), H(0x0b1e5c), H(0x3a2cff) };

    // the 11 team helmets (Livery.Teams order; the same colours the art was drawn in: shell, accents 1..3, visor upper / lower)
    struct TeamLook { public Color shell, a1, a2, a3, vTop, vBot; }
    static readonly TeamLook[] Teams =
    {
        T(0x0b0d12, 0xa9b1b9, 0x00b8a3, 0xf0f2f4, 0xa8dcff, 0x14243a),   // Mercator
        T(0x0a1236, 0xd0101e, 0xffc20d, 0xf0f0f4, 0xff3f5e, 0x2c0a34),   // Red Bison
        T(0xc20a14, 0xf2f2f4, 0xf2f2f4, 0x101012, 0xff5a7a, 0x2a0a10),   // Ferrara
        T(0xff6a00, 0x101012, 0xf2f2f4, 0xffcc00, 0xff4fb0, 0xff8a1a),   // McLaurel
        T(0x0a2a9e, 0xf2f2f4, 0x35a4ff, 0x061a66, 0x58b6ff, 0x0b1e5c),   // Willard
        T(0x00462b, 0xb8f20e, 0x0b0c0e, 0xf0f0f2, 0xd4ff3a, 0x0c3a22),   // Ashton Marlin
        T(0x0b52ec, 0xff52a6, 0xf4f4f6, 0x07268a, 0xff6ac8, 0x3a2cff),   // Alpinist
        T(0x969ba3, 0x0c0c0f, 0xe8142a, 0xf0f0f2, 0xeef0f4, 0x3c414c),   // Audax
        T(0xeeeef1, 0x09090b, 0xe00a17, 0x9aa0a8, 0xffb347, 0x7a1030),   // Haze
        T(0xf0f0f4, 0x1737c8, 0xe0101c, 0x0a1a66, 0x5b8bff, 0x101a5c),   // Racing Bisons
        T(0x0b0b0d, 0xf1f1f3, 0xaeb3bb, 0xffd400, 0xd0d4dc, 0x14161c),   // Cadence
    };
    // the free designs' own visors (Apex, Topo, Slipstream, Stealth)
    static readonly Color[] FreeVisorTop = { H(0xff7ad0), H(0xff4fb0), H(0xff9a3a), H(0x9ad8ff) };
    static readonly Color[] FreeVisorBot = { H(0xff8a1a), H(0x2a1a6a), H(0x3a0f20), H(0x202433) };

    static Color H(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);
    static TeamLook T(int s, int a1, int a2, int a3, int vt, int vb) => new TeamLook { shell = H(s), a1 = H(a1), a2 = H(a2), a3 = H(a3), vTop = H(vt), vBot = H(vb) };

    struct Look { public int cell; public Color shell, a1, a2, a3, vTop, vBot; }
    static Look look; static bool built, builtReady; static int builtChoice = int.MinValue, builtCol = -1, builtSuit = -1, builtVisor = -2;
    static int choice = int.MinValue, col = -1, visor = -2;

    // ------------------------------------------------------------------ the choice
    public static int Choice { get { Load(); return choice; } }
    public static void SetChoice(int c) { Load(); if (c == choice) return; choice = c; PlayerPrefs.SetInt(KeyChoice, c); }
    // -1 = the helmet's own visor, else a VisorNames index
    public static int Visor { get { Load(); return visor; } }
    public static void SetVisor(int v) { Load(); v = Mathf.Clamp(v, -1, VisorCount - 1); if (v == visor) return; visor = v; PlayerPrefs.SetInt(KeyVisor, v); }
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
        if (choice > PatternCount && choice < TeamBase) choice = 1 + (choice - 1) % PatternCount;   // (a pick of an earlier design set)
        col = PlayerPrefs.GetInt(KeyCol, 1 + 12 * 3 + 144 * 0);   // black shell, red main, white detail
        if (col < 0 || col >= 12 * 12 * 12) col = 1 + 12 * 3;
        visor = Mathf.Clamp(PlayerPrefs.GetInt(KeyVisor, -1), -1, VisorCount - 1);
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
    // Auto resolves to his team's helmet (TeamBase + t) or to his own livery's design (a design number 1..4)
    public static int Resolve()
    {
        Load();
        if (choice != Auto) return choice;
        int t = PlayerSuit.TeamIndex;
        return t >= 0 ? TeamBase + t : OwnDesign[PlayerSuit.OwnIndex % OwnDesign.Length];
    }

    // ------------------------------------------------------------------ the look
    static void Build()
    {
        Load();
        int c = Resolve();
        builtChoice = choice; builtCol = col; builtSuit = PlayerSuit.Version; builtVisor = visor; builtReady = People.HelmReady; built = true;
        look = default;
        if (!People.HelmReady || c == Classic) return;                       // (cell 0 = the classic look)
        if (c >= TeamBase)
        {
            int t = Mathf.Clamp(c - TeamBase, 0, Teams.Length - 1); var k = Teams[t];
            look.cell = t + 1; look.shell = k.shell; look.a1 = k.a1; look.a2 = k.a2; look.a3 = k.a3; look.vTop = k.vTop; look.vBot = k.vBot;
        }
        else if (choice == Auto)                                              // his own livery's design
        {
            var l = PlayerSuit.Current; int d = Mathf.Clamp(c, 1, PatternCount);
            look.cell = FreeCellBase + d; look.shell = l.primary; look.a1 = l.secondary; look.a2 = l.accent; look.a3 = Color.Lerp(l.primary, Color.black, 0.6f);
            look.vTop = FreeVisorTop[d - 1]; look.vBot = FreeVisorBot[d - 1];
        }
        else
        {
            int d = Mathf.Clamp(c, 1, PatternCount);
            look.cell = FreeCellBase + d;
            look.shell = Swatches[Swatch(0)]; look.a1 = Swatches[Swatch(1)]; look.a2 = look.a3 = Swatches[Swatch(2)];
            look.vTop = FreeVisorTop[d - 1]; look.vBot = FreeVisorBot[d - 1];
        }
        if (visor >= 0) { look.vTop = VisorTop[visor]; look.vBot = VisorBot[visor]; }
    }

    // the palette of his driver: the helmet regions (and the design's slots) for a dress-up (People.HeroHelmet)
    public static void Apply(Vector4[] pal)
    {
        Load();
        if (!built || builtChoice != choice || builtCol != col || builtSuit != PlayerSuit.Version || builtVisor != visor || builtReady != People.HelmReady) Build();
        if (look.cell <= 0) People.ClassicHelmet(pal);
        else People.HelmetDesign(pal, look.cell, look.shell, look.a1, look.a2, look.a3, look.vTop, look.vBot);
    }
}
