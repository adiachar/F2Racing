// TracksideSolids.cs — the grid over the centreline, footprints (the town and the trees keep out) and solids (what a TV camera must not stand in or look through). Part of Trackside (partial class), moved out of Trackside.cs as it was: no code changed (structure step 2, Docs/STRUCTURE.md).
using System.Collections.Generic;
using FormulaSim;
using UnityEngine;

public static partial class Trackside
{
    // ---------------------------------------------------------------- spatial grid over centreline samples
    class Grid
    {
        readonly Dictionary<long, List<int>> cells = new Dictionary<long, List<int>>();
        readonly Track t;
        public readonly float cell;
        public Grid(Track track, float cellSize)
        {
            t = track; cell = cellSize;
            for (int i = 0; i < t.N; i++)
            {
                long key = Key(Mathf.FloorToInt((float)t.pts[i].x / cell), Mathf.FloorToInt((float)t.pts[i].y / cell));
                List<int> list;
                if (!cells.TryGetValue(key, out list)) { list = new List<int>(); cells[key] = list; }
                list.Add(i);
            }
        }
        static long Key(int cx, int cy) { return ((long)cx << 32) ^ (long)(uint)cy; }
        // distance (Unity x/z plane) to the nearest centreline sample; the cell size if none is that close
        public float MinDist(Vector3 p)
        {
            if (WorldBuilder.UnderBridge(p.x, p.z)) return 0f; // under or on a bridge deck: on the track (the bridge has parapets)
            int cx = Mathf.FloorToInt(p.x / cell), cy = Mathf.FloorToInt(p.z / cell);
            float best = cell * cell;
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    List<int> list;
                    if (!cells.TryGetValue(Key(cx + dx, cy + dy), out list)) continue;
                    for (int k = 0; k < list.Count; k++)
                    {
                        var q = t.pts[list[k]];
                        float ex = (float)q.x - p.x, ez = (float)q.y - p.z, d = ex * ex + ez * ez;
                        if (d < best) best = d;
                    }
                }
            return Mathf.Sqrt(best);
        }
    }

    // ---------------------------------------------------------------- footprints (Scenery.Town and the trees keep out)
    struct Foot { public Vector2 c, t; public float hl, hd; }
    public static bool Blocked(float x, float z, float r)
    {
        if (building && In(pickFeet, x, z, r)) return true;
        return In(feet, x, z, r);
    }
    static bool In(List<Foot> fl, float x, float z, float r)
    {
        for (int k = 0; k < fl.Count; k++)
        {
            var f = fl[k]; float dx = x - f.c.x, dz = z - f.c.y;
            float a = Mathf.Abs(dx * f.t.x + dz * f.t.y), b = Mathf.Abs(-dx * f.t.y + dz * f.t.x);
            if (a < f.hl + r && b < f.hd + r) return true;
        }
        return false;
    }
    // (Dec 24, zero cost) the Dec 19 picks' footprints (towers, sculpture, underpass abutments) keep the trackside's own
    // later pieces out while Build runs, but not the trees planted after it: the tree count is a fixed budget, so every
    // tree a footprint blocked used to grow somewhere else instead and moved each view's triangles by ~1 %.
    static readonly List<Foot> pickFeet = new List<Foot>();
    static bool building;
    public static bool PickHides(float x, float z, float r) => In(pickFeet, x, z, r); // (RealWorld's trees: one standing here is left out)
    static void PickFoot(Vector3 c, Vector3 along, float hl, float hd, float top)
    {
        var a = new Vector2(along.x, along.z).normalized;
        pickFeet.Add(new Foot { c = new Vector2(c.x, c.z), t = a, hl = hl, hd = hd });
        if (top > 0f) AddSolid(c, along, hl, hd, -1f, top, true);
    }
    // top > 0: the footprint is also a solid that high (m above the ground), see Solids
    static void AddFoot(Vector3 c, Vector3 along, float hl, float hd, float top = 0f)
    {
        var a = new Vector2(along.x, along.z).normalized;
        feet.Add(new Foot { c = new Vector2(c.x, c.z), t = a, hl = hl, hd = hd });
        if (top > 0f) AddSolid(c, along, hl, hd, -1f, top, true);
    }

    // ---------------------------------------------------------------- solids (what a TV camera must not stand in or look through)
    // Oriented boxes round everything that stands beside the track: stands, the pit building, screens, towers, cranes,
    // masts, banners, bridges (here), map buildings and stands (RealWorld). rel = y0 / y1 are above the local ground
    // (Trackside builds at y 0 and is draped later); else absolute. GameManager.BuildTvCams tests its candidate camera
    // positions and their lines of sight to the road against them (and against the model trees' crowns).
    public struct Solid { public float cx, cz, tx, tz, hl, hd, y0, y1; public bool rel; }
    // TV camera platforms on the scaffold towers (outside of the corners): where a real broadcast camera stands. pos is
    // the lens (y above the local ground, like rel solids), look = the way it faces (back up the road, horizontal);
    // GameManager.BuildTvCams can put its cameras here (they clear the fences and the tower itself)
    public struct TvMount { public Vector3 pos, look; public int idx; }
    public static void AddSolid(Vector3 c, Vector3 along, float hl, float hd, float y0, float y1, bool rel)
    {
        var a = new Vector2(along.x, along.z); if (a.sqrMagnitude < 1e-8f) a = Vector2.right; a.Normalize();
        Solids.Add(new Solid { cx = c.x, cz = c.z, tx = a.x, tz = a.y, hl = hl, hd = hd, y0 = y0, y1 = y1, rel = rel });
    }
    // does the segment a-b pass through s (absolute heights) grown by pad on every side? (slab test in the box's frame;
    // a == b tests a point)
    public static bool Hits(in Solid s, Vector3 a, Vector3 b, float pad)
    {
        float ax = a.x - s.cx, az = a.z - s.cz, bx = b.x - s.cx, bz = b.z - s.cz;
        float au = ax * s.tx + az * s.tz, av = -ax * s.tz + az * s.tx, bu = bx * s.tx + bz * s.tz, bv = -bx * s.tz + bz * s.tx;
        float t0 = 0f, t1 = 1f;
        return Slab(au, bu, -s.hl - pad, s.hl + pad, ref t0, ref t1) && Slab(av, bv, -s.hd - pad, s.hd + pad, ref t0, ref t1)
            && Slab(a.y, b.y, s.y0 - pad, s.y1 + pad, ref t0, ref t1);
    }
    static bool Slab(float a, float b, float lo, float hi, ref float t0, ref float t1)
    {
        float d = b - a;
        if (Mathf.Abs(d) < 1e-6f) return a >= lo && a <= hi;
        float u0 = (lo - a) / d, u1 = (hi - a) / d;
        if (u0 > u1) { float tmp = u0; u0 = u1; u1 = tmp; }
        if (u0 > t0) t0 = u0;
        if (u1 < t1) t1 = u1;
        return t0 <= t1;
    }
}
