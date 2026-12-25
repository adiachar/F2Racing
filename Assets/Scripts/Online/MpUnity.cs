// MpUnity.cs — the Unity side of the online account (Docs/MULTIPLAYER.md): HTTPS through UnityWebRequest, the phone
// keys in PlayerPrefs ("mp.*", Docs/SAVE-KEYS.md), and a timer tick. The logic itself is pure C# in Online/Net.
//  * Mp.Account: made on first use (the Multiplayer panel), never before, so a game that never opens it pays
//    nothing. Mp.Ready says whether this build knows its server.
//  * The server's address and client key come from Resources/mpserver.txt ("url" line, "key" line, then the Google web client ID), written by
//    the build from its settings; the repo holds none. Without the file, Ready is false and the panel stays as it is.
//  * MpTick runs only while a timer is waiting (a retry, the name check's pause) or the rooms' live link is up (the
//    multiplayer screens are open, or the player is in a room), and switches itself off after: no Update at all in a
//    single-player race.
//  * Rooms: MpRoomsNet on the real server (Android, desktop); the web build has no sockets, so its rooms stay off.
using System;
using System.Text;
using F2Online;
using UnityEngine;
using UnityEngine.Networking;

public static class Mp
{
    static MpAccount account;
    static bool read, ready;
    static string url = "", key = "", google = "";
    // the game's Google sign-in web client ID (public: it names the app, it opens nothing); the build's
    // MP_GOOGLE_CLIENT_ID replaces it
    const string GoogleWebClient = "340222501302-npkpr49jgkh9lmoedvdpjv9b7kldamsn.apps.googleusercontent.com";

    public static bool Ready { get { ReadServer(); return ready; } }

    // the Google sign-in web client ID (third line of mpserver.txt); "" = Google sign-in is off in this build
    public static string GoogleClientId { get { ReadServer(); return google; } }

    public static MpAccount Account
    {
        get
        {
            if (account == null) Make();
            return account;
        }
    }

    // rooms: the server's (MpRoomsNet) when this build knows its server, else none (MpRoomsOff); nothing made up is
    // shown to a player. TestRooms (screenshots only, DebugShots menu=mp) swaps in MpRoomsMock.
    static IMpRooms rooms;
    public static IMpRooms RoomsIfMade { get { return rooms; } }    // null until a multiplayer screen first asked (made lazily)
    static MpTick tick;
    public static bool TestRooms;
    public static IMpRooms Rooms
    {
        get
        {
            if (TestRooms) { if (!(rooms is MpRoomsMock)) rooms = new MpRoomsMock(Account.Client); return rooms; }
            if (rooms == null) rooms = MakeRooms();
            return rooms;
        }
    }

    // a fingerprint of every circuit's outline, heights and grid (FNV-1a over their numbers): two builds whose tracks
    // differ get different room versions (MpRoomsNet.Version). Worked out once, when the rooms are first made.
    internal static int CircuitsPrint()
    {
        uint h = 2166136261;
        void Num(double v) { long b = BitConverter.DoubleToInt64Bits(v); for (int k = 0; k < 8; k++) { h ^= (uint)(b & 0xff); h *= 16777619; b >>= 8; } }
        void Arr(double[,] a) { if (a == null) { Num(-1); return; } Num(a.GetLength(0)); Num(a.GetLength(1)); foreach (double v in a) Num(v); }
        foreach (var c in FormulaSim.Circuits.All)
        {
            foreach (char ch in FormulaSim.CircuitDef.OldId(c.id) + "|" + c.name) { h ^= ch; h *= 16777619; }   // (the id before Dec 20: unchanged print)
            Num(c.width); Num(c.gridOffset); Num(c.startAt); Num(c.layout); Num(c.pitSide);
            Num(c.curveSigma); Arr(c.lonlat); Arr(c.metric); Arr(c.elev); Arr(c.bank); Arr(c.curveFit);
        }
        return (int)(h & 0x7fffffff);
    }

