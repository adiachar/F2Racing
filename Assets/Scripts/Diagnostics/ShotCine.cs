// ShotCine.cs — cinematic still cameras for the screenshot harness only (DebugShots / Tools/Shots/shoot.py; never in
// normal play). Params:
//   fly=x,y,z      a free camera in the player car's frame (m: right, up, forward), e.g. fly=0.6,0.35,7 = low in front
//   at=x,y,z       its look target in the car frame (default 0,0.55,0 = the car's middle)        fov=deg (default 40)
//   three=1        rivals 0 and 1 beside the player, a little behind (three wide), the rest behind them
//   overview=pitch the whole circuit from the air: camera over the circuit's middle, pitched this many deg down
//                  (default 50), backed off along yaw= (deg, 0 = from the south) until the lap fits the frame
//   ortho=1        the overview through an orthographic lens (a map: no perspective)
//   tile=x,z,size  straight down, orthographic: the square of `size` m centred on world (x, z) fills the frame (a map
//                  tile; with bake=1, DebugShots.Bake, for the track guide). The player car is hidden in bake shots.
//   edge=m         bake=1 straight down: the mapped land's square edge fades to black over this many metres (default
//                  300, 0 off); the flat ground frame round it, the far skyline and the sky are hidden, the clear black
using System.Collections.Generic;
using UnityEngine;

public partial class GameManager
{
    bool shotFly, shotThree, shotOrtho, shotTileOn; float shotOverview = -1f, shotYaw, shotFov = 40f;
    Vector3 shotFlyOff, shotAt = new Vector3(0f, 0.55f, 0f), shotTile;
    BakeEdgeFade bakeFade; bool bakeHidden;

    void ShotsCineParams(Dictionary<string, string> q)
    {
        shotFly = TryVec(DebugShots.Get(q, "fly", ""), ref shotFlyOff);
        TryVec(DebugShots.Get(q, "at", ""), ref shotAt);
        shotFov = DebugShots.GetF(q, "fov", shotFly ? 40f : 45f);
        shotThree = DebugShots.Get(q, "three", "0") == "1";
        string ov = DebugShots.Get(q, "overview", "");
        if (ov.Length > 0) shotOverview = DebugShots.GetF(q, "overview", 50f);
        shotYaw = DebugShots.GetF(q, "yaw", 0f);
        shotOrtho = DebugShots.Get(q, "ortho", "0") == "1";
        shotTileOn = TryVec(DebugShots.Get(q, "tile", ""), ref shotTile) && shotTile.z > 1f;
        shotStudio = DebugShots.GetInt(q, "treestudio", 0); // treestudio=1..3: the card trees in a plain studio (TreeStudio.cs)
    }

    static bool TryVec(string s, ref Vector3 v)
    {
        if (string.IsNullOrEmpty(s)) return false;
        var p = s.Split(',');
        if (p.Length != 3) return false;
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        if (!float.TryParse(p[0], System.Globalization.NumberStyles.Float, inv, out float x)) return false;
        if (!float.TryParse(p[1], System.Globalization.NumberStyles.Float, inv, out float y)) return false;
        if (!float.TryParse(p[2], System.Globalization.NumberStyles.Float, inv, out float z)) return false;
        v = new Vector3(x, y, z); return true;
    }

    // ShotPlace, after the rivals are spread: three wide (rival 0 left, rival 1 right, both 2.5 m behind)
    void ShotsThreeWide(int i, double hw)
    {
        if (!shotThree || rivals.Count < 2) return;
        int N = track.N, j = ((i - (int)System.Math.Round(6.5 / track.ds)) % N + N) % N; // 6.5 m behind: both in frame beside the hero car
        double c = System.Math.Max(-hw + 3.3, System.Math.Min(hw - 3.3, line.off[i]));
        var p = track.pts[i];                                         // the hero car to the middle of the three
        car.x = p.x + p.nx * c; car.y = p.y + p.ny * c; px = car.x; py = car.y;
        rivals[0].Place(j, System.Math.Max(-hw, c - 3.3), car.vx);
        rivals[1].Place(j, System.Math.Min(hw, c + 3.3), car.vx);
    }

