// Environment.cs — what the land around each real circuit looks like, as DATA (one EnvDef per circuit id), and the
// builders that turn that data into a few merged, vertex-coloured meshes:
//   * ground: grass / soil palette (WorldBuilder tints the grass texture and the terrain vertices with it)
//   * terrain: Lift(x, z) raises the open land away from the track (valley sides, dunes, a steep town hillside);
//     it is always 0 near the road and near trackside buildings, so nothing the cars or the stands touch moves
//   * trees: kind (spruce, broad-leaf, pine, palm, scrub), mix, density, how close they come to the track
//   * backdrop: one low-poly ring mesh (hills, Alps, limestone cliffs, a far tree line), plus the sea where there is one
//   * landmarks: generic versions of what stands there in reality (observation tower, Ferris wheel, winged pit
//     building, casino, old banking bridge, hillside apartment blocks, yachts), placed by distance along the lap
// The existing CircuitDef fields still drive what they did: style (street -> town rows), forest (tree count),
// water* (harbour). Nothing here carries a real brand or logo.
// Cost: trees 1 draw call (alpha-tested cards, trunks painted in), backdrop 1 (was 2 hill rings), props 1, blocks 1 (shares the town material).
// Everything is lit by LightBake like the rest of the world; colours ride in the vertex tint (BakeTint).
using System.Collections.Generic;
using FormulaSim;
using UnityEngine;
using static ProcNoise;

public static partial class Environment
{
    static Color C(float r, float g, float b) => new Color(r, g, b);

