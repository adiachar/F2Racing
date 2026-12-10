// MpClient.cs — the game's link to the online server (Nakama's REST API), Docs/MULTIPLAYER.md. Pure C#, no Unity.
//  * Sessions: a sign-in gives a token (2 h) and a refresh token (30 days). A call made with a token that is about
//    to run out refreshes it first; a call the server answers 401 refreshes once and is sent again; when the refresh
//    is refused too, ReSignIn (MpAccount: the phone's device key) gets a new session, once. Calls that arrive while a
//    refresh is on its way wait for it (one refresh, not one per call).
//  * Weak network: a call with no answer (status 0: no network, timeout) or a 502/503/504 is sent again after ~1 s
//    and ~3 s (a little random, so a crowd of phones coming back after a network drop doesn't arrive at the same
//    moment). Every call here may be sent twice: the server's calls are written for that (a name claim that already
//    went through answers "yours").
//  * Timers: After(sec, fn) runs fn from Tick(); Busy says whether anything is pending, so the game ticks this only
//    while a menu waits for an answer (nothing runs in a race).
using System;
using System.Collections.Generic;
using System.Text;

namespace F2Online
{
    public sealed class MpConfig
    {
        public string Url = "http://127.0.0.1:7350";   // the server, no trailing slash
        public string ServerKey = "defaultkey";        // Nakama's client key (public by design, in every game copy)
        public int TimeoutSec = 10;
    }

    public struct MpResult
    {
        public int Status;      // HTTP status; 0 = no answer
        public string Body;
        public object Json;     // the body parsed, or null
        public bool Ok { get { return Status >= 200 && Status < 300; } }
        public bool NoNet { get { return Status == 0 || Status == 502 || Status == 503 || Status == 504; } }
        public static MpResult Of(int status, string body)
        {
            return new MpResult { Status = status, Body = body ?? "", Json = string.IsNullOrEmpty(body) ? null : MpJson.TryParse(body) };
        }
    }

    // a signed-in session; the times are read from the token itself
    public sealed class MpSession
    {
        public string Token = "", Refresh = "", UserId = "";
        public long Exp, RefreshExp;    // unix seconds

        public static MpSession From(string token, string refresh)
        {
            var s = new MpSession { Token = token ?? "", Refresh = refresh ?? "" };
            var c = Claims(s.Token);
            s.Exp = (long)MpJson.Num(c, "exp");
            s.UserId = MpJson.Str(c, "uid");
            s.RefreshExp = (long)MpJson.Num(Claims(s.Refresh), "exp");
            return s;
        }

        public bool Fresh(long now) { return Token.Length > 0 && Exp - now > 60; }
        public bool CanRefresh(long now) { return Refresh.Length > 0 && RefreshExp - now > 60; }

        // the claims of a JWT (not checked here: the server checks its own tokens), or null
        public static object Claims(string jwt)
        {
            if (string.IsNullOrEmpty(jwt)) return null;
            int a = jwt.IndexOf('.'), b = a < 0 ? -1 : jwt.IndexOf('.', a + 1);
            if (b < 0) return null;
            string p = jwt.Substring(a + 1, b - a - 1).Replace('-', '+').Replace('_', '/');
            while (p.Length % 4 != 0) p += "=";
            try { return MpJson.TryParse(Encoding.UTF8.GetString(Convert.FromBase64String(p))); }
            catch (FormatException) { return null; }
        }
    }

    public sealed class MpClient
    {
        readonly IMpHttp http;
        public readonly MpConfig Config;
        public MpSession Session;
        public Action<MpSession> SessionChanged;          // keep the new session (MpAccount saves it)
        public Action<Action<int>> ReSignIn;              // get a session from scratch: 200, 0 (no network) or 401
        public Func<long> UnixNow = () => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        public Func<double> Clock;                        // seconds, never going back (the game: real time since start)
        public Action Wake;                               // something is pending: start ticking
        readonly Random rnd = new Random();

        public MpClient(IMpHttp http, MpConfig config, Func<double> clock)
        {
            this.http = http; Config = config; Clock = clock;
        }

        // ---- timers ----
        struct Timer { public double Due; public Action Fn; public int Id; }
        readonly List<Timer> timers = new List<Timer>();
        int inFlight, timerSeq;
        public bool Busy { get { return timers.Count > 0 || inFlight > 0; } }
        public bool HasTimers { get { return timers.Count > 0; } }

        public int After(double sec, Action fn)
        {
            int id = ++timerSeq;
            timers.Add(new Timer { Due = Clock() + sec, Fn = fn, Id = id });
            if (Wake != null) Wake();
            return id;
        }

        public void Cancel(int id)
        {
            for (int i = timers.Count - 1; i >= 0; i--) if (timers[i].Id == id) timers.RemoveAt(i);
        }

        public void CancelAll() { timers.Clear(); }

        public void Tick()
        {
            if (timers.Count == 0) return;
            double now = Clock();
            for (int i = 0; i < timers.Count; i++)
            {
                if (timers[i].Due > now) continue;
                var fn = timers[i].Fn;
                timers.RemoveAt(i); i--;
                fn();                                     // may add timers: they are checked on a later tick
            }
        }

