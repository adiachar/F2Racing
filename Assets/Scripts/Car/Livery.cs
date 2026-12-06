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
        new Livery("Scarlet Dart",  C(0.70f, 0.02f, 0.04f), C(0.94f, 0.94f, 0.95f), C(0.03f, 0.03f, 0.04f), 0),
        new Livery("Teal Comet",    C(0.00f, 0.42f, 0.46f), C(0.03f, 0.04f, 0.05f), C(1.00f, 0.42f, 0.04f), 1),
        new Livery("Midnight Gold", C(0.025f, 0.025f, 0.03f), C(0.82f, 0.58f, 0.10f), C(0.95f, 0.95f, 0.95f), 3),
        new Livery("Glacier",       C(0.04f, 0.45f, 0.95f), C(0.97f, 0.97f, 0.98f), C(0.02f, 0.06f, 0.30f), 2),
        new Livery("Volt",          C(0.36f, 0.75f, 0.02f), C(0.03f, 0.03f, 0.04f), C(0.95f, 0.95f, 0.95f), 1),
        new Livery("Dusk Violet",   C(0.24f, 0.05f, 0.45f), C(1.00f, 0.45f, 0.05f), C(0.03f, 0.03f, 0.04f), 2),
    };
    public static int PlayerIndex { get => Mathf.Clamp(PlayerPrefs.GetInt("livery", 0), 0, Player.Length - 1); set { PlayerPrefs.SetInt("livery", value); PlayerSuit.SetOwn(value); } }

    // rival teams, in the order the teams first appear in the grid (AiDriver.DriverProfile.Grid, Season.Teams). Adi: names
    // "like F1 but slightly different but understandable" and the colours of the real 2026 teams (invented names, no
    // logos; the hint in brackets): Mercator (silver arrows), Red Bison (bull), Ferrara (Maranello), McLaurel, Willard,
    // Ashton Marlin, Alpinist, Audax (four rings), Haze, Racing Bisons (the junior team), Cadence (the new US team)
    public static readonly Livery[] Teams =
    {
        new Livery("Mercator",       C(0.035f, 0.04f, 0.05f), C(0.66f, 0.69f, 0.72f), C(0.00f, 0.72f, 0.64f), 1), // black, silver nose and cover, teal line
        new Livery("Red Bison",      C(0.03f, 0.05f, 0.20f),  C(0.82f, 0.05f, 0.11f), C(1.00f, 0.80f, 0.05f), 1), // matte navy, red cover and nose, yellow line
        new Livery("Ferrara",        C(0.72f, 0.02f, 0.03f),  C(0.95f, 0.95f, 0.96f), C(0.03f, 0.03f, 0.04f), 0), // racing red, white cover and pods, black line
        new Livery("McLaurel",       C(1.00f, 0.42f, 0.00f),  C(0.10f, 0.10f, 0.11f), C(0.94f, 0.94f, 0.95f), 2), // papaya, anthracite pods, white line
        new Livery("Willard",        C(0.03f, 0.16f, 0.62f),  C(0.95f, 0.95f, 0.96f), C(0.20f, 0.62f, 1.00f), 3), // deep blue, white centre stripe, light blue edges
        new Livery("Ashton Marlin",  C(0.00f, 0.27f, 0.17f),  C(0.72f, 0.95f, 0.08f), C(0.02f, 0.02f, 0.03f), 0), // racing green, lime cover and pods
        new Livery("Alpinist",       C(0.02f, 0.32f, 0.92f),  C(1.00f, 0.32f, 0.65f), C(0.97f, 0.97f, 0.98f), 2), // French blue, pink pods
        new Livery("Audax",          C(0.58f, 0.60f, 0.63f),  C(0.03f, 0.03f, 0.035f), C(0.92f, 0.06f, 0.12f), 2), // titanium silver, carbon black pods, lava red line
        new Livery("Haze",           C(0.93f, 0.93f, 0.95f),  C(0.03f, 0.03f, 0.04f), C(0.86f, 0.04f, 0.09f), 1), // white, black cover and nose, red line
        new Livery("Racing Bisons",  C(0.94f, 0.94f, 0.96f),  C(0.08f, 0.22f, 0.78f), C(0.88f, 0.05f, 0.11f), 2), // white, blue pods, red line
        new Livery("Cadence",        C(0.03f, 0.03f, 0.035f), C(0.95f, 0.95f, 0.96f), C(0.70f, 0.72f, 0.75f), 3), // black, white centre stripe, silver edges
    };
    // the team's colour in the UI (mini-map, standings, the timing tower), as TV graphics show the real teams
    static readonly Color[] TeamUi =
    {
        C(0.00f, 0.84f, 0.71f), C(0.28f, 0.51f, 0.84f), C(0.93f, 0.07f, 0.19f), C(0.96f, 0.46f, 0.00f), C(0.09f, 0.41f, 0.86f),
        C(0.13f, 0.60f, 0.44f), C(1.00f, 0.45f, 0.72f), C(0.66f, 0.10f, 0.12f), C(0.56f, 0.57f, 0.59f), C(0.42f, 0.60f, 1.00f),
        C(0.16f, 0.16f, 0.18f), // (no white: the menu pages are white)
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
