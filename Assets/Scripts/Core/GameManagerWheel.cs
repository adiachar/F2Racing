// GameManagerWheel.cs — the third steering style (Adi, Dec 17): a faint F1 steering wheel bottom left, turned by a
// thumb on its side like a real wheel. Settings > Controls > Steering: Drag / Tilt / Wheel (save key "steerWheel").
//  * The thumb lands anywhere in the left steering zone (as drag steering) and grabs the wheel where it is; its angle
//    around the wheel's hub then turns the wheel by the same angle (a thumb on the left grip pushed up = a right turn).
//    Near the hub (under 14 units) the angle is too jumpy to read, so the wheel holds still there.
//  * WheelFull degrees of wheel = full steering input at 100 % sensitivity (Steering sensitivity scales it, as for
//    drag); the wheel stops at the angle that gives full input. Let go and the input goes to 0 at once (as drag: the
//    car's own steering rack brings the wheels back), and the drawn wheel springs back to centre.
//  * The input then goes through the same ShapeSteer and AssistSteer as drag steering (ReadInput). Physics unchanged.
//  * Drawing (Adi: "put our original steering itself with low opacity"): the cockpit's own F1 wheel model
//    (SteeringWheel.cs, Resources/Wheel) is rendered ONCE into a texture by a throw-away orthographic camera, then
//    drawn faint and rotated, one DrawTexture a frame; nothing allocated per frame. The shape made in code below only
//    stands in if the model's shader cannot load.
using UnityEngine;
using static HudDraw;

public partial class GameManager
{
    bool wheelSteer;                                // Steering = Wheel (tilt is false then)
    float wheelAspect = 0.62f;                      // the wheel picture's height / width
    const float WheelFull = 90f, WheelDead = 1.5f;  // degrees of wheel for full input at 100 % sensitivity (a real F1 wheel: ~90-100), centre dead zone
    float wheelAng, wheelThumb, wheelShow;          // the wheel's angle (deg, + right), the thumb's angle round the hub, the drawn angle
    bool wheelGrab, shotWheelHeld; int wheelFinger = -1;   // shotWheelHeld: a screenshot draws the wheel as held (wheelang=)
    Texture wheelTex;

    // the wheel's box: bottom left, clear of the dash (4:3 screens: it shrinks)
    Rect WheelRect => Lay(LayWheel, WheelRect0);
    Rect WheelRect0
    {
        get
        {
            float x0 = hudL + S(4), room = Screen.width * 0.5f - S(DashW * 0.5f) - S(12) - x0;
            float w = Mathf.Clamp(room, S(90), S(128)), h = w * wheelAspect;
            float cx = x0 + w * 0.5f, cy = hudB - S(12) - w * 0.5f;   // half the width below the hub: a quarter turn stays on screen
            return new Rect(Mathf.Round(cx - w * 0.5f), Mathf.Round(cy - h * 0.5f), Mathf.Round(w), Mathf.Round(h));
        }
    }

    // ReadInput: a touch in the steering zone while Steering = Wheel; returns true while it steers
    bool WheelTouch(int finger, Vector2 p, bool began, bool ended)
    {
        if (finger != wheelFinger && (began || wheelFinger < 0)) { wheelFinger = finger; wheelGrab = false; }
        if (finger != wheelFinger || ended) return false;
        var c = WheelRect.center; float dx = p.x - c.x, dy = c.y - p.y;
        if (dx * dx + dy * dy > S(14) * S(14))
        {
            float th = Mathf.Atan2(dx, dy) * Mathf.Rad2Deg;   // clockwise from straight up (GUI y is down)
            if (!wheelGrab) { wheelThumb = th; wheelGrab = true; }
            float lim = WheelDead + (WheelFull - WheelDead) / Mathf.Max(0.1f, steerGain);   // full input is always reachable
            wheelAng = Mathf.Clamp(wheelAng + Mathf.DeltaAngle(wheelThumb, th), -lim, lim);
            wheelThumb = th;
        }
        // a 1.5 degree dead zone at the centre: thumb shake must not weave the car at 300 km/h (Car physics lane, Dec 17)
        float eff = Mathf.Abs(wheelAng) <= WheelDead ? 0f : wheelAng - Mathf.Sign(wheelAng) * WheelDead;
        dragSteer = Mathf.Clamp(eff / (WheelFull - WheelDead) * steerGain, -1f, 1f);
        return true;
    }
    // a touch for the wheel: one that starts within its full-turn circle (a little larger), wherever the player put it;
    // a finger already on it keeps steering wherever it slides
    bool WheelZone(int finger, Vector2 p)
    {
        if (finger == wheelFinger) return true;
        var r = WheelRect; float rad = r.width * 0.62f;
        return (p - r.center).sqrMagnitude < rad * rad;
    }
    void WheelRelease() { wheelFinger = -1; wheelGrab = false; wheelAng = 0f; }

