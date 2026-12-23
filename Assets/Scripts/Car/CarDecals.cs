// CarDecals.cs — the cars' stickers: sponsors, the team's name and badge, the race number (graphics; drawing only).
//
// What it costs: ONE small texture for every car (Resources/Car/decals.bytes, a 1024 x 1024 grey PNG made by
// Tools/CarDecals/make_decals.py, loaded as R8 with mips: 1.4 MB of GPU memory), a slot number per triangle in the
// car meshes' UV0.y, and the shader's Sticker() (CarPaint.shader): a pixel outside every sticker pays one compare, a
// sticker pixel one texture read. No new material, draw call, mesh or per-frame work; the rivals keep one shared
// instanced material (the car's choice of stickers is two more instanced vectors, _DecoA / _DecoB).
//
// How: a slot (CarDecalsSlots.cs, from Tools/CarDecals/slots.py) is a box in the car's object space with its own
// u / v (the sticker's reading direction) and a facing direction. At load Split() gives every triangle of the painted
// body, wings and carbon the slot whose box it overlaps and faces out of (vertices shared between two slots are
// copied), so a sticker is drawn only on the faces it belongs to and never bleeds round an edge. The shader sends
// u / v of the pixel's own position into the atlas cell of that slot's role: one of the car's four sponsors, the
// team's name, its badge, or the race number (two digits side by side).
//
// Per car (For): the team (by livery name: Livery.Teams) picks its four sponsors, its name, badge and two race numbers
// (team-mates alternate, the far model of a rival takes the number its near model got), and matte or gloss paint.
// The player's livery (Livery.Player) carries the player's badge and number (MenuProfile.Num). Anything else (the
// safety car) has no stickers. All names are invented.
using System.Collections.Generic;
using UnityEngine;

public static partial class CarDecals
{
    const int MaxSlots = 28;   // CarPaint.shader: _F2DSlots[140] = 5 rows per slot, slot 0 unused
    const int Stride = 21;     // CarDecalsSlots rows: U(4) V(4) W(4) role twin panel nmin out(3) minPart maxPart
    static readonly int TexId = Shader.PropertyToID("_F2Decals"), SlotsId = Shader.PropertyToID("_F2DSlots"), OnId = Shader.PropertyToID("_F2DecalsOn");
    public static readonly int DecoAId = Shader.PropertyToID("_DecoA"), DecoBId = Shader.PropertyToID("_DecoB"), LivPId = Shader.PropertyToID("_LivP");
    public static readonly Vector4 NoneA = new Vector4(-1, -1, -1, -1), NoneB = new Vector4(-1, -1, -1, 0);
    static Texture2D atlas;
    static bool ready;
    static Bounds[] slotBox;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Init()
    {
        if (atlas != null) return;
        Shader.SetGlobalFloat(OnId, 0f);
        if (SlotCount + 1 > MaxSlots || SlotRows.Length != SlotCount * Stride) { Debug.LogWarning("CarDecals: slot table does not fit the shader"); return; }
        if (!LoadAtlas()) return;
        var rows = new Vector4[MaxSlots * 5];
        slotBox = new Bounds[SlotCount];
        for (int s = 0; s < SlotCount; s++)
        {
            int o = s * Stride, b = (s + 1) * 5;
            rows[b] = new Vector4(SlotRows[o], SlotRows[o + 1], SlotRows[o + 2], SlotRows[o + 3]);
            rows[b + 1] = new Vector4(SlotRows[o + 4], SlotRows[o + 5], SlotRows[o + 6], SlotRows[o + 7]);
            rows[b + 2] = new Vector4(SlotRows[o + 8], SlotRows[o + 9], SlotRows[o + 10], SlotRows[o + 11]);
            rows[b + 3] = new Vector4(SlotRows[o + 12], SlotRows[o + 13], SlotRows[o + 14], SlotRows[o + 15]);
            rows[b + 4] = new Vector4(SlotRows[o + 16], SlotRows[o + 17], SlotRows[o + 18], 0f);
            // the box in object space (the corners of u, v, w in 0..1), for a quick reject while tagging
            var m = Matrix4x4.identity; m.SetRow(0, rows[b]); m.SetRow(1, rows[b + 1]); m.SetRow(2, rows[b + 2]);
            var inv = m.inverse; var bb = new Bounds(inv.MultiplyPoint3x4(Vector3.zero), Vector3.zero);
            for (int c = 1; c < 8; c++) bb.Encapsulate(inv.MultiplyPoint3x4(new Vector3(c & 1, (c >> 1) & 1, (c >> 2) & 1)));
            bb.Expand(0.002f); slotBox[s] = bb;
        }
        Shader.SetGlobalVectorArray(SlotsId, rows);
        Shader.SetGlobalFloat(OnId, 1f);
        ready = true;
    }

