// RealWorldStyle.cs — the per-circuit Style of the real land (buildings, colours, tree knobs). Part of RealWorld (partial class), moved out of RealWorld.cs as it was: no code changed (structure step 2, Docs/STRUCTURE.md).
using System.Collections.Generic;
using FormulaSim;
using UnityEngine;

public static partial class RealWorld
{
    // ================================================================ circuit styles (buildings)
    sealed class Style
    {
        public Color[] walls = { C(0.93f, 0.88f, 0.78f), C(0.88f, 0.84f, 0.76f), C(0.95f, 0.93f, 0.88f), C(0.84f, 0.78f, 0.68f), C(0.90f, 0.80f, 0.66f) };
        public Color[] brick = { C(1f, 1f, 1f), C(0.92f, 0.88f, 0.86f), C(1.04f, 0.96f, 0.92f), C(0.84f, 0.8f, 0.78f) };
        public Color[] tiles = { C(0.55f, 0.30f, 0.22f), C(0.48f, 0.27f, 0.20f), C(0.36f, 0.33f, 0.32f) };
        public Color flat = C(0.58f, 0.57f, 0.55f);
        public Color[] flats;          // several flat-roof finishes instead of one (Marina from above: one cream lid on every block)
        public int house = 1;          // homes: 0 mostly shutters (persiane), 1 more roller blinds
        public float brickShare;       // share of houses in brick
        public float pitched = 0.55f;  // share of houses without roof data that get a pitched roof
        public bool clean;             // a clean, freshly painted city (Marina): offices pastel / white too, data colours muted
        public bool modern;            // no Italian shutters, blinds or stone palazzi (Japan, Texas): plain windows, modern civic blocks
        public float tallShare;        // share of mid-size buildings without height data that are 2-4x as tall (mid-rise blocks)
        public bool urban;             // a dense city (Marina): the unmapped ground between its buildings is paving, not grass
        public bool paleLots;          // car parks are pale gravel and concrete with grass between the lanes (Texas), not dark asphalt
        public bool paleLanes;         // service and residential roads are pale concrete / caliche (Texas), not dark asphalt
        public float openTrees = 1f;   // share of the lone trees on open grass past 300 m from the track (the tree budget goes to the woods instead)
        public float bandShare = 1f, farShare = 1f; // share of the forest-edge band / far tree-line caps (many small woods: triangles as before)
        public float treeShare = 1f;   // share of the tree budget (many woods near the lap pull the trees in: triangles as before)
        public float woodsTrees = 1f;  // share of the woods' 3D trees (edge rows, young trees in gaps, trees out in front); the canopy colour stays
        public int woodsCards;         // > 0: the woods' own trees (edge rows, young trees, trees out in front) drawn with at most this many crossed cards
        public float woodsDeep = 1f;   // share of the woods' trees behind their first 12 m (mostly hidden behind the edge rows and bands from the track)
        public bool dunes;             // coastal dunes (Sand Dunes): the 30 m height data smooths them away; ridges put back, marram grass
        // the look from the air (RealWorldAerial.cs; colour map only, nothing more drawn)
        public bool roofPrints;        // every map building printed into the colour map as its roof (the towns past the drawn budget / LOD)
        public bool gardens;           // residential land: gardens, garden trees and paved yards; industrial land: asphalt yards
        public Color[] fields;         // farmland colours (null: the default mix, with ripe wheat and ploughed soil)
        public float woods;            // > 0: the deep woods a dark, crown-textured canopy (this much of the leaf colour)
        public float floorCrowns = 0.5f; // with woods: share of the canopy over the forest floor among the planted edge trees
        public bool natLand;           // the land's grass and dry patches in the verges' natural lawn colour (EnvTex.GroundMean), not the raw palette green
        public float tram;             // > 0: crisp tramlines every 24 m (this much darker) and a headland round each field (0: the soft 16 m lines)
        public float hedges;           // > 0: hedgerows on the field / pasture / lane edges past the circuit, trees on them with their shadows (0..1 density)
        public float mow;              // > 0: the lawns near the track mown in stripes along it (brightness +-)
        public bool pasture;           // grass fields away from the circuit each in its own tone (lush, grazed, hay)
        public bool paintCars;         // the race-day car parks full to the fog: CarParks' rows painted under and past its 3D cars; huge lots are grass fields
        public bool lawnRes;           // the circuit's own grounds tagged residential (Airfield, Greenwood) are mown lawn, not gardens or grey-green
        public float copses;           // > 0, with lawnRes: the grounds' own trees gather in copses with open grass between (0..1 the pull; 0: where they were planted, spread evenly)
        public float copseFence;       // with copses: 0..1 of the copses stand as belts just behind the trackside band and take the trees from further out
        public bool paddies;           // rice paddies (Japan): farmland as small plots in Style.fields' greens, grass levees and farm tracks
        public bool scrub;             // the map's bare / rock land (kind 9) is overgrown scrub and young wood (Japan), not grey-beige rock
        public bool printShade;        // with roofPrints: the houses' soft shadows on the ground away from the sun (the town reads 3D from above)
        public float yards;            // with roofPrints + gardens: this much of the lawn between close houses is lanes and paved yards (Japan)
        public bool crownSun;          // the painted crowns (woods, garden trees, scrub) lit on the sun's side and shaded away from it
        public Color meadow, meadowDry; // alpha > 0: the land colour map's grass / dry instead of EnvDef's (Greenwood; the verges keep EnvDef's)
        public float pastureFrom = 250f; // with pasture: the tones fade in over 200 m from this far off the track (Alpine Ring: past the verge)
        public float pastureMix = 1f;    // with pasture: how strong the tones are (1: Airfield's; Alpine Ring's Styrian hay meadows 2)
        public float treeDiscs;        // 0..1: a dark crown under every tree planted near the track and under the hedges / copses (treetops from above)
        public float stands;           // with woods: the canopy as a patchwork of plantation stands (Greenwood 1; RealWorldAerial.Crowns)
        public float bushes = 1f;      // share of Outfield's lone bushes (Greenwood 0.3: from above each read as a black X in the meadows)
        public float resTrees;         // > 0: card trees per cell on residential-tagged land within 400 m of the track (default 0.16; Red Sun's
                                       // grounds are the land cover's "urban" polygon: its pines along the inner roads and on the infield hills)
    }
    static Color C(float r, float g, float b) => new Color(r, g, b);

