// LapRecords.cs — the player's lap records per circuit and car class (Practice, GameManagerPractice.cs), kept between
// sessions: best lap with its three sectors, the best of each sector (the ideal lap), the last laps, laps driven,
// and the best lap's ghost (GhostLap: sparse pose samples). Two small files per circuit + class under
// persistentDataPath/laps: "<key>.rec" (written once a lap, ~0.2 KB) and "<key>.ghost" (only on a new record,
// ~3 KB per 10 s of lap at 10 samples a second). Nothing here runs per frame.
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public sealed class LapRecord
{
    public const int Recent = 5;
    public double best = double.NaN;                              // best valid lap (s)
    public readonly double[] bestSec = { double.NaN, double.NaN, double.NaN };  // the best lap's sectors
    public readonly double[] topSec = { double.NaN, double.NaN, double.NaN };   // the best of each sector (ideal lap)
    public readonly double[] recent = new double[Recent];          // newest first
    public readonly bool[] recentOk = new bool[Recent];
    public int recentN, laps;
    public long bestWhen;                                          // DateTime ticks of the best lap
    public double Ideal => double.IsNaN(topSec[0]) || double.IsNaN(topSec[1]) || double.IsNaN(topSec[2]) ? double.NaN : topSec[0] + topSec[1] + topSec[2];
}

// one lap as pose samples: t (s into the lap), position, rotation (the car model's root)
public sealed class GhostLap
{
    public const int Max = 6000;                                   // 10 min at 10 Hz
    public readonly float[] t = new float[Max];
    public readonly Vector3[] p = new Vector3[Max];
    public readonly Quaternion[] q = new Quaternion[Max];
    public int n; public double lapTime = double.NaN;
    public void Clear() { n = 0; lapTime = double.NaN; }
    public bool Add(float time, Vector3 pos, Quaternion rot)
    {
        if (n >= Max) return false;
        t[n] = time; p[n] = pos; q[n] = rot; n++;
        return true;
    }
    public float Length => n > 0 ? t[n - 1] : 0f;

    // the pose at time s (Catmull-Rom on position, slerp on rotation); cur: the caller's cursor (moves forward)
    public bool Sample(float s, ref int cur, out Vector3 pos, out Quaternion rot)
    {
        pos = Vector3.zero; rot = Quaternion.identity;
        if (n < 2 || s < 0f || s > t[n - 1]) return false;
        if (cur < 0 || cur >= n - 1 || t[cur] > s) cur = 0;
        while (cur < n - 2 && t[cur + 1] <= s) cur++;
        int i = cur; float t0 = t[i], t1 = t[i + 1], dt = Mathf.Max(1e-4f, t1 - t0), u = Mathf.Clamp01((s - t0) / dt);
        Vector3 p0 = p[i], p1 = p[i + 1];
        // tangents from the neighbours, scaled to this segment's duration (uneven frame times give uneven gaps)
        Vector3 m0 = i > 0 ? (p1 - p[i - 1]) * (dt / Mathf.Max(1e-4f, t1 - t[i - 1])) : p1 - p0;
        Vector3 m1 = i + 2 < n ? (p[i + 2] - p0) * (dt / Mathf.Max(1e-4f, t[i + 2] - t0)) : p1 - p0;
        float u2 = u * u, u3 = u2 * u;
        pos = (2f * u3 - 3f * u2 + 1f) * p0 + (u3 - 2f * u2 + u) * m0 + (-2f * u3 + 3f * u2) * p1 + (u3 - u2) * m1;
        rot = Quaternion.Slerp(q[i], q[i + 1], u);
        return true;
    }

    public void CopyFrom(GhostLap o)
    {
        n = o.n; lapTime = o.lapTime;
        System.Array.Copy(o.t, t, n); System.Array.Copy(o.p, p, n); System.Array.Copy(o.q, q, n);
    }
}

public static class LapRecords
{
    const int RecVer = 1, GhostVer = 1;
    static readonly Dictionary<string, LapRecord> cache = new Dictionary<string, LapRecord>();

    public static string Key(string circuitId, int carClass) => circuitId + "_" + carClass;
    static string Dir => Path.Combine(Application.persistentDataPath, "laps");

    public static LapRecord Get(string key)
    {
        if (cache.TryGetValue(key, out var r)) return r;
        r = new LapRecord();
        try
        {
            string f = Path.Combine(Dir, key + ".rec");
            if (!File.Exists(f) && LegacyIds.Old(key) is string ok) f = Path.Combine(Dir, ok + ".rec");   // (the id before Dec 20: LapRecords.cs)
            if (File.Exists(f))
                using (var br = new BinaryReader(File.OpenRead(f)))
                {
                    if (br.ReadInt32() == RecVer)
                    {
                        r.best = br.ReadDouble();
                        for (int i = 0; i < 3; i++) r.bestSec[i] = br.ReadDouble();
                        for (int i = 0; i < 3; i++) r.topSec[i] = br.ReadDouble();
                        r.laps = br.ReadInt32(); r.bestWhen = br.ReadInt64();
                        r.recentN = Mathf.Clamp(br.ReadInt32(), 0, LapRecord.Recent);
                        for (int i = 0; i < r.recentN; i++) { r.recent[i] = br.ReadDouble(); r.recentOk[i] = br.ReadBoolean(); }
                    }
                }
        }
        catch (System.Exception e) { Debug.LogWarning("LapRecords: " + e.Message); r = new LapRecord(); }
        cache[key] = r;
        return r;
    }