    // ================================================================ the table
    static readonly Dictionary<string, EnvDef> Table = new Dictionary<string, EnvDef>
    {
        // Marina: a city stacked on a steep slope between the harbour and pale limestone mountains. No countryside.
        ["marina"] = new EnvDef
        {
            // (was a dry olive-grey 0.35 / 0.37 / 0.30: under the warm afternoon light the whole town read khaki yellow; the
            // aerial photos show dark pine and garden green between grey limestone; blue ~0.25, as a low blue turns neon
            // yellow-green under the warm light and the grade: Red Sun thread, Dec 14)
            grass = C(0.25f, 0.40f, 0.25f), dry = C(0.26f, 0.39f, 0.24f), soil = C(0.44f, 0.41f, 0.36f), patch = 0.2f, patchScale = 70, soilAt = 95, scrub = 0.55f,
            flatTo = 46, ramp = 70, rough = 8, roughScale = 180, rise = 120, riseDist = 300,
            tree = TreeKind.Palm, tree2 = TreeKind.Pine, tree2Share = 0.55f, treeMul = 0.9f, treeNear = 16, treeFar = 340,
            leaf = C(0.22f, 0.40f, 0.18f), leaf2 = C(0.17f, 0.30f, 0.15f), trunk = C(0.40f, 0.33f, 0.26f),
            rings = new[]
            {
                new EnvRing { dist = 470, depth = 240, hMin = 230, hVar = 190, jag = 0.55f, low = C(0.27f, 0.31f, 0.22f), top = C(0.50f, 0.47f, 0.42f), peakDir = 250, peakGain = 170, peakWidth = 35, wood = 0.45f },
                new EnvRing { dist = 860, depth = 300, hMin = 420, hVar = 300, jag = 0.7f, low = C(0.33f, 0.36f, 0.32f), top = C(0.52f, 0.51f, 0.50f) },
            },
            blocks = 240, floorsMin = 5, floorsMax = 13,
            walls = new[] { C(0.93f, 0.87f, 0.74f), C(0.88f, 0.74f, 0.55f), C(0.96f, 0.93f, 0.88f), C(0.90f, 0.78f, 0.66f), C(0.84f, 0.66f, 0.48f) },
            yachts = true,
            marks = new[]
            {
                new EnvMark { kind = MarkKind.Hotel, s = 775, side = 2, off = 34 },    // the grand hotel inside the long left
                new EnvMark { kind = MarkKind.Casino, s = 868, side = 2, off = 40 },   // the casino, inside the Casino Square right-hander
            },
            groundRefl = C(0.15f, 0.15f, 0.16f),
            water = C(0.03f, 0.12f, 0.20f), // (the aerial photos: the Mediterranean is a deep, clear blue, not teal)
        },
        // Greenwood: the Ardennes. Steep valley sides under dense, dark spruce; damp grass.
        ["greenwood"] = new EnvDef
        {
            grass = C(0.16f, 0.31f, 0.13f), dry = C(0.21f, 0.34f, 0.14f), patch = 0.3f,
            flatTo = 62, ramp = 110, rough = 12, roughScale = 260, rise = 60, riseDist = 300,
            tree = TreeKind.Spruce, tree2 = TreeKind.Broadleaf, tree2Share = 0.12f, treeNear = 22, treeFar = 330, treeSize = 1.1f,
            canopy = 15, canopyAt = 38, cover = 0.82f, slopeTrees = 1400, farms = 9,
            leaf = C(0.10f, 0.23f, 0.13f), leaf2 = C(0.17f, 0.36f, 0.16f),
            rings = new[]
            {
                new EnvRing { dist = 520, depth = 220, hMin = 95, hVar = 120, jag = 0.15f, low = C(0.11f, 0.22f, 0.15f), top = C(0.15f, 0.27f, 0.19f), wood = 1f },
                new EnvRing { dist = 900, depth = 260, hMin = 190, hVar = 170, jag = 0.15f, low = C(0.12f, 0.21f, 0.17f), top = C(0.16f, 0.25f, 0.22f), wood = 1f }, // spruce to the crest
            },
            groundRefl = C(0.10f, 0.14f, 0.10f),
        },
        // Parkside: the royal park. Dead flat, tall old trees right behind the barriers, warm haze, far Alps to the north.
        ["parkside"] = new EnvDef
        {
            grass = C(0.27f, 0.42f, 0.17f), dry = C(0.37f, 0.44f, 0.20f), patch = 0.35f,
            rough = 1.2f, roughScale = 300,
            tree = TreeKind.Broadleaf, tree2 = TreeKind.Broadleaf, tree2Share = 0.4f, treeMul = 1.25f, treeNear = 9, treeFar = 380, treeSize = 2.2f,
            canopy = 24, canopyAt = 36, cover = 0.72f, poplar = 0.16f, realModels = true,
            leaf = C(0.19f, 0.38f, 0.16f), leaf2 = C(0.27f, 0.42f, 0.15f),
            rings = new[]
            {
                new EnvRing { dist = 430, depth = 60, hMin = 22, hVar = 12, jag = 0.5f, low = C(0.16f, 0.30f, 0.15f), top = C(0.22f, 0.37f, 0.18f), wood = 0.8f },
                new EnvRing { dist = 900, depth = 300, hMin = 20, hVar = 30, jag = 0.6f, low = C(0.40f, 0.46f, 0.48f), top = C(0.55f, 0.59f, 0.63f), peakDir = 0, peakGain = 230, peakWidth = 70 },
            },
            marks = new[] { new EnvMark { kind = MarkKind.Bridge, s = 3580, side = 1, off = 0 } }, // the old banked oval crosses over the Serraglio (where the map data has the bridge)
        },
        // Airfield: a wartime airfield plateau. Open, windswept fields, hedgerow lines, hardly a tree; the winged pit building.
        ["airfield"] = new EnvDef
        {
            grass = C(0.29f, 0.44f, 0.18f), dry = C(0.47f, 0.48f, 0.25f), patch = 0.42f, patchScale = 230,
            rough = 1.0f, roughScale = 320,
            tree = TreeKind.Broadleaf, treeMul = 0.45f, treeNear = 60, treeFar = 600, clump = 0.62f, treeSize = 1.1f,
            leaf = C(0.18f, 0.36f, 0.18f),
            rings = new[]
            {
                new EnvRing { dist = 520, depth = 40, hMin = 9, hVar = 7, jag = 0.6f, low = C(0.20f, 0.33f, 0.19f), top = C(0.25f, 0.38f, 0.22f) },
                new EnvRing { dist = 900, depth = 200, hMin = 14, hVar = 14, jag = 0.2f, low = C(0.36f, 0.45f, 0.36f), top = C(0.42f, 0.50f, 0.44f) },
            },
            marks = new[] { new EnvMark { kind = MarkKind.Wing, s = 20, side = 0, off = 84 } },
        },
        // Thunder Hills: gentle wooded hills, vivid green, the amusement park's big wheel beside the last corner.
        ["thunderhills"] = new EnvDef
        {
            grass = C(0.19f, 0.39f, 0.14f), dry = C(0.24f, 0.41f, 0.16f), patch = 0.3f,
            flatTo = 62, rough = 8, roughScale = 240, rise = 14, riseDist = 260,
            tree = TreeKind.Broadleaf, tree2 = TreeKind.Spruce, tree2Share = 0.3f, treeMul = 1.3f, treeNear = 24, treeFar = 420, treeSize = 1.15f,
            canopy = 11, canopyAt = 52, cover = 0.5f, slopeTrees = 900, farms = 4,
            leaf = C(0.15f, 0.37f, 0.15f), leaf2 = C(0.10f, 0.26f, 0.14f),
            rings = new[]
            {
                new EnvRing { dist = 500, depth = 200, hMin = 45, hVar = 60, jag = 0.2f, low = C(0.14f, 0.31f, 0.18f), top = C(0.18f, 0.36f, 0.21f), wood = 1f },
                new EnvRing { dist = 900, depth = 280, hMin = 70, hVar = 90, jag = 0.35f, low = C(0.26f, 0.38f, 0.37f), top = C(0.34f, 0.44f, 0.46f), peakDir = 290, peakGain = 220, peakWidth = 60, wood = 0.9f },
            },
            marks = new[] { new EnvMark { kind = MarkKind.Wheel, s = 5560, side = -2, off = 150 } },
        },
        // Red Hill: central Texas prairie. Green pasture with olive-tan patches, dark live oak and cedar woods along every creek
        // and round the stock ponds (traced from the NAIP aerials into the map: Tools/RealWorld/naip_woods.py), mesquite
        // brush, a flat horizon.
        // (was straw grass 0.46 / 0.43 / 0.25 with brown patches: from above the whole land read khaki yellow, and Adi wants
        // the land green; the aerial photos show green-tan pasture between dark green woods, never a yellow plain)
        ["redhill"] = new EnvDef
        {
            // (dry: its ratio to the grass within +-0.15 per channel, so the verges' patch tint, which is that ratio, keeps the far
            // road / verge LOD's rows near main's (RibbonLod's colour test: a 0.36 red dry added ~220 kept rows, +3 % triangles))
            grass = C(0.27f, 0.42f, 0.16f), dry = C(0.31f, 0.41f, 0.17f), soil = C(0.46f, 0.39f, 0.28f), patch = 0.32f, patchScale = 120,
            rough = 2.5f, roughScale = 300,
            tree = TreeKind.Broadleaf, tree2 = TreeKind.Scrub, tree2Share = 0.35f, treeMul = 0.9f, treeNear = 45, treeFar = 600, clump = 0.5f, treeSize = 0.85f,
            leaf = C(0.19f, 0.29f, 0.13f), leaf2 = C(0.30f, 0.36f, 0.18f), // live oak / cedar elm, mesquite brush
            rings = new[]
            {
                new EnvRing { dist = 520, depth = 60, hMin = 7, hVar = 8, jag = 0.6f, low = C(0.36f, 0.37f, 0.24f), top = C(0.30f, 0.35f, 0.20f) },
                new EnvRing { dist = 900, depth = 240, hMin = 16, hVar = 16, jag = 0.2f, low = C(0.42f, 0.40f, 0.29f), top = C(0.45f, 0.44f, 0.35f) },
            },
            marks = new[] { new EnvMark { kind = MarkKind.Tower, s = 4700, side = 2, off = 85 } }, // the observation tower in the arc of T16-T18
            groundRefl = C(0.15f, 0.17f, 0.12f),
            water = C(0.03f, 0.09f, 0.09f), // (stock ponds: dark green-black in the aerials, not sea teal)
            // downtown Red Hill, seen from the circuit: 18 km to the north-west (true bearing 325 deg), ~1.6 km of towers
            // across, the tallest just over 300 m; its foot hides behind the low ridge 11 km out, like the real view
            cities = new[] { new FarCity { bearing = 325f, km = 18.1f, width = 1.7f, depth = 1.2f, tallest = 305f, ground = 150f, towers = 30, seed = 7 } },
        },
        // Gold Valley: a dusty natural bowl. Sun-bleached yellow-green banks the crowd sits on, some trees on the rim.
        ["goldvalley"] = new EnvDef
        {
            grass = C(0.45f, 0.48f, 0.23f), dry = C(0.58f, 0.53f, 0.30f), soil = C(0.55f, 0.47f, 0.32f), patch = 0.45f, patchScale = 110,
            flatTo = 58, ramp = 80, rough = 7, roughScale = 230, rise = 28, riseDist = 240,
            tree = TreeKind.Broadleaf, tree2 = TreeKind.Scrub, tree2Share = 0.3f, treeMul = 1.5f, treeNear = 50, treeFar = 520, clump = 0.42f,
            leaf = C(0.21f, 0.37f, 0.16f), leaf2 = C(0.33f, 0.40f, 0.20f),
            rings = new[]
            {
                new EnvRing { dist = 500, depth = 200, hMin = 40, hVar = 45, jag = 0.15f, low = C(0.36f, 0.42f, 0.23f), top = C(0.44f, 0.47f, 0.27f), wood = 0.5f },
                new EnvRing { dist = 900, depth = 260, hMin = 70, hVar = 70, jag = 0.2f, low = C(0.42f, 0.47f, 0.36f), top = C(0.50f, 0.53f, 0.44f) },
            },
            groundRefl = C(0.16f, 0.16f, 0.11f),
        },
        // Red Sun: the Vallès plain. Green crop fields and lawns in spring (the SkySat top-down, refs/redsun: green
        // fields, dark pine and holm-oak woods, plane trees along the roads), low hills, a jagged pale massif far to the
        // north-west. (Was a dry ochre / khaki palette with bare soil on every rise and olive scrub: from the air the whole
        // valley read yellow and empty, Adi Dec 14: "keep it green".)
        ["redsun"] = new EnvDef
        {
            // (a natural green with blue in it: the land map takes the palette as it is, and the warm light and the grade crush a
            // low blue, so 0.16 came out neon yellow-green (78, 135, 8) from the air. Measured from the air, High, afternoon, mean
            // of the green land: 0.27 blue 82, 112, 45 (hue 87, still read yellow), this 77, 112, 51 (hue 94: green); 0.34 went
            // teal. The verges near the track (EnvTex.Lawn) keep their own natural ratio either way)
            grass = C(0.25f, 0.40f, 0.31f), dry = C(0.28f, 0.41f, 0.29f), soil = C(0.47f, 0.44f, 0.39f), patch = 0.3f, patchScale = 110,
            rough = 9, roughScale = 240, rise = 14, riseDist = 280,
            // (holm oak and plane trees as the second species, not knee-high scrub: from above the scrub's crossed cards read
            // as black X marks on the ground; same tree count and cards)
            tree = TreeKind.Pine, tree2 = TreeKind.Broadleaf, tree2Share = 0.4f, treeMul = 1.8f, treeNear = 36, treeFar = 480, clump = 0.2f,
            canopy = 8, canopyAt = 64, cover = 0.26f,
            leaf = C(0.15f, 0.30f, 0.16f), leaf2 = C(0.21f, 0.36f, 0.19f), trunk = C(0.42f, 0.30f, 0.22f),
            rings = new[]
            {
                new EnvRing { dist = 500, depth = 200, hMin = 40, hVar = 55, jag = 0.2f, low = C(0.21f, 0.31f, 0.15f), top = C(0.31f, 0.37f, 0.21f) },
                new EnvRing { dist = 900, depth = 280, hMin = 60, hVar = 70, jag = 0.9f, low = C(0.30f, 0.36f, 0.27f), top = C(0.52f, 0.50f, 0.47f), peakDir = 300, peakGain = 260, peakWidth = 28 },
            },
            groundRefl = C(0.14f, 0.16f, 0.11f),
        },
        // Alpine Ring: Styria. Bright alpine meadow, dark spruce woods, and big green mountains closing in on every side.
        ["alpinering"] = new EnvDef
        {
            // (lush summer meadows, a touch brighter: with RealWorld Style.natLand the land takes the lawn's natural ratio, so
            // this sets how bright and green, not how neon; was 0.20 / 0.40 / 0.14 and 0.26 / 0.43 / 0.16)
            grass = C(0.22f, 0.45f, 0.15f), dry = C(0.28f, 0.47f, 0.17f), patch = 0.3f,
            flatTo = 62, ramp = 110, rough = 10, roughScale = 260, rise = 70, riseDist = 300,
            tree = TreeKind.Spruce, tree2 = TreeKind.Broadleaf, tree2Share = 0.2f, treeMul = 1.1f, treeNear = 40, treeFar = 380, clump = 0.4f, treeSize = 1.1f,
            canopy = 14, canopyAt = 70, cover = 0.42f, slopeTrees = 1100, farms = 10,
            // (the satellite photo, refs/alpinering: the spruce woods are near-black blue-green, the broad-leaf patches only a
            // little lighter; was 0.10 / 0.25 / 0.13 and 0.18 / 0.38 / 0.16, a bright camouflage from the air)
            leaf = C(0.10f, 0.21f, 0.13f), leaf2 = C(0.16f, 0.30f, 0.15f),
            rings = new[]
            {
                new EnvRing { dist = 470, depth = 300, hMin = 240, hVar = 230, jag = 0.3f, low = C(0.12f, 0.27f, 0.15f), top = C(0.27f, 0.45f, 0.21f), wood = 1f },
                new EnvRing { dist = 860, depth = 340, hMin = 480, hVar = 380, jag = 0.75f, low = C(0.22f, 0.34f, 0.30f), top = C(0.60f, 0.62f, 0.64f) },
            },
            marks = new[] { new EnvMark { kind = MarkKind.Sculpture, side = 9 } }, // the big steel sculpture in the infield (generic shape)
        },
        // Sand Dunes: North Sea dunes. Pale sand, grey-green marram grass, low scrub and wind-bent pines; the sea behind the dunes.
        ["sanddunes"] = new EnvDef
        {
            // (was grass 0.38 / 0.43 / 0.25, dry and soil khaki sand 0.60 / 0.54 / 0.39 in half the land: from above the
            // dunes read as one yellow plain. The aerial photos, refs/sanddunes: fresh green verges, grey-green dune grass,
            // dark green shrub between, sand only in small blowouts)
            // (clearly green, as Adi wants; RealWorld's natLand keeps it the verges' natural lawn colour, not neon from the air)
            grass = C(0.27f, 0.42f, 0.19f), dry = C(0.30f, 0.43f, 0.21f), soil = C(0.62f, 0.59f, 0.48f), patch = 0.35f, patchScale = 60, soilAt = 14,
            flatTo = 38, ramp = 50, rough = 11, roughScale = 120, ridged = true,
            tree = TreeKind.Scrub, tree2 = TreeKind.Pine, tree2Share = 0.18f, treeMul = 1.6f, treeNear = 22, treeFar = 420, treeSize = 0.8f, clump = 0.25f,
            leaf = C(0.28f, 0.37f, 0.22f), leaf2 = C(0.15f, 0.25f, 0.15f),
            rings = new[] { new EnvRing { dist = 500, depth = 120, hMin = 12, hVar = 14, jag = 0.7f, low = C(0.26f, 0.36f, 0.20f), top = C(0.40f, 0.46f, 0.31f) } },
            seaDir = 285, seaAt = 560,
            marks = new[] { new EnvMark { kind = MarkKind.Blocks, s = 195, side = 8, off = 250 } }, // the seaside town's blocks, south of the circuit
            groundRefl = C(0.16f, 0.19f, 0.13f),
            water = C(0.03f, 0.14f, 0.16f), // (the dune lakes: dark teal under reed and willow banks)
        },
    };
    // any other circuit (the test track): the old green countryside
    static readonly EnvDef Default = new EnvDef
    {
        rings = new[]
        {
            new EnvRing { dist = 620, depth = 140, hMin = 60, hVar = 95, low = C(0.30f, 0.40f, 0.33f), top = C(0.30f, 0.40f, 0.33f) },
            new EnvRing { dist = 980, depth = 140, hMin = 130, hVar = 170, low = C(0.38f, 0.47f, 0.50f), top = C(0.38f, 0.47f, 0.50f) },
        },
    };

