// MenuStudio.cs — the 3D behind the front end (MenuUI): the player's driver standing alone in a studio, in the menu's
// theme (UiKit.SetTheme): NIGHT = a dark set, a warm key light and a red rim light behind him; DAY = a bright daylight
// studio. Only the driver and one backdrop quad: no car, no set geometry (cheap).
//  * Backdrop: one camera-facing quad far behind the driver (Sprites/Default, always in builds) with a 256 x 128 texture
//    made once per Create: the studio's light fall-off (key glow, rim, floor pool, vignette), dithered against banding.
//    It draws first (render queue 1000), so the driver and his contact shadow go over it. Cost: one draw, one small
//    texture; nothing per frame but its size following the camera.
//  * Where: far below the circuit (Origin), on its own layer (Layer 30, unused by the game). Only the studio camera
//    draws that layer, and while the studio exists the game's main camera is switched off (the circuit is not
//    rendered at all behind the menu). Every light that exists is told to skip the layer, so the track's sun does not
//    reach the stage.
//  * Backdrop: the studio camera clears to the page colour (UiKit.Paper, #F3F1EC), so the 2D paper of the page and the
//    3D background are the same colour with no seam. There is no floor or wall geometry: the only thing under the
//    driver is a soft contact shadow (People.Blobs, multiplied onto the paper: about the mockup's 18% ellipse).
//  * Driver: People.DriverBody (People2: the pack driver driver_01, CC0: seamed suit, gloves, racing boots, closed
//    helmet; the full 19k-tri hero LOD) or,
//    without that pack, one of the rigged CC0 people (Quaternius, crew helmet with a dark visor), in the livery colours,
//    standing relaxed: idle clip (the mocap idle when the private Mixamo pack is there) with the arms hanging naturally
//    (IK), chest and shoulders relaxed, a normal stance; small breathing, weight shift and head movement, and on Home
//    every 6-12 s a calm gesture (adjust the gloves, a hand to the visor, a glance aside, fold the arms, nod; with mocap
//    also a wave to the camera and a talking gesture).
//  * Light: a dramatic studio. A strong key light (real directional light, studio layer only, neutral-warm, from high
//    front left) and custom spherical harmonics given to the driver (People.shader reads ShadeSH9): a soft top light, a
//    low fill from the camera's right, a little bounce off the paper and two bright rims from behind on both sides. No reflection probe,
//    no render textures. Fog is switched off only while the studio camera renders.
//  * Cost rules: everything is created in Create() when a menu page needs it and destroyed in Release() (MenuUI calls
//    it in BeginLoading; GameManager.StartSession calls it again to be sure): GameObjects, the camera and light, the
//    driver rig and its shadow mesh; the main camera is switched back on and the frame rate the menu capped (MenuFps)
//    is given back. Nothing here has an Update: MenuUI calls Tick() once a frame while a menu page is up, never in a
//    race.
using UnityEngine;
using UnityEngine.Rendering;

public sealed class MenuStudio
{
    public const int Layer = 30;
    public const int MenuFps = 30;
    public const int ShotHome = 0, ShotDriver = 1, ShotHidden = 3;
    static readonly Vector3 Origin = new Vector3(0f, -1500f, 0f);
    // stage position (studio frame, metres): the driver at the centre facing the camera (-z)
    static readonly Vector3 DriverAt = Vector3.zero;
    static readonly Color HelmetCol = new Color(1f, 0.82f, 0.18f); // the player's helmet (as CarModel's driver)
    public const float HomeX = 0.37f;                             // Home: the driver's place across the screen (MenuHome lays out round it)

    GameObject root; Camera cam, mainCam; Transform driverPivot;
    People.Rig rig; People.Blobs blob; SkinnedMeshRenderer rigSmr; MaterialPropertyBlock rigBlock;
    readonly Vector4[] pal = new Vector4[People.NReg];
    readonly SphericalHarmonicsL2[] sh = new SphericalHarmonicsL2[1];
    readonly People.PoseBuf buf = new People.PoseBuf(), buf2 = new People.PoseBuf();
    Camera.CameraCallback preCb, postCb;
    int savedFps = -1; bool fogWas, fogOff;
    Vector3 camPos, camLook; float camFov; bool camSet; float zoom = 1f, zoomY = 0.8f; // (?zoom= ?zoomy=: closer shots for checking)
    float driverYaw, spinVel, dragLastX, dragLastT; bool dragging;
    int gKind = -1, gLast = -1; float gT, gLen, nextG;          // the current gesture (-1 none), its time and length
    int calfR = -1, footR = -1;                                // the right calf and foot bones (People has no constants for them)
    // the menu stance (Adi: "need better stance"): 0 the old relaxed idle, 1 arms folded, 2 hands on hips, 3 one hand
    // on the hip, 4 arms at his sides (the F1 promo photo), 5 = 4 with his helmet in his right hand (bare head: face, hair,
    // beard; the default when the driver pack has its separate helmet, People.DriverHelmet); 1-5 stand square and planted: feet shoulder-width, hips and
    // shoulders level, chest up, eyes on the camera. (?pose=N in WebGL picks one.) Every pose goes through BodyClear:
    // no hand, arm or leg ever passes into another part (Adi's rule).
    const int DefaultPose = 5;
    int pose = DefaultPose; float bodyYaw;
    BodyClear clear; bool clipDbg, clipShapeLogged, useClear = true; float clipLogT;
    float hangDrop = 0.97f, hangOut = 0.09f, hangFwd = 0.15f, chestLean = 2f, shFwd = 0.06f, shDrop = 0.006f; // (chest: deg forward over the upright stance) // pose 4: the palm (arm length x hangDrop) below the shoulder, out / forward (m)

