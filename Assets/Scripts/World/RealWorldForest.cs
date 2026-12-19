// Spa trial. Crown cards stay in the existing shadow and wind system.
// Solid wood is a short-range overlay grouped by ground cell, built once.
using System.Collections.Generic;
using UnityEngine;
using Card = EnvTex.Card;

public static partial class RealWorld
{
    static readonly Dictionary<long, MB> nearWood = new Dictionary<long, MB>();
    static Texture2D trunkBark;

    static Card EdgeSpecies(TreeKind kind, uint seed)
    {
        if (kind == TreeKind.Spruce) return seed % 4 == 0 ? Card.Poplar2 : Card.Spruce2;
        return seed % 3 == 0 ? Card.Oak2 : seed % 3 == 1 ? Card.Broadleaf2 : Card.Broadleaf3;
    }

    internal static float PhotoWidth(Card card)
    {
        if (card == Card.Poplar2) return 5.28f; // exposed silver fir
        if (card == Card.Spruce2) return 7.2f; // larch
        return card == Card.Oak2 ? 10.6f : 8.8f;
    }

    static void NearWood(Vector3 foot, Card card, float height, uint seed)
    {
        long cell = Key(Mathf.FloorToInt(foot.x / 80f), Mathf.FloorToInt(foot.z / 80f));
        if (!nearWood.TryGetValue(cell, out var m)) nearWood[cell] = m = new MB();
        bool fir = card == Card.Poplar2, conifer = fir || card == Card.Spruce2;
        float r = Mathf.Clamp(height * (conifer ? 0.016f : 0.024f), 0.12f, 0.42f);
        float yaw = (seed % 6283u) * 0.001f;
        Vector3 lean = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw)) * r;
        Color tint = card == Card.Broadleaf2 ? new Color(2.1f, 2.2f, 2.3f) : new Color(0.62f, 0.57f, 0.52f);
        Vector3 baseRing = foot + Vector3.up * (height * 0.09f);
        Vector3 fork = foot + Vector3.up * (height * (fir ? 0.47f : conifer ? 0.27f : 0.21f));
        Vector3 tip = foot + Vector3.up * (height * 0.74f) + lean;
        Limb(m, foot - Vector3.up * 0.25f, baseRing, r * 1.55f, r, 8, tint);
        Limb(m, baseRing, fork, r, r * 0.76f, 8, tint);
        Limb(m, fork, tip, r * 0.76f, r * 0.1f, 8, tint);
        for (int j = 0; j < 6; j++)
        {
            float a = yaw + j * 2.4f;
            Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            float reach = height * (fir ? 0.065f : conifer ? 0.13f : 0.21f) * (1f - 0.054f * j);
            var start = Vector3.Lerp(fork, tip, j * 0.112f);
            var elbow = start + dir * (reach * 0.47f) + Vector3.up * (reach * (conifer ? 0.04f : 0.46f));
            var end = start + dir * reach + Vector3.up * (reach * (conifer ? 0.16f : 0.74f));
            Limb(m, start, elbow, r * 0.36f, r * 0.21f, 4, tint);
            Limb(m, elbow, end, r * 0.21f, 0.012f, 4, tint);
        }
    }

    static void Limb(MB m, Vector3 start, Vector3 end, float r0, float r1, int sides, Color tint)
    {
        var axis = (end - start).normalized;
        var x = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.95f ? Vector3.forward : Vector3.up).normalized;
        var z = Vector3.Cross(axis, x);
        float repeat = (end - start).magnitude / Mathf.Max(0.45f, 6.28f * r0);
        for (int j = 0; j <= sides; j++)
        {
            float u = (float)j / sides;
            var normal = x * Mathf.Cos(u * 2f * Mathf.PI) + z * Mathf.Sin(u * 2f * Mathf.PI);
            int k = m.v.Count;
            m.v.Add(start + r0 * normal); m.v.Add(end + r1 * normal);
            m.n.Add(normal); m.n.Add(normal);
            m.uv.Add(new Vector2(u, 0)); m.uv.Add(new Vector2(u, repeat));
            m.col.Add(tint); m.col.Add(tint);
            if (j == 0) continue;
            m.tri.Add(k - 2); m.tri.Add(k); m.tri.Add(k + 1);
            m.tri.Add(k - 2); m.tri.Add(k + 1); m.tri.Add(k - 1);
        }
    }

    static void EmitNearWood(Transform root)
    {
        if (nearWood.Count == 0) return;
        if (trunkBark == null)
        {
            var data = Resources.Load<TextAsset>("Textures/bark");
            if (data == null) return;
            trunkBark = new Texture2D(2, 2, TextureFormat.RGBA32, true, false);
            bool loaded = ImageConversion.LoadImage(trunkBark, data.bytes, true);
            Resources.UnloadAsset(data);
            if (!loaded) { Object.Destroy(trunkBark); trunkBark = null; return; }
            trunkBark.wrapMode = TextureWrapMode.Repeat;
        }
        var material = WorldBuilder.Mat(Color.white, trunkBark);
        var group = new List<Renderer>(1);
        int count = 0;
        foreach (var pair in nearWood)
        {
            var m = pair.Value;
            var tile = Child(root, "TracksideWood");
            group.Clear();
            group.Add(Make(m, "EnvModelTrees", material, tile));
            Cull(tile.gameObject, group, 125f);
            count += m.tri.Count / 3;
        }
        Debug.Log("Spa trackside wood: " + count + " triangles in " + nearWood.Count + " cells");
        nearWood.Clear();
    }
}
