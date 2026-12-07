// PoseAudit.cs — shot builds only (DebugShots audit=STEP with story= / post= / intro=): the films are stepped through
// every STEP seconds and every person checked for a hand or forearm inside a head (the helmet), a hand inside the own
// torso, the two arms through each other, or a hand inside another person's head or torso.
// (Adi: "in every story see through every frames ... the hand cross each other and move inside the helmet".)
// Each hit is one console line "AUDIT <film> t=<s> <who> <what> d=<m>"; Tools/Shots/audit.py groups them into spans.
// A normal game never registers a rig (People.Rig.AuditOn is false), so none of this runs there.
using UnityEngine;

public static class PoseAudit
{
    // sizes at scale 1 (m): the head (helmet) centre above the head joint, the radii a point closer than counts as inside
    const float HeadUp = 0.09f, HeadFwd = 0.02f, HeadIn = 0.12f, TorsoIn = 0.085f, ArmsIn = 0.045f, OtherHeadIn = 0.12f, OtherTorsoIn = 0.08f;
    public static int Hits;

    static bool Live(People.Rig r) => r != null && r.go != null && r.go.activeInHierarchy && r.Shown;

    static Vector3 HeadC(People.Rig r) => r.b[People.JHead].position + (r.HeadUp * HeadUp + r.HeadFwd * HeadFwd) * r.scale;

    // the forearm (elbow -> fingertips) of one arm
    static void Arm(People.Rig r, bool left, out Vector3 e, out Vector3 w, out Vector3 tip)
    {
        e = r.b[left ? People.JLoL : People.JLoR].position; w = r.b[left ? People.JHandL : People.JHandR].position;
        Vector3 d = w - e; float l = d.magnitude;
        tip = l > 1e-5f ? w + d / l * (0.16f * r.scale) : w;
    }

    static float SegPoint(Vector3 a, Vector3 b, Vector3 p)
    {
        Vector3 ab = b - a; float l2 = ab.sqrMagnitude;
        float u = l2 > 1e-10f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / l2) : 0f;
        return (a + ab * u - p).magnitude;
    }

    // closest distance between two segments (sampled: exact enough for a report)
    static float SegSeg(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        float m = float.MaxValue;
        for (int i = 0; i <= 8; i++) { float x = SegPoint(c, d, Vector3.Lerp(a, b, i / 8f)); if (x < m) m = x; }
        for (int i = 0; i <= 8; i++) { float x = SegPoint(a, b, Vector3.Lerp(c, d, i / 8f)); if (x < m) m = x; }
        return m;
    }

    static void Hit(string film, float t, People.Rig r, string what, float d)
    {
        Hits++;
        Debug.Log("AUDIT " + film + " t=" + t.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " " + r.go.name + " " + what
                  + " d=" + d.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture));
    }

    public static void Check(string film, float t)
    {
        var list = People.Rig.AuditList;
        for (int i = list.Count - 1; i >= 0; i--) if (list[i] == null || list[i].go == null) list.RemoveAt(i);
        for (int i = 0; i < list.Count; i++)
        {
            var r = list[i]; if (!Live(r)) continue;
            float s = r.scale;
            Vector3 hc = HeadC(r), ta = r.b[People.JSpine1].position, tb = r.b[People.JNeck].position;
            Arm(r, true, out Vector3 eL, out Vector3 wL, out Vector3 tL);
            Arm(r, false, out Vector3 eR, out Vector3 wR, out Vector3 tR);
            for (int k = 0; k < 2; k++)
            {
                bool left = k == 0; Vector3 e = left ? eL : eR, w = left ? wL : wR, tip = left ? tL : tR;
                string side = left ? "L" : "R";
                float d = SegPoint(e, tip, hc);
                if (d < HeadIn * s) Hit(film, t, r, "arm" + side + "-in-own-head", d);
                Vector3 palm = Vector3.Lerp(w, tip, 0.45f);
                d = SegSeg(palm, tip, ta, tb);
                if (d < TorsoIn * s) Hit(film, t, r, "hand" + side + "-in-own-torso", d);
                for (int j = 0; j < list.Count; j++)
                {
                    if (j == i) continue; var o = list[j]; if (!Live(o)) continue;
                    if ((o.tr.position - r.tr.position).sqrMagnitude > 9f) continue;
                    d = SegPoint(w, tip, HeadC(o));
                    if (d < OtherHeadIn * o.scale) Hit(film, t, r, "hand" + side + "-in-head-of-" + o.go.name, d);
                    d = SegSeg(palm, tip, o.b[People.JSpine1].position, o.b[People.JNeck].position);
                    if (d < OtherTorsoIn * o.scale) Hit(film, t, r, "hand" + side + "-in-torso-of-" + o.go.name, d);
                }
            }
            float x = SegSeg(eL, tL, eR, tR);
            if (x < ArmsIn * s) Hit(film, t, r, "arms-through-each-other", x);
        }
    }
}
