// RealWorld.cs — the real surroundings of a circuit, built from Resources/World/<Name>.bytes (WorldData.cs: buildings,
// land use, roads and trees from OpenStreetMap / Overture Maps, and a terrain height grid). Without a file the circuit
// keeps its procedural scenery (Environment.cs) exactly as before.
// What it builds, in world coordinates, lit by LightBake like the rest of the world:
//  * terrain: the real heights on a regular grid (8 m; 10 m on Medium, 12 m on Low), blended into the circuit's own height field near
//    the track so it never rises through the road, the verges, the stands or the test pad. Cut into 512 m chunks that
//    get coarser away from the track (2, 4, 8 cells per step), with skirts where neighbouring chunks differ.
//  * ground colour: the land-use polygons painted into one colour map (Baked.shader F2_LAND: the map times a
//    world-space detail texture: grass, paving, rough ground or tree canopy, picked per texel).
//  * woods: forest polygons stay flat (a dark forest floor); card trees (Environment's atlas, Foliage.shader) stand
//    in rows along the wood edges near the track, in parks and gardens, and at the mapped single trees, and two rows of
//    forest-edge band cards a few tree rows into the wood stand for the forest beyond (no raised canopy mass: it read
//    as faceted green hills).
//  * water: lakes, rivers and sea as flat surfaces with the harbour's look, the ground carved below them.
//  * roads, paths and railways: flat ribbons on the terrain (one atlas), kept level over water like a bridge.
//  * buildings: extruded footprints with flat roofs and parapets, gabled, hipped, pyramidal or domed roofs; facades
//    from an 8 x 4 tile atlas (EnvTex.BuildingAtlas: CC0 photo plaster, brick, coppi, cladding, panels) by building
//    class: homes with shutters or roller blinds over a ground floor of barred windows, doors, shops or garages; flats,
//    offices, metal-clad industrial sheds with skylights, garages. Storeys snap to whole floors (homes 3.2 m) so the
//    window grid is regular; single bays vary (closed shutters, doors) in the shader. Colour per building from the
//    circuit's palette (Parkside: Lombardy plaster colours) in uv3, so glass, frames and shutters keep their own. Within
//    NearTier of the track (400 m on High): split ground floor, projecting cornice, eave soffits with rafters,
//    rooftop units; light corner trims everywhere (shader). Farther: one quad per wall, footprint rectangles.
//  * the open land (round 5): gentle swells away from the track (Undulation), service roads with marshal huts and
//    parked service vehicles behind the barrier in the open stretches (ServicePlan), hedgerows, copses and bushes in
//    the fields and parks (Outfield, own budget), and opaque far tree-line silhouettes along the wood edges out to the
//    fog's end (FarTrees, one extra mesh).
// Cost: one mesh per material per terrain-chunk block (512-768 m; land, water, roads, buildings, trees), static batched; buildings,
// roads and trees switched off by distance with LODGroups (no script per frame); plus one far tree-line mesh. Budgets
// per graphics level keep the vertex count (and so the light bake) small; see Budget().
using System.Collections.Generic;
using FormulaSim;
using UnityEngine;

public static partial class RealWorld
{
    public const string Attribution = "Map data © OpenStreetMap contributors, Overture Maps Foundation";

    public static bool Active;            // a World file is loaded for the circuit being built
    public static bool HasBuildings, HasVegetation, HasWaterAreas, HasTerrain;
    public static bool Ready;             // ground heights known (GroundY), between Prepare and the end of Build
    public static Rect Region;            // area covered by the real terrain (world x, z); the flat sheet leaves it out
    public static float Reach;            // from the circuit's centre to the nearest edge of the region (m)
    public static float SheetLevel;       // height of the flat ground sheet round the region
    public static float LoadMs;           // time spent here during the last load, for the performance notes
    public static int Vertices, BuildingCount, TreeCount;
    // card trees within 150 m of the road (foot x, y, z, height): GameManager.BuildTvCams keeps its cameras out of their
    // crowns and its lines of sight clear of them (as it does for the model trees, ModelLib.TreeFeet)
    public static readonly List<Vector4> CardCrowns = new List<Vector4>();
    // the real ground after the build, every other grid point (~20-24 m): the TV cameras stand on it and look over it
    // (WorldBuilder.H is the circuit's own ground; out past the verge the real hills rise above it)
    static float[] keepG; static int kNx, kNz; static float kB, kx0, kz0;
    public static float FinalGround(float x, float z)
    {
        if (keepG == null) return float.MinValue;
        float gx = (x - kx0) / kB, gz = (z - kz0) / kB;
        if (gx < 0f || gz < 0f || gx >= kNx - 1 || gz >= kNz - 1) return float.MinValue;
        int i = (int)gx, j = (int)gz; float a = gx - i, b = gz - j; int k = j * kNx + i;
        return (keepG[k] * (1 - a) + keepG[k + 1] * a) * (1 - b) + (keepG[k + kNx] * (1 - a) + keepG[k + kNx + 1] * a) * b;
    }
    static void KeepGround()
    {
        keepG = null; if (gGround == null) return;
        kNx = (gnx + 1) / 2; kNz = (gnz + 1) / 2; kB = 2f * B; kx0 = rx0; kz0 = rz0;
        keepG = new float[kNx * kNz];
        for (int j = 0; j < kNz; j++)
            for (int i = 0; i < kNx; i++)
            {
                // the highest of the four fine points: a camera never ends up under a crest between them
                int fi = Mathf.Min(gnx - 1, 2 * i), fj = Mathf.Min(gnz - 1, 2 * j), fi1 = Mathf.Min(gnx - 1, fi + 1), fj1 = Mathf.Min(gnz - 1, fj + 1);
                keepG[j * kNx + i] = Mathf.Max(Mathf.Max(gGround[fj * gnx + fi], gGround[fj * gnx + fi1]), Mathf.Max(gGround[fj1 * gnx + fi], gGround[fj1 * gnx + fi1]));
            }
    }
    public static string Timing = "";     // ms per stage of the last load
    static System.Diagnostics.Stopwatch stage = new System.Diagnostics.Stopwatch();
    static void Mark(string what) { Timing += what + " " + stage.Elapsed.TotalMilliseconds.ToString("F0") + "  "; stage.Restart(); }
    // (the land colour map's own steps, in the load line after "landtex": load time only)
    static readonly System.Diagnostics.Stopwatch landSw = new System.Diagnostics.Stopwatch(); static string landSplit = "";
    static void LandLap(string what) { landSplit += what + " " + landSw.ElapsedMilliseconds + " "; landSw.Restart(); }

    const float SeaBed = -4f;
    static WorldData D; static Track trk; static EnvDef env; static Style sty; static int gfx;
    static float edgeLevel, c0, ramp, wallLat, padLevel; static bool street;
    static float fx0, fz0, fx1, fz1; static float bbX0, bbZ0, bbX1, bbZ1; // distance field rectangle, track bounds
    // base grid of heights: point (i, j) at (rx0 + i B, rz0 + j B)
    static float B; static int gnx, gnz; static float rx0, rz0, rx1, rz1;
    static float[] gGround, gTop, gW, gCan, gEff; // ground, terrain mesh height (= ground), 0 on the circuit's ground .. 1 real terrain, woods 0..1, depth into the woods (m)
    static float[] gFd, gFloor; // depth into the mapped woods (m, the circuit's ground included), forest-floor mask 0..1 (FloorMask)
    // land grid (the colour map): ids of the land-use polygon covering each texel, and flags (1 road, 2 building)
    static int lnx, lnz; static float lcx, lcz; static ushort[] lid; static byte[] lflag;
    static float[] waterL; // water level per land-use polygon (NaN: not water)
    // LOD chunks of CH cells; meshes are emitted per block of EB x EB chunks
    const int CH = 64; static int cnx, cnz, EB; static int[] cStep; static float[] cDist;
    static readonly List<int> selB = new List<int>(); static readonly List<float> selBd = new List<float>();
    static readonly List<int> selL = new List<int>();
    static Dictionary<long, List<int>> tbk; const float TBK = 20f; // track points in 20 m buckets
    static readonly Color[] Greys = { C(0.86f, 0.86f, 0.85f), C(0.78f, 0.80f, 0.82f), C(0.88f, 0.86f, 0.80f), C(0.70f, 0.74f, 0.78f), C(0.82f, 0.78f, 0.72f) };

