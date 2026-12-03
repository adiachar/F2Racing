// MenuStripes.cs — Option B's livery stripes behind the 3D driver on Home (MenuUI.Draw): a wide band in the team red,
// a black band and a thin yellow band, leaning like italics (22°), from above the top of the screen to below the bottom,
// just left of and through the driver. They must be BEHIND him, so they are 3D, not IMGUI: one small mesh (3 bands,
// each with a 1-pixel soft edge on its slanted sides; 30 vertices) parented to the studio camera at 30 m (the driver
// stands at ~6 m) on the studio's layer, drawn in the Background queue with the unlit vertex-colour Sprites/Default
// (always in builds; no depth write, so the driver draws over them). Positions come from the screen (units of
// UiKit.U from the screen's centre, where the driver stands), so they sit where the mockup has them on any aspect;
// the mesh is rebuilt only when the screen size or the camera's field of view changes. Menu only: the studio
// camera (and these with it) is destroyed before a race (MenuStudio.Release); nothing runs per frame but a compare.
using UnityEngine;

public sealed class MenuStripes
{
    const float Depth = 30f, Lean = 22f;
    // the bands: centre (units from the screen centre at mid-height) and width (units); the mockup's 120 / 46 / 18 px
    // bands at 470 / 610 / 676 px of 1200 x 540
    static readonly float[] Centre = { -50.6f, 23.8f, 61.4f }, Wide = { 86.7f, 33.2f, 13f };

    GameObject go; Mesh mesh; Material mat; Camera cam;
    int builtW, builtH; float builtFov = -1f; Color builtTeam;
    readonly Vector3[] v = new Vector3[30]; readonly Color[] col = new Color[30]; readonly int[] tri = new int[54];

    // once a frame (Repaint) while the studio is alive: on = the page shows the stripes
    public void Sync(Camera studioCam, bool on)
    {
        if (studioCam == null) return;
        if (go == null || cam != studioCam) { if (!on) return; Create(studioCam); if (go == null) return; }
        if (go.activeSelf != on) go.SetActive(on);
        if (!on) return;
        if (Screen.width != builtW || Screen.height != builtH || !Mathf.Approximately(cam.fieldOfView, builtFov) || builtTeam != UiKit.Team) Build();
    }

    void Create(Camera c)
    {
        cam = c;
        if (mat == null)
        {
            var sh = Shader.Find("Sprites/Default");
            if (sh == null) return;
            mat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 1000 }; // Background: before the driver
        }
        if (mesh == null) { mesh = new Mesh { name = "MenuStripes", hideFlags = HideFlags.HideAndDontSave }; mesh.MarkDynamic(); }
        go = new GameObject("MenuStripes");
        go.layer = MenuStudio.Layer;
        go.transform.SetParent(c.transform, false);
        go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
        mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        builtW = builtH = -1;
    }

    void Build()
    {
        if (mesh == null || cam == null) return;
        builtW = Screen.width; builtH = Screen.height; builtFov = cam.fieldOfView; builtTeam = UiKit.Team;
        float W = builtW, H = builtH, tanV = Mathf.Tan(builtFov * 0.5f * Mathf.Deg2Rad), aspect = W / Mathf.Max(1f, H);
        float lean = Mathf.Tan(Lean * Mathf.Deg2Rad), over = H * 0.08f, aa = 1.2f; // above / below the screen; soft edge (px)
        Color[] bands = { UiKit.Team.linear, UiKit.Ink.linear, UiKit.Yellow.linear };
        int vi = 0, ti = 0;
        for (int b = 0; b < 3; b++)
        {
            float xc = W * 0.5f + UiKit.U(Centre[b]), hw = UiKit.U(Wide[b]) * 0.5f;
            float yT = -over, yB = H + over;
            float shT = lean * (H * 0.5f - yT), shB = lean * (H * 0.5f - yB); // the top leans right, the bottom left
            // 6 columns per band at each end: soft-left-out, left, right, soft-right-out (2 + 2 + 2 vertices across)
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
            vi = first + 10; // (10 slots per band, 8 used)
        }
        mesh.Clear();
        mesh.vertices = v; mesh.colors = col; mesh.triangles = tri;
        mesh.bounds = new Bounds(new Vector3(0f, 0f, Depth), new Vector3(Depth * 8f, Depth * 8f, 2f));
    }

    // the left edge (GUI x) of the leftmost band at GUI height y: 2D content on Home keeps to the left of it
    public static float ClearLeftOf(float y) =>
        Screen.width * 0.5f + UiKit.U(Centre[0] - Wide[0] * 0.5f) + Mathf.Tan(Lean * Mathf.Deg2Rad) * (Screen.height * 0.5f - y);

    // a GUI pixel (y down) to the camera's local frame at the stripes' depth
    static Vector3 ToCam(float px, float py, float W, float H, float tanV, float aspect) =>
        new Vector3((px / W * 2f - 1f) * tanV * aspect * Depth, (1f - py / H * 2f) * tanV * Depth, Depth);
}
