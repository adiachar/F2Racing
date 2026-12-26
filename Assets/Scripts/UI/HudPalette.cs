// HudPalette.cs: the race HUD's colours that more than one class draws with. They were fields of GameManager (the
// lock lets no class reach back into it). A file that uses them writes "using static HudPalette;".
using UnityEngine;

static class HudPalette
{
    // glass: a vertical gradient (cached texture: colours never change) and a hairline
    internal static readonly Color GlassTop = new Color(0.085f, 0.095f, 0.122f, 0.80f), GlassBot = new Color(0.03f, 0.035f, 0.05f, 0.86f), GlassLine = new Color(1f, 1f, 1f, 0.09f);
}
