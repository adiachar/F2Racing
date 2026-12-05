// CarCockpitTrim.cs — another part of CarModel (see CarModel.cs). Drawing only: nothing here touches the physics.
//
// In the cockpit view the camera sits at the driver's eyes (body z = +0.30, a few cm either way with the seat setting)
// and looks forward. Everything of the car that lies wholly behind the plane z = 0 (the rear 40%: engine cover, gearbox
// and rear bodywork, diffuser, rear wing, rear light) is behind the camera plane too, and with a field of view under
// ~100 degrees plus the small head yaw it can never be in frame. Those triangles were still binned and shaded every
// frame (Mali bins every triangle of a draw): ~70k of the full car's ~190k drawn triangles.
// While the cockpit view is on (and not LOOK BACK, which turns the camera round), each big body part gets a copy of its
// mesh without the triangles that are entirely behind z = 0 (built once per source mesh, cached, shared); a part left
// with no triangle is switched off (forceRenderingOff). The wheels, steering wheel, halo and driver are never touched,
// nor are triangles that cross the plane. Back to the full meshes in every other view.
// Dec 2026 (Cars lane): on top of the plane, only what the eye can ever see is drawn (car_cockpit_keep.bytes, baked by
// Tools/CarMesh/bake_cockpit_keep.py: rays from a box round the eye covering the seat settings, head movement and the
// body's pitch / roll; each seen triangle's neighbours kept too; 0 of 13.7M checked pixels from new eyes differ in
// practice). While the self-shadow map is on (UltraShadow: High / Ultra with Shadows on), the triangles that can throw a
// shadow onto something seen stay too, since that map draws these same renderers as casters. And the rear wheels (tyre,
// rim, upright, face: ~16k triangles, wholly behind the plane) are switched off, except while the live mirrors run
// (Ultra), which show them. Body triangles drawn in the cockpit: 42.8k -> 29.3k (38.0k with the shadow casters).
using System.Collections.Generic;
using UnityEngine;

public partial class CarModel
{
    const float TrimZ = 0f; // body frame (model units): the eye is at +0.30 (seat setting +-0.10), so 20+ cm of margin
    struct TrimItem { public MeshFilter mf; public Renderer r; public Mesh full, trimmed, trimmedCast; public bool madeView, madeCast; } // the two trimmed copies are made on first use
    TrimItem[] trimItems; Renderer[] trimRear; int trimState; // 0 off; 1 on, | 2 the self-shadow casters kept, | 4 rear wheels kept (live mirrors)
    static readonly Dictionary<Mesh, Mesh>[] trimCache = { new Dictionary<Mesh, Mesh>(), new Dictionary<Mesh, Mesh>() }; // [casters]; value null = nothing of the mesh is drawn

    // car_cockpit_keep.bytes (see the header): per body mesh as the game makes it (by GameObject name: "carbon", the wing
    // pieces "carbon_dmg1" ..), its triangle count and two bit sets per triangle (SEEN, CAST). Missing, or a mesh whose
    // triangle count no longer matches: the plane alone, as before.
    struct KeepBits { public int count; public byte[] seen, cast; }
    static Dictionary<string, KeepBits> keepBits; static bool keepTried;
    public static bool CockpitKeepOff; // screenshots only (DebugShots ckeep=0): the plane alone and the rear wheels drawn, as before (A/B)
    static void LoadKeep()
    {
        keepTried = true;
        if (CockpitKeepOff) return;
        var ta = Resources.Load<TextAsset>("Car/car_cockpit_keep"); if (ta == null) return;
        var d = ta.bytes; Resources.UnloadAsset(ta);
        if (d.Length < 8 || d[0] != 'F' || d[1] != '2' || d[2] != 'C' || d[3] != '1') return;
        int o = 4, n = System.BitConverter.ToInt32(d, o); o += 4;
        var map = new Dictionary<string, KeepBits>();
        for (int p = 0; p < n; p++)
        {
            if (o + 4 > d.Length) return;
            int len = System.BitConverter.ToInt32(d, o); o += 4;
            if (len < 0 || o + len + 4 > d.Length) return;
            string name = System.Text.Encoding.UTF8.GetString(d, o, len); o += len;
            int cnt = System.BitConverter.ToInt32(d, o); o += 4; int nb = (cnt + 7) / 8;
            if (cnt < 0 || o + 2 * nb > d.Length) return;
            var kb = new KeepBits { count = cnt, seen = new byte[nb], cast = new byte[nb] };
            System.Array.Copy(d, o, kb.seen, 0, nb); o += nb; System.Array.Copy(d, o, kb.cast, 0, nb); o += nb;
            map[name] = kb;
        }
        keepBits = map;
    }

