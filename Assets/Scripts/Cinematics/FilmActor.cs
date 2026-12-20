// FilmActor.cs — one person in a story film (StoryFilm.cs), acted by code on a People.Rig.
// (Adi: "make sure they don't do that weird dancing move", "make sure things don't pass through one another".)
//  * No canned wave / clap / celebrate clip is ever played: without the private mocap pack MWave and MClap fall back to
//    the Quaternius Celebrate clip, which reads as a dance. Everything is built from calm pieces instead:
//      - a standing base: the idle clip pulled upright (Rig.Upright), feet at hip width, slow breathing, a small weight
//        shift, the arms hanging relaxed (two-bone IK, as MenuStudio / PreRace);
//      - or a kneel (the kneel-and-work clip: a mechanic at a wheel), or a walk (the walk clip, its phase from the
//        distance walked, so the feet do not slide);
//      - gestures on top by IK, each a weight 0..1 that the scene sets from its own clock every frame (so a frozen
//        shot-mode frame is the frame that plays): wave, clap, cheer (both fists up), fold (arms folded: only the arms of
//        the fold clip), talk (small open-hand movements), phone (held at the chest, the head down to it), helmet (held
//        in both hands in front of him), flag (a marshal's flag waved over the head), nod, look; and with another person:
//        shake (a handshake, both pumped on the scene clock) and pat (a hand on a team-mate's shoulder).
//  * BodyClear (the menu driver's solver) keeps the hands, forearms and elbows out of the torso and the thighs.
//  * The props (phone, flag, helmet) are placed from the hands every Tick.
// Per frame: one to three clip samples, a few IK solves, no allocation.
using UnityEngine;

public sealed class FilmActor
{
    public readonly People.Rig rig;
    public Vector3 pos; public float yaw;                 // where he stands (on the ground) and faces (deg)
    public Vector3 look; public float lookW;              // the head turned to a point, by weight
    public float phase, speed = 1f;                       // clip clock offset and rate
    public float kneel, walk, walkDist;                   // base: kneeling 0..1, walking 0..1 and the distance walked (m)
    public float wave, clap, cheer, fold, talk, phone, helmet, flag, nod, lookUp;
    public int cheerSide;     // cheer: 0 both fists, -1 the left only, +1 the right only (the other arm stays down: next to someone)
    // two-person gestures: a handshake (the right hand at shakeAt, the point both hands meet; pumped by the scene clock so
    // both hands move together) and a hand on a shoulder (the left hand on patAt: a team-mate's shoulder)
    public float shake, pat; public Vector3 shakeAt, patAt;
    public FilmActor patOn;   // pat: on this person's nearer shoulder (his bones as posed; else patAt)
    public int patHand;       // pat: -1 the left hand, +1 the right, 0 the hand on the target's side
    public float upright = 0.85f;                         // how much of the idle clip's crouch is taken out
    public float radius = 0.3f;                           // personal space for StoryFilm's spacing (m, at scale 1)
    public float lodK = 0.75f, shadow = 0.65f;
    public bool noHero;   // a pack driver never on its full hero mesh (People.LodHero): the second driver of a story scene, on its lighter copy (People.LiteMesh)
    public bool fixedPos;                                 // StoryFilm's spacing never moves him (kneeling at a wheel)
    public Transform prop; public int propKind;           // PropPhone / PropFlag / PropHelmet, placed every Tick
    public const int PropNone = 0, PropPhone = 1, PropFlag = 2, PropHelmet = 3;
    public Quaternion helmetFrameInv = Quaternion.identity; public Vector3 helmetCentre; // (the held helmet's own frame)
    public float helmetHalfW = 0.13f;   // the held helmet's half width across its sides (m, unscaled), from its mesh
    public const float HelmR = 0.145f;  // the helmet shell's radius (as PreRace)
    Vector3 helmetAt;                   // where the held helmet's centre is this frame