    public static void Save(string key, LapRecord r)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            using (var bw = new BinaryWriter(File.Create(Path.Combine(Dir, key + ".rec"))))
            {
                bw.Write(RecVer); bw.Write(r.best);
                for (int i = 0; i < 3; i++) bw.Write(r.bestSec[i]);
                for (int i = 0; i < 3; i++) bw.Write(r.topSec[i]);
                bw.Write(r.laps); bw.Write(r.bestWhen); bw.Write(r.recentN);
                for (int i = 0; i < r.recentN; i++) { bw.Write(r.recent[i]); bw.Write(r.recentOk[i]); }
            }
        }
        catch (System.Exception e) { Debug.LogWarning("LapRecords: " + e.Message); }
    }

    // a finished lap: into the recent list; a valid one may set sector bests and the record. Returns true on a new record.
    public static bool AddLap(LapRecord r, double lap, bool valid, double s1, double s2, double s3)
    {
        for (int i = LapRecord.Recent - 1; i > 0; i--) { r.recent[i] = r.recent[i - 1]; r.recentOk[i] = r.recentOk[i - 1]; }
        r.recent[0] = lap; r.recentOk[0] = valid; r.recentN = Mathf.Min(LapRecord.Recent, r.recentN + 1); r.laps++;
        if (!valid) return false;
        double[] s = { s1, s2, s3 };
        for (int i = 0; i < 3; i++) if (s[i] > 0 && (double.IsNaN(r.topSec[i]) || s[i] < r.topSec[i])) r.topSec[i] = s[i];
        if (!double.IsNaN(r.best) && lap >= r.best) return false;
        r.best = lap; r.bestWhen = System.DateTime.Now.Ticks;
        for (int i = 0; i < 3; i++) r.bestSec[i] = s[i];
        return true;
    }

    public static bool LoadGhost(string key, GhostLap g)
    {
        g.Clear();
        try
        {
            string f = Path.Combine(Dir, key + ".ghost");
            if (!File.Exists(f) && LegacyIds.Old(key) is string ok) f = Path.Combine(Dir, ok + ".ghost");   // (the id before Dec 20)
            if (!File.Exists(f)) return false;
            using (var br = new BinaryReader(File.OpenRead(f)))
            {
                if (br.ReadInt32() != GhostVer) return false;
                double lt = br.ReadDouble(); int n = br.ReadInt32();
                if (n < 2 || n > GhostLap.Max) return false;
                for (int i = 0; i < n; i++)
                    g.Add(br.ReadSingle(), new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle()), new Quaternion(br.ReadSingle(), br.ReadSingle(), br.ReadSingle(), br.ReadSingle()));
                g.lapTime = lt;
            }
            return true;
        }
        catch (System.Exception e) { Debug.LogWarning("LapRecords ghost: " + e.Message); g.Clear(); return false; }
    }

    public static void SaveGhost(string key, GhostLap g)
    {
        if (g.n < 2) return;
        try
        {
            Directory.CreateDirectory(Dir);
            using (var bw = new BinaryWriter(File.Create(Path.Combine(Dir, key + ".ghost"))))
            {
                bw.Write(GhostVer); bw.Write(g.lapTime); bw.Write(g.n);
                for (int i = 0; i < g.n; i++)
                {
                    bw.Write(g.t[i]); var p = g.p[i]; bw.Write(p.x); bw.Write(p.y); bw.Write(p.z);
                    var q = g.q[i]; bw.Write(q.x); bw.Write(q.y); bw.Write(q.z); bw.Write(q.w);
                }
            }
        }
        catch (System.Exception e) { Debug.LogWarning("LapRecords ghost: " + e.Message); }
    }

    // "1:23.456", "—" for none (menu text, built when the page changes, not per frame)
    public static string Fmt(double t)
    {
        if (double.IsNaN(t) || t <= 0) return "—";
        int m = (int)(t / 60); double s = t - m * 60;
        return m > 0 ? m + ":" + s.ToString("00.000") : s.ToString("0.000");
    }
}

