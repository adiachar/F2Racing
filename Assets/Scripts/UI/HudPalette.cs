// HudPalette.cs: the race HUD's colours that more than one class draws with. They were fields of GameManager (the
// lock lets no class reach back into it). A file that uses them writes "using static HudPalette;".
using UnityEngine;

static class HudPalette
{
    // glass: a vertical gradient (cached texture: colours never change) and a hairline
    internal static readonly Color GlassTop = new Color(0.085f, 0.095f, 0.122f, 0.80f), GlassBot = new Color(0.03f, 0.035f, 0.05f, 0.86f), GlassLine = new Color(1f, 1f, 1f, 0.09f);
    // the HUD's colours (they were GameManager's, declared in RaceHud.cs)
    internal static readonly Color HudAccent = new Color(0.882f, 0.024f, 0f);           // #E10600 (UiKit.Accent)
    internal static readonly Color HudPanel = new Color(0.045f, 0.05f, 0.068f, 0.84f), HudPanel2 = new Color(0.12f, 0.13f, 0.16f, 0.88f);
    internal static readonly Color HudPurple = new Color(0.66f, 0.33f, 0.97f), HudGreen = new Color(0.13f, 0.77f, 0.37f), HudYellow = new Color(0.98f, 0.80f, 0.08f);
    internal static readonly Color HudGrey = new Color(0.62f, 0.66f, 0.72f), HudBlue = new Color(0.25f, 0.55f, 1f), HudCyan = new Color(0f, 0.82f, 1f);
    internal static readonly Color HudRed = new Color(1f, 0.26f, 0.22f), HudAmber = new Color(1f, 0.66f, 0.12f), HudFaint = new Color(0.42f, 0.45f, 0.51f);
    internal static readonly Color MeLeft = new Color(0.882f, 0.024f, 0f, 0.85f), MeRight = new Color(0.882f, 0.024f, 0f, 0.18f);
    internal static readonly Color DimSeg = new Color(1f, 1f, 1f, 0.09f), Hair = new Color(1f, 1f, 1f, 0.07f);
}
