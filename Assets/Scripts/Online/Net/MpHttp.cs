// MpHttp.cs — what the online code needs from the platform, as two small interfaces, so Online/Net stays pure C#:
//  * IMpHttp: one HTTPS request. The game's version uses UnityWebRequest (Online/MpUnity.cs); NetCheck uses HttpClient.
//    `done` must be called exactly once, on the game's main thread, with the HTTP status (0 = no answer: no network,
//    timeout, DNS) and the body text.
//  * IMpStore: a few strings kept on the phone (the game's version: PlayerPrefs, keys "mp.*", Docs/SAVE-KEYS.md).
using System;

namespace F2Online
{
    public interface IMpHttp
    {
        // method: "GET" / "POST" / "DELETE"; auth: the whole Authorization header value; body: JSON or null
        void Send(string method, string url, string auth, string body, int timeoutSec, Action<int, string> done);
    }

    public interface IMpStore
    {
        string Get(string key);            // "" when not set
        void Set(string key, string value);
        void Delete(string key);
        void Save();                       // write to disk now (after a sign-in, so a crash doesn't lose it)
    }
}