    readonly BodyClear clear;
    // the hands at rest (a straight wrist) and the palm's direction in the hand's own frame (the rest pose is a T-pose: palms down)
    readonly Quaternion restHandL, restHandR; readonly Vector3 palmL, palmR, finL, finR; // (and the fingers' direction)
    static readonly People.PoseBuf pa = new People.PoseBuf(), pb = new People.PoseBuf();

    public FilmActor(People.Rig r, bool solveBody)
    {
        rig = r;
        { Transform hl = r.b[People.JHandL], hr = r.b[People.JHandR];
          restHandL = hl.localRotation; restHandR = hr.localRotation;
          palmL = Quaternion.Inverse(hl.rotation) * Vector3.down; palmR = Quaternion.Inverse(hr.rotation) * Vector3.down;
          finL = Quaternion.Inverse(hl.rotation) * (hl.position - r.b[People.JLoL].position).normalized;
          finR = Quaternion.Inverse(hr.rotation) * (hr.position - r.b[People.JLoR].position).normalized; }
        if (solveBody)
        {
            var smr = r.go.GetComponent<SkinnedMeshRenderer>();
            if (smr != null && smr.sharedMesh != null && smr.sharedMesh.isReadable)
            {
                try { clear = new BodyClear(r, smr.sharedMesh); } catch (System.Exception e) { Debug.LogWarning("FilmActor: " + e.Message); clear = null; }
            }
        }
    }