    public static EnvDef For(Track t)
    {
        EnvDef e;
        return t != null && t.def != null && t.def.id != null && Table.TryGetValue(t.def.id, out e) ? e : Default;
    }

    // ================================================================ state for the circuit being built
    public static EnvDef Cur = Default;
    // landmark positions (x, ground y, z, height) of the circuit just built, e.g. for cameras and previews
    public static readonly List<Vector4> Landmarks = new List<Vector4>();
    static Track trk;
    static float[] dist; static int fnx, fnz; static float fx0, fz0, fx1, fz1; const float FCell = 12f;
    struct Placed { public EnvMark m; public Vector3 c, T, D; public int i, sg; public float r; }
    static readonly List<Placed> marks = new List<Placed>();
    struct Spot { public float x, z, r; }
    static readonly List<Spot> spots = new List<Spot>(); // ground taken by landmarks and blocks (trees keep out)

    public static void Prepare(Track t)
    {
        trk = t; Cur = For(t); dist = null; spots.Clear(); Landmarks.Clear(); marks.Clear();
        ShotTune();
    }
    // shot builds only (WebGL page URL, DebugShots.Query is null everywhere else): try a circuit's land colours without a
    // rebuild. eg / ed / es / el / el2 = r,g,b (sRGB 0..1) for grass / dry / soil / leaf / leaf2; epatch=, epscale= for
    // patch / patchScale (the aerial Style knobs: RealWorldAerial.ShotTune). Load time, once.
    static void ShotTune()
    {
        var q = DebugShots.Query(); if (q == null) return;
        bool any = false; var e = Cur.Copy();
        any |= TuneCol(q, "eg", ref e.grass); any |= TuneCol(q, "ed", ref e.dry); any |= TuneCol(q, "es", ref e.soil);
        any |= TuneCol(q, "el", ref e.leaf); any |= TuneCol(q, "el2", ref e.leaf2);
        any |= TuneF(q, "epatch", ref e.patch); any |= TuneF(q, "epscale", ref e.patchScale);
        if (any) { Cur = e; Debug.Log("Environment: shot tuning on"); }
    }
    internal static bool TuneF(Dictionary<string, string> q, string k, ref float v)
    {
        if (!q.ContainsKey(k)) return false;
        v = DebugShots.GetF(q, k, v); return true;
    }
    internal static bool TuneCol(Dictionary<string, string> q, string k, ref Color c)
    {
        string s = DebugShots.Get(q, k, ""); if (s.Length == 0) return false;
        var p = s.Split(',');
        if (p.Length != 3) return false;
        float r, g, b; var ci = System.Globalization.CultureInfo.InvariantCulture; var st = System.Globalization.NumberStyles.Float;
        if (!float.TryParse(p[0], st, ci, out r) || !float.TryParse(p[1], st, ci, out g) || !float.TryParse(p[2], st, ci, out b)) return false;
        c = new Color(r, g, b); return true;
    }

