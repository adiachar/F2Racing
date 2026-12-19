// CarSunShadow.cs — the cars' sun shadow on the road, every graphics level: the projection formula with SOFT edges
// (Adi: "soft shadows instead of hard shadows"), sharp where the car touches the road and softer the further a part is
// from the road, the way the sun's disc does it (contact hardening).
//
// How (no extra cost per frame; cheaper than the crisp version it replaces):
//  * each near car has its own small shadow texture (128 x 256, two bytes a texel, mips: 87 kB) covering the road round
//    it in the CAR's frame. CarShadow.shader draws the car's shadow copy into it with the projection formula
//    (R = shadow, G = how far each casting part is from the road along the sun's ray);
//  * the texture only changes when the sun moves against the car (it turns, pitches over a crest, bounces). It is
//    redrawn when the shadow would be off by more than ~8 mm (more for a far car), at most 3 cars a frame, the most
//    out of date first; on a straight it is drawn once and then only read. The crisp version re-projected ~10k
//    triangles per car into the screen every frame;
//  * the contact quad that already darkened the road under the car (the sky it hides) now reads this texture too and
//    makes the soft edge with the GPU's own mip filter (CarBlob.shader): one pass, no stencil.
// Off at night, in heavy rain and with the sun on the horizon; it fades out when the car leaves the ground. Far rivals
// (car_far, CarModel.BlobAlone) keep only the sky shade, as before.
// Shade (trees, stands, bridges): the shadow stays, the same as in the sun (Adi, Dec 13: he tried none / half / full
// and chose full). Only the sky shade round the car still follows the shade: per pixel from the road's own sun-shadow
// mask (RoadShadow.cs; the quad gets the track's frame at the car, set when the car passes the next track point,
// ~every 2 m), or without a mask (no bake) from one sample at the car's middle.
// Smooth edges (Adi, Dec 7: "flicking, not smooth"): drawn plain, each texel (~4 cm) was all shadow or none, so the
// edges were stair steps and the thin rear-wing elements came out as broken dashes; and the texture's rectangle was
// worked out afresh on every redraw, so while the car turned the texel grid slid under the shadow and the steps
// crawled. Now the copy is drawn with 4x MSAA into one shared scratch target (resolved into the car's texture by
// one small copy: each texel holds how MUCH of it is in shadow) and the rectangle sits on a steady grid in the car's
// frame (texel size in steps of 2^(1/12), corner on whole texels): a redraw moves the shadow, not the grid under it.
// Cost per redraw: the same draw with 4 samples (on chip), one 128 x 256 copy; still only when the sun moves
// against the car. Without MSAA support it draws straight into the car's texture as before.
// Nothing per frame allocates: the request list is a fixed array, the blocks and the command buffer are reused.
using FormulaSim;
using UnityEngine;
using UnityEngine.Rendering;

[DefaultExecutionOrder(31990)]
public sealed class CarSunShadow : MonoBehaviour
{
    public const int W = 128, H = 256;
    const int Budget = 3;                   // shadow textures redrawn per frame at most
    // the soft edge: width = distance from the casting part x K + Min (car units, ~m). The real sun's disc is 0.53 deg
    // (K 0.0093); the haze round it on a summer day and the eye's own spread read wider: ~2.9 deg (DebugShots soft=)
    public static float SoftK = 0.05f, SoftMin = 0.012f;

    static readonly int CarLitId = Shader.PropertyToID("_CarLit"),
        BlobSunId = Shader.PropertyToID("_BlobSun"), SoftTexId = Shader.PropertyToID("_SoftTex"),
        SoftRectId = Shader.PropertyToID("_SoftRect"), SoftPId = Shader.PropertyToID("_SoftP"), SoftKId = Shader.PropertyToID("_SoftK"),
        WSunId = Shader.PropertyToID("_SoftWSun"), WMapId = Shader.PropertyToID("_SoftWMap"), WPId = Shader.PropertyToID("_SoftWP"),
        TrkId = Shader.PropertyToID("_SoftTrk"), TrkBId = Shader.PropertyToID("_SoftTrkB"), KerbId = Shader.PropertyToID("_SoftKerb");