    public bool Alive => root != null;
    public int Theme = -1;                                     // UiKit.ThemeVersion it was built for (MenuUI rebuilds on a change)
    Transform backdrop; Texture2D backTex; Material backMat; Mesh backMesh;

    // ------------------------------------------------------------------ create / release
    public void Create(Livery liv)
    {
        if (root != null) return;
        Theme = UiKit.ThemeVersion;
        root = new GameObject("MenuStudio");
        root.transform.position = Origin;
        // the track's lights (sun, car sun...) must not light the stage
        var lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
        for (int i = 0; i < lights.Length; i++) lights[i].cullingMask &= ~(1 << Layer);
        BuildLighting();
        driverPivot = Child("DriverPivot", DriverAt, 0f);
        if (People.Ready) BuildDriver(liv);
        BuildCamera();
        BuildBackdrop();
        SetLayer(root.transform);
        mainCam = Camera.main;
        if (mainCam != null && mainCam != cam) mainCam.enabled = false; // the circuit is not drawn behind the menu
        if (preCb == null) { preCb = OnPre; postCb = OnPost; }
        Camera.onPreRender += preCb; Camera.onPostRender += postCb;
        nextG = Time.unscaledTime + 4f; gKind = -1; camSet = false; driverYaw = spinVel = 0f; dragging = false;
    }

    public void Release()
    {
        if (root == null) return;
        if (preCb != null) { Camera.onPreRender -= preCb; Camera.onPostRender -= postCb; }
        if (fogOff) { RenderSettings.fog = fogWas; fogOff = false; }
        if (blob != null) blob.Destroy();
        blob = null; rig = null; rigSmr = null; rigBlock = null; clear = null; helmet = null; helmetMr = null;
        Object.Destroy(root); // camera, key light, driver rig, backdrop
        if (backTex != null) Object.Destroy(backTex);
        if (backMat != null) Object.Destroy(backMat);
        if (backMesh != null) Object.Destroy(backMesh);
        backTex = null; backMat = null; backMesh = null; backdrop = null;
        root = null; cam = null; driverPivot = null;
        if (mainCam != null) mainCam.enabled = true;
        mainCam = null;
        if (savedFps > 0) Application.targetFrameRate = savedFps;
        savedFps = -1; dragging = false;
    }

    // the livery changed (Setup): the suit colours
    public void Restyle(Livery liv) { if (root != null && rig != null) Dress(liv); }

    void OnPre(Camera c) { if (c != cam || c == null) return; fogWas = RenderSettings.fog; fogOff = true; RenderSettings.fog = false; }
    void OnPost(Camera c) { if (c != cam || c == null || !fogOff) return; RenderSettings.fog = fogWas; fogOff = false; }

    Transform Child(string name, Vector3 at, float yaw)
    {
        var t = new GameObject(name).transform; t.SetParent(root.transform, false);
        t.localPosition = at; t.localRotation = Quaternion.Euler(0f, yaw, 0f);
        return t;
    }