    // Distance (m) from every 12 m cell of the rectangle to the nearest road, trackside building or the test pad.
    // Call once Trackside has laid out its buildings, before the terrain mesh is made.
    public static void BuildField(Track t, float x0, float z0, float w, float h)
    {
        fx0 = x0; fz0 = z0; fx1 = x0 + w; fz1 = z0 + h;
        fnx = Mathf.CeilToInt(w / FCell) + 1; fnz = Mathf.CeilToInt(h / FCell) + 1;
        var d = new float[fnx * fnz];
        for (int i = 0; i < d.Length; i++) d[i] = 1e6f;
        for (int i = 0; i < t.N; i++)
        {
            int cx = Mathf.RoundToInt(((float)t.pts[i].x - x0) / FCell), cz = Mathf.RoundToInt(((float)t.pts[i].y - z0) / FCell);
            if (cx >= 0 && cz >= 0 && cx < fnx && cz < fnz) d[cz * fnx + cx] = 0;
        }
        for (int j = 0; j < fnz; j++)
            for (int i = 0; i < fnx; i++)
            {
                float x = x0 + i * FCell, z = z0 + j * FCell;
                if (Trackside.Blocked(x, z, FCell * 0.75f) || WorldBuilder.Pad.Contains(new Vector2(x, z))) d[j * fnx + i] = 0;
            }
        // two-pass chamfer distance transform
        const float A = FCell, B = FCell * 1.4142f;
        for (int j = 0; j < fnz; j++)
            for (int i = 0; i < fnx; i++)
            {
                int k = j * fnx + i; float v = d[k];
                if (i > 0) v = Mathf.Min(v, d[k - 1] + A);
                if (j > 0) { v = Mathf.Min(v, d[k - fnx] + A); if (i > 0) v = Mathf.Min(v, d[k - fnx - 1] + B); if (i < fnx - 1) v = Mathf.Min(v, d[k - fnx + 1] + B); }
                d[k] = v;
            }
        for (int j = fnz - 1; j >= 0; j--)
            for (int i = fnx - 1; i >= 0; i--)
            {
                int k = j * fnx + i; float v = d[k];
                if (i < fnx - 1) v = Mathf.Min(v, d[k + 1] + A);
                if (j < fnz - 1) { v = Mathf.Min(v, d[k + fnx] + A); if (i < fnx - 1) v = Mathf.Min(v, d[k + fnx + 1] + B); if (i > 0) v = Mathf.Min(v, d[k + fnx - 1] + B); }
                d[k] = v;
            }
        dist = d;
        PlaceMarks(t);
    }

