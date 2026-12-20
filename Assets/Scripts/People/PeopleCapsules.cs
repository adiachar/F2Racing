// PeopleCapsules.cs — soft shadows of the hero driver's helmet and arms on his own suit, from capsules (Adi: the game
// should look like the path-traced preview, "better with lesser cost"). A shadow map (UltraShadow, Ultra only) costs a
// depth pass and nine filtered reads per pixel; here each hero driver (People.Rig at LOD 0 with the People2Hero material:
// the menu, the stories, the pre-race walk, the podium) is six capsules at its bones: the helmet (a sphere), the torso,
// both upper arms and forearms. People2Hero traces the key light's ray past them in a few lines of maths and darkens it
// softly (a penumbra that widens with the distance to the caster, as under a studio soft box): the helmet over the
// collar and the chest, an arm hanging by the side on the ribs. The idea is the capsule / ellipsoid occluders of
// character shadows in games (The Last of Us, Unreal's capsule shadows), cut down to the key light only.
// Cost: once a frame after the poses (LateUpdate), at most MaxHeroes x 6 capsules written into one global array, no
// allocation; races have no hero driver (count 0: the shader's loop does not run). Not used with Ultra's real shadows.
// With two or three drivers (a story scene, the podium) each one's six sit in a sphere: a pixel whose light ray passes
// clear of it skips them (the same light exactly, a third of the loop).
using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(31000)] // after the menu / story / pre-race poses and IK of this frame, before UltraShadow (32000)
public sealed class PeopleCapsules : MonoBehaviour
{
    public const int PerHero = 6, MaxHeroes = 3, Max = PerHero * MaxHeroes;
    static readonly int idCaps = Shader.PropertyToID("_F2Caps"), idN = Shader.PropertyToID("_F2CapN"), idG = Shader.PropertyToID("_F2CapG");
    static readonly List<People.Rig> heroes = new List<People.Rig>(MaxHeroes + 1);
    static readonly Vector4[] caps = new Vector4[Max * 2]; // per capsule: (a.xyz, radius), (b.xyz, strength); a sphere has a == b
    static readonly Vector4[] grp = new Vector4[MaxHeroes]; // per driver: one sphere round his six (centre, radius), so a pixel whose light ray passes clear of it skips them (People2Hero)
    static PeopleCapsules inst;
    static bool cleared = true;

    // People.Rig.SetLod / Destroy: a rig on the hero mesh casts, any other does not
    public static void Set(People.Rig r, bool hero)
    {
        int i = heroes.IndexOf(r);
        if (hero && i < 0) heroes.Add(r);
        else if (!hero && i >= 0) heroes.RemoveAt(i);
        if (hero && inst == null)
        {
            var g = new GameObject("PeopleCapsules") { hideFlags = HideFlags.HideAndDontSave };
            Object.DontDestroyOnLoad(g); inst = g.AddComponent<PeopleCapsules>();
        }
    }

    void LateUpdate()
    {
        int n = 0;
        for (int i = heroes.Count - 1; i >= 0; i--)
        {
            var r = heroes[i];
            if (r == null || r.go == null) { heroes.RemoveAt(i); continue; }
            if (!r.go.activeInHierarchy || n + PerHero > Max) continue;
            Transform[] b = r.b; int n0 = n;
            float s = r.tr.lossyScale.x;
            Transform head = b[People.JHead];
            Vector3 hc = head.position + head.up * (0.085f * s);                       // (the helmet's centre: ~8.5 cm above the skull joint)
            Put(ref n, hc, hc, 0.140f * s, 0.45f);                                     // (soft: Adi saw the collar under it as "some dirty black thing")
            Vector3 chest = b[People.JSpine3].position, hips = b[People.JSpine1].position;
            Put(ref n, hips, chest, 0.125f * s, 0.7f);                                 // (the torso: shoulders to the waist)
            Put(ref n, b[People.JUpL].position, b[People.JLoL].position, 0.050f * s, 0.8f);
            Put(ref n, b[People.JLoL].position, b[People.JHandL].position, 0.043f * s, 0.8f);
            Put(ref n, b[People.JUpR].position, b[People.JLoR].position, 0.050f * s, 0.8f);
            Put(ref n, b[People.JLoR].position, b[People.JHandR].position, 0.043f * s, 0.8f);
            Vector3 gc = chest; float gr = 0f;
            for (int k = n0; k < n; k++)
            {
                Vector4 ca = caps[k * 2], cb = caps[k * 2 + 1];
                gr = Mathf.Max(gr, Mathf.Max(Vector3.Distance(gc, ca), Vector3.Distance(gc, cb)) + ca.w);
            }
            grp[n0 / PerHero] = new Vector4(gc.x, gc.y, gc.z, gr + 0.01f);
        }
        if (n == 0 && cleared) return;
        Shader.SetGlobalVectorArray(idCaps, caps);
        Shader.SetGlobalVectorArray(idG, grp);
        Shader.SetGlobalFloat(idN, n);
        cleared = n == 0;
    }

    static void Put(ref int n, Vector3 a, Vector3 b, float r, float k)
    {
        caps[n * 2] = new Vector4(a.x, a.y, a.z, r); caps[n * 2 + 1] = new Vector4(b.x, b.y, b.z, k); n++;
    }
}
