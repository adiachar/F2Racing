// CarModelFlap.cs — the rear wing opens on the straights (2026 active aero "straight mode", FormulaCar.aeroX), on the
// player's car and on every rival, near and far. Nothing is added to the draw: the moving vertices carry a tag in UV0.x
// (1 = the top flap, 2 = the middle flap, 3 = a pylon between them; made once per mesh at load, cached with the mesh)
// and CarPaint's vertex shader turns each flap about its own trailing edge by the car's opening (plain _Flap on the
// player's materials, _GhostV.y on a merged rival's instanced block). Fully open, both flaps turn just past flat (top
// ~38 -> ~-6 deg, middle ~24 -> ~-4 deg) and rise (top 4 cm, middle 6.5 cm): they stack up under the endplate tops and
// leave one big open slot over the main plane, clear from behind (Dec 2026, Adi: "much wider"; before, the flaps lay
// flat where they were and the two slots between them stayed thin). Physics untouched: aeroX is only read.
//
// Which vertices: the imported model's rear wing (car, car_lod, car_far: same frame, model units) is three elements
// (main plane, middle flap, top flap) plus small parts on them (end fittings, the brackets between them, stickers). Each
// connected piece of the wing goes with the element its vertices lie nearest on average (the elements' centre-section
// chords below, side view): the top or middle flap within 5 cm turns with it, anything else (the main plane, the
// endplates and their lights, a piece taller than 9 cm or reaching behind the top flap) stays put. A bracket between
// two elements goes with the one it mostly sits on, so nothing is left standing in the open slots; the pylons between
// the middle and top flap (reaching more than 1.5 cm under the top flap's leading edge, tag 3) stretch across the
// opening slot, feet on the middle flap and heads on the top one, rather than swinging forward out of its leading edge
// as teeth.
using System.Collections.Generic;
using UnityEngine;

public partial class CarModel
{
    // the wing's elements at rest, centre section, side view (model units: z, y; leading edge, trailing edge). The hinges
    // are in CarPaint.shader's FlapOpen: the top flap's trailing edge (z -1.955, y 0.905), the middle flap's (-1.917, 0.845)
    static readonly Vector2 TopLe = new Vector2(-1.884f, 0.850f), TopTe = new Vector2(-1.959f, 0.909f);
    static readonly Vector2 MidLe = new Vector2(-1.789f, 0.787f), MidTe = new Vector2(-1.920f, 0.847f);
    static readonly Vector2 MainLe = new Vector2(-1.710f, 0.740f), MainTe = new Vector2(-1.903f, 0.779f);
    static float SegDist(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
        return (a + ab * t - p).magnitude;
    }
    static readonly int FlapId = Shader.PropertyToID("_Flap");

    // how far the flaps turn fully open (radians about their trailing edges) and lift (model units): CarPaint's
    // _F2FlapOpen, set once at boot (DebugShots flapt= / flapm= / flaplift= / flapmlift= try others in screenshots)
    public static float OpenTop = 0.768f, OpenMid = 0.489f, OpenLift = 0.04f, OpenMidLift = 0.065f; // 44 deg, 28 deg, 4 cm, 6.5 cm
    public static void SetFlapOpen() { Shader.SetGlobalVector("_F2FlapOpen", new Vector4(OpenTop, OpenMid, OpenLift, OpenMidLift)); }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void FlapOpenBoot() { SetFlapOpen(); }
    Material[] flapMats;   // the player's / twin-paint rival's materials that carry flap vertices
    float flapShown = -1f, ghostX;

