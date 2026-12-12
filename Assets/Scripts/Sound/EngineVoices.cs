// EngineVoices.cs — the numbers that make each car class sound like itself (Rookie = F3, Challenger = F2, Premier = F1).
// Index 0 = Apex Premier (F1 2026), 1 = Apex Challenger (F2), 2 = Apex Rookie (F3), the same order as the physics' car classes.
// EngineAudio (the player's car) and RivalAudio (the other cars) both read these tables; only these numbers change when a
// voice is retuned. Tools/SoundLab renders every class to WAV files so a retune can be heard and measured without a phone.
// All tables are static readonly: the audio thread only reads them (no allocation).
using UnityEngine;

internal static class EngineVoices
{
    // ---- per-class engine voice ----
    // All three are V6s, so the firing note is always 3 pulses per crank revolution; what changes is
    // how even the cylinders are, where the exhaust/intake resonances sit, how bright it gets on
    // throttle, the turbo and how much the exhaust pops on overrun.
    //  F1 2026: 1.6 L V6 turbo hybrid. No MGU-H any more, so the turbo spins down on lift like a normal
    //    one: the boost whistle under acceleration and bypass-valve noise on lift-off come back, and the
    //    350 kW MGU-K whine is prominent under full deployment and different under braking/harvesting
    //    (f1chronicle.com/how-will-2026-f1-cars-sound-engine-noise-and-the-mgu-k-effect/).
    //    Smooth, high-pitched, fairly even firing; lean hybrid calibration = little overrun crackle.
    //  F2: Mecachrome 3.4 L V6 single turbo, ~620 hp (pitdebrief.com/?p=71363), ~8750 rpm. A big,
    //    low-revving production-derived turbo engine: deeper exhaust resonance, rougher cylinders,
    //    louder turbo and wastegate chatter, plenty of pops on lift.
    //  F3: the same 3.4 L V6 but naturally aspirated, ~380 hp, smoother power curve (pitdebrief.com/?p=71363),
    //    ~8500 rpm. No turbo; the open airbox gives a brighter, howling intake note (resonance high up).
    internal static readonly float[][] CylGainC =
    {
        new[] { 1f, 0.88f, 0.96f, 0.85f, 0.98f, 0.91f },   // F1: tight tolerances, even
        new[] { 1f, 0.72f, 0.93f, 0.68f, 0.97f, 0.80f },   // F2: rough, growly half-orders
        new[] { 1f, 0.82f, 0.95f, 0.78f, 0.99f, 0.86f },   // F3: in between
    };
    internal static readonly float[] JitterC      = { 0.07f, 0.11f, 0.06f };   // random pulse-to-pulse level variation
    // 90-degree V6: the firing gaps alternate 150 / 90 degrees (average 120), so every second pulse comes early
    // or late. That is the "wobbly", half-order texture of an F1 V6. Share of the gap (0.25 = the full 150/90).
    internal static readonly float[] UnevenC      = { 0.25f, 0.10f, 0.12f };
    internal static readonly float[] TimeJitC     = { 0.012f, 0.02f, 0.005f }; // cycle-to-cycle timing wobble of the gaps
    // Tonal stack: sines at 1/2, 1, 3/2, 2, 3 and 4 times the firing frequency (the half orders come from the
    // uneven firing). Relative levels per class, then shaped by the exhaust formant (ResC) and the tone filter.
    internal static readonly float[] OrdC =
    {
        0.30f, 1.00f, 0.42f, 0.72f, 0.46f, 0.26f,   // F1: strong 1st and 2nd orders, 1.5 audible, raspy 3rd and 4th
        0.60f, 1.00f, 0.60f, 0.55f, 0.30f, 0.15f,   // F2: more half-order growl, less top
        0.30f, 0.80f, 0.70f, 1.00f, 0.80f, 0.50f,   // F3: NA, so a clean, full firing-order series (the 2nd and 3rd orders carry it)
    };
    internal static readonly float[] ResC         = { 1100f, 800f, 1500f };    // exhaust / airbox formant (Hz)
    internal static readonly float[] RaspC        = { 0.30f, 0.22f, 0.12f };   // upper-harmonic rasp when on the throttle
    internal static readonly int[] OrdK = { 1, 2, 3, 4, 6, 8 };                          // multiples of half the firing frequency
    internal static readonly float[] Body1MulC    = { 1.00f, 0.75f, 1.00f };   // exhaust resonance / firing freq
    internal static readonly float[] Body1QC      = { 1.10f, 0.90f, 1.30f };
    internal static readonly float[] Body1WC      = { 0.90f, 1.10f, 0.45f };
    internal static readonly float[] Body2MulC    = { 2.00f, 1.50f, 3.00f };   // upper (intake) resonance / firing freq
    internal static readonly float[] Body2QC      = { 1.60f, 1.20f, 2.20f };
    internal static readonly float[] Body2WC      = { 0.60f, 0.55f, 0.95f };
    internal static readonly float[] ToneBaseC    = { 520f, 600f, 950f };       // tone low-pass: base + thr * span + rpm * k
    internal static readonly float[] ToneThrC     = { 5600f, 3400f, 3600f };
    internal static readonly float[] ToneRpmC     = { 0.16f, 0.16f, 0.30f };
    internal static readonly float[] EngGainC     = { 0.80f, 1.05f, 0.95f };
    internal static readonly float[] SpoolRpmC    = { 9000f, 5200f, 1f };       // revs where the turbo is fully spooled (own estimate)
    internal static readonly float[] WhistleLvlC  = { 0.017f, 0.018f, 0f };
    internal static readonly float[] WhistleBaseC = { 3100f, 3600f, 0f };
    internal static readonly float[] WhistleSpanC = { 3800f, 4800f, 0f };
    internal static readonly float[] ChatterLvlC  = { 0.03f, 0.06f, 0f };      // wastegate / bypass flutter on lift
    internal static readonly float[] CrackleThrC  = { 0.90f, 0.88f, 0.90f };    // higher = fewer pops (Noise() threshold)
    internal static readonly float[] CrackleRpmC  = { 0.45f, 0.55f, 0.60f };    // pops above this fraction of redline
    internal static readonly float[] IntakeC      = { 1.5f, 0.7f, 0.45f };       // induction roar (F3: open airbox howl)
    internal static readonly float[] LimHzC       = { 16f, 10f, 12f };          // rev-limiter bounces per second
    internal static readonly int[] DownPopsC      = { 3, 4, 3 };                // exhaust pops after a downshift (plus up to 2 random)
}
