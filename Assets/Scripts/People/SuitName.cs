// SuitName.cs — the player's own name and number on his driver's suit (Adi: "the name should be the name of the
// driver"). The suit's three driver stickers (the name across the back, the number and the flag with the name on the
// belt) were baked as "ADI" / "19"; the pack's decal page now keeps only their cloth and the flag
// (Tools/People2/suit_name.py), and this draws the profile's words (MenuProfile: the name in capitals across the back,
// the number on the belt, the name's three-letter code beside the flag, as on the TV graphics) into a small coverage
// texture: three bands of 512 x 256 (R8, mips), one per sticker, made only when the name or number changes, never per
// frame. People2Hero.shader reads it inside the decal page's own branch (F2_DECTEX) for the three stickers' areas
// (_F2NameR, set once) and lays the words on in the suit's trim colour (white on a red suit, as the print was).
// Only the player's figure shows them: People.HeroHelmet (every dress-up of his driver: the menu, the walk to the car,
// the podium, the story film) calls Mark, which puts 2 in the gloss of palette slot 22 (helmet accent 3: only its rgb
// is read, no vertex has that region); rivals and team-mates show the cloth with no name.
// suitname.bytes (suit_name.py): the three areas, then a glyph set of the font the suit was printed in (InterDisplay
// Black: A-Z, 0-9, a few signs, Latin capitals with accents; a letter it has not got is left out), each glyph's
// coverage run-length coded and decoded only when it is drawn.
using UnityEngine;

public static class SuitName
{
    public const int Slot = 22;                 // People.HelmA3: its gloss marks the player's own figure
    const int BW = 512, BH = 256, NB = 3;       // one band per sticker, stacked from the bottom: back name, belt number, flag name
    static bool tried, ok;
    static byte[] file; static int blockAt;
    static readonly Vector4[] rect = new Vector4[NB];   // per band: its words' area in the decal page (x0, y0, 1/w, 1/h; y up)
    static readonly float[] aw = new float[NB], ah = new float[NB], pad = new float[NB];
    static readonly bool[] left = new bool[NB];
    static float cap;
    static int[] gCode, gOff, gLen; static int[] gX, gY, gW, gH; static float[] gAdv;
    static Texture2D tex; static byte[] px; static bool r8;
    static byte[] gbuf = new byte[0];
    static readonly int[] line = new int[64];
    static string shownName; static int shownNum = -1;

    // People.HeroHelmet: the player's figure shows his name and number
    public static void Mark(Vector4[] pal) { if (pal != null && pal.Length > Slot && Refresh()) pal[Slot].w = 2f; }

    // MenuProfile.SetName / SetNum: a name typed on the Driver page shows on the suit at once. Nothing is made before the
    // first dress-up of the player's figure, and nothing is redrawn while the words are the same.
    public static void Changed() { if (ok) Refresh(); }

    // the words up to date with the profile; false when the suit has no words to draw (no data file)
    public static bool Refresh()
    {
        if (!Load()) return false;
        MenuProfile.Load();
        string nm = MenuProfile.HasName ? MenuProfile.Name : "";
        if (shownName != null && shownNum == MenuProfile.Num && string.Equals(shownName, nm)) return true;
        shownName = nm; shownNum = MenuProfile.Num;
        Draw(nm, MenuProfile.NumStr);
        return true;
    }

    static bool Load()
    {
        if (tried) return ok; tried = true;
        var ta = Resources.Load<TextAsset>("People2/suitname"); if (ta == null) return false;
        try
        {
            file = ta.bytes;
            var r = new System.IO.BinaryReader(new System.IO.MemoryStream(file));
            if (new string(r.ReadChars(4)) != "SNM1" || r.ReadInt32() != 1) return false;
            for (int k = 0; k < NB; k++)
            {
                float x0 = r.ReadSingle(), y0 = r.ReadSingle(), w = r.ReadSingle(), h = r.ReadSingle();
                rect[k] = new Vector4(x0, y0, 1f / w, 1f / h);
                aw[k] = r.ReadSingle(); ah[k] = r.ReadSingle(); left[k] = r.ReadByte() != 0; pad[k] = r.ReadByte() * 0.01f;
            }
            cap = r.ReadSingle(); int n = r.ReadInt32();
            gCode = new int[n]; gOff = new int[n]; gLen = new int[n]; gX = new int[n]; gY = new int[n]; gW = new int[n]; gH = new int[n]; gAdv = new float[n];
            for (int i = 0; i < n; i++)
            {
                gCode[i] = (int)r.ReadUInt32(); gX[i] = r.ReadInt16(); gY[i] = r.ReadInt16(); gW[i] = r.ReadInt16(); gH[i] = r.ReadInt16();
                gAdv[i] = r.ReadSingle(); gOff[i] = r.ReadInt32(); gLen[i] = r.ReadInt32();
            }
            r.ReadInt32(); blockAt = (int)r.BaseStream.Position;
            r8 = SystemInfo.SupportsTextureFormat(TextureFormat.R8);
            tex = new Texture2D(BW, BH * NB, r8 ? TextureFormat.R8 : TextureFormat.RGBA32, true, true)
            { name = "SuitName", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4, hideFlags = HideFlags.DontUnloadUnusedAsset };
            px = new byte[BW * BH * NB];
            Shader.SetGlobalTexture("_F2NameTex", tex);
            Shader.SetGlobalVectorArray("_F2NameR", rect);
            ok = true;
        }
        catch (System.Exception e) { Debug.LogWarning("SuitName: " + e.Message); ok = false; }
        return ok;
    }

