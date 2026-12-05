// CarMirrors.cs — live rear-view mirrors on the player's car, Ultra graphics only (Lower levels keep the dark glass
// with a fixed sky / road split: CarPaint's mirror branch, no cost).
//
// One small camera at the driver's head looks back over the car (both mirrors' views side by side, ~100 degrees across)
// into one 384 x 96 render texture: no MSAA, 120 m far plane, no shadows. It is drawn only while the main camera sits
// at the cockpit / halo position (from the chase or TV views the mirrors are a few pixels), and only every second frame.
// CarPaint's mirror glass (the "metal" part's faces at |x| > 0.45, object y 0.702 .. 0.745) reads its half of the
// texture (_F2MirrorTex, _F2MirrorOn 1), flipped as a mirror flips, and shows it as the glass's final colour (the
// texture already holds the graded world: no second grade). Nothing per frame allocates; off = one bool test.
using UnityEngine;

public class CarMirrors : MonoBehaviour
{
    const int W = 384, H = 96;
    static readonly int OnId = Shader.PropertyToID("_F2MirrorOn"), TexId = Shader.PropertyToID("_F2MirrorTex");
    Camera cam; RenderTexture rt; bool on; int frame;

    void LateUpdate()
    {
        var main = Camera.main;
        bool want = UltraLook.Live && main != null && main.isActiveAndEnabled && AtEye(main.transform.position);
        if (want != on) { on = want; Shader.SetGlobalFloat(OnId, on ? 1f : 0f); if (!on) Release(); }
        if (!on) return;
        if (cam == null && !Make()) { on = false; Shader.SetGlobalFloat(OnId, 0f); return; }
        if ((++frame & 1) != 0) return; // every second frame: a mirror at 30-60 Hz reads the same at race speed
        cam.cullingMask = main.cullingMask;
        cam.Render();
    }

    // the main camera at the driver's eye or the halo cam (car frame): where the mirrors are big on screen
    bool AtEye(Vector3 p)
    {
        p = transform.InverseTransformPoint(p);
        return Mathf.Abs(p.x) < 0.5f && p.y > 0.4f && p.y < 1.7f && p.z > -0.7f && p.z < 0.8f;
    }

    bool Make()
    {
        if (!SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGB32)) return false;
        rt = new RenderTexture(W, H, 16, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "F2Mirrors", antiAliasing = 1, useMipMap = false, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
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
        cam.fieldOfView = 26f; cam.aspect = (float)W / H; // ~100 degrees across: both mirrors' views side by side
        cam.nearClipPlane = 0.35f; cam.farClipPlane = 120f;
        cam.allowMSAA = false; cam.allowHDR = false; cam.useOcclusionCulling = false;
        cam.clearFlags = CameraClearFlags.Skybox;
        cam.renderingPath = RenderingPath.Forward;
        Shader.SetGlobalTexture(TexId, rt);
        return true;
    }

    void Release()
    {
        if (cam != null) { Destroy(cam.gameObject); cam = null; }
        if (rt != null) { rt.Release(); Destroy(rt); rt = null; }
    }

    void OnDisable() { if (on) { on = false; Shader.SetGlobalFloat(OnId, 0f); } Release(); }
}
