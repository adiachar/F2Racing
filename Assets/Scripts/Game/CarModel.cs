// CarModel.cs — formula car built from code: lofted (smooth, shaped) bodywork, layered wings, halo,
// suspension arms, proper tyres and rims, driver helmet. Forward = +z, right = +x, origin at CG on the ground.
// Dimensions follow the F2 car (length ~5.2 m, width 1.9 m, wheelbase 3.135 m).
// Draw calls are kept low: every part sharing a material is merged into one mesh.
using System.Collections.Generic;
using UnityEngine;

public partial class CarModel : MonoBehaviour
{
    public Transform body;
    public GameObject cockpitFloor;
    public GameObject haloPillar, haloHoop; // the halo's centre pillar and top hoop (own parts of the full car); GameManager hides both in the cockpit view only when "Halo in cockpit" is Hide
    Transform steerWheel; float steerPitch;
    // turn the steering wheel in the cockpit: steer -1..1 (+ = right), about a third of a turn each way
    public void SetSteer(float steer) { if (steerWheel != null) steerWheel.localRotation = Quaternion.Euler(steerPitch, 0, -steer * 120f); }
    // the same, by the wheel's real angle in degrees (+ = turned left); used by DriverFeel with the real steering ratio
    public void SetSteerDeg(float deg) { if (steerWheel != null) steerWheel.localRotation = Quaternion.Euler(steerPitch, 0, deg); }
    public Transform SteerWheel => steerWheel; // null on the code-built fallback car (it has no steering wheel)
    // the player's wheel (SteeringWheel.cs: display, shift LEDs, paddles); null on rivals, the fallback car, or without its shader
    public SteeringWheel WheelRig { get; private set; }
    public Transform[] frontPivots = new Transform[2], frontSpin = new Transform[2], rearSpin = new Transform[2];
    public Transform helmet; // GameManager hides it in the cockpit view (with a driver: a stand-in that hides the driver's head)
    DriverModel driver;      // the player's driver (DriverModel.cs); rivals have theirs merged into the body mesh
    // pose the player's driver: hands on the steering wheel as it is turned now, head from DriverFeel.Head. Call after the
    // wheel is turned for the frame (the driver poses itself late in the frame when nobody calls this).
    public void PoseDriver(DriverFeel f) { if (driver != null && f != null) driver.Pose(f.headPitch, f.headYaw, f.headRoll); }

    // ------------------------------------------------------------------ mesh building helpers
    class MeshBuf
    {
        public readonly List<Vector3> v = new List<Vector3>(); public readonly List<Vector3> n = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>(); public readonly List<int> t = new List<int>();
        public void Add(Mesh m, Matrix4x4 xf)
        {
            int o = v.Count; var nm = xf.inverse.transpose;
            foreach (var p in m.vertices) v.Add(xf.MultiplyPoint3x4(p));
            foreach (var q in m.normals) n.Add(nm.MultiplyVector(q).normalized);
            var u = m.uv; for (int i = 0; i < m.vertexCount; i++) uv.Add(i < u.Length ? u[i] : Vector2.zero);
            foreach (var i in m.triangles) t.Add(o + i);
        }
        public Mesh Build()
        {
            var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateBounds();
            return m;
        }
    }

    // Section of a lofted body: z = position along the car, w = half width, y0/y1 = bottom/top, r = roundness (2 = ellipse, 6 = boxy)
    struct Sec { public float z, w, y0, y1, r; public Sec(float z, float w, float y0, float y1, float r = 3.5f) { this.z = z; this.w = w; this.y0 = y0; this.y1 = y1; this.r = r; } }