    // m to the nearest road or trackside building (0 outside the terrain rectangle)
    public static float Clear(float x, float z)
    {
        if (dist == null) return 0;
        float gx = (x - fx0) / FCell, gz = (z - fz0) / FCell;
        if (gx < 0 || gz < 0 || gx >= fnx - 1 || gz >= fnz - 1) return 0;
        int i = (int)gx, j = (int)gz; float a = gx - i, b = gz - j; int k = j * fnx + i;
        return (dist[k] * (1 - a) + dist[k + 1] * a) * (1 - b) + (dist[k + fnx] * (1 - a) + dist[k + fnx + 1] * a) * b;
    }
    // 0 at the rim of the terrain rectangle .. 1 well inside it (the lift and the colour patches fade out at the rim)
    static float Rim(float x, float z)
    {
        if (dist == null) return 0;
        float e = Mathf.Min(Mathf.Min(x - fx0, fx1 - x), Mathf.Min(z - fz0, fz1 - z));
        return Mathf.SmoothStep(0, 1, e / 110f);
    }

    // ---------------------------------------------------------------- noise
    // Hash, Noise: shared, byte-identical copies in ProcNoise.cs (using static ProcNoise)
    static float Fbm(float x, float y, int s) => (Noise(x, y, s) + 0.5f * Noise(x * 2.03f, y * 2.03f, s + 1) + 0.25f * Noise(x * 4.1f, y * 4.1f, s + 2)) / 1.75f;

