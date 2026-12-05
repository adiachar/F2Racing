// BodyClear.cs — keeps a posed People rig's body parts out of each other (Adi: "no body part should cross or move into
// each other": hands, arms, legs, a held helmet, the body).
//  * Shape: measured once per body mesh (bind pose, the vertices of each part by their main bone), not hand-tuned, so a
//    new driver model keeps working: the torso is an elliptic cylinder (half-width and half-depth in 4 bands from the
//    hips to the chest), the head, upper arms, forearms, hands, thighs, calves and feet tapered capsules (radius at
//    each end = the 90th percentile of the vertices' distance from the bone).
//  * Solve(): after the pose (clip + IK), each arm's elbow, forearm and hand are tested against the torso, both thighs
//    and an optional held prop (a sphere: the helmet); anything inside is pushed out to the surface plus a margin by
//    moving that arm's palm target (and the elbow out) and re-running the arm IK, 3 passes. The legs, the head and the
//    other arm are only reported (the stances keep them apart by construction).
//  * MinClearance(): the smallest gap (m, < 0 = inside) over every pair of parts that are not joined to each other, and
//    which pair: the screenshot check (MenuStudio logs it with ?clipdbg=1).
//  * Cost: a few dozen point-segment distances per frame, no allocation (the measuring allocates once per mesh).
using System.Collections.Generic;
using UnityEngine;

public sealed class BodyClear
{
    public const int PTorso = 0, PHead = 1, PUpL = 2, PLoL = 3, PHandL = 4, PUpR = 5, PLoR = 6, PHandR = 7,
                     PThL = 8, PCaL = 9, PFtL = 10, PThR = 11, PCaR = 12, PFtR = 13, NP = 14;
    public static readonly string[] Names = { "torso", "head", "upperarmL", "forearmL", "handL", "upperarmR", "forearmR", "handR",
                                              "thighL", "calfL", "footL", "thighR", "calfR", "footR" };
    const int NB = 4;          // torso bands
    const float Margin = 0.006f;

    sealed class Shape
    {
        public readonly int[] ja = new int[NP], jb = new int[NP]; // segment joints (jb < 0: along ja's parent -> ja, tipLen)
        public readonly float[] tip = new float[NP];              // length of a segment with no end joint (hand, foot)
        public readonly float[] s0 = new float[NP], s1 = new float[NP]; // where the core segment starts / ends (fraction of a->b)
        public readonly float[] r0 = new float[NP], r1 = new float[NP];
        public readonly float[] bx = new float[NB], bz = new float[NB]; // torso half-width / half-depth per band
    }
    static readonly Dictionary<Mesh, Shape> cache = new Dictionary<Mesh, Shape>();

    readonly People.Rig rig; readonly Shape sh;
    // world segments of the current pose
    readonly Vector3[] A = new Vector3[NP], B = new Vector3[NP];
    Vector3 tUp, tAcross, tDepth; float tLen;
    // the held prop (a sphere), if any
    bool prop; Vector3 propC; float propR; bool propLeft;

    public BodyClear(People.Rig rig, Mesh m)
    {
        this.rig = rig;
        if (!cache.TryGetValue(m, out sh)) { sh = Measure(m); cache[m] = sh; }
    }

    public void SetProp(bool on, Vector3 centre, float radius, bool inLeftHand) { prop = on; propC = centre; propR = radius; propLeft = inLeftHand; }

    // ------------------------------------------------------------------ measuring (once per mesh)
    static int Child(int j) { var P = People.Parent; for (int k = 0; k < People.NJ; k++) if (P[k] == j) return k; return -1; }
    static bool Under(int j, int anc) { var P = People.Parent; while (j >= 0) { if (j == anc) return true; j = P[j]; } return false; }