    // Smooth tube through the sections (superellipse cross-sections), capped at both ends.
    static Mesh Loft(Sec[] s, float xOffset = 0, int ring = 20)
    {
        var v = new List<Vector3>(); var tri = new List<int>();
        for (int i = 0; i < s.Length; i++)
        {
            float cx = xOffset, cy = (s[i].y0 + s[i].y1) / 2, hh = (s[i].y1 - s[i].y0) / 2, e = 2f / s[i].r;
            for (int k = 0; k < ring; k++)
            {
                float a = k * Mathf.PI * 2 / ring, c = Mathf.Cos(a), sn = Mathf.Sin(a);
                v.Add(new Vector3(cx + s[i].w * Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), e), cy + hh * Mathf.Sign(sn) * Mathf.Pow(Mathf.Abs(sn), e), s[i].z));
            }
        }
        for (int i = 0; i < s.Length - 1; i++)
            for (int k = 0; k < ring; k++)
            {
                int a = i * ring + k, b = i * ring + (k + 1) % ring, c = a + ring, d = b + ring;
                // sections run from front (+z) to back: wind so normals point outward
                tri.Add(a); tri.Add(b); tri.Add(c); tri.Add(b); tri.Add(d); tri.Add(c);
            }
        // end caps
        int f = v.Count; v.Add(new Vector3(xOffset, (s[0].y0 + s[0].y1) / 2, s[0].z));
        int bk = v.Count; var L = s[s.Length - 1]; v.Add(new Vector3(xOffset, (L.y0 + L.y1) / 2, L.z));
        int last = (s.Length - 1) * ring;
        for (int k = 0; k < ring; k++) { int k1 = (k + 1) % ring; tri.Add(f); tri.Add(k1); tri.Add(k); tri.Add(bk); tri.Add(last + k); tri.Add(last + k1); }
        var m = new Mesh(); m.SetVertices(v); m.SetTriangles(tri, 0);
        // make sure normals face out whatever the section order produced
        m.RecalculateNormals();
        var nn = m.normals; var vv = m.vertices; float dot = 0; Vector3 ctr = m.bounds.center;
        for (int i = 0; i < vv.Length; i++) dot += Vector3.Dot(nn[i], vv[i] - ctr);
        if (dot < 0) { var tt = m.triangles; for (int i = 0; i < tt.Length; i += 3) { (tt[i + 1], tt[i + 2]) = (tt[i + 2], tt[i + 1]); } m.triangles = tt; m.RecalculateNormals(); }
        return m;
    }

    static Mesh prim(PrimitiveType t) { var g = GameObject.CreatePrimitive(t); var m = g.GetComponent<MeshFilter>().sharedMesh; Destroy(g); return m; }
    static Mesh cube, cyl, sphere;
    static Matrix4x4 TRS(Vector3 p, Vector3 euler, Vector3 s) => Matrix4x4.TRS(p, Quaternion.Euler(euler), s);
    // thin rod between two points (suspension arms, pushrods)
    static Matrix4x4 Rod(Vector3 a, Vector3 b, float d) => Matrix4x4.TRS((a + b) / 2, Quaternion.FromToRotation(Vector3.up, b - a), new Vector3(d, (b - a).magnitude / 2, d));

    // tyre: lathe around the x axis with rounded shoulders; rim: dished disc with spokes
    static Mesh Tyre(float R, float width, float rimR)
    {
        var prof = new List<Vector2>(); // (x across tread, radius)
        int sh = 6; float r = Mathf.Min(0.06f, width * 0.2f);
        prof.Add(new Vector2(-width / 2 + 0.01f, rimR));
        for (int i = 0; i <= sh; i++) { float a = Mathf.PI / 2 * i / sh; prof.Add(new Vector2(-width / 2 + r - r * Mathf.Cos(a), R - r + r * Mathf.Sin(a))); }
        for (int i = 0; i <= sh; i++) { float a = Mathf.PI / 2 * i / sh; prof.Add(new Vector2(width / 2 - r + r * Mathf.Sin(a), R - r + r * Mathf.Cos(a))); }
        prof.Add(new Vector2(width / 2 - 0.01f, rimR));
        int seg = 28; var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
        for (int i = 0; i <= seg; i++)
        {
            float a = i * Mathf.PI * 2 / seg;
            for (int j = 0; j < prof.Count; j++) { v.Add(new Vector3(prof[j].x, Mathf.Cos(a) * prof[j].y, Mathf.Sin(a) * prof[j].y)); uv.Add(new Vector2((float)j / (prof.Count - 1), (float)i / seg)); }
        }
        int P = prof.Count;
        for (int i = 0; i < seg; i++) for (int j = 0; j < P - 1; j++)
            { int a = i * P + j, b = a + 1, c = a + P, d = c + 1; t.Add(a); t.Add(c); t.Add(b); t.Add(b); t.Add(c); t.Add(d); }
        var m = new Mesh(); m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateNormals(); return m;
    }

    // ------------------------------------------------------------------ car
    public static CarModel Create(double wheelbase, double frontWeight, double wheelRadius)
    {
        cube ??= prim(PrimitiveType.Cube); cyl ??= prim(PrimitiveType.Cylinder); sphere ??= prim(PrimitiveType.Sphere);
        var root = new GameObject("Car");
        var cm = root.AddComponent<CarModel>();
        cm.body = new GameObject("Body").transform; cm.body.SetParent(root.transform, false);
        float L = (float)wheelbase, b = L * (float)frontWeight, a = L - b, R = (float)wheelRadius;

        // materials: glossy metallic paint reflects the sky probe; carbon is satin; accents in orange
        var paint = WorldBuilder.Mat(new Color(0.06f, 0.55f, 0.62f), null, 0.86f, 0.45f);
        var accent = WorldBuilder.Mat(new Color(1f, 0.45f, 0.08f), null, 0.82f, 0.3f);
        var carbon = WorldBuilder.Mat(new Color(0.07f, 0.075f, 0.085f), null, 0.62f, 0.2f);
        var white = WorldBuilder.Mat(new Color(0.92f, 0.93f, 0.94f), null, 0.8f, 0.1f);
        var dark = WorldBuilder.Mat(new Color(0.02f, 0.02f, 0.025f), null, 0.9f, 0.4f);

        var P = new MeshBuf(); var A = new MeshBuf(); var C = new MeshBuf(); var Wt = new MeshBuf(); var D = new MeshBuf();

        // monocoque: nose tip -> cockpit -> engine cover -> gearbox
        P.Add(Loft(new[] {
            new Sec(a + 1.02f, 0.09f, 0.15f, 0.27f, 2.4f),
            new Sec(a + 0.65f, 0.14f, 0.13f, 0.36f, 2.8f),
            new Sec(a + 0.05f, 0.21f, 0.12f, 0.46f, 3.2f),
            new Sec(a - 0.55f, 0.29f, 0.10f, 0.56f, 3.6f),
            new Sec(0.55f, 0.35f, 0.08f, 0.62f, 4f),
            new Sec(0.0f, 0.37f, 0.08f, 0.64f, 4f),
            new Sec(-0.45f, 0.31f, 0.09f, 0.98f, 3.2f), // airbox behind the driver's head
            new Sec(-0.85f, 0.25f, 0.10f, 0.84f, 3f),
            new Sec(-1.35f, 0.20f, 0.11f, 0.62f, 3f),
            new Sec(-1.9f, 0.12f, 0.13f, 0.44f, 2.8f),
            new Sec(-2.25f, 0.07f, 0.16f, 0.34f, 2.5f),
        }), Matrix4x4.identity);
        // engine-cover fin (accent)
        A.Add(cube, TRS(new Vector3(0, 0.86f, -1.25f), new Vector3(-8, 0, 0), new Vector3(0.012f, 0.22f, 1.3f)));
        // sidepods with inlets
        foreach (float sx in new[] { 1f, -1f })
        {
            P.Add(Loft(new[] {
                new Sec(0.82f, 0.13f, 0.12f, 0.50f, 4f),
                new Sec(0.55f, 0.20f, 0.10f, 0.55f, 4f),
                new Sec(-0.2f, 0.21f, 0.10f, 0.50f, 3.6f),
                new Sec(-0.9f, 0.15f, 0.11f, 0.38f, 3f),
                new Sec(-1.45f, 0.06f, 0.12f, 0.26f, 2.5f),
            }, sx * 0.57f), Matrix4x4.identity);
            D.Add(cube, TRS(new Vector3(sx * 0.57f, 0.32f, 0.83f), Vector3.zero, new Vector3(0.22f, 0.32f, 0.02f))); // inlet mouth
            A.Add(cube, TRS(new Vector3(sx * 0.79f, 0.33f, 0.2f), Vector3.zero, new Vector3(0.006f, 0.12f, 0.9f))); // sidepod stripe
        }
        // floor with edges, diffuser
        C.Add(cube, TRS(new Vector3(0, 0.055f, -0.25f), Vector3.zero, new Vector3(1.42f, 0.02f, 2.6f)));
        C.Add(cube, TRS(new Vector3(0, 0.12f, -1.75f), new Vector3(-14, 0, 0), new Vector3(1.0f, 0.02f, 0.6f)));
        // halo: arc over the cockpit + centre pillar
        {
            int seg = 14; float hr = 0.31f, cy = 0.72f, cz = 0.33f;
            for (int i = 0; i < seg; i++)
            {
                float a0 = Mathf.Lerp(-100, 100, (float)i / seg) * Mathf.Deg2Rad, a1 = Mathf.Lerp(-100, 100, (float)(i + 1) / seg) * Mathf.Deg2Rad;
                var p0 = new Vector3(Mathf.Sin(a0) * hr, cy, cz + Mathf.Cos(a0) * hr - 0.05f); var p1 = new Vector3(Mathf.Sin(a1) * hr, cy, cz + Mathf.Cos(a1) * hr - 0.05f);
                C.Add(cyl, Rod(p0, p1, 0.045f));
            }
            C.Add(cyl, Rod(new Vector3(0, 0.58f, cz + 0.62f), new Vector3(0, cy, cz + 0.26f), 0.05f));
            C.Add(cyl, Rod(new Vector3(0.3f, 0.6f, cz - 0.08f), new Vector3(0.3f, cy, cz - 0.1f), 0.04f));
            C.Add(cyl, Rod(new Vector3(-0.3f, 0.6f, cz - 0.08f), new Vector3(-0.3f, cy, cz - 0.1f), 0.04f));
        }
        // mirrors
        foreach (float sx in new[] { 1f, -1f })
        {
            C.Add(cyl, Rod(new Vector3(sx * 0.3f, 0.55f, 0.75f), new Vector3(sx * 0.45f, 0.64f, 0.72f), 0.02f));
            P.Add(cube, TRS(new Vector3(sx * 0.47f, 0.64f, 0.72f), Vector3.zero, new Vector3(0.14f, 0.07f, 0.05f)));
        }
        // front wing: main plane + two flaps + endplates + pylons
        float fz = a + 0.9f;
        C.Add(cube, TRS(new Vector3(0, 0.085f, fz), new Vector3(-3, 0, 0), new Vector3(1.9f, 0.018f, 0.36f)));
        A.Add(cube, TRS(new Vector3(0.52f, 0.13f, fz - 0.12f), new Vector3(-16, 0, 0), new Vector3(0.82f, 0.012f, 0.18f)));
        A.Add(cube, TRS(new Vector3(-0.52f, 0.13f, fz - 0.12f), new Vector3(-16, 0, 0), new Vector3(0.82f, 0.012f, 0.18f)));
        P.Add(cube, TRS(new Vector3(0.52f, 0.18f, fz - 0.2f), new Vector3(-28, 0, 0), new Vector3(0.8f, 0.01f, 0.12f)));
        P.Add(cube, TRS(new Vector3(-0.52f, 0.18f, fz - 0.2f), new Vector3(-28, 0, 0), new Vector3(0.8f, 0.01f, 0.12f)));
        foreach (float sx in new[] { 0.95f, -0.95f }) C.Add(cube, TRS(new Vector3(sx, 0.16f, fz - 0.05f), Vector3.zero, new Vector3(0.02f, 0.2f, 0.55f)));
        foreach (float sx in new[] { 0.09f, -0.09f }) C.Add(cube, TRS(new Vector3(sx, 0.16f, fz + 0.02f), Vector3.zero, new Vector3(0.015f, 0.14f, 0.22f)));
        // rear wing: two elements + big endplates + beam wing + pillar
        float rz = -b - 0.75f;
        C.Add(cube, TRS(new Vector3(0, 0.84f, rz), new Vector3(-6, 0, 0), new Vector3(1.0f, 0.025f, 0.32f)));
        A.Add(cube, TRS(new Vector3(0, 0.93f, rz - 0.14f), new Vector3(-22, 0, 0), new Vector3(1.0f, 0.02f, 0.2f)));
        foreach (float sx in new[] { 0.51f, -0.51f }) P.Add(cube, TRS(new Vector3(sx, 0.78f, rz - 0.04f), Vector3.zero, new Vector3(0.025f, 0.46f, 0.6f)));
        C.Add(cube, TRS(new Vector3(0, 0.36f, rz + 0.08f), new Vector3(-10, 0, 0), new Vector3(0.95f, 0.02f, 0.2f)));
        C.Add(cube, TRS(new Vector3(0, 0.6f, rz + 0.2f), new Vector3(20, 0, 0), new Vector3(0.05f, 0.5f, 0.12f)));
        // rain light
        D.Add(cube, TRS(new Vector3(0, 0.3f, -2.3f), Vector3.zero, new Vector3(0.1f, 0.06f, 0.02f)));

        // suspension: double wishbones + pushrod to each wheel
        foreach (float sx in new[] { 1f, -1f })
            foreach (var (zc, chW) in new[] { (a, 0.2f), (-b, 0.24f) })
            {
                var hubLo = new Vector3(sx * 0.68f, 0.2f, zc); var hubHi = new Vector3(sx * 0.66f, 0.44f, zc);
                foreach (float dz in new[] { 0.22f, -0.22f })
                {
                    C.Add(cyl, Rod(new Vector3(sx * chW, 0.16f, zc + dz), hubLo, 0.028f));
                    C.Add(cyl, Rod(new Vector3(sx * chW, 0.4f, zc + dz), hubHi, 0.028f));
                }
                C.Add(cyl, Rod(hubLo + new Vector3(0, 0.02f, 0), new Vector3(sx * chW, 0.5f, zc + 0.05f), 0.024f));
            }

        void Part(MeshBuf buf, Material m, string name, bool shadows = true)
        {
            if (buf.v.Count == 0) return;
            var go = new GameObject(name); go.transform.SetParent(cm.body, false);
            go.AddComponent<MeshFilter>().sharedMesh = buf.Build();
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = m;
            r.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        cm.debrisSrc = carbon;
        cm.liveryBody = paint; cm.liverySecond = accent; // the code-built car: body = primary, accent parts = secondary
        Part(P, paint, "Paint"); Part(A, accent, "Accent"); Part(C, carbon, "Carbon"); Part(D, dark, "Dark");

        // driver: helmet with visor
        {
            var h = new GameObject("Helmet"); h.transform.SetParent(cm.body, false);
            h.transform.localPosition = new Vector3(0, 0.74f, 0.12f);
            var hb = new MeshBuf();
            hb.Add(sphere, TRS(Vector3.zero, Vector3.zero, new Vector3(0.27f, 0.29f, 0.31f)));
            h.AddComponent<MeshFilter>().sharedMesh = hb.Build();
            h.AddComponent<MeshRenderer>().sharedMaterial = WorldBuilder.Mat(new Color(1f, 0.82f, 0.18f), null, 0.9f, 0.2f);
            var vis = new GameObject("Visor"); vis.transform.SetParent(h.transform, false);
            var vb = new MeshBuf(); vb.Add(cube, TRS(new Vector3(0, 0.02f, 0.12f), new Vector3(-8, 0, 0), new Vector3(0.22f, 0.07f, 0.1f)));
            vis.AddComponent<MeshFilter>().sharedMesh = vb.Build(); vis.AddComponent<MeshRenderer>().sharedMaterial = dark;
            cm.helmet = h.transform;
        }

        // wheels: tyre (with coloured sidewall band) + rim + spokes
        var tyreMat = WorldBuilder.Mat(Color.white, WorldBuilder.TyreTex(), 0.25f);
        var rimMat = WorldBuilder.Mat(new Color(0.16f, 0.17f, 0.19f), null, 0.75f, 0.85f);
        Transform Wheel(float x, float z, float width, out Transform spin)
        {
            var pivot = new GameObject("WheelPivot").transform; pivot.SetParent(root.transform, false); pivot.localPosition = new Vector3(x, R, z);
            spin = new GameObject("Spin").transform; spin.SetParent(pivot, false);
            var tg = new GameObject("Tyre"); tg.transform.SetParent(spin, false);
            tg.AddComponent<MeshFilter>().sharedMesh = Tyre(R, width, R * 0.62f);
            var tr = tg.AddComponent<MeshRenderer>(); tr.sharedMaterial = tyreMat;
            var rb = new MeshBuf();
            rb.Add(cyl, TRS(Vector3.zero, new Vector3(0, 0, 90), new Vector3(R * 1.24f, width / 2 - 0.02f, R * 1.24f)));
            float side = Mathf.Sign(x) * (width / 2 - 0.015f);
            for (int k = 0; k < 6; k++) rb.Add(cube, TRS(new Vector3(side, 0, 0), new Vector3(k * 30, 0, 0), new Vector3(0.02f, R * 1.15f, 0.045f)));
            rb.Add(cyl, TRS(new Vector3(side, 0, 0), new Vector3(0, 0, 90), new Vector3(0.11f, 0.03f, 0.11f)));
            var rg = new GameObject("Rim"); rg.transform.SetParent(spin, false);
            rg.AddComponent<MeshFilter>().sharedMesh = rb.Build(); rg.AddComponent<MeshRenderer>().sharedMaterial = rimMat;
            return pivot;
        }
        cm.frontPivots[0] = Wheel(0.8f, a, 0.3f, out cm.frontSpin[0]);
        cm.frontPivots[1] = Wheel(-0.8f, a, 0.3f, out cm.frontSpin[1]);
        Wheel(0.78f, -b, 0.4f, out cm.rearSpin[0]);
        Wheel(-0.78f, -b, 0.4f, out cm.rearSpin[1]);

        // soft contact shadow under the car (always on, also when real-time shadows are off on low-end phones)
        var sh = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(sh.GetComponent<Collider>());
        sh.name = "ContactShadow"; sh.transform.SetParent(root.transform, false);
        sh.transform.localPosition = new Vector3(0, 0.035f, -0.15f); sh.transform.localRotation = Quaternion.Euler(90, 0, 0);
        sh.transform.localScale = new Vector3(2.5f, 5.6f, 1);
        var sr = sh.GetComponent<MeshRenderer>(); sr.sharedMaterial = WorldBuilder.ShadowMat(); sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        AddSunShadow(root, null);
        foreach (var tr in root.GetComponentsInChildren<Transform>(true)) tr.gameObject.layer = LightBake.CarLayer; // cars have their own sun (LightBake)
        return cm;
    }

    // ------------------------------------------------------------------ imported car (Resources/Car/car.bytes)
    // Made by Tools/convert_car_model.py from "2026 Ferrari SF-26" by Tyler_Dave (Sketchfab, CC BY 4.0):
    // logos, decals, numbers and cockpit interior removed, reduced to ~53k triangles, own red/white paint.
    public const string CarCredit = "Car model based on \"2026 Ferrari SF-26\" by Tyler_Dave (Sketchfab), CC BY 4.0. Modified: logos removed, simplified, repainted.";
    // the player's steering-wheel model (Resources/Wheel, Tools/Wheel/convert.py; full credit in Resources/Wheel/CREDITS.txt)
    public const string WheelCredit = "Steering wheel model by dhimasdc9 (CC BY 4.0)";
    // the credits line the menu and the race start show: the car and wheel models' licences and the map data's (ODbL / CDLA)
    public const string Credit = CarCredit + "  \u00b7  " + WheelCredit + "  \u00b7  " + RealWorld.Attribution;
    static readonly System.Collections.Generic.Dictionary<string, Mesh[]> meshCache = new System.Collections.Generic.Dictionary<string, Mesh[]>();
    Material lightMat; bool braking;
    // the tyres' compound stripe: painted on the sidewall ring of the lathe tyres (LatheTyre); _Color2 of the tyre materials
    static readonly int StripeColId = Shader.PropertyToID("_Color2");
    public void SetStripe(Color c)
    {
        stripeCol = c; hasStripe = true;
        for (int k = 0; k < 2; k++) if (tyreMat[k] != null) tyreMat[k].SetColor(StripeColId, c);
        if (merged) { mpb.SetVector(StripeId, LinV(c)); Flush(); }
    }
    // performance (GameManagerPerf.cs): which asset this car came from (null = code-built), the last livery and
    // stripe set (so a swapped-in player LOD looks the same), and the Low graphics level (no wheel faces, no sparks/smoke)
    public string Res { get; private set; }
    public static bool LowDetail;
    // Thin single-skin parts drawn from both sides: ONE set of their triangles with Cull Off (CarPaint turns the
    // normal and the AO round on the back face, VFACE; the Low SubShader draws it as the side in shade) instead of a
    // mirrored twin of every triangle (Twin): the player's lite car 71k -> ~39k triangles, a rival ~40 % fewer, the
    // same picture. Twins only for parts whose material is not CarPaint (the rear light's glow, the standard fallback).
    static bool FaceTwins => false;
    static readonly int CullId = Shader.PropertyToID("_Cull");
    Livery lastLivery; bool hasLivery, hasStripe, facesOff; Color stripeCol;
    public void CopyLook(CarModel from)
    {
        if (from == null) return;
        if (from.hasLivery) SetLivery(from.lastLivery);
        if (from.hasStripe) SetStripe(from.stripeCol);
    }

    // two-tone livery (Livery.cs): body = primary, split into secondary + accent line by CarPaint.shader; the wing
    // elements (the model's "white" parts: front wing, rear-wing flaps) take the secondary colour
    Material liveryBody, liverySecond, liveryCarbon;
    public void SetLivery(Livery l)
    {
        CarDecals.For(l, merged && rset != null && rset.far, out var decoA, out var decoB); // the car's stickers
        lastLivery = l; hasLivery = true;
        // the driver: suit in the team colour, trim and gloves in the second one; a rival's helmet in the team's colours,
        // the player's in their own yellow with a band and stripe in the team colour
        if (driver != null) driver.SetColours(l.primary, l.secondary, PlayerHelmet, l.primary);
        if (merged)
        {
            mpb.SetVector(LivAId, LinV(l.primary)); mpb.SetVector(LivBId, LinV(l.secondary));
            mpb.SetVector(HelmAId, LinV(l.secondary)); mpb.SetVector(HelmBId, LinV(l.primary));
            var acc = l.accent; acc.a = 1f + l.style; mpb.SetVector(LivCId, LinV(acc)); // a = 1 + style: livery split on (style picks the zones, CarPaint LiverySplit)
            mpb.SetVector(CarDecals.DecoAId, decoA); mpb.SetVector(CarDecals.DecoBId, decoB);
            Flush(); return;
        }
        if (liveryBody != null)
        {
            liveryBody.color = l.primary;
            if (liveryBody.HasProperty("_Livery")) { liveryBody.SetFloat("_Livery", 1 + l.style); liveryBody.SetColor("_Color2", l.secondary); liveryBody.SetColor("_Color3", l.accent); }
        }
        if (liverySecond != null) liverySecond.color = l.secondary;
        // stickers on the body, wings and carbon: the livery's three colours (the ink is picked from them) and the cells
        foreach (var m in new[] { liveryBody, liverySecond, liveryCarbon })
        {
            if (m == null || !m.HasProperty(CarDecals.DecoAId)) continue;
            m.SetColor(CarDecals.LivPId, l.primary); m.SetVector(CarDecals.DecoAId, decoA); m.SetVector(CarDecals.DecoBId, decoB);
            if (m != liveryBody) { m.SetColor("_Color2", l.secondary); m.SetColor("_Color3", l.accent); }
        }
    }
    // rear light glows when the driver brakes; the rain light and the wing-endplate lights blink in the wet
    // (SetRainLight) and while the MGU-K harvests (SetHarvest, or read from the car by Feed). Called every frame for
    // every car, replays included, so it also runs the light blink and, when Feed is not called (rivals without the
    // hook, replays), a simple brake-temperature estimate from the brake pedal for the disc glow.
    public void SetBrake(bool on)
    {
        braking = on;
        float dt = Time.deltaTime;
        if (Time.time - lastFeed > 0.5f && dt > 0)
        {
            // no real temperatures: heat while braking, cool towards ~250 C otherwise (close enough to look right)
            for (int k = 0; k < 2; k++) brakeT[k] += dt * ((on ? (k == 0 ? 520f : 420f) : 0f) - (brakeT[k] - 250f) * 0.45f);
            UpdateBrakeLook(dt);
        }
        UpdateLights();
    }
    bool rainLight, harvesting; int lightState = -1; static readonly int WetId = Shader.PropertyToID("_Wet");
    public void SetRainLight(bool on) { rainLight = on; UpdateLights(); }
    public void SetHarvest(bool on) { harvesting = on; UpdateLights(); }
    void UpdateLights()
    {
        if (lightMat == null && !merged) return;
        // wet: SetRainLight, or the global _Wet the weather sets for the shaders (no hook needed)
        bool wet = rainLight || Shader.GetGlobalFloat(WetId) > 0.3f;
        bool blink = (wet || harvesting) && Mathf.Repeat(Time.time * 4f, 1f) < 0.5f; // 4 Hz, like the real cars
        int st = braking || blink ? 2 : wet ? 1 : 0;
        if (st == lightState) return;
        lightState = st;
        var em = st == 2 ? new Color(3f, 0.25f, 0.2f) : st == 1 ? new Color(0.6f, 0.05f, 0.04f) : new Color(0.25f, 0.02f, 0.02f);
        if (merged) { mpb.SetVector(LightColId, LinV(em)); mpbDirty = true; }
        else lightMat.SetColor("_EmissionColor", em);
    }

    // the car paint shader (CarPaint.shader); if a phone can't run it, the standard shader is used instead
    static Shader paintShader; static bool paintTried;
    static Shader PaintShader()
    {
        if (!paintTried) { paintTried = true; paintShader = Resources.Load<Shader>("CarPaint"); if (paintShader != null && !paintShader.isSupported) paintShader = null; }
        return paintShader;
    }
    // a colour given in linear (the value the shader should get): Material.color / SetColor take sRGB in this
    // linear-colour-space project and convert it, so hand them the sRGB equivalent
    static Color Lin(float r, float g, float b) => new Color(r, g, b).gamma;
    // a sRGB colour as the linear vector the merged rivals' shader reads. Vectors are never converted, so the colour
    // is converted exactly once here (MaterialPropertyBlock.SetColor on an undeclared property is not reliable)
    static Vector4 LinV(Color c) { c = c.linear; return new Vector4(c.r, c.g, c.b, c.a); }
    static Material Paint(Color c, float coat, float gloss, float metal, float stdSmooth, float stdMetal)
    {
        PaintShader();
        if (paintShader == null) return WorldBuilder.Mat(c, null, stdSmooth, stdMetal);
        var m = new Material(paintShader) { color = c };
        m.SetFloat("_Coat", coat); m.SetFloat("_Gloss", gloss); m.SetFloat("_Metal", metal);
        return m;
    }

    // compound stripe colours: Soft red, Medium yellow, Hard white
    public static Color StripeFor(FormulaSim.Compound c) => c == FormulaSim.Compound.Soft ? new Color(0.85f, 0.08f, 0.08f) : c == FormulaSim.Compound.Medium ? new Color(0.95f, 0.78f, 0.1f) : new Color(0.92f, 0.92f, 0.9f);

    // res: "Car/car" (full detail, the player's car) or "Car/car_lod" (light copy for rivals); paint: body colour;
    // stripe: the tyres' compound stripe colour.
    // twinPaint: the body paint gets back faces too (the player's LOD: its simplified body has a few inward-facing
    // triangles that would show as holes up close; costs ~9k triangles, still a third of the full car)
    public static CarModel CreateFromAsset(string res = "Car/car", Color? paint = null, bool rival = false, Color? stripe = null, bool twinPaint = false)
    {
        if (rival && !twinPaint) { var mr = CreateMergedRival(res, paint, stripe); if (mr != null) return mr; } // few draw calls, shared material (below)
        var ta = Resources.Load<TextAsset>(res);
        if (ta == null) return null;
        var d = ta.bytes; int o = 0;
        if (res == "Car/car") Resources.UnloadAsset(ta); // .bytes is a copy: the full car's 6 MB need not stay loaded (the rivals' LODs are reloaded every race, so they stay)
        string cacheKey = (twinPaint ? res + "|2s" : res) + (FaceTwins ? "" : "|co");
        int I() { int v = System.BitConverter.ToInt32(d, o); o += 4; return v; }
        float F() { float v = System.BitConverter.ToSingle(d, o); o += 4; return v; }
        if (d.Length < 8 || d[0] != 'F' || d[1] != '2' || d[2] != 'M' || (d[3] != '1' && d[3] != '2')) return null;
        bool hasCol = d[3] == '2'; // F2M2: RGBA8 per vertex (R = baked AO, B = AO of the back face, G = brake-disc mask)
        o = 4; int n = I();
        // livery colours are sRGB (as picked); the rest are given in linear (Lin), the same values the merged rivals'
        // shader uses (CarPaint MMat), so a rival and the player's car look alike part for part
        var mats = new[] {
            Paint(paint ?? new Color(0.78f, 0.05f, 0.07f), 1f, 0.95f, 0.06f, 0.9f, 0.3f),    // 0 body paint: deep solid gloss
            Paint(new Color(0.93f, 0.93f, 0.94f), 1f, 0.93f, 0.03f, 0.88f, 0.15f),          // 1 white paint
            Paint(Lin(0.022f, 0.024f, 0.028f), 0.35f, 0.88f, 0.05f, 0.7f, 0.25f),            // 2 carbon (lacquered weave)
            Paint(Lin(0.45f, 0.46f, 0.5f), 0.3f, 0.85f, 0.95f, 0.85f, 0.9f),                 // 3 metal
            // 4 tyre rubber: near-black with a broad, soft sheen that brightens towards the rounded shoulders, so the
            // tyre reads as a thick rubber body rather than a flat black (or grey) shape
            Paint(Lin(0.015f, 0.015f, 0.016f), 0.1f, 0.35f, 0f, 0.25f, 0f),
            Paint(Lin(0.02f, 0.02f, 0.023f), 0.3f, 0.55f, 0.6f, 0.6f, 0.6f),                   // 5 rims / discs: satin black (Adi, 2026-12-05: a real F1 rim is black, not chrome)
            WorldBuilder.Glow(new Color(1f, 0.15f, 0.12f), new Color(0.25f, 0.02f, 0.02f)),  // 6 rear light
        };
        // detail variants of CarPaint.shader (one keyword each; see the shader). Front and rear tyres / hubs get their
        // own copies (wear, dirt, brake glow and dust differ per axle): every wheel part is its own renderer anyway,
        // so this adds no draw calls.
        Kind(mats[2], "_CARBON"); Kind(mats[1], "_CARBON"); mats[1].SetFloat("_Under", 1); // wing undersides: bare carbon
        if (mats[3].HasProperty("_Mirror")) mats[3].SetFloat("_Mirror", 1); // the metal part's faces at the mirrors: plain dark glass (no chrome, no render texture)
        var tyreF = Kind(mats[4], "_TYRE"); tyreF.SetColor(StripeColId, stripe ?? StripeFor(FormulaSim.Compound.Soft)); // the compound stripe (LatheTyre's G ring)
        var tyreR = Kind(new Material(tyreF), "_TYRE");
        var hubF = Kind(mats[5], "_WHEEL"); var hubR = Kind(new Material(hubF), "_WHEEL");
        var steerMat = Paint(Lin(0.03f, 0.03f, 0.033f), 0.5f, 0.7f, 0.1f, 0.6f, 0.2f); // dark carbon rim (CarPaint MMat id 11)
        if (hasCol)
            foreach (var (mm, k) in new[] { (mats[0], 0.6f), (mats[1], 0.55f), (mats[2], 0.75f), (mats[3], 0.7f), (tyreF, 0.45f), (tyreR, 0.45f), (hubF, 0.7f), (hubR, 0.7f), (steerMat, 0.5f) })
                if (mm.HasProperty("_AO")) mm.SetFloat("_AO", k);
        // the halo: its own copy of the carbon (it is its own renderer anyway: no extra draw call) with the titanium /
        // lacquered-carbon look (CarPaint _Rim: dark inside face, sky sheen on the edges). The player's carbon also gets
        // the cockpit surround (CarPaint _Cockpit: shade inside the tub and under the dashboard, padded headrest).
        Material haloMat = null;
        if (mats[2].HasProperty("_Rim"))
        {
            haloMat = new Material(mats[2]) { name = "Halo" };
            haloMat.SetFloat("_Rim", 1f); haloMat.SetFloat("_Cockpit", 0f); haloMat.SetFloat("_Coat", 0.5f); haloMat.SetFloat("_Metal", 0.15f);
            if (!rival) mats[2].SetFloat("_Cockpit", 1f);
        }
        // both sides from one skin (see FaceTwins): the thin parts' materials cull nothing; parts whose material is not
        // CarPaint (the rear light's glow, the standard-shader fallback) keep their twins
        bool cullOff = !FaceTwins && mats[2].HasProperty(CullId);
        if (cullOff)
        {
            foreach (var mm in new[] { mats[1], mats[2], mats[3], steerMat, haloMat }) if (mm != null) mm.SetFloat(CullId, 0f); // (not the tyres: LatheTyre makes them closed, one-sided)
            if (twinPaint) mats[0].SetFloat(CullId, 0f);
        }
        meshCache.TryGetValue(cacheKey, out var cached); var made = cached == null ? new Mesh[n] : null;
        var root = new GameObject("Car");
        // the mesh was converted at Formula 2 size (3.135 m wheelbase); a 2026 F1 car is 3.40 m long between the axles and 1.9 m wide
        root.transform.localScale = Vector3.one * RootScale;
        var cm = root.AddComponent<CarModel>();
        cm.body = new GameObject("Body").transform; cm.body.SetParent(root.transform, false);
        var wheels = new System.Collections.Generic.Dictionary<string, Transform>();
        for (int p = 0; p < n; p++)
        {
            int len = I(); string name = System.Text.Encoding.UTF8.GetString(d, o, len); o += len;
            int mid = I(); var piv = new Vector3(F(), F(), F());
            if (name.StartsWith("wheel_")) piv.y = WheelY(name[6] == 'F'); // every tyre on the road (FitTyre)
            int nv = I(), ni = I();
            Vector3[] pos = null, nrm = null; int[] idx = null; Color32[] col = null;
            Mesh mesh;
            if (cached != null && !name.StartsWith("wheel_"))
            {
                // meshes already made (every rival after the first): skip the arrays instead of reading them again
                // (only the wheel parts' vertices are used below); saves ~2 MB of garbage per car at race start
                o += nv * 24 + (hasCol ? nv * 4 : 0) + ni * 4;
                mesh = cached[p];
            }
            else
            {
                pos = new Vector3[nv]; nrm = new Vector3[nv]; idx = new int[ni];
                for (int i = 0; i < nv; i++) pos[i] = new Vector3(F(), F(), F());
                for (int i = 0; i < nv; i++) nrm[i] = new Vector3(F(), F(), F());
                if (hasCol) { col = new Color32[nv]; for (int i = 0; i < nv; i++) { col[i] = new Color32(d[o], d[o + 1], d[o + 2], d[o + 3]); o += 4; } }
                for (int i = 0; i < ni; i++) idx[i] = I();
                if (name.EndsWith("_tyre")) FitTyre(pos, nrm, idx, name[6] == 'F');
                if (cached != null) mesh = cached[p];
                else
                {
                    // Thin parts (wings, floor, suspension, cockpit tub, mirrors) are single skins in the source model, and
                    // some face inwards: drawn one-sided they show as holes. Those get a twin of every triangle facing the
                    // other way. The painted body, tyres and rims are closed shapes and stay one-sided (half the work).
                    Compact(ref pos, ref nrm, ref col, idx); nv = pos.Length; // some parts carry a whole shared vertex list (halo_pillar: 53k for 447 triangles)
                    bool lathe = name.EndsWith("_tyre") && LatheTyre(ref pos, ref nrm, ref col, ref idx, res); // closed, one-sided (above)
                    if (lathe) nv = pos.Length;
                    bool twoSided = (TwoSided(mid, name) && !lathe) || (twinPaint && mid == 0);
                    if (!name.StartsWith("wheel_") && !name.StartsWith("steer_")) LowerBody(pos, nrm);
                    if (twoSided && !(cullOff && mid != 6)) Twin(ref pos, ref nrm, ref col, ref idx);
                    // stickers (CarDecals.cs): each triangle's slot in UV0.y; may copy vertices on a sticker's edge
                    float[] dsl = name.StartsWith("wheel_") || name.StartsWith("steer_") || name.StartsWith("halo_") ? null : CarDecals.Split(ref pos, ref nrm, ref col, ref idx, mid);
                    nv = pos.Length;
                    mesh = new Mesh { indexFormat = pos.Length > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
                    mesh.vertices = pos; mesh.normals = nrm; if (col != null) mesh.colors32 = col;
                    mesh.triangles = idx;
                    if (!name.StartsWith("wheel_") && !name.StartsWith("steer_")) { var fuv = CarDecals.Uv(FlapUV(pos, idx), dsl, pos.Length); if (fuv != null) mesh.uv = fuv; } // rear-wing flap (CarModelFlap.cs) + sticker slot
                    mesh.RecalculateBounds();
                    made[p] = mesh;
                }
            }
            var go = new GameObject(name);
            Transform parent = cm.body;
            if (name.StartsWith("wheel_"))
            {
                string key = name.Substring(6, 2); // FL, FR, RL, RR
                if (!wheels.TryGetValue(key, out var spin))
                {
                    var pivot = new GameObject("WheelPivot_" + key).transform; pivot.SetParent(root.transform, false); pivot.localPosition = piv;
                    spin = new GameObject("Spin").transform; spin.SetParent(pivot, false);
                    wheels[key] = spin;
                    if (key[0] == 'F') { int k = key[1] == 'L' ? 0 : 1; cm.frontPivots[k] = pivot; cm.frontSpin[k] = spin; }
                    else cm.rearSpin[key[1] == 'L' ? 0 : 1] = spin;
                }
                // calipers/uprights only steer; rim and tyre also spin
                parent = name.EndsWith("_hubstatic") ? spin.parent : spin;
            }
            go.transform.SetParent(parent, false);
            if (name.StartsWith("steer_"))
            {
                // steering wheel: sits at its pivot, tilted back with the column; SetSteer turns it
                float.TryParse(name.Substring(6), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out cm.steerPitch);
                go.transform.localPosition = piv; go.transform.localRotation = Quaternion.Euler(cm.steerPitch, 0, 0);
                cm.steerWheel = go.transform; mid = 5;
                // the player's car: the built 2026-style wheel (SteeringWheel.cs) in place of the model's own, at the same
                // pivot and tilt (the camera and the driver's hands were fitted there); rivals keep the model's
                if (!rival) { cm.WheelRig = SteeringWheel.Attach(go, res != "Car/car"); if (cm.WheelRig != null) mesh = cm.WheelRig.SharedMesh; } // the lite player car (chase / TV cams below High): the 2.6k-triangle built wheel, not the 12.9k model
            }
            if (name == "halo_pillar") cm.haloPillar = go;
            else if (name == "halo_hoop") cm.haloHoop = go;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mat = mats[Mathf.Clamp(mid, 0, mats.Length - 1)];
            bool front = name.StartsWith("wheel_F");
            if (name.StartsWith("steer_")) mat = cm.WheelRig != null ? cm.WheelRig.Mat : steerMat;
            else if (haloMat != null && name.StartsWith("halo_")) mat = haloMat;
            else if (name.StartsWith("wheel_")) mat = name.EndsWith("_tyre") ? (front ? tyreF : tyreR) : (front ? hubF : hubR);
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
            if (mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0) && !name.StartsWith("wheel_") && !name.StartsWith("steer_") && mat.HasProperty("_Flap"))
                cm.flapMats = cm.flapMats == null ? new[] { mat } : System.Array.IndexOf(cm.flapMats, mat) >= 0 ? cm.flapMats : AddMat(cm.flapMats, mat); // the rear wing opens (CarModelFlap.cs)
            if (cm.WheelRig != null && go.transform == cm.steerWheel) cm.WheelRig.Bind(r);
            if (name.EndsWith("_tyre"))
            {
                float tr = 0; for (int i = 0; i < nv; i++) tr = Mathf.Max(tr, new Vector2(pos[i].y, pos[i].z).magnitude);
                mat.SetFloat("_TyreR", tr); cm.tyreR = tr;
            }
            // open spoked wheel face + spin smear over the rim (player car only: 4 quads; CarWheelFace.shader)
            if (name.EndsWith("_hub") && !rival) cm.WheelFace(go.transform.parent, pos, nv, piv.x, front);
            if (rival) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; // rivals keep only the soft blob shadow
            // damage: the wings come off this part as separate pieces (front wing sides, endplates, rear wing)
            if (name == "carbon" || name == "white" || name == "paint_red") cm.SplitWings(go, cacheKey + "|" + name, mat, rival);
            if (mid == 2 && cm.debrisSrc == null) cm.debrisSrc = mat;
        }
        if (made != null) meshCache[cacheKey] = made;
        cm.Res = res;
        cm.lightMat = mats[6]; cm.liveryBody = mats[0]; cm.liverySecond = mats[1]; cm.liveryCarbon = mats[2];
        cm.tyreMat[0] = tyreF; cm.tyreMat[1] = tyreR; cm.hubMat[0] = hubF; cm.hubMat[1] = hubR; cm.rival = rival;
        // the model has no driver: the player's own (DriverModel: skinned, hands on the wheel, one draw call; its head is
        // hidden in the cockpit view through the helmet stand-in). A rival built part by part (no paint shader) and the
        // fallback keep the plain helmet below.
        if (!rival && PaintShader() != null)
        {
            Vector3 wPiv = cm.steerWheel != null ? cm.steerWheel.localPosition : DriverGeo.WheelPivotBody;
            float wPitch = cm.steerWheel != null ? cm.steerPitch : DriverGeo.WheelPitch;
            cm.driver = DriverModel.Attach(cm.body, cm.steerWheel, wPiv, wPitch, paintShader, out cm.helmet);
            if (cm.driver != null) cm.driver.SetColours(paint ?? new Color(0.78f, 0.05f, 0.07f), new Color(0.93f, 0.93f, 0.94f), PlayerHelmet, paint ?? new Color(0.78f, 0.05f, 0.07f));
        }
        if (cm.driver == null)
        {
            var h = GameObject.CreatePrimitive(PrimitiveType.Sphere); Destroy(h.GetComponent<Collider>());
            h.name = "Helmet"; h.transform.SetParent(cm.body, false);
            h.transform.localPosition = new Vector3(0, 0.72f, 0.05f); h.transform.localScale = new Vector3(0.26f, 0.28f, 0.3f);
            // glossy shell with a gold mirror visor and a thin dark stripe, all in the shader (no extra mesh or draw call)
            var hm = Kind(Paint(new Color(1f, 0.82f, 0.18f), 1f, 0.95f, 0.1f, 0.9f, 0.2f), "_HELMET");
            if (hm.HasProperty("_Color3")) hm.SetColor("_Color3", new Color(0.08f, 0.08f, 0.1f));
            h.GetComponent<MeshRenderer>().sharedMaterial = hm;
            cm.helmet = h.transform;
        }
        // (the model's own cockpit tub is drawn now, so the stand-in floor is no longer needed)
        var sh = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(sh.GetComponent<Collider>());
        sh.name = "ContactShadow"; sh.transform.SetParent(root.transform, false);
        sh.transform.localPosition = new Vector3(0, 0.035f, 0.3f); sh.transform.localRotation = Quaternion.Euler(90, 0, 0);
        sh.transform.localScale = new Vector3(2.4f, 5.6f, 1);
        // the sky the car hides from the road (ray-traced once: under the floor, the tyres' contact patches, round the car)
        var sr = sh.GetComponent<MeshRenderer>(); sr.sharedMaterial = ContactShadowMat(); sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        PlaceContact(sh.transform); // (over the sky-shade texture's area)
        if (HideBlob) sr.enabled = false;
        AddSunShadow(root, res);
        foreach (var tr in root.GetComponentsInChildren<Transform>(true)) tr.gameObject.layer = LightBake.CarLayer; // cars have their own sun (LightBake)
        if (!rival) root.AddComponent<CarEnvTarget>(); // the player's car picks the trackside reflection cube (CarEnv.cs)
        if (!rival && res == "Car/car") root.AddComponent<CarMirrors>(); // Ultra: live rear-view mirrors (CarMirrors.cs; idle below Ultra)
        return cm;
    }

    // ------------------------------------------------------------------ rival cars: few draw calls, one shared material
    // Rivals (car_lod close by, car_far in the distance, the safety car) are not built part by part. The parts are
    // merged on the first rival and cached for all of them:
    //  * car_far: the WHOLE car in one mesh (wheels standing still: under ~20 px tall, nobody sees them turn or steer).
    //  * car_lod: one mesh for everything that does not move (body, wings, halo, mirrors, rear uprights, steering wheel,
    //    helmet) + per wheel one spinning mesh (tyre, rim, compound stripe) + on the fronts one steering-only mesh
    //    (caliper, upright). 7 renderers, all with the same mesh per slot on every rival.
    // Every vertex carries its part ID in the vertex colour's alpha (Id*, read by CarPaint.shader _MERGED); every car
    // shares ONE material, and what differs per car goes through a MaterialPropertyBlock with GPU-instanced properties.
    // The wing pieces for the damage are split off the merged body only when a wing is actually hit (MergedSplit).
    public const byte IdPaint = 0, IdWing = 1, IdCarbon = 2, IdMetal = 3, IdTyreF = 4, IdTyreR = 5, IdHubF = 6, IdHubR = 7,
        IdLight = 8, IdStripe = 9, IdHelmet = 10 /* (the old sphere helmet; unused) */, IdSteer = 11; // driver: 12..17 (DriverGeo)
    static readonly Vector3 HelmetPos = DriverGeo.HelmetCentre / DriverGeo.K; // body frame
    static readonly Color PlayerHelmet = new Color(1f, 0.82f, 0.18f);
    static readonly string[] WheelKeys = { "FL", "FR", "RL", "RR" };
    static readonly int LivAId = Shader.PropertyToID("_Color"), // livery primary: CarPaint _MERGED reads it as an instanced _Color
        LivBId = Shader.PropertyToID("_LivB"), LivCId = Shader.PropertyToID("_LivC"),
        GlowFId = Shader.PropertyToID("_GlowF"), GlowRId = Shader.PropertyToID("_GlowR"), LightColId = Shader.PropertyToID("_LightCol"),
        StripeId = Shader.PropertyToID("_StripeCol"), AxleId = Shader.PropertyToID("_Axle"), TyreWDId = Shader.PropertyToID("_TyreWD"),
        HelmAId = Shader.PropertyToID("_HelmA"), HelmBId = Shader.PropertyToID("_HelmB");
    sealed class RivalSet
    {
        public Mesh body; public readonly Mesh[] spin = new Mesh[4], steerOnly = new Mesh[4];
        public readonly Vector3[] piv = new Vector3[4]; public readonly float[] tyreR = { 0.33f, 0.33f };
        public Material mat; public bool far;
    }
    static readonly Dictionary<string, RivalSet> rivalCache = new Dictionary<string, RivalSet>();
    static Material rivalDebris;
    bool merged, mpbDirty, mSplit; MaterialPropertyBlock mpb; RivalSet rset; GameObject bodyGo; int blockBase;
    readonly List<Renderer> blockR = new List<Renderer>();

    sealed class MergeBuf
    {
        readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>(); readonly List<Color32> c = new List<Color32>(); readonly List<int> t = new List<int>();
        readonly List<Vector2> u = new List<Vector2>(); bool anyU; // UV0.x = rear-wing flap (CarModelFlap.cs)
        // aoK: the AO strength the part's own material had (baked into R, so the shader needs no per-part value)
        public void Add(Vector3[] pos, Vector3[] nrm, Color32[] col, int[] idx, Matrix4x4 xf, byte id, float aoK, Vector2[] fuv = null)
        {
            int o = v.Count; var nm = xf.inverse.transpose; bool hub = id == IdHubF || id == IdHubR, tyre = id == IdTyreF || id == IdTyreR;
            if (fuv != null) anyU = true;
            float tyreOut = 0f; // a lathe tyre's outer radius: the print area's row position (G) of its stripe ring's vertices comes from it
            if (tyre) for (int i = 0; i < pos.Length; i++) tyreOut = Mathf.Max(tyreOut, Mathf.Sqrt(pos[i].y * pos[i].y + pos[i].z * pos[i].z));
            for (int i = 0; i < pos.Length; i++)
            {
                u.Add(fuv != null && i < fuv.Length ? fuv[i] : Vector2.zero);
                v.Add(xf.MultiplyPoint3x4(pos[i]));
                n.Add(nm.MultiplyVector(nrm != null && i < nrm.Length ? nrm[i] : Vector3.up).normalized);
                var cc = col != null && i < col.Length ? col[i] : new Color32(255, 0, 255, 255);
                bool ring = tyre && cc.g > 127; // a lathe tyre's stripe ring (LatheTyre: G = 255)
                byte pid = ring ? IdStripe : id;
                // the ring's G: how far across the print area the vertex is (0 inner edge .. 255 outer edge; CarPaint's merged print reads it)
                byte gg = hub ? cc.g : (byte)0;
                if (ring && tyreOut > 0f) gg = (byte)Mathf.RoundToInt(255f * Mathf.Clamp01((Mathf.Sqrt(pos[i].y * pos[i].y + pos[i].z * pos[i].z) / tyreOut - PrintR0) / (PrintR1 - PrintR0)));
                // B: the back face's AO (CarPaint reads it on the back of a thin part, Cull Off)
                c.Add(new Color32((byte)Mathf.RoundToInt(255f - aoK * (255 - cc.r)), gg, (byte)Mathf.RoundToInt(255f - aoK * (255 - cc.b)), pid));
            }
            foreach (var i in idx) t.Add(o + i);
        }
        // the driver (DriverGeo, driver frame in metres -> body frame): its colours already carry AO (R) and part ID (A)
        public void AddDriver(DriverGeo.Data d)
        {
            int o = v.Count; float k = 1f / DriverGeo.K;
            for (int i = 0; i < d.v.Count; i++) { v.Add(d.v[i] * k); n.Add(d.n[i]); var dc = d.c[i]; dc.b = dc.r; c.Add(dc); u.Add(Vector2.zero); } // (B: back-face AO = its own)
            foreach (var i in d.t) t.Add(o + i);
        }
        public int Count => v.Count;
        public int Tris => t.Count / 3;
        public Mesh Build(string name)
        {
            if (v.Count == 0) return null;
            var m = new Mesh { name = name, indexFormat = v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            m.SetVertices(v); m.SetNormals(n); m.SetColors(c); if (anyU) m.SetUVs(0, u); m.SetTriangles(t, 0); m.RecalculateBounds();
            return m;
        }
    }

    static RivalSet BuildRivalSet(string res)
    {
        var ta = Resources.Load<TextAsset>(res);
        if (ta == null) return null;
        var d = ta.bytes; Resources.UnloadAsset(ta); // the merged meshes are cached: the file is not read again
        if (d.Length < 8 || d[0] != 'F' || d[1] != '2' || d[2] != 'M' || (d[3] != '1' && d[3] != '2')) return null;
        bool hasCol = d[3] == '2'; int o = 4;
        int I() { int x = System.BitConverter.ToInt32(d, o); o += 4; return x; }
        float F() { float x = System.BitConverter.ToSingle(d, o); o += 4; return x; }
        int n = I();
        var set = new RivalSet { far = res.EndsWith("_far") };
        var body = new MergeBuf(); var spin = new MergeBuf[4]; var stat = new MergeBuf[4];
        Vector3 wPiv = DriverGeo.WheelPivotBody; float wPitch = DriverGeo.WheelPitch; // (the driver's hands go on the wheel)
        for (int w = 0; w < 4; w++) { spin[w] = new MergeBuf(); stat[w] = new MergeBuf(); }
        for (int p = 0; p < n; p++)
        {
            int len = I(); string name = System.Text.Encoding.UTF8.GetString(d, o, len); o += len;
            int mid = I(); var piv = new Vector3(F(), F(), F());
            if (name.StartsWith("wheel_")) piv.y = WheelY(name[6] == 'F'); // as CreateFromAsset
            int nv = I(), ni = I();
            var pos = new Vector3[nv]; var nrm = new Vector3[nv]; var idx = new int[ni]; Color32[] col = null;
            for (int i = 0; i < nv; i++) pos[i] = new Vector3(F(), F(), F());
            for (int i = 0; i < nv; i++) nrm[i] = new Vector3(F(), F(), F());
            if (hasCol) { col = new Color32[nv]; for (int i = 0; i < nv; i++) { col[i] = new Color32(d[o], d[o + 1], d[o + 2], d[o + 3]); o += 4; } }
            for (int i = 0; i < ni; i++) idx[i] = I();
            if (name.EndsWith("_tyre")) FitTyre(pos, nrm, idx, name[6] == 'F');
            Compact(ref pos, ref nrm, ref col, idx);
            bool lathe = name.EndsWith("_tyre") && LatheTyre(ref pos, ref nrm, ref col, ref idx, res); // closed, one-sided, stripe ring (G)
            if (!name.StartsWith("wheel_") && !name.StartsWith("steer_")) LowerBody(pos, nrm);
            if (TwoSided(mid, name) && FaceTwins && !lathe) Twin(ref pos, ref nrm, ref col, ref idx); // (else the one rival material culls nothing)
            var at = Matrix4x4.Translate(piv);
            if (name.StartsWith("wheel_"))
            {
                string key = name.Substring(6, 2); int w = System.Array.IndexOf(WheelKeys, key); if (w < 0) continue;
                bool front = key[0] == 'F', tyre = name.EndsWith("_tyre"), steerOnly = name.EndsWith("_hubstatic");
                byte id = tyre ? (front ? IdTyreF : IdTyreR) : (front ? IdHubF : IdHubR); float k = tyre ? 0.45f : 0.7f;
                set.piv[w] = piv;
                if (tyre) { float r = 0; foreach (var q in pos) r = Mathf.Max(r, new Vector2(q.y, q.z).magnitude); set.tyreR[front ? 0 : 1] = r; }
                if (set.far) body.Add(pos, nrm, col, idx, at, id, k);               // far: the wheels stand still in the one mesh
                else if (steerOnly && !front) body.Add(pos, nrm, col, idx, at, id, k); // rear uprights / calipers neither spin nor steer
                else if (steerOnly) stat[w].Add(pos, nrm, col, idx, Matrix4x4.identity, id, k);
                else spin[w].Add(pos, nrm, col, idx, Matrix4x4.identity, id, k); // (the tyre's stripe ring: IdStripe, MergeBuf.Add)
            }
            else if (name.StartsWith("steer_"))
            {
                // rivals never turn it: baked in at its rest pose
                float.TryParse(name.Substring(6), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float pitch);
                body.Add(pos, nrm, col, idx, Matrix4x4.TRS(piv, Quaternion.Euler(pitch, 0, 0), Vector3.one), IdSteer, 0.5f);
                wPiv = piv; wPitch = pitch;
            }
            else
            {
                byte id = mid == 0 ? IdPaint : mid == 1 ? IdWing : mid == 3 ? IdMetal : mid == 6 ? IdLight : IdCarbon;
                float k = mid == 0 ? 0.6f : mid == 1 ? 0.55f : mid == 3 ? 0.7f : mid == 6 ? 0f : 0.75f;
                float[] dsl = name.StartsWith("halo_") ? null : CarDecals.Split(ref pos, ref nrm, ref col, ref idx, mid); // stickers (CarDecals.cs)
                body.Add(pos, nrm, col, idx, at, id, k, CarDecals.Uv(FlapUV(pos, idx), dsl, pos.Length)); // (body parts' pivot is the origin: the flap test's frame)
            }
        }
        // the driver (DriverModel.cs) in the body mesh, hands on the wheel at its rest angle (a rival's wheel never turns):
        // helmet, HANS, suit and arms near (~0.7k triangles, as many as the old sphere helmet), only the helmet far away
        {
            DriverGeo.RestWheel(wPiv, wPitch, out var wp, out var wr);
            var pose = new DriverGeo.Pose(); DriverGeo.Solve(pose, wp, wr, 0, 0, 0);
            body.AddDriver(DriverGeo.Build(set.far ? 0 : 1, pose));
        }
        set.body = body.Build(res + "|rival_body");
        for (int w = 0; w < 4; w++) { set.spin[w] = spin[w].Build(res + "|spin" + w); set.steerOnly[w] = stat[w].Build(res + "|steer" + w); }
        var m = new Material(paintShader) { name = "RivalPaint " + res, enableInstancing = true };
        m.EnableKeyword("_MERGED");
        m.SetColor("_Color", new Color(0.5f, 0.5f, 0.52f)); // (every car sets its own _Color; never the shader's default red)
        m.SetVector("_TyreRad", new Vector4(set.tyreR[0], set.tyreR[1], 0, 0)); m.SetFloat("_Far", set.far ? 1f : 0f);
        if (!FaceTwins) m.SetFloat(CullId, 0f); // (one material for the whole rival: the closed body's back faces are hidden behind its front)
        set.mat = m;
        return set;
    }

    static CarModel CreateMergedRival(string res, Color? paint, Color? stripe)
    {
        if (PaintShader() == null) return null; // the standard-shader fallback has no part IDs: build part by part
        string rkey = FaceTwins ? res : res + "|co"; // (twins or one skin: see FaceTwins)
        if (!rivalCache.TryGetValue(rkey, out var set) || set == null || set.mat == null || set.body == null)
        {
            set = BuildRivalSet(res); if (set == null) return null; rivalCache[rkey] = set;
        }
        var root = new GameObject("Car");
        root.transform.localScale = Vector3.one * RootScale; // as CreateFromAsset
        var cm = root.AddComponent<CarModel>();
        cm.body = new GameObject("Body").transform; cm.body.SetParent(root.transform, false);
        cm.Res = res; cm.rival = true; cm.merged = true; cm.rset = set; cm.mpb = new MaterialPropertyBlock(); cm.tyreR = set.tyreR[0];
        cm.bodyGo = cm.MergedPart("rival_body", cm.body, set.body);
        if (!set.far)
            for (int w = 0; w < 4; w++)
            {
                string key = WheelKeys[w];
                var pivot = new GameObject("WheelPivot_" + key).transform; pivot.SetParent(root.transform, false); pivot.localPosition = set.piv[w];
                var spin = new GameObject("Spin").transform; spin.SetParent(pivot, false);
                if (set.spin[w] != null) cm.MergedPart("wheel_" + key + "_tyre", spin, set.spin[w]); // (name: DamageRefs finds the tyre for a flat)
                if (set.steerOnly[w] != null) cm.MergedPart("wheel_" + key + "_hubstatic", pivot, set.steerOnly[w]);
                if (w < 2) { cm.frontPivots[w] = pivot; cm.frontSpin[w] = spin; } else cm.rearSpin[w - 2] = spin;
            }
        cm.AddRivalLods(); // far-distance levels of detail of the merged meshes (CarLod.cs): drawing only
        // the helmet is in the body mesh; an empty stand-in keeps CarModel.helmet usable
        var h = new GameObject("Helmet").transform; h.SetParent(cm.body, false); h.localPosition = HelmetPos; cm.helmet = h;
        if (rivalDebris == null) { rivalDebris = Kind(Paint(Lin(0.022f, 0.024f, 0.028f), 0.35f, 0.88f, 0.05f, 0.7f, 0.25f), "_CARBON"); rivalDebris.name = "RivalDebris"; }
        cm.debrisSrc = rivalDebris;
        // per-car values: the old per-part materials' defaults until SetLivery / SetStripe / the brakes change them
        cm.mpb.SetVector(LivAId, LinV(paint ?? new Color(0.78f, 0.05f, 0.07f))); cm.mpb.SetVector(LivBId, LinV(new Color(0.93f, 0.93f, 0.94f)));
        cm.mpb.SetVector(LivCId, LinV(new Color(0.1f, 0.1f, 0.11f, 0f))); // a = 0: no livery split until SetLivery
        cm.mpb.SetVector(CarDecals.DecoAId, CarDecals.NoneA); cm.mpb.SetVector(CarDecals.DecoBId, CarDecals.NoneB); // no stickers until SetLivery
        cm.mpb.SetVector(StripeId, LinV(stripe ?? StripeFor(FormulaSim.Compound.Soft))); cm.mpb.SetVector(LightColId, LinV(new Color(0.25f, 0.02f, 0.02f)));
        cm.mpb.SetVector(GlowFId, LinV(Color.black)); cm.mpb.SetVector(GlowRId, LinV(Color.black));
        cm.mpb.SetVector(AxleId, Vector4.zero); cm.mpb.SetVector(TyreWDId, Vector4.zero);
        cm.mpb.SetVector(HelmAId, LinV(new Color(0.93f, 0.93f, 0.94f))); cm.mpb.SetVector(HelmBId, LinV(paint ?? new Color(0.78f, 0.05f, 0.07f)));
        cm.lightState = 0;
        var sh = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(sh.GetComponent<Collider>());
        sh.name = "ContactShadow"; sh.transform.SetParent(root.transform, false);
        sh.transform.localPosition = new Vector3(0, 0.035f, 0.3f); sh.transform.localRotation = Quaternion.Euler(90, 0, 0);
        sh.transform.localScale = new Vector3(2.4f, 5.6f, 1);
        var sr = sh.GetComponent<MeshRenderer>(); sr.sharedMaterial = ContactShadowMat(); sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        PlaceContact(sh.transform); // (over the sky-shade texture's area)
        if (HideBlob) sr.enabled = false;
        AddSunShadow(root, res);
        foreach (var tr in root.GetComponentsInChildren<Transform>(true)) tr.gameObject.layer = LightBake.CarLayer;
        cm.blockBase = cm.blockR.Count;
        cm.Flush();
        return cm;
    }
    GameObject MergedPart(string name, Transform parent, Mesh mesh)
    {
        var go = new GameObject(name); go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = rset.mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; // rivals keep only the soft blob shadow
        blockR.Add(r);
        return go;
    }
    // the per-car values go to the renderers once a frame at most (LateUpdate), and right away when the car is shown
    void Flush()
    {
        mpbDirty = false;
        if (!merged) return;
        for (int i = 0; i < blockR.Count; i++) if (blockR[i] != null) blockR[i].SetPropertyBlock(mpb);
    }
    void LateUpdate() { if (mpbDirty) Flush(); }
    // ghost fade (CarGhost.cs) of a merged rival: an instanced value in the car's own block (a plain _Ghost in a
    // block would split the rivals' instanced draws, and Flush replaces the block anyway)
    static readonly int GhostVId = Shader.PropertyToID("_GhostV");
    public bool IsMerged => merged;
    public void SetGhost(float g) { if (!merged || mpb == null) return; ghostX = g; mpb.SetVector(GhostVId, new Vector4(g, Mathf.Max(flapShown, 0f), 0f, 0f)); Flush(); } // (y: the rear-wing flap, CarModelFlap.cs)
    void OnEnable() { if (merged) Flush(); }
    // a wing is damaged: split the wing pieces off the merged body (+5 draw calls, only while it is damaged)
    void MergedSplit(bool want)
    {
        if (want == mSplit || bodyGo == null) return;
        mSplit = want;
        if (want)
        {
            SplitWings(bodyGo, Res + (FaceTwins ? "|merged" : "|merged|co"), rset.mat, true);
            for (int k = 0; k < dmgPiv.Length; k++)
                if (dmgPiv[k] != null) foreach (var r in dmgPiv[k].GetComponentsInChildren<Renderer>(true)) if (!blockR.Contains(r)) blockR.Add(r);
        }
        else
        {
            // repaired (pit stop, restart): back to the one body mesh
            bodyGo.GetComponent<MeshFilter>().sharedMesh = rset.body; bodyGo.GetComponent<MeshRenderer>().enabled = true;
            foreach (int k in new[] { 0, 1, 4 }) if (dmgPiv[k] != null) Destroy(dmgPiv[k].gameObject);
            for (int k = 0; k < dmgPiv.Length; k++) dmgPiv[k] = null;
            if (blockR.Count > blockBase) blockR.RemoveRange(blockBase, blockR.Count - blockBase);
        }
        RivalLodsFull(want); // the split pieces cull with LOD0 (CarLod.cs); after SplitWings made them
        Flush();
    }

    // A dark, inward-facing tub (floor, side walls, front bulkhead) inside the cockpit. Only shown in the
    // cockpit camera, so the driver never sees through the model to the car's underside or the road.
    static GameObject CockpitTub(Transform body)
    {
        float x0 = -0.34f, x1 = 0.34f, y0 = 0.22f, y1 = 0.5f, z0 = -0.25f, z1 = 1.05f;
        var v = new[] {
            // floor (faces up)
            new Vector3(x0,y0,z0), new Vector3(x0,y0,z1), new Vector3(x1,y0,z1), new Vector3(x1,y0,z0),
            // left wall (faces +x, inward)
            new Vector3(x0,y0,z0), new Vector3(x0,y1,z0), new Vector3(x0,y1,z1), new Vector3(x0,y0,z1),
            // right wall (faces -x)
            new Vector3(x1,y0,z1), new Vector3(x1,y1,z1), new Vector3(x1,y1,z0), new Vector3(x1,y0,z0),
            // front bulkhead (faces -z, toward the driver)
            new Vector3(x0,y0,z1), new Vector3(x0,0.42f,z1), new Vector3(x1,0.42f,z1), new Vector3(x1,y0,z1),
        };
        var t = new int[24];
        for (int q = 0; q < 4; q++) { int b = q * 4, i = q * 6; t[i] = b; t[i + 1] = b + 1; t[i + 2] = b + 2; t[i + 3] = b; t[i + 4] = b + 2; t[i + 5] = b + 3; }
        var m = new Mesh { vertices = v, triangles = t }; m.RecalculateNormals(); m.RecalculateBounds();
        var go = new GameObject("CockpitTub"); go.transform.SetParent(body, false);
        go.AddComponent<MeshFilter>().sharedMesh = m;
        var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = WorldBuilder.Mat(new Color(0.035f, 0.035f, 0.04f), null, 0.15f, 0f);
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        go.SetActive(false);
        return go;
    }

    // ---- fit to a 2026 car. The source model is an F2-size car, scaled up at the root by 3.40 / 3.135 (wheelbase).
    //  * tyres: 705 mm front / 710 mm rear across (the model's were 688 mm). The rubber is stretched outward from the
    //    bead, so the 18" rim keeps its size; the wheel centre goes to the new radius less a 4 mm squash, so every
    //    tyre sits on the road (the fronts floated 6 mm) and its bottom tucks into the contact shadow.
    //  * ride height: the model's floor sat ~13 cm off the road; a 2026 car runs ~5-7 cm. Only the lower body moves
    //    down (floor, nose, front wing, sidepod flanks, diffuser), fading out to nothing at DropY1, so the cockpit,
    //    halo, airbox and rear wing stay exactly where the cockpit camera was fitted. Near each wheel centre the drop
    //    fades out across x towards the upright (linearly in x, so the suspension arms stay straight and still meet
    //    the uprights, which move with the wheel).
    public const float RootScale = 3.40f / 3.135f;
    const float TyreSquash = 0.004f, Drop = 0.045f, DropY0 = 0.30f, DropY1 = 0.52f; // model units (x RootScale = m)
    static readonly Vector2[] AxleZY = { new Vector2(1.724f, 0.32f), new Vector2(-1.411f, 0.32f) };
    static float TyreTarget(bool front) => (front ? 0.705f : 0.710f) * 0.5f / RootScale;
    static float WheelY(bool front) => TyreTarget(front) - TyreSquash;
    // (the normals follow the stretch, so the shoulder keeps its soft roll instead of a lighting kink)
    static void FitTyre(Vector3[] pos, Vector3[] nrm, int[] idx, bool front)
    {
        float R = 0f, rb = float.MaxValue;
        foreach (int i in idx) { float r = new Vector2(pos[i].y, pos[i].z).magnitude; R = Mathf.Max(R, r); rb = Mathf.Min(rb, r); }
        float Rt = TyreTarget(front);
        if (R <= 0f || R >= Rt || rb >= R - 0.02f) return;
        float k = (Rt - rb) / (R - rb);
        for (int i = 0; i < pos.Length; i++)
        {
            float r = new Vector2(pos[i].y, pos[i].z).magnitude; if (r < rb || r < 1e-5f) continue;
            float s = (rb + (r - rb) * k) / r;
            if (nrm != null && i < nrm.Length)
            {
                // inverse transpose of the stretch: radial part / k, round-the-wheel part / s, axle part unchanged
                var n = nrm[i]; float cy = pos[i].y / r, cz = pos[i].z / r, nr = n.y * cy + n.z * cz;
                float ty = (n.y - nr * cy) / s, tz = (n.z - nr * cz) / s; nr /= k;
                nrm[i] = new Vector3(n.x, nr * cy + ty, nr * cz + tz).normalized;
            }
            pos[i].y *= s; pos[i].z *= s;
        }
    }
    // ---- the tyres are rebuilt at load as a clean lathe (Adi, 2026-12-04: "the tyre edges are open in some places", "the
    // rival tyres' red band is out and separate from the tyres"). The source tyre is a decimated mesh cut into strips
    // (tread, both shoulders, sidewalls) whose edges do not meet: hairline cracks along both shoulders and one across the
    // tread showed the road and sky through it. And the compound stripe was a flat ring laid beside the bulging sidewall,
    // so from the front or behind it stood off the tyre as a separate line. Now every tyre (all three models) is a
    // closed lathe of the same shape, measured from the source tyre after FitTyre (half width W, outer radius R, bead
    // radius rb; the shape fitted to car.bytes' tyres within ~1-2 mm: a quarter ellipse at the bead, a short straight
    // sidewall, then a superellipse (n = 2.8) over the shoulder and the crown; rms 1 mm), closed by a liner under the bead (inside
    // the rim), with smooth normals, drawn one-sided (the cracked source was drawn two-sided). The compound stripe (79-86 %
    // of R on both sidewalls, as before) is its own ring of faces ON the sidewall: vertex colour G = 255 (the tyre
    // material paints it with _Color2; MergeBuf makes it part IdStripe on the rivals). AO (vertex R / B) is the source's,
    // averaged round the wheel per profile station (a spinning tyre can't keep a baked AO that varies round it).
    // Triangles per tyre: car 6.6k -> 2.4k, car_lod 3.2k -> 1.1k, car_far 0.6k -> 0.4k (no stripe there: sub-pixel).
    public const float PrintR0 = 0.765f, PrintR1 = 0.90f; // the print area's edges on the sidewall, as fractions of the tyre's outer radius (CarPaint.shader has the same two numbers)
    static bool LatheTyre(ref Vector3[] pos, ref Vector3[] nrm, ref Color32[] col, ref int[] idx, string res)
    {
        bool full = res == "Car/car", far = res != null && res.EndsWith("_far"), band = !far;
        int seg = full ? 48 : far ? 20 : 32;     // faces round the wheel
        int nHalf = full ? 12 : far ? 6 : 8;     // profile segments from the bead to the crown centre
        int nBand = full ? 2 : 1;                // of which across the stripe
        float W = 0f, R = 0f, rb = float.MaxValue;
        foreach (int i in idx) { var q = pos[i]; float r = Mathf.Sqrt(q.y * q.y + q.z * q.z); W = Mathf.Max(W, Mathf.Abs(q.x)); R = Mathf.Max(R, r); rb = Mathf.Min(rb, r); }
        if (W < 0.05f || R < rb + 0.03f) return false; // not the tyre this shape was fitted to: keep it as it is (two-sided)
        float H = R - rb, ea = 0.11f * H, eb = 0.19f * H, rc = rb + 0.235f * H, B = R - rc;
        float r0 = PrintR0 * R, r1 = PrintR1 * R; // the compound print area (CarMicro.cs draws the 2026-style print into it; the Low level paints it solid)
        const float Se = 2.8f; // the superellipse's exponent
        if (r0 <= rc || r1 >= R - 0.2f * B) band = false;
        // 1) the +x half, densely: bead (quarter ellipse), sidewall, shoulder + crown (superellipse); point (x, r), outward normal
        var dp = new List<Vector2>(96); var dn = new List<Vector2>(96);
        const int Ne = 10, Ns = 72;
        for (int k = 0; k <= Ne; k++)
        {
            float t = k * (Mathf.PI * 0.5f / Ne), s = Mathf.Sin(t), c = Mathf.Cos(t);
            dp.Add(new Vector2(W - ea + ea * s, rb + eb - eb * c)); dn.Add(new Vector2(eb * s, -ea * c).normalized);
        }
        var us = new List<float>(Ns + 2);
        for (int k = 0; k <= Ns; k++) us.Add(k * (Mathf.PI * 0.5f / Ns));
        float ub0 = band ? Mathf.Asin(Mathf.Pow((r0 - rc) / B, Se * 0.5f)) : -1f, ub1 = band ? Mathf.Asin(Mathf.Pow((r1 - rc) / B, Se * 0.5f)) : -1f;
        if (band) { us.Add(ub0); us.Add(ub1); us.Sort(); }
        int f0 = -1, f1 = -1;
        foreach (float u in us)
        {
            float c = Mathf.Max(0f, Mathf.Cos(u)), s = Mathf.Max(0f, Mathf.Sin(u));
            float x = W * Mathf.Pow(c, 2f / Se), y = B * Mathf.Pow(s, 2f / Se);
            if (u == ub0 && f0 < 0) f0 = dp.Count; else if (u == ub1 && f1 < 0) f1 = dp.Count;
            dp.Add(new Vector2(x, rc + y));
            var g = new Vector2(Mathf.Pow(x / W, Se - 1f) / W, Mathf.Pow(y / B, Se - 1f) / B); // gradient of |x/W|^n + |y/B|^n
            dn.Add(g.sqrMagnitude > 1e-12f ? g.normalized : new Vector2(1f, 0f));
        }
        // 2) stations along it, spaced by length and by turning alike (round shoulders get more of them), the stripe's
        // edges exactly on stations
        int nd = dp.Count; var cw = new float[nd]; float len = 0f;
        for (int k = 1; k < nd; k++) len += Vector2.Distance(dp[k], dp[k - 1]);
        for (int k = 1; k < nd; k++) cw[k] = cw[k - 1] + Vector2.Distance(dp[k], dp[k - 1]) / len + Vector2.Angle(dn[k], dn[k - 1]) / 180f;
        var sp = new List<Vector2>(nHalf + 1); var sn = new List<Vector2>(nHalf + 1);
        int bs0 = -1, bs1 = -1;
        void Range(float ca, float cb, int n, bool first)
        {
            for (int j = first ? 0 : 1; j <= n; j++)
            {
                float cv = Mathf.Lerp(ca, cb, j / (float)n); int k = 1;
                while (k < nd - 1 && cw[k] < cv) k++;
                float a = cw[k] > cw[k - 1] ? Mathf.Clamp01((cv - cw[k - 1]) / (cw[k] - cw[k - 1])) : 1f;
                sp.Add(Vector2.Lerp(dp[k - 1], dp[k], a)); sn.Add(Vector2.Lerp(dn[k - 1], dn[k], a).normalized);
            }
        }
        float cEnd = cw[nd - 1];
        if (band && f0 > 0 && f1 > f0)
        {
            int rest = Mathf.Max(2, nHalf - nBand);
            int nA = Mathf.Clamp(Mathf.RoundToInt(rest * cw[f0] / (cEnd - (cw[f1] - cw[f0]))), 1, rest - 1);
            Range(0f, cw[f0], nA, true); bs0 = sp.Count - 1;
            Range(cw[f0], cw[f1], nBand, false); bs1 = sp.Count - 1;
            Range(cw[f1], cEnd, rest - nA, false);
            sp[bs0] = dp[f0]; sp[bs1] = dp[f1]; sn[bs0] = dn[f0]; sn[bs1] = dn[f1]; // (exactly on the edges)
        }
        else { band = false; Range(0f, cEnd, nHalf, true); }
        // 3) the whole loop: +x bead -> crown -> -x bead (mirrored), stations m = 0..M-1
        int nh = sp.Count, M = nh * 2 - 1;
        var lp = new Vector2[M]; var ln = new Vector2[M];
        for (int j = 0; j < nh; j++) { lp[j] = sp[j]; ln[j] = sn[j]; lp[M - 1 - j] = new Vector2(-sp[j].x, sp[j].y); ln[M - 1 - j] = new Vector2(-sn[j].x, sn[j].y); }
        bool BandSeg(int m) => band && ((m >= bs0 && m < bs1) || (m >= M - 1 - bs1 && m < M - 1 - bs0)); // segment m -> m + 1
        // the source's AO per station (nearest station in the profile plane)
        var aoR = new float[M]; var aoB = new float[M]; var aoN = new int[M];
        if (col != null)
            foreach (int i in idx)
            {
                var q = pos[i]; var pq = new Vector2(q.x, Mathf.Sqrt(q.y * q.y + q.z * q.z)); int best = 0; float bd = float.MaxValue;
                for (int m = 0; m < M; m++) { float dd = (lp[m] - pq).sqrMagnitude; if (dd < bd) { bd = dd; best = m; } }
                aoR[best] += col[i].r; aoB[best] += col[i].b; aoN[best]++;
            }
        // 4) rings of seg vertices (no seam: no UVs) and the strips between them
        var P = new List<Vector3>(M * seg + 4 * seg); var N = new List<Vector3>(P.Capacity); var C = new List<Color32>(P.Capacity); var T = new List<int>((M + 1) * seg * 6);
        int Ring(Vector2 p, Vector2 n, int m, bool stripe)
        {
            int b0 = P.Count;
            byte ar = aoN[m] > 0 ? (byte)Mathf.RoundToInt(aoR[m] / aoN[m]) : (byte)255, ab = aoN[m] > 0 ? (byte)Mathf.RoundToInt(aoB[m] / aoN[m]) : (byte)255;
            for (int k = 0; k < seg; k++)
            {
                float f = k * (Mathf.PI * 2f / seg), c = Mathf.Cos(f), s = Mathf.Sin(f);
                P.Add(new Vector3(p.x, p.y * c, p.y * s)); N.Add(new Vector3(n.x, n.y * c, n.y * s)); C.Add(new Color32(ar, stripe ? (byte)255 : (byte)0, ab, 255));
            }
            return b0;
        }
        void Strip(int a, int b)
        {
            for (int k = 0; k < seg; k++)
            {
                int k1 = k + 1 == seg ? 0 : k + 1;
                T.Add(a + k); T.Add(b + k); T.Add(a + k1);
                T.Add(a + k1); T.Add(b + k); T.Add(b + k1);
            }
        }
        var mainR = new int[M]; var bandR = new int[M];
        for (int m = 0; m < M; m++)
        {
            bool before = m > 0 && BandSeg(m - 1), after = m < M - 1 && BandSeg(m);
            mainR[m] = (m == 0 || m == M - 1 || !before || !after) ? Ring(lp[m], ln[m], m, false) : -1;
            bandR[m] = before || after ? Ring(lp[m], ln[m], m, true) : -1;
        }
        for (int m = 0; m < M - 1; m++) { bool bs = BandSeg(m); Strip(bs ? bandR[m] : mainR[m], bs ? bandR[m + 1] : mainR[m + 1]); }
        // the liner under the bead closes it: -x bead -> +x bead, facing the axle
        Strip(Ring(lp[M - 1], new Vector2(0f, -1f), M - 1, false), Ring(lp[0], new Vector2(0f, -1f), 0, false));
        pos = P.ToArray(); nrm = N.ToArray(); col = C.ToArray(); idx = T.ToArray();
        return true;
    }
    static void LowerBody(Vector3[] pos, Vector3[] nrm)
    {
        const float band = DropY1 - DropY0;
        for (int i = 0; i < pos.Length; i++)
        {
            var p = pos[i];
            float fy = Mathf.Clamp01((DropY1 - p.y) / band);
            if (fy <= 0f) continue;
            float xs = Mathf.Clamp01((Mathf.Abs(p.x) - 0.20f) / 0.36f), keep = 0f;
            for (int a = 0; a < AxleZY.Length; a++)
            {
                float r = new Vector2(p.z - AxleZY[a].x, p.y - AxleZY[a].y).magnitude;
                keep = Mathf.Max(keep, Mathf.Clamp01((0.31f - r) / 0.06f) * xs);
            }
            float w = 1f - keep;
            pos[i].y = p.y - Drop * fy * w;
            // the band DropY0..DropY1 is stretched vertically: lean its normals to match
            if (p.y > DropY0 && nrm != null && i < nrm.Length) { var n = nrm[i]; n.y /= 1f + Drop / band * w; nrm[i] = n.normalized; }
        }
    }

    // tyres (mid 4) only if LatheTyre could not rebuild them: the source tyre has folded, inward-wound slivers along both
    // shoulders; drawn one-sided they are holes through which the sky showed as white patches on the tyre edge
    static bool TwoSided(int mid, string name) => mid == 1 || mid == 2 || mid == 3 || mid == 4 || mid == 6 || name.StartsWith("steer_");
    // a twin of every triangle facing the other way (thin single-skin parts)
    static void Twin(ref Vector3[] pos, ref Vector3[] nrm, ref Color32[] col, ref int[] idx)
    {
        int nv = pos.Length, ni = idx.Length;
        var pos2 = new Vector3[nv * 2]; var nrm2 = new Vector3[nv * 2]; var idx2 = new int[ni * 2];
        for (int i = 0; i < nv; i++) { pos2[i] = pos[i]; nrm2[i] = nrm[i]; pos2[nv + i] = pos[i]; nrm2[nv + i] = -nrm[i]; }
        if (col != null)
        {
            // the twin facing the other way takes the back face's AO (B) as its own (R)
            var col2 = new Color32[nv * 2];
            for (int i = 0; i < nv; i++) { col2[i] = col[i]; var c = col[i]; col2[nv + i] = new Color32(c.b, c.g, c.r, c.a); }
            col = col2;
        }
        for (int i = 0; i < ni; i += 3)
        {
            idx2[i] = idx[i]; idx2[i + 1] = idx[i + 1]; idx2[i + 2] = idx[i + 2];
            idx2[ni + i] = nv + idx[i]; idx2[ni + i + 1] = nv + idx[i + 2]; idx2[ni + i + 2] = nv + idx[i + 1];
        }
        pos = pos2; nrm = nrm2; idx = idx2;
    }

    // ------------------------------------------------------------------ detail: brakes, tyres, wheel faces, effects
    // drop vertices no triangle uses (only when it saves at least half: the shared vertex lists of the converter)
    static void Compact(ref Vector3[] pos, ref Vector3[] nrm, ref Color32[] col, int[] idx)
    {
        int nv = pos.Length; var map = new int[nv]; int used = 0;
        for (int i = 0; i < nv; i++) map[i] = -1;
        for (int i = 0; i < idx.Length; i++) if (map[idx[i]] < 0) map[idx[i]] = used++;
        if (used * 2 > nv) return;
        var p2 = new Vector3[used]; var n2 = new Vector3[used]; var c2 = col != null ? new Color32[used] : null;
        for (int i = 0; i < nv; i++) { int m = map[i]; if (m < 0) continue; p2[m] = pos[i]; n2[m] = nrm[i]; if (c2 != null) c2[m] = col[i]; }
        for (int i = 0; i < idx.Length; i++) idx[i] = map[idx[i]];
        pos = p2; nrm = n2; col = c2;
    }
    static Material Kind(Material m, string kw) { if (m != null && m.HasProperty("_AO")) m.EnableKeyword(kw); return m; }
    readonly Material[] tyreMat = new Material[2], hubMat = new Material[2], faceMat = new Material[2];
    readonly List<Renderer> faces = new List<Renderer>();
    readonly float[] brakeT = { 250f, 250f }, dust = new float[2], blur = new float[2], lastSpin = { float.NaN, float.NaN };
    float tyreR = 0.33f, lastFeed = -10f; bool rival;
    Vector3 lastPos, vel;

    // brake disc colour by temperature (deg C): nothing below ~500, dark red, then orange, bright orange near 1000
    public static Color BrakeGlow(float t)
    {
        float g = Mathf.Clamp01((t - 500f) / 500f);
        if (g <= 0) return Color.black;
        var c = g < 0.5f ? Color.Lerp(new Color(0.3f, 0.01f, 0f), new Color(1.3f, 0.14f, 0.01f), g * 2f)
                         : Color.Lerp(new Color(1.3f, 0.14f, 0.01f), new Color(2.6f, 1.0f, 0.18f), (g - 0.5f) * 2f);
        return c * Mathf.Clamp01(g * 6f);
    }

    static readonly int GlowId = Shader.PropertyToID("_Glow"), DustId = Shader.PropertyToID("_Dust"), WearId = Shader.PropertyToID("_Wear"),
        DirtId = Shader.PropertyToID("_Dirt"), BlurId = Shader.PropertyToID("_Blur");
    readonly Color[] glowSet = { new Color(-1, 0, 0), new Color(-1, 0, 0) }; readonly float[] dustSet = { -1f, -1f }, tyreSet = { -1f, -1f, -1f, -1f };
    void UpdateBrakeLook(float dt)
    {
        for (int k = 0; k < 2; k++)
        {
            // brake dust builds up slowly with hard (hot) braking; never quite black
            dust[k] = Mathf.Min(0.65f, dust[k] + dt * 0.004f * Mathf.Clamp01((brakeT[k] - 350f) / 650f));
            var glow = BrakeGlow(brakeT[k]);
            // material writes only when the value moved (a cold disc stays black for most of a lap; dust creeps)
            if (glow == glowSet[k] && Mathf.Abs(dust[k] - dustSet[k]) < 0.002f) continue;
            glowSet[k] = glow; dustSet[k] = dust[k];
            if (merged) { mpb.SetVector(k == 0 ? GlowFId : GlowRId, LinV(glow)); mpb.SetVector(AxleId, new Vector4(dust[0], dust[1], 0, 0)); mpbDirty = true; continue; }
            if (hubMat[k] != null && hubMat[k].HasProperty(GlowId)) { hubMat[k].SetColor(GlowId, glow); hubMat[k].SetFloat(DustId, dust[k]); }
            if (faceMat[k] != null) { faceMat[k].SetColor(GlowId, glow); faceMat[k].SetFloat(DustId, dust[k]); }
        }
    }

    // Everything the car shows from its physics state, once per frame (GameManager; see the report for the hook):
    // real brake temperatures (glow, dust), tyre wear and dirt (tread sheen), ERS harvesting (blinking rear lights),
    // plank sparks when bottoming at speed and tyre smoke on lock-up / wheelspin (onTrack: on asphalt, not grass).
    public void Feed(FormulaSim.FormulaCar car, float dt, bool onTrack = true)
    {
        if (car == null) return;
        lastFeed = Time.time;
        for (int w = 0; w < 4; w++) kerbLift[w] = (float)car.wLift[w]; // raised kerbs: the car rides up on them (Apply)
        if (!double.IsNaN(car.brakeTF)) { brakeT[0] = (float)car.brakeTF; brakeT[1] = (float)car.brakeTR; }
        if (dt > 0) UpdateBrakeLook(dt);
        float wF = (float)car.wearF, wR = (float)car.wearR, dF = double.IsNaN(car.dirtF) ? 0 : (float)car.dirtF, dR = double.IsNaN(car.dirtR) ? 0 : (float)car.dirtR;
        if (merged && (Mathf.Abs(wF - tyreSet[0]) > 0.002f || Mathf.Abs(dF - tyreSet[1]) > 0.002f || Mathf.Abs(wR - tyreSet[2]) > 0.002f || Mathf.Abs(dR - tyreSet[3]) > 0.002f))
        {
            tyreSet[0] = wF; tyreSet[1] = dF; tyreSet[2] = wR; tyreSet[3] = dR;
            mpb.SetVector(TyreWDId, new Vector4(wF, dF, wR, dR)); mpbDirty = true;
        }
        if (tyreMat[0] != null && (Mathf.Abs(wF - tyreSet[0]) > 0.002f || Mathf.Abs(dF - tyreSet[1]) > 0.002f || Mathf.Abs(wR - tyreSet[2]) > 0.002f || Mathf.Abs(dR - tyreSet[3]) > 0.002f) && tyreMat[0].HasProperty(WearId))
        {
            tyreSet[0] = wF; tyreSet[1] = dF; tyreSet[2] = wR; tyreSet[3] = dR;
            tyreMat[0].SetFloat(WearId, wF); tyreMat[0].SetFloat(DirtId, dF); tyreMat[1].SetFloat(WearId, wR); tyreMat[1].SetFloat(DirtId, dR);
        }
        FeedFlap((float)car.aeroX); // the rear wing opens on the straights (CarModelFlap.cs)
        float speed = Mathf.Sqrt((float)(car.vx * car.vx + car.vy * car.vy));
        harvesting = !double.IsNaN(car.ersKw) && car.ersKw < -5 && speed > 10f;
        UpdateLights();
        if (car.damage.Any || dmgShown || seenHits != car.damage.hits || dLifeAny) ShowDamage(car, dt, speed);
        if (rival || dt <= 0 || LowDetail) return; // Low: no sparks or smoke (alpha-blended particles near the camera)
        // sparks from the plank: titanium skid blocks scraping the road at speed
        if (car.bottoming && speed > 40f) Sparks(dt, speed);
        // tyre smoke where a tyre is locked or spinning on the asphalt
        if (onTrack && speed > 4f)
        {
            if (car.lockF) for (int i = 0; i < 2; i++) Smoke(frontPivots[i], dt, speed);
            if (car.lockR || car.spinR) for (int i = 0; i < 2; i++) Smoke(rearSpin[i] != null ? rearSpin[i].parent : null, dt, speed);
        }
    }

    // the wheel-face quad: a disc over the rim's outer face, found from the rim's own vertices (wheel frame, x = axle)
    void WheelFace(Transform spin, Vector3[] pos, int nv, float side, bool front)
    {
        var sh = Resources.Load<Shader>("CarWheelFace");
        if (sh == null || !sh.isSupported) return;
        float sg = side >= 0 ? 1f : -1f, xo = float.MinValue;
        for (int i = 0; i < nv; i++) xo = Mathf.Max(xo, pos[i].x * sg);
        float rr = 0; for (int i = 0; i < nv; i++) if (pos[i].x * sg > xo - 0.03f) rr = Mathf.Max(rr, new Vector2(pos[i].y, pos[i].z).magnitude);
        if (rr <= 0.05f) return;
        int k = front ? 0 : 1;
        if (faceMat[k] == null) { faceMat[k] = new Material(sh); faceMat[k].SetColor("_Color", Lin(0.008f, 0.008f, 0.009f)); faceMat[k].SetColor("_Cover", Lin(0.03f, 0.03f, 0.033f)); } // rim, spokes, hub; the brake disc between the spokes (CarWheelFace.shader)
        float x = (xo + 0.004f) * sg;
        // a 32-gon fan (33 vertices, 32 triangles): opaque, no alpha or discard in the shader; uv.x runs along the wheel's z, uv.y along its y
        const int Nf = 32;
        var fv = new Vector3[Nf + 1]; var fu = new Vector2[Nf + 1]; var fn = new Vector3[Nf + 1]; var ft = new int[Nf * 3];
        fv[0] = new Vector3(x, 0f, 0f); fu[0] = new Vector2(0.5f, 0.5f);
        for (int q = 0; q < Nf; q++)
        {
            float t = q * (Mathf.PI * 2f / Nf), cy = Mathf.Cos(t), cz = Mathf.Sin(t); // (y, z) counter-clockwise
            fv[q + 1] = new Vector3(x, rr * cy, rr * cz); fu[q + 1] = new Vector2(0.5f + 0.5f * cz, 0.5f + 0.5f * cy);
        }
        for (int q = 0; q <= Nf; q++) fn[q] = Vector3.right * sg;
        for (int q = 0; q < Nf; q++)
        {
            int q1 = (q + 1) % Nf; // facing outward on either side of the car
            ft[q * 3] = 0; ft[q * 3 + 1] = sg > 0 ? q + 1 : q1 + 1; ft[q * 3 + 2] = sg > 0 ? q1 + 1 : q + 1;
        }
        var m = new Mesh { vertices = fv, uv = fu, normals = fn, triangles = ft };
        m.RecalculateBounds();
        var go = new GameObject("WheelFace"); go.transform.SetParent(spin, false);
        go.AddComponent<MeshFilter>().sharedMesh = m;
        var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = faceMat[k];
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        faces.Add(r);
    }

    // ---- sun shadow: the PROJECTION FORMULA, every graphics level. A copy of the car (car_far's shape: body, wings,
    // halo, tyres and the driver's helmet; positions only, built once and shared) is drawn with CarShadow.shader, which
    // slides every vertex along the sun's ray onto the ground plane under the car (the root's plane: Apply sets the root
    // on the ground, leaning with it): exactly the shadow a ray tracer finds on a flat road, crisp like the real one. The
    // copy keeps only the triangles that can ever shape that shadow (car_shadow_keep.bytes, Tools/Shadow/bake_car_shadow.py:
    // ~10k of car_far's 13k, the same shadow) and one vertex per position. A stencil bit stops overlapping triangles (and
    // two cars' overlapping shadows) darkening twice; the contact quad reads it (CarBlob.shader: the sky the car hides).
    // One draw per near car (the player, near rivals); far rivals (car_far) keep only the contact quad. Off at night, in
    // heavy rain and with the sun on the horizon; it fades out in baked shade and when the car leaves the ground.
    // (The November version faked a penumbra: a lighter rim pushed out round the car, fades with distance and height and
    // the rear wing squashed down. Tested against a ray tracer, each of those only moved it away from the real shadow.)
    public static bool PlanarShadows = true; // (DebugShots psh=0: off, for A/B shots)
    static Mesh shadowMesh; static bool shadowMeshTried;
    static Material planarMat; static bool planarTried;
    static Mesh ShadowMesh()
    {
        if (shadowMeshTried) return shadowMesh;
        shadowMeshTried = true;
        var ta = Resources.Load<TextAsset>("Car/car_far");
        if (ta == null) return null;
        var d = ta.bytes; Resources.UnloadAsset(ta);
        if (d.Length < 8 || d[0] != 'F' || d[1] != '2' || d[2] != 'M' || (d[3] != '1' && d[3] != '2')) return null;
        bool hasCol = d[3] == '2'; int o = 4;
        int I() { int x = System.BitConverter.ToInt32(d, o); o += 4; return x; }
        float F() { float x = System.BitConverter.ToSingle(d, o); o += 4; return x; }
        int n = I(); var buf = new MergeBuf();
        for (int p = 0; p < n; p++)
        {
            int len = I(); string name = System.Text.Encoding.UTF8.GetString(d, o, len); o += len;
            int mid = I(); var piv = new Vector3(F(), F(), F());
            int nv = I(), ni = I();
            bool wheel = name.StartsWith("wheel_");
            // the lights, the steering wheel and the rims / uprights (inside the tyres' outline) add nothing to the outline
            if (mid == 6 || name.StartsWith("steer_") || (wheel && !name.EndsWith("_tyre"))) { o += nv * 24 + (hasCol ? nv * 4 : 0) + ni * 4; continue; }
            if (wheel) piv.y = WheelY(name[6] == 'F'); // as CreateFromAsset
            var pos = new Vector3[nv]; var nrm = new Vector3[nv]; var idx = new int[ni]; Color32[] col = null;
            for (int i = 0; i < nv; i++) pos[i] = new Vector3(F(), F(), F());
            for (int i = 0; i < nv; i++) nrm[i] = new Vector3(F(), F(), F());
            if (hasCol) o += nv * 4;
            for (int i = 0; i < ni; i++) idx[i] = I();
            if (wheel) FitTyre(pos, null, idx, name[6] == 'F');
            Compact(ref pos, ref nrm, ref col, idx);
            if (!wheel) LowerBody(pos, null);
            buf.Add(pos, null, null, idx, Matrix4x4.Translate(piv), 0, 0f);
        }
        int bodyTris = buf.Tris; // (car_far's triangles: the keep list's order)
        {
            // the driver's helmet (the far detail level: only the helmet), as on the rivals
            DriverGeo.RestWheel(DriverGeo.WheelPivotBody, DriverGeo.WheelPitch, out var wp, out var wr);
            var pose = new DriverGeo.Pose(); DriverGeo.Solve(pose, wp, wr, 0, 0, 0);
            buf.AddDriver(DriverGeo.Build(0, pose));
        }
        var full = buf.Build("CarShadowSrc");
        if (full == null) return null;
        var sv = full.vertices; var st = full.triangles;
        Destroy(full);
        // only the triangles that can ever shape the shadow (all of them if the list does not match this copy), and one
        // vertex per position (the split normals' copies are one point here)
        var keep = ShadowKeep(bodyTris);
        var map = new Dictionary<Vector3, int>(sv.Length); var wv = new List<Vector3>(sv.Length); var wt = new List<int>(st.Length);
        for (int t = 0; t < st.Length / 3; t++)
        {
            if (keep != null && t < bodyTris && (keep[t >> 3] & (1 << (t & 7))) == 0) continue;
            for (int k = 0; k < 3; k++)
            {
                var p = sv[st[t * 3 + k]];
                if (!map.TryGetValue(p, out int id)) { id = wv.Count; map.Add(p, id); wv.Add(p); }
                wt.Add(id);
            }
        }
        var m = new Mesh { name = "CarShadow", indexFormat = wv.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
        m.SetVertices(wv); m.SetTriangles(wt, 0); // positions only
        // the shadow reaches up to ~6 m past the car (low sun): wider bounds, or it vanishes as soon as the car is off screen
        m.RecalculateBounds(); var bb = m.bounds; bb.Expand(new Vector3(13f, 2f, 13f) / RootScale); m.bounds = bb;
        m.UploadMeshData(true);
        return shadowMesh = m;
    }
    // car_shadow_keep.bytes: "F2K1", int triangle count, one bit per triangle of car_far's shadow copy (1 = can shape the
    // shadow). Null (keep all) when it is missing or was baked from a different copy.
    static byte[] ShadowKeep(int tris)
    {
        var ta = Resources.Load<TextAsset>("Car/car_shadow_keep");
        if (ta == null) return null;
        var d = ta.bytes; Resources.UnloadAsset(ta);
        int nb = (tris + 7) / 8;
        if (d.Length < 8 + nb || d[0] != 'F' || d[1] != '2' || d[2] != 'K' || d[3] != '1' || System.BitConverter.ToInt32(d, 4) != tris)
        { Debug.LogWarning("CarShadow: car_shadow_keep.bytes does not match car_far (re-run Tools/Shadow/bake_car_shadow.py): full copy"); return null; }
        var k = new byte[nb]; System.Array.Copy(d, 8, k, 0, nb); return k;
    }
    // The practice ghost (PracticeGhost.cs): car_far's body, tyres and the driver's helmet merged into ONE mesh with normals
    // (model units, the root's frame, as ShadowMesh), so the ghost is a single draw. Lights, steering wheel and rims
    // (inside the tyres) are left out. Built once, kept on the GPU only.
    static Mesh ghostMesh; static bool ghostMeshTried;
    public static Mesh GhostMesh()
    {
        if (ghostMeshTried) return ghostMesh;
        ghostMeshTried = true;
        var ta = Resources.Load<TextAsset>("Car/car_far");
        if (ta == null) return null;
        var d = ta.bytes; Resources.UnloadAsset(ta);
        if (d.Length < 8 || d[0] != 'F' || d[1] != '2' || d[2] != 'M' || (d[3] != '1' && d[3] != '2')) return null;
        bool hasCol = d[3] == '2'; int o = 4;
        int I() { int x = System.BitConverter.ToInt32(d, o); o += 4; return x; }
        float F() { float x = System.BitConverter.ToSingle(d, o); o += 4; return x; }
        int n = I(); var buf = new MergeBuf();
        for (int p = 0; p < n; p++)
        {
            int len = I(); string name = System.Text.Encoding.UTF8.GetString(d, o, len); o += len;
            int mid = I(); var piv = new Vector3(F(), F(), F());
            int nv = I(), ni = I();
            bool wheel = name.StartsWith("wheel_");
            if (mid == 6 || name.StartsWith("steer_") || (wheel && !name.EndsWith("_tyre"))) { o += nv * 24 + (hasCol ? nv * 4 : 0) + ni * 4; continue; }
            if (wheel) piv.y = WheelY(name[6] == 'F');
            var pos = new Vector3[nv]; var nrm = new Vector3[nv]; var idx = new int[ni]; Color32[] col = null;
            for (int i = 0; i < nv; i++) pos[i] = new Vector3(F(), F(), F());
            for (int i = 0; i < nv; i++) nrm[i] = new Vector3(F(), F(), F());
            if (hasCol) o += nv * 4;
            for (int i = 0; i < ni; i++) idx[i] = I();
            if (wheel) FitTyre(pos, nrm, idx, name[6] == 'F');
            Compact(ref pos, ref nrm, ref col, idx);
            if (!wheel) LowerBody(pos, nrm);
            buf.Add(pos, nrm, null, idx, Matrix4x4.Translate(piv), 0, 0f);
        }
        {
            DriverGeo.RestWheel(DriverGeo.WheelPivotBody, DriverGeo.WheelPitch, out var wp, out var wr);
            var pose = new DriverGeo.Pose(); DriverGeo.Solve(pose, wp, wr, 0, 0, 0);
            buf.AddDriver(DriverGeo.Build(0, pose));
        }
        var m = buf.Build("CarGhostLap");
        if (m == null) return null;
        m.UploadMeshData(true);
        return ghostMesh = m;
    }
    static Material PlanarMat()
    {
        if (planarTried) return planarMat;
        planarTried = true;
        var s = Resources.Load<Shader>("CarShadow");
        if (s == null || !s.isSupported) return null;
        return planarMat = new Material(s) { name = "CarShadow" };
    }
    // res: the car's model (null: the built-from-code fallback car)
    static void AddSunShadow(GameObject root, string res)
    {
        // far rivals (and shots with psh=0): no sun shadow, so their contact quad takes away all the sky it hides (it
        // stands in for the sun shadow too: _BlobSun y = 0)
        if (!PlanarShadows || (res != null && res.EndsWith("_far"))) { BlobAlone(root); return; }
        var mesh = ShadowMesh(); var mat = PlanarMat();
        if (mesh == null || mat == null) return;
        var go = new GameObject("SunShadow"); go.transform.SetParent(root.transform, false);
        float rs = root.transform.localScale.x; go.transform.localScale = Vector3.one * (rs > 1e-4f ? RootScale / rs : 1f);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        r.enabled = false;
        go.AddComponent<SunShadowFollow>();
    }
    static readonly int BlobSunId = Shader.PropertyToID("_BlobSun");
    static void BlobAlone(GameObject root)
    {
        var b = root.transform.Find("ContactShadow"); var br = b != null ? b.GetComponent<MeshRenderer>() : null;
        if (br == null) return;
        var bp = new MaterialPropertyBlock(); br.GetPropertyBlock(bp); bp.SetVector(BlobSunId, Vector4.zero); br.SetPropertyBlock(bp);
    }
    sealed class SunShadowFollow : MonoBehaviour
    {
        static readonly int PlaneId = Shader.PropertyToID("_ShadowPlane"), SunId = Shader.PropertyToID("_ShadowSun"),
            CarLitId = Shader.PropertyToID("_CarLit");
        MeshRenderer r, blob; MaterialPropertyBlock pb, bpb; Transform car, body; bool isRival, litSet; float lit = 1f; int phase;
        float blobS = -1f, blobOn = -1f;
        void Awake()
        {
            // (CreateFromAsset / CreateMergedRival set body and rival, and add the contact quad, before the shadow is added)
            r = GetComponent<MeshRenderer>(); car = transform.parent; pb = new MaterialPropertyBlock(); bpb = new MaterialPropertyBlock();
            var cm = car != null ? car.GetComponent<CarModel>() : null;
            if (cm != null) { body = cm.body; isRival = cm.rival; }
            var b = car != null ? car.Find("ContactShadow") : null; if (b != null) blob = b.GetComponent<MeshRenderer>();
            phase = Random.Range(0, 4);
        }
        void OnDisable() { litSet = false; }
        // the contact quad's two values (CarBlob.shader): written only when they change (read back first: CarGhost's _Ghost stays)
        void Blob(float strength, float sunOn)
        {
            if (blob == null || (Mathf.Abs(strength - blobS) < 0.01f && Mathf.Abs(sunOn - blobOn) < 0.01f)) return;
            blobS = strength; blobOn = sunOn;
            blob.GetPropertyBlock(bpb); bpb.SetVector(BlobSunId, new Vector4(strength, sunOn, 0f, 0f)); blob.SetPropertyBlock(bpb);
        }
        void LateUpdate()
        {
            if (!LightBake.Active || LightBake.Night || car == null) { r.enabled = false; Blob(0f, 0f); return; }
            Vector3 s = LightBake.ToSun;
            // the sun on the road here: through the cloud (Sky.SunShare ~1.4 on a clear day), none in heavy rain, none
            // right on the horizon (the game's lowest sun is 8 deg: full there). The shadow's darkness itself is the
            // baked shade's (CarShadow.shader): no extra fade with the sun's height (the old one made a low sun's shadow
            // paler than a tree's beside it).
            float sun = Mathf.Clamp01((s.y - 0.05f) / 0.07f) * Mathf.Clamp01(Sky.SunShare / 1.1f) * Mathf.Clamp01((0.95f - Weather.Wetness) / 0.95f);
            var cam = Camera.main;
            if (sun < 0.01f || (cam != null && (cam.transform.position - car.position).sqrMagnitude > 130f * 130f)) { r.enabled = false; litSet = false; Blob(0f, sun); return; }
            Vector3 cp = car.position, n = car.up;
            // the ground under the car (Apply keeps the root on it; anything that lifts the car or its body off it
            // fades the shadow out instead of letting it float, and the plane stays on the ground)
            float gy = WorldBuilder.Height != null ? WorldBuilder.H(cp.x, cp.z) : cp.y;
            float lift = Mathf.Max(0f, cp.y - gy);
            if (body != null) lift += Mathf.Max(0f, Vector3.Dot(body.position - cp, n));
            float a = sun * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.06f, 0.4f, lift)));
            // the car in baked shade (bridges, stands, trees): the player's car has its own (_CarLit, smoothed by
            // GameManager); a rival samples the bake itself, every 4th frame, smoothed
            if (!isRival) lit = Shader.GetGlobalFloat(CarLitId);
            else if (!litSet || (Time.frameCount + phase) % 4 == 0)
            {
                float l = LightBake.Sun(cp.x, cp.z, cp.y + 0.6f);
                lit = !litSet ? l : lit + (l - lit) * Mathf.Min(1f, Time.deltaTime * 16f);
                litSet = true;
            }
            float on = Mathf.Clamp01(lit);
            a *= on;
            Blob(a, sun * on);
            if (a < 0.01f) { r.enabled = false; return; }
            r.enabled = true;
            Vector3 g = new Vector3(cp.x, Mathf.Min(cp.y, gy), cp.z);
            pb.SetVector(PlaneId, new Vector4(n.x, n.y, n.z, -Vector3.Dot(n, g)));
            pb.SetVector(SunId, new Vector4(s.x, s.y, s.z, a));
            r.SetPropertyBlock(pb);
        }
    }

    // contact shade (one quad, one small texture, no lighting): what makes the car sit ON the road. The texture is the
    // SKY the car hides from each road point round it, ray-traced once offline (car_skyshade.bytes,
    // Tools/Shadow/bake_car_shadow.py): near-black under the floor and at the tyres' contact patches, fading to nothing
    // ~1 m round the car. It never moves with the sun, so it is read, not worked out (one read per pixel, as the old
    // hand-drawn blob). CarBlob.shader splits it by the sun shadow's stencil bit (the sky's share of what light is left).
    // The quad covers the texture's area exactly (PlaceContact). ContactTex is the old hand-drawn blob, kept only for a
    // build without the file.
    static Material contactMat;
    static Vector4 contactArea = new Vector4(-1.2f, 1.2f, -2.5f, 3.1f); // x0, x1, z0, z1 (model units, the root's frame)
    public static bool HideBlob; // shot mode only (DebugShots blob=0): no contact quad under any car, for A/B checks
    static Material ContactShadowMat()
    {
        if (contactMat != null) return contactMat;
        // F2/CarBlob (the two stencil passes, the ghost fade: CarGhost.cs); the old material if it is missing
        var blob = Resources.Load<Shader>("CarBlob");
        if (blob != null && blob.isSupported) contactMat = new Material(blob) { name = "CarBlob" };
        else
        {
            var baseMat = Resources.Load<Material>("Shadow");
            if (baseMat == null) return contactMat = WorldBuilder.ShadowMat();
            contactMat = new Material(baseMat);
        }
        contactMat.mainTexture = SkyShadeTex() ?? ContactTex(1f);
        contactMat.mainTexture.wrapMode = TextureWrapMode.Clamp;
        return contactMat;
    }
    // car_skyshade.bytes: "F2A1", int w, int h, float x0, x1, z0, z1, then w x h bytes (255 = no sky at all); rows go up z
    static Texture2D SkyShadeTex()
    {
        var ta = Resources.Load<TextAsset>("Car/car_skyshade");
        if (ta == null) return null;
        var d = ta.bytes; Resources.UnloadAsset(ta);
        if (d.Length < 28 || d[0] != 'F' || d[1] != '2' || d[2] != 'A' || d[3] != '1') return null;
        int w = System.BitConverter.ToInt32(d, 4), h = System.BitConverter.ToInt32(d, 8);
        if (w <= 0 || h <= 0 || d.Length < 28 + w * h) return null;
        var area = new Vector4(System.BitConverter.ToSingle(d, 12), System.BitConverter.ToSingle(d, 16), System.BitConverter.ToSingle(d, 20), System.BitConverter.ToSingle(d, 24));
        var px = new byte[w * h]; System.Array.Copy(d, 28, px, 0, px.Length);
        var t = new Texture2D(w, h, TextureFormat.Alpha8, false, true) { name = "CarSkyShade", filterMode = FilterMode.Bilinear, anisoLevel = 2 };
        t.LoadRawTextureData(px); t.Apply(false, true);
        contactArea = area;
        return t;
    }
    // the contact quad over the texture's area, a hair above the road (as the sun shadow: 2 cm)
    static void PlaceContact(Transform sh)
    {
        var a = contactArea;
        sh.localPosition = new Vector3((a.x + a.y) * 0.5f, 0.02f, (a.z + a.w) * 0.5f);
        sh.localScale = new Vector3(a.y - a.x, a.w - a.z, 1f);
    }
    static Texture2D ContactTex(float softK)
    {
        return WorldBuilder.Tex(96, 224, (u, v, px, py) =>
        {
            float dx = (u - 0.5f) * 2, dy = (v - 0.5f) * 2, d = Mathf.Sqrt(dx * dx * 1.1f + dy * dy * 0.9f);
            float soft = Mathf.Clamp01(1 - d); soft = soft * soft * (3 - 2 * soft) * 0.6f * softK;
            float x = (u - 0.5f) * 2.4f, z = 0.3f + (v - 0.5f) * 5.6f;
            // floor plan: ~0.62 m half width beside the cockpit, tapering into the nose
            float hw = z > 1.1f ? Mathf.Lerp(0.55f, 0.12f, Mathf.Clamp01((z - 1.1f) / 1.5f)) : z < -1.5f ? Mathf.Lerp(0.55f, 0.3f, Mathf.Clamp01((-1.5f - z) / 0.6f)) : 0.62f;
            float ex = Mathf.Abs(x) - hw, ez = Mathf.Max(z - 2.7f, -2.15f - z);
            float out1 = Mathf.Sqrt(Mathf.Max(ex, 0) * Mathf.Max(ex, 0) + Mathf.Max(ez, 0) * Mathf.Max(ez, 0)) + Mathf.Min(Mathf.Max(ex, ez), 0);
            float core = Mathf.Clamp01(1 - (out1 + 0.08f) / 0.2f); core = core * (2 - core) * 0.88f;
            float skirt = Mathf.Clamp01(1 - out1 / 0.35f); skirt = skirt * skirt * 0.4f;
            float noseK = Mathf.Lerp(1f, 0.35f, Mathf.Clamp01((z - 1.2f) / 0.8f)); core *= noseK; skirt *= noseK; // the nose is high: softer
            float patch = 0;
            foreach (var (wx, wz, hx) in new[] { (0.71f, 1.72f, 0.13f), (-0.71f, 1.72f, 0.13f), (0.68f, -1.41f, 0.16f), (-0.68f, -1.41f, 0.16f) })
            {
                float ax = Mathf.Abs(x - wx) - hx, az = Mathf.Abs(z - wz);
                // the patch itself (~12 cm long), hard-edged
                float px2 = ax / 0.04f, pz2 = (az - 0.06f) / 0.05f;
                float q = Mathf.Clamp01(1 - Mathf.Max(px2, pz2));
                // occlusion halo: along the tyre ~40 cm each way, a little to the sides, strongest at the patch
                float hxz = Mathf.Max(ax, 0) / 0.1f, hzz = az / 0.42f, h = Mathf.Clamp01(1 - Mathf.Sqrt(hxz * hxz + hzz * hzz));
                patch = Mathf.Max(patch, Mathf.Max(q * 0.97f, h * h * 0.7f));
            }
            float a = 1 - (1 - soft) * (1 - core) * (1 - skirt) * (1 - patch);
            return new Color32(0, 0, 0, (byte)(Mathf.Clamp01(a) * 250));
        });
    }

    // ---- particles: one spark system and one smoke system per player car, made on first use
    ParticleSystem sparks, smoke; float sparkAcc, smokeAcc; static Shader fxShader; static bool fxTried;
    ParticleSystem MakeFx(string name, bool additive, int max)
    {
        if (LowDetail) return null; // Low: no sparks or smoke at all, damage smoke (flat tyre, bent suspension) included (Tools/Guards/low_no_particles.sh)
        if (!fxTried) { fxTried = true; fxShader = Resources.Load<Shader>("CarFx"); if (fxShader != null && !fxShader.isSupported) fxShader = null; }
        if (fxShader == null) return null;
        var go = new GameObject(name); go.transform.SetParent(transform, false); go.layer = gameObject.layer;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main; main.playOnAwake = false; main.loop = true; main.maxParticles = max;
        main.simulationSpace = ParticleSystemSimulationSpace.World; main.gravityModifier = additive ? 1.3f : -0.03f;
        var em = ps.emission; em.rateOverTime = 0; em.enabled = true;
        var shp = ps.shape; shp.enabled = false;
        var col = ps.colorOverLifetime; col.enabled = true;
        var gr = new Gradient();
        gr.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(additive ? new Color(1f, 0.35f, 0.1f) : Color.white, 1) },
                   new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(additive ? 0.6f : 0.5f, 0.4f), new GradientAlphaKey(0, 1) });
        col.color = gr;
        if (!additive) { var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 0.35f, 1, 1f)); }
        var m = new Material(fxShader);
        m.SetFloat("_Src", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetFloat("_Dst", (float)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
        m.SetFloat("_Soft", additive ? 0.8f : 1.6f);
        var r = go.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        if (additive) { r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = 0.025f; r.lengthScale = 1f; }
        ps.Play();
        return ps;
    }
    void Sparks(float dt, float speed)
    {
        if (sparks == null && (sparks = MakeFx("PlankSparks", true, 48)) == null) return;
        sparkAcc += dt * Mathf.Lerp(40f, 110f, Mathf.InverseLerp(40f, 85f, speed));
        var ep = new ParticleSystem.EmitParams();
        for (; sparkAcc >= 1f; sparkAcc -= 1f)
        {
            // from the plank under the car, flung back and out with part of the car's speed
            ep.position = transform.TransformPoint(new Vector3(Random.Range(-0.15f, 0.15f), 0.02f, Random.Range(-1.3f, 0.5f)));
            ep.velocity = vel * Random.Range(0.45f, 0.75f) + transform.right * Random.Range(-2.5f, 2.5f) + Vector3.up * Random.Range(0.5f, 2.2f);
            ep.startSize = Random.Range(0.025f, 0.045f); ep.startLifetime = Random.Range(0.18f, 0.4f);
            ep.startColor = new Color(1f, Random.Range(0.75f, 0.95f), 0.5f, 1f);
            sparks.Emit(ep, 1);
        }
    }
    void Smoke(Transform wheel, float dt, float speed)
    {
        if (wheel == null) return;
        if (smoke == null && (smoke = MakeFx("TyreSmoke", false, 64)) == null) return;
        smokeAcc += dt * 14f;
        var ep = new ParticleSystem.EmitParams();
        for (; smokeAcc >= 1f; smokeAcc -= 1f)
        {
            ep.position = wheel.position - transform.up * (tyreR * transform.lossyScale.y * 0.85f) + Random.insideUnitSphere * 0.1f;
            ep.velocity = vel * 0.2f + Vector3.up * Random.Range(0.3f, 0.9f) + Random.insideUnitSphere * 0.5f;
            ep.startSize = Random.Range(0.7f, 1.1f); ep.startLifetime = Random.Range(1.0f, 1.7f);
            float g = Random.Range(0.78f, 0.9f); ep.startColor = new Color(g, g, g, 0.32f);
            ep.rotation = Random.Range(0f, 360f);
            smoke.Emit(ep, 1);
        }
    }

    // ------------------------------------------------------------------ damage (FormulaSim.Damage, see Feed)
    // The game sets this from the Damage setting: false = "Off" (nothing shown). "Visual only" and "Full" show it.
    public static bool damageVisuals = true;
    // wing pieces, split off the imported model's carbon / white / paint parts: 0 front wing left, 1 right,
    // 2 left endplate, 3 right endplate (children of the sides), 4 rear wing. Car frame: model -x = the car's left.
    readonly Transform[] dmgPiv = new Transform[5];
    static readonly Vector3[] DmgPivPos = { new Vector3(-0.14f, 0.195f, 2.08f), new Vector3(0.14f, 0.195f, 2.08f), new Vector3(-0.68f, 0.155f, 2.35f), new Vector3(0.68f, 0.155f, 2.35f), new Vector3(0f, 0.72f, -1.8f) }; // (front: lowered with the body, LowerBody)
    static readonly Dictionary<string, Mesh[]> splitCache = new Dictionary<string, Mesh[]>();
    Material debrisSrc;
    // wheels by physics index (0 FL, 1 FR, 2 RL, 3 RR), their rest positions and tyres; toe / camber shown (deg)
    readonly Transform[] wPiv = new Transform[4], wTyre = new Transform[4]; readonly Vector3[] wBase = new Vector3[4];
    readonly float[] wToe = new float[4], wCamber = new float[4];
    bool dmgRefs, wheelDmg, dmgShown; int seenHits = -1; float dmgSmokeAcc;

    static int WingRegion(Vector3 c)
    {
        if (c.z > 2.05f && c.y < 0.5f && Mathf.Abs(c.x) > 0.14f) return Mathf.Abs(c.x) > 0.68f ? (c.x < 0 ? 3 : 4) : (c.x < 0 ? 1 : 2);
        if (c.z < -1.75f && c.y > 0.5f) return 5;
        return 0;
    }
    static Mesh SubMesh(Vector3[] v, Vector3[] n, Color32[] col, int[] tri, List<int> tris, Vector2[] uv = null)
    {
        var map = new int[v.Length]; for (int i = 0; i < map.Length; i++) map[i] = -1;
        var pv = new List<Vector3>(); var pn = new List<Vector3>(); var pc = col != null && col.Length == v.Length ? new List<Color32>() : null; var pt = new List<int>(tris.Count * 3);
        var pu = uv != null && uv.Length == v.Length ? new List<Vector2>() : null; // the rear-wing flap tag (CarModelFlap.cs)
        foreach (int t in tris)
            for (int k = 0; k < 3; k++)
            {
                int a = tri[t + k];
                if (map[a] < 0) { map[a] = pv.Count; pv.Add(v[a]); pn.Add(n[a]); if (pc != null) pc.Add(col[a]); if (pu != null) pu.Add(uv[a]); }
                pt.Add(map[a]);
            }
        var m = new Mesh { indexFormat = pv.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
        m.SetVertices(pv); m.SetNormals(pn); if (pc != null) m.SetColors(pc); if (pu != null) m.SetUVs(0, pu); m.SetTriangles(pt, 0); m.RecalculateBounds();
        return m;
    }
    // split a part into the rest of the car + up to five wing pieces (made once per model and part, then cached)
    void SplitWings(GameObject go, string key, Material mat, bool isRival)
    {
        var mf = go.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) return;
        if (!splitCache.TryGetValue(key, out var parts))
        {
            var src = mf.sharedMesh; var v = src.vertices; var n = src.normals; var col = src.colors32; var tri = src.triangles; var uv = src.uv;
            var lists = new List<int>[6]; for (int k = 0; k < 6; k++) lists[k] = new List<int>();
            bool ids = col != null && col.Length == v.Length; // merged rivals: wheel triangles (IDs 4..9) never go with a wing
            for (int t = 0; t < tri.Length; t += 3)
                lists[ids && col[tri[t]].a >= IdTyreF && col[tri[t]].a <= IdStripe ? 0 : WingRegion((v[tri[t]] + v[tri[t + 1]] + v[tri[t + 2]]) / 3f)].Add(t);
            parts = null;
            if (lists[1].Count + lists[2].Count + lists[3].Count + lists[4].Count + lists[5].Count > 0)
            {
                parts = new Mesh[6];
                for (int k = 0; k < 6; k++) if (lists[k].Count > 0) parts[k] = SubMesh(v, n, col, tri, lists[k], uv);
            }
            splitCache[key] = parts;
        }
        if (parts == null) return;
        mf.sharedMesh = parts[0];
        if (parts[0] == null) go.GetComponent<MeshRenderer>().enabled = false;
        for (int k = 1; k < 6; k++)
        {
            if (parts[k] == null) continue;
            var piv = DmgPivot(k - 1);
            var pg = new GameObject(go.name + "_dmg" + k); pg.transform.SetParent(piv, false); pg.transform.localPosition = -DmgPivPos[k - 1];
            pg.AddComponent<MeshFilter>().sharedMesh = parts[k];
            var pr = pg.AddComponent<MeshRenderer>(); pr.sharedMaterial = mat;
            if (isRival) pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pg.layer = go.layer;
        }
    }
    Transform DmgPivot(int k)
    {
        if (dmgPiv[k] != null) return dmgPiv[k];
        var t = new GameObject("Damage" + k).transform;
        if (k == 2 || k == 3) { var side = DmgPivot(k - 2); t.SetParent(side, false); t.localPosition = DmgPivPos[k] - DmgPivPos[k - 2]; }
        else { t.SetParent(body, false); t.localPosition = DmgPivPos[k]; }
        return dmgPiv[k] = t;
    }
    void DamageRefs()
    {
        dmgRefs = true;
        var piv = new Transform[4];
        for (int i = 0; i < 2; i++)
        {
            // model -x is the car's left (physics +y)
            var f = frontPivots[i]; if (f != null) piv[f.localPosition.x < 0 ? 0 : 1] = f;
            var r = rearSpin[i] != null ? rearSpin[i].parent : null; if (r != null) piv[r.localPosition.x < 0 ? 2 : 3] = r;
        }
        for (int w = 0; w < 4; w++)
        {
            wPiv[w] = piv[w]; if (piv[w] == null) continue;
            wBase[w] = piv[w].localPosition;
            foreach (var tr in piv[w].GetComponentsInChildren<Transform>(true)) if (tr.name == "Tyre" || tr.name.EndsWith("_tyre")) { wTyre[w] = tr; break; }
        }
    }

    // ---- debris: one small pool for all cars, simple ballistic pieces that bounce and settle (no physics engine)
    const int DebrisMax = 18;
    static Transform[] debris; static Vector3[] dVel = new Vector3[DebrisMax], dSpin = new Vector3[DebrisMax]; static float[] dLife = new float[DebrisMax];
    static int dNext, dFrame = -1;
    static bool dLifeAny { get { if (debris == null) return false; for (int i = 0; i < DebrisMax; i++) if (dLife[i] > 0) return true; return false; } }
    static void ThrowDebris(Vector3 at, Vector3 carVel, int count, Material m)
    {
        if (debris == null || debris[0] == null)
        {
            debris = new Transform[DebrisMax];
            for (int i = 0; i < DebrisMax; i++)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(g.GetComponent<Collider>()); g.name = "Debris";
                g.layer = LightBake.CarLayer;
                var r = g.GetComponent<MeshRenderer>(); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (m != null) r.sharedMaterial = m;
                g.SetActive(false); debris[i] = g.transform; dLife[i] = 0;
            }
        }
        for (int c = 0; c < Mathf.Min(6, count); c++)
        {
            int i = dNext; dNext = (dNext + 1) % DebrisMax;
            var t = debris[i]; t.gameObject.SetActive(true);
            t.position = at + Random.insideUnitSphere * 0.25f; t.rotation = Random.rotation;
            t.localScale = new Vector3(Random.Range(0.08f, 0.3f), Random.Range(0.01f, 0.03f), Random.Range(0.05f, 0.18f));
            dVel[i] = carVel * Random.Range(0.4f, 0.8f) + Random.insideUnitSphere * 4f + Vector3.up * Random.Range(1.5f, 4.5f);
            dSpin[i] = Random.insideUnitSphere * 720f; dLife[i] = Random.Range(3f, 5f);
        }
    }
    static void StepDebris(float dt)
    {
        if (debris == null || debris[0] == null || dFrame == Time.frameCount || dt <= 0) return;
        dFrame = Time.frameCount;
        for (int i = 0; i < DebrisMax; i++)
        {
            if (dLife[i] <= 0) continue;
            var t = debris[i];
            dLife[i] -= dt;
            if (dLife[i] <= 0) { t.gameObject.SetActive(false); continue; }
            dVel[i] += UnityEngine.Physics.gravity * dt;
            // carbon pieces are light and flat: air slows them hard
            dVel[i] *= 1f / (1f + dt * (0.6f + 0.02f * dVel[i].magnitude));
            var p = t.position + dVel[i] * dt; float ground = (WorldBuilder.Height != null ? (float)WorldBuilder.Height.SampleBelow(p.x, p.z, t.position.y) : 0f) + 0.01f; // (under a bridge: the road below, not the deck)
            if (p.y < ground) { p.y = ground; dVel[i] = new Vector3(dVel[i].x * 0.6f, -dVel[i].y * 0.3f, dVel[i].z * 0.6f); dSpin[i] *= 0.6f; if (dVel[i].sqrMagnitude < 0.3f) dVel[i] = Vector3.zero; }
            t.position = p;
            if (dSpin[i].sqrMagnitude > 1f) t.rotation = Quaternion.Euler(dSpin[i] * dt) * t.rotation;
        }
    }

    // show the car's damage: wing pieces droop, twist and come off, bent wheels, flat tyres, debris, smoke
    void ShowDamage(FormulaSim.FormulaCar car, float dt, float speed)
    {
        if (!dmgRefs) DamageRefs();
        var d = damageVisuals ? car.damage : default(FormulaSim.Damage);
        dmgShown = d.Any;   // once clean again (repaired, restarted, setting off) one more pass puts every piece back
        if (merged) MergedSplit(d.WingsDamaged); // rivals: wing pieces split off only while a wing is damaged
        StepDebris(dt);
        // a new hit: debris from where it landed (model: -x = left, +z = ahead)
        if (seenHits < 0) seenHits = car.damage.hits;
        if (car.damage.hits != seenHits)
        {
            seenHits = car.damage.hits;
            if (damageVisuals && d.lastSize > 0.12)
                ThrowDebris(transform.TransformPoint(new Vector3(-(float)d.lastY, 0.25f, (float)d.lastX) / Mathf.Max(0.01f, transform.lossyScale.x)), vel, Mathf.Clamp(Mathf.RoundToInt((float)d.lastSize * 8f), 1, 6), debrisSrc);
        }
        // front wing sides (0 left, 1 right): droop at the tip, swept back; endplate gone from 0.4, the side from 0.85
        for (int k = 0; k < 2; k++)
        {
            float dm = (float)(k == 0 ? d.wingFL : d.wingFR), sx = k == 0 ? -1f : 1f;
            if (dmgPiv[k] != null)
            {
                dmgPiv[k].gameObject.SetActive(dm < 0.85f);
                dmgPiv[k].localPosition = DmgPivPos[k] + new Vector3(0, -0.03f * dm, -0.06f * dm);
                dmgPiv[k].localRotation = Quaternion.Euler(6f * dm, sx * 9f * dm, -sx * 14f * dm);
            }
            if (dmgPiv[k + 2] != null) { dmgPiv[k + 2].gameObject.SetActive(dm < 0.4f); dmgPiv[k + 2].localRotation = Quaternion.Euler(0, sx * 25f * dm, -sx * 20f * dm); }
        }
        if (dmgPiv[4] != null)
        {
            float dm = (float)d.wingRear;
            dmgPiv[4].gameObject.SetActive(dm < 0.9f);
            dmgPiv[4].localRotation = Quaternion.Euler(-12f * dm, 4f * dm, 9f * dm);
            dmgPiv[4].localPosition = DmgPivPos[4] + new Vector3(0, -0.05f * dm, 0);
        }
        // bent suspension: the wheel toes out and leans; a flat tyre sits on its rim
        wheelDmg = false;
        for (int w = 0; w < 4; w++)
        {
            float su = (float)d.Susp(w), sx = (w & 1) == 0 ? -1f : 1f, fl = Mathf.Min(1f, (float)d.Punct(w));
            wToe[w] = sx * 6f * su; wCamber[w] = sx * 7f * su;   // exaggerated against the physics' 1.5 deg so it reads
            if (su > 0) wheelDmg = true;
            if (wPiv[w] != null) wPiv[w].localPosition = wBase[w] + Vector3.down * (tyreR * 0.14f * fl);
            if (wTyre[w] != null) wTyre[w].localScale = fl > 0 ? new Vector3(1.06f, 1f - 0.14f * fl, 1f - 0.14f * fl) : Vector3.one;
        }
        if (!wheelDmg) for (int w = 2; w < 4; w++) if (wPiv[w] != null) wPiv[w].localRotation = Quaternion.identity; // (fronts: Apply)
        // smoke from a badly damaged car (broken floor or suspension rubbing, a shredding tyre)
        float heavy = Mathf.Max((float)d.floor - 0.4f, Mathf.Max(Mathf.Max((float)d.suspFL, (float)d.suspFR), Mathf.Max((float)d.suspRL, (float)d.suspRR)) - 0.6f);
        bool flat = d.Punctured;
        if (dt > 0 && (heavy > 0 || flat) && speed > 3f)
        {
            if (smoke == null && (smoke = MakeFx("TyreSmoke", false, 64)) == null) return;
            dmgSmokeAcc += dt * (flat ? 10f : 4f + 10f * heavy);
            var ep = new ParticleSystem.EmitParams();
            for (; dmgSmokeAcc >= 1f; dmgSmokeAcc -= 1f)
            {
                int w = flat ? (d.punctFL > 0 ? 0 : d.punctFR > 0 ? 1 : d.punctRL > 0 ? 2 : 3) : -1;
                ep.position = (w >= 0 && wPiv[w] != null ? wPiv[w].position : transform.TransformPoint(0, 0.3f, -1.2f)) + Random.insideUnitSphere * 0.15f;
                ep.velocity = vel * 0.15f + Vector3.up * Random.Range(0.4f, 1.0f) + Random.insideUnitSphere * 0.4f;
                ep.startSize = Random.Range(0.6f, 1.0f); ep.startLifetime = Random.Range(0.9f, 1.5f);
                float g = flat ? Random.Range(0.75f, 0.85f) : Random.Range(0.35f, 0.5f); ep.startColor = new Color(g, g, g, 0.3f);
                ep.rotation = Random.Range(0f, 360f);
                smoke.Emit(ep, 1);
            }
        }
    }

    int hfLeg = -1; // the track point the car is on, for its height at a bridge crossing (HeightField.SampleAlong)
    readonly float[] kerbLift = new float[4]; // m each tyre is lifted by a raised kerb (FormulaCar.wLift, from Feed)
    // physics -> visuals. heading: rad CCW from +x (physics); delta: + = left; spin: wheel angle (rad)
    public void Apply(double x, double y, double heading, double delta, double frontSpinRad, double rearSpinRad, double axLong, double ay)
    {
        bool onKerb = kerbLift[0] + kerbLift[1] + kerbLift[2] + kerbLift[3] > 0f && Time.time - lastFeed < 0.25f;
        if (WorldBuilder.Height == null && !onKerb)
        {
            transform.position = new Vector3((float)x, 0, (float)y);
            transform.rotation = Quaternion.Euler(0, 90f - (float)(heading * Mathf.Rad2Deg), 0);
        }
        else
        {
            // on hills: sit on the ground and lean with it
            float ch = (float)System.Math.Cos(heading), sh = (float)System.Math.Sin(heading), h0 = 0f, sf = 0f, ss = 0f;
            var hf = WorldBuilder.Height;
            if (hf != null)
            {
                // (on a bridge or under it, the level of the leg the car drives along: hfLeg keeps the car's own track
                // point, so at Suzuka's crossing it never takes the other road's height for a frame)
                h0 = (float)hf.SampleAlong(x, y, ch, sh, ref hfLeg);
                sf = (float)(hf.SampleAlong(x + ch * 1.7, y + sh * 1.7, ch, sh, ref hfLeg) - hf.SampleAlong(x - ch * 1.7, y - sh * 1.7, ch, sh, ref hfLeg)) / 3.4f;   // slope ahead
                ss = (float)(hf.SampleAlong(x + sh * 0.8, y - ch * 0.8, ch, sh, ref hfLeg) - hf.SampleAlong(x - sh * 0.8, y + ch * 0.8, ch, sh, ref hfLeg)) / 1.6f;   // slope to the right
            }
            // a raised kerb under some tyres (Track.KerbLift, the profile the kerb mesh is built with): the car rides
            // up on them, tilted across and along by the lift difference (over the 1.6 m track and the 3.4 m wheelbase)
            if (onKerb)
            {
                h0 += (kerbLift[0] + kerbLift[1] + kerbLift[2] + kerbLift[3]) * 0.25f;
                ss += (kerbLift[1] + kerbLift[3] - kerbLift[0] - kerbLift[2]) * 0.5f / 1.6f;
                sf += (kerbLift[0] + kerbLift[1] - kerbLift[2] - kerbLift[3]) * 0.5f / 3.4f;
            }
            var fwd = new Vector3(ch, sf, sh); var right = new Vector3(sh, ss, -ch);
            transform.position = new Vector3((float)x, h0, (float)y);
            transform.rotation = Quaternion.LookRotation(fwd, Vector3.Cross(fwd, right));
        }
        // body pitch/roll from g-forces: nose dives under braking, rolls to the outside in corners
        body.localRotation = Quaternion.Euler(Mathf.Clamp((float)-axLong * 0.09f, -1.7f, 1.7f), 0, Mathf.Clamp((float)-ay * 0.07f, -1.7f, 1.7f));
        float steer = -(float)(delta * Mathf.Rad2Deg);
        if (!wheelDmg) foreach (var p in frontPivots) { if (p != null) p.localRotation = Quaternion.Euler(0, steer, 0); }
        else
            for (int w = 0; w < 4; w++)
                if (wPiv[w] != null) wPiv[w].localRotation = Quaternion.Euler(0, (w < 2 ? steer : 0) + wToe[w], wCamber[w]);
        foreach (var s in frontSpin) if (s != null) s.localRotation = Quaternion.Euler((float)(frontSpinRad * Mathf.Rad2Deg), 0, 0);
        foreach (var s in rearSpin) if (s != null) s.localRotation = Quaternion.Euler((float)(rearSpinRad * Mathf.Rad2Deg), 0, 0);
        float dt = Time.deltaTime;
        if (dt > 0)
        {
            vel = Vector3.Lerp(vel, (transform.position - lastPos) / dt, (transform.position - lastPos).sqrMagnitude > 100f ? 0f : Mathf.Min(1f, dt * 10f));
            lastPos = transform.position;
            // wheel blur from how far the wheel turns per frame (the eye sees the spokes strobe above ~0.3 rad per frame)
            if (faces.Count > 0)
            {
                // Low: the wheel faces (transparent quads over the rims) are off
                if (facesOff != LowDetail) { facesOff = LowDetail; foreach (var fr in faces) if (fr != null) fr.enabled = !facesOff; }
                for (int k = 0; k < 2 && !facesOff; k++)
                {
                    float ang = k == 0 ? (float)frontSpinRad : (float)rearSpinRad; // (no per-frame array)
                    float step = float.IsNaN(lastSpin[k]) ? 0 : Mathf.Abs(Mathf.DeltaAngle(lastSpin[k] * Mathf.Rad2Deg, ang * Mathf.Rad2Deg)) * Mathf.Deg2Rad;
                    lastSpin[k] = ang;
                    blur[k] = Mathf.Lerp(blur[k], Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.1f, 0.38f, step)), Mathf.Min(1f, dt * 8f));
                    if (faceMat[k] != null) faceMat[k].SetFloat(BlurId, blur[k]);
                }
            }
        }
    }
}