    // per graphics level (1 Low, 2 Medium, 3 High)
    // (bake: DebugShots.Bake, the track guide's map pictures in a shot build: no distance cut, every tree a full card tree)
    static bool bake;
    static int BuildingBudget => bake ? 20000 : gfx <= 1 ? 1000 : gfx == 2 ? 2600 : gfx == 3 ? 4500 : 6500; // (Ultra: gfx 4)
    static float BuildingReach => bake ? 4000f : gfx <= 1 ? 900f : gfx == 2 ? 1400f : gfx == 3 ? 1800f : 2200f;
    // past this the trees are two crossed cards, not three (Medium: from 180 m, where a tree is ~40 px tall and the third
    // card is not seen; a third fewer triangles in the woods round Greenwood and Alpine Ring)
    static float TwoCardsFrom => bake ? 1e6f : gfx <= 2 ? 180f : gfx == 3 ? 320f : 480f;
    static int TreeBudget => bake ? 40000 : gfx <= 1 ? 1800 : gfx == 2 ? 3600 : gfx == 3 ? 6000 : 8500;
    static float TreeReach => bake ? 2500f : gfx <= 1 ? 450f : gfx == 2 ? 700f : gfx == 3 ? 900f : 1100f;
    static int LandCap => bake ? 4096 : gfx <= 1 ? 1024 : gfx == 2 ? 1280 : gfx == 3 ? 2048 : 2560;

    // ================================================================ 1. load (right after Waterfront.Prepare)
    public static void Load(Track t)
    {
        Active = Ready = HasBuildings = HasVegetation = HasWaterAreas = HasTerrain = false;
        D = null; trk = t; FreeGrids(); Vertices = BuildingCount = TreeCount = 0; LoadMs = 0; CardCrowns.Clear(); keepG = null; gDune = null; DuneStat = "";
        ModelLib.Reset(); // (real tree / shrub / lamp models are queued per build)
        clashGrid = null; // (MapClash: the next map's own grid)
        if (t == null || t.def == null || t.N < 8) return;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        WorldData w = null;
        try { w = WorldData.Load(t.def.id); } catch (System.Exception e) { Debug.LogWarning("RealWorld: " + e.Message); }
        MapEdits.Apply(w); // Adi's hand edits (Resources/MapEdits/<id>.json): remove areas, extra trees and buildings
        if (w == null || !(w.HasTerrain || w.bN > 0 || w.aN > 0 || w.lN > 0 || w.tN > 0)) return;
        D = w; env = Environment.Cur; sty = StyleFor(t.def.id, env); gfx = WorldBuilder.Gfx; bake = DebugShots.Bake;
        bakeTrees.Clear(); bakeCols.Clear(); if (bake) sty.floorCrowns = 1f; // (map mode: the woods' floor between the trees a canopy from above)
        var bb = t.Bounds(); bbX0 = (float)bb.minX; bbZ0 = (float)bb.minY; bbX1 = (float)bb.maxX; bbZ1 = (float)bb.maxY;
        float reach = gfx <= 1 ? 1600f : 2300f; // beyond that the fog hides everything (far clip 1500 / 2500 m)
        float x0 = bbX0 - reach, z0 = bbZ0 - reach, x1 = bbX1 + reach, z1 = bbZ1 + reach;
        if (w.HasTerrain)
        {
            float tx1 = w.tx0 + (w.tnx - 1) * w.tcell, tz1 = w.tz0 + (w.tnz - 1) * w.tcell;
            if (w.tx0 > bbX0 - 60 || w.tz0 > bbZ0 - 60 || tx1 < bbX1 + 60 || tz1 < bbZ1 + 60)
            { Debug.LogWarning("RealWorld: the terrain grid does not cover the circuit; ignored"); w.th = null; }
            else { x0 = Mathf.Max(x0, w.tx0); z0 = Mathf.Max(z0, w.tz0); x1 = Mathf.Min(x1, tx1); z1 = Mathf.Min(z1, tz1); }
        }
        HasTerrain = w.HasTerrain;
        rx0 = x0; rz0 = z0; rx1 = x1; rz1 = z1;
        Region = new Rect(rx0, rz0, rx1 - rx0, rz1 - rz0);
        float cx = (bbX0 + bbX1) * 0.5f, cz = (bbZ0 + bbZ1) * 0.5f;
        Reach = Mathf.Min(Mathf.Min(cx - rx0, rx1 - cx), Mathf.Min(cz - rz0, rz1 - cz));
        HasBuildings = w.bN > 0;
        double water = 0; bool veg = w.tN > 0;
        for (int a = 0; a < w.aN; a++)
        {
            if (w.aCnt[a] < 3) continue;
            if (w.aKind[a] == 1 || w.aKind[a] == 8) veg = true;
            if (w.aKind[a] == 5) water += System.Math.Abs(PolyArea(w.aX, w.aZ, w.aOff[a], w.aCnt[a]));
        }
        HasVegetation = veg; HasWaterAreas = water > 3e5;
        // the level of the land at the edge of the region: the flat sheet beyond continues just below it
        if (HasTerrain)
        {
            var hs = new List<float>();
            for (float s = 0; s <= 1.0001f; s += 0.02f)
            {
                hs.Add(w.Terrain(Mathf.Lerp(rx0, rx1, s), rz0)); hs.Add(w.Terrain(Mathf.Lerp(rx0, rx1, s), rz1));
                hs.Add(w.Terrain(rx0, Mathf.Lerp(rz0, rz1, s))); hs.Add(w.Terrain(rx1, Mathf.Lerp(rz0, rz1, s)));
            }
            hs.Sort(); edgeLevel = hs[hs.Count / 2];
        }
        else edgeLevel = WorldBuilder.Height == null ? -0.1f : (float)WorldBuilder.Height.baseHeight - 0.15f;
        SheetLevel = edgeLevel - 0.8f;
        if (Waterfront.HasWater) SheetLevel = Mathf.Min(SheetLevel, SeaBed);
        Active = true;
        LoadMs = (float)sw.Elapsed.TotalMilliseconds;
    }

    static float PolyArea(float[] x, float[] z, int o, int n)
    {
        double a = 0;
        for (int i = 0, j = n - 1; i < n; j = i++) a += (double)x[o + j] * z[o + i] - (double)x[o + i] * z[o + j];
        return (float)(a * 0.5);
    }

    // ================================================================ 2. prepare (after Trackside.Build, before the scenery)
    public static void Prepare(Track t)
    {
        if (!Active) return;
        var sw = System.Diagnostics.Stopwatch.StartNew(); stage.Restart(); Timing = "";
        // distance to the nearest road / trackside building (Environment's field: it also places the landmarks)
        const float FM = 460f;
        fx0 = bbX0 - FM; fz0 = bbZ0 - FM; fx1 = bbX1 + FM; fz1 = bbZ1 + FM;
        Environment.BuildField(t, fx0, fz0, fx1 - fx0, fz1 - fz0);
        tbk = new Dictionary<long, List<int>>();
        for (int i = 0; i < t.N; i++)
        {
            long key = Key(Mathf.FloorToInt((float)t.pts[i].x / TBK), Mathf.FloorToInt((float)t.pts[i].y / TBK));
            if (!tbk.TryGetValue(key, out var l)) tbk[key] = l = new List<int>();
            l.Add(i);
        }
        street = t.def != null && t.def.style == CircuitStyle.Street;
        float hw = (float)t.width * 0.5f; wallLat = (float)Traffic.WallOffset(t);
        // the circuit's own ground (road, verges, run-off) out to c0, then a ramp into the real terrain
        c0 = street ? hw + 5f : Mathf.Min(wallLat + 16f, hw + Mathf.Max(env.flatTo - 2f, 12f)) + 8f;
        ramp = street ? 28f : 55f;
        var pc = WorldBuilder.Pad.center; padLevel = WorldBuilder.H(pc.x, pc.y) + 0.03f;
        // grids (the region grows to whole cells)
        B = gfx <= 1 ? 12f : gfx == 2 ? 10f : 8f;
        gnx = Mathf.CeilToInt((rx1 - rx0) / B) + 1; gnz = Mathf.CeilToInt((rz1 - rz0) / B) + 1;
        rx1 = rx0 + (gnx - 1) * B; rz1 = rz0 + (gnz - 1) * B;
        Region = new Rect(rx0, rz0, rx1 - rx0, rz1 - rz0);
        lnx = Mathf.Clamp(Mathf.CeilToInt((rx1 - rx0) / 3f), 64, LandCap); lnz = Mathf.Clamp(Mathf.CeilToInt((rz1 - rz0) / 3f), 64, LandCap);
        lnx &= ~3; lnz &= ~3; // (whole 4 x 4 blocks: else Compress() leaves the map RGBA32, 4x the memory and bandwidth)
        lcx = (rx1 - rx0) / lnx; lcz = (rz1 - rz0) / lnz;
        lid = new ushort[lnx * lnz]; lflag = new byte[lnx * lnz];
        Mark("field");
        RasterAreas(); Mark("areas");
        SelectBuildings(); Mark("selB");
        SelectRoads(); Mark("selL");
        ServicePlan(t); Mark("service");
        Heights(); Mark("heights");
        Water(); Mark("water");
        Canopy(); Mark("canopy");
        ChunkSteps(); Mark("chunks");
        Ready = true;
        LoadMs += (float)sw.Elapsed.TotalMilliseconds;
    }