    static IMpRooms MakeRooms()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        return new MpRoomsOff();                   // no threads or sockets on the web build
#else
        if (!Ready) return new MpRoomsOff();
        var acc = Account;
        var rt = new MpRealtime(acc.Client, () => new MpWebSocket());
        tick.Realtime = rt;
        var net = new MpRoomsNet(acc, rt);
        MpRoomsNet.Version = MpRoomsNet.Proto * 1000000 + CircuitsPrint() % 1000000;   // same tracks, same rooms
        net.TrackNameOf = i => i >= 0 && i < FormulaSim.Circuits.All.Length ? FormulaSim.Circuits.All[i].name : "";
        net.QuickTrack = QuickTrack;
        net.HideOnline = () => HideOnline;
        net.XpEarned = xp => MenuProfile.AddXp(xp);         // room races count for the player's level
        return net;
#endif
    }

    // a quick match's circuit when it has to make a room: any real circuit (never the test track)
    public static int QuickTrack()
    {
        var all = FormulaSim.Circuits.All;
        int n = 0;
        for (int i = 0; i < all.Length; i++) if (!MenuUI.Retired(i)) n++;
        int k = UnityEngine.Random.Range(0, Mathf.Max(1, n));
        for (int i = 0; i < all.Length; i++) if (!MenuUI.Retired(i) && k-- == 0) return i;
        return 0;
    }

    public static MpEvent[] Events { get { return MpRooms.Events; } }

    // player search, driver cards and friends (made on first use, like the account)
    static MpPlayers players;
    public static MpPlayers Players
    {
        get
        {
            if (players == null)
            {
                MpPlayers.StatusTitle = lv => MenuUI.StatusNames[MenuUI.StatusOf(lv)];
                players = new MpPlayers(Account.Client);
            }
            return players;
        }
    }
    // "appear offline" (Players page): kept on the phone, sent with each hello (Docs/SAVE-KEYS.md "mp.hide")
    // cached: read once, so OnGUI never hits PlayerPrefs (a JNI call on Android)
    static int hideOnline = -1;
    public static bool HideOnline
    {
        get { if (hideOnline < 0) hideOnline = PlayerPrefs.GetInt("mp.hide", 0) == 1 ? 1 : 0; return hideOnline == 1; }
        set
        {
            hideOnline = value ? 1 : 0;
            PlayerPrefs.SetInt("mp.hide", hideOnline);
            if (rooms is MpRoomsNet net) net.Hello();
        }
    }

    static void ReadServer()
    {
        if (read) return;
        read = true;
        var t = Resources.Load<TextAsset>("mpserver");
        if (t == null) return;
        var lines = t.text.Split('\n');
        url = lines.Length > 0 ? lines[0].Trim().TrimEnd('/') : "";
        key = lines.Length > 1 ? lines[1].Trim() : "";
        google = lines.Length > 2 ? lines[2].Trim() : "";
        if (google.Length == 0) google = GoogleWebClient;
        ready = url.StartsWith("https://") || url.StartsWith("http://");
        Resources.UnloadAsset(t);
    }

    // the account's keys (sign-in keys out of Android backups: MpPrefs below); one for the game, made on first use
    static MpPrefs store;
    public static IMpStore Store { get { if (store == null) store = new MpPrefs(); return store; } }
    // this phone has a racer (its sign-in key is saved)
    public static bool HasRacer { get { return Store.Get(MpAccount.KDevice).Length > 0; } }

    static void Make()
    {
        ReadServer();
        var cfg = new MpConfig { Url = url, ServerKey = key };
        var go = new GameObject("MpTick");
        UnityEngine.Object.DontDestroyOnLoad(go);
        tick = go.AddComponent<MpTick>();
        go.AddComponent<MpPause>();
        tick.enabled = false;
        var client = new MpClient(new MpUnityHttp(), cfg, () => Time.realtimeSinceStartupAsDouble);
        tick.Client = client;
        var t = tick;
        client.Wake = () => { if (t != null) t.enabled = true; };
        account = new MpAccount(client, Store);
        MpSettingsSync.Hook(account);               // settings travel with the account (MpSettingsSync.cs)
    }
}

public sealed class MpTick : MonoBehaviour
{
    internal MpClient Client;
    internal MpRealtime Realtime;

    void Update()
    {
        if (Client == null) { enabled = false; return; }
        if (Realtime != null) Realtime.Poll();
        Client.Tick();
        if (!Client.HasTimers && (Realtime == null || !Realtime.Active)) enabled = false;
    }
}

// the game going to the background and back: player search shows the driver offline meanwhile (mp_hello {away}), and
// changed settings go to the account (MpSettingsSync).
// No Update: Unity calls this only when the app pauses or resumes.
public sealed class MpPause : MonoBehaviour
{
    void OnApplicationPause(bool paused)
    {
        if (Mp.RoomsIfMade is MpRoomsNet net) net.Hello(paused);
        if (paused) MpSettingsSync.Paused();
    }
}

sealed class MpUnityHttp : IMpHttp
{
    public void Send(string method, string url, string auth, string body, int timeoutSec, Action<int, string> done)
    {
        var req = new UnityWebRequest(url, method);
        req.downloadHandler = new DownloadHandlerBuffer();
        if (body != null)
        {
            req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
            req.SetRequestHeader("Content-Type", "application/json");
        }
        if (!string.IsNullOrEmpty(auth)) req.SetRequestHeader("Authorization", auth);
        req.timeout = timeoutSec;
        req.SendWebRequest().completed += op =>
        {
            int status = req.result == UnityWebRequest.Result.ConnectionError ? 0 : (int)req.responseCode;
            string text = req.downloadHandler != null ? req.downloadHandler.text : "";
            req.Dispose();
            done(status, text ?? "");
        };
    }
}

// the account's keys on the phone. The sign-in keys (phone key, session, refresh token, ...) are kept out of Android's
// backups (Dec 22 audit: Google's auto backup copied PlayerPrefs, and so a working login): on Android they live in
// "mp.keys" in the app's no-backup folder (Context.getNoBackupFilesDir), Net/MpKeyFile.cs, which also moves an older
// build's keys out of PlayerPrefs without ever losing them. The profile and the rest stay in PlayerPrefs; WebGL and the
// editor keep everything in PlayerPrefs. Made once; nothing here runs during a race.
sealed class MpPrefs : IMpStore
{
    static readonly string[] Secret = { MpAccount.KDevice, MpAccount.KToken, MpAccount.KRefresh, MpAccount.KRelink, MpAccount.KGuest };
    readonly IMpStore store;

    public MpPrefs()
    {
        IMpStore plain = new Plain();
        store = plain;
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using (var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var act = up.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var dir = act.Call<AndroidJavaObject>("getNoBackupFilesDir"))
                store = new MpKeyFile(System.IO.Path.Combine(dir.Call<string>("getAbsolutePath"), "mp.keys"), plain, Secret);
        }
        catch (Exception e) { Debug.LogWarning("[Mp] no-backup keys off: " + e.Message); store = plain; }
#endif
    }

    public string Get(string k) { return store.Get(k); }
    public void Set(string k, string v) { store.Set(k, v); }
    public void Delete(string k) { store.Delete(k); }
    public void Save() { store.Save(); }

    sealed class Plain : IMpStore
    {
        public string Get(string k) { return PlayerPrefs.GetString(k, ""); }
        public void Set(string k, string v) { PlayerPrefs.SetString(k, v); }
        public void Delete(string k) { PlayerPrefs.DeleteKey(k); }
        public void Save() { PlayerPrefs.Save(); }
    }
}
