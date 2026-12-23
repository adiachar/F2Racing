// RealWorldEmit.cs — materials, and the step that turns the collected meshes into objects. Part of RealWorld (partial class), moved out of RealWorld.cs as it was: no code changed (structure step 2, Docs/STRUCTURE.md).
using System.Collections.Generic;
using FormulaSim;
using UnityEngine;

public static partial class RealWorld
{
    // ---------------------------------------------------------------- materials and objects
    static Material LandMaterial(Texture2D landTex)
    {
        var sh = Resources.Load<Shader>("Baked");
        float w = rx1 - rx0, h = rz1 - rz0;
        if (WorldBuilder.BakeReady && sh != null)
        {
            var m = new Material(sh) { mainTexture = EnvTex.LandDetail(), name = "RealLand" };
            m.EnableKeyword("F2_LAND");
            m.SetTexture("_LandTex", landTex); m.SetTexture("_LandMacro", EnvTex.LandMacro(RenderSettings.sun != null ? -RenderSettings.sun.transform.forward : Vector3.up)); // (crowns lit from the sun)
            m.SetVector("_LandRect", new Vector4(rx0, rz0, 1f / w, 1f / h));
            m.SetFloat("_DetailScale", 1f / 4.5f);
            return m;
        }
        // (no baked lighting: the plain diffuse shader with the colour map stretched over the area)
        var d = WorldBuilder.Mat(Color.white, landTex);
        d.mainTextureScale = new Vector2(1f / w, 1f / h); d.mainTextureOffset = new Vector2(-rx0 / w, -rz0 / h);
        return d;
    }
    static Material BuildingMaterial()
    {
        var sh = Resources.Load<Shader>("Baked");
        if (WorldBuilder.BakeReady && sh != null)
        {
            var m = new Material(sh) { mainTexture = EnvTex.BuildingAtlas(), name = "RealBuildings" };
            m.EnableKeyword("F2_ATLAS");
            return m;
        }
        return WorldBuilder.Mat(new Color(0.9f, 0.86f, 0.78f), EnvTex.Facade(), 0.2f);
    }
    static Material TreeMaterial() => Environment.FoliageMaterial();

