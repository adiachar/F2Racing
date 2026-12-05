// MenuStripes.cs — Home's backdrop behind the 3D driver (MenuUI.Draw; "F · Soft dark"): two thin livery lines right of
// the driver (the accent colour, UiKit.Team, and mid grey #5A5C63), leaning like italics (22°) from above the top of the
// screen to below the bottom and passing behind the next-race card, and a dark grey floor ellipse (#212328, UiKit.Chip)
// under his feet, so he stands on the plain page. They must be BEHIND him, so they are 3D, not IMGUI:
//  * the lines: one small mesh (2 bands, each with a 1-pixel soft edge on its slanted sides; 16 vertices) parented to
//    the studio camera at 30 m (the driver stands at ~6 m); positions come from the screen (units of UiKit.U from the
//    screen's centre, where the driver stands), so they sit where the mockup has them on any aspect; rebuilt only when
//    the screen size, the camera's field of view or the accent changes.
//  * the floor: a flat ellipse (with a soft rim) lying on the studio floor round the driver's feet, parented to the
//    studio root, so the camera's perspective squashes it as the mockup draws it.
// Both are drawn in the Background queue with the unlit vertex-colour Sprites/Default (always in builds; no depth
// write), lines first, then the floor, then the driver over them. Menu only: the studio (and these with it) is destroyed
// before a race (MenuStudio.Release); nothing runs per frame but a compare.
using UnityEngine;

public sealed class MenuStripes
{
    const float Depth = 30f, Lean = 22f;
    // the lines: centre (units from the screen centre at mid-height) and width (units); the mockup's 34 / 10 px lines
    // at 800 / 846 px of 1200 x 540
    static readonly float[] Centre = { 156.7f, 181.3f }, Wide = { 24.6f, 7.2f };
    // the floor ellipse: half-widths on the floor (m; the mockup's 250 x 30 px at the driver's feet)
    const float FloorX = 0.76f, FloorZ = 0.52f;

    GameObject go, floor; Mesh mesh, floorMesh; Material mat, floorMat; Camera cam;
    int builtW, builtH; float builtFov = -1f; Color builtTeam;
    readonly Vector3[] v = new Vector3[16]; readonly Color[] col = new Color[16]; readonly int[] tri = new int[36];

    // once a frame (Repaint) while the studio is alive: on = the page shows the backdrop
    public void Sync(Camera studioCam, bool on)
    {
        if (studioCam == null) return;
        if (go == null || cam != studioCam) { if (!on) return; Create(studioCam); if (go == null) return; }
        if (go.activeSelf != on) { go.SetActive(on); if (floor != null) floor.SetActive(on); }
        if (!on) return;
        if (Screen.width != builtW || Screen.height != builtH || !Mathf.Approximately(cam.fieldOfView, builtFov) || builtTeam != UiKit.Team) Build();
    }

    static Material Mat(int queue)
    {
        var sh = Shader.Find("Sprites/Default");
        return sh == null ? null : new Material(sh) { hideFlags = HideFlags.HideAndDontSave, renderQueue = queue }; // Background: before the driver
    }

    static GameObject Holder(string name, Transform parent, Mesh m, Material mt)
    {
        var g = new GameObject(name);
        g.layer = MenuStudio.Layer;
        g.transform.SetParent(parent, false);
        g.transform.localPosition = Vector3.zero; g.transform.localRotation = Quaternion.identity;
        g.AddComponent<MeshFilter>().sharedMesh = m;
        var mr = g.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mt;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
        mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        return g;
    }

    void Create(Camera c)
    {
        cam = c;
        if (mat == null) mat = Mat(1000);
        if (floorMat == null) floorMat = Mat(1001);
        if (mat == null || floorMat == null) return;
        if (mesh == null) { mesh = new Mesh { name = "MenuStripes", hideFlags = HideFlags.HideAndDontSave }; mesh.MarkDynamic(); }
        if (floorMesh == null) floorMesh = FloorMesh();
        go = Holder("MenuStripes", c.transform, mesh, mat);
        // the floor lies round the driver's feet: the studio root's origin (the camera's parent)
        if (c.transform.parent != null)
        {
            floor = Holder("MenuFloor", c.transform.parent, floorMesh, floorMat);
            floor.transform.localPosition = new Vector3(0f, 0.002f, 0f);
        }
        builtW = builtH = -1;
    }