    static void SetLayer(Transform t)
    {
        var all = t.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++) all[i].gameObject.layer = Layer;
    }

    void BuildLighting()
    {
        bool night = UiKit.Night;
        // key: night = a warm spot high on the camera's left; day = soft neutral-warm daylight from the same side
        var kg = new GameObject("Key"); kg.transform.SetParent(root.transform, false);
        kg.transform.rotation = Quaternion.LookRotation(new Vector3(0.62f, -0.62f, 0.48f));
        var key = kg.AddComponent<Light>();
        key.type = LightType.Directional; key.color = night ? new Color(1f, 0.90f, 0.78f) : new Color(1f, 0.97f, 0.92f); key.intensity = night ? 1.05f : 0.85f;
        key.shadows = LightShadows.None; key.cullingMask = 1 << Layer; key.renderMode = LightRenderMode.ForcePixel;
        var s = new SphericalHarmonicsL2();
        s.Clear();
        if (night)
        {
            // a dark set: little ambient, a cool fill from the camera's right, a red rim from behind (the backdrop's
            // red light), a faint warm bounce off the floor pool
            s.AddAmbientLight(new Color(0.07f, 0.07f, 0.08f));
            s.AddDirectionalLight(Vector3.up, new Color(0.75f, 0.80f, 0.95f), 0.16f);
            s.AddDirectionalLight(new Vector3(0.85f, 0.25f, -0.45f).normalized, new Color(0.80f, 0.86f, 1f), 0.20f);
            s.AddDirectionalLight(Vector3.down, new Color(0.95f, 0.85f, 0.75f), 0.08f);
            s.AddDirectionalLight(new Vector3(-0.55f, 0.35f, 0.75f).normalized, new Color(1f, 0.16f, 0.10f), 0.65f);
        }
        else
        {
            // a bright open sky from above, a soft fill from the camera's right, the floor's bounce from below, a gentle
            // rim from behind: a daylight studio, no dark sides
            s.AddAmbientLight(new Color(0.20f, 0.20f, 0.21f));
            s.AddDirectionalLight(Vector3.up, new Color(0.92f, 0.95f, 1f), 0.42f);
            s.AddDirectionalLight(new Vector3(0.85f, 0.25f, -0.45f).normalized, new Color(1f, 0.98f, 0.95f), 0.40f);
            s.AddDirectionalLight(Vector3.down, new Color(0.92f, 0.93f, 0.95f), 0.22f);
            s.AddDirectionalLight(new Vector3(-0.35f, 0.55f, 0.75f).normalized, new Color(1f, 0.98f, 0.95f), 0.35f);
        }
        sh[0] = s;
    }

    // the backdrop: a quad on the camera, far behind the driver, with the studio's light baked into a small texture
    void BuildBackdrop()
    {
        var shader = Shader.Find("Sprites/Default"); // always in builds; texture x vertex colour, no lighting
        if (shader == null || cam == null) return;
        const int W = 256, H = 128;
        bool night = UiKit.Night;
        var px = new Color32[W * H];
        uint seed = 1234567u;
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float u = (x + 0.5f) / W, v = (y + 0.5f) / H, yd = 1f - v; // yd: 0 at the top
                float r, g, b;
                if (night)
                {
                    r = 0.085f; g = 0.090f; b = 0.105f;
                    float key = Mathf.Exp(-(Sq((u - HomeX) / 0.24f) + Sq((yd - 0.42f) / 0.60f)));
                    r += key * 0.17f; g += key * 0.145f; b += key * 0.12f;
                    float rim = Mathf.Exp(-(Sq((u - HomeX - 0.035f) / 0.065f) + Sq((yd - 0.36f) / 0.62f)));
                    r += rim * 0.20f; g += rim * 0.025f; b += rim * 0.02f;
                    float pool = Mathf.Exp(-(Sq((u - HomeX) / 0.17f) + Sq((yd - 0.86f) / 0.05f)));
                    r += pool * 0.13f; g += pool * 0.12f; b += pool * 0.11f;
                    float vig = 1f - 0.45f * Mathf.Pow(Mathf.Clamp01(Mathf.Sqrt(Sq((u - 0.45f) / 0.80f) + Sq((yd - 0.45f) / 0.85f)) - 0.35f), 1.4f);
                    r *= vig; g *= vig; b *= vig;
                }
                else
                {
                    float t = Mathf.Clamp01((yd - 0.70f) / 0.18f); // wall to floor
                    r = Mathf.Lerp(0.80f, 0.70f, t); g = Mathf.Lerp(0.81f, 0.70f, t); b = Mathf.Lerp(0.83f, 0.71f, t);
                    float key = Mathf.Exp(-(Sq((u - HomeX + 0.06f) / 0.35f) + Sq((yd - 0.25f) / 0.70f)));
                    r += key * 0.13f; g += key * 0.12f; b += key * 0.10f;
                    float edge = Mathf.Pow(Mathf.Clamp01(Mathf.Sqrt(Sq((u - 0.40f) / 0.85f) + Sq((yd - 0.45f) / 0.90f)) - 0.35f), 1.5f);
                    float k = 1f - 0.35f * edge; r *= k; g *= k; b *= k;
                }
                seed = seed * 1664525u + 1013904223u;
                float d = ((seed >> 8) & 0xFFFF) / 65535f - 0.5f; // +-0.5 of a step: no banding in the long fall-off
                px[y * W + x] = new Color32(Q(r, d), Q(g, d), Q(b, d), 255);
            }
        backTex = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        backTex.SetPixels32(px); backTex.Apply(false, true);
        backMat = new Material(shader) { mainTexture = backTex, renderQueue = 1000, hideFlags = HideFlags.HideAndDontSave };
        backMesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
        backMesh.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f) };
        backMesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
        backMesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
        backMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1000f);
        var go = new GameObject("Backdrop"); go.transform.SetParent(cam.transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = backMesh;
        var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = backMat;
        mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false; mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        backdrop = go.transform;
        FitBackdrop();
    }
    static float Sq(float x) => x * x;
    static byte Q(float c, float d) => (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(c) * 255f + d), 0, 255);
    const float BackDist = 50f;
    // the quad fills the view at BackDist (a touch larger, so the edges never show)
    void FitBackdrop()
    {
        if (backdrop == null || cam == null) return;
        float aspect = Screen.height > 0 ? Screen.width / (float)Screen.height : 1.78f;
        float h = 2f * BackDist * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.04f;
        backdrop.localPosition = new Vector3(0f, 0f, BackDist); backdrop.localRotation = Quaternion.identity;
        backdrop.localScale = new Vector3(h * aspect, h, 1f);
    }

    void BuildCamera()
    {
        var cg = new GameObject("StudioCamera"); cg.transform.SetParent(root.transform, false);
        cam = cg.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = UiKit.Paper; // the page colour (the backdrop covers it)
        cam.cullingMask = 1 << Layer; cam.depth = 10; cam.nearClipPlane = 0.1f; cam.farClipPlane = 60f; cam.fieldOfView = 30f;
        cam.allowHDR = false; cam.allowMSAA = true; cam.useOcclusionCulling = false; cam.allowDynamicResolution = false;
        cg.transform.position = Origin + new Vector3(0f, 1.0f, -6.0f);
    }

    // ------------------------------------------------------------------ driver
    void BuildDriver(Livery liv)
    {
        rig = new People.Rig(driverPivot, People.DriverBody >= 0 ? People.DriverBody : 0, People.GHelmet, "MenuDriver");
        rig.tr.localPosition = Vector3.zero; rig.tr.localRotation = Quaternion.Euler(0f, 180f, 0f); rig.tr.localScale = Vector3.one;
        rigSmr = rig.go.GetComponent<SkinnedMeshRenderer>();
        if (rigSmr != null) rigSmr.lightProbeUsage = LightProbeUsage.CustomProvided;
        calfR = -1;
        for (int j = 0; j < People.NJ; j++) if (People.Parent[j] == People.JThighR) { calfR = j; break; }
        footR = -1; if (calfR >= 0) for (int j = 0; j < People.NJ; j++) if (People.Parent[j] == calfR) { footR = j; break; }
        var q = DebugShots.Query();
        pose = Mathf.Clamp(DebugShots.GetInt(q, "pose", DefaultPose), 0, 5);
        Mesh hm = People.DriverBody >= 0 ? People.DriverHelmet(0) : null;
        if (pose == 5 && hm == null) pose = 4;
        if (pose == 5) BuildHelmet(hm);
        if (calfR < 0 || footR < 0) pose = 0;
        bodyYaw = pose == 0 ? 0f : DebugShots.GetF(q, "byaw", -12f); // a quarter turn: his left shoulder towards the camera
        rig.tr.localRotation = Quaternion.Euler(0f, 180f + bodyYaw, 0f);
        clear = rigSmr != null && rigSmr.sharedMesh != null && rigSmr.sharedMesh.isReadable ? new BodyClear(rig, rigSmr.sharedMesh) : null;
        clipDbg = DebugShots.GetInt(q, "clipdbg", 0) == 1; clipLogT = 0f; useClear = DebugShots.GetInt(q, "clear", 1) == 1;
        hangDrop = DebugShots.GetF(q, "hdrop", 0.97f); hangOut = DebugShots.GetF(q, "hout", 0.09f); hangFwd = DebugShots.GetF(q, "hfwd", 0.15f);
        chestLean = DebugShots.GetF(q, "chest", 2f); shFwd = DebugShots.GetF(q, "shf", 0.06f); shDrop = DebugShots.GetF(q, "shd", 0.006f);
        zoom = Mathf.Clamp(DebugShots.GetF(q, "zoom", 1f), 1f, 6f); zoomY = DebugShots.GetF(q, "zoomy", 0.8f);
        rigBlock = new MaterialPropertyBlock();
        Dress(liv);
        People.Sample(People.Idle, 0f, buf); rig.Apply(buf);
        blob = new People.Blobs(root.transform, 1, "MenuDriverShadow");
    }

    // pose 5: the bare head and the helmet as its own object (the same material and palette as the suit), in his hand
    MeshRenderer helmetMr; Transform helmet; Quaternion helmetFrameInv; Vector3 helmetCentre; // (centre in the Head joint's frame)
    const float HelmetR = 0.145f; // the shell's radius for BodyClear (~29 cm across)
    void BuildHelmet(Mesh hm)
    {
        rig.SetGear(People.GBare);
        var go = new GameObject("HeldHelmet"); go.transform.SetParent(root.transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = hm;
        helmetMr = go.AddComponent<MeshRenderer>();
        helmetMr.sharedMaterial = People.MatOf(People.DriverBody);
        helmetMr.shadowCastingMode = ShadowCastingMode.Off; helmetMr.receiveShadows = false;
        helmetMr.lightProbeUsage = LightProbeUsage.CustomProvided; helmetMr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        helmet = go.transform;
        var body = People.bodies[People.DriverBody];
        helmetFrameInv = Quaternion.Inverse(Quaternion.LookRotation(body.headFwd, body.headUp));
        helmetCentre = hm.bounds.center;
    }

    // a race suit in the livery colours, gloves and boots dark, the player's yellow helmet with a top in the team colour
    void Dress(Livery l)
    {
        if (rigSmr == null) return;
        People.DriverPalette(pal, l, HelmetCol); // (suit in the team colour, trim on the stripes / belt / cuffs, yellow helmet)
        // (the hero driver's red race suit (People2 pack, own colours): the helmet in it, red with a white band)
        Color hr = new Color(0.80f, 0.06f, 0.09f).linear, hw = new Color(0.93f, 0.93f, 0.92f).linear;
        pal[People.RHelmet] = new Vector4(hr.r, hr.g, hr.b, 0.8f); pal[People.RHelmetTop] = new Vector4(hw.r, hw.g, hw.b, 0.8f);
        rigBlock.Clear();
        rigBlock.SetVectorArray("_Pal", pal);
        rigBlock.CopySHCoefficientArraysFrom(sh);
        rigSmr.SetPropertyBlock(rigBlock);
        if (helmetMr != null) helmetMr.SetPropertyBlock(rigBlock);
    }

    // ------------------------------------------------------------------ per frame (menu pages only)
    // the turntable: drag sideways in area to turn the driver, with a little fling
    public void Spin(Rect area)
    {
        if (root == null) return;
        int id = GUIUtility.GetControlID(FocusType.Passive);
        var e = Event.current;
        switch (e.GetTypeForControl(id))
        {
            case EventType.MouseDown:
                if (e.button == 0 && area.Contains(e.mousePosition))
                {
                    GUIUtility.hotControl = id; dragging = true; spinVel = 0f;
                    dragLastX = e.mousePosition.x; dragLastT = Time.realtimeSinceStartup; e.Use();
                }
                break;
            case EventType.MouseDrag:
                if (GUIUtility.hotControl == id)
                {
                    float deg = -(e.mousePosition.x - dragLastX) / Mathf.Max(1f, Screen.height) * 220f;
                    driverYaw += deg;
                    float now = Time.realtimeSinceStartup, ddt = Mathf.Max(1f / 120f, now - dragLastT);
                    spinVel = Mathf.Lerp(spinVel, deg / ddt, 0.5f);
                    dragLastX = e.mousePosition.x; dragLastT = now; e.Use();
                }
                break;
            case EventType.MouseUp:
                if (GUIUtility.hotControl == id) { GUIUtility.hotControl = 0; dragging = false; spinVel = Mathf.Clamp(spinVel, -360f, 360f); e.Use(); }
                break;
        }
    }

    // once a frame (Repaint) while a menu page is up. gestures: the Home page (the driver's random gestures)
    public void Tick(int shot, bool gestures)
    {
        if (root == null) return;
        if (Application.targetFrameRate != MenuFps) { savedFps = Application.targetFrameRate; Application.targetFrameRate = MenuFps; }
        bool show = shot != ShotHidden;
        int mask = show ? 1 << Layer : 0;
        if (cam.cullingMask != mask) cam.cullingMask = mask; // hidden: the camera only clears (the page covers it)
        if (!show) return;
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f), t = Time.unscaledTime;
        if (!dragging && Mathf.Abs(spinVel) > 0.05f)
        {
            driverYaw += spinVel * dt;
            spinVel *= Mathf.Exp(-2.4f * dt);
        }
        driverPivot.localRotation = Quaternion.Euler(0f, driverYaw, 0f);
        if (rig != null) Animate(t, dt, gestures);
        Frame(shot, dt);
    }

    static float Env(float t, float len) => Mathf.SmoothStep(0f, 1f, t / 0.5f) * (1f - Mathf.SmoothStep(0f, 1f, (t - (len - 0.6f)) / 0.6f));
    static void Turn(Transform b, float deg, Vector3 axis) { b.rotation = Quaternion.AngleAxis(deg, axis) * b.rotation; }

    // (Adi: "the arms feel like they are at the back of the shoulder instead of the front") the shoulders rolled forward
    // and settled a little: each clavicle turned so the shoulder joint comes shFwd forward and shDrop down, as a relaxed
    // man stands (the clip held them braced back); the arms then hang from there
    void Shoulders(Vector3 fwd, Vector3 up)
    {
        for (int k = 0; k < 2; k++)
        {
            Transform cl = rig.b[k == 0 ? People.JClavL : People.JClavR], ua = rig.b[k == 0 ? People.JUpL : People.JUpR];
            Vector3 v = ua.position - cl.position;
            cl.rotation = Quaternion.FromToRotation(v, v + fwd * shFwd - up * shDrop) * cl.rotation;
        }
    }

    // calm gestures only (no shoulder rolls or anything that reads as squaring up): adjust the gloves, a hand to the
    // visor, a glance aside, arms folded, a nod; with mocap (People.Mocap) also a wave and a talking gesture
    const int GGloves = 0, GVisor = 1, GGlance = 2, GFold = 3, GNod = 4, GWave = 5, GTalk = 6, GCount = 5, GCountMocap = 7;

    void Animate(float t, float dt, bool gestures)
    {
        // a new gesture every 6-12 s (Home only); one that has started always plays to its end
        if (gKind < 0 && gestures && t >= nextG)
        {
            int n = People.Mocap ? GCountMocap : GCount;
            int k = Random.Range(0, n); if (k == gLast) k = (k + 1) % n;
            if (pose != 0) k = gLast == GGlance ? GNod : GGlance; // (hands are posed: only the head moves)
            gKind = gLast = k; gT = 0f; gLen = k == GGlance ? 2.6f : k == GFold ? 4f : k == GWave ? Mathf.Min(3.2f, People.Length(People.MWave)) : k == GTalk ? 3.8f : 3.2f;
        }
        float gw = 0f;
        if (gKind >= 0)
        {
            gT += dt; gw = Env(gT, gLen);
            if (gT >= gLen) { gKind = -1; gw = 0f; nextG = t + Random.Range(6f, 12f); }
        }
        if (!gestures && gKind < 0) nextG = Mathf.Max(nextG, t + 3f);

        bool mocap = People.Mocap; float pw = mocap ? 0.3f : 1f; // (the mocap idle stands, breathes and shifts by itself)
        People.Sample(People.MIdle, t, buf);
        if (gKind == GFold) { People.Sample(People.FoldArms, gT + 0.4f, buf2); People.Blend(buf, buf2, gw, buf); }
        else if (gKind == GNod) { People.Sample(People.Yes, gT, buf2); People.Blend(buf, buf2, gw * 0.7f, buf); }
        else if (gKind == GWave) { People.Sample(People.MWave, gT, buf2); People.Blend(buf, buf2, gw, buf); }
        else if (gKind == GTalk) { People.Sample(People.MTalk, gT + 0.5f, buf2); People.Blend(buf, buf2, gw * 0.85f, buf); }
        if (pose == 1) { People.Sample(People.FoldArms, 1.6f, buf2); for (int j = People.JClavL; j <= People.JHandR; j++) buf.q[j] = buf2.q[j]; }
        rig.Apply(buf);
        rig.Upright(0.85f); // (Adi: a confident upright stance, not the clip's bent knees and hunched back)
        if (pose != 0) { Hero(t); return; }

        var tr = rig.tr; Vector3 right = tr.right, fwd = tr.forward, up = tr.up;
        var b = rig.b;
        // over that: chest up a touch, shoulders dropped, feet a little closer together (a normal stance, not a wide one)
        Turn(b[People.JSpine3], -1.5f, right);
        Turn(b[People.JClavL], 3f * pw, fwd); Turn(b[People.JClavR], -3f * pw, fwd);
        Shoulders(fwd, up);
        Turn(b[People.JThighL], 3.5f * pw, fwd); Turn(b[People.JCalfL], -3.5f * pw, fwd);
        Turn(b[People.JThighR], -3.5f * pw, fwd); if (calfR >= 0) Turn(b[calfR], 3.5f * pw, fwd);
        // breathing (~4.2 s): small
        float br = Mathf.Sin(t * 1.5f) * pw;
        Turn(b[People.JSpine3], -0.5f * br, right);
        Turn(b[People.JClavL], -0.5f * br, fwd); Turn(b[People.JClavR], 0.5f * br, fwd);
        // weight from one foot to the other (slow, uneven)
        float ws = (Mathf.Sin(t * 0.7f) + 0.35f * Mathf.Sin(t * 1.9f + 1.3f)) * 0.75f * pw;
        b[People.JPelvis].position += right * (0.010f * ws);
        Turn(b[People.JPelvis], 1.3f * ws, fwd); Turn(b[People.JSpine1], -1.1f * ws, fwd);
        // arms hang naturally at his sides (two-bone IK; the clip's arms are held wide), except while folded
        float hang = (gKind == GFold || gKind == GWave || gKind == GTalk ? 1f - gw : 1f) * (mocap ? 0.35f : 1f);
        Hang(true, hang, t, right, fwd, up);
        Hang(false, hang, t, right, fwd, up);
        if (gKind == GGloves && gw > 0.001f)
        {
            var lt = rig.Pelvis + fwd * 0.28f + up * 0.12f - right * 0.04f;
            rig.Arm(true, lt, gw, -fwd - right * 0.3f);
            var rt = rig.Palm(true) + right * 0.05f + up * 0.02f + fwd * (0.015f * Mathf.Sin(gT * 8f));
            rig.Arm(false, rt, gw, -fwd + right * 0.3f);
        }
        else if (gKind == GVisor && gw > 0.001f)
        {
            var hp = b[People.JHead].position;
            rig.Arm(false, hp + fwd * 0.17f + right * 0.05f - up * 0.02f, gw, right - up * 0.6f);
        }
        // the head: a slow wander ahead, or a glance aside (to his left, as if at the pit wall)
        var head = b[People.JHead].position;
        var look = head + fwd * 3f + right * (Mathf.Sin(t * 0.23f) * 0.6f + Mathf.Sin(t * 0.61f) * 0.2f) + up * (Mathf.Sin(t * 0.17f) * 0.12f + 0.02f);
        rig.LookAt(look, 0.5f);
        if (gKind == GGlance) rig.LookAt(head - right * 3f + fwd * 1.2f - up * 0.1f, gw);
        // soft contact shadow under him on the paper (local to the studio root; the ellipse stays level to the camera)
        if (blob != null)
        {
            var pel = rig.Pelvis - Origin; pel.y = 0f;
            blob.Begin(); blob.Set(0, pel, Vector3.forward, 0.30f, 2.2f, 0.62f); blob.Flush(); blob.Show(true); // a wide, soft ellipse (~18% darker at its centre)
        }
    }

    // the promo stance (pose 1-3; square and planted), over the idle clip made upright: see `pose`
    void Hero(float t)
    {
        var b = rig.b; var tr = rig.tr; Vector3 right = tr.right, fwd = tr.forward, up = tr.up;
        Transform fl = b[People.JFootL], fr = b[footR];
        Vector3 pL = fl.position, pR = fr.position; Quaternion qL = fl.rotation, qR = fr.rotation;
        Vector3 c = (pL + pR) * 0.5f; float ank = Mathf.Min(pL.y, pR.y);
        Vector3 sL = Vector3.Dot(pL - pR, right) > 0f ? right : -right; // the side his left leg is on
        Vector3 sS = -sL;
        // (Adi: a square, planted stance: no hip tilt or weight on one leg) hips level and centred, only a tiny sway
        float ws = 0.006f * Mathf.Sin(t * 0.55f);
        float br = Mathf.Sin(t * 1.5f);
        var pel = b[People.JPelvis];
        pel.position += sS * ws;
        Turn(b[People.JSpine2], -2f, up); Turn(b[People.JSpine3], -2f, up);              // chest a touch towards the camera
        // (Adi: the chest was pushed out and the arms trailed behind) a neutral chest, a touch forward, breathing only
        Turn(b[People.JSpine2], chestLean * 0.5f, right); Turn(b[People.JSpine3], chestLean * 0.5f - 0.5f * br, right);
        Turn(b[People.JClavL], -0.5f * br, fwd); Turn(b[People.JClavR], 0.5f * br, fwd);
        Shoulders(fwd, up);
        // feet: shoulder-width apart, level with each other, toes a little out
        Vector3 cf = new Vector3(c.x, ank, c.z);
        Leg(People.JThighR, calfR, fr, cf + sS * 0.17f, qR, fwd + sS * 0.2f, up, 8f * Vector3.Dot(Vector3.Cross(fwd, sS), up));
        Leg(People.JThighL, People.JCalfL, fl, cf + sL * 0.17f, qL, fwd + sL * 0.2f, up, 8f * Vector3.Dot(Vector3.Cross(fwd, sL), up));
        // arms: 1 folded (the clip), 2 both hands on the hips, 3 the standing side's hand on the hip, the other hanging,
        // 4 both at his sides, the hands just clear of the thighs (as F1 promo photos)
        if (pose == 4) { Side(true, t, right, fwd, up); Side(false, t, right, fwd, up); }
        else if (pose == 5) { Side(true, t, right, fwd, up); HoldHelmet(false, sS == right ? sS : -sL, t, fwd, up); }
        else if (pose == 2 || pose == 3)
        {
            for (int k = 0; k < 2; k++)
            {
                bool left = k == 0; Vector3 side = left ? sL : sS;
                if (pose == 3 && left) { Hang(true, 1f, t, right, fwd, up); continue; }
                var hip = pel.position + side * 0.165f + up * 0.06f + fwd * 0.07f; // (Adi: on the front of the hip, not round the back)
                rig.Arm(left, hip, 1f, side * 1.6f - fwd * 0.1f); // elbows out to the sides
                var hd = b[left ? People.JHandL : People.JHandR];
                hd.rotation = Quaternion.FromToRotation(rig.ForearmDir(left), (fwd * 0.55f - up * 0.6f + side * 0.1f).normalized) * hd.rotation; // fingers forward and down over the hip
            }
        }
        // nothing may pass into anything else: the arms are pushed out of the torso, the thighs and the calves
        if (clear != null && pose != 1 && useClear) clear.Solve(-fwd + sL * 0.6f, -fwd + sS * 0.6f);
        if (pose == 5) PlaceHelmet(false, sS, fwd, up);
        if (clipDbg && clear != null && t >= clipLogT)
        {
            clipLogT = t + 1f;
            float g = clear.MinClearance(out int pa, out int pb);
            Debug.Log("BODYCLEAR pose=" + pose + " min=" + g.ToString("0.000") + " m (" + BodyClear.Name(pa) + " / " + BodyClear.Name(pb) + ") push L " + clear.LastPushL.ToString("0.000") + " R " + clear.LastPushR.ToString("0.000") + " hit L " + clear.LastHitL + " R " + clear.LastHitR);
            Debug.Log("BODYCLEAR " + clear.DescribePose());
            if (!clipShapeLogged) { clipShapeLogged = true; Debug.Log("BODYCLEAR shape " + clear.Describe()); }
        }
        // eyes on the camera, with a slow small wander; a glance aside or a nod now and then
        var head = b[People.JHead].position;
        var toCam = camPos - head; toCam.y = 0f; toCam = toCam.sqrMagnitude > 1e-4f ? toCam.normalized : fwd; // level, towards the camera
        var look = head + toCam * 3f + right * (Mathf.Sin(t * 0.23f) * 0.25f) + up * (Mathf.Sin(t * 0.17f) * 0.08f - 0.12f);
        rig.LookAt(look, 0.8f);
        float gw = gKind >= 0 ? Env(gT, gLen) : 0f;
        if (gKind == GGlance) rig.LookAt(head + sL * 3f + fwd * 1.5f - up * 0.1f, gw);
        else if (gKind == GNod) Turn(b[People.JHead], 6f * gw * Mathf.Sin(gT * 5f), right);
        if (blob != null)
        {
            var bp = rig.Pelvis - Origin; bp.y = 0f;
            blob.Begin(); blob.Set(0, bp, Vector3.forward, 0.30f, 2.2f, 0.62f); blob.Flush(); blob.Show(true);
        }
    }

    // a leg onto a planted ankle point, knee towards pole; the foot kept at its world rotation turned out by toe deg
    void Leg(int thigh, int calf, Transform foot, Vector3 target, Quaternion footRot, Vector3 pole, Vector3 up, float toe)
    {
        Transform T = rig.b[thigh], C = rig.b[calf];
        Vector3 a = T.position, e = C.position, h = foot.position;
        People.TwoBone(a, target, (e - a).magnitude, (h - e).magnitude, pole, out Vector3 mid, out Vector3 end);
        T.rotation = Quaternion.FromToRotation(e - a, mid - a) * T.rotation;
        Vector3 e2 = C.position, h2 = foot.position;
        C.rotation = Quaternion.FromToRotation(h2 - e2, end - e2) * C.rotation;
        foot.rotation = Quaternion.AngleAxis(toe, up) * footRot;
    }

    // pose 4: an arm hanging long at his side (as F1 promo photos): nearly straight, the palm by the outside of the thigh;
    // BodyClear then moves it just clear of the thigh and hip
    void Side(bool left, float t, Vector3 right, Vector3 fwd, Vector3 up)
    {
        var b = rig.b;
        Transform ua = b[left ? People.JUpL : People.JUpR], la = b[left ? People.JLoL : People.JLoR], hd = b[left ? People.JHandL : People.JHandR];
        float l1 = (la.position - ua.position).magnitude, l2 = (hd.position - la.position).magnitude;
        Vector3 out_ = ua.position - rig.Pelvis; out_ -= up * Vector3.Dot(out_, up); out_ = out_.sqrMagnitude > 1e-6f ? out_.normalized : right;
        float sway = Mathf.Sin(t * 0.9f + (left ? 0f : 1.7f)) * 0.006f;
        // forward of his hips by hangFwd (not of the shoulder: the hand stays in front of the body line however he stands)
        var palm = ua.position - up * ((l1 + l2 + 0.075f) * hangDrop) + out_ * hangOut + fwd * (Vector3.Dot(rig.Pelvis - ua.position, fwd) + hangFwd + sway);
        rig.Arm(left, palm, 1f, -fwd + out_ * 0.3f);
    }

    // pose 5: the helmet hangs at his side from his right hand (as F1 promo photos), upside down with the visor to the
    // front, his fingers round the chin bar; the helmet first pushed clear of his thigh and hip (BodyClear), the hand on it
    const float GripUp = 0.10f, GripFwd = 0.06f; // the palm from the helmet's centre: up, forward (m)
    void HoldHelmet(bool left, Vector3 side, float t, Vector3 fwd, Vector3 up)
    {
        var b = rig.b;
        Transform ua = b[left ? People.JUpL : People.JUpR], la = b[left ? People.JLoL : People.JLoR], hd = b[left ? People.JHandL : People.JHandR];
        float arm = (la.position - ua.position).magnitude + (hd.position - la.position).magnitude + 0.075f;
        float sway = Mathf.Sin(t * 0.9f + 1.7f) * 0.005f;
        Vector3 c = ua.position - up * (arm * 0.99f + GripUp) + side * 0.02f + fwd * (Vector3.Dot(rig.Pelvis - ua.position, fwd) + 0.10f + sway);
        if (clear != null && useClear) { clear.SetProp(false, c, HelmetR, left); c = clear.ClearProp(c, HelmetR); }
        rig.Arm(left, c + up * GripUp + fwd * GripFwd, 1f, -fwd + side * 0.4f);
        hd.localRotation = People.bodies[People.DriverBody].q[left ? People.JHandL : People.JHandR]; // a straight wrist, fingers down into the chin bar
        if (clear != null) clear.SetProp(true, c, HelmetR, left);
    }

    // the helmet under the palm where the arm ended up (after BodyClear): crown down, visor to the front, a little out
    void PlaceHelmet(bool left, Vector3 side, Vector3 fwd, Vector3 up)
    {
        if (helmet == null) return;
        Vector3 c = rig.Palm(left) - up * GripUp - fwd * GripFwd;
        // the arm may not have reached the cleared point exactly: clear it again and put the hand back on it
        for (int i = 0; i < 2 && clear != null && useClear; i++)
        {
            Vector3 c2 = clear.ClearProp(c, HelmetR);
            if ((c2 - c).sqrMagnitude < 1e-6f) break;
            rig.Arm(left, c2 + up * GripUp + fwd * GripFwd, 1f, -fwd + side * 0.4f);
            c = rig.Palm(left) - up * GripUp - fwd * GripFwd;
        }
        Vector3 hUp = (-up + side * 0.25f).normalized, hFwd = (fwd - hUp * Vector3.Dot(fwd, hUp)).normalized;
        Quaternion rot = Quaternion.LookRotation(hFwd, hUp) * helmetFrameInv;
        helmet.SetPositionAndRotation(c - rot * helmetCentre, rot);
        if (clear != null) clear.SetProp(true, c, HelmetR, left);
    }

    // one arm hanging relaxed: the palm a little below the hip, just outside the thigh, elbow slightly bent and back
    void Hang(bool left, float w, float t, Vector3 right, Vector3 fwd, Vector3 up)
    {
        if (w <= 0.001f) return;
        var b = rig.b;
        Transform ua = b[left ? People.JUpL : People.JUpR], la = b[left ? People.JLoL : People.JLoR], hd = b[left ? People.JHandL : People.JHandR];
        float l1 = (la.position - ua.position).magnitude, l2 = (hd.position - la.position).magnitude;
        float side = left ? -1f : 1f, sway = Mathf.Sin(t * 0.9f + (left ? 0f : 1.7f)) * 0.01f;
        var palm = ua.position - up * ((l1 + l2) * 0.92f + 0.06f) + right * (side * 0.05f) + fwd * (0.04f + sway);
        rig.Arm(left, palm, w, -fwd + right * (side * 0.35f));
    }

    // the camera for the page: the driver standing in the middle of the page, his feet just above the bottom rule and
    // his helmet under the top rule (Home and Driver frame him the same way, so going between them does not move him)
    void Frame(int shot, float dt)
    {
        Vector3 subject, pos; float fov, fx;
        if (shot == ShotDriver) { subject = new Vector3(0f, 0.80f, 0f); pos = new Vector3(0.12f, 1.0f, -6.0f); fov = 30f; fx = 0.5f; }
        else { subject = new Vector3(0f, 0.86f, 0f); pos = new Vector3(0f, 1.0f, -4.7f); fov = 30f; fx = HomeX; } // Home: big, left of the tiles
        if (zoom > 1f) { subject.y = zoomY; pos.y = zoomY; fov /= zoom; }
        subject += Origin; pos += Origin;
        float aspect = Screen.height > 0 ? Screen.width / (float)Screen.height : 1.78f;
        var dir = subject - pos; float dist = dir.magnitude;
        var side = Vector3.Cross(Vector3.up, dir).normalized;
        float tanH = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * aspect;
        var look = subject + side * ((0.5f - fx) * 2f * tanH * dist); // the subject at fx across the screen
        if (!camSet) { camPos = pos; camLook = look; camFov = fov; camSet = true; }
        else
        {
            float k = 1f - Mathf.Exp(-4.5f * dt);
            camPos = Vector3.Lerp(camPos, pos, k); camLook = Vector3.Lerp(camLook, look, k); camFov = Mathf.Lerp(camFov, fov, k);
        }
        cam.transform.position = camPos; cam.transform.LookAt(camLook); cam.fieldOfView = camFov;
        FitBackdrop();
    }
}
