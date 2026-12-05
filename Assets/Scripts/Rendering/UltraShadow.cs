// UltraShadow.cs — real sun shadows on the cars and the drivers, at the Ultra and High graphics levels (Adi: "realistic
// calculated shadows"; on High since Dec 2026, the player's car only, see "High (Lite)" below). Low / Medium never create
// this object, never set its keyword, and their shaders compile without it (UltraShadow.cginc), so they are as before.
//
// Why a map of our own (and not Unity's shadows): the world's light and shadows are baked into its vertices (LightBake),
// so Unity's shadow maps are off on every level, and a Unity cascade would cover the whole view up to its shadow
// distance (a few cm per texel on the car) and cast from every rival in it. Here one 1536 x 1536 depth map is drawn
// from the sun round ONE small box only:
//  * race: a 6.8 m box round the player's car (~4.4 mm per texel): the halo across the helmet, the cockpit sides on the
//    driver's shoulders and gloves, the wings on the body, the wheels on the suspension and sidepods; rivals inside the
//    box (side by side, nose to tail) cast and receive too, everything outside is lit as before (soft fade at the edge).
//    The box holds the car only: its shadow on the road is CarShadow.shader's projection (every level), not this map;
//  * menu: a 2.6 m box round the driver on the studio paper (~1.3 mm per texel), lit by the studio key light: arms,
//    helmet and collar shadows on the suit (People2Hero.shader).
// The casters are the cars' and drivers' own renderers drawn with one depth-only material (UltraCaster.shader) by one
// command buffer, executed here after every other LateUpdate (the cars and drivers are posed for the frame; skinned
// drivers may show the previous frame's skinning: invisible). Receivers: CarPaint (every car part, the in-car driver),
// SteeringWheel, People2Hero, which multiply their SUN light by F2UltraShadow (never the sky light).
// Stable: the box moves in whole texels in the light's frame (no crawling edges while the car drives straight).
// Cost (Ultra only): one depth pass of the player's car (and any rival in the box) at 1536^2, 16-bit (4.5 MB), and 9
// hardware-PCF reads per pixel of car / driver. Nothing per frame allocates: the caster lists are scanned into reused
// lists (the player's car every 2 s, the studio every 1 s, each rival once).
//
// High (Lite): the same shadows on the player's car and driver for a fraction of the cost. The map (1024^2, 2 MB) is
// drawn in the car BODY's own frame and kept: a car's shadows on itself only change when the sun turns against the body
// (a corner, a kerb, pitch under braking), when the steering wheel (and the hands on it) turns, or when parts are shown
// or hidden (the cockpit view's helmet and halo). So it is redrawn only then (a 2 deg sun turn or 10 deg of steering, at
// most every 8th frame), and every 2 s whatever happens; between redraws only its matrix follows the car (one uniform).
// The player's car only (rivals receive its shadow when beside it, but cast none here); 4 PCF reads at half-texel
// offsets (the same 1-2-1 kernel as Ultra's 9 when centred), and none at all on pixels turned from the sun or outside
// the box (a uniform-cheap branch).
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[DefaultExecutionOrder(32000)]
public sealed class UltraShadow : MonoBehaviour
{
    // ---- set by GameManager (SetGraphics, and once a frame where the cars are posed)
    public static bool Enabled { get; private set; } // Ultra / High level and the Shadows setting on
    public static bool Lite { get; private set; }    // High: the player's car only, kept map (see the header)
    public static bool ShotOff;                      // screenshots only (DebugShots selfsh=0): off, for before / after
    public static Camera MainCam;                     // the race camera: no race shadows while it is off (menu studio)
    public static Transform Car;                      // the player's car: the race box follows it
    public static Light Sun;                          // the light the cars are lit by (LightBake.CarSun, else the world sun)
    public static List<CarModel> Rivals;              // the rivals' detailed models (only those inside the box cast)