    static void Draw(string name, string num)
    {
        System.Array.Clear(px, 0, px.Length);
        // the name as printed: capitals, '_' as a space; the code beside the flag: the last word's first three letters
        var sb = new System.Text.StringBuilder(name.Length);
        foreach (char c0 in name) { char c = c0 == '_' ? ' ' : char.ToUpperInvariant(c0); if (c == ' ' || Glyph(c) >= 0) sb.Append(c); }
        string up = sb.ToString().Trim();
        while (up.Contains("  ")) up = up.Replace("  ", " ");
        int ls = up.LastIndexOf(' '); string last = ls >= 0 ? up.Substring(ls + 1) : up;
        sb.Length = 0;
        foreach (char c in last) { if (char.IsLetter(c)) sb.Append(c); if (sb.Length == 3) break; }
        Band(0, up); Band(1, num); Band(2, sb.ToString());
        if (r8) tex.SetPixelData(px, 0);
        else
        {
            var c32 = new Color32[px.Length];
            for (int i = 0; i < px.Length; i++) { byte v = px[i]; c32[i] = new Color32(v, v, v, v); }
            tex.SetPixels32(c32, 0);
        }
        tex.Apply(true);
    }

    static int Glyph(int code)
    {
        if (gCode == null) return -1;
        for (int i = 0; i < gCode.Length; i++) if (gCode[i] == code) return i;
        return -1;
    }

    // one sticker's words, laid out in page pixels (square on the suit) and drawn into its band (pixels a little
    // finer and not square: the band's 512 x 256 over the area's own size)
    static void Band(int k, string s)
    {
        int n = 0;
        foreach (char c in s) { int g = Glyph(c); if (g >= 0 && n < line.Length) line[n++] = g; }
        if (n == 0) return;
        float W = aw[k], H = ah[k];
        float capT = H / (1f + 2f * pad[k]), sc = capT / cap, margin = pad[k] * capT;
        // ink extents in font pixels: x from the first glyph's ink to the last one's, y above / below the baseline
        float pen = 0f, xmin = float.MaxValue, xmax = float.MinValue, ytop = -cap, ybot = 0f;
        for (int i = 0; i < n; i++)
        {
            int g = line[i];
            if (gW[g] > 0) { xmin = Mathf.Min(xmin, pen + gX[g]); xmax = Mathf.Max(xmax, pen + gX[g] + gW[g]); ytop = Mathf.Min(ytop, gY[g]); ybot = Mathf.Max(ybot, gY[g] + gH[g]); }
            pen += gAdv[g];
        }
        if (xmax <= xmin) return;
        float availW = W - 2f * margin, availH = H * 0.94f;
        if ((xmax - xmin) * sc > availW) sc = availW / (xmax - xmin);
        if ((ybot - ytop) * sc > availH) sc = availH / (ybot - ytop);
        // the caps centred top to bottom (lower if an accent would leave the area); across: centred, or from the left margin
        float base_ = H * 0.5f + cap * sc * 0.5f;
        base_ = Mathf.Max(base_, H * 0.03f - ytop * sc); base_ = Mathf.Min(base_, H * 0.97f - ybot * sc);
        float x0 = left[k] ? margin - xmin * sc : (W - (xmax - xmin) * sc) * 0.5f - xmin * sc;
        float kx = BW / W, ky = BH / H;   // band pixels per page pixel
        pen = 0f;
        for (int i = 0; i < n; i++)
        {
            int g = line[i];
            if (gW[g] > 0) Blit(k, g, x0 + (pen + gX[g]) * sc, base_ + gY[g] * sc, sc, kx, ky);
            pen += gAdv[g];
        }
    }

    // a glyph's coverage into band k: its bitmap's top-left at (X, Y) page pixels, sc page pixels per font pixel;
    // bilinear, 2 x 2 samples a pixel where the band is coarser than the font
    static void Blit(int k, int g, float X, float Y, float sc, float kx, float ky)
    {
        int w = gW[g], h = gH[g]; Decode(g, w * h);
        int bx0 = Mathf.Max(0, Mathf.FloorToInt(X * kx)), bx1 = Mathf.Min(BW - 1, Mathf.CeilToInt((X + w * sc) * kx));
        int by0 = Mathf.Max(0, Mathf.FloorToInt(Y * ky)), by1 = Mathf.Min(BH - 1, Mathf.CeilToInt((Y + h * sc) * ky));
        float fx = 1f / (kx * sc), fy = 1f / (ky * sc);   // font pixels per band pixel
        int ss = fx > 1f || fy > 1f ? 2 : 1; float inv = 1f / (ss * ss);
        for (int by = by0; by <= by1; by++)
        {
            int row = (k * BH + (BH - 1 - by)) * BW;   // (texture rows run upwards; band rows from the top)
            for (int bx = bx0; bx <= bx1; bx++)
            {
                float acc = 0f;
                for (int sy = 0; sy < ss; sy++)
                    for (int sx = 0; sx < ss; sx++)
                    {
                        float u = ((bx + (sx + 0.5f) / ss) / kx - X) / sc - 0.5f, v = ((by + (sy + 0.5f) / ss) / ky - Y) / sc - 0.5f;
                        acc += Sample(w, h, u, v);
                    }
                int val = Mathf.RoundToInt(acc * inv);
                if (val > px[row + bx]) px[row + bx] = (byte)Mathf.Min(val, 255);
            }
        }
    }

