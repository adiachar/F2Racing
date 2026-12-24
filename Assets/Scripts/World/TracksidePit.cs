// TracksidePit.cs — the pit lane roads and the pit road, shaded like the track. Part of Trackside (partial class), moved out of Trackside.cs as it was: no code changed (structure step 2, Docs/STRUCTURE.md).
using System.Collections.Generic;
using FormulaSim;
using UnityEngine;

public static partial class Trackside
{
    // pit boxes (one per garage bay): where a car stops in the working lane. Used by PitCrew.cs. Rebuilt with the circuit.
    public struct PitBay { public Vector3 centre, fwd, side; public float garageDist; public int idx; } // side = towards the garage; garageDist = from centre to the garage front

    // ================================================================ pit lane roads
    // does the pit entry / exit road cross a barrier at offset o (from the centreline) at track point i?
    static bool PitGap(Track t, int i, float o)
    {
        if (Lane == null) return false;
        double u = PitLane.RelS(t, i);
        if (!Lane.OnRamp(u)) return false;
        double L = System.Math.Abs(Lane.BaseLat(u));
        return L - PitLane.RoadIn < o + 0.7 && L + PitLane.RoadOut > o - 0.2;
    }
    // entry and exit roads: pit asphalt from the track's own edge (no grass strip between: the road leaves and joins the
    // track as one surface; PitRoad.Edges, the same shape the tyres drive on) out to the fast lane along the ramps, its
    // mouth widening out of the track over PitRoad.Taper m before the entry / narrowing back after the exit; a white line
    // on the inner edge once it has left the track; footprints keep the scenery off them. Laid just above the turf strip
    // behind the kerb (0.035) and the kerbs. quads false: the footprints only (the shaded pit road, PitSurface: the same
    // footprints, so the trees and scenery round the pits stay exactly where they were)
    static void PitRoads(Track t, PitLane lane, float edge, bool quads = true)
    {
        float step = 3f, hR = 0.05f, hL = 0.06f;
        for (int part = 0; part < 2; part++)
        {
            double u0 = part == 0 ? lane.sEntry - PitRoad.Taper : lane.sB, u1 = part == 0 ? lane.sA : lane.sExit + PitRoad.Taper;
            int n = Mathf.Max(1, Mathf.CeilToInt((float)(u1 - u0) / step));
            for (int k = 0; k < n; k++)
            {
                double ua = u0 + (u1 - u0) * k / n, ub = u0 + (u1 - u0) * (k + 1) / n;
                bool okA = PitRoad.Edges(lane, ua, out double dia, out double doa), okB = PitRoad.Edges(lane, ub, out double dib, out double dob);
                if (!okA && !okB) continue;
                float ia = (float)dia, ib = (float)dib, oa = Mathf.Max((float)doa, ia), ob = Mathf.Max((float)dob, ib);
                if (!okA) { ia = ib; oa = ib; } if (!okB) { ib = ia; ob = ia; }
                int a = lane.TrackIdx(ua), b = lane.TrackIdx(ub);
                SetChunk(a);
                var pa = t.pts[a]; var pb = t.pts[b];
                Vector3 ca = P(pa), cb = P(pb), Da = Nrm(pa) * lane.side, Db = Nrm(pb) * lane.side, up = Vector3.up;
                // positions along the track inside the point spacing (the ramps are sampled finer than the track)
                ca += Tan(pa) * (float)(ua - PitLane.RelS(t, a)); cb += Tan(pb) * (float)(ub - PitLane.RelS(t, b));
                if (quads)
                {
                    Quad(A, ca + Da * ia + up * hR, cb + Db * ib + up * hR, cb + Db * ob + up * hR, ca + Da * oa + up * hR, up, TracksideArt.Sw(TracksideArt.PitAsphalt));
                    float ha = (float)t.HalfWidth(a), hb = (float)t.HalfWidth(b);
                    if (ia > ha + 0.25f && ib > hb + 0.25f)
                        Quad(A, ca + Da * ia + up * hL, cb + Db * ib + up * hL, cb + Db * (ib + 0.15f) + up * hL, ca + Da * (ia + 0.15f) + up * hL, up, TracksideArt.Sw(TracksideArt.LineWhite));
                }
                if (k % 4 == 0) AddFoot((ca + cb) * 0.5f + (Da + Db) * 0.25f * (ia + oa), Tan(pa), step * 2f + 1f, (oa - ia) * 0.5f + 0.5f);
            }
        }
    }
    sealed class PitMB
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>(), uv2 = new List<Vector2>(), uv3 = new List<Vector2>();
        public readonly List<Vector4> uv4 = new List<Vector4>();
        public readonly List<int> tri = new List<int>();
    }

    // the pit road's visible edges at track distance u (m from the centreline, unsigned, on Lane.side): the lane (inside
    // sA..sB: laneIn..laneOut) or a ramp (PitRoad.Edges, the road the tyres drive; once it has left the track its inner
    // edge reaches 0.25 m further in, so its white line runs into the lane's). line: the inner edge's white line 0..1
    // (0 while the road still lies on the track, whose own edge line is there). false: no pit road at u.
    public static bool PitVis(double u, out float vin, out float vout, out float line)
    {
        vin = vout = line = 0f;
        var lane = Lane; if (lane == null) return false;
        if (u > lane.sA && u < lane.sB) { vin = PitLaneIn; vout = PitLaneOut; line = 1f; return true; }
        return RampVis(lane, u, out vin, out vout, out line);
    }
    static bool RampVis(PitLane lane, double u, out float vin, out float vout, out float line)
    {
        bool ok = PitRoad.Edges(lane, u, out double di, out double dOut);
        float hw = (float)lane.track.HalfWidth(lane.TrackIdx(u));
        line = Mathf.Clamp01(((float)di - hw - 0.25f) / 1.5f);
        // (Adi, Dec 13: the pit entry line leads the car into the lane and is the track's edge line before it.) While the
        // road still lies on the track its inner edge reaches 0.55 m further in, so the road's inner white line (always
        // drawn on the ramps, Road.cginc) lies exactly on the track's edge line (0.15..0.40 m in from the track's edge)
        // and carries it on across the mouth; as the road leaves the track that line peels off with the road's inner
        // edge into the lane's, and the track's own edge line comes out from under the road and runs on straight.
        vin = (float)di - 0.25f * line - 0.55f * (1f - line); vout = Mathf.Max((float)dOut, vin);
        return ok;
    }

    static void PitSurface(Track t, PitLane lane)
    {
        var m = new PitMB(); pitMB = m;
        double u0 = lane.sEntry - PitRoad.Taper, u1 = lane.sExit + PitRoad.Taper;
        PitPart(m, t, lane, u0, lane.sA, false, u0);
        PitPart(m, t, lane, lane.sA, lane.sB, true, u0);
        PitPart(m, t, lane, lane.sB, u1, false, u0);
        PitRoads(t, lane, 0f, false); // footprints along the ramps, as before (the lane is under the pit building's)
    }
    // one stretch of the pit road (cut where it crosses the line: the lap distance in uv0 starts again at 0 there)
    static void PitPart(PitMB m, Track t, PitLane lane, double ua, double ub, bool onLane, double uBase)
    {
        if (ub - ua < 0.5) return;
        if (ua < 0 && ub > 0) { PitStrip(m, t, lane, ua, 0, onLane, uBase); PitStrip(m, t, lane, 0, ub, onLane, uBase); }
        else PitStrip(m, t, lane, ua, ub, onLane, uBase);
    }
    // rows every ~2 m from ua to ub. A row: the lane, 6 columns across laneIn..laneOut; a ramp, 3 columns across its
    // width plus a skirt down each edge (own vertices: the normals break at the edge, as the kerbs' faces do).
    // uv0 = the track's coordinates (signed lateral, metres along the lap), uv4 = the road's own (lateral from its
    // centre, metres along it, half width, line flags: the inner line 0..1, + 2 on the lane), uv2 = (driving line
    // offset, rubber), uv3 = edge dirt (Road.cginc, ROAD_PIT)
    static void PitStrip(PitMB m, Track t, PitLane lane, double ua, double ub, bool onLane, double uBase)
    {
        int n = Mathf.Max(1, Mathf.CeilToInt((float)(ub - ua) / PitRow));
        int C = onLane ? 6 : 3, K = C + 5; // [skirt in, edge in, columns 0..C, edge out, skirt out]
        float L = (float)(t.N * t.ds), h = onLane ? PitLaneH : PitRampH;
        bool neg = ub <= 0; // the stretch before the line: lap distance = u + L
        int start = m.v.Count, sd = lane.side;
        for (int k = 0; k <= n; k++)
        {
            double u = ua + (ub - ua) * k / n;
            float vin, vout, line;
            if (onLane) { vin = PitLaneIn; vout = PitLaneOut; line = 1f; }
            else RampVis(lane, u, out vin, out vout, out line);
            float pc = (vin + vout) * 0.5f, hwv = Mathf.Max((vout - vin) * 0.5f, 0.001f);
            float drive = onLane ? PitLaneIn + 3.25f : (float)System.Math.Abs(lane.BaseLat(u));
            var rubber = new Vector2(Mathf.Clamp(drive - pc, -hwv, hwv), 0.3f);
            float along = neg ? Mathf.Min((float)u + L, L - 0.01f) : (float)u;
            float pAlong = (float)(u - uBase) + 40f, flags = onLane ? 3f : line;
            float skIn = onLane ? 0f : PitSkirt * line, skOut = onLane ? 0f : PitSkirt;
            for (int c = 0; c < K; c++)
            {
                int cc = Mathf.Clamp(c - 2, 0, C);
                float lat = vin + (vout - vin) * cc / C;
                float y = c == 0 ? h - skIn : c == K - 1 ? h - skOut : h;
                float pl = c == 0 ? -hwv - 0.1f : c == K - 1 ? hwv + 0.1f : lat - pc;
                lane.Pos(u, sd * lat, out double x, out double z);
                m.v.Add(new Vector3((float)x, y, (float)z));
                m.uv.Add(new Vector2(sd * lat, along));
                m.uv4.Add(new Vector4(pl, pAlong, hwv, flags));
                m.uv2.Add(rubber);
                m.uv3.Add(new Vector2(0.15f, 0.15f));
            }
            if (k == 0) continue;
            var pp = t.pts[lane.TrackIdx(u)];
            Vector3 Dn = Nrm(pp) * sd;
            int r0 = start + (k - 1) * K, r1 = start + k * K;
            for (int c = 0; c + 1 < K; c++)
            {
                if (c == 1 || c == K - 3) continue; // (an edge and its copy: same place, no face between)
                if (onLane && (c == 0 || c == K - 2)) continue; // (the lane's edges are under the pit wall and the garages: no skirt)
                Vector3 want = c == 0 ? -Dn : c == K - 2 ? Dn : Vector3.up;
                PitQuad(m, r0 + c, r0 + c + 1, r1 + c + 1, r1 + c, want);
            }
        }
    }
    static void PitQuad(PitMB m, int a, int b, int c, int d, Vector3 want)
    {
        Vector3 pa = m.v[a], pb = m.v[b], pc = m.v[c], pd = m.v[d];
        Vector3 nrm = Vector3.Cross(pb - pa, pc - pa) + Vector3.Cross(pc - pa, pd - pa);
        if (Vector3.Dot(nrm, want) >= 0f) { m.tri.Add(a); m.tri.Add(b); m.tri.Add(c); m.tri.Add(a); m.tri.Add(c); m.tri.Add(d); }
        else { m.tri.Add(a); m.tri.Add(c); m.tri.Add(b); m.tri.Add(a); m.tri.Add(d); m.tri.Add(c); }
    }
}