    // UV0 with x = 1 on the top flap's vertices, 2 on the middle flap's, 3 on the pylons between them; null when the mesh has none (most parts)
    static Vector2[] FlapUV(Vector3[] pos, int[] idx)
    {
        if (pos == null || idx == null || pos.Length == 0) return null;
        int nv = pos.Length;
        var weld = new Dictionary<long, int>();
        var wid = new int[nv];
        bool any = false;
        for (int i = 0; i < nv; i++)
        {
            var p = pos[i];
            if (p.z > -1.70f || p.y < 0.60f || Mathf.Abs(p.x) > 0.56f) { wid[i] = -1; continue; }
            any = true;
            long k = ((long)Mathf.RoundToInt(p.x * 10000f) + 20000) * 40000L * 40000L + ((long)Mathf.RoundToInt(p.y * 10000f) + 20000) * 40000L + ((long)Mathf.RoundToInt(p.z * 10000f) + 30000);
            if (!weld.TryGetValue(k, out int w)) { w = weld.Count; weld[k] = w; }
            wid[i] = w;
        }
        if (!any) return null;
        int nw = weld.Count;
        var par = new int[nw]; for (int i = 0; i < nw; i++) par[i] = i;
        int Find(int a) { while (par[a] != a) { par[a] = par[par[a]]; a = par[a]; } return a; }
        for (int t = 0; t + 2 < idx.Length; t += 3)
        {
            int a = wid[idx[t]], b = wid[idx[t + 1]], c = wid[idx[t + 2]];
            if (a < 0 || b < 0 || c < 0) continue;
            int ra = Find(a); par[Find(b)] = ra; par[Find(c)] = ra;
        }
        var mn = new Vector3[nw]; var mx = new Vector3[nw];
        var dTop = new float[nw]; var dMid = new float[nw]; var dMain = new float[nw]; var cnt = new int[nw];
        for (int i = 0; i < nw; i++) { mn[i] = Vector3.one * 1e9f; mx[i] = -Vector3.one * 1e9f; }
        for (int i = 0; i < nv; i++)
        {
            if (wid[i] < 0) continue;
            int r = Find(wid[i]); mn[r] = Vector3.Min(mn[r], pos[i]); mx[r] = Vector3.Max(mx[r], pos[i]);
            var zy = new Vector2(pos[i].z, pos[i].y); // (every copy of a welded vertex counts: a plain average)
            dTop[r] += SegDist(zy, TopLe, TopTe); dMid[r] += SegDist(zy, MidLe, MidTe); dMain[r] += SegDist(zy, MainLe, MainTe); cnt[r]++;
        }
        var tag = new float[nw]; bool found = false;
        for (int r = 0; r < nw; r++)
        {
            if (par[r] != r || cnt[r] == 0) continue;
            if (mn[r].z < -1.975f || mx[r].y - mn[r].y > 0.09f) continue; // the endplates, their lights, anything behind the top flap
            float dt = dTop[r] / cnt[r], dm = dMid[r] / cnt[r], d = Mathf.Min(dt, dm);
            if (d >= 0.05f || d >= dMain[r] / cnt[r]) continue;            // the main plane, or nowhere near a flap
            tag[r] = dt <= dm ? 1f : 2f; found = true;
            // a pylon under the top flap: its lowest point well below the flap's chord line (extended) at its front end
            float chordY = TopLe.y + (TopTe.y - TopLe.y) * (mx[r].z - TopLe.x) / (TopTe.x - TopLe.x);
            if (tag[r] == 1f && mn[r].y < chordY - 0.015f) tag[r] = 3f;
        }
        if (!found) return null;
        var uv = new Vector2[nv];
        for (int i = 0; i < nv; i++) if (wid[i] >= 0) uv[i].x = tag[Find(wid[i])];
        return uv;
    }

    static Material[] AddMat(Material[] a, Material m) { var b = new Material[a.Length + 1]; a.CopyTo(b, 0); b[a.Length] = m; return b; }

    // once a frame from Feed: the wing's opening (0 closed .. 1 open), sent only when it changes by a step
    public static float ShotFlap = -1f; // DebugShots flap=: >= 0 overrides every car's opening (screenshots: physics frozen)
    void FeedFlap(float x)
    {
        if (ShotFlap >= 0f) x = ShotFlap;
        float q = Mathf.Round(Mathf.Clamp01(x) * 16f) / 16f;
        if (q == flapShown) return;
        flapShown = q;
        if (merged) { if (mpb != null) { mpb.SetVector(GhostVId, new Vector4(ghostX, q, Mathf.Max(grimeShown, 0f), 0f)); mpbDirty = true; } return; }
        if (flapMats == null) return;
        for (int i = 0; i < flapMats.Length; i++) if (flapMats[i] != null) flapMats[i].SetFloat(FlapId, q);
    }
}