    // GameManager.LateUpdate, last: the still camera replaces whatever camera the shot used
    void ShotCamera(Transform tr)
    {
        if (FilmKerbCamera()) return; // film=race kcam= (ShotRaceFilm.cs)
        if (TreeStudioCamera(tr)) return; // treestudio= (TreeStudio.cs)
        if (cam == null || (!shotFly && shotOverview < 0f && !shotTileOn)) return;
        if (DebugShots.Bake)
        {
            // (every frame: a quality change resets them) full detail at any distance; the cars' layer off
            QualitySettings.lodBias = 1000f; QualitySettings.maximumLODLevel = 0;
            cam.cullingMask &= ~(1 << LightBake.CarLayer);
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
            if (!bakeHidden) bakeHidden = BakeHide();
            if (bakeFade == null) { bakeFade = cam.gameObject.AddComponent<BakeEdgeFade>(); bakeFade.width = DebugShots.GetF(DebugShots.Query(), "edge", 300f); }
            bakeFade.cam = cam;
        }
        if (shotTileOn)
        {
            float tx = shotTile.x, tz = shotTile.y, half = shotTile.z * 0.5f;
            cam.orthographic = true; cam.orthographicSize = half;
            cam.transform.position = new Vector3(tx, WorldBuilder.H(tx, tz) + 3000f, tz);
            cam.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
            cam.nearClipPlane = 1f; cam.farClipPlane = 6000f;
            return;
        }
        if (shotOverview >= 0f)
        {
            float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue, ySum = 0f;
            for (int k = 0; k < track.N; k += 8)
            {
                var p = track.pts[k];
                float x = (float)p.x, z = (float)p.y;
                if (x < x0) x0 = x; if (x > x1) x1 = x; if (z < z0) z0 = z; if (z > z1) z1 = z;
                ySum += WorldBuilder.H(x, z);
            }
            var mid = new Vector3((x0 + x1) * 0.5f, ySum / Mathf.Max(1, track.N / 8), (z0 + z1) * 0.5f);
            float ext = Mathf.Max(x1 - x0, z1 - z0) * 0.62f;          // half the lap's size, a little margin
            float dist = ext / Mathf.Tan(shotFov * 0.5f * Mathf.Deg2Rad);
            var dir = Quaternion.Euler(shotOverview, shotYaw, 0f) * Vector3.forward;
            cam.transform.position = mid - dir * dist;
            cam.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
            cam.farClipPlane = dist * 2.5f + 3000f; cam.nearClipPlane = 1f;
            cam.orthographic = shotOrtho;
            if (shotOrtho) { cam.orthographicSize = ext; return; }
        }
        else
        {
            cam.transform.position = tr.TransformPoint(shotFlyOff);
            cam.transform.LookAt(tr.TransformPoint(shotAt), tr.up);
            cam.nearClipPlane = 0.05f;
        }
        cam.fieldOfView = shotFov;
    }
    // bake=1: what lies past the mapped land (the flat ground frame, the far skyline, the sky dome and its clouds) off,
    // once the world is built; true when done
    static readonly string[] BakeOff = { "EnvGroundFrame", "FarSkyline", "Sky", "Clouds", "SunGlare" };
    static bool BakeHide()
    {
        if (GameObject.Find("World") == null) return false;
        ModelInstancing.Off = true; // (the GPU-instanced model trees too: painted in the colour map, RealWorld.BakeCrown)
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            var t = r.transform;
            // (the trees: painted into the land's colour map in this mode, RealWorld.BakeCrown; from straight above the
            // upright cards and the model trees' leaf clumps read as dark specks)
            var m = r.sharedMaterial; if (m != null && m.shader != null && m.shader.name.Contains("Foliage")) { r.enabled = false; continue; }
            for (int up = 0; up < 3 && t != null; up++, t = t.parent)
                if (System.Array.IndexOf(BakeOff, t.name) >= 0) { r.enabled = false; break; }
        }
        return true;
    }
}

// bake=1 (the track guide's map), straight-down orthographic shots: the mapped land's square edge fades to black over
// `width` m, drawn over the frame in screen space, and everything past it is black. Shot builds only.
sealed class BakeEdgeFade : MonoBehaviour
{
    public Camera cam; public float width;
    static Texture2D ramp, rampV, solid; // (black, its alpha 1 at the edge to 0 inside: across x / down y)
    void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || cam == null || !cam.orthographic || width <= 0f) return;
        var g = RealWorld.Region; if (g.width <= 0f || g.height <= 0f) return; // (the real terrain's square)
        Vector3 a = cam.WorldToScreenPoint(new Vector3(g.xMin, 0f, g.yMin)), b = cam.WorldToScreenPoint(new Vector3(g.xMax, 0f, g.yMax));
        Vector3 c = cam.WorldToScreenPoint(new Vector3(g.xMin, 0f, g.yMax));
        if (Mathf.Abs(c.x - a.x) > 2f || b.x <= a.x || b.y <= a.y) return; // (only an unturned straight-down view: +x right, +z up)
        if (ramp == null)
        {
            ramp = new Texture2D(64, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (int i = 0; i < 64; i++) { float u = i / 63f; ramp.SetPixel(i, 0, new Color(0f, 0f, 0f, 1f - u * u * (3f - 2f * u))); }
            ramp.Apply();
            rampV = new Texture2D(1, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (int j = 0; j < 64; j++) { float u = 1f - j / 63f; rampV.SetPixel(0, j, new Color(0f, 0f, 0f, 1f - u * u * (3f - 2f * u))); } // (row 63: the top)
            rampV.Apply();
            solid = new Texture2D(1, 1, TextureFormat.RGBA32, false); solid.SetPixel(0, 0, Color.black); solid.Apply();
        }
        float H = Screen.height, W = Screen.width;
        float x0 = a.x, x1 = b.x, y0 = H - b.y, y1 = H - a.y;             // GUI: y down
        float f = width * (x1 - x0) / g.width;
        // outside the land: black
        GUI.DrawTexture(new Rect(0f, 0f, Mathf.Max(0f, x0), H), solid);
        GUI.DrawTexture(new Rect(x1, 0f, Mathf.Max(0f, W - x1), H), solid);
        GUI.DrawTexture(new Rect(x0, 0f, x1 - x0, Mathf.Max(0f, y0)), solid);
        GUI.DrawTexture(new Rect(x0, y1, x1 - x0, Mathf.Max(0f, H - y1)), solid);
        // the fade inside each side (black at the edge, clear `width` m in)
        GUI.DrawTextureWithTexCoords(new Rect(x0, y0, f, y1 - y0), ramp, new Rect(0f, 0f, 1f, 1f));
        GUI.DrawTextureWithTexCoords(new Rect(x1 - f, y0, f, y1 - y0), ramp, new Rect(1f, 0f, -1f, 1f));
        GUI.DrawTextureWithTexCoords(new Rect(x0, y0, x1 - x0, f), rampV, new Rect(0f, 0f, 1f, 1f));
        GUI.DrawTextureWithTexCoords(new Rect(x0, y1 - f, x1 - x0, f), rampV, new Rect(0f, 1f, 1f, -1f));
    }
}