    static Style StyleFor(string id, EnvDef e)
    {
        var s = new Style();
        switch (id)
        {
            case "marina":
                // the Riviera's clean pastel stucco (reference photos of Marina / the harbour town): white, cream, butter
                // yellow, apricot, salmon, rose, terracotta, ochre. Measured in game (s=900 chase): the afternoon light takes
                // ~18 % off the blue, so the first pastels (0.82-0.93 blue) all landed on the same khaki (188,170,130). Now
                // brighter (the tint may pass 1: the plaster texel is ~0.89, so 1.08 makes it a clean white) and with the
                // hues further apart, so neighbours read as different paint, not one dirty beige
                s.walls = new[] { C(1.08f, 1.07f, 1.05f), C(1.07f, 1.02f, 0.90f), C(1.06f, 0.93f, 0.58f), C(1.06f, 0.82f, 0.62f),
                                  C(1.03f, 0.70f, 0.60f), C(1.02f, 0.78f, 0.78f), C(0.94f, 0.56f, 0.38f), C(1.00f, 0.79f, 0.44f),
                                  C(1.05f, 1.03f, 0.98f), C(0.98f, 0.66f, 0.48f), C(1.06f, 0.97f, 0.80f), C(0.92f, 0.94f, 0.92f) };
                s.house = 0; s.pitched = 0.45f; s.clean = true; s.urban = true;
                s.tiles = new[] { C(0.78f, 0.40f, 0.26f), C(0.70f, 0.38f, 0.27f), C(0.80f, 0.50f, 0.34f) }; s.flat = C(0.82f, 0.79f, 0.74f);
                // Riviera roofs from above: pale concrete and gravel, terracotta-tiled terraces, grey and charcoal membranes,
                // a few planted roof terraces
                // (the aerial photos, refs/marina: about half the roofs read terracotta / salmon from above)
                s.flats = new[] { C(0.80f, 0.78f, 0.75f), C(0.82f, 0.75f, 0.64f), C(0.76f, 0.44f, 0.30f), C(0.60f, 0.60f, 0.60f),
                                  C(0.42f, 0.42f, 0.44f), C(0.70f, 0.40f, 0.28f), C(0.50f, 0.55f, 0.42f), C(0.80f, 0.52f, 0.38f),
                                  C(0.72f, 0.48f, 0.36f), C(0.74f, 0.73f, 0.72f) }; break;
            case "sanddunes":
                s.walls = new[] { C(0.95f, 0.95f, 0.93f), C(0.90f, 0.88f, 0.84f), C(0.82f, 0.80f, 0.76f), C(0.92f, 0.90f, 0.86f) };
                s.house = 1; s.brickShare = 0.75f; s.pitched = 0.8f; s.dunes = true;
                // Dutch roofs from above (refs/sanddunes, the town behind the circuit): orange-red and brown clay tiles,
                // anthracite glazed tiles; the flats and holiday blocks grey gravel, dark bitumen, a few green sedum roofs
                // (was three dark browns: the town read as one dark brown mass)
                s.tiles = new[] { C(0.58f, 0.28f, 0.19f), C(0.26f, 0.25f, 0.26f), C(0.44f, 0.25f, 0.19f), C(0.66f, 0.34f, 0.22f), C(0.32f, 0.22f, 0.19f) };
                s.flat = C(0.58f, 0.57f, 0.55f);
                s.flats = new[] { C(0.60f, 0.59f, 0.57f), C(0.70f, 0.68f, 0.64f), C(0.36f, 0.37f, 0.39f), C(0.48f, 0.47f, 0.46f),
                                  C(0.44f, 0.50f, 0.34f), C(0.80f, 0.80f, 0.78f), C(0.52f, 0.49f, 0.45f) };
                // from the air (RealWorldAerial.cs): the town's roofs past the drawn budget and LOD, its gardens, the pine woods
                // a dark canopy with crowns under the planted trees, the polder and bulb fields green (Adi: no yellow land)
                s.roofPrints = true; s.gardens = true; s.woods = 0.6f; s.floorCrowns = 0.9f; s.natLand = true;
                // shadows along the load's sun (trees/aerial/SHADOWS.md): the painted crowns lit / shaded, the roof prints'
                // shadows instead of a dark ring all round, as Parkside and Thunder Hills (the drawn trees and buildings: LandShadowPrint)
                s.crownSun = true; s.printShade = true;
                s.fields = new[] { C(0.27f, 0.41f, 0.17f), C(0.24f, 0.38f, 0.16f), C(0.30f, 0.43f, 0.20f), C(0.26f, 0.39f, 0.19f), C(0.22f, 0.36f, 0.15f) }; break;
            case "airfield":
                s.walls = new[] { C(0.92f, 0.89f, 0.82f), C(0.85f, 0.82f, 0.76f), C(0.95f, 0.94f, 0.90f), C(0.90f, 0.84f, 0.72f) };
                // Northamptonshire from above (refs/airfield): red clay and brown tile, dark slate, a few grey concrete tiles;
                // the sheds and team factories: white, light grey and blue-grey metal and pale membrane roofs, not one grey lid
                s.brickShare = 0.65f; s.pitched = 0.85f; s.tiles = new[] { C(0.52f, 0.27f, 0.19f), C(0.30f, 0.29f, 0.30f), C(0.44f, 0.29f, 0.23f), C(0.58f, 0.33f, 0.24f), C(0.40f, 0.38f, 0.37f) };
                s.flats = new[] { C(0.86f, 0.86f, 0.85f), C(0.74f, 0.75f, 0.77f), C(0.56f, 0.60f, 0.66f), C(0.92f, 0.92f, 0.90f), C(0.46f, 0.47f, 0.49f), C(0.66f, 0.64f, 0.60f) };
                // from the air (RealWorldAerial.cs): July farmland kept green (Adi): young wheat, barley, beans, grazed grass,
                // oilseed's blue-green, one paler ripening crop; hedgerows with oaks, mown circuit lawns, full car parks,
                // the villages' roofs and gardens past the drawn budget, dark woods
                s.fields = new[] { C(0.34f, 0.47f, 0.19f), C(0.40f, 0.50f, 0.22f), C(0.25f, 0.38f, 0.15f), C(0.30f, 0.44f, 0.18f), C(0.29f, 0.40f, 0.21f),
                                   C(0.36f, 0.49f, 0.17f), C(0.46f, 0.50f, 0.26f), C(0.27f, 0.42f, 0.16f) };
                s.tram = 0.14f; s.hedges = 1f; s.mow = 0.06f; s.pasture = true; s.paintCars = true; s.lawnRes = true;
                s.roofPrints = true; s.gardens = true; s.woods = 0.6f; s.natLand = true; s.crownSun = true;
                // the grounds' trees and lone bushes in copses with open grass between, as on the old airfield (Adi, Dec 15;
                // the same trees and meshes, 50 m from the wall untouched: the race's draw calls and triangles are main's)
                s.copses = 1f;
                // (the land's own summer green and a green "dry" tone, colour map only: EnvDef's khaki dry patches (0.47 / 0.48 /
                // 0.25) stay for the verges, so their baked tint, RibbonLod's kept rows and the race's draw calls are main's)
                s.meadow = C(0.27f, 0.43f, 0.17f); s.meadowDry = C(0.35f, 0.44f, 0.20f); break;
            case "greenwood":
                s.walls = new[] { C(0.93f, 0.92f, 0.89f), C(0.80f, 0.78f, 0.74f), C(0.88f, 0.85f, 0.78f), C(0.72f, 0.70f, 0.67f) };
                s.brickShare = 0.2f; s.pitched = 0.9f; s.tiles = new[] { C(0.25f, 0.26f, 0.29f), C(0.30f, 0.30f, 0.32f), C(0.22f, 0.22f, 0.24f) };
                // Ardennes flat roofs: grey gravel and membranes, dark zinc, the odd white hall (the paddock, Greenwood)
                s.flats = new[] { C(0.62f, 0.62f, 0.61f), C(0.48f, 0.49f, 0.51f), C(0.36f, 0.37f, 0.39f), C(0.78f, 0.78f, 0.77f), C(0.55f, 0.54f, 0.52f) };
                // from the air (RealWorldAerial.cs; refs/greenwood SkySat): spruce plantations in stands right up to the meadows
                // (no brown rims), meadows each in their own green with hedges, the circuit's grounds mown lawn, the villages'
                // slate roofs and gardens past the drawn budget, race-day car parks full; few lone bushes (black X from above).
                // meadow: a fresh, clearly green pasture in the colour map (it read neon, 45 / 97 / 18, now ~60 / 102 / 47; natLand's
                // natural lawn read olive, 68 / 89 / 40), EnvDef's grass left as it was, so the verges and the race stay exact
                s.woods = 0.85f; s.floorCrowns = 1f; s.stands = 1f; s.meadow = C(0.18f, 0.33f, 0.22f); s.meadowDry = C(0.21f, 0.35f, 0.20f);
                s.crownSun = true; // (Adi: every tree's light and shadow along the sun; the 3D trees' and buildings' shadows: LandShadowPrint)
                s.pasture = true; s.mow = 0.04f; s.hedges = 1f; s.lawnRes = true; s.paintCars = true;
                s.roofPrints = true; s.gardens = true; s.bushes = 0.3f;
                s.fields = new[] { C(0.30f, 0.43f, 0.20f), C(0.25f, 0.39f, 0.17f), C(0.33f, 0.45f, 0.22f), C(0.27f, 0.41f, 0.19f) }; break;
            case "parkside":
                // Lombardy: cream, ochre, Milan yellow, salmon, faded brick red, white and grey plaster; terracotta coppi
                s.walls = new[] { C(0.95f, 0.88f, 0.70f), C(0.93f, 0.74f, 0.44f), C(0.96f, 0.86f, 0.56f), C(0.90f, 0.63f, 0.49f), C(0.80f, 0.50f, 0.36f),
                                  C(0.90f, 0.89f, 0.85f), C(0.88f, 0.80f, 0.66f), C(0.95f, 0.93f, 0.88f), C(0.92f, 0.80f, 0.60f) };
                s.house = 0; s.brickShare = 0.08f; s.pitched = 0.6f;
                // (the satellite photo, refs/parkside: deep orange-red coppi, not peach; flat roofs grey gravel and membranes, a
                // few tiled terraces, not one pale lid)
                s.tiles = new[] { C(0.76f, 0.33f, 0.19f), C(0.70f, 0.33f, 0.20f), C(0.66f, 0.37f, 0.25f), C(0.58f, 0.34f, 0.26f) };
                s.flats = new[] { C(0.62f, 0.61f, 0.58f), C(0.52f, 0.52f, 0.52f), C(0.70f, 0.69f, 0.66f), C(0.44f, 0.44f, 0.46f),
                                  C(0.74f, 0.42f, 0.28f), C(0.58f, 0.56f, 0.52f) };
                // from the air (RealWorldAerial.cs): the towns' roofs past the drawn budget, gardens between them, spring
                // crops in every shade of green (Adi: no yellow or khaki land), the park's woods a dark canopy
                s.roofPrints = true; s.gardens = true; s.woods = 0.6f; s.natLand = true;
                s.crownSun = true; s.printShade = true; // (Adi Dec 15: every building's and tree's shadow along the sun)
                // (no bare soil: the one ploughed brown in ten landed on the biggest fields and read as a brown desert)
                s.fields = new[] { C(0.27f, 0.41f, 0.16f), C(0.21f, 0.35f, 0.13f), C(0.30f, 0.42f, 0.19f), C(0.24f, 0.37f, 0.16f), C(0.32f, 0.43f, 0.20f),
                                   C(0.25f, 0.38f, 0.19f), C(0.23f, 0.39f, 0.14f), C(0.29f, 0.40f, 0.17f), C(0.20f, 0.33f, 0.15f), C(0.26f, 0.36f, 0.20f) }; break;
            case "thunderhills":
                // Thunder Hills city from the air (GSI aerial photos round the circuit, refs/thunderhills): white, pale grey and beige
                // siding under dark kawara tiles (charcoal, blue-grey, silver), brown and blue metal; factory and shop
                // lids pale grey, white, light blue-grey and green
                s.walls = new[] { C(0.95f, 0.95f, 0.93f), C(0.90f, 0.89f, 0.86f), C(0.84f, 0.83f, 0.80f), C(0.91f, 0.86f, 0.77f),
                                  C(0.80f, 0.75f, 0.67f), C(0.84f, 0.86f, 0.88f) };
                s.pitched = 0.75f;
                s.tiles = new[] { C(0.24f, 0.26f, 0.30f), C(0.31f, 0.33f, 0.37f), C(0.44f, 0.45f, 0.48f), C(0.38f, 0.28f, 0.22f),
                                  C(0.21f, 0.30f, 0.43f), C(0.19f, 0.20f, 0.22f), C(0.29f, 0.36f, 0.33f) };
                s.flats = new[] { C(0.72f, 0.72f, 0.70f), C(0.62f, 0.63f, 0.62f), C(0.82f, 0.82f, 0.80f), C(0.56f, 0.61f, 0.64f),
                                  C(0.58f, 0.66f, 0.61f), C(0.67f, 0.65f, 0.61f) };
                s.modern = true; s.tallShare = 0.2f;
                // from the air (RealWorldAerial.cs): the town all round the circuit (19.7 km2 of residential land, 9,700
                // houses in the map, 4,500 drawn on High) as roof prints and gardens; the farmland rice paddies, green in
                // summer (Adi: no yellow or khaki land); the map's "bare" scraps scrub and young wood; the woods a canopy
                s.roofPrints = true; s.printShade = true; s.gardens = true; s.yards = 0.8f; s.paddies = true; s.scrub = true; s.woods = 0.6f; s.crownSun = true;
                s.fields = new[] { C(0.33f, 0.49f, 0.17f), C(0.30f, 0.46f, 0.16f), C(0.27f, 0.44f, 0.15f), C(0.25f, 0.42f, 0.15f),
                                   C(0.22f, 0.39f, 0.14f), C(0.29f, 0.45f, 0.17f), C(0.24f, 0.41f, 0.15f), C(0.30f, 0.37f, 0.20f) }; break;
            case "redhill":
                s.walls = new[] { C(0.88f, 0.84f, 0.76f), C(0.80f, 0.78f, 0.74f), C(0.92f, 0.90f, 0.86f), C(0.76f, 0.70f, 0.62f) };
                s.brickShare = 0.15f; s.pitched = 0.8f; s.tiles = new[] { C(0.30f, 0.29f, 0.28f), C(0.40f, 0.36f, 0.32f), C(0.34f, 0.30f, 0.27f) };
                s.modern = true; s.tallShare = 0.05f;
                // (the NAIP aerials: the event car parks are pale gravel lanes with grass between, the circuit's roads pale
                // concrete; the pastures open, the trees in the creek woods, not spread evenly like a savanna)
                // (traced woods: ~2.7x the wood edges of the map's own; the band / far-line caps scaled so the triangles stay
                // as before; from the air (RealWorldAerial.cs) the woods' floor a crown canopy, not leaf litter, so they read as
                // woods without more trees; the land in the verges' natural green, not neon; the suburbs' roofs and gardens)
                s.paleLots = true; s.paleLanes = true; s.openTrees = 0.3f; s.bandShare = 0.2f; s.farShare = 0.7f;
                s.woods = 1.0f; s.floorCrowns = 0.85f; s.natLand = true; s.roofPrints = true; s.gardens = true;
                // (the circuit's grounds are tagged residential: mown lawn from the air, their trees as before; the traced woods
                // pulled the tree budget in towards the lap (+15 % foliage triangles), so 0.15 of their 3D trees: the canopy
                // colour carries them from the air; the painted crowns lit from the load's sun like every shadow)
                s.lawnRes = true; s.woodsTrees = 0.15f; s.crownSun = true; break;
            case "goldvalley":
                s.walls = new[] { C(0.94f, 0.88f, 0.70f), C(0.92f, 0.92f, 0.88f), C(0.88f, 0.80f, 0.70f), C(0.90f, 0.86f, 0.78f) };
                s.pitched = 0.85f; s.tiles = new[] { C(0.58f, 0.30f, 0.22f), C(0.50f, 0.28f, 0.22f), C(0.36f, 0.34f, 0.33f) }; break;
            case "redsun":
                s.walls = new[] { C(0.95f, 0.92f, 0.85f), C(0.92f, 0.84f, 0.70f), C(0.88f, 0.80f, 0.68f), C(0.96f, 0.95f, 0.92f) };
                s.house = 0; s.pitched = 0.45f; s.tiles = new[] { C(0.66f, 0.38f, 0.26f), C(0.60f, 0.34f, 0.24f), C(0.70f, 0.45f, 0.32f) };
                // the Vallès industrial estates from above (SkySat, refs/redsun): white and pale grey sandwich panel,
                // mid and dark grey membrane, blue-grey and green-grey sheet, a few beige and brown fibre-cement roofs, and
                // the towns' light terrats; one cream lid on every warehouse read as a sheet of identical white boxes
                s.flats = new[] { C(0.86f, 0.86f, 0.85f), C(0.74f, 0.75f, 0.76f), C(0.60f, 0.61f, 0.62f), C(0.47f, 0.52f, 0.57f),
                                  C(0.40f, 0.41f, 0.43f), C(0.80f, 0.76f, 0.68f), C(0.60f, 0.65f, 0.62f), C(0.62f, 0.50f, 0.42f),
                                  C(0.82f, 0.82f, 0.80f), C(0.68f, 0.69f, 0.70f) };
                // from the air (RealWorldAerial.cs): the Vallès in spring, every field a shade of green (young wheat and
                // barley, alfalfa, fallow grass) and one ploughed red-brown, never ripe straw (Adi: no yellow or khaki land);
                // the circuit grounds (the land cover's "urban" background, polygon 0) mown lawn, industrial yards as asphalt, the
                // pine and holm-oak woods a dark canopy, field-edge tree lines, race-day car parks
                // (measured from the air, High, afternoon: a field's blue below ~0.2 comes out at 0-15 on the screen, neon
                // yellow-green; these land between 58, 98, 48 and 112, 138, 62, the ploughed one 118, 88, 62)
                s.fields = new[] { C(0.28f, 0.415f, 0.255f), C(0.26f, 0.39f, 0.245f), C(0.33f, 0.45f, 0.27f), C(0.23f, 0.345f, 0.25f), C(0.31f, 0.43f, 0.25f),
                                   C(0.355f, 0.46f, 0.285f), C(0.27f, 0.395f, 0.275f), C(0.30f, 0.40f, 0.26f), C(0.25f, 0.37f, 0.23f), C(0.32f, 0.44f, 0.26f),
                                   C(0.37f, 0.315f, 0.285f) };
                // treetops from above (every planted pine and oak a dark crown on the ground: the circuit grounds read as wooded,
                // not bare lawn with X marks), the woods a dark green canopy over a green floor (0.6 / 0.5 read as brown smudges);
                // resTrees 0.22: pines on the grounds, same tree budget (0.20 and 0.25 tipped one more draw call on Medium,
                // a tree block's bounds; 0.22: main's draw calls or fewer on Low / Medium / High at five spots)
                s.tram = 0.1f; s.hedges = 0.5f; s.mow = 0.05f; s.pasture = true; s.paintCars = true; s.lawnRes = true;
                // roof prints only on Low / Medium (the towns past their smaller building budget and reach): on High and Ultra all
                // 3,110 map buildings are drawn, so the prints changed nothing on the screen and added ~15 MB to the load's peak
                s.roofPrints = s.printShade = WorldBuilder.Gfx <= 2;
                s.gardens = true; s.woods = 0.8f; s.floorCrowns = 1f; s.treeDiscs = 1f; s.resTrees = 0.22f;
                s.crownSun = true; break; // (the woods, the treetops and the prints lit / shaded along the load's sun: SHADOWS.md)
            case "alpinering":
                s.walls = new[] { C(0.95f, 0.94f, 0.91f), C(0.92f, 0.88f, 0.80f), C(0.86f, 0.84f, 0.80f) };
                s.pitched = 0.95f; s.tiles = new[] { C(0.42f, 0.24f, 0.20f), C(0.30f, 0.30f, 0.32f), C(0.50f, 0.32f, 0.24f) };
                // from the air (RealWorldAerial.cs; refs/alpinering satellite): Styrian meadows in a patchwork of greens, not
                // one neon sheet; dark spruce crowns over the woods and under every tree; the villages' roofs and gardens;
                // the valley's fields green (maize, ley, young cereal), one in ten ploughed
                s.natLand = true; s.pasture = true; s.pastureFrom = 40f; s.pastureMix = 2f; s.treeDiscs = 1f; s.woods = 0.8f; s.floorCrowns = 1f;
                s.gardens = true; s.roofPrints = true; s.printShade = true; s.crownSun = true; // (lit sides and shadows along the load's sun: SHADOWS.md)
                s.fields = new[] { C(0.31f, 0.39f, 0.24f), C(0.27f, 0.36f, 0.21f), C(0.35f, 0.42f, 0.26f), C(0.25f, 0.33f, 0.19f), C(0.34f, 0.40f, 0.23f),
                                   C(0.29f, 0.38f, 0.24f), C(0.38f, 0.42f, 0.26f), C(0.30f, 0.37f, 0.22f), C(0.36f, 0.32f, 0.25f) }; break;
        }
        // the 8 own-layout circuits' woods by the track (Tools/RealWorld/fill.py): 2 crossed cards a woods tree, the same
        // look, ~20 % less leaf overdraw and fewer triangles than 3 (Dec 17 measurements)
        if (id == "greenwood" || id == "parkside" || id == "airfield" || id == "thunderhills" || id == "redhill" || id == "goldvalley" || id == "redsun" || id == "alpinering") s.woodsCards = 2;
        return s;
    }
}