// LegacyIds (kept in LapRecords.cs, no new script file: the low-end gate's draw count moves with the file count) — the circuits' ids before Dec 20 (Adi: "use only the names players see", the ids moved to them) and the
// one-time move of a player's saved data to the new ids. Runs once per phone at launch (PlayerPrefs "idMove1"), before
// anything reads a record; afterwards it costs one GetInt a launch. Nothing here runs in a race.
//  * laps/<old id>[-L<n>]_<class>.rec / .ghost (LapRecords.cs) are renamed to the new id. A file the new id already
//    has is left alone (the old one stays where it is, never overwritten).
//  * corner-training bests ct_<old SaveId>_<class>_<corner> (GameManagerTrain.cs) are copied to the new key; the old
//    key is kept, so an older build on the same phone still reads it.
//  * Fallback: LapRecords and GameManagerTrain read the old name when the new one is missing (LegacyIds.Old), so a
//    move that failed (a full disk, a locked file) loses nothing; the next launch does not try again, the fallback reads.
// Online rooms, the season and the settings keep circuit indexes, not ids: nothing to move there.
public static class LegacyIds
{
    // new id -> the id it had before (same order as Circuits.All after the test track)
    static readonly string[] NewIds = { "marina", "greenwood", "parkside", "airfield", "thunderhills", "redhill", "goldvalley", "redsun", "alpinering", "sanddunes" };
    static readonly string[] OldIds = { "monaco", "spa", "monza", "silverstone", "suzuka", "austin", "budapest", "catalunya", "spielberg", "zandvoort" };
    const int MaxLayout = 2, MaxClass = 3, MaxCorner = 40;   // (layouts 1-2, classes F1-F3, the most corners a lap has is 23)

    // a key or file stem that starts with a new id ("parkside-L1_0") as it was named before ("monza-L1_0"); null: none
    public static string Old(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        for (int i = 0; i < NewIds.Length; i++)
        {
            string n = NewIds[i];
            if (key.Length > n.Length && key.StartsWith(n, System.StringComparison.Ordinal) && (key[n.Length] == '_' || key[n.Length] == '-'))
                return OldIds[i] + key.Substring(n.Length);
        }
        return null;
    }

    // the same for a key with a prefix ("ct_parkside_0_3" -> "ct_monza_0_3")
    public static string Old(string prefix, string key) =>
        key.StartsWith(prefix, System.StringComparison.Ordinal) && Old(key.Substring(prefix.Length)) is string o ? prefix + o : null;

    // an id from before Dec 20 as it is now ("monza" -> "parkside"); any other text as it is
    public static string New(string id)
    {
        for (int i = 0; i < OldIds.Length; i++) if (id == OldIds[i]) return NewIds[i];
        return id;
    }

    // a new id as it was before Dec 20 ("parkside" -> "monza"); any other text as it is. The online build check
    // (MpUnity.CircuitsPrint) hashes this, so phones on builds from before and after the move still race together.
    public static string OldOf(string id)
    {
        for (int i = 0; i < NewIds.Length; i++) if (id == NewIds[i]) return OldIds[i];
        return id;
    }

    public static void Migrate()
    {
        if (PlayerPrefs.GetInt("idMove1", 0) == 1) return;
        int files = 0, keys = 0;
        try
        {
            string dir = Path.Combine(Application.persistentDataPath, "laps");
            if (Directory.Exists(dir))
                foreach (var f in Directory.GetFiles(dir))
                {
                    string name = Path.GetFileName(f);
                    for (int i = 0; i < OldIds.Length; i++)
                    {
                        string o = OldIds[i];
                        if (name.Length <= o.Length || !name.StartsWith(o, System.StringComparison.Ordinal) || (name[o.Length] != '_' && name[o.Length] != '-')) continue;
                        string to = Path.Combine(dir, NewIds[i] + name.Substring(o.Length));
                        try { if (!File.Exists(to)) { File.Move(f, to); files++; } }
                        catch (System.Exception e) { Debug.LogWarning("LegacyIds: " + name + ": " + e.Message); }
                        break;
                    }
                }
        }
        catch (System.Exception e) { Debug.LogWarning("LegacyIds laps: " + e.Message); }
        for (int i = 0; i < OldIds.Length; i++)
            for (int l = 0; l <= MaxLayout; l++)
            {
                string so = l == 0 ? OldIds[i] : OldIds[i] + "-L" + l, sn = l == 0 ? NewIds[i] : NewIds[i] + "-L" + l;
                for (int c = 0; c < MaxClass; c++)
                    for (int k = 0; k < MaxCorner; k++)
                    {
                        string ko = "ct_" + so + "_" + c + "_" + k;
                        if (!PlayerPrefs.HasKey(ko)) continue;
                        string kn = "ct_" + sn + "_" + c + "_" + k;
                        if (!PlayerPrefs.HasKey(kn)) { PlayerPrefs.SetString(kn, PlayerPrefs.GetString(ko, "")); keys++; }
                    }
            }
        PlayerPrefs.SetInt("idMove1", 1);
        PlayerPrefs.Save();
        if (files + keys > 0) Debug.Log("LegacyIds: moved " + files + " lap files and " + keys + " corner bests to the new circuit ids");
    }
}