    public const int FullSize = 1536, LiteSize = 1024;
    static int Size => Lite ? LiteSize : FullSize;
    // High's kept map (perf A/B on High, Dec 5: redrawn on every 0.5 deg it cost +3.6-4.8 % render and +9-14 % tris,
    // nearly every other frame in corners): redrawn after the sun turned 2 deg against the body (a caster 0.3 m off its
    // surface: ~1 cm), or the steering wheel 10 deg, at most every 8th frame, and every 2 s whatever happens
    const float CosTurn = 0.99939f, SteerTurn = 10f, KeptAge = 2f;
    const int KeptGap = 8;
    const float RaceR = 3.4f, MenuR = 1.3f;          // half the box (m): the car only (nose and wing ~2.7 m from its middle)
    const float MenuSlopeLite = 3.5f, MenuSlope = 2.5f; // the menu's slope bias (SetMap): High (coarser 1024 map, 4 reads) needs more than Ultra
    const string Keyword = "F2_ULTRA_SHADOWS";

    static UltraShadow inst;
    static readonly int idMap = Shader.PropertyToID("_F2UShadowMap"), idMat = Shader.PropertyToID("_F2UShadowMat"),
        idParams = Shader.PropertyToID("_F2UShadowParams"), idDir = Shader.PropertyToID("_F2UShadowDir");
    // the trees' and stands' shadows on the cars, per pixel (UltraShadow.cginc F2Dapple; RoadShadow.Frame / CarSun)
    public static bool DappleOff;                     // screenshots only (DebugShots dapple=0): the whole car dims at once, as before
    static readonly int idDap0 = Shader.PropertyToID("_F2Dapple0"), idDap1 = Shader.PropertyToID("_F2Dapple1"),
        idDap2 = Shader.PropertyToID("_F2Dapple2"), idCarLit = Shader.PropertyToID("_CarLit");
    const float CarShadeFloor = 0.12f; // GameManager: the cars' light = 1.25 x (0.12 + 0.88 x _CarLit) x Sky.CarSunShare

    RenderTexture rt; CommandBuffer cmd; Material caster;
    Shader shPaint, shWheel, shHero, shPeople;
    bool kwOn, failed, ready;

    // a caster: the renderer and where its mesh is (the submesh count is read each frame: LOD / cockpit trims swap meshes)
    struct Cast { public Renderer r; public MeshFilter mf; public SkinnedMeshRenderer smr; }
    readonly List<Cast> carC = new List<Cast>(160), menuC = new List<Cast>(16);
    readonly Dictionary<int, Cast[]> rivalC = new Dictionary<int, Cast[]>();
    static readonly List<Renderer> tmpR = new List<Renderer>(256);
    static readonly List<Cast> tmpC = new List<Cast>(64);
    Transform carFor; float carScanAt, menuScanAt, studioFindAt;
    GameObject studio; Transform studioDriver; Light studioKey;
    // High's kept map: the body it was drawn in, the sun / wheel / parts it was drawn for, its world -> map at that time
    Transform keptFor, keptBody, keptWheel; CarModel keptModel;
    Vector3 keptSun; float keptSteer, keptAt; int keptParts = -1, keptFrame = -9; bool keptOk;
    Matrix4x4 keptMat, keptBodyL2W;

    // ---------------------------------------------------------------- on / off (GameManager.SetGraphics)
    public static void Apply(bool on, bool lite)
    {
        if (inst != null && lite != Lite) inst.Release(); // the map's size changes with the level
        Lite = lite; Enabled = on;
        if (on && inst == null)
        {
            var go = new GameObject("UltraShadow"); DontDestroyOnLoad(go); go.hideFlags = HideFlags.HideInHierarchy;
            inst = go.AddComponent<UltraShadow>();
        }
        if (!on && inst != null) inst.Release();
    }

    void Release()
    {
        Off();
        if (rt != null) { rt.Release(); Destroy(rt); rt = null; }
        if (cmd != null) { cmd.Release(); cmd = null; }
        if (caster != null) { Destroy(caster); caster = null; }
        ready = false;
        carC.Clear(); menuC.Clear(); rivalC.Clear(); carFor = null; studio = null; keptFor = null; keptOk = false;
    }
    void OnDestroy() { Release(); if (inst == this) inst = null; }