    // the sticker atlas from its file (at start-up, and again when the player gives his team another name: one small texture
    // takes the other's place, never while driving)
    static bool nameOn; const int NameCell = 43;
    static bool LoadAtlas()
    {
        var ta = Resources.Load<TextAsset>("Car/decals");
        if (ta == null) return false;
        var tmp = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        bool ok = tmp.LoadImage(ta.bytes, false);
        Resources.UnloadAsset(ta);
        if (!ok) { Object.Destroy(tmp); return false; }
        int w = tmp.width, h = tmp.height;
        var px = tmp.GetPixels32(); bool a8 = tmp.format == TextureFormat.Alpha8;
        var r8 = new byte[w * h];
        for (int i = 0; i < r8.Length; i++) r8[i] = a8 ? px[i].a : px[i].r;
        Object.Destroy(tmp);
        // the player's team name in the team names' empty cell (43: fourth column, third row; 256 x 64 at y 640)
        PlayerTeam.Ensure();
        nameOn = PlayerTeam.HasName && SuitName.Stamp(PlayerTeam.Name, r8, w, w * 3 / 4, h - h * 11 / 16, w / 4, h / 16);
        var old = atlas;
        atlas = new Texture2D(w, h, TextureFormat.R8, true, true)
        {
            name = "CarDecals", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 2,
            hideFlags = HideFlags.HideAndDontSave
        };
        atlas.SetPixelData(r8, 0);
        atlas.Apply(true, true); // mips from the base level, then no CPU copy
        Shader.SetGlobalTexture(TexId, atlas);
        if (old != null) Object.Destroy(old);
        return true;
    }
    public static void NameChanged() { if (ready) LoadAtlas(); }