    static Shape Measure(Mesh m)
    {
        var s = new Shape();
        int calfR = Child(People.JThighR), footR = calfR >= 0 ? Child(calfR) : -1;
        int[] a = { People.JPelvis, People.JNeck, People.JUpL, People.JLoL, People.JHandL, People.JUpR, People.JLoR, People.JHandR,
                    People.JThighL, People.JCalfL, People.JFootL, People.JThighR, calfR, footR };
        int toeL = Child(People.JFootL), toeR = footR >= 0 ? Child(footR) : -1; // (the foot runs heel -> toe, not down the shin)
        int[] bb = { People.JNeck, People.JHead, People.JLoL, People.JHandL, -1, People.JLoR, People.JHandR, -1,
                     People.JCalfL, People.JFootL, toeL, calfR, footR, toeR };
        for (int p = 0; p < NP; p++) { s.ja[p] = a[p]; s.jb[p] = bb[p]; s.tip[p] = p == PHandL || p == PHandR ? 0.17f : 0.2f; }
        // the joints in bind (mesh) space
        var bind = m.bindposes; var jp = new Vector3[People.NJ];
        for (int j = 0; j < People.NJ; j++) jp[j] = bind[j].inverse.GetColumn(3);
        // which part each bone's vertices belong to (-1: clavicles, ignored)
        var partOf = new int[People.NJ];
        for (int j = 0; j < People.NJ; j++)
        {
            int p = -1;
            if (j <= People.JSpine3) p = PTorso;
            else if (j == People.JNeck || j == People.JHead) p = PHead;
            else if (Under(j, People.JHandL)) p = PHandL; else if (j == People.JLoL) p = PLoL; else if (j == People.JUpL) p = PUpL;
            else if (Under(j, People.JHandR)) p = PHandR; else if (j == People.JLoR) p = PLoR; else if (j == People.JUpR) p = PUpR;
            else if (Under(j, People.JFootL)) p = PFtL; else if (j == People.JCalfL) p = PCaL; else if (j == People.JThighL) p = PThL;
            else if (footR >= 0 && Under(j, footR)) p = PFtR; else if (j == calfR) p = PCaR; else if (j == People.JThighR) p = PThR;
            partOf[j] = p;
        }
        var v = m.vertices; var w = m.boneWeights;
        var dist0 = new List<float>[NP]; var dist1 = new List<float>[NP]; var ts = new List<float>[NP];
        for (int p = 0; p < NP; p++) { dist0[p] = new List<float>(); dist1[p] = new List<float>(); ts[p] = new List<float>(); }
        var bandX = new List<float>[NB]; var bandZ = new List<float>[NB];
        for (int k = 0; k < NB; k++) { bandX[k] = new List<float>(); bandZ[k] = new List<float>(); }
        Vector3 tA = jp[People.JPelvis], tB = jp[People.JNeck], tU = (tB - tA).normalized;
        Vector3 tX = jp[People.JThighL] - jp[People.JThighR]; tX = (tX - tU * Vector3.Dot(tX, tU)).normalized; Vector3 tZ = Vector3.Cross(tU, tX);
        float tL = (tB - tA).magnitude;
        for (int i = 0; i < v.Length; i++)
        {
            var bw = w[i]; int bone = bw.boneIndex0; float best = bw.weight0;
            if (bw.weight1 > best) { best = bw.weight1; bone = bw.boneIndex1; }
            if (bw.weight2 > best) { best = bw.weight2; bone = bw.boneIndex2; }
            if (bw.weight3 > best) { bone = bw.boneIndex3; }
            if (bone < 0 || bone >= People.NJ) continue;
            int p = partOf[bone]; if (p < 0) continue;
            if (p == PTorso)
            {
                var d = v[i] - tA; float t = Vector3.Dot(d, tU) / tL;
                if (t < 0.05f || t > 1f) continue; // (from just above the hip joints: below that the thighs are the shape)
                int k = Mathf.Clamp((int)((t - 0.05f) / 0.95f * NB), 0, NB - 1);
                bandX[k].Add(Mathf.Abs(Vector3.Dot(d, tX))); bandZ[k].Add(Mathf.Abs(Vector3.Dot(d, tZ)));
                ts[p].Add(t);
                continue;
            }
            Seg(s, p, jp, out Vector3 sa, out Vector3 sb);
            Vector3 ax = sb - sa; float L2 = ax.sqrMagnitude; if (L2 < 1e-8f) continue;
            float tt = Vector3.Dot(v[i] - sa, ax) / L2;
            if ((p == PThL || p == PThR) && tt < 0.22f) continue; // (the top of the thigh is the hip and buttock: the torso's, not a round limb)
            float dd = (v[i] - (sa + ax * Mathf.Clamp01(tt))).magnitude;
            (tt < 0.5f ? dist0[p] : dist1[p]).Add(dd); ts[p].Add(tt);
        }
        for (int k = 0; k < NB; k++) { s.bx[k] = Pct(bandX[k], 0.9f, 0.15f); s.bz[k] = Pct(bandZ[k], 0.9f, 0.11f); }
        s.s0[PTorso] = 0.05f; s.s1[PTorso] = 1f;
        for (int p = 1; p < NP; p++)
        {
            Seg(s, p, jp, out Vector3 sa, out Vector3 sb); float L = Mathf.Max(1e-3f, (sb - sa).magnitude);
            float pq = p == PThL || p == PThR || p == PCaL || p == PCaR ? 0.6f : 0.7f; // (the suit's loose cloth is not the limb: a hand resting on it presses it in)
            s.r0[p] = Pct(dist0[p], pq, 0.04f); s.r1[p] = Pct(dist1[p], pq, s.r0[p]);
            if (dist0[p].Count == 0) s.r0[p] = s.r1[p];
            // the core segment: the part's extent along its bone, less the caps (which the radius adds back)
            float lo = Pct(ts[p], 0.03f, 0f), hi = Pct(ts[p], 0.97f, 1f);
            s.s0[p] = Mathf.Min(0.5f, lo + s.r0[p] / L); s.s1[p] = Mathf.Max(s.s0[p], hi - s.r1[p] / L);
        }
        return s;
    }