    // (Dec 19, loading lag) in pieces: a pause every ~30 ms between blocks and land tiles, the same work in the same order
    static System.Collections.IEnumerator EmitSteps(Transform root, Texture2D landTex)
    {
        var slice = System.Diagnostics.Stopwatch.StartNew();
        var holder = new GameObject("RealWorld").transform; holder.SetParent(root, false);
        var mats = new Material[5];
        mats[SLand] = LandMaterial(landTex); stage.Stop(); WorldBuilder.LoadMark("RW"); yield return null; stage.Start(); slice.Restart();
        mats[SWater] = Waterfront.WaterMaterial(); stage.Stop(); WorldBuilder.LoadMark("RW"); yield return null; stage.Start(); slice.Restart();
        mats[SRoad] = WorldBuilder.Mat(Color.white, EnvTex.RoadAtlas(), 0.1f); stage.Stop(); WorldBuilder.LoadMark("RW"); yield return null; stage.Start(); slice.Restart();
        mats[SBuild] = BuildingMaterial(); stage.Stop(); WorldBuilder.LoadMark("RW"); yield return null; stage.Start(); slice.Restart();
        mats[STree] = TreeMaterial(); stage.Stop(); WorldBuilder.LoadMark("RW"); yield return null; stage.Start(); slice.Restart();
        string[] names = { "EnvRealLand", "EnvRealWater", "EnvRealRoads", "EnvRealBuildings", "Trees" }; // ("Trees": LightBake reads the cards as crowns)
        float bCull = gfx <= 1 ? 900f : gfx == 2 ? 1400f : gfx == 3 ? 1900f : 2300f, tCull = gfx <= 1 ? 500f : gfx == 2 ? 750f : gfx == 3 ? 950f : 1150f;
        int blocks = ((cnx + EB - 1) / EB) * ((cnz + EB - 1) / EB);
        var far = new List<Renderer>(); var trees = new List<Renderer>();
        for (int blk = 0; blk < blocks; blk++)
        {
            Transform farT = null, treeT = null; far.Clear(); trees.Clear();
            for (int slot = 0; slot < 5; slot++)
            {
                if (!bufs.TryGetValue(blk * 8 + slot, out var list)) continue;
                foreach (var b in list)
                {
                    if (b.tri.Count == 0) continue;
                    Transform parent = holder;
                    if (slot == SRoad || slot == SBuild) { if (farT == null) farT = Child(holder, "RealNear" + blk); parent = farT; }
                    else if (slot == STree) { if (treeT == null) treeT = Child(holder, "RealTrees" + blk); parent = treeT; }
                    var r = Make(b, names[slot], mats[slot], parent);
                    if (slot == SRoad || slot == SBuild) far.Add(r); else if (slot == STree) trees.Add(r);
                }
            }
            if (farT != null) Cull(farT.gameObject, far, bCull);
            if (treeT != null) Cull(treeT.gameObject, trees, tCull);
            if (slice.Elapsed.TotalMilliseconds > 30.0) { stage.Stop(); { WorldBuilder.LoadMark("RW"); yield return null; } stage.Start(); slice.Restart(); }
        }
        // the land tiles and their coarse twins (TerrainMeshes): a LODGroup each, the twin beyond LandLodDist (at the
        // chase camera's lens; the zoomed TV cameras keep the fine tile further, by screen size), never culled
        float lodD = LandLodDist;
        for (int t = 0; t < landTiles.Count; t++)
        {
            var lt = landTiles[t]; if (lt.fine.tri.Count == 0) continue;
            var tr = Child(holder, "RealLand" + t);
            var rf = Make(lt.fine, "EnvRealLand", mats[SLand], tr);
            var rc = Make(lt.coarse, "EnvRealLandLod", mats[SLand], tr);
            var lg = tr.gameObject.AddComponent<LODGroup>(); lg.fadeMode = LODFadeMode.None;
            lg.SetLODs(new[] { new LOD(0.5f, new Renderer[] { rf }), new LOD(0.0001f, new Renderer[] { rc }) });
            lg.RecalculateBounds();
            float thr = Mathf.Clamp(lg.size / (2f * lodD * 0.6f), 0.002f, 0.9f);
            lg.SetLODs(new[] { new LOD(thr, new Renderer[] { rf }), new LOD(0.0001f, new Renderer[] { rc }) });
            LandLodTris[0] += lt.fine.tri.Count / 3; LandLodTris[1] += lt.coarse.tri.Count / 3;
            if (slice.Elapsed.TotalMilliseconds > 30.0) { stage.Stop(); { WorldBuilder.LoadMark("RW"); yield return null; } stage.Start(); slice.Restart(); }
        }
        landTiles.Clear();
        // the far skyline's tall buildings: one mesh, never culled (the fog takes them)
        if (skyMB != null && skyMB.tri.Count > 0) Make(skyMB, "EnvRealBuildings", mats[SBuild], holder);
        skyMB = null;
        // the far tree lines: one mesh for the whole region (one draw call), never culled by distance
        if (farMB != null)
        {
            // not baked (old phones): vertex colours are not drawn, so the material carries the woods' average colour
            var fm = WorldBuilder.Mat(WorldBuilder.BakeReady ? Color.white : Color.Lerp(env.leaf, RenderSettings.fogColor, 0.35f), null, 0f);
            Make(farMB, "EnvFarTrees", fm, holder);
            farMB = null;
        }
    }
    static Transform Child(Transform parent, string name) { var go = new GameObject(name); go.transform.SetParent(parent, false); return go.transform; }
    // switched off beyond "dist" metres (at the normal field of view; zooming in brings it back), by the engine
    static void Cull(GameObject go, List<Renderer> rs, float dist)
    {
        var lg = go.AddComponent<LODGroup>();
        var arr = rs.ToArray();
        lg.SetLODs(new[] { new LOD(0.01f, arr) }); lg.RecalculateBounds();
        float thr = Mathf.Clamp(lg.size / (2f * dist * 0.6f), 0.002f, 0.9f); // tan(31 deg) = 0.6: the 62 degree chase view
        lg.SetLODs(new[] { new LOD(thr, arr) });
    }
    static Renderer Make(MB b, string name, Material m, Transform parent)
    {
        var mesh = new Mesh { name = name };
        mesh.indexFormat = b.v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        mesh.SetVertices(b.v);
        if (b.n.Count == b.v.Count) mesh.SetNormals(b.n);
        mesh.SetUVs(0, b.uv);
        if (b.uv2.Count == b.v.Count) mesh.SetUVs(2, b.uv2); // (channel 2: static batching may use channel 1 for lightmaps)
        if (b.t4.Count == b.v.Count) mesh.SetUVs(3, b.t4);
        mesh.SetTriangles(b.tri, 0, true);
        if (b.n.Count != b.v.Count) mesh.RecalculateNormals();
        var go = new GameObject(name); go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = true;
        if (b.col.Count == b.v.Count) BakeTint.Add(mesh, b.col.ToArray());
        Vertices += b.v.Count;
        return r;
    }
}