    // ------------------------------------------------------------------ meshes (at load)
    // Tags every triangle of a body part (part `mid`: 0 paint, 1 wings, 2 carbon) with its sticker slot and returns the
    // slot per vertex (null: no sticker on this part). Vertices shared by triangles of different slots are copied, so
    // pos / nrm / col / idx may grow. Call after LowerBody (the slots are in that frame) and before FlapUV.
    public static float[] Split(ref Vector3[] pos, ref Vector3[] nrm, ref Color32[] col, ref int[] idx, int mid)
    {
        if (!ready || pos == null || idx == null || mid < 0 || mid > 2) return null;
        int nv = pos.Length, nt = idx.Length / 3;
        byte[] ts = null;
        for (int t = 0; t < nt; t++)
        {
            int ia = idx[3 * t], ib = idx[3 * t + 1], ic = idx[3 * t + 2];
            Vector3 a = pos[ia], b = pos[ib], c = pos[ic];
            Vector3 mn = Vector3.Min(a, Vector3.Min(b, c)), mx = Vector3.Max(a, Vector3.Max(b, c));
            int best = 0; float bestD = -1f; Vector3 fn = Vector3.zero; bool haveN = false;
            for (int s = 0; s < SlotCount; s++)
            {
                int o = s * Stride;
                if (mid < SlotRows[o + 19] - 0.5f || mid > SlotRows[o + 20] + 0.5f) continue;
                var bb = slotBox[s];
                if (mx.x < bb.min.x || mn.x > bb.max.x || mx.y < bb.min.y || mn.y > bb.max.y || mx.z < bb.min.z || mn.z > bb.max.z) continue;
                if (!Overlap(a, b, c, o) || !Overlap(a, b, c, o + 4) || !Overlap(a, b, c, o + 8)) continue;
                if (!haveN)
                {
                    haveN = true;
                    fn = Vector3.Cross(b - a, c - a);
                    if (fn.sqrMagnitude < 1e-20f) break;
                    fn.Normalize();
                    // orient by the stored normals (a single-skin part's winding can be either way)
                    if (nrm != null && Vector3.Dot(fn, nrm[ia] + nrm[ib] + nrm[ic]) < 0f) fn = -fn;
                }
                float d = fn.x * SlotRows[o + 16] + fn.y * SlotRows[o + 17] + fn.z * SlotRows[o + 18];
                if (d > SlotRows[o + 15] && d > bestD) { best = s + 1; bestD = d; }
            }
            if (best == 0) continue;
            if (ts == null) ts = new byte[nt];
            ts[t] = (byte)best;
        }
        if (ts == null) return null;
        // one slot per vertex: a vertex on the edge between two slots (or a slot and none) is copied
        var vs = new int[nv]; for (int i = 0; i < nv; i++) vs[i] = -1;
        var extra = new Dictionary<long, int>(); var src = new List<int>(); var srcSlot = new List<int>();
        for (int t = 0; t < nt; t++)
        {
            int s = ts[t];
            for (int k = 0; k < 3; k++)
            {
                int i = idx[3 * t + k];
                if (vs[i] < 0) { vs[i] = s; continue; }
                if (vs[i] == s) continue;
                long key = (long)i * 64 + s;
                if (!extra.TryGetValue(key, out int j)) { j = nv + src.Count; extra[key] = j; src.Add(i); srcSlot.Add(s); }
                idx[3 * t + k] = j;
            }
        }
        int n2 = nv + src.Count;
        var slot = new float[n2];
        for (int i = 0; i < nv; i++) slot[i] = Mathf.Max(vs[i], 0);
        if (src.Count > 0)
        {
            System.Array.Resize(ref pos, n2);
            if (nrm != null) System.Array.Resize(ref nrm, n2);
            if (col != null) System.Array.Resize(ref col, n2);
            for (int e = 0; e < src.Count; e++)
            {
                int j = nv + e, i = src[e];
                pos[j] = pos[i]; if (nrm != null) nrm[j] = nrm[i]; if (col != null) col[j] = col[i];
                slot[j] = srcSlot[e];
            }
        }
        return slot;
    }
    // the triangle's range of one slot coordinate (row at SlotRows[o]) overlaps 0..1
    static bool Overlap(Vector3 a, Vector3 b, Vector3 c, int o)
    {
        float rx = SlotRows[o], ry = SlotRows[o + 1], rz = SlotRows[o + 2], rw = SlotRows[o + 3];
        float ua = a.x * rx + a.y * ry + a.z * rz + rw, ub = b.x * rx + b.y * ry + b.z * rz + rw, uc = c.x * rx + c.y * ry + c.z * rz + rw;
        return Mathf.Max(ua, Mathf.Max(ub, uc)) > 0f && Mathf.Min(ua, Mathf.Min(ub, uc)) < 1f;
    }
    // UV0 of a body part: x = the rear-wing flap tag (CarModelFlap.FlapUV, may be null), y = the sticker slot (may be null).
    // The middle flap and the pylons (tags 2, 3) carry no sticker: the top flap's two sticker boxes reach 2 cm under it,
    // onto the middle flap's trailing part, hidden while the wing is shut and in plain view once it opens.
    public static Vector2[] Uv(Vector2[] flap, float[] slot, int n)
    {
        if (slot == null) return flap;
        var uv = new Vector2[n];
        for (int i = 0; i < n; i++)
        {
            float f = flap != null && i < flap.Length ? flap[i].x : 0f;
            uv[i] = new Vector2(f, f > 1.5f || i >= slot.Length ? 0f : slot[i]);
        }
        return uv;
    }