    static void Seg(Shape s, int p, Vector3[] jp, out Vector3 a, out Vector3 b)
    {
        a = jp[s.ja[p]];
        if (s.jb[p] >= 0) b = jp[s.jb[p]];
        else { var d = a - jp[People.Parent[s.ja[p]]]; b = a + (d.sqrMagnitude > 1e-8f ? d.normalized : Vector3.down) * s.tip[p]; }
    }

    static float Pct(List<float> l, float q, float fallback)
    {
        if (l.Count == 0) return fallback;
        l.Sort(); return l[Mathf.Clamp((int)(q * (l.Count - 1)), 0, l.Count - 1)];
    }

    // ------------------------------------------------------------------ the current pose
    void Update()
    {
        var b = rig.b;
        for (int p = 0; p < NP; p++)
        {
            Vector3 a = b[sh.ja[p]].position, e;
            if (sh.jb[p] >= 0) e = b[sh.jb[p]].position;
            else { var d = a - b[People.Parent[sh.ja[p]]].position; e = a + (d.sqrMagnitude > 1e-8f ? d.normalized : Vector3.down) * (sh.tip[p] * rig.scale); }
            Vector3 ax = e - a;
            A[p] = a + ax * sh.s0[p]; B[p] = a + ax * sh.s1[p];
        }
        tUp = b[People.JNeck].position - b[People.JPelvis].position; tLen = tUp.magnitude; tUp = tLen > 1e-4f ? tUp / tLen : Vector3.up;
        var x = b[People.JThighL].position - b[People.JThighR].position; x -= tUp * Vector3.Dot(x, tUp);
        tAcross = x.sqrMagnitude > 1e-8f ? x.normalized : rig.tr.right; tDepth = Vector3.Cross(tUp, tAcross);
    }

    float R(int p, float t) => Mathf.Lerp(sh.r0[p], sh.r1[p], t) * rig.scale;

    // gap between a sphere (c, r) and the torso (< 0: inside), and the way out
    float TorsoGap(Vector3 c, float r, out Vector3 outDir)
    {
        var d = c - rig.b[People.JPelvis].position;
        float t = Vector3.Dot(d, tUp) / Mathf.Max(1e-3f, tLen);
        float x = Vector3.Dot(d, tAcross), z = Vector3.Dot(d, tDepth);
        float bf = Mathf.Clamp((t - 0.05f) / 0.95f * NB - 0.5f, 0f, NB - 1f); int k = Mathf.Min((int)bf, NB - 2); float f = bf - k;
        float rx = Mathf.Lerp(sh.bx[k], sh.bx[k + 1], f) * rig.scale, rz = Mathf.Lerp(sh.bz[k], sh.bz[k + 1], f) * rig.scale;
        float h = Mathf.Sqrt(x * x + z * z);
        outDir = h > 1e-5f ? (tAcross * x + tDepth * z) / h : tDepth;
        if (t < 0.05f || t > 1f) return 1f; // above / below the torso: nothing to hit there
        float n = Mathf.Sqrt((x / rx) * (x / rx) + (z / rz) * (z / rz));
        if (n < 1e-5f) return -r - Mathf.Min(rx, rz);
        return h * (1f - 1f / n) - r;
    }