    // ---- shared
    static Material writer; static bool writerTried; static Mesh mesh; static Bounds meshB;
    static CommandBuffer cmd;
    static RenderTexture msaa, msaaFine; static bool msaaTried, msaaFineTried; // the shared 4x MSAA scratch targets (null: none, draw straight)
    static readonly CarSunShadow[] want = new CarSunShadow[64]; static readonly float[] wantP = new float[64];
    static int wantN, drawnFrame = -1;
    static Vector4 skyArea = new Vector4(-2.2f, 2.2f, -3.6f, 3.8f); // x0, x1, z0, z1 (CarModel.ContactArea)

    // ---- this car
    Transform car, body; MeshRenderer blob; MaterialPropertyBlock bpb; bool isRival, litSet, drawn; float lit = 1f; int phase;
    float blobS = -1f, blobOn = -1f, scale = 1f;
    RenderTexture rt;
    Vector3 sunNow, sunDrawn; float planeNow, planeDrawn = -1e6f, gridX, gridZ; int tw = W, th = H; bool fine;
    Track trkFor; int trkI = -1, trkSet = -2; // the track point the quad's mask frame was set from

    // CarModel.AddSunShadow, after the contact quad is placed (the copy's units -> the car's)
    public static bool Add(GameObject root, Mesh shadowCopy, Bounds copyBounds, float copyToCar, Vector4 area)
    {
        var b = root.transform.Find("ContactShadow"); var br = b != null ? b.GetComponent<MeshRenderer>() : null;
        if (br == null || br.sharedMaterial == null || br.sharedMaterial.shader == null || br.sharedMaterial.shader.name != "F2/CarBlob") return false;
        if (!Writer() || shadowCopy == null) return false;
        if (mesh == null) { mesh = shadowCopy; meshB = copyBounds; }
        skyArea = area;
        var s = root.AddComponent<CarSunShadow>();
        s.blob = br; s.scale = copyToCar;
        return true;
    }
    static bool Writer()
    {
        if (writerTried) return writer != null;
        writerTried = true;
        var sh = Resources.Load<Shader>("CarShadow");
        bool fmt = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RG16) || SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGB32);
        if (sh == null || !sh.isSupported || !fmt) { Debug.Log("CarSunShadow: not supported here (sky shade only)"); return false; }
        writer = new Material(sh) { name = "CarShadowWriter", hideFlags = HideFlags.DontSave };
        cmd = new CommandBuffer { name = "CarSunShadow" };
        return true;
    }
    void Awake()
    {
        car = transform; bpb = new MaterialPropertyBlock();
        var cm = GetComponent<CarModel>();
        if (cm != null) { body = cm.body; isRival = cm.IsRival; }
        phase = Random.Range(0, 4);
    }
    void OnDisable() { litSet = false; }
    void OnDestroy() { if (rt != null) { rt.Release(); Destroy(rt); rt = null; } }

    // the contact quad's two values: written only when they change (read back first: CarGhost's _Ghost stays)
    void Blob(float strength, float sunOn)
    {
        if (blob == null || (Mathf.Abs(strength - blobS) < 0.01f && Mathf.Abs(sunOn - blobOn) < 0.01f)) return;
        blobS = strength; blobOn = sunOn;
        blob.GetPropertyBlock(bpb); bpb.SetVector(BlobSunId, new Vector4(strength, sunOn, 0f, 0f)); blob.SetPropertyBlock(bpb);
    }

    void LateUpdate()
    {
        Flush();
        if (!LightBake.Active || LightBake.Night || car == null || blob == null || !blob.enabled) { Blob(0f, 0f); return; }
        Vector3 s = LightBake.ToSun;
        // the sun on the road here: through the cloud (Sky.SunShare ~1.4 on a clear day), none in heavy rain, none right
        // on the horizon (the game's lowest sun is 8 deg: full there)
        float sun = Mathf.Clamp01((s.y - 0.05f) / 0.07f) * Mathf.Clamp01(Sky.SunShare / 1.1f) * Mathf.Clamp01((0.95f - Weather.Wetness) / 0.95f);
        var cam = Camera.main;
        float d2 = cam != null ? (cam.transform.position - car.position).sqrMagnitude : 0f;
        if (sun < 0.01f || d2 > 130f * 130f) { litSet = false; Blob(0f, sun); return; }
        Vector3 cp = car.position, n = car.up;
        // the ground under the car (Apply keeps the root on it; anything that lifts the car or its body off it fades
        // the shadow out instead of letting it float, and the plane stays on the ground)
        float gy = WorldBuilder.Height != null ? WorldBuilder.H(cp.x, cp.z) : cp.y;
        float lift = Mathf.Max(0f, cp.y - gy);
        if (body != null) lift += Mathf.Max(0f, Vector3.Dot(body.position - cp, n));
        float a = sun * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.1f, 0.45f, lift))); // (kerbs lift <= 5 cm: never fades there)
        // shade (bridges, stands, trees): per pixel from the road's mask when there is one (MaskFrame); else the car's
        // middle: the player's car has its own (_CarLit, smoothed by GameManager), a rival samples the bake every 4th frame
        if (MaskFrame(cp)) lit = 1f;
        else if (!isRival) lit = Shader.GetGlobalFloat(CarLitId);
        else if (!litSet || (Time.frameCount + phase) % 4 == 0)
        {
            float l = LightBake.Sun(cp.x, cp.z, cp.y + 0.6f);
            lit = !litSet ? l : lit + (l - lit) * Mathf.Min(1f, Time.deltaTime * 16f);
            litSet = true;
        }
        float on = Mathf.Clamp01(lit);
        Blob(drawn ? a : 0f, sun * on); // (the shadow itself is not faded in shade: see the top)
        // the sun and the ground in the car's frame; redraw when the shadow would be off by more than ~8 mm here (kept up
        // to date while faded too, so it is right the moment it shows again)
        sunNow = car.InverseTransformDirection(s);
        planeNow = car.InverseTransformPoint(new Vector3(cp.x, Mathf.Min(cp.y, gy), cp.z)).y;
        float pr;
        if (!drawn) pr = 1000f - Mathf.Sqrt(d2) * 0.01f;
        else
        {
            float top = meshB.max.y * scale;
            Vector2 dn = Off(sunNow), dd = Off(sunDrawn);
            float err = (top - planeNow) * (dn - dd).magnitude + Mathf.Abs(planeNow - planeDrawn) * (1f + dn.magnitude);
            // the player's car is the one looked at all race: redrawn from 2 mm, the rivals from 8 mm (more when far)
            pr = err / (isRival ? 0.008f * Mathf.Max(1f, Mathf.Sqrt(d2) / 12f) : 0.002f);
        }
        if (pr < 1f) return;
        // The player's car: drawn now, for this frame's pose, and outside the rivals' budget. Queued with them it was a
        // frame late and, with a field turning in together, waited its turn: the shadow moved in steps (Adi, Dec 12).
        if (!isRival) { cmd.Clear(); if (Draw()) { var was = RenderTexture.active; Graphics.ExecuteCommandBuffer(cmd); RenderTexture.active = was; } cmd.Clear(); }
        else Want(pr);
    }
    // the road mask's frame at the car: the nearest track point (walked from last frame's), its distance along the lap
    // and its tangent / left normal, written to the quad only when the point changes; false: no mask (no bake)
    bool MaskFrame(Vector3 cp)
    {
        var t = RoadShadow.MaskTrack;
        if (t == null || RoadShadow.Mask == null)
        {
            if (trkSet != -1 && blob != null) { blob.GetPropertyBlock(bpb); bpb.SetVector(TrkId, Vector4.zero); bpb.SetFloat(KerbId, 0f); blob.SetPropertyBlock(bpb); trkSet = -1; }
            return false;
        }
        int N = t.N;
        if (t != trkFor || trkI < 0 || trkI >= N || D2(t, trkI, cp) > 900f) // (a new track, or the car is far from its last point: look it up again)
        {
            trkFor = t; trkSet = -2; float best = float.MaxValue; trkI = 0;
            for (int k = 0; k < N; k++) { float dx = (float)t.pts[k].x - cp.x, dz = (float)t.pts[k].y - cp.z, d = dx * dx + dz * dz; if (d < best) { best = d; trkI = k; } }
        }
        else
        {
            float dc = D2(t, trkI, cp);
            for (int it = 0; it < 64; it++)
            {
                float df = D2(t, trkI + 1, cp), db = D2(t, trkI - 1, cp);
                if (df < dc) { trkI = (trkI + 1) % N; dc = df; } else if (db < dc) { trkI = (trkI - 1 + N) % N; dc = db; } else break;
            }
        }
        if (trkI != trkSet && blob != null)
        {
            var p = t.pts[trkI];
            blob.GetPropertyBlock(bpb);
            bpb.SetVector(TrkId, new Vector4((float)p.x, (float)p.y, (float)(trkI * t.ds), 1f));
            bpb.SetVector(TrkBId, new Vector4((float)p.tx, (float)p.ty, (float)p.nx, (float)p.ny));
            bpb.SetFloat(KerbId, KerbTop(t, trkI, (cp.x - (float)p.x) * (float)p.nx + (cp.z - (float)p.y) * (float)p.ny));
            blob.SetPropertyBlock(bpb);
            trkSet = trkI;
        }
        return true;
    }

    // Kerbs under the quad (Adi, Dec 19: "no shadow of the car on the kerb"): the quad lies on the road plane and the
    // kerbs stand 4-14 cm above it, so the kerb hid the shade. CarBlob.shader draws the quad as if raised this high
    // (depth only: the same pixels). 0 where no kerb is within the quad's reach (the road and the run-off: as before).
    // The highest top of a kerb within ~6 m along and 2.6 m across of the car: flat / rounded kerb ~10 cm, + a raised
    // kerb's lift (Track.KerbLift), a sausage behind it 14 cm. Set only when the car passes a track point.
    static float KerbTop(Track t, int i, float lat)
    {
        if (t.kerbL == null) return 0f;
        double hw = t.HalfWidth(i), reach = System.Math.Abs(lat) + 2.6;
        if (reach <= hw) return 0f;
        bool left = lat > 0f; float top = 0f; int N = t.N;
        for (int k = -3; k <= 3; k++)
        {
            int j = ((i + k) % N + N) % N;
            float kw = left ? t.kerbL[j] : t.kerbR[j];
            if (kw <= 0f) continue;
            float h = 0.10f + (t.raiseL != null ? (float)Track.KerbRise * (left ? t.raiseL[j] : t.raiseR[j]) : 0f);
            if (t.sausL != null && (left ? t.sausL[j] : t.sausR[j]) != 0 && reach > hw + kw + Track.SausIn) h = 0.15f;
            if (h > top) top = h;
        }
        return top;
    }

    static float D2(Track t, int k, Vector3 cp) { var p = t.pts[(k % t.N + t.N) % t.N]; float dx = (float)p.x - cp.x, dz = (float)p.y - cp.z; return dx * dx + dz * dz; }

    static RenderTexture Scratch(ref RenderTexture t, ref bool tried, int w, int h, RenderTextureFormat f)
    {
        if (tried) return t;
        tried = true;
        var md = new RenderTextureDescriptor(w, h, f, 0) { useMipMap = false, msaaSamples = 4, sRGB = false };
        int ns = SystemInfo.GetRenderTextureSupportedMSAASampleCount(md);
        if (ns >= 2)
        {
            md.msaaSamples = Mathf.Min(ns, 4);
            // the samples stay on chip where the GPU can (Vulkan / Metal): only the resolved texels are stored
            t = new RenderTexture(md) { name = "CarSunShadowMSAA", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp,
                memorylessMode = RenderTextureMemoryless.MSAA, hideFlags = HideFlags.DontSave };
            if (!t.Create()) { Destroy(t); t = null; }
        }
        Debug.Log(t != null ? $"CarSunShadow: {t.antiAliasing}x MSAA edges ({w} x {h})" : "CarSunShadow: no MSAA (plain edges)");
        return t;
    }

    // the grid's texel size: the next step of 2^(1/12) up from t (so it changes only when the shadow outgrows it)
    static float GridStep(float t) => Mathf.Pow(2f, Mathf.Ceil(Mathf.Log(Mathf.Max(t, 1e-4f), 2f) * 12f) / 12f);

    // how far a point 1 unit up lands from its foot (the sun's ray, car frame)
    static Vector2 Off(Vector3 l) { float y = Mathf.Max(l.y, 0.1f); return new Vector2(l.x / y, l.z / y); }

    void Want(float pr)
    {
        if (wantN < want.Length) { want[wantN] = this; wantP[wantN] = pr; wantN++; }
    }

    // at the first car's LateUpdate of a frame: last frame's requests, the most out-of-date first, in one command buffer
    // (their sun and ground are last frame's too: the shadow is one frame behind the car's turn, ~4 mm at most)
    static void Flush()
    {
        if (drawnFrame == Time.frameCount) return;
        drawnFrame = Time.frameCount;
        if (wantN == 0) return;
        cmd.Clear();
        int n = 0;
        for (int k = 0; k < Budget; k++)
        {
            int best = -1; float bp = 0f;
            for (int i = 0; i < wantN; i++) if (want[i] != null && wantP[i] > bp) { bp = wantP[i]; best = i; }
            if (best < 0) break;
            var c = want[best]; want[best] = null;
            if (c != null && c.isActiveAndEnabled && c.Draw()) n++;
        }
        for (int i = 0; i < wantN; i++) want[i] = null;
        wantN = 0;
        if (n == 0) return;
        var was = RenderTexture.active;
        Graphics.ExecuteCommandBuffer(cmd);
        RenderTexture.active = was;
    }

    static readonly Matrix4x4 Ortho01 = Matrix4x4.Ortho(0f, 1f, 0f, 1f, -1f, 1f);
    bool Draw()
    {
        if (rt == null)
        {
            var f = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RG16) ? RenderTextureFormat.RG16 : RenderTextureFormat.ARGB32;
            // High / Ultra, the player's car (the shadow in the middle of the screen all race): twice the detail, ~2 cm a
            // texel (+0.26 MB, one car), so the wing's and suspension's thin parts are clean lines, not combs
            fine = !isRival && WorldBuilder.Gfx >= 3; tw = fine ? W * 2 : W; th = fine ? H * 2 : H;
            var d = new RenderTextureDescriptor(tw, th, f, 0) { useMipMap = true, autoGenerateMips = false, msaaSamples = 1, sRGB = false };
            rt = new RenderTexture(d) { name = "CarSunShadow", filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            if (!rt.Create()) { Destroy(rt); rt = null; enabled = false; return false; }
        }
        var ms = fine ? Scratch(ref msaaFine, ref msaaFineTried, tw, th, rt.format) : Scratch(ref msaa, ref msaaTried, tw, th, rt.format);
        Vector3 l = sunNow; float py = planeNow;
        float dy = Mathf.Max(l.y, 0.1f);
        Vector2 off = new Vector2(l.x / dy, l.z / dy);
        // the road the shadow can reach: the copy's footprint and its top slid along the sun, with the sky shade's area
        float top = meshB.max.y * scale, h = Mathf.Max(top - py, 0.05f);
        float bx0 = meshB.min.x * scale, bx1 = meshB.max.x * scale, bz0 = meshB.min.z * scale, bz1 = meshB.max.z * scale;
        float x0 = Mathf.Min(Mathf.Min(bx0, bx0 - off.x * h), skyArea.x), x1 = Mathf.Max(Mathf.Max(bx1, bx1 - off.x * h), skyArea.y);
        float z0 = Mathf.Min(Mathf.Min(bz0, bz0 - off.y * h), skyArea.z), z1 = Mathf.Max(Mathf.Max(bz1, bz1 - off.y * h), skyArea.w);
        float tMax = h / dy, edge = tMax * SoftK + SoftMin;      // the widest soft edge: room for it round the shadow
        float m = 0.6f * edge + 0.05f;
        x0 -= m; x1 += m; z0 -= m; z1 += m;
        // the steady grid (see the top): the texel size in steps of 2^(1/12), the corner on whole texels, W x H texels
        // (the size is kept while it still fits and is not over 1.25x what is needed: a change of size moves every
        // edge a little at once, which showed as a small jump in the middle of a corner)
        float nx = (x1 - x0) / (tw - 1), nz = (z1 - z0) / (th - 1);
        float tx = gridX >= nx && gridX <= nx * 1.25f ? gridX : GridStep(nx * 1.08f);
        float tz = gridZ >= nz && gridZ <= nz * 1.25f ? gridZ : GridStep(nz * 1.08f);
        gridX = tx; gridZ = tz;
        x0 = Mathf.Floor(x0 / tx) * tx; x1 = x0 + tw * tx;
        z0 = Mathf.Floor(z0 / tz) * tz; z1 = z0 + th * tz;
        float texel = Mathf.Max(tx, tz);
        // look round over about the widest edge (at least 4 texels, at most 32)
        float look = Mathf.Clamp(Mathf.Log(Mathf.Max(edge / texel, 1f), 2f), 2f, fine ? 6f : 5f);

        // (the writer's values go in as globals, recorded in order: one draw per car in the same buffer)
        cmd.SetGlobalVector(WSunId, new Vector4(l.x, l.y, l.z, 1f / dy));
        cmd.SetGlobalVector(WMapId, new Vector4(x0, z0, 1f / (x1 - x0), 1f / (z1 - z0)));
        cmd.SetGlobalVector(WPId, new Vector4(py, 1f / tMax, scale, 0f));
        // (MSAA: the samples are resolved at the end of the draw and never stored)
        if (ms != null) cmd.SetRenderTarget(ms, RenderBufferLoadAction.DontCare, RenderBufferStoreAction.Resolve);
        else cmd.SetRenderTarget(rt, RenderBufferLoadAction.DontCare, RenderBufferStoreAction.Store);
        cmd.ClearRenderTarget(false, true, Color.clear);
        cmd.SetViewProjectionMatrices(Matrix4x4.identity, Ortho01);
        cmd.DrawMesh(mesh, Matrix4x4.identity, writer, 0, 0);
        if (ms != null) cmd.Blit(ms, rt); // the resolved coverage (R) and mean distance x coverage (G) into the car's texture
        cmd.GenerateMips(rt);

        blob.GetPropertyBlock(bpb);
        bpb.SetTexture(SoftTexId, rt);
        bpb.SetVector(SoftRectId, new Vector4(x0, z0, x1, z1));
        bpb.SetVector(SoftPId, new Vector4(py, 1f / texel, tMax, look));
        bpb.SetVector(SoftKId, new Vector4(SoftK, SoftMin, 0f, 0f));
        if (!drawn) { blobS = -1f; } // (Blob writes the strength from the next frame on)
        blob.SetPropertyBlock(bpb);
        sunDrawn = l; planeDrawn = py; drawn = true;
        return true;
    }
}
