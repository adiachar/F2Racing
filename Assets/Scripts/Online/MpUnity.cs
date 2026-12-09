// MpUnity.cs — the Unity side of the online account (Docs/MULTIPLAYER.md): HTTPS through UnityWebRequest, the phone
// keys in PlayerPrefs ("mp.*", Docs/SAVE-KEYS.md), and a timer tick. The logic itself is pure C# in Online/Net.
//  * Mp.Account: made on first use (the Multiplayer panel), never before, so a game that never opens it pays
//    nothing. Mp.Ready says whether this build knows its server.
//  * The server's address and client key come from Resources/mpserver.txt ("url" line, then "key" line), written by
//    the build from its settings; the repo holds none. Without the file, Ready is false and the panel stays as it is.
//  * MpTick runs only while a timer is waiting (a retry, the name check's pause) and switches itself off after:
//    no Update at all in a race.
using System;
using System.Text;
using F2Online;
using UnityEngine;
using UnityEngine.Networking;

public static class Mp
{
    static MpAccount account;
    static bool read, ready;
    static string url = "", key = "";

    public static bool Ready { get { ReadServer(); return ready; } }

    public static MpAccount Account
    {
        get
        {
            if (account == null) Make();
            return account;
        }
    }

    // rooms: none (MpRoomsOff) until the server's rooms are live; nothing made up is shown to a player. TestRooms
    // (screenshots only, DebugShots menu=mp) swaps in MpRoomsMock.
    static IMpRooms rooms;
    public static bool TestRooms;
    public static IMpRooms Rooms
    {
        get
        {
            if (rooms == null || (TestRooms && !(rooms is MpRoomsMock))) rooms = TestRooms ? (IMpRooms)new MpRoomsMock(Account.Client) : new MpRoomsOff();
            return rooms;
        }
    }

    public static MpEvent[] Events { get { return MpRooms.Events; } }

    static void ReadServer()
    {
        if (read) return;
        read = true;
        var t = Resources.Load<TextAsset>("mpserver");
        if (t == null) return;
        var lines = t.text.Split('\n');
        url = lines.Length > 0 ? lines[0].Trim().TrimEnd('/') : "";
        key = lines.Length > 1 ? lines[1].Trim() : "";
        ready = url.StartsWith("https://") || url.StartsWith("http://");
        Resources.UnloadAsset(t);
    }

    static void Make()
    {
        ReadServer();
        var cfg = new MpConfig { Url = url, ServerKey = key };
        var go = new GameObject("MpTick");
        UnityEngine.Object.DontDestroyOnLoad(go);
        var tick = go.AddComponent<MpTick>();
        tick.enabled = false;
        var client = new MpClient(new MpUnityHttp(), cfg, () => Time.realtimeSinceStartupAsDouble);
        tick.Client = client;
        client.Wake = () => { if (tick != null) tick.enabled = true; };
        account = new MpAccount(client, new MpPrefs());
    }
}

public sealed class MpTick : MonoBehaviour
{
    internal MpClient Client;

    void Update()
    {
        if (Client == null) { enabled = false; return; }
        Client.Tick();
        if (!Client.HasTimers) enabled = false;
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

sealed class MpPrefs : IMpStore
{
    public string Get(string k) { return PlayerPrefs.GetString(k, ""); }
    public void Set(string k, string v) { PlayerPrefs.SetString(k, v); }
    public void Delete(string k) { PlayerPrefs.DeleteKey(k); }
    public void Save() { PlayerPrefs.Save(); }
}
