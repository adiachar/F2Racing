// DriverWave.cs — the player's driver waving to the crowd from the cockpit on the cool-down lap (PostRace.cs calls it
// only after a WIN; Adi: "the driver waves only if he wins").
// Adi: the old wave's arm went out through the halo and the cockpit side, with the wheel-grip fist twisted on top. The
// car leaves no room beside the helmet: the rim's inner edge is at |x| 0.15 m and the halo hoop at |x| 0.27 m only ~8 cm
// above the rim, so no arm fits under the hoop. The arm now comes up through the cockpit opening in front of the
// helmet (elbow at chin height inside the rim), the forearm up past the hoop and an OPEN glove above it, palm to the
// front, waving side to side in the frontal plane with the hand a little behind the forearm. On the way up the elbow
// stays low and inward and the hand points up (clear of the rim and the halo's front); the fist opens as it leaves
// the wheel (DriverModel's fist is the grip itself: the hand bone is scaled to zero while the open glove shows, as
// DriverModel hides the head). Path and numbers checked against car.bytes by Tools/Anim/wave_preview.py (clearance
// per frame, preview GIF); keep the two in step.
// Everything in the driver frame (DriverModel's root: metres, x right, y up, z forward). Apply runs after DriverModel's
// own pose each frame (the hands on the wheel) and blends from it by w; Apply(.., 0, ..) gives the arm back.
// Cost: one ~0.6k-triangle glove mesh built once (shared), one renderer (the driver's own material) only while waving;
// nothing in a race. No allocation per frame. With the pack arms (DriverArms) the open glove is the pack's own right
// glove (~1.8k triangles, read with the arms; People2Hero and the arms' palette), so the red glove on the wheel opens
// into the same red glove.
using System.Collections.Generic;
using UnityEngine;

public sealed class DriverWave
{
    // the raised arm (driver frame, m): elbow, forearm direction at mid swing (~20 deg out), the waypoints on the way up
    static readonly Vector3 EUp = new Vector3(0.095f, 0.79f, 0.465f), FUp = new Vector3(0.36f, 1f, -0.02f).normalized;
    static readonly Vector3 EMid = new Vector3(0.12f, 0.52f, 0.44f), WMid = new Vector3(0.02f, 0.66f, 0.45f);
    const float LU = 0.29f, LF = 0.265f;              // DriverGeo's upper arm and forearm
    const float Swing = 20f, Hz = 1.7f, Flap = 14f;   // forearm +- deg, waves per second, the hand's lag +- deg
    const float OpenAt = 0.1f;                        // w where the fist opens (just off the wheel, low in the cockpit)

    CarModel forModel; Transform root, upper, fore, hand, glove; Material mat; bool open;
    Material packMat; MaterialPropertyBlock packBlock; // the pack arms' glove (DriverModel.ArmsMaterial): null with the built arms
    static Mesh gloveMesh;

    // w: 0 = DriverModel's own pose (hands on the wheel) .. 1 = waving; t: s (the wave's clock)
    public void Apply(CarModel m, float w, float t)
    {
        if (m != forModel) Bind(m);
        if (upper == null || fore == null || hand == null) return;
        if (w <= 0.001f) { Open(false); return; }
        Vector3 s = upper.localPosition, e0 = fore.localPosition, h0 = hand.localPosition;
        Quaternion qU0 = upper.localRotation, qF0 = fore.localRotation, qH0 = hand.localRotation;
        float u = Smooth(w), k = Smooth((w - 0.7f) / 0.3f);
        float ang = 2f * Mathf.PI * Hz * t, ph = Mathf.Sin(ang) * k, ph2 = Mathf.Sin(ang - 0.9f) * k;
        Vector3 d2 = Quaternion.AngleAxis(Swing * ph, Vector3.forward) * FUp;
        Vector3 eu = EUp + new Vector3(0.012f * ph, 0f, 0f), hu = eu + d2 * LF;
        Vector3 et = Bez(e0, EMid, eu, u), ht = Bez(h0, WMid, hu, u);
        Vector3 du = (et - s).normalized, e = s + du * LU;
        Vector3 fd = (ht - e).normalized, h = e + fd * LF;
        // bones: each swung from its wheel pose onto the new direction, then rolled towards the raised arm's (the
        // back of the arm and hand to the rear: palm to the front)
        Vector3 du0 = e0 - s, fd0 = h0 - e0;
        upper.localRotation = Quaternion.Slerp(Quaternion.FromToRotation(du0, du) * qU0, Quaternion.LookRotation(du, Vector3.back), u);
        Quaternion swingF = Quaternion.FromToRotation(fd0, fd);
        fore.SetLocalPositionAndRotation(e, Quaternion.Slerp(swingF * qF0, Quaternion.LookRotation(fd, Vector3.back), u));
        hand.SetLocalPositionAndRotation(h, swingF * qH0);
        Open(w >= OpenAt);
        if (open)
        {
            // the open hand: fingers on along the forearm (pointing up on the way up), the palm to the front
            Vector3 hd = (fd + Vector3.up * (1f - Smooth((w - 0.55f) / 0.4f))).normalized;
            glove.SetLocalPositionAndRotation(h, Quaternion.LookRotation(hd, Vector3.back) * Quaternion.AngleAxis(Flap * ph2, Vector3.up));
        }
    }

