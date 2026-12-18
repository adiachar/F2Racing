// GuideMap.cs — the track guide's real top-down map (Adi, Dec 17: "the race track ... from the top, high quality ...
// zoom in and out ... realistic lighting ... optimal, no lag"; the race itself is unchanged).
// One pack per circuit, Resources/GuideMap/<circuit id>.bytes (Tools/Voice/make_guide_maps.py: the circuit rendered
// straight down in the Tracks lane's bake mode, then cut into a pyramid of 1024 px JPEG tiles, only those near the road
// kept). The whole-lap tile is decoded when the guide opens; sharper tiles are decoded one per frame, only those on
// screen at the zoom that needs them, MaxTiles kept (the least recently drawn one goes first). Everything is let
// go when the page closes. Drawing: a few IMGUI quads, no allocations.
using UnityEngine;

public static class GuideMap
{
    const int MaxTiles = 12;  // (1024² RGB tiles, 3-4 MB each, only on this page; the tiles on screen are never let go)
    static string mapFor;
    static byte[] pack;
    static float cx, cz, size;
    static int[] levelN, levelFirst, tileOff, tileLen, tileUsed;
    static Texture2D[] tileTex;
    static int loaded;

    public static bool Ready => tileTex != null && tileTex[0] != null;

    // the circuit's map (no-op when it is already open); false: none for it
    public static bool Open(string circuitId)
    {
        if (mapFor == circuitId) return Ready;
        Close(); mapFor = circuitId;
        var ta = Resources.Load<TextAsset>("GuideMap/" + circuitId);
        if (ta == null) return false;
        var b = ta.bytes; Resources.UnloadAsset(ta);
        if (b.Length < 24 || b[0] != 'G' || b[1] != 'M' || b[2] != 'P' || b[3] != '2') return false;
        cx = System.BitConverter.ToSingle(b, 4); cz = System.BitConverter.ToSingle(b, 8); size = System.BitConverter.ToSingle(b, 12);
        int levels = System.BitConverter.ToInt32(b, 16), p = 20, count = 0;
        levelN = new int[levels]; levelFirst = new int[levels];
        for (int k = 0; k < levels; k++) { levelN[k] = System.BitConverter.ToInt32(b, p); p += 4; levelFirst[k] = count; count += levelN[k] * levelN[k]; }
        tileOff = new int[count]; tileLen = new int[count]; tileUsed = new int[count]; tileTex = new Texture2D[count];
        int at = p + 4 * count;
        for (int i = 0; i < count; i++) { tileLen[i] = System.BitConverter.ToInt32(b, p); p += 4; tileOff[i] = at; at += tileLen[i]; }
        if (at > b.Length) { tileTex = null; return false; }
        pack = b;
        Load(0, true);
        return Ready;
    }

    // the page closed: every tile and the pack let go
    public static void Close()
    {
        if (tileTex != null) for (int i = 0; i < tileTex.Length; i++) if (tileTex[i] != null) Object.Destroy(tileTex[i]);
        tileTex = null; pack = null; mapFor = null; loaded = 0;
    }

    static void Load(int i, bool mips)
    {
        var raw = new byte[tileLen[i]];   // (a tile's decode, once: never per frame)
        System.Buffer.BlockCopy(pack, tileOff[i], raw, 0, raw.Length);
        var t = new Texture2D(2, 2, TextureFormat.RGB24, mips) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, anisoLevel = 0, hideFlags = HideFlags.HideAndDontSave, name = "GuideMap" };
        if (!t.LoadImage(raw, true)) { Object.Destroy(t); tileLen[i] = 0; return; }
        tileTex[i] = t; if (i > 0) loaded++;
    }

    // the map in `clip` (screen px) for a view centred on world (vx, vz) at s px per m, the panel's centre at (sx, sy);
    // true while a sharper tile is still to come (the caller keeps the frames coming)
    public static bool Draw(Rect clip, float sx, float sy, float vx, float vz, float s)
    {
        if (!Ready) return false;
        float ix = sx + (cx - size * 0.5f - vx) * s, iy = sy - (cz + size * 0.5f - vz) * s, iw = size * s;
        Quad(tileTex[0], new Rect(ix, iy, iw, iw), clip);
        bool pending = DrawSharp(clip, ix, iy, iw, s);
        // the square's edges fade into the panel (no hard border where the land ends)
        if (fadeL == null) MakeFades();
        float fw = iw * 0.09f;
        Quad(fadeL, new Rect(ix, iy, fw, iw), clip, true); Quad(fadeR, new Rect(ix + iw - fw, iy, fw, iw), clip, true);
        Quad(fadeT, new Rect(ix, iy, iw, fw), clip, true); Quad(fadeB, new Rect(ix, iy + iw - fw, iw, fw), clip, true);
        return pending;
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

    static bool DrawSharp(Rect clip, float ix, float iy, float iw, float s)
    {
        // the sharpest level this zoom needs (its texels no bigger than ~1.2 screen px)
        int k = 0;
        while (k < levelN.Length - 1 && levelN[k] * 1024f / size < s * 0.85f) k++;
        if (k == 0) return false;
        int n = levelN[k], f = levelFirst[k]; float tw = iw / n;
        int c0 = Mathf.Max(0, (int)((clip.xMin - ix) / tw)), c1 = Mathf.Min(n - 1, (int)((clip.xMax - ix) / tw));
        int r0 = Mathf.Max(0, (int)((clip.yMin - iy) / tw)), r1 = Mathf.Min(n - 1, (int)((clip.yMax - iy) / tw));
        bool pending = false, didLoad = false; int frame = Time.frameCount;
        for (int r = r0; r <= r1; r++)
            for (int c = c0; c <= c1; c++)
            {
                int i = f + r * n + c;
                if (tileLen[i] == 0) continue;
                if (tileTex[i] == null)
                {
                    if (didLoad) { pending = true; continue; }
                    if (loaded >= MaxTiles) Evict(frame);
                    Load(i, false); didLoad = true; pending = true;
                    if (tileTex[i] == null) continue;
                }
                tileUsed[i] = frame;
                Quad(tileTex[i], new Rect(ix + c * tw, iy + r * tw, tw, tw), clip);
            }
        return pending;
    }

    static void Evict(int frame)
    {
        int best = -1, bu = int.MaxValue;
        for (int i = 1; i < tileTex.Length; i++)
            if (tileTex[i] != null && tileUsed[i] < bu && tileUsed[i] != frame) { bu = tileUsed[i]; best = i; }
        if (best < 0) return;
        Object.Destroy(tileTex[best]); tileTex[best] = null; loaded--;
    }

    // the part of a tile inside the clip, with its texture coordinates (v up)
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
