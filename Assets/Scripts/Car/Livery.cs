// Livery.cs — F1-style liveries: a deep primary body colour, a secondary colour on large areas (engine cover, sidepods,
// nose cone or a centre stripe, chosen by `style`), a thin accent line along their edge, and the wings in the secondary.
// CarModel.SetLivery puts one on a car; the split itself is done in CarPaint.shader from the car's own shape (no
// textures). Colours are sRGB, deliberately deep and saturated (mid-tones wash out under the sun, the sky reflection
// of the clear coat and the grade's tone curve), and black / carbon is used as a real colour. All liveries and team
// names here are invented.
using UnityEngine;

public struct Livery
{
    public string name; public Color primary, secondary, accent; public int style; // style 0..3: which areas the secondary takes (CarPaint LiverySplit)
    public Livery(string name, Color primary, Color secondary, Color accent, int style = 0) { this.name = name; this.primary = primary; this.secondary = secondary; this.accent = accent; this.style = style; }

    static Color C(float r, float g, float b) => new Color(r, g, b);

    // the player's choice (Settings > Livery, saved as "livery"); 0 is the car's original red and white
    public static readonly Livery[] Player =
    {
        new Livery("Scarlet Dart",  C(0.62f, 0.02f, 0.14f), C(0.97f, 0.94f, 0.88f), C(0.02f, 0.05f, 0.25f), 2), // (Dec 2026: crimson, cream pods, navy line: no real red team wears that)
        new Livery("Teal Comet",    C(0.00f, 0.42f, 0.46f), C(0.03f, 0.04f, 0.05f), C(1.00f, 0.42f, 0.04f), 1),
        new Livery("Midnight Gold", C(0.025f, 0.025f, 0.03f), C(0.82f, 0.58f, 0.10f), C(0.95f, 0.95f, 0.95f), 3),
        new Livery("Glacier",       C(0.04f, 0.50f, 0.95f), C(0.72f, 0.64f, 0.97f), C(0.02f, 0.06f, 0.30f), 2), // (Dec 2026: lavender pods, not white: no real blue-and-white team)
        new Livery("Volt",          C(0.36f, 0.75f, 0.02f), C(0.20f, 0.06f, 0.45f), C(0.95f, 0.95f, 0.95f), 1), // (Dec 2026: violet cover and nose, not black: no real lime-and-black team)
        new Livery("Dusk Violet",   C(0.24f, 0.05f, 0.45f), C(1.00f, 0.45f, 0.05f), C(0.03f, 0.03f, 0.04f), 2),
        new Livery(CustomName,      C(0.03f, 0.12f, 0.42f), C(0.93f, 0.93f, 0.91f), C(1.00f, 0.42f, 0.04f), 1), // his own design (PlayerTeam.cs fills it in)
    };
    public const int Custom = 6;                    // Player's last entry: the design made on the My Team page
    public const string CustomName = "My design";
    public static int PlayerIndex { get => Mathf.Clamp(PlayerPrefs.GetInt("livery", 0), 0, Player.Length - 1); set { PlayerPrefs.SetInt("livery", value); PlayerSuit.SetOwn(value); } }