    // the camera is at the driver's eyes: within ~35 cm of (0, 0.76, 0.30) in the car's frame (seat setting, head movement)
    public static bool AtCockpitEye(Transform car, Vector3 camPos)
    {
        Vector3 p = car.InverseTransformPoint(camPos);
        return Mathf.Abs(p.x) < 0.35f && p.y > 0.4f && p.y < 1.1f && p.z > 0.05f && p.z < 0.65f;
    }

    // once a frame is fine: it returns at once unless the state changes
    public void CockpitTrim(bool on)
    {
        if (rival || Res != "Car/car") return;
        int state = on ? 1 | (UltraShadow.Enabled ? 2 : 0) | (UltraLook.Live ? 4 : 0) : 0;
        if (state == trimState) return;
        if (trimItems == null)
        {
            if (!on) return;
            if (!keepTried) LoadKeep();
            var list = new List<TrimItem>();
            foreach (var mf in body.GetComponentsInChildren<MeshFilter>(true))
            {
                string n = mf.name;
                if (n.StartsWith("steer_") || n.StartsWith("halo_") || n.StartsWith("wheel_") || n == "CockpitTub" || n == "ContactShadow" || n == "Helmet") continue;
                var m = mf.sharedMesh; var r = mf.GetComponent<Renderer>();
                if (m == null || r == null || !m.isReadable || m.subMeshCount != 1 || m.vertexCount < 300) continue;
                list.Add(new TrimItem { mf = mf, r = r, full = m });
            }
            trimItems = list.ToArray();
            // the rear wheels: everything under their pivots (they hang off the root, not the body)
            var rl = new List<Renderer>();
            for (int k = 0; k < 2; k++) if (rearSpin[k] != null && rearSpin[k].parent != null) rl.AddRange(rearSpin[k].parent.GetComponentsInChildren<Renderer>(true));
            trimRear = rl.ToArray();
        }
        trimState = state;
        bool casters = (state & 2) != 0, rearOff = on && (state & 4) == 0 && !CockpitKeepOff;
        for (int i = 0; i < trimItems.Length; i++)
        {
            if (trimItems[i].mf == null) continue;
            if (on && casters && !trimItems[i].madeCast) { trimItems[i].trimmedCast = Trimmed(trimItems[i].full, trimItems[i].mf.name, true); trimItems[i].madeCast = true; }
            if (on && !casters && !trimItems[i].madeView) { trimItems[i].trimmed = Trimmed(trimItems[i].full, trimItems[i].mf.name, false); trimItems[i].madeView = true; }
            var it = trimItems[i];
            if (on)
            {
                var t = casters ? it.trimmedCast : it.trimmed;
                if (t == null) it.r.forceRenderingOff = true;
                else { it.r.forceRenderingOff = false; it.mf.sharedMesh = t; }
            }
            else { it.r.forceRenderingOff = false; it.mf.sharedMesh = it.full; }
        }
        for (int i = 0; i < trimRear.Length; i++) if (trimRear[i] != null) trimRear[i].forceRenderingOff = rearOff;
    }

    // `m` (body part `part`) without the triangles whose three vertices are all behind the plane, nor (car_cockpit_keep)
    // those the eye never sees (`casters`: unless they can shadow something it sees); the same mesh when none goes
    static Mesh Trimmed(Mesh m, string part, bool casters)
    {
        var cache = trimCache[casters ? 1 : 0];
        if (cache.TryGetValue(m, out var t)) return t;
        var v = m.vertices; var n = m.normals; var col = m.colors32; var tri = m.triangles; var uv = m.uv;
        int nt = tri.Length / 3;
        KeepBits kb = default; bool bits = keepBits != null && keepBits.TryGetValue(part, out kb) && kb.count > 0 && (nt == kb.count || nt == 2 * kb.count); // (2x: twins appended)
        if (keepBits != null && !bits) Debug.LogWarning("CockpitTrim: car_cockpit_keep.bytes does not match " + part + " (re-run Tools/CarMesh/bake_cockpit_keep.py): plane only");
        var keep = new List<int>(nt);
        for (int k = 0; k < tri.Length; k += 3)
        {
            if (v[tri[k]].z < TrimZ && v[tri[k + 1]].z < TrimZ && v[tri[k + 2]].z < TrimZ) continue;
            if (bits)
            {
                int f = (k / 3) % kb.count, b = f >> 3, bit = 1 << (f & 7);
                if ((kb.seen[b] & bit) == 0 && !(casters && (kb.cast[b] & bit) != 0)) continue;
            }
            keep.Add(k);
        }
        if (keep.Count == nt) t = m;
        else if (keep.Count == 0) t = null;
        else t = SubMesh(v, n, col, tri, keep, uv); // (uv: the rear-wing flap tag)
        cache[m] = t;
        return t;
    }
}