    // gap between a sphere and part p's capsule, the way out
    float CapGap(int p, Vector3 c, float r, out Vector3 outDir)
    {
        Vector3 ab = B[p] - A[p]; float L2 = ab.sqrMagnitude;
        float t = L2 > 1e-8f ? Mathf.Clamp01(Vector3.Dot(c - A[p], ab) / L2) : 0f;
        var d = c - (A[p] + ab * t); float m = d.magnitude;
        outDir = m > 1e-5f ? d / m : tAcross;
        return m - R(p, t) - r;
    }

    float Gap(int p, Vector3 c, float r, out Vector3 outDir) => p == PTorso ? TorsoGap(c, r, out outDir) : CapGap(p, c, r, out outDir);

    // ------------------------------------------------------------------ solve: arms out of the body, the legs and the prop
    static readonly int[] armHits = { PTorso, PThL, PThR, PCaL, PCaR };
    static readonly int[] armHitsL = { PTorso, PThL, PThR, PCaL, PCaR, PHead, PLoR, PHandR }; // (+ the head and the other forearm and hand:
    static readonly int[] armHitsR = { PTorso, PThL, PThR, PCaL, PCaR, PHead, PLoL, PHandL }; //  the arms never cross each other)
    static readonly int[] propHits = { PTorso, PThL, PThR, PCaL, PCaR, PHead };

    // the corrections are not added up (every sample of the same hand in the same thigh would push it out several
    // times over): the largest one is taken, per pass
    static void Most(ref Vector3 acc, Vector3 v) { if (v.sqrMagnitude > acc.sqrMagnitude) acc = v; }
    public float LastPushL, LastPushR; public int LastHitL = -1, LastHitR = -1; // (debug: how far each palm was moved this frame, m; by what)
    public string DescribePose()
    {
        Update();
        var sb = new System.Text.StringBuilder("pose (his frame: x right, y up, z fwd, from the pelvis)");
        int[] ps = { PUpL, PLoL, PHandL, PThL, PThR, PUpR, PHandR };
        for (int i = 0; i < ps.Length; i++)
        {
            int p = ps[i];
            Vector3 a = rig.tr.InverseTransformVector(A[p] - rig.Pelvis), e = rig.tr.InverseTransformVector(B[p] - rig.Pelvis);
            sb.Append("; ").Append(Names[p]).Append(' ').Append(a.ToString("F3")).Append("->").Append(e.ToString("F3"));
        }
        sb.Append("; across ").Append(rig.tr.InverseTransformVector(tAcross).ToString("F2"));
        return sb.ToString();
    }
    public string Describe()
    {
        var sb = new System.Text.StringBuilder("torso half-width/depth");
        for (int k = 0; k < NB; k++) sb.Append(' ').Append(sh.bx[k].ToString("0.000")).Append('/').Append(sh.bz[k].ToString("0.000"));
        for (int p = 1; p < NP; p++) sb.Append("; ").Append(Names[p]).Append(' ').Append(sh.r0[p].ToString("0.000")).Append('-').Append(sh.r1[p].ToString("0.000"));
        return sb.ToString();
    }
    public void Solve(Vector3 poleL, Vector3 poleR)
    {
        LastPushL = LastPushR = 0f; LastHitL = LastHitR = -1;
        for (int k = 0; k < 2; k++) SolveArm(k == 0, k == 0 ? poleL : poleR);
    }

