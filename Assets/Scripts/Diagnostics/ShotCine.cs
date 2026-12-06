// ShotCine.cs — cinematic still cameras for the screenshot harness only (DebugShots / Tools/Shots/shoot.py; never in
// normal play). Params:
//   fly=x,y,z      a free camera in the player car's frame (m: right, up, forward), e.g. fly=0.6,0.35,7 = low in front
//   at=x,y,z       its look target in the car frame (default 0,0.55,0 = the car's middle)        fov=deg (default 40)
//   three=1        rivals 0 and 1 beside the player, a little behind (three wide), the rest behind them
//   overview=pitch the whole circuit from the air: camera over the circuit's middle, pitched this many deg down
//                  (default 50), backed off along yaw= (deg, 0 = from the south) until the lap fits the frame
//   tvwide=deg     cam=tv: the TV camera's own spot, this wide          tvtop=1: looking straight down on the TV
//                  camera and the car (the car's side up)               tvprobe=1: log what the TV camera's line meets
using System.Collections.Generic;
using UnityEngine;

public partial class GameManager
{
    bool shotFly, shotThree; float shotOverview = -1f, shotYaw, shotFov = 40f;
    Vector3 shotFlyOff, shotAt = new Vector3(0f, 0.55f, 0f);
    float shotTvWide, shotTvProbeT = -10f; bool shotTvTop, shotTvProbe;