    // the player's team name into a cell of the cars' sticker atlas (CarDecals.cs): the same letters, centred, as large as
    // fits, slanted a little; dst is one byte a pixel, rows upwards, the cell w x h with its lower left corner at (x0, y0)
    public static bool Stamp(string s, byte[] dst, int stride, int x0, int y0, int w, int h)
    {
        if (!Load()) return false;
        int n = 0; float pen = 0f, xmin = float.MaxValue, xmax = float.MinValue, ytop = -cap, ybot = 0f;
        foreach (char c0 in s)
        {
            char c = char.ToUpperInvariant(c0);
            int g = c == ' ' ? -1 : Glyph(c); if ((g < 0 && c != ' ') || n >= line.Length) continue;
            line[n++] = g;
            if (g < 0) { pen += cap * 0.36f; continue; }
            if (gW[g] > 0) { xmin = Mathf.Min(xmin, pen + gX[g]); xmax = Mathf.Max(xmax, pen + gX[g] + gW[g]); ytop = Mathf.Min(ytop, gY[g]); ybot = Mathf.Max(ybot, gY[g] + gH[g]); }
            pen += gAdv[g];
        }
        if (xmax <= xmin) return false;
        const float lean = 0.18f;
        float ih = ybot - ytop, iw = xmax - xmin + lean * ih, sc = Mathf.Min(w * 0.92f / iw, h * 0.62f / ih);
        float left = (w - iw * sc) * 0.5f - xmin * sc, base_ = (h - ih * sc) * 0.5f - ytop * sc;   // (from the cell's top)
        pen = 0f;
        for (int i = 0; i < n; i++)
        {
            int g = line[i]; if (g < 0) { pen += cap * 0.36f; continue; }
            int gw = gW[g], gh = gH[g];
            if (gw > 0)
            {
                Decode(g, gw * gh);
                float X = left + (pen + gX[g]) * sc, Y = base_ + gY[g] * sc;
                int cy0 = Mathf.Max(0, Mathf.FloorToInt(Y)), cy1 = Mathf.Min(h - 1, Mathf.CeilToInt(Y + gh * sc));
                for (int cy = cy0; cy <= cy1; cy++)
                {
                    float sh = lean * ((base_ + ybot * sc) - (cy + 0.5f));
                    int cx0 = Mathf.Max(0, Mathf.FloorToInt(X + sh)), cx1 = Mathf.Min(w - 1, Mathf.CeilToInt(X + sh + gw * sc));
                    int row = (y0 + h - 1 - cy) * stride + x0;
                    for (int cx = cx0; cx <= cx1; cx++)
                    {
                        float acc = 0f;   // 4 x 4 samples: the letters are drawn larger than the cell
                        for (int k = 0; k < 16; k++)
                            acc += Sample(gw, gh, (cx + ((k & 3) + 0.5f) * 0.25f - X - sh) / sc - 0.5f, (cy + ((k >> 2) + 0.5f) * 0.25f - Y) / sc - 0.5f);
                        int val = Mathf.Min(255, Mathf.RoundToInt(acc / 16f));
                        if (val > dst[row + cx]) dst[row + cx] = (byte)val;
                    }
                }
            }
            pen += gAdv[g];
        }
        return true;
    }

    static float Sample(int w, int h, float u, float v)
    {
        int x = Mathf.FloorToInt(u), y = Mathf.FloorToInt(v); float tx = u - x, ty = v - y;
        float a = At(w, h, x, y), b = At(w, h, x + 1, y), c = At(w, h, x, y + 1), d = At(w, h, x + 1, y + 1);
        return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
    }
    static float At(int w, int h, int x, int y) => x < 0 || y < 0 || x >= w || y >= h ? 0f : gbuf[y * w + x];

    // glyph g's coverage into gbuf (runs of 0 / 255: the value, then the count)
    static void Decode(int g, int size)
    {
        if (gbuf.Length < size) gbuf = new byte[size];
        int i = blockAt + gOff[g], end = i + gLen[g], o = 0;
        while (i < end && o < size)
        {
            byte v = file[i++];
            if (v == 0 || v == 255) { int run = file[i++]; for (int j = 0; j < run && o < size; j++) gbuf[o++] = v; }
            else gbuf[o++] = v;
        }
        while (o < size) gbuf[o++] = 0;
    }
}
