// HudDraw.cs: the small drawing helpers every part of the race HUD uses (layout units, text, glass, discs). They were
// private members of GameManager; a feature that draws needs them and may not reach back into GameManager
// (Docs/STRUCTURE.md, rule 3), so they live here. A file that draws writes "using static HudDraw;" and calls S(4),
// TF(...), Glass(...) as before.
// KEEP THIS CLASS WITHOUT FIELDS. A static class with no field initialisers has no static constructor, so a call
// into it carries no "is the class set up yet" check; S alone is called over a thousand times a frame. Colours and
// other data belong in HudPalette.cs.
using UnityEngine;
using static HudPalette;

static class HudDraw
{
    internal static float S(float v) => v * UiKit.K; // layout units match the web version (390 px tall landscape phone)

    // text in layout units (same unit as S): bold = Titillium Bold, else SemiBold
    internal static void T(Rect r, string s, float size, TextAnchor a, Color c, bool bold = true)
    {
        if (string.IsNullOrEmpty(s)) return;
        UiKit.Text(r, s, bold ? UiKit.Bold : UiKit.Semi, size, c, a);
    }
    internal static void TF(Rect r, string s, Font f, float size, Color c, TextAnchor a = TextAnchor.MiddleLeft)
    {
        if (string.IsNullOrEmpty(s)) return;
        UiKit.Text(r, s, f, size, c, a);
    }
    // rounded rect with its own radius per corner (layout units): top-left, top-right, bottom-right, bottom-left
    internal static void RR(Rect r, Color c, float tl, float tr, float br, float bl)
    {
        if (c.a <= 0.001f || r.width <= 0 || r.height <= 0) return;
        float m = Mathf.Min(r.width, r.height) * 0.5f;
        GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, c * GUI.color, new Vector4(0f, 0f, 0f, 0f),
            new Vector4(Mathf.Min(S(tl), m), Mathf.Min(S(tr), m), Mathf.Min(S(br), m), Mathf.Min(S(bl), m)));
    }
    // HUD glass: gradient body and a hairline, two draws
    internal static void Glass(Rect r, float radius)
    {
        UiKit.Gradient(r, GlassTop, GlassBot, radius);
        UiKit.Outline(r, GlassLine, radius, 0.6f);
    }
    internal static void Panel(Rect r) => Glass(r, 10f);
    internal static void Disc(Rect r, Color c) => UiKit.Rect(r, c, 999f);
    internal static Color Fade(float a) { var o = GUI.color; GUI.color = new Color(o.r, o.g, o.b, o.a * a); return o; }
    // F1 TV style block (kept for GameManagerRaceControl.cs): a flat colour block, rounded on the ends asked for
    internal static void Para(Rect r, Color c, bool left = true, bool right = true)
    {
        float k = 6f;
        RR(r, c, left ? k : 0, right ? k : 0, right ? k : 0, left ? k : 0);
    }
    internal static void Tex(Rect r, Texture2D t, Color c) { if (t == null) return; var o = GUI.color; GUI.color = c * o; GUI.DrawTexture(r, t); GUI.color = o; }
}