    // rival teams, in the order the teams first appear in the grid (AiDriver.DriverProfile.Grid, Season.Teams). Dec 2026 (Play
    // Store safety, Adi): the first set copied real teams in name and colour; these are invented names (no pun on a real team,
    // driver, brand or place) and colour mixes no real team wears: violet / gold, canary / charcoal, teal / sand, wine / pearl,
    // magenta / graphite, cyan / black, copper / black, jade / white, white / graphite, indigo / amber, black / mint. Logos:
    // Tools/Logos/gen.py. Tavrin (the seven-time champion's team, the story's nemesis) is first, Kovari its closest rival.
    public static readonly Livery[] Teams =
    {
        new Livery("Tavrin",   C(0.22f, 0.05f, 0.48f),  C(0.88f, 0.64f, 0.08f),  C(0.96f, 0.96f, 0.97f), 1), // violet, gold nose and cover, white line
        new Livery("Kovari",   C(0.98f, 0.80f, 0.02f),  C(0.06f, 0.06f, 0.07f),  C(0.00f, 0.74f, 0.92f), 2), // canary yellow, charcoal pods, cyan line
        new Livery("Ostrel",   C(0.00f, 0.38f, 0.42f),  C(0.90f, 0.82f, 0.62f),  C(1.00f, 0.36f, 0.26f), 0), // deep teal, sand cover and pods, coral line
        new Livery("Brevane",  C(0.36f, 0.02f, 0.12f),  C(0.88f, 0.86f, 0.90f),  C(0.88f, 0.64f, 0.08f), 2), // wine, pearl pods, gold line
        new Livery("Maldris",  C(0.78f, 0.02f, 0.44f),  C(0.07f, 0.07f, 0.09f),  C(0.96f, 0.96f, 0.97f), 3), // magenta, graphite centre stripe, white edges
        new Livery("Ixion",    C(0.00f, 0.62f, 0.86f),  C(0.03f, 0.03f, 0.04f),  C(1.00f, 0.50f, 0.00f), 1), // cyan, black cover and nose, orange line
        new Livery("Lorken",   C(0.55f, 0.25f, 0.07f),  C(0.04f, 0.04f, 0.05f),  C(0.95f, 0.88f, 0.72f), 0), // copper, black cover and pods, cream line
        new Livery("Eskar",    C(0.00f, 0.48f, 0.36f),  C(0.95f, 0.95f, 0.96f),  C(0.98f, 0.85f, 0.05f), 3), // jade, white centre stripe, yellow edges
        new Livery("Sandrel",  C(0.93f, 0.93f, 0.95f),  C(0.10f, 0.11f, 0.13f),  C(0.62f, 0.90f, 0.05f), 0), // white, graphite cover and pods, lime line
        new Livery("Verrick",  C(0.16f, 0.14f, 0.70f),  C(1.00f, 0.62f, 0.05f),  C(0.96f, 0.96f, 0.97f), 1), // indigo, amber cover and nose, white line
        new Livery("Auriel",   C(0.03f, 0.03f, 0.04f),  C(0.42f, 0.95f, 0.72f),  C(0.96f, 0.96f, 0.97f), 3), // black, mint centre stripe, white edges
    };
    // the team's colour in the UI (mini-map, standings, the timing tower), as TV graphics show the real teams
    static readonly Color[] TeamUi =
    {
        C(0.52f, 0.28f, 0.90f), C(0.92f, 0.68f, 0.00f), C(0.00f, 0.62f, 0.62f), C(0.62f, 0.10f, 0.28f), C(0.88f, 0.10f, 0.55f),
        C(0.00f, 0.66f, 0.92f), C(0.72f, 0.40f, 0.16f), C(0.05f, 0.60f, 0.46f), C(0.56f, 0.57f, 0.59f), C(0.30f, 0.28f, 0.88f),
        C(0.16f, 0.17f, 0.19f), // (no white: the menu pages are white)
    };

    public static Color TeamColour(int teamIndex) => TeamUi[Mathf.Clamp(teamIndex, 0, TeamUi.Length - 1)];

    // livery for a rival: teamIndex = position of the team in the grid's list of teams. `primary` (the grid's team colour)
    // is only used for a team beyond the table: a deepened, more saturated version of it with a black secondary.
    public static Livery ForTeam(int teamIndex, Color primary)
    {
        if (teamIndex >= 0 && teamIndex < Teams.Length) return Teams[teamIndex];
        Color.RGBToHSV(primary, out float h, out float sat, out float v);
        var deep = Color.HSVToRGB(h, Mathf.Max(sat, 0.85f), Mathf.Min(v, 0.7f));
        return new Livery("Team " + (teamIndex + 1), deep, C(0.04f, 0.04f, 0.05f), C(0.94f, 0.94f, 0.95f), teamIndex & 3);
    }
}