    void DrawSteerWheel()
    {
        if (Event.current.type != EventType.Repaint) return;
        if (wheelTex == null) { wheelTex = SnapWheelModel(); if (wheelTex == null) wheelTex = MakeWheelTex(); }
        bool held = wheelFinger >= 0 || shotWheelHeld;
        float target = held ? (shotWheelHeld ? wheelShow : wheelAng) : 0f;
        wheelShow = held ? target : Mathf.Lerp(wheelShow, 0f, 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime));
        var r = WheelRect;
        var m = GUI.matrix; var oc = GUI.color;
        GUIUtility.RotateAroundPivot(wheelShow, r.center);
        GUI.color = new Color(1f, 1f, 1f, held ? 0.72f : 0.4f);    // faint until a thumb is on it (Adi: low opacity)
        GUI.DrawTexture(r, wheelTex);
        GUI.matrix = m; GUI.color = oc;
        if (!held) TF(new Rect(r.x, r.center.y + r.width * 0.5f - S(2), r.width, S(10)), "TURN THE WHEEL", UiKit.Semi, 6.2f, new Color(1f, 1f, 1f, 0.45f), TextAnchor.MiddleCenter);
    }

    // the cockpit wheel, seen from the driver, rendered once (far below the circuit, on the cars' layer so the cars' sun
    // lights it; only this throw-away camera looks there) into a texture with a clear background; null if it cannot
    Texture SnapWheelModel()
    {
        GameObject go = null, cg = null; RenderTexture rt = null, prev = RenderTexture.active;
        try
        {
            go = new GameObject("HudWheelSnap"); go.layer = LightBake.CarLayer;
            go.transform.position = new Vector3(0f, -4000f, 0f);
            var sw = SteeringWheel.Attach(go);
            if (sw == null || sw.SharedMesh == null) return null;
            go.AddComponent<MeshFilter>().sharedMesh = sw.SharedMesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = sw.Mat; sw.Bind(mr);
            // a still picture cannot show the live gear / speed (Adi: "correct, else remove it"): the display and the shift lights dark
            sw.Mat.SetTexture(Shader.PropertyToID("_Dash"), Texture2D.blackTexture); sw.Mat.SetVector(Shader.PropertyToID("_Led"), new Vector4(0f, 2f, 0f, 0f));
            var b = sw.SharedMesh.bounds; Vector3 ext = b.extents;
            if (ext.x <= 0f || ext.y <= 0f) return null;
            int w = 512, h = Mathf.Clamp(Mathf.RoundToInt(w * ext.y / ext.x), 128, 512);
            wheelAspect = (float)h / w;
            rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = QualitySettings.antiAliasing > 1 ? 4 : 1 };
            cg = new GameObject("HudWheelCam"); var cam = cg.AddComponent<Camera>();
            cam.enabled = false; cam.orthographic = true; cam.orthographicSize = ext.y * 1.04f; cam.aspect = (float)w / h;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.cullingMask = 1 << LightBake.CarLayer; cam.allowHDR = false; cam.allowMSAA = rt.antiAliasing > 1;
            Vector3 c = go.transform.TransformPoint(b.center);
            float back = ext.z + 1f;
            cg.transform.SetPositionAndRotation(c - go.transform.forward * back, Quaternion.LookRotation(go.transform.forward, go.transform.up)); // the driver looks at its -z face
            cam.nearClipPlane = 0.01f; cam.farClipPlane = back + ext.z + 1f;
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "HudWheel", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 2 };
            RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, w, h), 0, 0, false); RenderTexture.active = prev;
            tex.Apply(true, true);
            return tex;
        }
        catch (System.Exception) { return null; }
        finally
        {
            RenderTexture.active = prev;
            if (rt != null) { rt.Release(); Object.Destroy(rt); }
            if (cg != null) Object.DestroyImmediate(cg);
            if (go != null) { var sw = go.GetComponent<SteeringWheel>(); if (sw != null && sw.Mat != null) Object.Destroy(sw.Mat); Object.DestroyImmediate(go); }
        }
    }

    // a driver's-eye F1 wheel: a dark see-through body and two grips with a white outline (it reads on any background),
    // the display, a row of shift lights on top and coloured buttons. Signed distance fields, anti-aliased. Made once.
    static Texture2D MakeWheelTex()
    {
        const int W = 256, H = 160;
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 2 };
        var px = new Color32[W * H];
        float s = W * 0.5f, aa = 1.3f / s, stroke = 2.6f / s;
        Color fill = new Color(0.05f, 0.06f, 0.08f, 0.62f), grip = new Color(0.10f, 0.11f, 0.13f, 0.72f), line = new Color(1f, 1f, 1f, 0.95f);
        Color dispC = new Color(0.08f, 0.32f, 0.40f, 0.85f);
        Color[] rev = { new Color(0.2f, 0.9f, 0.4f), new Color(0.2f, 0.9f, 0.4f), new Color(0.2f, 0.9f, 0.4f), new Color(1f, 0.25f, 0.2f), new Color(1f, 0.25f, 0.2f), new Color(1f, 0.25f, 0.2f), new Color(0.35f, 0.5f, 1f), new Color(0.35f, 0.5f, 1f), new Color(0.35f, 0.5f, 1f) };
        Color[] btn = { new Color(1f, 0.25f, 0.2f), new Color(0.3f, 0.55f, 1f), new Color(1f, 0.82f, 0.15f), new Color(0.2f, 0.85f, 0.45f) };
        float[] bx = { -0.40f, 0.40f, -0.22f, 0.22f }, by = { 0.13f, 0.13f, 0.22f, 0.22f };
        for (int j = 0; j < H; j++)
            for (int i = 0; i < W; i++)
            {
                float u = (i + 0.5f) / s - 1f, v = ((H - 1 - j) + 0.5f - H * 0.5f) / s;   // v: + down (the top of the image = - v)
                float body = RBox(u, v + 0.02f, 0.58f, 0.33f, 0.15f);
                float gs = Mathf.Min(RBox(u + 0.75f, v - 0.05f, 0.19f, 0.48f, 0.17f), RBox(u - 0.75f, v - 0.05f, 0.19f, 0.48f, 0.17f));
                float d = Mathf.Min(body, gs);
                Color c = new Color(0f, 0f, 0f, 0f);
                c = Over(c, gs < body ? grip : fill, Cov(d, aa));
                float disp = RBox(u, v + 0.10f, 0.25f, 0.10f, 0.03f);
                c = Over(c, dispC, Cov(disp, aa));
                c = Over(c, line, Cov(Mathf.Abs(disp) - stroke * 0.35f, aa) * 0.6f);
                for (int k = 0; k < rev.Length; k++) c = Over(c, rev[k], Cov(Circ(u - (-0.28f + 0.07f * k), v + 0.27f, 0.024f), aa));
                for (int k = 0; k < btn.Length; k++) c = Over(c, btn[k], Cov(Circ(u - bx[k], v - by[k], 0.05f), aa));
                c = Over(c, line, Cov(Mathf.Abs(Circ(u, v - 0.18f, 0.06f)) - stroke * 0.3f, aa));      // the rotary in the middle
                c = Over(c, line, Cov(Mathf.Abs(d) - stroke * 0.5f, aa));                               // the outline
                px[j * W + i] = c;
            }
        tex.SetPixels32(px); tex.Apply(true, true);
        return tex;
    }
    static float Cov(float d, float aa) => Mathf.Clamp01(0.5f - d / aa);
    static Color Over(Color under, Color top, float k)
    {
        float a = top.a * k, oa = a + under.a * (1f - a);
        if (oa <= 0f) return new Color(0f, 0f, 0f, 0f);
        return new Color((top.r * a + under.r * under.a * (1f - a)) / oa, (top.g * a + under.g * under.a * (1f - a)) / oa, (top.b * a + under.b * under.a * (1f - a)) / oa, oa);
    }
    static float RBox(float x, float y, float hx, float hy, float r)
    {
        float qx = Mathf.Abs(x) - hx + r, qy = Mathf.Abs(y) - hy + r;
        return Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) + Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f)) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
    }
    static float Circ(float x, float y, float r) => Mathf.Sqrt(x * x + y * y) - r;
}