    // ---------------------------------------------------------------- small helpers
    static long Key(int i, int j) => ((long)i << 32) ^ (uint)j;
    static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }
    // load time (LandTexture, urban styles): share of the ground under building footprints, every building in the data
    // (not only the ones the budget draws, so every graphics level paves the same streets), on a 12 m grid, then
    // averaged over ~60 m (a 5x5 box): ~0.1 at the edge of town, 0.3-0.5 in its blocks
    const float UC = 12f;
    static float[] UrbanMap(out int nx, out int nz)
    {
        nx = Mathf.Max(1, Mathf.CeilToInt((rx1 - rx0) / UC)); nz = Mathf.Max(1, Mathf.CeilToInt((rz1 - rz0) / UC));
        var g = new float[nx * nz];
        for (int b = 0; b < D.bN; b++)
        {
            int n = D.bCnt[b], o = D.bOff[b]; if (n < 3) continue;
            float cx = 0f, cz = 0f;
            for (int q = 0; q < n; q++) { cx += D.bX[o + q]; cz += D.bZ[o + q]; }
            cx /= n; cz /= n;
            int i = (int)((cx - rx0) / UC), j = (int)((cz - rz0) / UC);
            if (i < 0 || j < 0 || i >= nx || j >= nz) continue;
            g[j * nx + i] += Mathf.Abs(PolyArea(D.bX, D.bZ, o, n));
        }
        var t = new float[g.Length]; int nx1 = nx, nz1 = nz;
        for (int j = 0; j < nz1; j++) for (int i = 0; i < nx1; i++)
        {
            float s = 0f; int c = 0;
            for (int dj = -2; dj <= 2; dj++) { int jj = j + dj; if (jj < 0 || jj >= nz1) continue;
                for (int di = -2; di <= 2; di++) { int ii = i + di; if (ii < 0 || ii >= nx1) continue; s += g[jj * nx1 + ii]; c++; } }
            t[j * nx1 + i] = s / (c * UC * UC);
        }
        return t;
    }
    static float UrbanAt(float[] u, int nx, int nz, float x, float z)
    {
        float fx = (x - rx0) / UC - 0.5f, fz = (z - rz0) / UC - 0.5f;
        int i = Mathf.Clamp((int)Mathf.Floor(fx), 0, nx - 2), j = Mathf.Clamp((int)Mathf.Floor(fz), 0, nz - 2);
        float a = Mathf.Clamp01(fx - i), b = Mathf.Clamp01(fz - j);
        if (nx < 2 || nz < 2) return u[0];
        return Mathf.Lerp(Mathf.Lerp(u[j * nx + i], u[j * nx + i + 1], a), Mathf.Lerp(u[(j + 1) * nx + i], u[(j + 1) * nx + i + 1], a), b);
    }
    static float Hash(int x, int y)
    {
        unchecked
        {
            int h = x * 374761393 + y * 668265263;
            h = (h ^ (int)((uint)h >> 13)) * 1274126177;
            return (uint)(h ^ (int)((uint)h >> 16)) / 4294967296f;
        }
    }
    static float Noise(float x, float y, int s)
    {
        int i = Mathf.FloorToInt(x), j = Mathf.FloorToInt(y); float a = x - i, b = y - j;
        a = a * a * (3 - 2 * a); b = b * b * (3 - 2 * b);
        return Mathf.Lerp(Mathf.Lerp(Hash(i + s * 101, j), Hash(i + 1 + s * 101, j), a), Mathf.Lerp(Hash(i + s * 101, j + 1), Hash(i + 1 + s * 101, j + 1), a), b);
    }
    // approximate distance (m) to the nearest road or trackside building (12 m field; outside it, to the track's box)
    static float Dist(float x, float z)
    {
        if (x > fx0 + 13f && x < fx1 - 13f && z > fz0 + 13f && z < fz1 - 13f) return Environment.Clear(x, z);
        float dx = Mathf.Max(Mathf.Max(bbX0 - x, 0f), x - bbX1), dz = Mathf.Max(Mathf.Max(bbZ0 - z, 0f), z - bbZ1);
        return Mathf.Max(440f, Mathf.Sqrt(dx * dx + dz * dz));
    }
    // exact distance to the nearest centreline point when one is within lim (else lim)
    static float TrackDist(float x, float z, float lim)
    {
        int r = Mathf.CeilToInt(lim / TBK), ci = Mathf.FloorToInt(x / TBK), cj = Mathf.FloorToInt(z / TBK);
        float best = lim * lim;
        for (int dj = -r; dj <= r; dj++) for (int di = -r; di <= r; di++)
        {
            if (!tbk.TryGetValue(Key(ci + di, cj + dj), out var l)) continue;
            for (int q = 0; q < l.Count; q++)
            {
                var p = trk.pts[l[q]]; float dx = (float)p.x - x, dz = (float)p.y - z, d2 = dx * dx + dz * dz;
                if (d2 < best) best = d2;
            }
        }
        return Mathf.Sqrt(best);
    }
    static float PadDist(float x, float z)
    {
        var p = WorldBuilder.Pad;
        float dx = Mathf.Max(Mathf.Max(p.xMin - x, 0f), x - p.xMax), dz = Mathf.Max(Mathf.Max(p.yMin - z, 0f), z - p.yMax);
        return Mathf.Sqrt(dx * dx + dz * dz);
    }
    static int Texel(float x, float z)
    {
        int i = (int)((x - rx0) / lcx), j = (int)((z - rz0) / lcz);
        if (x < rx0 || z < rz0 || i >= lnx || j >= lnz) return -1;
        return j * lnx + i;
    }
    static int KindAt(float x, float z, out int id)
    {
        int k = Texel(x, z); id = 0;
        if (k < 0) return -1;
        id = lid[k];
        return id == 0 ? 0 : D.aKind[id - 1];
    }
    static float Bilinear(float[] g, float x, float z)
    {
        float fx = Mathf.Clamp((x - rx0) / B, 0f, gnx - 1.001f), fz = Mathf.Clamp((z - rz0) / B, 0f, gnz - 1.001f);
        int i = (int)fx, j = (int)fz; float a = fx - i, b = fz - j; int k = j * gnx + i;
        return (g[k] * (1 - a) + g[k + 1] * a) * (1 - b) + (g[k + gnx] * (1 - a) + g[k + gnx + 1] * a) * b;
    }
    static float Ground(float x, float z) => Bilinear(gGround, x, z);

    // the ground height at (x, z) for the scenery (landmarks): the real terrain while it is known, else the circuit's
    public static float GroundY(float x, float z) => Ready && gGround != null ? Ground(x, z) : WorldBuilder.H(x, z);

    // ---------------------------------------------------------------- map clash test (load time)
    // Is (x, z) within r of a mapped building, or on mapped water, motorsport paving (paddock, service areas), rock or
    // wetland, or within r of a mapped road or railway (paths are fine)? Trackside.Build runs before Prepare, so its race
    // day fan zones (crowds, gazebos, toilets, food stands) ask here to keep off what the map builds there later. A 40 m
    // grid of the features' boxes (grown by 12 m), made on the first call; cleared with the map (Load).
    static List<int>[] clashGrid; static int cgNx, cgNz; static float cgX0, cgZ0; const float CG = 40f, CGPad = 12f;
    public static bool MapClash(float x, float z, float r)
    {
        if (!Active || D == null) return false;
        if (clashGrid == null) ClashGrid();
        int i = Mathf.FloorToInt((x - cgX0) / CG), j = Mathf.FloorToInt((z - cgZ0) / CG);
        if (i < 0 || j < 0 || i >= cgNx || j >= cgNz) return false;
        var l = clashGrid[j * cgNx + i]; if (l == null) return false;
        for (int q = 0; q < l.Count; q++)
        {
            int f = l[q];
            if (f < D.bN) { if (NearPoly(D.bX, D.bZ, D.bOff[f], D.bCnt[f], x, z, r)) return true; continue; }
            f -= D.bN;
            if (f < D.aN) { if (InPoly(D.aX, D.aZ, D.aOff[f], D.aCnt[f], x, z)) return true; continue; }
            f -= D.aN;
            float half = D.lW[f] * 0.5f + r; int o = D.lOff[f], n = D.lCnt[f];
            for (int k = 0; k + 1 < n; k++) if (SegDist2(D.lX[o + k], D.lZ[o + k], D.lX[o + k + 1], D.lZ[o + k + 1], x, z) < half * half) return true;
        }
        return false;
    }
    static void ClashGrid()
    {
        cgX0 = rx0; cgZ0 = rz0; cgNx = Mathf.Max(1, Mathf.CeilToInt((rx1 - rx0) / CG)); cgNz = Mathf.Max(1, Mathf.CeilToInt((rz1 - rz0) / CG));
        clashGrid = new List<int>[cgNx * cgNz];
        void Add(int f, float[] px, float[] pz, int o, int n)
        {
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            for (int k = 0; k < n; k++) { x0 = Mathf.Min(x0, px[o + k]); x1 = Mathf.Max(x1, px[o + k]); z0 = Mathf.Min(z0, pz[o + k]); z1 = Mathf.Max(z1, pz[o + k]); }
            int i0 = Mathf.Max(0, Mathf.FloorToInt((x0 - CGPad - cgX0) / CG)), i1 = Mathf.Min(cgNx - 1, Mathf.FloorToInt((x1 + CGPad - cgX0) / CG));
            int j0 = Mathf.Max(0, Mathf.FloorToInt((z0 - CGPad - cgZ0) / CG)), j1 = Mathf.Min(cgNz - 1, Mathf.FloorToInt((z1 + CGPad - cgZ0) / CG));
            if ((i1 - i0 + 1) * (j1 - j0 + 1) > 4096) return; // (a huge polygon: a whole lake or industrial estate; skip rather than flood the grid)
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++) { var l = clashGrid[j * cgNx + i]; if (l == null) clashGrid[j * cgNx + i] = l = new List<int>(4); l.Add(f); }
        }
        for (int b = 0; b < D.bN; b++) if (D.bCnt[b] >= 3) Add(b, D.bX, D.bZ, D.bOff[b], D.bCnt[b]);
        for (int a = 0; a < D.aN; a++)
        {
            int k = D.aKind[a];
            if (D.aCnt[a] >= 3 && (k == 5 || k == 9 || k == 10 || k == 11)) Add(D.bN + a, D.aX, D.aZ, D.aOff[a], D.aCnt[a]);
        }
        for (int l = 0; l < D.lN; l++) if (D.lCnt[l] >= 2 && D.lKind[l] != 4) Add(D.bN + D.aN + l, D.lX, D.lZ, D.lOff[l], D.lCnt[l]);
    }
    static bool InPoly(float[] px, float[] pz, int o, int n, float x, float z)
    {
        bool inside = false;
        for (int i = 0, j = n - 1; i < n; j = i++)
        {
            float xi = px[o + i], zi = pz[o + i], xj = px[o + j], zj = pz[o + j];
            if ((zi > z) != (zj > z) && x < (xj - xi) * (z - zi) / (zj - zi) + xi) inside = !inside;
        }
        return inside;
    }
    static bool NearPoly(float[] px, float[] pz, int o, int n, float x, float z, float r)
    {
        if (InPoly(px, pz, o, n, x, z)) return true;
        float rr = r * r;
        for (int i = 0, j = n - 1; i < n; j = i++) if (SegDist2(px[o + j], pz[o + j], px[o + i], pz[o + i], x, z) < rr) return true;
        return false;
    }
    static float SegDist2(float ax, float az, float bx, float bz, float x, float z)
    {
        float dx = bx - ax, dz = bz - az, L = dx * dx + dz * dz;
        float t = L > 1e-6f ? Mathf.Clamp01(((x - ax) * dx + (z - az) * dz) / L) : 0f;
        float ex = ax + dx * t - x, ez = az + dz * t - z; return ex * ex + ez * ez;
    }

    // ---------------------------------------------------------------- land-use polygons -> texel ids
    static void RasterAreas()
    {
        int n = Mathf.Min(D.aN, 65534);
        for (int p = 0; p < n; p++)
        {
            if (D.aCnt[p] < 3) continue;
            ushort id = (ushort)(p + 1);
            WorldGeo.Fill(D.aX, D.aZ, D.aOff[p], D.aCnt[p], rx0, rz0, lcx, lcz, lnx, lnz, (r, a, b) => { int o = r * lnx; for (int c = a; c <= b; c++) lid[o + c] = id; });
        }
    }

    // ---------------------------------------------------------------- which buildings: nearest first, within budget
    struct BCand { public float d, cx, cz, rad, key; public int b; }
    // tall buildings (20 m and up in the data) past the buildings' reach, out to the fog: the far skyline of a town
    // (Red Hill's downtown, the blocks round Thunder Hills), simple boxes in one never-culled mesh
    static int SkyBudget => gfx <= 1 ? 60 : gfx == 2 ? 160 : gfx == 3 ? 260 : 360;
    static MB skyMB; public static int SkyCount;
    static void SelectBuildings()
    {
        selB.Clear(); selBd.Clear();
        if (D.bN == 0) return;
        float reach = BuildingReach, skyReach = Mathf.Min(gfx <= 1 ? 1500f : 2300f, RenderSettings.fogEndDistance * 1.05f);
        var cand = new List<BCand>(); var sky = new List<BCand>(); SkyCount = 0;
        for (int b = 0; b < D.bN; b++)
        {
            int n = D.bCnt[b], o = D.bOff[b]; if (n < 3) continue;
            float cx = 0, cz = 0;
            for (int k = 0; k < n; k++) { cx += D.bX[o + k]; cz += D.bZ[o + k]; }
            cx /= n; cz /= n;
            if (cx < rx0 + 20 || cx > rx1 - 20 || cz < rz0 + 20 || cz > rz1 - 20) continue;
            float rad = 0;
            for (int k = 0; k < n; k++) { float dx = D.bX[o + k] - cx, dz = D.bZ[o + k] - cz; rad = Mathf.Max(rad, dx * dx + dz * dz); }
            rad = Mathf.Sqrt(rad); if (rad > 450f) continue;
            float d = Dist(cx, cz) - rad, hb = D.bH[b];
            if (d > reach)
            {
                if (hb >= 20f && d < skyReach && rad > 6f) sky.Add(new BCand { d = d, cx = cx, cz = cz, rad = rad, b = b, key = d - 12f * Mathf.Min(hb, 120f) });
                continue;
            }
            float area = Mathf.Abs(PolyArea(D.bX, D.bZ, o, n));
            if (area < 6f || ((D.bKind[b] == 7 || area < 30f) && d > 220f)) continue;
            // nearest first, but past 300 m a tall building comes before the houses round it (the budget ends in the
            // far town, where the tall ones make the skyline)
            cand.Add(new BCand { d = d, cx = cx, cz = cz, rad = rad, b = b, key = d - (d > 300f ? 5f * Mathf.Min(hb, 80f) : 0f) });
        }
        cand.Sort((a, c) => a.key.CompareTo(c.key));
        sky.Sort((a, c) => a.key.CompareTo(c.key));
        for (int q = 0; q < sky.Count && q < SkyBudget; q++)
        {
            var c = sky[q];
            if (Environment.Reserved(c.cx, c.cz, c.rad + 60f) || Waterfront.HasWater && Waterfront.InWater(c.cx, c.cz)) continue;
            cand.Add(c); // (after the near ones: they go into the sky mesh by distance, see Buildings)
        }
        float lim = wallLat + (street ? 0.8f : 3f);
        int budget = BuildingBudget + SkyBudget, near = 0;
        for (int q = 0; q < cand.Count && selB.Count < budget; q++)
        {
            var c = cand[q]; int b = c.b, n = D.bCnt[b], o = D.bOff[b];
            if (c.d <= reach && near >= BuildingBudget) continue;
            if (PadDist(c.cx, c.cz) < c.rad + 15f) continue;
            if (Environment.Reserved(c.cx, c.cz, c.rad * 0.7f)) continue;
            // (a tall map building next to a landmark is that landmark: Red Hill's tower stood twice)
            if (D.bH[b] > 40f && Environment.Reserved(c.cx, c.cz, c.rad + 60f)) continue;
            if (Waterfront.HasWater && Waterfront.InWater(c.cx, c.cz)) continue;
            if (c.d < 90f && Conflicts(o, n, lim, c.cx, c.cz, c.d))
            {
                // a big stand / hall from the map that reaches the barrier strip (the map is a few metres off the game's
                // track): moved back behind it, not dropped (Gold Valley's and Red Sun's main grandstands went missing)
                if (D.bKind[b] != 4 || c.rad < 15f || !ShiftBack(b, o, n, lim, ref c)) continue;
            }
            selB.Add(b); selBd.Add(Mathf.Max(0f, c.d));
            if (c.d <= reach) near++; else SkyCount++;
            WorldGeo.Fill(D.bX, D.bZ, o, n, rx0, rz0, lcx, lcz, lnx, lnz, (r, a, e) => { int w = r * lnx; for (int k = a; k <= e; k++) lflag[w + k] |= 2; });
        }
        BuildingCount = selB.Count;
    }
    // move a footprint straight away from the track until it clears the strip behind the barrier (at most 24 m; in place,
    // the data is parsed fresh for every load); false when it still conflicts (a Trackside stand or the pits are there)
    static bool ShiftBack(int b, int o, int n, float lim, ref BCand c)
    {
        if (!TrackDir(c.cx, c.cz, 300f, out var toT)) return false;
        float moved = 0f, need = lim + 0.8f;
        for (int it = 0; it < 4; it++)
        {
            float pen = 0f;
            for (int k = 0; k < n; k++)
            {
                float ax = D.bX[o + k], az = D.bZ[o + k], bx = D.bX[o + (k + 1) % n], bz = D.bZ[o + (k + 1) % n];
                float len = Mathf.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az));
                int steps = Mathf.Clamp(Mathf.CeilToInt(len / 4f), 1, 200);
                for (int s = 0; s < steps; s++)
                {
                    float u = (float)s / steps, x = ax + (bx - ax) * u, z = az + (bz - az) * u;
                    pen = Mathf.Max(pen, need - TrackDist(x, z, need));
                }
            }
            if (pen <= 0.01f) break;
            float step = pen + 0.5f;
            if (moved + step > 24f) return false;
            for (int k = 0; k < n; k++) { D.bX[o + k] -= toT.x * step; D.bZ[o + k] -= toT.z * step; }
            c.cx -= toT.x * step; c.cz -= toT.z * step; moved += step;
        }
        if (Conflicts(o, n, lim, c.cx, c.cz, c.d) || PadDist(c.cx, c.cz) < c.rad + 15f) return false;
        c.d = Dist(c.cx, c.cz) - c.rad;
        return true;
    }
    // does the footprint reach the road, the strip up to behind the barrier, or a stand / pit building?
    static bool Conflicts(int o, int n, float lim, float cx, float cz, float d)
    {
        for (int k = 0; k < n; k++)
        {
            float ax = D.bX[o + k], az = D.bZ[o + k], bx = D.bX[o + (k + 1) % n], bz = D.bZ[o + (k + 1) % n];
            float len = Mathf.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az));
            int steps = Mathf.Clamp(Mathf.CeilToInt(len / 4f), 1, 200);
            for (int s = 0; s < steps; s++)
            {
                float u = (float)s / steps, x = ax + (bx - ax) * u, z = az + (bz - az) * u;
                if (TrackDist(x, z, lim) < lim || Trackside.Blocked(x, z, 1.5f)) return true;
            }
        }
        if (d < 30f && Waterfront.InTunnel(cx, cz)) return true;
        return false;
    }

    // ---------------------------------------------------------------- which roads (by kind and distance)
    static float Width(int l)
    {
        float w = D.lW[l];
        if (w > 0.5f) return Mathf.Clamp(w, 1.5f, 30f);
        switch (D.lKind[l]) { case 0: return 12f; case 1: return 8f; case 2: return 6.5f; case 3: return 5f; case 4: return 2f; default: return 3.4f; }
    }
    static void SelectRoads()
    {
        selL.Clear(); if (D.lN == 0) return;
        float k = gfx <= 1 ? 0.62f : 1f;
        for (int l = 0; l < D.lN; l++)
        {
            int n = D.lCnt[l], o = D.lOff[l]; if (n < 2) continue;
            int kind = D.lKind[l];
            float reach = (kind <= 1 ? 1700f : kind == 2 ? 1300f : kind == 3 ? 900f : kind == 4 ? 150f : 1300f) * k; // (footpaths: thin, unseen past ~150 m)
            float dmin = float.MaxValue;
            for (int q = 0; q < n; q++)
            {
                float x = D.lX[o + q], z = D.lZ[o + q];
                if (x < rx0 || x > rx1 || z < rz0 || z > rz1) continue;
                dmin = Mathf.Min(dmin, Dist(x, z));
            }
            if (dmin > reach) continue;
            selL.Add(l);
            float r = Width(l) * 0.5f + 2.5f; // the road and a margin: no trees or canopy on it
            byte bit = (byte)(sty.hedges > 0f && kind <= 3 ? 9 : 1); // (8: a lane, hedged in the country; tracks and paths are not)
            for (int q = 0; q + 1 < n; q++) MarkSegment(D.lX[o + q], D.lZ[o + q], D.lX[o + q + 1], D.lZ[o + q + 1], r, bit);
        }
    }
    static void MarkSegment(float ax, float az, float bx, float bz, float r, byte bit)
    {
        int i0 = Mathf.Max(0, (int)((Mathf.Min(ax, bx) - r - rx0) / lcx)), i1 = Mathf.Min(lnx - 1, (int)((Mathf.Max(ax, bx) + r - rx0) / lcx));
        int j0 = Mathf.Max(0, (int)((Mathf.Min(az, bz) - r - rz0) / lcz)), j1 = Mathf.Min(lnz - 1, (int)((Mathf.Max(az, bz) + r - rz0) / lcz));
        float dx = bx - ax, dz = bz - az, l2 = Mathf.Max(1e-6f, dx * dx + dz * dz), r2 = r * r;
        for (int j = j0; j <= j1; j++)
        {
            float pz = rz0 + (j + 0.5f) * lcz;
            for (int i = i0; i <= i1; i++)
            {
                float px = rx0 + (i + 0.5f) * lcx, t = Mathf.Clamp01(((px - ax) * dx + (pz - az) * dz) / l2);
                float qx = px - ax - t * dx, qz = pz - az - t * dz;
                if (qx * qx + qz * qz < r2) lflag[j * lnx + i] |= bit;
            }
        }
    }

    // ---------------------------------------------------------------- ground heights
    // Gentle swells in the open land away from the track (the map's heights are a coarse, smoothed grid: dead flat
    // fields read as a painted sheet). None on the circuit's own ground; growing over the first ~300 m beyond it, so
    // the far fields roll a little and catch the sun on their slopes (the bake lights them by the terrain's normals).
    // Low and wide (+-2 m over ~400 m, +-0.8 m over ~120 m): buildings, roads, water and trees all take their heights
    // from this ground afterwards, so nothing floats. Flatter in water polygons (rivers keep one level).
    static float und;
    // dunes on the open land (grass, sand, scrub, wetland, the woods on them). The land-use mask is blurred (~50 m) so
    // they fade out smoothly at a town, a car park or the water instead of standing there as a cliff; the rise from the
    // circuit's own ground is not blurred: the dune banks begin right behind the run-off (as at the real circuit, where
    // the fences stand at the foot of the dunes), and near the track they are banks above it, not hollows below it
    static float[] gDune; // (the weight, for the marram and sand in the land map)
    public static string DuneStat = "";
    // the dune land's colours from above (LandTexture, sty.dunes; refs/sanddunes, kept clearly green for Adi): dune grass,
    // mossy hollows, shrub clumps (sea buckthorn, privet, creeping willow), blowout sand, the reed round the ponds; the noise
    // levels below which there is shrub / above which sand
    static Color DuneGrass = C(0.30f, 0.45f, 0.21f), DuneMoss = C(0.26f, 0.38f, 0.19f), DuneShrub = C(0.15f, 0.30f, 0.12f),
                 DuneSand = C(0.74f, 0.70f, 0.58f), DuneReed = C(0.38f, 0.39f, 0.22f);
    static float DuneShrubAt = 0.5f, DuneSandAt = 0.72f;
    const float DuneShade = 0.42f, DuneLit = 0.22f, ShrubH = 2.5f; // shade depth / lit-side gain in full sun; the shrubs' height (m)

    // ================================================================ 3. build the meshes (after WorldBuilder.Drape)
    sealed class MB
    {
        public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>(), uv2 = new List<Vector2>();
        public readonly List<Color> col = new List<Color>();
        public readonly List<Vector4> t4 = new List<Vector4>(); // uv3 of building vertices: colour + wall length (Baked.shader F2_ATLAS)
        public readonly List<int> tri = new List<int>();
    }
    const int SLand = 0, SWater = 1, SRoad = 2, SBuild = 3, STree = 4;
    static readonly Dictionary<int, List<MB>> bufs = new Dictionary<int, List<MB>>();
    static int Block(float x, float z)
    {
        int ci = Mathf.Clamp((int)((x - rx0) / (CH * B)), 0, cnx - 1) / EB, cj = Mathf.Clamp((int)((z - rz0) / (CH * B)), 0, cnz - 1) / EB;
        return cj * ((cnx + EB - 1) / EB) + ci;
    }
    // the buffer of this material in this block with room for "need" more vertices (16-bit indices)
    static MB Buf(int slot, int block, int need)
    {
        int key = block * 8 + slot;
        if (!bufs.TryGetValue(key, out var l)) bufs[key] = l = new List<MB>();
        if (l.Count == 0 || l[l.Count - 1].v.Count + need > 64000) l.Add(new MB());
        return l[l.Count - 1];
    }

    static Texture2D landNow;   // (BuildSteps: the land map between its two stages)
    public static void Build(Track t, Transform root) { var e = BuildSteps(t, root); while (e.MoveNext()) { } }
    // Build a few stages at a time (Adi, Dec 19: "the loading screen is lagging"): a session's paced load (WorldBuilder.
    // BuildSteps) gives the loading page a frame between them. The same calls in the same order; an exception stops the
    // stages as before. The load-time stopwatches pause over the yields.
    public static System.Collections.IEnumerator BuildSteps(Track t, Transform root)
    {
        if (!Active || !Ready) yield break;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        bufs.Clear();
        AerialSun(root); // (RealWorldAerial: the painted hedgerow trees' shadows fall away from the scene's sun)
        LawnPrep();      // (the circuit's own grounds: Trees, LandTexture)
        sw.Stop(); { WorldBuilder.LoadMark("RW"); yield return null; } sw.Start();
        // the tree atlas before any card: the cards' trimmed outlines come from it (EnvTex.Outline); tints as reviewed
        // (Environment.FixedTintRef)
        { var fs = EnvTex.FoliageSteps(); while (fs.MoveNext()) { sw.Stop(); yield return null; sw.Start(); } } Environment.FixedTintRef = HasVegetation;
        stage.Restart();
        bool failed = false;
        // one stage a frame (Dec 19: each stage its own piece; the land map and the meshes in ~30 ms slices)
        for (int k = 0; k < 14 && !failed; k++)
        {
            sw.Stop(); stage.Stop(); { WorldBuilder.LoadMark("RW"); yield return null; } sw.Start(); stage.Start();
            System.Collections.IEnumerator sub = null;
            try
            {
                switch (k)
                {
                    case 0: TerrainMeshes(); Mark("terrain"); break;
                    case 1: WaterMeshes(); Mark("waterM"); Roads(); Mark("roads"); ServiceMeshes(); Mark("service"); break;
                    case 2: Buildings(); Mark("buildings"); break;
                    case 3: if (!street) { CarParks(); Mark("carparks"); } break;
                    case 4: FindHillSpots(); break; // (RealWorldHills: the banks' crowd, mast and trees)
                    case 5: Trees(); Mark("trees"); break;
                    case 6:
                        HillDress(); Mark("hills"); if (BankCand > 0) Debug.Log("RealWorldHills: " + BankCand + " bank candidates, " + hillSpots.Count + " dressed (" + HillMasts + " masts; not open grass " + HillNoGround + ", no building mesh " + HillNoBlock + ";" + HillAt + ")");
                        VergeFloor(root); // (the forest-floor mask onto the verge, Ground.cginc)
                        break;
                    case 7: if (HasVegetation) Outfield(); break;
                    case 8: if (HasVegetation) { FarTrees(); Mark("outfield"); } break;
                    case 9: ModelLib.Flush(root); Mark("models"); break; // (final heights, like the rest of RealWorld)
                    case 10: sub = LandTextureSteps(); break;
                    case 11: Mark("landtex"); Timing += "[" + landSplit + "]  "; break;
                    case 12: sub = EmitSteps(root, landNow); break;
                    default: Mark("emit"); landNow = null; break;
                }
            }
            catch (System.Exception e) { Debug.LogError("RealWorld: " + e); failed = true; landNow = null; }
            while (sub != null && !failed)
            {
                bool more;
                try { more = sub.MoveNext(); }
                catch (System.Exception e) { Debug.LogError("RealWorld: " + e); failed = true; landNow = null; more = false; }
                if (!more) break;
                sw.Stop(); stage.Stop(); yield return null; sw.Start(); stage.Start();
            }
        }
        Environment.FixedTintRef = false;
        bufs.Clear();
        KeepGround();
        FreeGrids(); D = null; // (the flags HasBuildings ... stay for the rest of this load)
        LoadMs += (float)sw.Elapsed.TotalMilliseconds;
        Debug.Log("RealWorld " + t.def.id + ": " + BuildingCount + " buildings, " + TreeCount + " trees (bank cells " + bankStat[0] + ", planted " + bankStat[1] + ", cut near/blocked/kind/flag/free " + bankStat[2] + "/" + bankStat[3] + "/" + bankStat[4] + "/" + bankStat[5] + "/" + bankStat[6] + "), " + BandCount + " forest-edge cards, " + (OldForest ? "old woods, " : "woods: " + WoodGaps + " gap cells, " + WoodYoung + " young, " + WoodFront + " out in front, cards to " + woodFarD.ToString("F0") + " m, bands to " + BandFarD.ToString("F0") + " m, ") + OutfieldCount + " hedge/copse plants, "
                  + FarCount + " far tree-line strips (" + FarHidden + " hidden skipped, " + FarCopseN + " field copse cells)" + (HillCount > 0 ? " (" + HillCount + " of " + HillCand + " on the hills)" : "") + ", " + (DuneStat.Length > 0 ? "dunes " + DuneStat + ", " : "") + "land tiles " + LandLodTris[0] + " -> far twins " + LandLodTris[1] + " tris, " + CarCount + " parked cars, " + svcRuns.Count + " service roads, " + svcProps.Count + " huts/vehicle groups, " + LampCount + " park lamps, " + BenchCount + " benches, undergrowth " + UBush + " bushes / " + UBramble + " brambles / " + UYoung + " young trees / " + UFern + " ferns / " + UClump + " clumps / " + UBand + " fence-band cards, " + Vertices + " vertices, " + LoadMs.ToString("F0") + " ms (" + Timing + ")");
    }

    static void FreeGrids()
    {
        Ready = false;
        gGround = gTop = gW = gCan = gEff = gFd = gFloor = gPlant = gDune = null; crowns.Clear(); lid = null; lflag = null; waterL = null; cStep = null; cDist = null; tbk = null;
        tdHead = tdList = null; // (RealWorldAerial: the treetops' cells)
    }

    // ---------------------------------------------------------------- terrain
    static Vector3 Normal(int i, int j, int s)
    {
        int ia = Mathf.Max(0, i - s), ib = Mathf.Min(gnx - 1, i + s), ja = Mathf.Max(0, j - s), jb = Mathf.Min(gnz - 1, j + s);
        float dx = (gTop[j * gnx + ib] - gTop[j * gnx + ia]) / ((ib - ia) * B), dz = (gTop[jb * gnx + i] - gTop[ja * gnx + i]) / ((jb - ja) * B);
        return new Vector3(-dx, 1f, -dz).normalized;
    }
    // Terrain by camera distance (Adi: more detail everywhere, never slower). The chunk steps above follow the distance
    // to the TRACK, so from any corner the fine ground round the far side of the lap (1-3 km away, in the haze) was drawn
    // at its full 8-12 m grid: measured at Parkside (Medium, s=3000) the land was 100k of the frame's 485k triangles and
    // 173k of the world's were over 1 km from the camera. Now every fine chunk (step 1 or 2) is cut into 2 x 2 tiles of
    // HT cells (~320 m: the frustum drops the ones behind, as SectorVisibility's split did) and each tile gets a coarse
    // twin on a 4-cell grid (32-48 m), swapped in by a LODGroup when the tile is beyond LandLodDist (its near edge
    // ~550 m away on Medium: what the static steps already gave ground 600 m from the track). 6-8x fewer triangles.
    // No cracks: the twin keeps the tile's border vertices exactly (its edge cells are fans round a centre point), so
    // a fine tile beside a coarse one shares the same edge. Nothing covers the road, the circuit's verges, streets or
    // water: where such a point would end up under the coarse surface, the coarse corners round it are lowered just
    // enough (hills elsewhere keep their crests). The twin is lit by the bake like the rest; it stays out of the bake's
    // roof map (it is the same ground, a little coarser). Low keeps one mesh per chunk as before (its own far steps).
    const int HT = CH / 2, CS = 4;
    static float LandLodDist => bake ? 1e6f : gfx <= 1 ? 500f : gfx == 2 ? 620f : gfx == 3 ? 780f : 1000f; // (was 600 / 750 / 900: the twin keeps every road, verge and water point, so it reads the same at 620 m)
    static readonly List<LandTile> landTiles = new List<LandTile>();
    public static readonly long[] LandLodTris = new long[2]; // triangles of all fine tiles / of their coarse twins (load log)
    // Shot builds' map mode (bake=1, the track guide; never in the game): the light is baked per vertex, so straight down
    // every shadow on the land (stands, buildings, the hills') has the 8 m lattice's stair-steps. Each lattice cell of the
    // finest chunks is cut into BakeSub x BakeSub, on the very same two triangles (each point at the height MeshY gives:
    // nothing placed on the ground floats or sinks). The lattice's own vertices stay first (the coarse twin and the
    // skirts read them), the new ones after them.
    static int BakeSub => bbX1 - bbX0 + bbZ1 - bbZ0 > 2600f ? 2 : 3; // (2.7 m round a small lap, 4 m round a big one: Verdano's 1.8 M land triangles ran the WebGL heap out)
    static readonly List<int> cCols = new List<int>(), cRows = new List<int>(), loop = new List<int>();
    static float[] cY = new float[0]; static float[] cDrop = new float[0];
    // the fine border vertices strictly between grid lines a and e on line "at" (along x if alongX, else along z),
    // copied into the coarse mesh and appended to the loop, ascending or reversed (the fine lattice's lines start at
    // the tile's first line in steps of s; the last line may be off that step, at the region's edge)
    static readonly List<int> tmpIdx = new List<int>();

    // ---------------------------------------------------------------- buildings
    // atlas cells (EnvTex.BuildingAtlas) and the size in metres one tile covers (bay width, floor height)
    // atlas cells (EnvTex.BuildingAtlas, 8 x 4; see there)
    const int CShutG = 0, CShutB = 1, CBlind = 2, CBrickWin = 3, CFlats = 4, COffice = 5, CTower = 6, CStone = 7,
              GBarred = 8, GDoor = 9, GShop = 10, GGarage = 11, GLobby = 12, GLoading = 13, CIndustry = 14, CShed = 15,
              CTiles = 16, CFlatRoof = 17, CMetal = 18, CSkylight = 19, CConcrete = 20, CPlaster = 21, CCrowd = 22, CUnit = 23,
              CBrick = 24, CSoffit = 25, CTrim = 26, CPanelWin = 27, CShutGx = 29, CShutBx = 30, CBlindx = 31;
    // uv3 of the vertices made next: the building's colour where the atlas' alpha is 1, w = wall length in tiles (corner trims)
    static Vector4 curTint = new Vector4(1f, 1f, 1f, 0f);
    static bool trimOn;
    static readonly Color Grey1 = new Color(1f, 1f, 1f, 1f);

    static float[] px = new float[256], pz = new float[256], ox = new float[256], oz = new float[256];
    static readonly List<int> roofTri = new List<int>();

    // the best treatment (ground floors, cornices, eave soffits, rooftop units) within this distance of the track
    static float NearTier => gfx <= 1 ? 150f : gfx == 2 ? 190f : gfx == 3 ? 300f : 420f; // (ground floors, cornices, soffits, rooftop units: a few pixels past ~200 m)

    // ---------------------------------------------------------------- the look of one building's walls
    // classes: 0 home, 1 flats, 2 office, 3 industrial, 4 shed / garages, 5 stand, 6 civic / church
    static int fClass, fPal; // palette: 0 plaster colours, 1 brick, 2 greys, 3 stone
    static Vector2 fUpC, fGfC; static float fBw, fFh, fGfH, fCap, fCornice;
    static bool fRace; // the building stands inside the circuit's grounds (paddock, team and media buildings)

    // a grandstand from the map whose long side faces the track: low front wall, raked seating with the crowd (atlas
    // cell CCrowd, shared with the buildings: no extra draw call), end walls, back wall and a cantilever roof
    static bool standDetail = true; // the stand is within ~130 m of the track: truss diagonals and columns (Building sets it)

    // a curved or bent stand from the map (a band round a corner: its rectangle is mostly empty, so it was drawn as an
    // office block): straight Stand() pieces along its longest run of track-facing edges, each about one chord of the
    // curve and as deep as the band, so the crowd faces the track all round the corner
    static bool[] faceT = new bool[256];
    // the underside of an overhanging roof (rafters and tavelle, in the shade) and the gutter line along the eaves
    const float RoofThick = 0.14f;
    static readonly Color SoffitC = new Color(0.85f, 0.85f, 0.85f, 1f), GutterC = new Color(0.62f, 0.60f, 0.56f, 1f);
    static readonly int[] bankStat = new int[7]; // load-time log: street-bank planting (cells, planted, rejections)
    // grid points (B) with a planted tree within a cell: the land map keeps the leaf litter there, treetops elsewhere
    static float[] gPlant;
    // ---------------------------------------------------------------- natural woods (Dec 6)
    // A wood is a patchwork of stands, not a fence of one tree: every ~80 m patch has its own age (StandH: young
    // stands ~0.7 of the canopy, old ones ~1.3), the second species grows in patches of its own (~120 m, Second: they
    // cover env.tree2Share of the woods) instead of one tree in eight at random, the edge has gaps (~15 % of it, with
    // young trees in them: a felled and replanted patch) and denser clumps (Clump, ~48 m), the first rows have smaller
    // trees (the forest mantle: broad-leaf ones in a spruce wood), and now and then a tree stands out in the field in
    // front. The bands and the far tree lines follow the same stands. Load time only; OldForest (shots forest=0) = as before.
    public static bool OldForest;
    public static int WoodGaps, WoodYoung, WoodFront; static float woodFarD;
    static readonly float[] NoiseQT = { 0f, 0.149f, 0.211f, 0.258f, 0.299f, 0.338f, 0.373f, 0.406f, 0.439f, 0.47f, 0.501f };
    static float thr2 = -1f;
    static float FarFrom => TreeReach * 0.78f; // the far tree lines take over (FarTrees)
    // a woods cell (Trees' grid): its clump / gap density, young trees in a gap, now and then a tree out in front of the edge
    static float woodsK = 1f, deepK = 1f; // Style.woodsTrees, Style.woodsDeep (Trees)
    // Forest-edge bands: where the depth into the woods crosses BandAt (and, near the track, BandAt + 18 m) a band card
    // (Environment.EmitBand) stands along the edge facing out, as tall as the canopy; they overlap about twice, so the
    // woods behind the first rows of trees read as a deep layered forest with ragged tops, never as a raised green mass.
    // Natural woods: every band within reach is found first, then the cap is spread over them (all within 250 m, the farther
    // ones thinned evenly); the scan used to stop at the cap, so the end of the map in scan order had no bands at all
    // (Greenwood's). Each band is as tall as its stand.
    const float BandAt = 26f;
    public static int BandCount; static float BandFarD;

    // ================================================================ forest floor and undergrowth (round 8)
    // The woods stood on mown lawn with a hard line at the trunks. Now:
    //  * FloorMask: a 0..1 forest-floor mask on the terrain grid from the mapped woods (depth into them, the circuit's
    //    own ground included, ramping in over the first ~12 m) and from the crowns of the trees actually planted near
    //    the track (a lone park tree gives a soft patch, a stand of them full cover). LandTexture turns it into a dark,
    //    brown-green leaf-littered floor (no hard switch), and VergeFloor writes it into the verge's uv3.y, where
    //    Ground.cginc does the same on the verge's grass between the fence and the land (no extra texture read).
    //  * Undergrowth (Medium / High, with the real models): within 150 m of the track, at the wood edges and under the
    //    trees, hazel / elder bushes 1.5-4 m and bramble patches 0.5-1 m (the two shrub models, instanced), young
    //    replanted trees 3-6 m in ~55 m patches (Parkside replanted ~8,000 after the 2023 storms; slender, LOD 1 at most),
    //    ferns deeper in the shade and grass clumps at the tree feet (low cards in the model trees' merged chunks),
    //    bushes along the service roads, and a narrow, uneven band of tall pale grass cards at the barrier / fence feet
    //    (the park side, and the track side where the verge is grass). Low: nothing (ModelLib is off).
    static readonly List<Vector3> crowns = new List<Vector3>(); // trees planted near the track: x, z, crown radius
    public static int UBush, UBramble, UYoung, UFern, UClump, UBand;
    static readonly List<SvcProp> svcProps = new List<SvcProp>();
    static readonly List<float[]> svcRuns = new List<float[]>(); // x0, z0, x1, z1, ... of each service road
    const float SvcHalf = 1.9f;

    // Park furniture along the service roads (ModelLib props, Medium/High): the park's cast-iron lamp every ~55 m and,
    // every ~130 m, a bench facing the road with a green bin beside it, on the side of the road away from the track
    // (inside the road's flagged strip, so the trees keep off). Not next to a hut / vehicle group. A few hundred
    // vertices each, merged into ModelLib's 1.2 km prop chunks.
    public static int LampCount, BenchCount;

    // paint / glass / tyre colours: linear multipliers of the plaster cell (albedo ~0.8)
    static readonly Vector4 GlassT = new Vector4(0.09f, 0.10f, 0.12f, 0f), TyreT = new Vector4(0.035f, 0.035f, 0.035f, 0f), AmberT = new Vector4(1.1f, 0.42f, 0.02f, 0f);
    static readonly Vector4[] Paints =
    {
        new Vector4(1.0f, 1.0f, 0.98f, 0f), new Vector4(1.0f, 1.0f, 0.98f, 0f), new Vector4(1.0f, 0.24f, 0.03f, 0f), // white, white, safety orange
        new Vector4(0.68f, 0.70f, 0.72f, 0f), new Vector4(0.06f, 0.10f, 0.26f, 0f), new Vector4(0.80f, 0.68f, 0.08f, 0f), // silver, dark blue, yellow
    };

    // Race-day car parks (Adi: "lived in", no empty spaces). The map's paved areas (parking, aprons: kind 7) near the
    // circuit fill with rows of parked cars, nose to nose in pairs of rows with an aisle between, aligned with the
    // area's longest side; a slow noise leaves some stretches empty, so it reads as a real car park, not a grid. Real
    // colour mix (white, black, greys, silver, then blue, red, a few others), hatchbacks / saloons / SUVs. Each car is
    // 4 boxes (40 triangles; 2 boxes beyond 150 m) in the buildings' mesh of its block: no draw calls, culled with the
    // block. Never on a road, a building, the pad, water, or next to the circuit's own things (Trackside / Environment).
    static int CarBudget => bake ? 5000 : gfx <= 1 ? 0 : gfx == 2 ? 350 : gfx == 3 ? 800 : 1100;
    public static int CarCount;
    static readonly Vector4[] CarPaints =
    {
        new Vector4(1.0f, 1.0f, 0.98f, 0f), new Vector4(0.96f, 0.96f, 0.95f, 0f), new Vector4(0.05f, 0.05f, 0.055f, 0f), new Vector4(0.07f, 0.07f, 0.08f, 0f),
        new Vector4(0.30f, 0.31f, 0.33f, 0f), new Vector4(0.42f, 0.43f, 0.45f, 0f), new Vector4(0.68f, 0.70f, 0.72f, 0f), new Vector4(0.62f, 0.64f, 0.66f, 0f),
        new Vector4(0.07f, 0.13f, 0.34f, 0f), new Vector4(0.55f, 0.05f, 0.04f, 0f), new Vector4(0.10f, 0.20f, 0.14f, 0f), new Vector4(0.58f, 0.50f, 0.38f, 0f),
    };
    static readonly float[] CarPaintW = { 0.13f, 0.12f, 0.11f, 0.09f, 0.09f, 0.09f, 0.08f, 0.07f, 0.09f, 0.07f, 0.03f, 0.03f };

    // Hedges, copses and bushes in the open land (grass, park, farmland, gardens, wetland), from just past the trackside
    // trees out to the tree reach, with a budget of their own: the main budget goes to the woods and the mapped trees
    // close to the track, which left the open fields bare. Hedgerows (squat scrub cards, now and then a tree) along the
    // boundaries between land-use polygons (fields have hedges round them only); copses of mixed trees with a fringe of
    // bushes where a slow noise field peaks; a few lone bushes. The ground under them is darker, rough grass in the land
    // colour map (lflag bit 4), so they stand in their own shade instead of on a clean lawn. Same tree meshes: no draw calls.
    static int OutfieldBudget => bake ? 12000 : gfx <= 1 ? 700 : gfx == 2 ? 1600 : gfx == 3 ? 2800 : 3800;
    public static int OutfieldCount, FarCount;
    static MB dropMB; // (Style.bushes: the dropped bushes' cards go here and are thrown away)

    // ---------------------------------------------------------------- far tree lines
    // Beyond the card trees' reach the woods were flat dark ground, so the horizon past the open fields was a bare line.
    // Now every wood edge facing the circuit (and some field boundaries: Lombardy's rows of trees between the fields),
    // from just inside the card trees' reach out to the end of the fog, gets an opaque tree-line silhouette: one upright
    // strip per ~16 m of edge, its top two rounded crowns of their own heights (now and then a poplar spike), the foot
    // in the crowns' shade. Opaque triangles, no alpha test: no shimmer or mip blobs at 1-2 km, and MSAA smooths the
    // outline. Both faces; normals tipped up like the backdrop's so they light evenly; the fog and the aerial
    // perspective turn them blue-grey with distance. One mesh, one draw call.
    static MB farMB;
    // Which far strips the lap can see (Dec 19): a strip behind a crest or behind the woods (their canopy stands ch over the
    // ground) took a share of the cap and showed nothing, while the open far land stayed bare. 24 eyes round the lap, a
    // car's height up; a ray is blocked where the ground rises over it (samples every ~50 m, the
    // last 30 m before the strip left out: its own edge). Load time only.
    static float FarCapK = 1f; // (shot param farcap=: the far strips' budget x, A/B)
    static bool FarCopses = true, FarSeenOnly = true; static int FarHidden, FarCopseN;
    public static void ShotFar(bool copses, bool seenOnly, float capK) { FarCopses = copses; FarSeenOnly = seenOnly; FarCapK = capK; } // (DebugShots farcopse= farseen= farcap=)
    const int FarNE = 24; static readonly float[] fex = new float[FarNE], fey = new float[FarNE], fez = new float[FarNE];
    static float farTo;
    static void FarEyes(float to)
    {
        farTo = to;
        for (int e = 0; e < FarNE; e++) { var p = trk.pts[e * trk.N / FarNE]; fex[e] = (float)p.x; fez[e] = (float)p.y; fey[e] = Ground(fex[e], fez[e]) + 1.5f; }
    }
    static bool FarSeen(float px, float pz, float ty, float ch)
    {
        for (int e = 0; e < FarNE; e++)
        {
            float dx = px - fex[e], dz = pz - fez[e], len = Mathf.Sqrt(dx * dx + dz * dz);
            if (len > farTo + 400f) continue; // (that part of the lap is past the fog from here)
            int n = Mathf.Max(2, (int)(len / 50f)); float stop = Mathf.Max(0f, 1f - 30f / Mathf.Max(len, 1f));
            bool clear = true;
            for (int u = 1; u < n && clear; u++)
            {
                float f = u / (float)n; if (f > stop) break;
                float mx = fex[e] + dx * f, mz = fez[e] + dz * f, top = Ground(mx, mz); // (the woods' canopy as a blocker too hid 90 % of Greenwood's strips, the near woods have gaps)
                if (top > fey[e] + (ty - fey[e]) * f) clear = false;
            }
            if (clear) return true;
        }
        return false;
    }
    // ---------------------------------------------------------------- the trees on the far hills (street circuits)
    // Marina: the hills above the town (scrub, pine woods, villa gardens) were bare green slopes past the card trees,
    // and a street circuit gets no far tree lines (FarTrees: no wood edges facing it). Now the land the lap can see, from
    // 500 m out to the fog, carries far tree-line strips (TreeLine: opaque, one face towards the circuit, in the far tree
    // lines' mesh and draw call): the woods dense, the scrub in clumps with open ground between, the parks and the villa
    // gardens here and there, bare rock almost none. A strip that no point of the lap sees (behind a crest, on a slope
    // facing away: eight points round the lap, a car's height up) is left out; over the cap, the ones past 1 km are
    // thinned evenly and widened, so the far hills keep their cover. Shot param hills=0: without (A/B).
    public static bool NoHillTrees; public static int HillCount, HillCand;

    // ---------------------------------------------------------------- the land colour map
    static float[] noiseTab; static byte[] toSrgb;
}