    // the arm given back for good (PostRace.Finish): the fist shown again, the glove's object gone
    public void Release()
    {
        Open(false);
        if (glove != null) Object.Destroy(glove.gameObject);
        glove = null; forModel = null; root = upper = fore = hand = null; mat = null; packMat = null; packBlock = null;
    }

    void Bind(CarModel m)
    {
        Release(); forModel = m;
        if (m == null) return;
        var dm = m.GetComponentInChildren<DriverModel>(true); if (dm == null) return;
        root = dm.transform;
        upper = root.Find("UpperArmR"); fore = root.Find("ForearmR"); hand = root.Find("HandR");
        var smr = dm.GetComponent<SkinnedMeshRenderer>(); mat = smr != null ? smr.sharedMaterial : null;
        if (DriverModel.WaveGlove != null) { packMat = dm.ArmsMaterial; packBlock = dm.ArmsBlock; }
    }

    void Open(bool on)
    {
        if (on == open) return;
        if (on && (mat == null || root == null)) return;
        open = on;
        if (hand != null) hand.localScale = on ? Vector3.zero : Vector3.one;
        if (on && glove == null)
        {
            var go = new GameObject("WaveGlove"); go.layer = root.gameObject.layer;
            glove = go.transform; glove.SetParent(root, false);
            // the pack arms' open glove (the same red glove as on the wheel, People2Hero), else the built one
            bool pack = packMat != null && packBlock != null;
            go.AddComponent<MeshFilter>().sharedMesh = pack ? DriverModel.WaveGlove : GloveMesh();
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = pack ? packMat : mat;
            if (pack) mr.SetPropertyBlock(packBlock);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
            mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        }
        if (glove != null) glove.gameObject.SetActive(on);
    }

    static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
    static Vector3 Bez(Vector3 a, Vector3 b, Vector3 c, float u) { float r = 1f - u; return a * (r * r) + b * (2f * r * u) + c * (u * u); }