    void ShotsCineParams(Dictionary<string, string> q)
    {
        shotFly = TryVec(DebugShots.Get(q, "fly", ""), ref shotFlyOff);
        TryVec(DebugShots.Get(q, "at", ""), ref shotAt);
        shotFov = DebugShots.GetF(q, "fov", shotFly ? 40f : 45f);
        shotThree = DebugShots.Get(q, "three", "0") == "1";
        string ov = DebugShots.Get(q, "overview", "");
        if (ov.Length > 0) shotOverview = DebugShots.GetF(q, "overview", 50f);
        shotYaw = DebugShots.GetF(q, "yaw", 0f);
        shotTvWide = DebugShots.GetF(q, "tvwide", 0f);
        shotTvTop = DebugShots.Get(q, "tvtop", "0") == "1";
        shotTvProbe = DebugShots.Get(q, "tvprobe", "0") == "1";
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
        if (cam != null && tvLastFrame == Time.frameCount) ShotTv();
        if (cam == null || (!shotFly && shotOverview < 0f)) return;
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
        }
        else
        {
            cam.transform.position = tr.TransformPoint(shotFlyOff);
            cam.transform.LookAt(tr.TransformPoint(shotAt), tr.up);
            cam.nearClipPlane = 0.05f;
        }
        cam.fieldOfView = shotFov;
    }

    // cam=tv: what the TV camera stands in and films through (tvprobe=1), its spot wide (tvwide=) or from above (tvtop=1)
    void ShotTv()
    {
        if (shotTvProbe && Time.unscaledTime > shotTvProbeT + 1.5f) { shotTvProbeT = Time.unscaledTime; TvProbe(); }
        if (shotTvTop)
        {
            var d = tvLook - tvPos; d.y = 0f; float len = Mathf.Max(10f, d.magnitude); d = d.sqrMagnitude > 1e-4f ? d.normalized : Vector3.forward;
            var mid = (tvPos + tvLook) * 0.5f; float hgt = Mathf.Max(60f, len * 1.3f);
            cam.transform.position = new Vector3(mid.x, Mathf.Max(tvPos.y, tvLook.y) + hgt, mid.z);
            cam.transform.rotation = Quaternion.LookRotation(Vector3.down, d);
            cam.fieldOfView = 60f; cam.nearClipPlane = 0.5f; cam.farClipPlane = Mathf.Max(cam.farClipPlane, hgt + 400f);
        }
        else if (shotTvWide > 0f) { cam.fieldOfView = shotTvWide; cam.nearClipPlane = 0.05f; }
    }

    void TvProbe()
    {
        Vector3 a = tvPos, dir = tvLook - tvPos; float len = dir.magnitude; if (len < 0.5f) return; dir /= len;
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var sb = new System.Text.StringBuilder(2048);
        sb.Append("[TvProbe] cam ").Append(a.ToString("F1")).Append(" look ").Append(tvLook.ToString("F1")).Append(" dist ").Append(len.ToString("F1", inv))
          .Append(" cur ").Append(tvCur).Append(" at ").Append(tvCur >= 0 && tvCur < tvAt.Count ? tvAt[tvCur] : -1).Append(" caridx ").Append(tvCarIdx)
          .Append(" ground ").Append(CamGround(a.x, a.z).ToString("F1", inv)).Append(" fov ").Append(tvFov.ToString("F1", inv));
        // the registered crowns (RealWorld.CardCrowns, as BuildTvCams reads them) within 12 m of the line
        int nc = 0;
        for (int k = 0; k < RealWorld.CardCrowns.Count; k++)
        {
            var f = RealWorld.CardCrowns[k]; float r = f.w * 0.3f, y0 = f.y + f.w * 0.3f, y1 = f.y + f.w * 0.98f;
            var c = new Vector3(f.x, (y0 + y1) * 0.5f, f.z);
            float t = Mathf.Clamp(Vector3.Dot(c - a, dir), 0f, len); var p = a + dir * t;
            float off = new Vector2(c.x - p.x, c.z - p.z).magnitude;
            if (off > r + 12f) continue;
            if (++nc > 14) continue;
            sb.Append(" ;; crown t=").Append(t.ToString("F1", inv)).Append(" off=").Append(off.ToString("F1", inv)).Append(" r=").Append(r.ToString("F1", inv))
              .Append(" y ").Append(y0.ToString("F1", inv)).Append("..").Append(y1.ToString("F1", inv)).Append(" lineY ").Append(p.y.ToString("F1", inv))
              .Append(" at ").Append(f.x.ToString("F1", inv)).Append(',').Append(f.z.ToString("F1", inv));
        }
        sb.Append(" ;; crowns near the line: ").Append(nc);
        for (int k = 0; k < ModelLib.TreeFeet.Count; k++)
        {
            var f = ModelLib.TreeFeet[k]; var c = new Vector3(f.x, f.y + f.w * 0.6f, f.z);
            float t = Mathf.Clamp(Vector3.Dot(c - a, dir), 0f, len); var p = a + dir * t;
            float off = new Vector2(c.x - p.x, c.z - p.z).magnitude;
            if (off < ModelLib.TreeWidth[k] * 0.5f + 8f)
                sb.Append(" ;; model tree t=").Append(t.ToString("F1", inv)).Append(" off=").Append(off.ToString("F1", inv)).Append(" w=").Append(ModelLib.TreeWidth[k].ToString("F1", inv)).Append(" h=").Append(f.w.ToString("F1", inv));
        }
        // what the line actually meets: mesh colliders on the renderers whose bounds it crosses (screenshots only)
        var ray = new Ray(a, dir); var added = new List<MeshCollider>();
        foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
        {
            var rd = mf.GetComponent<MeshRenderer>(); var m = mf.sharedMesh;
            if (rd == null || !rd.enabled || m == null || !rd.bounds.IntersectRay(ray, out float d0) || d0 > len) continue;
            if (!m.isReadable) { sb.Append(" ;; unreadable ").Append(mf.name).Append(" d0=").Append(d0.ToString("F1", inv)); continue; }
            var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = m; added.Add(mc);
        }
        UnityEngine.Physics.SyncTransforms();
        var hits = UnityEngine.Physics.RaycastAll(a, dir, len);
        System.Array.Sort(hits, (h1, h2) => h1.distance.CompareTo(h2.distance));
        for (int k = 0; k < hits.Length && k < 10; k++)
        {
            var h = hits[k]; var tf = h.collider.transform;
            string path = tf.parent != null ? tf.parent.name + "/" + tf.name : tf.name;
            sb.Append(" ;; hit ").Append(h.distance.ToString("F1", inv)).Append(' ').Append(path).Append(" mat ")
              .Append(h.collider.GetComponent<MeshRenderer>() != null && h.collider.GetComponent<MeshRenderer>().sharedMaterial != null ? h.collider.GetComponent<MeshRenderer>().sharedMaterial.name : "-")
              .Append(" p ").Append(h.point.ToString("F1")).Append(" tri ").Append(h.triangleIndex);
            var mf = h.collider.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null && h.triangleIndex >= 0)
            {
                var m = mf.sharedMesh; var tris = m.triangles; var vs = m.vertices; int i0 = tris[h.triangleIndex * 3];
                var cols = m.colors; var uvs = m.uv;
                sb.Append(" v0 ").Append(tf.TransformPoint(vs[i0]).ToString("F1"));
                if (uvs.Length > i0) sb.Append(" uv ").Append(uvs[i0].ToString("F2"));
                if (cols.Length > i0) sb.Append(" col ").Append(cols[i0].ToString("F2"));
            }
            // the nearest registered crown to the hit, and if the hit is inside its box
            float bestD = 1e9f; int bk = -1;
            for (int c = 0; c < RealWorld.CardCrowns.Count; c++) { var f = RealWorld.CardCrowns[c]; float dd = new Vector2(f.x - h.point.x, f.z - h.point.z).sqrMagnitude; if (dd < bestD) { bestD = dd; bk = c; } }
            if (bk >= 0)
            {
                var f = RealWorld.CardCrowns[bk]; float r = f.w * 0.3f;
                bool inBox = Mathf.Abs(h.point.x - f.x) <= r && Mathf.Abs(h.point.z - f.z) <= r && h.point.y >= f.y + f.w * 0.3f && h.point.y <= f.y + f.w * 0.98f;
                sb.Append(" | crown ").Append(Mathf.Sqrt(bestD).ToString("F1", inv)).Append(" m off, r ").Append(r.ToString("F1", inv)).Append(", y ")
                  .Append((f.y + f.w * 0.3f).ToString("F1", inv)).Append("..").Append((f.y + f.w * 0.98f).ToString("F1", inv)).Append(inBox ? " INSIDE" : " outside");
            }
        }
        sb.Append(" ;; hits ").Append(hits.Length).Append(", colliders ").Append(added.Count);
        foreach (var mc in added) UnityEngine.Object.Destroy(mc);
        Debug.Log(sb.ToString());
    }
}
