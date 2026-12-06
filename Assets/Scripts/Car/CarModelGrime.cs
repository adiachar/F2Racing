// CarModelGrime.cs — race wear on the body paint: another part of CarModel (see CarModel.cs). Drawing only: the distance
// driven (and time off the track) is read from the frame's own movement, nothing here touches the physics.
// Every car collects "grime" 0..1 as it drives: full after about 45 km (a long race), six times faster on grass or
// gravel. CarPaint.shader's Grime() turns it into a dusty film on the lower body and towards the tail, a duller coat and
// fine rubber specks (marbles) on the upward faces at the back. The value goes to the GPU only when it changes by a
// 1/32 step: the player's body material (_Grime) or a merged rival's instanced block (_GhostV.z, with the flap and ghost
// values). No new draw, material or texture. Brake dust and the tyre wear and dirt were already there (UpdateBrakeLook, Feed).
using UnityEngine;

public partial class CarModel
{
    const float GrimePerMetre = 1f / 45000f, GrimeOffTrack = 6f;
    static readonly int GrimeId = Shader.PropertyToID("_Grime");
    float grime, grimeShown = -1f;
    public static float ShotGrime = -1f; // DebugShots grime=: >= 0 overrides every car's grime (screenshots)
    // CarPaint _F2GrimeK: x overall strength, y colour brightness, z how much the shine goes (DebugShots grimek= grimeb= grimes= try others)
    public static Vector4 GrimeK = new Vector4(2f, 0.3f, 1f, 0f);
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void GrimeBoot() { SetGrimeK(GrimeK); }
    public static void SetGrimeK(Vector4 k) { GrimeK = k; Shader.SetGlobalVector("_F2GrimeK", k); }

    void FeedGrime(float metres, bool onTrack)
    {
        if (metres > 0f && ShotGrime < 0f) grime = Mathf.Min(1f, grime + metres * GrimePerMetre * (onTrack ? 1f : GrimeOffTrack));
        float q = Mathf.Round(Mathf.Clamp01(ShotGrime >= 0f ? ShotGrime : grime) * 32f) / 32f;
        if (q == grimeShown) return;
        grimeShown = q;
        if (merged) { if (mpb != null) { mpb.SetVector(GhostVId, new Vector4(ghostX, Mathf.Max(flapShown, 0f), q, 0f)); mpbDirty = true; } return; }
        if (liveryBody != null && liveryBody.HasProperty(GrimeId)) liveryBody.SetFloat(GrimeId, q);
    }
}