    void SolveArm(bool left, Vector3 pole)
    {
        int up = left ? PUpL : PUpR, lo = left ? PLoL : PLoR, hd = left ? PHandL : PHandR;
        var hits = left ? armHitsL : armHitsR;
        for (int it = 0; it < 3; it++)
        {
            Update();
            Vector3 push = Vector3.zero, elbowPush = Vector3.zero; bool any = false;
            // samples: elbow end of the upper arm, along the forearm, the hand
            for (int s = 0; s < 6; s++)
            {
                int p = s == 0 ? up : s < 4 ? lo : hd;
                float t = s == 0 ? 1f : s < 4 ? (s - 1) / 2f : (s - 4f);
                Vector3 c = Vector3.Lerp(A[p], B[p], t); float r = R(p, t);
                for (int h = 0; h < hits.Length; h++)
                {
                    if (s == 0 && hits[h] == PHead) continue;
                    float g = Gap(hits[h], c, r, out Vector3 o) - Margin;
                    // off the torso and the legs straight out to his side (a hanging arm moves out, never forwards or back);
                    // off the other arm / the head along the way out
                    if (hits[h] <= PTorso || hits[h] >= PThL) { float a = Vector3.Dot(o, tAcross); o = Vector3.Dot(c - rig.Pelvis, tAcross) >= 0f ? tAcross : -tAcross; g /= Mathf.Max(0.35f, Mathf.Abs(a)); }
                    else o = NoBack(o, c);
                    if (g < 0f) { any = true; if (left) LastHitL = hits[h] * 10 + s; else LastHitR = hits[h] * 10 + s; if (s == 0) elbowPush -= o * g; else Most(ref push, -o * g * (s < 4 ? 1f / (0.5f + t * 0.5f) : 1f)); }
                }
                if (prop && propLeft != left) // the helmet in the other hand
                {
                    var d = c - propC; float m = d.magnitude, g = m - propR - r - Margin;
                    if (g < 0f && m > 1e-5f) { any = true; Most(ref push, -d / m * g); }
                }
            }
            if (!any) return;
            if (left) LastPushL += push.magnitude; else LastPushR += push.magnitude;
            var palm = rig.Palm(left) + push;
            rig.Arm(left, palm, 1f, pole + elbowPush * 20f);
        }
    }

    // a prop centre pushed out of the body and the legs (call before the hand is put on it)
    public Vector3 ClearProp(Vector3 c, float r)
    {
        Update();
        for (int it = 0; it < 3; it++)
        {
            bool any = false;
            for (int h = 0; h < propHits.Length; h++)
            {
                float g = Gap(propHits[h], c, r, out Vector3 o) - Margin; o = NoBack(o, c);
                if (g < 0f) { any = true; c -= o * g; }
            }
            if (!any) break;
        }
        return c;
    }

    // a way out that never goes backwards (Adi: hands and the helmet in front of the body line, not trailing behind it):
    // the backward part dropped, sideways (or forwards) instead
    Vector3 NoBack(Vector3 o, Vector3 at)
    {
        Vector3 f = rig.tr.forward; float d = Vector3.Dot(o, f);
        if (d >= 0f) return o;
        o -= f * d; float m = o.magnitude;
        if (m > 0.3f) return o / m;
        return Vector3.Dot(at - rig.Pelvis, tAcross) >= 0f ? tAcross : -tAcross; // (straight back: out to his side instead)
    }

    // ------------------------------------------------------------------ the check
    static bool Joined(int p, int q)
    {
        if (p > q) { int x = p; p = q; q = x; }
        if (p == PTorso) return q == PHead || q == PUpL || q == PUpR || q == PThL || q == PThR;
        return (q == p + 1) && (p == PUpL || p == PLoL || p == PUpR || p == PLoR || p == PThL || p == PCaL || p == PThR || p == PCaR);
    }

    // the smallest gap between any two parts not joined to each other (and the prop), m; < 0 = they cross
    public float MinClearance(out int pa, out int pb)
    {
        Update();
        float min = 9f; pa = pb = -1;
        for (int p = 0; p < NP; p++)
            for (int q = 1; q < NP; q++)
            {
                if (q == p || Joined(p, q) || (p != PTorso && q < p)) continue;
                // q's capsule sampled at 7 points against p
                for (int s = 0; s <= 6; s++)
                {
                    float t = s / 6f; var c = Vector3.Lerp(A[q], B[q], t);
                    float g = Gap(p, c, R(q, t), out _);
                    if (g < min) { min = g; pa = p; pb = q; }
                }
            }
        if (prop)
            for (int p = 0; p < NP; p++)
            {
                if (p == (propLeft ? PHandL : PHandR) || p == (propLeft ? PLoL : PLoR)) continue;
                float g = Gap(p, propC, propR, out _);
                if (g < min) { min = g; pa = p; pb = NP; }
            }
        return min;
    }

    public static string Name(int p) => p >= 0 && p < NP ? Names[p] : p == NP ? "helmet" : "-";
}