    // ================================================================ terrain
    // Extra height of the open land at (x, z), on top of the circuit's own height field. 0 near the road.
    public static float Lift(float x, float z)
    {
        if (dist == null || RealWorld.Active) return 0; // (real terrain: RealWorld.cs)
        var e = Cur; float d = Clear(x, z);
        if (d <= e.flatTo) return 0;
        float f = Mathf.SmoothStep(0, 1, (d - e.flatTo) / e.ramp) * Rim(x, z);
        if (f <= 0) return 0;
        float n = Fbm(x / e.roughScale, z / e.roughScale, 11);
        if (e.ridged) { n = 1f - Mathf.Abs(n * 2f - 1f); n = n * n * 1.6f; }  // dunes: sharp crests, wide hollows
        else n = 0.25f + n;
        float up = e.rise > 0 ? e.rise * Mathf.SmoothStep(0, 1, (d - e.flatTo) / e.riseDist) : 0;
        return f * (e.rough * n + up * (0.75f + 0.5f * Noise(x / 400f, z / 400f, 5)));
    }
    // 0 = open land .. 1 = inside a wood (the raised, tree-top coloured part of the terrain)
    public static float Canopy(float x, float z)
    {
        var e = Cur; if (dist == null || e.canopy <= 0 || RealWorld.Active) return 0;
        float d = Clear(x, z); if (d <= e.canopyAt) return 0;
        float thr = 0.5f + (0.5f - e.cover) * 0.5f;
        float m = Mathf.SmoothStep(0, 1, (Fbm(x / 210f, z / 210f, 91) - thr + 0.05f) / 0.1f) * Mathf.SmoothStep(0, 1, (d - e.canopyAt) / 7f) * Rim(x, z);
        if (m <= 0) return 0;
        // clearings round the landmarks
        for (int k = 0; k < marks.Count; k++) { float dx = x - marks[k].c.x, dz = z - marks[k].c.z, r = marks[k].r + 30f; m *= Mathf.SmoothStep(0, 1, (Mathf.Sqrt(dx * dx + dz * dz) - r) / 14f); }
        return m;
    }
    // the ground itself (landmarks and blocks stand on it), without the tree tops
    public static float GroundY(float x, float z) => RealWorld.Ready ? RealWorld.GroundY(x, z) : WorldBuilder.H(x, z) + Lift(x, z);
    // the terrain mesh: the ground. (The woods used to raise it into a canopy mass, which read as faceted green hills;
    // they are now rows of trees and forest-edge bands of cards, Trees below, over a dark forest floor, GroundTint.)
    public static float Surface(float x, float z, float lift) => lift;

