// GuideVoice.cs — the track guide's narrator (Adi, Dec 17: "a woman voice explaining the tracks"; voice A).
// One pack per circuit, Resources/Guide/<circuit id>.bytes (Tools/Voice/make_guide.py: CMT1, 16 kHz IMA ADPCM, a clip
// for the lap and one per turn). The pack is loaded when the guide opens a circuit and let go when the page closes; a
// clip is decoded into its own AudioClip when it is asked for (a tap, never per frame). Nothing runs in a race.
using System.Collections.Generic;
using UnityEngine;

public static class GuideVoice
{
    public static bool Muted { get => PlayerPrefs.GetInt("guide_voice_off", 0) != 0; set => PlayerPrefs.SetInt("guide_voice_off", value ? 1 : 0); }

    static string packFor; static byte[] pack; static int packStart, rate;
    static readonly Dictionary<string, int> clipOf = new Dictionary<string, int>(32);
    static readonly List<int> clipAt = new List<int>(32), clipLen = new List<int>(32);
    static AudioSource src; static AudioClip clip;
    static readonly int[] StepTab = {
        7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60, 66, 73, 80, 88, 97, 107, 118,
        130, 143, 157, 173, 190, 209, 230, 253, 279, 307, 337, 371, 408, 449, 494, 544, 598, 658, 724, 796, 876, 963, 1060,
        1166, 1282, 1411, 1552, 1707, 1878, 2066, 2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358, 5894, 6484,
        7132, 7845, 8630, 9493, 10442, 11487, 12635, 13899, 15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794, 32767 };
    static readonly int[] IdxTab = { -1, -1, -1, -1, 2, 4, 6, 8 };
    static readonly string[] TurnKey = MakeTurnKeys();
    static string[] MakeTurnKeys() { var a = new string[40]; for (int i = 0; i < a.Length; i++) a[i] = "t" + (i + 1); return a; }

    public static bool Speaking => src != null && src.isPlaying;

    // the circuit's pack (no-op when it is already loaded); false: none for it
    public static bool Open(string circuitId)
    {
        if (packFor == circuitId) return pack != null;
        Close(); packFor = circuitId;
        var ta = Resources.Load<TextAsset>("Guide/" + circuitId);
        if (ta == null) return false;
        var b = ta.bytes; Resources.UnloadAsset(ta);
        if (b.Length < 12 || b[0] != 'C' || b[1] != 'M' || b[2] != 'T' || b[3] != '1') return false;
        rate = System.BitConverter.ToInt32(b, 4); int count = System.BitConverter.ToInt32(b, 8), p = 12;
        for (int i = 0; i < count; i++)
        {
            int nl = b[p++]; string name = System.Text.Encoding.ASCII.GetString(b, p, nl); p += nl;
            clipOf[name] = clipAt.Count; clipLen.Add(System.BitConverter.ToInt32(b, p)); clipAt.Add(System.BitConverter.ToInt32(b, p + 4)); p += 8;
        }
        packStart = p; pack = b;
        return true;
    }

    // the page closed: stop, and let the pack and the clip go
    public static void Close()
    {
        Stop();
        if (clip != null) { Object.Destroy(clip); clip = null; }
        pack = null; packFor = null; clipOf.Clear(); clipAt.Clear(); clipLen.Clear();
    }

    public static void Stop() { if (src != null && src.isPlaying) src.Stop(); }

    public static void PlayLap() => Play("lap");
    public static void PlayTurn(int k) { if (k >= 0 && k < TurnKey.Length) Play(TurnKey[k]); }

    static void Play(string name)
    {
        Stop();
        if (Muted || pack == null || !clipOf.TryGetValue(name, out int c)) return;
        int n = clipLen[c], off = packStart + clipAt[c], pred = 0, ix = 0;
        var buf = new float[n];
        for (int i = 0; i < n; i++)
        {
            int code = (pack[off + (i >> 1)] >> ((i & 1) << 2)) & 15;
            int step = StepTab[ix], dq = step >> 3;
            if ((code & 4) != 0) dq += step;
            if ((code & 2) != 0) dq += step >> 1;
            if ((code & 1) != 0) dq += step >> 2;
            pred = (code & 8) != 0 ? pred - dq : pred + dq;
            if (pred > 32767) pred = 32767; else if (pred < -32768) pred = -32768;
            ix += IdxTab[code & 7]; if (ix < 0) ix = 0; else if (ix > 88) ix = 88;
            buf[i] = pred * (1f / 32768f);
        }
        if (clip != null) Object.Destroy(clip);
        clip = AudioClip.Create("GuideVoice", n, 1, rate, false);
        clip.SetData(buf, 0);
        if (src == null)
        {
            var go = new GameObject("GuideVoice") { hideFlags = HideFlags.HideAndDontSave };
            Object.DontDestroyOnLoad(go);
            src = go.AddComponent<AudioSource>();
            src.playOnAwake = false; src.loop = false; src.spatialBlend = 0f; src.dopplerLevel = 0f; src.priority = 0; src.bypassReverbZones = true;
        }
        src.clip = clip; src.volume = 1f; src.Play();
    }
}