    // a flat ellipse in the floor plane: a solid centre and a thin soft rim (made once)
    static Mesh FloorMesh()
    {
        const int N = 64;
        var vv = new Vector3[1 + 2 * N]; var cc = new Color[vv.Length]; var tt = new int[N * 9];
        Color f = UiKit.Chip.linear, f0 = f; f0.a = 0f;
        vv[0] = Vector3.zero; cc[0] = f;
        for (int i = 0; i < N; i++)
        {
            float a = i * Mathf.PI * 2f / N, ca = Mathf.Cos(a), sa = Mathf.Sin(a);
            vv[1 + i] = new Vector3(ca * FloorX, 0f, sa * FloorZ); cc[1 + i] = f;
            vv[1 + N + i] = new Vector3(ca * (FloorX + 0.03f), 0f, sa * (FloorZ + 0.03f)); cc[1 + N + i] = f0;
        }
        int t = 0;
        for (int i = 0; i < N; i++)
        {
            int j = (i + 1) % N;
            tt[t++] = 0; tt[t++] = 1 + j; tt[t++] = 1 + i;
            tt[t++] = 1 + i; tt[t++] = 1 + j; tt[t++] = 1 + N + j;
            tt[t++] = 1 + i; tt[t++] = 1 + N + j; tt[t++] = 1 + N + i;
        }
        var m = new Mesh { name = "MenuFloor", hideFlags = HideFlags.HideAndDontSave };
        m.vertices = vv; m.colors = cc; m.triangles = tt; m.RecalculateBounds();
        return m;
    }

    void Build()
    {
        if (mesh == null || cam == null) return;
        builtW = Screen.width; builtH = Screen.height; builtFov = cam.fieldOfView; builtTeam = UiKit.Team;
        float W = builtW, H = builtH, tanV = Mathf.Tan(builtFov * 0.5f * Mathf.Deg2Rad), aspect = W / Mathf.Max(1f, H);
        float lean = Mathf.Tan(Lean * Mathf.Deg2Rad), over = H * 0.08f, aa = 1.2f; // above / below the screen; soft edge (px)
        Color[] bands = { UiKit.Team.linear, UiKit.RuleStrong.linear };
        int vi = 0, ti = 0;
        for (int b = 0; b < 2; b++)
        {
            float xc = W * 0.5f + UiKit.U(Centre[b]), hw = UiKit.U(Wide[b]) * 0.5f;
            float yT = -over, yB = H + over;
            float shT = lean * (H * 0.5f - yT), shB = lean * (H * 0.5f - yB); // the top leans right, the bottom left
            // 4 columns per band at each end: soft-left-out, left, right, soft-right-out
            float[] xs = { -hw - aa, -hw, hw, hw + aa };
            int first = vi;
            for (int k = 0; k < 4; k++)
            {
                Color c = bands[b]; if (k == 0 || k == 3) c.a = 0f;
                v[vi] = ToCam(xc + shT + xs[k], yT, W, H, tanV, aspect); col[vi++] = c;
                v[vi] = ToCam(xc + shB + xs[k], yB, W, H, tanV, aspect); col[vi++] = c;
            }
            // 3 quads across (soft, solid, soft): top k / bottom k = first + 2k / first + 2k + 1
            for (int k = 0; k < 3; k++)
            {
                int t0 = first + 2 * k, b0 = t0 + 1, t1 = t0 + 2, b1 = t0 + 3;
                tri[ti++] = t0; tri[ti++] = t1; tri[ti++] = b0;
                tri[ti++] = t1; tri[ti++] = b1; tri[ti++] = b0;
            }
        }
        mesh.Clear();
        mesh.vertices = v; mesh.colors = col; mesh.triangles = tri;
        mesh.bounds = new Bounds(new Vector3(0f, 0f, Depth), new Vector3(Depth * 8f, Depth * 8f, 2f));
    }

    // the left edge (GUI x) of the leftmost line at GUI height y: 2D content on Home keeps to the left of it
    public static float ClearLeftOf(float y) =>
        Screen.width * 0.5f + UiKit.U(Centre[0] - Wide[0] * 0.5f) + Mathf.Tan(Lean * Mathf.Deg2Rad) * (Screen.height * 0.5f - y);

    // a GUI pixel (y down) to the camera's local frame at the lines' depth
    static Vector3 ToCam(float px, float py, float W, float H, float tanV, float aspect) =>
        new Vector3((px / W * 2f - 1f) * tanV * aspect * Depth, (1f - py / H * 2f) * tanV * Depth, Depth);
}