    // colour of the ground at (x, z) relative to the grass texture's own colour (multiplied in after the light bake)
    public static Color GroundTint(float x, float z, float lift)
    {
        var e = Cur; float rim = Rim(x, z);
        float pn = Fbm(x / e.patchScale, z / e.patchScale, 31);
        // spread the noise so the "patch" share is roughly the share of land in the second tone
        float a = Mathf.SmoothStep(0, 1, (pn - (0.5f + (0.5f - e.patch) * 0.45f) + 0.05f) / 0.1f) * rim;
        Color c = Color.Lerp(e.grass, e.dry, a);
        if (e.soilAt > 0)
        {
            float s = Mathf.SmoothStep(0, 1, (lift - e.soilAt * 0.55f) / (e.soilAt * 0.45f)) * (0.55f + 0.45f * Noise(x / 37f, z / 37f, 41));
            c = Color.Lerp(c, e.soil, s);
            if (e.scrub > 0)
            {
                // the rock is not bare everywhere: dark scrub (maquis, pines) in patches, more in the hollows (load time)
                float sn = 0.65f * Noise(x / 45f, z / 45f, 47) + 0.35f * Noise(x / 13f, z / 13f, 49);
                float sc = Mathf.SmoothStep(0, 1, (sn - (1f - e.scrub)) / 0.18f) * s;
                c = Color.Lerp(c, Color.Lerp(e.leaf, e.leaf2, Noise(x / 30f, z / 30f, 53)) * (0.7f + 0.25f * Noise(x / 9f, z / 9f, 57)), sc);
            }
        }
        float cn = Canopy(x, z);
        if (cn > 0)
        {
            // the canopy: stands of the second species in ~70 m patches (lighter broad-leaf among the spruce), and a
            // little less blue than the leaf colour (with the haze on top the old tint read as a grey-green slope).
            // Ground.cginc draws the crowns themselves on it (the terrain's vertex alpha, LightBake)
            float sp = Mathf.SmoothStep(0f, 1f, (Noise(x / 70f, z / 70f, 95) - (1f - Mathf.Min(0.9f, e.tree2Share * 2f))) / 0.15f);
            var lf = Color.Lerp(e.leaf, e.leaf2, sp) * ((0.40f + 0.2f * Noise(x / 15f, z / 15f, 97) + 0.12f * Hash(Mathf.RoundToInt(x), Mathf.RoundToInt(z), 98)) * EnvTex.ForestDark);
            lf.b *= 0.85f;
            c = Color.Lerp(c, lf, Mathf.Clamp01(cn * 5f));
        }
        float k = 0.93f + 0.14f * Noise(x / 23f, z / 23f, 43); // mottling
        return new Color(c.r / e.grass.r * k, c.g / e.grass.g * k, c.b / e.grass.b * k, 1f);
    }