    // ---------------------------------------------------------------- the open glove (right hand), built once
    // Own frame: z = the fingers, y = the back of the hand, the thumb on -x, the wrist at 0. The race glove's dark grey
    // fabric (DriverGeo.IdGlove) with the team-colour cuff band (IdGloveAcc), as the fist's; CarPaint's merged path.
    static Mesh GloveMesh()
    {
        if (gloveMesh != null) return gloveMesh;
        var v = new List<Vector3>(); var t = new List<int>(); var c = new List<Color32>();
        // gauntlet cuff (the band on its middle ring) and the palm
        Tube(v, t, c, new[] { new Vector3(0, 0, -0.045f), new Vector3(0, 0, -0.022f), new Vector3(0, 0, -0.01f), new Vector3(0, 0, 0.005f) },
             new[] { 0.043f, 0.042f, 0.04f, 0.034f }, new[] { 0.04f, 0.039f, 0.036f, 0.028f }, 10, r => r == 1 ? DriverGeo.IdGloveAcc : DriverGeo.IdGlove);
        Tube(v, t, c, new[] { new Vector3(0, 0, 0f), new Vector3(0, 0, 0.03f), new Vector3(0, 0, 0.07f), new Vector3(0, 0, 0.095f) },
             new[] { 0.036f, 0.043f, 0.045f, 0.043f }, new[] { 0.016f, 0.017f, 0.015f, 0.012f }, 10, r => DriverGeo.IdGlove);
        // four fingers, little .. index (+x .. -x), a little fanned and curled towards the palm
        float[] fx = { 0.031f, 0.012f, -0.008f, -0.027f }, fl = { 0.06f, 0.075f, 0.08f, 0.074f };
        float[] fr = { 0.0105f, 0.0095f, 0.0085f };
        for (int i = 0; i < 4; i++)
        {
            float fan = fx[i] * 160f * Mathf.Deg2Rad;
            var d = new Vector3(Mathf.Sin(fan), 0f, Mathf.Cos(fan));
            var p0 = new Vector3(fx[i], 0f, 0.092f);
            Tube(v, t, c, new[] { p0, p0 + d * (fl[i] * 0.5f) + new Vector3(0, -0.006f, 0), p0 + d * fl[i] + new Vector3(0, -0.02f, 0) }, fr, fr, 6, r => DriverGeo.IdGlove);
        }
        // the thumb: from the heel of the palm on the -x side, out and up, a little in front of the palm
        float[] tr = { 0.013f, 0.012f, 0.0105f };
        Tube(v, t, c, new[] { new Vector3(-0.03f, -0.006f, 0.02f), new Vector3(-0.058f, -0.012f, 0.05f), new Vector3(-0.07f, -0.016f, 0.083f) }, tr, tr, 6, r => DriverGeo.IdGlove);
        var m = new Mesh { name = "WaveGlove", hideFlags = HideFlags.DontUnloadUnusedAsset };
        m.SetVertices(v); m.SetColors(c); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds(); m.UploadMeshData(true);
        gloveMesh = m;
        return m;
    }

    // a closed tube along path (elliptic rings: rx across, ry along y), faces wound outwards (Unity: cross(b-a, c-a)
    // points to the side the face is seen from), both ends capped; id per ring
    static void Tube(List<Vector3> v, List<int> t, List<Color32> c, Vector3[] path, float[] rx, float[] ry, int cols, System.Func<int, byte> id)
    {
        int n = path.Length, b0 = v.Count;
        for (int r = 0; r < n; r++)
        {
            Vector3 d = (path[Mathf.Min(r + 1, n - 1)] - path[Mathf.Max(r - 1, 0)]).normalized;
            Vector3 x = Vector3.Cross(Vector3.up, d).normalized, y = Vector3.Cross(d, x);
            byte k = id(r);
            for (int j = 0; j < cols; j++)
            {
                float a = j * (2f * Mathf.PI / cols);
                v.Add(path[r] + x * (rx[r] * Mathf.Cos(a)) + y * (ry[r] * Mathf.Sin(a)));
                c.Add(new Color32(235, 0, 0, k));
            }
        }
        for (int r = 0; r < n - 1; r++)
            for (int j = 0; j < cols; j++)
            {
                int a = b0 + r * cols + j, b = b0 + r * cols + (j + 1) % cols;
                Quad(v, t, a, b, b + cols, a + cols, (path[r] + path[r + 1]) * 0.5f);
            }
        for (int end = 0; end < 2; end++)
        {
            int r = end == 0 ? 0 : n - 1, ci = v.Count;
            v.Add(path[r]); c.Add(new Color32(235, 0, 0, id(Mathf.Max(0, r - 1))));
            Vector3 outDir = end == 0 ? path[0] - path[1] : path[n - 1] - path[n - 2];
            for (int j = 0; j < cols; j++)
            {
                int a = b0 + r * cols + j, b = b0 + r * cols + (j + 1) % cols;
                Tri(v, t, ci, a, b, path[r] - outDir);
            }
        }
    }
    static void Quad(List<Vector3> v, List<int> t, int a, int b, int cc, int d, Vector3 inside) { Tri(v, t, a, b, cc, inside); Tri(v, t, a, cc, d, inside); }
    static void Tri(List<Vector3> v, List<int> t, int a, int b, int cc, Vector3 inside)
    {
        Vector3 n = Vector3.Cross(v[b] - v[a], v[cc] - v[a]);
        if (Vector3.Dot(n, (v[a] + v[b] + v[cc]) / 3f - inside) >= 0f) { t.Add(a); t.Add(b); t.Add(cc); }
        else { t.Add(a); t.Add(cc); t.Add(b); }
    }
}
