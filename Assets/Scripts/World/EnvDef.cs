// EnvDef.cs — the data types of a circuit's surroundings: EnvDef with its rings of far land, landmarks and far city. Moved out of Environment.cs as it was: no code changed (structure step 2, Docs/STRUCTURE.md).
using System.Collections.Generic;
using FormulaSim;
using UnityEngine;
using static ProcNoise;

public enum TreeKind { None, Spruce, Broadleaf, Pine, Palm, Scrub }
public enum MarkKind { Tower, Wheel, Wing, Sculpture, Casino, Hotel, Bridge, Blocks }

// one ring of the distant backdrop, seen from inside
public class EnvRing
{
    public float dist, depth = 160, hMin, hVar, jag;   // m beyond the circuit's half-size; crest height = hMin + 0..hVar
    public Color low, top;                             // colour at the foot and at the highest crests
    public float peakDir = float.NaN, peakGain, peakWidth = 40; // an extra massif towards this compass bearing (deg, 0 = north / +z, 90 = east / +x)
    public float wood;                                 // 0 bare / rock, 1 wooded hills: crowns texture (EnvTex.FarWood), darker, less haze
}

// a landmark, placed relative to the track like the real one
public class EnvMark
{
    public MarkKind kind;
    public float s;        // m along the lap from the start line
    public int side;       // +1 left, -1 right, 2 inside of the bend there, -2 outside, 0 the pit side, 9 middle of the infield,
                           // 8 = by compass: s is then a bearing (deg) and off the distance beyond the circuit's edge
    public float off;      // m from the centreline
    public float size = 1;
}

// a far city on the horizon, past the real terrain (FarSkyline.cs draws its towers in the horizon band's own mesh: no
// draw call of its own): the true compass bearing (deg, 0 = north) and distance (km) of its centre from the circuit,
// its width across the line of sight and depth along it (km), the tallest tower (m), how many towers, its ground (m above sea)
public class FarCity
{
    public float bearing, km, width = 1.5f, depth = 1f, tallest = 200f, ground = 150f;
    public int towers = 24, seed = 1;
}

public class EnvDef
{
    // ground palette (albedo): main cover, second tone in patches, bare soil / rock / sand on high ground
    public Color grass = new Color(0.24f, 0.44f, 0.17f), dry = new Color(0.30f, 0.46f, 0.19f), soil = new Color(0.45f, 0.40f, 0.30f);
    public float patch = 0.3f, patchScale = 140, soilAt = 0;      // share of the second tone, its blob size (m), lift (m) where soil shows (0 = never)
    public float scrub;                                           // share of the bare high ground (soil / rock) under scrub (maquis) in ~45 m patches
    // terrain away from the track
    public float flatTo = 60, ramp = 90;                          // m from the track where the land starts to move, and how gently
    public float rough = 3, roughScale = 220; public bool ridged; // rolling amplitude (m), wavelength (m), sharp dune crests
    public float rise = 0, riseDist = 300;                        // m gained going away from the track (valley sides), over this distance
    // trees
    public TreeKind tree = TreeKind.Broadleaf, tree2 = TreeKind.None; public float tree2Share = 0;
    public float treeMul = 1, treeNear = 26, treeFar = 600, treeSize = 1, clump = 0; // clump 0 = everywhere .. 0.7 = a few copses
    // woods as a mass: beyond canopyAt m from the road the wooded share of the land (cover 0..1) is raised by
    // canopy m and coloured like tree tops, so a few hundred real trees along its edge read as a deep forest
    public float canopy = 0, canopyAt = 48, cover = 0.5f;
    public float poplar = 0.06f;                                  // share of Lombardy poplars among the broad-leaf trees
    // the woods on the hillsides (gap list item 18): extra crowns inside the woods where the land rises (2 cards each,
    // sunk so only the upper crown stands out of the canopy-textured ground), and farmhouses / barns in the clearings
    public int slopeTrees, farms;
    public bool realModels;                                       // real tree / shrub / lamp models near the track (ModelLib.cs; Medium and High)
    public Color leaf = new Color(0.19f, 0.42f, 0.21f), leaf2 = new Color(0.19f, 0.42f, 0.21f), trunk = new Color(0.36f, 0.25f, 0.19f);
    // backdrop
    public EnvRing[] rings;
    public float seaDir = float.NaN, seaAt = 520;                 // compass bearing of the sea, m from the circuit's edge to the shore
    // built-up land
    public int blocks; public int floorsMin = 3, floorsMax = 9;   // hillside apartment blocks; storeys of the town rows / blocks
    public Color[] walls;                                         // wall colours of town rows and blocks (null = the default four)
    public bool yachts;
    public EnvMark[] marks;
    public FarCity[] cities;                                      // far skylines on the horizon (FarSkyline.cs), null = none
    // what the car paint reflects below the horizon, and the ambient light from the ground
    public Color groundRefl = new Color(0.13f, 0.16f, 0.12f);
    public Color water = new Color(0.03f, 0.13f, 0.16f); // harbour / sea / lake base colour (Waterfront.WaterMaterial)
    public EnvDef Copy() => (EnvDef)MemberwiseClone();
}
