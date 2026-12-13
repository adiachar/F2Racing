// TreeStudio.cs — screenshot harness only (DebugShots / Tools/Shots/shoot.py; never in normal play): every card tree of
// the foliage atlas in a plain studio, so a review sees each tree by itself under neutral light.
//   treestudio=1  conifers (spruce x3, umbrella pine x2)     2  broad-leaf (round x3, oak x2, poplar x2)
//              3  palms x2, scrub, forest edge bands x2
// Built once, 400 m above the player's car (nothing of the world in frame), grey floor and backdrop; lit by a fixed
// key light from the camera's left plus a soft fill (vertex light, as the bake stores it: 0.5 = full), fog off.
using System.Collections.Generic;
using UnityEngine;

public partial class GameManager
{
    int shotStudio; GameObject studioRoot; Vector3 studioCam, studioAt;

    struct StudioTree { public EnvTex.Card card; public float w, h, vFrom; public bool band; }
    static StudioTree ST(EnvTex.Card c, float w, float h, float vFrom = 0f, bool band = false) => new StudioTree { card = c, w = w, h = h, vFrom = vFrom, band = band };

    static StudioTree[] StudioGroup(int g)
    {
        switch (g)
        {
            case 1: return new[] { ST(EnvTex.Card.Spruce, 7.2f, 15f), ST(EnvTex.Card.Spruce2, 7.2f, 15f), ST(EnvTex.Card.Spruce3, 7.2f, 15f), ST(EnvTex.Card.Pine, 9.5f, 9.6f), ST(EnvTex.Card.Pine2, 9.5f, 9.6f) };
            case 2: return new[] { ST(EnvTex.Card.Broadleaf, 8.8f, 10f), ST(EnvTex.Card.Broadleaf2, 8.8f, 10f), ST(EnvTex.Card.Broadleaf3, 8.8f, 10f), ST(EnvTex.Card.Oak, 10.6f, 9.2f), ST(EnvTex.Card.Oak2, 10.6f, 9.2f), ST(EnvTex.Card.Poplar, 4.4f, 12.5f), ST(EnvTex.Card.Poplar2, 4.4f, 12.5f) };
            default: return new[] { ST(EnvTex.Card.Palm, 8.4f, 9.4f), ST(EnvTex.Card.Palm2, 8.4f, 9.4f), ST(EnvTex.Card.Oak, 3.8f, 2.2f, EnvTex.CrownFrom), ST(EnvTex.Card.Grove, 22f, 13f, 0f, true), ST(EnvTex.Card.Grove2, 22f, 13f, 0f, true) };
        }
    }

    // ShotCamera, first: true when the studio camera took the frame
    bool TreeStudioCamera(Transform tr)
    {
        if (shotStudio <= 0 || cam == null) return false;
        if (studioRoot == null) BuildTreeStudio(tr);
        RenderSettings.fog = false;
        cam.transform.position = studioCam; cam.transform.LookAt(studioAt, Vector3.up);
        cam.nearClipPlane = 0.3f; cam.farClipPlane = 2000f; cam.fieldOfView = 32f;
        return true;
    }

    void BuildTreeStudio(Transform tr)
    {
        var trees = StudioGroup(shotStudio);
        var R = tr.right; R.y = 0f; R = R.sqrMagnitude > 1e-4f ? R.normalized : Vector3.right;
        var F = Vector3.Cross(R, Vector3.up); // away from the camera
        var O = tr.position + Vector3.up * 400f;
        float gap = 3f, W = -gap, H = 0f;
        foreach (var t in trees) { W += t.w + gap; H = Mathf.Max(H, t.h); }
        var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var uv2 = new List<Vector2>();
        var col = new List<Color>(); var tri = new List<int>();
        float x = -W * 0.5f; var white = Color.white;
        foreach (var t in trees)
        {
            var foot = O + R * (x + t.w * 0.5f); x += t.w + gap;
            if (t.band) { Environment.Card4(v, n, uv, uv2, col, tri, foot, R * (t.w * 0.5f), t.h, t.card, 0f, false, -F, 0f, 0f, white, white); continue; }
            for (int c = 0; c < 3; c++)
            {
                float ang = (20f + c * 60f) * Mathf.Deg2Rad; // the first card a little turned from the camera, as on track
                var half = (R * Mathf.Cos(ang) + F * Mathf.Sin(ang)) * (t.w * 0.5f);
                Environment.Card4(v, n, uv, uv2, col, tri, foot, half, t.h, t.card, t.vFrom, false, Vector3.zero, 0f, 0f, white, white);
            }
        }
        // studio light: key from the camera's left, above and in front; a soft fill; the foot of a crown a little darker
        var key = (-R * 0.55f - F * 0.6f + Vector3.up * 0.75f).normalized;
        for (int i = 0; i < v.Count; i++)
        {
            float ndl = Mathf.Max(0f, Vector3.Dot(n[i].normalized, key)), up = Mathf.Clamp01((v[i].y - O.y) / H);
            float k = (0.42f + 0.62f * ndl) * (0.75f + 0.25f * up) * 0.5f;
            col[i] = new Color(k, k, k * 0.98f, 1f);
        }
        studioRoot = new GameObject("TreeStudio");
        var mesh = new Mesh { name = "StudioTrees", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetUVs(1, uv2); mesh.SetColors(col); mesh.SetTriangles(tri, 0);
        mesh.RecalculateBounds();
        var go = new GameObject("StudioTrees"); go.transform.SetParent(studioRoot.transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mat = Environment.FoliageMaterial(); mat.SetVector("_Trans", Vector4.zero); // no back-light glow in the studio
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        // grey floor and a lighter backdrop (the baked shader: vertex colour 0.5 = the texture's own colour)
        var sh = Resources.Load<Shader>("Baked");
        float S = W + 120f;
        Quad(studioRoot.transform, sh, O - R * S - F * S, O + R * S - F * S, O + R * S + F * 18f, O - R * S + F * 18f, new Color(0.34f, 0.34f, 0.35f));
        Vector3 b0 = O + F * 18f - R * S, b1 = O + F * 18f + R * S;
        Quad(studioRoot.transform, sh, b0, b1, b1 + Vector3.up * (H * 4f + 60f), b0 + Vector3.up * (H * 4f + 60f), new Color(0.44f, 0.45f, 0.47f));
        // camera: the whole row in frame, a little above the crowns' middle
        float tanH = Mathf.Tan(16f * Mathf.Deg2Rad), asp = Mathf.Max(0.5f, cam.aspect);
        float dist = Mathf.Max(W * 0.56f / (tanH * asp), H * 0.62f / tanH);
        studioAt = O + Vector3.up * (H * 0.5f);
        studioCam = studioAt - F * dist + Vector3.up * (H * 0.12f);
        Debug.Log($"[TreeStudio] group {shotStudio}: {trees.Length} trees, row {W:0} m, camera {dist:0} m back");
    }

    static void Quad(Transform parent, Shader sh, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color k)
    {
        var m = new Mesh { name = "StudioQuad" };
        m.vertices = new[] { a, b, c, d }; m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        var nn = Vector3.Cross(c - a, b - a).normalized; m.normals = new[] { nn, nn, nn, nn };
        var kc = k * 0.5f; kc.a = 1f; m.colors = new[] { kc, kc, kc, kc };
        m.uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
        var go = new GameObject("StudioQuad"); go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = m;
        var mat = sh != null ? new Material(sh) : WorldBuilder.Mat(k);
        if (sh != null) { mat.mainTexture = Texture2D.whiteTexture; mat.color = Color.white; }
        var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
    }
}