    bool Ready()
    {
        if (ready) return true;
        if (failed) return false;
        var cs = Resources.Load<Shader>("UltraCaster");
        if (cs == null || !cs.isSupported || !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.Shadowmap)) { failed = true; Debug.Log("UltraShadow: not supported here"); return false; }
        caster = new Material(cs) { name = "UltraCaster", hideFlags = HideFlags.DontSave };
        var d = new RenderTextureDescriptor(Size, Size, RenderTextureFormat.Shadowmap, 16) { shadowSamplingMode = ShadowSamplingMode.CompareDepths, msaaSamples = 1, useMipMap = false };
        rt = new RenderTexture(d) { name = "F2UltraShadow", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
        if (!rt.Create()) { Destroy(rt); rt = null; Destroy(caster); caster = null; failed = true; Debug.Log("UltraShadow: no shadow map"); return false; }
        cmd = new CommandBuffer { name = "UltraShadow" };
        shPaint = Shader.Find("F2/CarPaint"); shWheel = Shader.Find("F2/SteeringWheel");
        shHero = Shader.Find("F2/People2Hero"); shPeople = Shader.Find("F2/People2");
        Shader.SetGlobalTexture(idMap, rt);
        ready = true;
        return true;
    }

    void Off()
    {
        if (!kwOn) return;
        Shader.DisableKeyword(Keyword); kwOn = false;
    }

    // ---------------------------------------------------------------- once a frame, after every other LateUpdate
    void LateUpdate()
    {
        if (!Enabled || ShotOff || !Ready()) { Off(); return; }
        float now = Time.unscaledTime;
        bool race = MainCam != null && MainCam.isActiveAndEnabled;
        if (!race && FindStudio(now))
        {
            if (now >= menuScanAt) { menuScanAt = now + 1f; menuC.Clear(); Scan(studio.transform, menuC, false); }
            SetMap(Draw(studioDriver.position + Vector3.up * 0.95f, MenuR, studioKey.transform.forward, menuC, null), studioKey.transform.forward, MenuR,
                   Lite ? MenuSlopeLite : MenuSlope);
            keptOk = false;
            Shader.SetGlobalVector(idDap2, Vector4.zero);
        }
        else if (race && Car != null && Car.gameObject.activeInHierarchy && Sun != null && Sun.isActiveAndEnabled && Sun.intensity > 0.01f)
        {
            if (Car != carFor) rivalC.Clear(); // a new session / player car: the rivals were rebuilt too
            if (Car != carFor || now >= carScanAt) { carFor = Car; carScanAt = now + 2f; carC.Clear(); Scan(Car, carC, false); }
            if (Lite) Kept(now);
<<<<<<< Updated upstream
            else SetMap(Draw(Car.position + Car.forward * 0.45f + Car.up * 0.55f, RaceR, Sun.transform.forward, carC, Rivals), Sun.transform.forward, RaceR, 0f); // (the car's middle)
=======
            else SetMap(Draw(Car.position + Car.forward * 0.45f + Car.up * 0.55f, RaceR, Sun.transform.forward, carC, Rivals), Sun.transform.forward, RaceR); // (the car's middle)
            Dapple();
>>>>>>> Stashed changes
        }
        else { Off(); return; }
        if (!kwOn) { Shader.EnableKeyword(Keyword); kwOn = true; }
    }

    // the trees' and stands' shadows per pixel of the cars in the box (UltraShadow.cginc F2Dapple): the track's frame at
    // the player's car for the mask's coordinates, and how the car's light (dimmed as a whole by GameManager from
    // RoadShadow.CarSun) is turned back into the light at each pixel: sun = floor + (1 - floor) x bake x mask there
    void Dapple()
    {
        Vector3 p = Car.position;
        if (DappleOff || LightBake.Night || RoadShadow.LastIdx < 0 || RoadShadow.LastFrame < Time.frameCount - 1
            || !RoadShadow.Frame(RoadShadow.LastIdx, p.x, p.z, out var f0, out var f1, out float kappa))
        { Shader.SetGlobalVector(idDap2, Vector4.zero); return; }
        f0.z = WorldBuilder.H(p.x, p.z);
        float den = CarShadeFloor + (1f - CarShadeFloor) * Mathf.Clamp01(Shader.GetGlobalFloat(idCarLit));
        Shader.SetGlobalVector(idDap0, f0);
        Shader.SetGlobalVector(idDap1, f1);
        Shader.SetGlobalVector(idDap2, new Vector4(kappa, CarShadeFloor / den, (1f - CarShadeFloor) * RoadShadow.LastBake / den, 1f));
    }

