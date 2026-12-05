// CarModelFlap.cs — the rear wing opens on the straights (2026 active aero "straight mode", FormulaCar.aeroX), on the
// player's car and on every rival, near and far. Nothing is added to the draw: the flap's vertices carry a tag in UV0.x
// (1 = upper flap, made once per mesh at load, cached with the mesh) and CarPaint's vertex shader turns them about the
// flap's trailing edge by the car's opening (plain _Flap on the player's materials, _GhostV.y on a merged rival's
// instanced block). Physics untouched: aeroX is only read.
//
// Which vertices: the imported model's rear wing (car, car_lod, car_far: same frame, model units) has its upper flap as
// its own connected pieces: one full-width element (y > 0.835, centre behind z -1.88) plus small parts on it (end caps,
// stickers: narrow, centre behind z -1.905 and above y 0.865). The main plane (lower, further forward), the actuator
// pods and the endplates do not pass those tests and stay put.
using System.Collections.Generic;
using UnityEngine;

public partial class CarModel
{
    // hinge (model units, as CarPaint.shader's FlapOpen): the flap's trailing edge, across the car
    public const float FlapHingeY = 0.905f, FlapHingeZ = -1.955f;
    static readonly int FlapId = Shader.PropertyToID("_Flap");
    Material[] flapMats;   // the player's / twin-paint rival's materials that carry flap vertices
    float flapShown = -1f, ghostX;

    // UV0 with x = 1 on the rear-wing flap's vertices; null when the mesh has none (most parts)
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
        for (int i = 0; i < nw; i++) { mn[i] = Vector3.one * 1e9f; mx[i] = -Vector3.one * 1e9f; }
        for (int i = 0; i < nv; i++)
        {
            if (wid[i] < 0) continue;
            int r = Find(wid[i]); mn[r] = Vector3.Min(mn[r], pos[i]); mx[r] = Vector3.Max(mx[r], pos[i]);
        }
        var flap = new bool[nw]; bool found = false;
        for (int r = 0; r < nw; r++)
        {
            if (par[r] != r) continue;
            float xs = mx[r].x - mn[r].x, cz = (mn[r].z + mx[r].z) * 0.5f, cy = (mn[r].y + mx[r].y) * 0.5f;
            bool element = xs > 0.6f && mn[r].y > 0.835f && cz < -1.88f;
            bool onFlap = xs < 0.1f && cz < -1.905f && cy > 0.865f;
            if (element || onFlap) { flap[r] = true; found = true; }
        }
        if (!found) return null;
        var uv = new Vector2[nv];
        for (int i = 0; i < nv; i++) if (wid[i] >= 0 && flap[Find(wid[i])]) uv[i].x = 1f;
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
        if (merged) { if (mpb != null) { mpb.SetVector(GhostVId, new Vector4(ghostX, q, 0f, 0f)); mpbDirty = true; } return; }
        if (flapMats == null) return;
        for (int i = 0; i < flapMats.Length; i++) if (flapMats[i] != null) flapMats[i].SetFloat(FlapId, q);
    }
}
