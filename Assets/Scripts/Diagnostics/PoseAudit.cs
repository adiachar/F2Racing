// PoseAudit.cs — shot builds only (DebugShots audit=STEP with story= / post= / intro=): the films are stepped through
// every STEP seconds and every person checked for a hand or forearm inside a head (the helmet), a hand inside the own
// torso, the two arms through each other, or a hand inside another person's head or torso.
// (Adi: "in every story see through every frames ... the hand cross each other and move inside the helmet".)
// Each hit is one console line "AUDIT <film> t=<s> <who> <what> d=<m>"; Tools/Shots/audit.py groups them into spans.
// A normal game never registers a rig (People.Rig.AuditOn is false), so none of this runs there.
using System.Collections.Generic;
using UnityEngine;

public static class PoseAudit
{
    // a helmet held in someone's hands this frame (FilmActor, PreRace): its centre and shell radius, by its holder
    static readonly Dictionary<People.Rig, Vector4> held = new Dictionary<People.Rig, Vector4>();
    static readonly Dictionary<People.Rig, int> heldAt = new Dictionary<People.Rig, int>();
    public static void Held(People.Rig r, Vector3 c, float radius) { held[r] = new Vector4(c.x, c.y, c.z, radius); heldAt[r] = Time.frameCount; }
    // how far each hand's IK ended from the point on the shell it was sent to (FilmActor's cradle; -1 = not sent)
    static readonly Dictionary<People.Rig, Vector2> miss = new Dictionary<People.Rig, Vector2>();
    public static void Miss(People.Rig r, float l, float rr) { miss[r] = new Vector2(l, rr); }
    static string F3(float v) => v.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);

    // sizes at scale 1 (m): the head (helmet) centre above the head joint, the radii a point closer than counts as inside
    const float HeadUp = 0.09f, HeadFwd = 0.02f, HeadIn = 0.13f, TorsoIn = 0.085f, ForearmsIn = 0.06f, HandArmIn = 0.04f, HandsIn = 0.022f, OtherHeadIn = 0.15f, BodiesIn = 0.3f, OtherTorsoIn = 0.08f;
    public static int Hits;

    static bool Live(People.Rig r) => r != null && r.go != null && r.go.activeInHierarchy && r.Shown;

    static Vector3 HeadC(People.Rig r) => r.b[People.JHead].position + (r.HeadUp * HeadUp + r.HeadFwd * HeadFwd) * r.scale;

    // one arm: the elbow, the wrist and the fingertips (along the hand's own finger axis, so a bent wrist counts)
    static void Arm(People.Rig r, bool left, out Vector3 e, out Vector3 w, out Vector3 tip)
    {
        e = r.b[left ? People.JLoL : People.JLoR].position; var H = r.b[left ? People.JHandL : People.JHandR]; w = H.position;
        Vector3 f = H.rotation * (left ? r.AuditFinL : r.AuditFinR);
        tip = f.sqrMagnitude > 0.5f ? w + f * (0.16f * r.scale) : w;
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
                  + " d=" + d.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + (r.AuditNote != null ? " [" + r.AuditNote + "]" : ""));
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
                float d = Mathf.Min(SegPoint(e, w, hc), SegPoint(w, tip, hc));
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
            // the forearms through each other (their axes closer than two forearms' thickness), a hand through the other
            // forearm, the two hands through each other (palms pressed together, as a clap, are ~0.03 apart: fine)
            // two people standing inside each other (their spines closer than two torsos' depth)
            for (int j = i + 1; j < list.Count; j++)
            {
                var o = list[j]; if (!Live(o)) continue;
                if ((o.tr.position - r.tr.position).sqrMagnitude > 9f) continue;
                float y = SegSeg(ta, tb, o.b[People.JSpine1].position, o.b[People.JNeck].position);
                if (y < BodiesIn * Mathf.Min(s, o.scale)) Hit(film, t, r, "body-inside-" + o.go.name, y);
            }
            // a held helmet: no hand or forearm inside its shell (a palm on it is ~2 cm out), not pressed into his own head
            if (held.TryGetValue(r, out Vector4 hv) && heldAt.TryGetValue(r, out int hf) && Time.frameCount - hf <= 3)
            {
                Vector3 c = new Vector3(hv.x, hv.y, hv.z); float rad = hv.w;
                for (int k = 0; k < 2; k++)
                {
                    bool left = k == 0; Vector3 e = left ? eL : eR, w = left ? wL : wR, tip = left ? tL : tR; string side = left ? "L" : "R";
                    float dh = SegPoint(w, tip, c);
                    if (dh < rad - 0.012f) Hit(film, t, r, "hand" + side + "-through-held-helmet", dh);
                    float df = SegPoint(e, w, c);
                    if (df < rad + 0.015f) Hit(film, t, r, "forearm" + side + "-through-held-helmet", df);
                }
                // how the hands sit on it: each palm centre's distance out from the shell (~0.02 = resting on it), and
                // the IK's miss of its point (a "GRIP" line every step, for tuning; not a hit)
                {
                    Vector3 pL = wL + (tL - wL) * (0.075f / 0.16f), pR = wR + (tR - wR) * (0.075f / 0.16f);
                    Vector2 m = miss.TryGetValue(r, out Vector2 mv) ? mv : new Vector2(-1f, -1f);
                    Debug.Log("GRIP " + film + " t=" + t.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " " + r.go.name
                              + " gapL=" + F3((pL - c).magnitude - rad) + " gapR=" + F3((pR - c).magnitude - rad) + " missL=" + F3(m.x) + " missR=" + F3(m.y));
                }
                float dhd = (HeadC(r) - c).magnitude;
                if (dhd < rad + 0.12f * s) Hit(film, t, r, "held-helmet-into-own-head", dhd);
            }
            float x = SegSeg(eL, wL, eR, wR);
            if (x < ForearmsIn * s) Hit(film, t, r, "forearms-through-each-other", x);
            x = Mathf.Min(SegSeg(wL, tL, eR, wR), SegSeg(wR, tR, eL, wL));
            if (x < HandArmIn * s) Hit(film, t, r, "hand-through-other-forearm", x);
            x = SegSeg(wL, tL, wR, tR);
            if (x < HandsIn * s) Hit(film, t, r, "hands-through-each-other", x);
        }
    }
}
