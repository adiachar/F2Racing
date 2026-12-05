// PracticeGhost.cs — the practice ghost car's drawing (GameManagerPractice.cs moves it): one GameObject with one
// MeshRenderer, CarModel.GhostMesh (car_far merged: body, tyres, helmet) and F2/GhostCar (translucent, per-vertex
// light, fog). No shadows, probes or colliders. Per frame only a transform set and, when it changed, one float.
// (Not the penalty "ghost" look of a real car: that is CarGhost.cs.)
using UnityEngine;
using UnityEngine.Rendering;

public sealed class PracticeGhost
{
    static readonly int AlphaId = Shader.PropertyToID("_Alpha");
    static readonly int ColorId = Shader.PropertyToID("_Color");
    static int on = -1;
    // the Practice setup's "Ghost car" option (saved as "ghost"): 0 off, 1 your best lap, 2 the gold-medal ghost
    public static int Mode
    {
        get { if (on < 0) on = Mathf.Clamp(PlayerPrefs.GetInt("ghost", 1), 0, 2); return on; }
        set { on = Mathf.Clamp(value, 0, 2); PlayerPrefs.SetInt("ghost", on); }
    }
    public static bool On => Mode > 0;
    public static bool Gold => Mode == 2;
    public void SetGold(bool gold) { if (mat != null) mat.SetColor(ColorId, gold ? new Color(1f, 0.78f, 0.2f, 1f) : new Color(0.62f, 0.86f, 1f, 1f)); }

    GameObject go; Transform tr; Material mat; float alpha = -1f; bool shown;

    public static PracticeGhost Create()
    {
        var mesh = CarModel.GhostMesh();
        var sh = Resources.Load<Shader>("GhostCar");
        if (mesh == null || sh == null || !sh.isSupported) return null;
        var g = new PracticeGhost { go = new GameObject("PracticeGhost") };
        g.tr = g.go.transform; g.tr.localScale = Vector3.one * CarModel.RootScale;
        g.go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = g.go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = g.mat = new Material(sh) { name = "PracticeGhost" };
        mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
        mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        mr.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        g.go.SetActive(false);
        Object.DontDestroyOnLoad(g.go);
        return g;
    }

    public void Show(Vector3 p, Quaternion q, float a)
    {
        if (go == null) return;
        if (!shown) { go.SetActive(true); shown = true; }
        tr.SetPositionAndRotation(p, q);
        if (Mathf.Abs(a - alpha) > 0.004f) { alpha = a; mat.SetFloat(AlphaId, a); }
    }

    public void Hide()
    {
        if (go == null || !shown) return;
        go.SetActive(false); shown = false;
    }
}