    // the wrist straight and the forearm turned about its own axis so the palm faces `want` (the IK of a limb leaves
    // the forearm's roll to chance: a hand twisted back, the palm outwards), by weight w
    void Palm(bool left, Vector3 want, float w)
    {
        if (w <= 0.001f) return;
        Transform L = rig.b[left ? People.JLoL : People.JLoR], H = rig.b[left ? People.JHandL : People.JHandR];
        H.localRotation = Quaternion.Slerp(H.localRotation, left ? restHandL : restHandR, Mathf.Clamp01(w));
        Vector3 a = H.position - L.position; if (a.sqrMagnitude < 1e-8f) return; a.Normalize();
        Vector3 n = H.rotation * (left ? palmL : palmR);
        n -= a * Vector3.Dot(n, a); want -= a * Vector3.Dot(want, a);
        if (n.sqrMagnitude < 1e-6f || want.sqrMagnitude < 1e-6f) return;
        L.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(n, want, a) * Mathf.Clamp01(w), a) * L.rotation;
    }
    // the wrist bent (mostly back, as a clapping wrist does) so the fingers point along `want`, at most maxDeg, by weight
    // w: two clapping hands come in along converging forearms, and their fingers would cross through each other
    void Fingers(bool left, Vector3 want, float w, float maxDeg)
    {
        if (w <= 0.001f || want.sqrMagnitude < 1e-6f) return;
        Transform H = rig.b[left ? People.JHandL : People.JHandR];
        Vector3 f = H.rotation * (left ? finL : finR);
        float ang = Vector3.Angle(f, want); if (ang < 0.5f) return;
        float k = Mathf.Min(1f, maxDeg / ang) * Mathf.Clamp01(w);
        H.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(f, want), k) * H.rotation;
    }
    // a hand onto a point of a surface: the palm (its centre) at `target`, facing `palmWant`, the fingers along
    // `fingWant`; the wrist's bend moves the palm, so one correction pass puts it back on the point. No allocation.
    // Returns how far the palm centre ended from `target` (m).
    float HandOn(bool left, Vector3 target, Vector3 palmWant, Vector3 fingWant, float w, Vector3 pole)
    {
        if (w <= 0.001f) return 0f;
        Transform H = rig.b[left ? People.JHandL : People.JHandR];
        Vector3 aim = target; float off = 0f;
        for (int pass = 0; pass < 3; pass++)
        {
            rig.Arm(left, aim, w, pole);
            Palm(left, palmWant, w); Fingers(left, fingWant, w, 60f);
            Vector3 pc = H.position + H.rotation * (left ? finL : finR) * (0.075f * rig.scale);
            Vector3 miss = target - pc; off = miss.magnitude; if (off < 0.004f) break;
            if (pass < 2) aim += miss * w;
        }
        return off;
    }
    // a hand closed on a thing another film holds for him (PostRace: the cup's stem / base): HandOn, after Tick
    public float Grip(bool left, Vector3 target, Vector3 palmWant, Vector3 fingWant, float w, Vector3 pole) => HandOn(left, target, palmWant, fingWant, w, pole);
    // the palm centre where the hand really is (the wrist plus the fingers' axis)
    Vector3 PalmAt(bool left) { Transform H = rig.b[left ? People.JHandL : People.JHandR]; return H.position + H.rotation * (left ? finL : finR) * (0.075f * rig.scale); }
    static void Turn(Transform b, float deg, Vector3 axis) { b.rotation = Quaternion.AngleAxis(deg, axis) * b.rotation; }
    static float Wave01(float t, float hz) => 0.5f - 0.5f * Mathf.Cos(t * hz * 2f * Mathf.PI);
    const float TwoPi = 2f * Mathf.PI;

    // the pose for scene time t (s); cam = the camera (for the level of detail)
    public void Tick(float t, Vector3 cam)
    {
        var r = rig; var b = r.b; float s = r.scale;
        float tt = t * speed + phase;
        // the idle clip held on its mean pose (frame 54): played, it rocks the shoulders and arms ~3 degrees about every
        // 1.3 s, which read as breathing with the shoulders (Adi, Dec 19); the stance below breathes with the chest
        People.Sample(People.Idle, Mathf.Repeat(IdleHold, Mathf.Max(0.2f, People.Length(People.Idle))), pa);
        if (walk > 0.001f)
        {
            int wc = People.WalkClip;
            float stride = People.WalkPlanted ? People.WalkStride : 1.66f * 1.3f / 1.25f; // m per cycle (as PreRace at 1.3 m/s; the new walk clip keeps its feet planted)
            People.Sample(wc, walkDist / stride * People.Length(wc), pb);
            People.Blend(pa, pb, walk, pa);
        }
        if (kneel > 0.001f)
        {
            People.Sample(People.Kneel, Mathf.Repeat(tt, Mathf.Max(0.2f, People.Length(People.Kneel))), pb);
            People.Blend(pa, pb, kneel, pa);
        }
        if (fold > 0.001f)
        {
            // only the arms of the fold clip, held (its body sways otherwise)
            People.Sample(People.FoldArms, 1.6f, pb);
            for (int j = People.JClavL; j <= People.JHandR; j++) pa.q[j] = Quaternion.Slerp(pa.q[j], pb.q[j], fold);
        }
        r.Place(pos, yaw); r.Apply(pa);

        var tr = r.tr; Vector3 right = tr.right, fwd = tr.forward, up = Vector3.up;
        float stand = (1f - kneel) * (1f - walk);
        if (stand > 0.001f)
        {
            r.Upright(upright * stand);
            // a relaxed stance over it (as MenuStudio): shoulders dropped, feet a little closer, breathing, weight shift
            Turn(b[People.JClavL], 3f * stand, fwd); Turn(b[People.JClavR], -3f * stand, fwd);
            Turn(b[People.JThighL], 3.5f * stand, fwd); Turn(b[People.JCalfL], -3.5f * stand, fwd);
            // the shoulders brought forward over the chest (the skeleton's shoulder joints sit behind the spine line, so
            // the arms hung from the back of the chest: Adi, Dec 19, "his hands feel like they are behind his shoulders")
            Shoulders(fwd, up, stand);
            // the chest a touch forward over the hips, as the Home page driver (MenuStudio: chest 2 degrees forward; Adi,
            // Dec 19, again: "the hand of the driver ... feels like it is back of the shoulders", "use the proper model
            // that is in the home page"): a chest held out leaves the arms trailing behind it. The neck keeps the head level
            Turn(b[People.JSpine2], ChestLean * 0.5f * stand, right); Turn(b[People.JSpine3], ChestLean * 0.5f * stand, right);
            Turn(b[People.JNeck], -ChestLean * stand, right);
            // breathing (Adi, Dec 19: "only his shoulder is making that move instead of chest or the body"): the chest
            // rises and opens (the upper back extends at spine 2 and 3), the belly and the pelvis follow a little, the neck
            // takes the head back level; the shoulders only ride on the chest. In slowly (~1.7 s), out longer (~2.5 s).
            // About that stance, not behind it (half in front, half behind), so the chest is never held out
            float ph = Mathf.Repeat(tt / 4.2f, 1f), br = ((ph < 0.4f ? Smooth01(ph / 0.4f) : 1f - Smooth01((ph - 0.4f) / 0.6f)) - 0.5f) * stand;
            Turn(b[People.JSpine1], -0.5f * br, right); Turn(b[People.JSpine2], -1.1f * br, right); Turn(b[People.JSpine3], -1.3f * br, right);
            Turn(b[People.JNeck], 2.4f * br, right);
            float ws = (Mathf.Sin(tt * 0.7f) + 0.35f * Mathf.Sin(tt * 1.9f + 1.3f)) * 0.75f * stand;
            b[People.JPelvis].position += right * (0.010f * ws * s);
            Turn(b[People.JPelvis], 1.3f * ws, fwd); Turn(b[People.JSpine1], -1.1f * ws, fwd);
            // the arms hang (not while folded)
            float hang = stand * (1f - fold);
            Hang(true, hang, tt, right, fwd, up, s);
            Hang(false, hang, tt, right, fwd, up, s);
        }

        // ---------------------------------------------------------------- gestures (IK, by weight)
        Vector3 shL = b[People.JUpL].position, shR = b[People.JUpR].position, chest = b[People.JSpine3].position, pel = r.Pelvis;
        if (talk > 0.001f)
        {
            // an open right hand at the waist, moving slowly as he speaks; the left one a little
            Vector3 p = pel + up * (0.22f * s) + fwd * (0.30f * s) + right * (0.15f * s)
                      + right * (0.05f * s * Mathf.Sin(tt * 3.4f)) + up * (0.04f * s * Mathf.Sin(tt * 5.2f + 1f)) + fwd * (0.03f * s * Mathf.Sin(tt * 2.5f));
            r.Arm(false, p, talk, right - up * 0.5f);
            Vector3 q = pel + up * (0.12f * s) + fwd * (0.22f * s) - right * (0.17f * s) + up * (0.03f * s * Mathf.Sin(tt * 2.9f + 2f));
            r.Arm(true, q, talk * 0.55f, -right - up * 0.5f);
        }
        if (clap > 0.001f)
        {
            // hands meet in front of the chest ~2.2 times a second (they close fast, open slower)
            float ph = Mathf.Repeat(tt * 2.2f, 1f), open = ph < 0.25f ? 1f - ph / 0.25f : (ph - 0.25f) / 0.75f;
            open = 0.03f + 0.10f * Mathf.Sqrt(Mathf.Clamp01(open));
            Vector3 c = chest + fwd * (0.34f * s) - up * (0.10f * s);
            r.Arm(true, c - right * (open * s), clap, -right - up * 0.7f);
            r.Arm(false, c + right * (open * s), clap, right - up * 0.7f);
            Palm(true, right + up * 0.2f, clap); Palm(false, -right + up * 0.2f, clap);   // (palms facing)
            Fingers(true, fwd + up * 0.6f, clap, 70f); Fingers(false, fwd + up * 0.6f, clap, 70f); // (side by side, not through each other)
        }
        if (cheer > 0.001f)
        {
            // both fists raised beside the head, the elbows bent and out (a "yes!", not hands up), a slow pump; a little
            // higher when he looks to the sky
            float pL = Mathf.Sin(tt * 1.3f * TwoPi), pR = Mathf.Sin(tt * 1.3f * TwoPi + 0.5f), hi = 0.17f + 0.12f * lookUp;
            float cL = cheerSide <= 0 ? cheer : 0f, cR = cheerSide >= 0 ? cheer : 0f;
            r.Arm(true, shL + up * ((hi + 0.045f * pL) * s) - right * (0.26f * s) + fwd * (0.16f * s), cL, -right - up * 0.5f);
            r.Arm(false, shR + up * ((hi + 0.045f * pR) * s) + right * (0.26f * s) + fwd * (0.16f * s), cR, right - up * 0.5f);
            Palm(true, right * 0.8f + fwd * 0.4f, cL); Palm(false, -right * 0.8f + fwd * 0.4f, cR);   // (the palms in, as a fist)
        }
        if (wave > 0.001f)
        {
            // the right hand beside the head, the forearm swinging from the elbow
            Vector3 p = shR + up * (0.30f * s) + right * (0.20f * s) + fwd * (0.12f * s) + right * (0.09f * s * Mathf.Sin(tt * 1.8f * TwoPi));
            r.Arm(false, p, wave, right - up * 0.6f);
            Palm(false, fwd - right * 0.3f, wave);   // (the palm to whoever he waves at)
        }
        Vector3 phonePalm = Vector3.zero;
        if (phone > 0.001f)
        {
            // the phone in the right hand at the lower chest, the left hand by it
            phonePalm = chest - up * (0.17f * s) + fwd * (0.30f * s) + right * (0.03f * s);
            r.Arm(false, phonePalm, phone, right - up * 0.8f);
            r.Arm(true, phonePalm - right * (0.075f * s) - up * (0.03f * s), phone * 0.75f, -right - up * 0.8f);
        }
        Vector3 helmetC = Vector3.zero;
        if (helmet > 0.001f)
        {
            // Teo's old helmet held in front of him at the waist in both hands, one palm flat on each side of the shell
            // (Adi, Dec 12: "not held properly, the hand is moving through it": the carrying hand under it and a right hand
            // stroking over the crown went into the shell). The palms sit on its sides (its own half width, from the mesh,
            // and half a glove out), the fingers forward along the shell; nothing moves but his breathing. The helmet then
            // sits between where the two palms really got to, so it never floats or sinks into a hand.
            helmetC = pel + up * (0.27f * s) + fwd * (0.34f * s);
            float side = (helmetHalfW + 0.02f) * s;
            float mL = HandOn(true, helmetC - right * side, right, fwd - up * 0.25f, helmet, -right * 0.8f - up * 0.6f);
            float mR = HandOn(false, helmetC + right * side, -right, fwd - up * 0.25f, helmet, right * 0.8f - up * 0.6f);
            helmetC = Vector3.Lerp(helmetC, 0.5f * (PalmAt(true) + PalmAt(false)), helmet);
            helmetAt = helmetC;
            if (People.Rig.AuditOn) PoseAudit.Miss(r, mL, mR); // (shot builds only)
        }
        if (flag > 0.001f)
        {
            // a marshal's flag held high, waved from side to side in front of and beside his head (never through it:
            // the hand swings from over the shoulder outwards, a little forward of the face)
            Vector3 p = shR + up * (0.40f * s) + fwd * (0.28f * s) + right * (0.12f * s) + right * (0.13f * s * Mathf.Sin(tt * 1.15f * TwoPi));
            r.Arm(false, p, flag, right - up * 0.3f);
        }
        if (shake > 0.001f)
        {
            // a handshake: the right hand forward to the point both hands meet (half a hand to his own right of it, so the
            // two palms close on each other), the palm to his left, thumb up; pumped from the elbow on the scene clock t
            // (not his own clip clock), so both hands go up and down together
            Vector3 p = shakeAt + right * (0.022f * s) + up * (0.03f * s * Mathf.Sin(t * 1.6f * TwoPi));
            r.Arm(false, p, shake, right * 0.5f - up);
            Palm(false, -right + up * 0.1f, shake);
        }
        if (pat > 0.001f)
        {
            // a hand resting on someone's shoulder (a team-mate's): the hand on that side of him, the palm down on it, the
            // elbow down and out
            Vector3 pt = patAt;
            if (patOn != null)
            {
                var ob = patOn.rig.b; Vector3 sl = ob[People.JUpL].position, sr = ob[People.JUpR].position, me = b[People.JSpine3].position;
                pt = ((sl - me).sqrMagnitude < (sr - me).sqrMagnitude ? sl : sr) + up * (0.06f * s);
            }
            else if (shake > 0.001f) pt += up * (0.03f * s * Mathf.Sin(t * 1.6f * TwoPi) * shake); // (over the clasped hands: it rides their pumping)
            bool lh = patHand != 0 ? patHand < 0 : Vector3.Dot(pt - pos, right) < 0f; float sd = lh ? -1f : 1f;
            r.Arm(lh, pt, pat, right * (0.6f * sd) - up * 0.7f - fwd * 0.2f);
            Palm(lh, -up, pat);
        }
        if (fold > 0.5f) SeparateForearms(r, fwd, right, fold);
        // nothing inside the body: the hands and forearms pushed out of the torso and the thighs
        if (clear != null && stand > 0.5f && fold < 0.5f && cheer < 0.5f && shake < 0.5f && pat < 0.5f && helmet < 0.5f)
            clear.Solve(-fwd - right * 0.6f, -fwd + right * 0.6f);

        // ---------------------------------------------------------------- the head
        // holding something: eyes on it, turned towards `look` by lookW; else `look` by lookW
        // (a slow drift of a degree or two over the point, as a living head never holds still; on his own clip clock)
        float holdW = Mathf.Max(phone, helmet);
        Vector3 lk = look;
        if (lookW > 0.001f)
        {
            float dist = Vector3.Distance(b[People.JHead].position, look);
            lk += (right * (0.035f * Mathf.Sin(tt * 0.43f + 0.7f) + 0.015f * Mathf.Sin(tt * 1.13f)) + up * (0.02f * Mathf.Sin(tt * 0.61f + 2.1f))) * dist;
        }
        if (holdW > 0.001f) r.LookAt(Vector3.Lerp(phone >= helmet ? phonePalm : helmetC, lk, lookW), Mathf.Max(0.9f * holdW, lookW));
        else if (lookW > 0.001f) r.LookAt(lk, lookW);
        if (lookUp > 0.001f) Turn(b[People.JHead], -22f * lookUp, right); // the head back, eyes to the sky
        if (nod > 0.001f) Turn(b[People.JHead], 6f * nod * Mathf.Max(0f, Mathf.Sin(tt * 1.4f * TwoPi)), right);

        // ---------------------------------------------------------------- the prop
        if (prop != null)
        {
            if (propKind == PropPhone)
            {
                bool on = phone > 0.05f; if (prop.gameObject.activeSelf != on) prop.gameObject.SetActive(on);
                if (on)
                {
                    Vector3 palm = r.Palm(false), head = b[People.JHead].position;
                    Vector3 toHead = head - palm; toHead = toHead.sqrMagnitude > 1e-6f ? toHead.normalized : -fwd;
                    Vector3 pu = fwd - toHead * Vector3.Dot(fwd, toHead); pu = pu.sqrMagnitude > 1e-6f ? pu.normalized : up;
                    prop.SetPositionAndRotation(palm + toHead * 0.01f - right * (0.02f * s), Quaternion.LookRotation(toHead, pu));
                }
            }
            else if (propKind == PropFlag)
            {
                Vector3 fd = r.ForearmDir(false), fu = Mathf.Abs(Vector3.Dot(fd, up)) > 0.95f ? fwd : up;
                prop.SetPositionAndRotation(r.Palm(false), Quaternion.LookRotation(fd, fu));
            }
            else if (propKind == PropHelmet)
            {
                // where the hands carry it, the visor up to his face, the crown away from him
                Vector3 c = helmetAt;
                Vector3 hF = (b[People.JHead].position - c); hF = hF.sqrMagnitude > 1e-6f ? hF.normalized : up;
                Vector3 hU = fwd - hF * Vector3.Dot(fwd, hF); hU = hU.sqrMagnitude > 1e-6f ? hU.normalized : up;
                Quaternion rot = Quaternion.LookRotation(hF, hU) * helmetFrameInv;
                prop.SetPositionAndRotation(c - rot * helmetCentre, rot);
            }
        }
        if (People.Rig.AuditOn && prop != null && propKind == PropHelmet && prop.gameObject.activeSelf) PoseAudit.Held(r, helmetAt, HelmR * s); // (shot builds only)
        float ld = Vector3.Distance(cam, pos) * lodK;
        // (noHero: near, the hero mesh's lighter copy, People.Rig.UseLite; without one its next level of detail)
        if (noHero && r.LodCount >= 4 && !r.UseLite()) r.SetLod(ld < People.LodNear ? 1 : ld < People.LodMid ? 2 : 3); else r.SetLodAt(ld);
    }

    // folded arms: on some bodies the fold clip's forearms pass through each other (the pose audit, PoseAudit.cs); the
    // outer forearm is lifted off the inner one, out to two forearms' thickness, by weight w. Two passes, no allocation.
    // (Also PitCrew's watching mechanic, arms crossed.)
    // hand > 0 (arms changing pose): the hands (that long, along their own fingers) are kept apart from each other and
    // from the other forearm too, by swinging the forearm in front about its elbow
    public static void SeparateForearms(People.Rig rig, Vector3 fwd, Vector3 right, float w, float hand = 0f)
    {
        if (w <= 0.001f) return;
        var b = rig.b; float need = 0.075f * rig.scale, hl = hand * rig.scale;
        for (int it = 0; it < 4; it++)
        {
            Vector3 eL = b[People.JLoL].position, wL = b[People.JHandL].position, eR = b[People.JLoR].position, wR = b[People.JHandR].position;
            float d = float.MaxValue; Vector3 cl = eL, cr = eR; // (the closest points: on the left arm, on the right arm)
            Near(eL, wL, eR, wR, ref d, ref cl, ref cr);
            if (hl > 0f)
            {
                Vector3 tL = wL + b[People.JHandL].rotation * rig.AuditFinL * hl, tR = wR + b[People.JHandR].rotation * rig.AuditFinR * hl;
                Near(wL, tL, eR, wR, ref d, ref cl, ref cr); Near(eL, wL, wR, tR, ref d, ref cl, ref cr); Near(wL, tL, wR, tR, ref d, ref cl, ref cr);
            }
            if (d >= need) return;
            if (hl <= 0f)
            {
                // arms held folded: the arm in front (by the forearms' middles) lifted forward by its IK, two passes
                if (it >= 2) return;
                Vector3 c = b[People.JSpine3].position;
                bool leftOut = Vector3.Dot((eL + wL) * 0.5f - c, fwd) > Vector3.Dot((eR + wR) * 0.5f - c, fwd);
                rig.Arm(leftOut, rig.Palm(leftOut) + fwd * ((need - d) * 1.6f), w, (leftOut ? -right : right) - Vector3.up * 0.5f);
            }
            else
            {
                // arms changing pose: the arm in front where they are closest swung away from the other (and a little
                // forward) about its own elbow (an IK re-solve swung the whole arm round its pole and crossed it again),
                // more the nearer the elbow they touch
                bool lo = Vector3.Dot(cl - cr, fwd) > 0f;
                Transform Lo = b[lo ? People.JLoL : People.JLoR];
                Vector3 e = Lo.position, h = b[lo ? People.JHandL : People.JHandR].position;
                float len = (h - e).magnitude + hl, u = Mathf.Clamp(((lo ? cl : cr) - e).magnitude / Mathf.Max(len, 1e-4f), 0.15f, 1f);
                Vector3 away = lo ? cl - cr : cr - cl; away = away.sqrMagnitude > 1e-8f ? away.normalized : fwd; // (straight away from the other arm, leaning forward)
                Vector3 nh = h + (away + fwd * 0.5f).normalized * ((need - d) * 1.25f / u * Mathf.Clamp01(w));
                Lo.rotation = Quaternion.FromToRotation(h - e, nh - e) * Lo.rotation;
            }
        }
    }
    // the closest points between segment a (on the left arm) and segment b (on the right arm), if nearer than d (sampled)
    static void Near(Vector3 a0, Vector3 a1, Vector3 b0, Vector3 b1, ref float d, ref Vector3 ca, ref Vector3 cb)
    {
        for (int i = 0; i <= 6; i++) { Vector3 q = Vector3.Lerp(a0, a1, i / 6f), o = SegClosest(b0, b1, q); float x = (q - o).magnitude; if (x < d) { d = x; ca = q; cb = o; } }
        for (int i = 0; i <= 6; i++) { Vector3 q = Vector3.Lerp(b0, b1, i / 6f), o = SegClosest(a0, a1, q); float x = (q - o).magnitude; if (x < d) { d = x; ca = o; cb = q; } }
    }
    static Vector3 SegClosest(Vector3 a, Vector3 b, Vector3 p)
    {
        Vector3 ab = b - a; float l2 = ab.sqrMagnitude;
        return a + ab * (l2 > 1e-10f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / l2) : 0f);
    }
    static float SegPoint(Vector3 a, Vector3 b, Vector3 p)
    {
        Vector3 ab = b - a; float l2 = ab.sqrMagnitude;
        float u = l2 > 1e-10f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / l2) : 0f;
        return (a + ab * u - p).magnitude;
    }

    // one arm hanging relaxed at his side as the Home page driver's (MenuStudio.Side: the same drop, the same distance out
    // from the thigh and forward of the hips), elbow slightly bent and back: the hand forward of his hips, not of the
    // shoulder joint (that sits behind the spine line: hung from it the hands were behind the body)
    void Hang(bool left, float w, float t, Vector3 right, Vector3 fwd, Vector3 up, float s)
    {
        if (w <= 0.001f) return;
        var b = rig.b;
        Transform ua = b[left ? People.JUpL : People.JUpR], la = b[left ? People.JLoL : People.JLoR], hd = b[left ? People.JHandL : People.JHandR];
        float l1 = (la.position - ua.position).magnitude, l2 = (hd.position - la.position).magnitude;
        float side = left ? -1f : 1f, sway = Mathf.Sin(t * 0.9f + (left ? 0f : 1.7f)) * 0.007f;
        Vector3 pel = rig.Pelvis;
        var palm = ua.position - up * ((l1 + l2 + 0.075f * s) * HangDrop) + right * (side * HangOut * s)
                 + fwd * (Vector3.Dot(pel - ua.position, fwd) + HangFwd * s + sway);
        rig.Arm(left, palm, w, -fwd + right * (side * 0.3f));
    }
    // the Home page driver's stance (MenuStudio: chest, hdrop, hout, hfwd), shared with PreRace.Stance
    public const float ChestLean = 2f, HangDrop = 0.97f, HangOut = 0.09f, HangFwd = 0.15f;
    // each clavicle turned so the shoulder joint comes 6 cm forward and a little down (MenuStudio.Shoulders), by w
    void Shoulders(Vector3 fwd, Vector3 up, float w)
    {
        for (int k = 0; k < 2; k++)
        {
            Transform cl = rig.b[k == 0 ? People.JClavL : People.JClavR], ua = rig.b[k == 0 ? People.JUpL : People.JUpR];
            Vector3 v = ua.position - cl.position;
            cl.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(v, v + fwd * (0.06f * rig.scale) - up * (0.006f * rig.scale)), w) * cl.rotation;
        }
    }
    const float IdleHold = 2.25f; // s into People.Idle: its frame nearest the clip's mean pose
    static float Smooth01(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

    // the head's height for camera framing (m above the ground, his scale)
    public Vector3 HeadPos => rig.b[People.JHead].position + Vector3.up * (0.08f * rig.scale);
}