    // the menu's studio (MenuStudio.cs: "MenuStudio" root, its "Key" light and the "DriverPivot"); looked up at most
    // twice a second and only while the race camera is off (the studio switches it off), then kept until it is destroyed
    bool FindStudio(float now)
    {
        if (studio != null && studioKey != null && studioDriver != null) return studio.activeInHierarchy && studioKey.isActiveAndEnabled;
        studio = null;
        if (now < studioFindAt) return false;
        studioFindAt = now + 0.5f;
        var go = GameObject.Find("MenuStudio");
        if (go == null) return false;
        var k = go.transform.Find("Key"); var p = go.transform.Find("DriverPivot");
        studioKey = k != null ? k.GetComponent<Light>() : null; studioDriver = p;
        if (studioKey == null || studioDriver == null) return false;
        studio = go; menuScanAt = 0f;
        return true;
    }

    // the renderers under root that a car / driver shader draws (shadow meshes, smoke, ghosts' quads, blobs: no)
    void Scan(Transform root, List<Cast> into, bool skipLods)
    {
        root.GetComponentsInChildren(true, tmpR);
        for (int i = 0; i < tmpR.Count; i++)
        {
            var r = tmpR[i];
            var m = r.sharedMaterial; if (m == null) continue;
            var s = m.shader;
            if (s != shPaint && s != shWheel && s != shHero && s != shPeople) continue;
            if (skipLods && r.name.Contains("_lod")) continue; // a rival's simplified LOD meshes (CarLod.cs): only the full one casts, so the shadow matches the surface
            var c = new Cast { r = r, smr = r as SkinnedMeshRenderer };
            if (c.smr == null) { c.mf = r.GetComponent<MeshFilter>(); if (c.mf == null) continue; }
            into.Add(c);
        }
        tmpR.Clear();
    }

    // High: redraw the kept map only when the sun, the wheel or the shown parts changed (see the header); every frame
    // its matrix follows the body: world -> body now -> world when drawn -> map
    void Kept(float now)
    {
        if (keptFor != Car)
        {
            keptFor = Car; keptOk = false;
            keptModel = Car.GetComponent<CarModel>();
            keptBody = keptModel != null && keptModel.body != null ? keptModel.body : Car;
            keptWheel = keptModel != null ? keptModel.SteerWheel : null;
        }
        Vector3 fwd = Sun.transform.forward;
        Vector3 sunB = keptBody.InverseTransformDirection(fwd);
        float steer = keptWheel != null ? keptWheel.localEulerAngles.z : 0f;
        int parts = Parts(keptModel);
        int f = Time.frameCount;
        bool stale = !keptOk || parts != keptParts || now - keptAt > KeptAge || Vector3.Dot(sunB, keptSun) < CosTurn
                     || Mathf.Abs(Mathf.DeltaAngle(steer, keptSteer)) > SteerTurn;
        if (stale && (!keptOk || parts != keptParts || f - keptFrame >= KeptGap))
        {
            keptMat = Draw(Car.position + Car.forward * 0.45f + Car.up * 0.55f, RaceR, fwd, carC, null);
            keptBodyL2W = keptBody.localToWorldMatrix;
            keptSun = sunB; keptSteer = steer; keptParts = parts; keptAt = now; keptFrame = f; keptOk = true;
        }
        SetMap(keptMat * keptBodyL2W * keptBody.worldToLocalMatrix, fwd, RaceR, 0f);
    }
    // which of the parts the cockpit view hides are shown (GameManager.CockpitBits): a change redraws the kept map
    static int Parts(CarModel m)
    {
        if (m == null) return 0;
        int p = 0;
        if (m.helmet != null && m.helmet.gameObject.activeSelf) p |= 1;
        if (m.haloPillar != null && m.haloPillar.activeSelf) p |= 2;
        if (m.haloHoop != null && m.haloHoop.activeSelf) p |= 4;
        if (m.cockpitFloor != null && m.cockpitFloor.activeSelf) p |= 8;
        return p;
    }