        // ---- calls ----
        string Basic()
        {
            return "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(Config.ServerKey + ":"));
        }

        // one request with the weak-network retries
        void Send(string method, string path, Func<string> auth, string body, Action<MpResult> done, int attempt = 0)
        {
            inFlight++;
            http.Send(method, Config.Url + path, auth(), body, Config.TimeoutSec, (status, text) =>
            {
                inFlight--;
                var r = MpResult.Of(status, text);
                if (r.NoNet && attempt < 2)
                {
                    double wait = (attempt == 0 ? 1.0 : 3.0) * (0.75 + 0.5 * rnd.NextDouble());
                    After(wait, () => Send(method, path, auth, body, done, attempt + 1));
                    return;
                }
                done(r);
            });
        }

        void TakeSession(MpResult r)
        {
            Session = MpSession.From(MpJson.Str(r.Json, "token"), MpJson.Str(r.Json, "refresh_token"));
            if (SessionChanged != null) SessionChanged(Session);
        }

        // sign in with the phone's own key (create: make the account if it doesn't exist)
        public void AuthDevice(string deviceId, bool create, Action<MpResult> done)
        {
            Send("POST", "/v2/account/authenticate/device?create=" + (create ? "true" : "false"), Basic,
                new MpJson.W().Add("id", deviceId).Done(), r => { if (r.Ok) TakeSession(r); done(r); });
        }

        // sign in with a Google ID token (from the phone's Google sign-in)
        public void AuthGoogle(string idToken, bool create, Action<MpResult> done)
        {
            Send("POST", "/v2/account/authenticate/google?create=" + (create ? "true" : "false"), Basic,
                new MpJson.W().Add("token", idToken).Done(), r => { if (r.Ok) TakeSession(r); done(r); });
        }

        public void Refresh(Action<MpResult> done)
        {
            if (Session == null || Session.Refresh.Length == 0) { done(MpResult.Of(401, "")); return; }
            Send("POST", "/v2/account/session/refresh", Basic,
                new MpJson.W().Add("token", Session.Refresh).Done(), r => { if (r.Ok) TakeSession(r); done(r); });
        }

        // a session that is good for at least a minute: then(200), or then(0) with no network, then(401) when the
        // server won't give one (signed out)
        readonly List<Action<int>> waiting = new List<Action<int>>();
        bool renewing;

        public void EnsureSession(Action<int> then, bool force = false)
        {
            long now = UnixNow();
            if (!force && Session != null && Session.Fresh(now)) { then(200); return; }
            waiting.Add(then);
            if (renewing) return;
            renewing = true;
            Action<int> finish = status =>
            {
                renewing = false;
                var w = waiting.ToArray(); waiting.Clear();
                foreach (var f in w) f(status);
            };
            Action fromScratch = () =>
            {
                if (ReSignIn == null) { finish(401); return; }
                ReSignIn(finish);
            };
            if (Session != null && Session.CanRefresh(now))
                Refresh(r => { if (r.Ok) finish(200); else if (r.NoNet) finish(0); else fromScratch(); });
            else fromScratch();
        }

        string Bearer() { return Session == null ? "" : "Bearer " + Session.Token; }

        // a call with the session: refreshed first when it's about to run out, and once more on a 401
        public void Call(string method, string path, string body, Action<MpResult> done)
        {
            EnsureSession(st =>
            {
                if (st != 200) { done(MpResult.Of(st, "")); return; }
                Send(method, path, Bearer, body, r =>
                {
                    if (r.Status != 401) { done(r); return; }
                    EnsureSession(st2 =>
                    {
                        if (st2 != 200) { done(MpResult.Of(st2, "")); return; }
                        Send(method, path, Bearer, body, done);
                    }, true);
                });
            });
        }

        // one of the server's RPCs (Server/nakama/src/main.ts): JSON in, JSON out
        public void Rpc(string id, string json, Action<MpResult> done)
        {
            Call("POST", "/v2/rpc/" + id + "?unwrap=true", json ?? "{}", done);
        }

        public void LinkGoogle(string idToken, Action<MpResult> done)
        {
            Call("POST", "/v2/account/link/google", new MpJson.W().Add("token", idToken).Done(), done);
        }

        public void LinkDevice(string deviceId, Action<MpResult> done)
        {
            Call("POST", "/v2/account/link/device", new MpJson.W().Add("id", deviceId).Done(), done);
        }

        // ends this session and its refresh token on the server
        public void Logout(Action<MpResult> done)
        {
            if (Session == null) { done(MpResult.Of(200, "")); return; }
            var s = Session;
            Send("POST", "/v2/session/logout", () => "Bearer " + s.Token,
                new MpJson.W().Add("token", s.Token).Add("refresh_token", s.Refresh).Done(), done);
        }

        public void DeleteAccount(Action<MpResult> done)
        {
            Call("DELETE", "/v2/account", null, done);
        }
    }
}