    // ------------------------------------------------------------------ per car (at SetLivery)
    // the sponsors' atlas cells 0..31 (Tools/CarDecals/make_decals.py SPONSORS), four per team: title sponsor (sidepods,
    // rear-wing flap), nose / rear endplates, chassis side / sidepod tops, engine cover flank. A few are shared between
    // teams, as real sponsors are.
    static readonly int[] TeamSponsors =
    {
        0, 3, 18, 13,    // Tavrin: VORLEK, NIMRAX, OMNIRA, CORVIK
        1, 4, 12, 21,    // Kovari: ZANTRO, KAVBRO, FENRIQ, STRAVO
        2, 6, 11, 25,    // Ostrel: QUELBA, TEMPIX, SKYRAL, HALCYR
        5, 10, 15, 22,   // Brevane: OBRANI, MORLEX, TALVEN, LUMAXA
        7, 9, 16, 24,    // Maldris: HULGEN, VASKIN, ZEPHRA, RENKAL
        8, 14, 17, 29,   // Ixion: TORVEX, YALDEN, TRIVOX, ELVORA
        19, 20, 23, 30,  // Lorken: PLEXOR, GALVIK, KYNETO, MIRAXO
        26, 27, 28, 31,  // Eskar: DORVEN, SALVEK, BRAXEN, DELTRYN
        11, 13, 15, 21,  // Sandrel: SKYRAL, CORVIK, TALVEN, STRAVO
        4, 16, 29, 12,   // Verrick: KAVBRO (Kovari's too), ZEPHRA, ELVORA, FENRIQ
        18, 17, 25, 30,  // Auriel: OMNIRA, TRIVOX, HALCYR, MIRAXO
    };
    static readonly int[] PlayerSponsors = { 6, 20, 24, 27 }; // TEMPIX, GALVIK, RENKAL, SALVEK
    static readonly int[] TeamNumbers = { 9, 16, 1, 30, 7, 27, 4, 81, 23, 55, 14, 18, 10, 43, 5, 87, 31, 50, 6, 37, 11, 77 };
    static readonly float[] TeamMatte = { 1f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f }; // Tavrin: matte paint
    static readonly int[] lastNum = new int[16], teamCount = new int[16];
    static int numFrame = -1;

    // the stickers of a car with this livery: (sponsor cells), (team-name cell, badge, number, matte). `far`: the far
    // model of a rival, which takes the number its near model (set up just before it) got
    public static void For(Livery l, bool far, out Vector4 a, out Vector4 b)
    {
        a = NoneA; b = NoneB;
        if (!ready || string.IsNullOrEmpty(l.name)) return;
        int t = -1;
        for (int i = 0; i < Livery.Teams.Length; i++) if (Livery.Teams[i].name == l.name) { t = i; break; }
        if (t >= 0 && t * 4 + 3 < TeamSponsors.Length)
        {
            if (Time.frameCount != numFrame) { numFrame = Time.frameCount; System.Array.Clear(teamCount, 0, teamCount.Length); } // (a grid is set up in one frame)
            int k = t % 16;
            if (!far) { lastNum[k] = TeamNumbers[(2 * t + (teamCount[k]++ & 1)) % TeamNumbers.Length]; }
            else if (lastNum[k] == 0) lastNum[k] = TeamNumbers[(2 * t) % TeamNumbers.Length];
            a = new Vector4(TeamSponsors[t * 4], TeamSponsors[t * 4 + 1], TeamSponsors[t * 4 + 2], TeamSponsors[t * 4 + 3]);
            b = new Vector4(32 + t, t, lastNum[k], t < TeamMatte.Length ? TeamMatte[t] : 0f);
            return;
        }
        bool player = false;
        for (int i = 0; i < Livery.Player.Length; i++) if (Livery.Player[i].name == l.name) { player = true; break; }
        if (player)
        {
            a = new Vector4(PlayerSponsors[0], PlayerSponsors[1], PlayerSponsors[2], PlayerSponsors[3]);
            // the team-name places carry his team's name (PlayerTeam.cs), or the title sponsor while it has none
            b = new Vector4(nameOn ? NameCell : PlayerSponsors[0], 11, Mathf.Clamp(MenuProfile.Num, 0, 99), PlayerTeam.Matte && l.name == Livery.CustomName ? 1f : 0f);
            return;
        }
        if (l.name.StartsWith("Team "))
        {
            // a team beyond the table: sponsors only, no badge
            int h = 0; foreach (char ch in l.name) h = h * 31 + ch; h &= 0x7fffffff;
            int s = (h % 11) * 4;
            a = new Vector4(TeamSponsors[s], TeamSponsors[s + 1], TeamSponsors[s + 2], TeamSponsors[s + 3]);
            b = new Vector4(TeamSponsors[s], -1, 2 + h % 98, 0f);
        }
    }
}
