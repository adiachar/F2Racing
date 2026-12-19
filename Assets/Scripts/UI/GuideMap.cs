// GuideMap.cs — the track guide's real top-down map (Adi, Dec 17: "the race track ... from the top, high quality ...
// zoom in and out ... realistic lighting"; Dec 18: the map fills the frame; "let it be lighter, without losing quality").
// One picture per circuit, Resources/GuideMap/<circuit id>.bytes (Tools/Voice/make_guide_maps.py): the circuit rendered
// straight down in the Tracks lane's bake mode over a square that covers the whole-lap view on every panel shape (a tall
// lap turned on its side), one 2048 px JPEG. It is decoded once when the guide opens and let go when the page closes;
// drawing is one IMGUI quad plus four edge fades, no allocations.
using UnityEngine;

public static class GuideMap
{
    static string mapFor;
    static Texture2D tex;
    static float cx, cz, size;

    public static bool Ready => tex != null;
    // 1: the map is turned a quarter clockwise (a tall lap laid on its side to fill the wide panel): the guide draws
    // in view coordinates (u, v) = (z, -x); 0: (x, z)
    public static int Rot { get; private set; }
    // the square's centre and side (view coordinates, m): the view is kept inside it
    public static float CentreU => cx;
    public static float CentreV => cz;
    public static float Side => size;

    // the circuit's map (no-op when it is already open); false: none for it
    public static bool Open(string circuitId)
    {
        if (mapFor == circuitId) return Ready;
        Close(); mapFor = circuitId;
        var ta = Resources.Load<TextAsset>("GuideMap/" + circuitId);
        if (ta == null) return false;
        var b = ta.bytes; Resources.UnloadAsset(ta);
        if (b.Length < 24 || b[0] != 'G' || b[1] != 'M' || b[2] != 'P' || b[3] != '4') return false;
        cx = System.BitConverter.ToSingle(b, 4); cz = System.BitConverter.ToSingle(b, 8); size = System.BitConverter.ToSingle(b, 12);
        Rot = System.BitConverter.ToInt32(b, 16);
        var raw = new byte[b.Length - 20];   // (once, when the page opens)
        System.Buffer.BlockCopy(b, 20, raw, 0, raw.Length);
        var t = new Texture2D(2, 2, TextureFormat.RGB24, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 0, hideFlags = HideFlags.HideAndDontSave, name = "GuideMap" };
        if (!t.LoadImage(raw, true)) { Object.Destroy(t); return false; }   // (no CPU copy kept)
        tex = t;
        return true;
    }

    // the page closed: the picture let go
    public static void Close()
    {
        if (tex != null) Object.Destroy(tex);
        tex = null; mapFor = null;
    }

    // the map in `clip` (screen px) for a view centred on (vx, vz) at s px per m, the panel's centre at (sx, sy)
    public static void Draw(Rect clip, float sx, float sy, float vx, float vz, float s)
    {
        if (!Ready) return;
        float ix = sx + (cx - size * 0.5f - vx) * s, iy = sy - (cz + size * 0.5f - vz) * s, iw = size * s;
        Quad(tex, new Rect(ix, iy, iw, iw), clip);
        // the square's edges fade into the panel (no hard border where the land ends)
        if (fadeL == null) MakeFades();
        float fw = iw * 0.04f;   // (outside the whole-lap view on every panel shape: seen only at the far end of a pan)
        Quad(fadeL, new Rect(ix, iy, fw, iw), clip, true); Quad(fadeR, new Rect(ix + iw - fw, iy, fw, iw), clip, true);
        Quad(fadeT, new Rect(ix, iy, iw, fw), clip, true); Quad(fadeB, new Rect(ix, iy + iw - fw, iw, fw), clip, true);
    }

    static Texture2D fadeL, fadeR, fadeT, fadeB;
    static void MakeFades()
    {
        Color c = UiKit.Chip;
        Texture2D F(int w, int h, bool alongX, bool flip)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
            int n = alongX ? w : h;
            for (int i = 0; i < n; i++)
            {
                float u = i / (n - 1f); if (flip) u = 1f - u;
                float a = 1f - u * u * (3f - 2f * u);   // (opaque at the edge, smooth to clear)
                var px = new Color(c.r, c.g, c.b, a);
                if (alongX) t.SetPixel(i, 0, px); else t.SetPixel(0, i, px);
            }
            t.Apply(false, true);
            return t;
        }
        fadeL = F(64, 1, true, false); fadeR = F(64, 1, true, true);
        fadeT = F(1, 64, false, true); fadeB = F(1, 64, false, false);   // (texture rows go up: the top strip is opaque at its top row)
    }

    // the part of a texture inside the clip, with its texture coordinates (v up)
    static void Quad(Texture2D t, Rect tr, Rect clip, bool blend = false)
    {
        float x0 = Mathf.Max(tr.xMin, clip.xMin), x1 = Mathf.Min(tr.xMax, clip.xMax);
        float y0 = Mathf.Max(tr.yMin, clip.yMin), y1 = Mathf.Min(tr.yMax, clip.yMax);
        if (x1 <= x0 || y1 <= y0) return;
        float u0 = (x0 - tr.xMin) / tr.width, u1 = (x1 - tr.xMin) / tr.width;
        float v0 = (tr.yMax - y1) / tr.height, v1 = (tr.yMax - y0) / tr.height;
        GUI.DrawTextureWithTexCoords(new Rect(x0, y0, x1 - x0, y1 - y0), t, new Rect(u0, v0, u1 - u0, v1 - v0), blend);
    }
}
