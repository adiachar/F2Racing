// CarMirrors.cs — live rear-view mirrors on the player's car, High and Ultra graphics (Lower levels keep the dark glass
// with a fixed sky / road split: CarPaint's mirror branch, no cost).
//
// One small camera at the driver's head looks back over the car (both mirrors' views side by side, ~100 degrees across)
// into one render texture: no MSAA, 120 m far plane, no shadows. It is drawn only while the main camera sits at the
// cockpit / halo position (from the chase or TV views the mirrors are a few pixels), and only every second frame
// (30 Hz at 60 fps). Ultra: 384 x 96, everything the main camera draws. High (graphics levels plan step 3, Dec 2026):
// 256 x 64, the trackside (Default layer: road, kerbs, barriers, scenery) only within 40 m, the cars to the far plane,
// the sky as the clear, the LODs picked for the mirror's real size (6 % of the LOD bias while it is drawn) and the
// player's own body left out (its rear tyres stay). CarPaint's mirror glass (the "metal" part's faces at |x| > 0.45, object y 0.702 .. 0.745)
// reads its half of the texture (_F2MirrorTex, _F2MirrorOn 1), flipped as a mirror flips, and shows it as the glass's
// final colour (the texture already holds the graded world: no second grade). Nothing per frame allocates; off = one
// bool test. DebugShots himirror=0 keeps High's mirrors off (A/B).
using UnityEngine;

public class CarMirrors : MonoBehaviour
{
    const int W = 384, H = 96;          // Ultra
    const int HighW = 256, HighH = 64;  // High
    const float HighTrackside = 40f;    // High: Default-layer renderers beyond this are not drawn into the mirrors
    const float HighLodBias = 0.06f;    // High: LOD bias while the mirrors are drawn (x the game's)
    public static bool HighOff;         // DebugShots himirror=0
    public static bool EveryFrame;      // DebugShots hievery=1: drawn every frame, so one frame's PERF_STATS holds its cost (measuring)
    static readonly int OnId = Shader.PropertyToID("_F2MirrorOn"), TexId = Shader.PropertyToID("_F2MirrorTex");
    static int levelAt = -1000; static bool high;
    Camera cam; RenderTexture rt; bool on, madeUltra; int frame;
    Renderer[] ownHide = new Renderer[0]; bool[] ownWas = new bool[0];

    // the game runs at High now (WorldBuilder.LiveGfx reads QualitySettings: at most once a second, as UltraLook)
    static bool HighLive
    {
        get
        {
            if (Time.frameCount - levelAt > 60) { levelAt = Time.frameCount; high = WorldBuilder.LiveGfx == 3; }
            return high && !HighOff;
        }
    }

    void LateUpdate()
    {
        var main = Camera.main;
        bool ultra = UltraLook.Live;
        bool want = (ultra || HighLive) && main != null && main.isActiveAndEnabled && AtEye(main.transform.position);
        if (want != on) { on = want; Shader.SetGlobalFloat(OnId, on ? 1f : 0f); if (!on) Release(); }
        if (!on) return;
        if (cam != null && madeUltra != ultra) Release(); // the level changed between High and Ultra: made again at its size
        if (cam == null && !Make(ultra)) { on = false; Shader.SetGlobalFloat(OnId, 0f); return; }
        if ((++frame & 1) != 0 && !EveryFrame) return; // every second frame: a mirror at 30-60 Hz reads the same at race speed
        cam.cullingMask = main.cullingMask;
        if (ultra) { cam.Render(); return; }
        // High: the LODs picked as for the mirror's real size. Its narrow view (26 deg) would pick them as for a
        // telephoto (a rival 15 m behind at full detail) for a picture 64 px tall: 6 % of the bias gives the levels a
        // car or a tree has at that size on screen (the same trick as CarEnv's bake)
        // and the player's own body left out (its big renderers would be drawn whole for the strip a mirror shows;
        // the rear tyres stay, as the inner edge of a real mirror shows them)
        float bias = QualitySettings.lodBias;
        QualitySettings.lodBias = bias * HighLodBias;
        for (int i = 0; i < ownHide.Length; i++) { var r = ownHide[i]; if (r != null) { ownWas[i] = r.forceRenderingOff; r.forceRenderingOff = true; } }
        cam.Render();
        for (int i = 0; i < ownHide.Length; i++) if (ownHide[i] != null) ownHide[i].forceRenderingOff = ownWas[i];
        QualitySettings.lodBias = bias;
    }

    // the main camera at the driver's eye or the halo cam (car frame): where the mirrors are big on screen
    bool AtEye(Vector3 p)
    {
        p = transform.InverseTransformPoint(p);
        return Mathf.Abs(p.x) < 0.5f && p.y > 0.4f && p.y < 1.7f && p.z > -0.7f && p.z < 0.8f;
    }

    bool Make(bool ultra)
    {
        if (!SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGB32)) return false;
        int w = ultra ? W : HighW, h = ultra ? H : HighH;
        madeUltra = ultra;
        if (!ultra)
        {
            // the player's renderers hidden from High's mirrors: all but the rear wheels (listed once; the driver too)
            var all = GetComponentsInChildren<Renderer>(true); int n = 0;
            for (int i = 0; i < all.Length; i++) if (!UnderRearWheel(all[i].transform)) all[n++] = all[i];
            ownHide = new Renderer[n]; System.Array.Copy(all, ownHide, n); ownWas = new bool[n];
        }
        rt = new RenderTexture(w, h, 16, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "F2Mirrors", antiAliasing = 1, useMipMap = false, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        if (!rt.Create()) { Destroy(rt); rt = null; return false; }
        var go = new GameObject("MirrorCam");
        go.transform.SetParent(transform, false);
        // just over the driver's head, looking straight back (car frame: +z forward; model units under the root's scale).
        // In the cockpit view the car behind the eye is trimmed away (CarCockpitTrim), so the glass shows the road and
        // the cars behind; from the halo cam the engine cover sits in the inner half, as a real mirror shows its own car.
        go.transform.localPosition = new Vector3(0f, 0.95f, 0.25f);
        go.transform.localRotation = Quaternion.Euler(3f, 180f, 0f);
        cam = go.AddComponent<Camera>();
        cam.enabled = false; cam.targetTexture = rt;
        cam.fieldOfView = 26f; cam.aspect = (float)w / h; // ~100 degrees across: both mirrors' views side by side
        cam.nearClipPlane = 0.35f; cam.farClipPlane = 120f;
        cam.allowMSAA = false; cam.allowHDR = false; cam.useOcclusionCulling = false;
        cam.clearFlags = CameraClearFlags.Skybox;
        cam.renderingPath = RenderingPath.Forward;
        if (!ultra)
        {
            // High: the trackside close behind only (the road and barriers a mirror shows at speed); the cars (their own
            // layer) and the sky as Ultra's. A per-layer distance; 0 = the far plane
            var cull = new float[32]; cull[0] = HighTrackside; // (once, when the camera is made)
            cam.layerCullDistances = cull; cam.layerCullSpherical = true;
        }
        Shader.SetGlobalTexture(TexId, rt);
        return true;
    }

    bool UnderRearWheel(Transform t)
    {
        for (; t != null && t != transform; t = t.parent) if (t.name.StartsWith("WheelPivot_R")) return true;
        return false;
    }

    void Release()
    {
        if (cam != null) { Destroy(cam.gameObject); cam = null; }
        if (rt != null) { rt.Release(); Destroy(rt); rt = null; }
    }

    void OnDisable() { if (on) { on = false; Shader.SetGlobalFloat(OnId, 0f); } Release(); }
}