    // ================================================================ mesh helpers
    class Buf
    {
        public List<Vector3> v = new List<Vector3>(); public List<Vector2> uv = new List<Vector2>();
        public List<int> tri = new List<int>(); public List<Color> col = new List<Color>();
    }
    // flat quad seen from the side "outward" points to; colour c0 on p0, p1 (the foot) and c1 on p2, p3 (the top)
    static void Quad(Buf b, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 outward, Color c0, Color c1, float uu = 0, float vv = 0)
    {
        Vector2 u0 = new Vector2(0, 0), u1 = new Vector2(uu, 0), u2 = new Vector2(uu, vv), u3 = new Vector2(0, vv);
        Color k0 = c0, k1 = c0, k2 = c1, k3 = c1;
        if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), outward) < 0)
        {
            var tp = p1; p1 = p3; p3 = tp; var tu = u1; u1 = u3; u3 = tu; var tc = k1; k1 = k3; k3 = tc;
        }
        int i = b.v.Count;
        b.v.Add(p0); b.v.Add(p1); b.v.Add(p2); b.v.Add(p3);
        b.uv.Add(u0); b.uv.Add(u1); b.uv.Add(u2); b.uv.Add(u3);
        b.col.Add(k0); b.col.Add(k1); b.col.Add(k2); b.col.Add(k3);
        b.tri.Add(i); b.tri.Add(i + 1); b.tri.Add(i + 2); b.tri.Add(i); b.tri.Add(i + 2); b.tri.Add(i + 3);
    }
    static void Quad(Buf b, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 outward, Color c) => Quad(b, p0, p1, p2, p3, outward, c, c);
    // seen from both sides (thin things: rims, ribbons, palm fronds)
    static void Quad2(Buf b, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Color c)
    {
        var n = Vector3.Cross(p1 - p0, p2 - p0);
        Quad(b, p0, p1, p2, p3, n, c); Quad(b, p0, p1, p2, p3, -n, c);
    }
    static void Tri(Buf b, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 outward, Color c)
    {
        if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), outward) < 0) { var tp = p1; p1 = p2; p2 = tp; }
        int i = b.v.Count;
        b.v.Add(p0); b.v.Add(p1); b.v.Add(p2);
        for (int k = 0; k < 3; k++) { b.uv.Add(Vector2.zero); b.col.Add(c); }
        b.tri.Add(i); b.tri.Add(i + 1); b.tri.Add(i + 2);
    }
    // box round centre c with half-sizes ex, ey, ez along the unit axes ax, ay, az (no bottom face)
    static void Box(Buf b, Vector3 c, Vector3 ax, Vector3 ay, Vector3 az, float ex, float ey, float ez, Color col, bool bottom = false)
    {
        Vector3 x = ax * ex, y = ay * ey, z = az * ez;
        Quad(b, c + x - y - z, c + x - y + z, c + x + y + z, c + x + y - z, ax, col);
        Quad(b, c - x - y - z, c - x - y + z, c - x + y + z, c - x + y - z, -ax, col);
        Quad(b, c + z - y - x, c + z - y + x, c + z + y + x, c + z + y - x, az, col);
        Quad(b, c - z - y - x, c - z - y + x, c - z + y + x, c - z + y - x, -az, col);
        Quad(b, c + y - x - z, c + y + x - z, c + y + x + z, c + y - x + z, ay, col);
        if (bottom) Quad(b, c - y - x - z, c - y + x - z, c - y + x + z, c - y - x + z, -ay, col);
    }
    // four-sided pyramid roof on a w x d base
    static void Pyramid(Buf b, Vector3 c, Vector3 ax, Vector3 az, float ex, float ez, float h, Color col)
    {
        Vector3 x = ax * ex, z = az * ez, tip = c + Vector3.up * h;
        Tri(b, c - x - z, c + x - z, tip, -az + Vector3.up, col); Tri(b, c + x - z, c + x + z, tip, ax + Vector3.up, col);
        Tri(b, c + x + z, c - x + z, tip, az + Vector3.up, col); Tri(b, c - x + z, c - x - z, tip, -ax + Vector3.up, col);
    }
    static GameObject Emit(string name, Buf b, Material m, Transform root)
    {
        if (b.tri.Count == 0) return null;
        var go = WorldBuilder.MeshObj(name, b.v, b.uv, b.tri, m, false);
        go.transform.SetParent(root, false);
        BakeTint.Add(go.GetComponent<MeshFilter>().sharedMesh, b.col.ToArray());
        return go;
    }
    static Vector3 Dir(float bearingDeg) { float a = bearingDeg * Mathf.Deg2Rad; return new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)); }

    // ================================================================ backdrop: rings of distant land, and the sea
    // wooded rings: a dark spruce / mixed canopy as a linear multiplier of the baked light (~1.6-2 on these faces, so
    // ~sRGB 55,90,55 on screen before the fog), and the canopy texture's tile in metres (EnvTex.FarWood)
    static readonly Color ForestLow = new Color(0.020f, 0.055f, 0.018f), ForestTop = new Color(0.027f, 0.062f, 0.026f);
    const float FarWoodTile = 96f;

    // ================================================================ tree cards, shared with RealWorld.cs
    // the tree material: Foliage.shader on the atlas, with the sun's direction for the back-light (off at night)
    // the light through the leaves looking into the sun (Foliage.cginc Shade): colour x rgb, strength w, and the share of it
    // on the clumps' outlines. Adi, Dec 19: the crowns' edges lit up pale yellow-green against the sun, "not realistic"
    // (was (1.2, 1.4, 0.5, 0.9) and 1.4: now a third of the rim glow, a little less yellow). Shots: trans=r,g,b,w transrim=
    public static Vector4 TransCol = new Vector4(1.0f, 1.15f, 0.45f, 0.9f);
    public static float TransRim = 0.45f;

    // One card: its corners foot-left, foot-right, top-right, top-left carry normals bent out to the card's sides and up
    // (the bake then lights the sun side of the crown and shades the far side and the foot), uv2 = (sway weight, phase)
    // for Foliage.shader. Drawn as its trimmed outline (EnvTex.Outline: the hexagon round everything the alpha test keeps; a fan of
    // EnvTex.OutlineVerts vertices, CardVerts per card in the "Trees" meshes) on the plane of the full card: foot corners
    // foot -/+ half, height h, the cell's rows vFrom .. 1. Texture, sway weight and tint at each outline point are those
    // of the full quad there, so the picture is the same; only the empty texels round the tree are no longer drawn.
    // The normals are the quad's corner normals blended bilinearly and NOT normalised (LightBake.BakeCards recovers
    // the four corners from them and bakes the light as on the quad).
    public const int CardVerts = EnvTex.OutlineVerts;
    // per-tree colour relative to the colour painted in the card: the species' leaf colour, then a shade and one of
    // a few hue families (as in a real park: olive, yellow-green, dark green next to each other)
    // FixedTintRef (RealWorld.Build, circuits with mapped woods): against a fixed reference instead of the card's painted
    // mean (CardLeaf), the look every review of those trees was made with: their cards used to be made before the atlas
    // existed, so on a session's first load CardLeaf was still empty and this fallback was used (later loads came out
    // ~0.7 stop brighter). The atlas is now made first (the trimmed outlines need it); the colours stay as reviewed.
    public static bool FixedTintRef;
}