    // slope: the receiver's slope bias (UltraShadow.cginc), in texels per unit of tan(angle): the filter's reach from the
    // pixel's own texel (High's 4 reads +-1 texel, Ultra's 9 +-2) plus half a texel. Menu only: the race look is as tuned.
    void SetMap(Matrix4x4 m, Vector3 fwd, float R, float slope)
    {
        Shader.SetGlobalMatrix(idMat, m);
        Shader.SetGlobalVector(idParams, new Vector4(1f / Size, 2f * R / Size, 1f, Lite ? 1f : 0f)); // w: High's 4-read filter
        fwd.Normalize();
        Shader.SetGlobalVector(idDir, new Vector4(-fwd.x, -fwd.y, -fwd.z, slope));
    }

    Matrix4x4 Draw(Vector3 c, float R, Vector3 fwd, List<Cast> main, List<CarModel> rivals)
    {
        fwd.Normalize();
        var rot = Quaternion.LookRotation(fwd, Mathf.Abs(fwd.y) > 0.99f ? Vector3.forward : Vector3.up);
        float texel = 2f * R / Size;
        // whole texels in the light's frame: the map's grid does not slide over the car
        Vector3 lc = Quaternion.Inverse(rot) * c;
        lc.x = Mathf.Floor(lc.x / texel) * texel; lc.y = Mathf.Floor(lc.y / texel) * texel;
        Vector3 cs = rot * lc;
        float back = R + 3f;
        var view = Matrix4x4.Scale(new Vector3(1f, 1f, -1f)) * Matrix4x4.TRS(cs - fwd * back, rot, Vector3.one).inverse;
        var proj = Matrix4x4.Ortho(-R, R, -R, R, 0.05f, back + R + 1f);

        cmd.Clear();
        cmd.SetRenderTarget(rt, RenderBufferLoadAction.DontCare, RenderBufferStoreAction.Store);
        cmd.ClearRenderTarget(true, false, Color.clear);
        cmd.SetViewProjectionMatrices(view, proj);
        DrawList(main);
        if (rivals != null)
        {
            float reach = (R + 3f) * (R + 3f);
            for (int i = 0; i < rivals.Count; i++)
            {
                var m = rivals[i];
                if (m == null || !m.gameObject.activeInHierarchy || (m.transform.position - c).sqrMagnitude > reach) continue;
                int id = m.GetInstanceID();
                if (!rivalC.TryGetValue(id, out var arr))
                {
                    tmpC.Clear(); Scan(m.transform, tmpC, true);
                    arr = tmpC.ToArray(); tmpC.Clear(); rivalC[id] = arr; // (once per rival model)
                }
                for (int k = 0; k < arr.Length; k++) DrawOne(arr[k]);
            }
        }
        var was = RenderTexture.active;
        Graphics.ExecuteCommandBuffer(cmd);
        RenderTexture.active = was;

        // world -> shadow map, in the platform's depth convention (as Unity's own shadows: reversed Z flips the depth row)
        var p = proj;
        if (SystemInfo.usesReversedZBuffer) { p.m20 = -p.m20; p.m21 = -p.m21; p.m22 = -p.m22; p.m23 = -p.m23; }
        var ts = Matrix4x4.identity; ts.m00 = 0.5f; ts.m11 = 0.5f; ts.m22 = 0.5f; ts.m03 = 0.5f; ts.m13 = 0.5f; ts.m23 = 0.5f;
        return ts * p * view;
    }

    void DrawList(List<Cast> list) { for (int i = 0; i < list.Count; i++) DrawOne(list[i]); }

    void DrawOne(Cast c)
    {
        var r = c.r;
        if (r == null || !r.enabled || r.forceRenderingOff || !r.gameObject.activeInHierarchy) return;
        Mesh mesh = c.smr != null ? c.smr.sharedMesh : (c.mf != null ? c.mf.sharedMesh : null);
        if (mesh == null) return;
        int n = mesh.subMeshCount;
        for (int s = 0; s < n; s++) cmd.DrawRenderer(r, caster, s, 0);
    }
}
