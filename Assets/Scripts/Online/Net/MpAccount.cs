// MpAccount.cs — the player's online account: sign-in, Player ID, racing name, country (Docs/MULTIPLAYER.md).
// Pure C#, no Unity. Made when the Multiplayer panel first opens; nothing here runs during a race.
//  * Sign-in: "Play as guest" makes an account tied to a random key kept on this phone ("mp.device"). "Continue with
//    Google" signs in with Google (the same racer on any phone) and ties a fresh phone key to it too, so later
//    sign-ins are silent. A guest can add Google later (LinkGoogle); when that Google account already has a racer,
//    SwitchToGoogle moves this phone to it (the guest racer stays behind on the server).
//  * Silent from then on: Start() picks up the saved session, refreshes it, or signs in again with the phone key.
//    With no network it keeps the last profile on screen and tries again after 3, 6, 12 ... 60 s while the panel
//    is open (Stop() ends that).
//  * Names: Names (MpNameCheck) checks the name field as the player types; ClaimName takes it.
//  * Changed fires after any change of State or the profile.
using System;
using System.Collections.Generic;

namespace F2Online
{
    public enum MpState
    {
        Off,          // not started
        NeedSignIn,   // no account on this phone: show "Continue with Google" / "Play as guest"
        Connecting,
        Online,       // signed in, profile loaded
        NoNet,        // can't reach the server; trying again
    }

    public sealed class MpAccount
    {
        // saved on the phone (Docs/SAVE-KEYS.md)
        public const string KDevice = "mp.device", KToken = "mp.token", KRefresh = "mp.refresh",
            KRelink = "mp.relink", KProfile = "mp.profile",
            KGuest = "mp.guest";      // a guest racer's key kept after signing out or moving to Google: "Play as guest" takes it back

        public readonly MpClient Client;
        readonly IMpStore store;
        public readonly MpNameCheck Names;

        public MpState State { get; private set; }
        public string PlayerId = "", Name = "", Country = "";
        public string Team = "";      // the own team's name on the server ("" = none; MpTeamName.cs)
        public bool Google;
        public int NameDays;          // days until the name can change again (0 = now)
        public string Problem = "";   // the last thing that went wrong, one line (empty when fine)
        public Action Changed;

        bool started;
        int retryTimer, retries;
        string pendingDevice = "";    // a guest key being signed up, kept for "try again"

        public MpAccount(MpClient client, IMpStore store)
        {
            Client = client; this.store = store;
            Names = new MpNameCheck(this);
            Client.SessionChanged = SaveSession;
            Client.ReSignIn = ReSignIn;
        }

        void Set(MpState s, string problem = "")
        {
            State = s; Problem = problem;
            if (Changed != null) Changed();
        }

        // ---- starting ----
        public void Start()
        {
            if (started) return;
            started = true;
            string device = store.Get(KDevice);
            if (device.Length == 0) { Set(MpState.NeedSignIn); return; }
            string tok = store.Get(KToken), refr = store.Get(KRefresh);
            if (refr.Length > 0) Client.Session = MpSession.From(tok, refr);
            ReadProfile(MpJson.TryParse(store.Get(KProfile)));
            Connect();
        }

        // the panel closed: stop trying in the background
        public void Stop()
        {
            started = false;
            if (retryTimer != 0) { Client.Cancel(retryTimer); retryTimer = 0; }
            Names.Stop();
        }

        void Connect()
        {
            Set(MpState.Connecting);
            Client.EnsureSession(st =>
            {
                if (st == 200) { Relink(); LoadProfile(); }
                else if (st == 0) Offline();
                else SignedOut("Signed out. Please sign in again");
            });
        }

        void Offline(string why = "No connection")
        {
            Set(MpState.NoNet, why);
            if (!started) return;
            double wait = Math.Min(60, 3 * Math.Pow(2, Math.Min(retries, 5)));
            retries++;
            if (retryTimer != 0) Client.Cancel(retryTimer);
            retryTimer = Client.After(wait, () => { retryTimer = 0; if (started) Connect(); });
        }

        // try again now (the "Retry" button)
        public void Retry()
        {
            retries = 0;
            if (retryTimer != 0) { Client.Cancel(retryTimer); retryTimer = 0; }
            if (store.Get(KDevice).Length == 0) { if (pendingDevice.Length > 0) PlayAsGuest(); else Set(MpState.NeedSignIn); }
            else Connect();
        }

        // ---- signing in ----
        public void PlayAsGuest()
        {
            // the guest racer this phone signed out of comes back (Dec 22 audit: signing out lost a guest racer for good)
            if (pendingDevice.Length == 0) pendingDevice = store.Get(KGuest);
            if (pendingDevice.Length == 0) pendingDevice = NewDeviceKey();
            string device = pendingDevice;
            Set(MpState.Connecting);
            Client.AuthDevice(device, true, r =>
            {
                if (r.Ok)
                {
                    pendingDevice = "";
                    store.Set(KDevice, device); store.Delete(KGuest); store.Save(); savedGuest = 0;
                    retries = 0; LoadProfile();
                }
                else if (r.NoNet) Set(MpState.NoNet, "No connection");
                else Set(MpState.NeedSignIn, r.Status == 429 ? "Too many sign-ins. Try again in a minute" : "Couldn't sign in. Try again");
            });
        }

        // idToken: from the phone's Google sign-in (Online/MpGoogle)
        public void SignInGoogle(string idToken)
        {
            Set(MpState.Connecting);
            Client.AuthGoogle(idToken, true, r =>
            {
                if (!r.Ok)
                {
                    if (r.NoNet) Set(MpState.NoNet, "No connection");
                    else Set(MpState.NeedSignIn, r.Status == 429 ? "Too many sign-ins. Try again in a minute"
                        : r.NoNet ? "No connection. Try again" : "Google sign-in failed (server " + r.Status + "). Try again");
                    return;
                }
                // a fresh phone key for this account, so the next sign-ins are silent
                string device = NewDeviceKey();
                store.Set(KDevice, device); store.Set(KRelink, "1"); store.Save();
                retries = 0;
                Relink();
                LoadProfile();
            });
        }

        // the phone key isn't on the account yet (the link call didn't get through): try again
        void Relink()
        {
            if (store.Get(KRelink).Length == 0) return;
            Client.LinkDevice(store.Get(KDevice), r =>
            {
                if (r.Ok) { store.Delete(KRelink); store.Save(); }
            });
        }

        // add Google to this account. done: "" linked, "google-used" (that Google account has its own racer:
        // offer SwitchToGoogle), "net", or "bad"
        public void LinkGoogle(string idToken, Action<string> done)
        {
            Client.LinkGoogle(idToken, r =>
            {
                if (r.Ok) { Google = true; LoadProfile(); done(""); }
                else if (r.Status == 409) done("google-used");
                else if (r.NoNet) done("net");
                else done("bad");
            });
        }

        // leave this phone's racer and use the one on that Google account
        public void SwitchToGoogle(string idToken)
        {
            Client.Logout(r => { });
            KeepGuest();
            ForgetLocal();
            SignInGoogle(idToken);
        }

        public void SignOut()
        {
            Client.Logout(r => { });
            KeepGuest();
            ForgetLocal();
            Set(MpState.NeedSignIn);
        }

        // deletes the account on the server (frees the name); done(true) when it's gone
        public void DeleteAccount(Action<bool> done)
        {
            Client.DeleteAccount(r =>
            {
                if (r.Ok) { ForgetLocal(); Set(MpState.NeedSignIn, "Your account and its data were deleted."); }
                done(r.Ok);
            });
        }

        void ReSignIn(Action<int> done)
        {
            string device = store.Get(KDevice);
            if (device.Length == 0) { done(401); return; }
            // create = false: an account deleted elsewhere is not silently made again
            Client.AuthDevice(device, false, r => done(r.Ok ? 200 : r.NoNet ? 0 : 401));
        }

        void SignedOut(string why)
        {
            ForgetLocal();
            Set(MpState.NeedSignIn, why);
        }

        // a guest racer has nothing but this phone's key: keep it, so "Play as guest" finds the racer again
        void KeepGuest()
        {
            string device = store.Get(KDevice);
            if (!IsGoogle && device.Length > 0) { store.Set(KGuest, device); store.Save(); savedGuest = 1; }
        }

        // this phone's racer has Google: live once signed in, else from the last profile the server sent (the account may
        // not be started yet when Settings asks)
        public bool IsGoogle { get { return Google || (State != MpState.Online && MpJson.Bool(MpJson.TryParse(store.Get(KProfile)), "google")); } }

        // a guest racer is waiting on this phone (signed out of it)
        public bool HasSavedGuest { get { if (savedGuest < 0) savedGuest = store.Get(KGuest).Length > 0 ? 1 : 0; return savedGuest == 1; } }
        int savedGuest = -1;        // HasSavedGuest read once (the sign-in page asks every frame)

        void ForgetLocal()
        {
            if (retryTimer != 0) { Client.Cancel(retryTimer); retryTimer = 0; }
            Client.Session = null;
            store.Delete(KDevice); store.Delete(KToken); store.Delete(KRefresh); store.Delete(KRelink); store.Delete(KProfile);
            store.Save();
            PlayerId = ""; Name = ""; Country = ""; Team = ""; Google = false; NameDays = 0;
        }

        void SaveSession(MpSession s)
        {
            store.Set(KToken, s.Token); store.Set(KRefresh, s.Refresh); store.Save();
        }

        static string NewDeviceKey() { return "f2-" + Guid.NewGuid().ToString("N"); }

        // ---- profile ----
        public void LoadProfile()
        {
            Set(MpState.Connecting, "");
            Client.Rpc("mp_profile", "{}", r =>
            {
                if (r.Ok && MpJson.Bool(r.Json, "ok"))
                {
                    ReadProfile(r.Json);
                    store.Set(KProfile, r.Body); store.Save();
                    retries = 0;
                    Set(MpState.Online);
                }
                else if (r.Ok && MpJson.Str(r.Json, "why") == "rate") { Client.After(2, () => { if (started) LoadProfile(); }); }
                else if (r.NoNet) Offline();
                else if (r.Status == 401 || r.Status == 404) SignedOut("Signed out. Please sign in again");
                else Offline("Server problem. Trying again");
            });
        }

        void ReadProfile(object p)
        {
            if (p == null) return;
            PlayerId = MpJson.Str(p, "playerId");
            Name = MpJson.Str(p, "name");
            Country = MpJson.Str(p, "country");
            Team = MpJson.Str(p, "team");
            Google = MpJson.Bool(p, "google");
            NameDays = (int)MpJson.Num(p, "nameDays");
        }

        // take a racing name. done(why, ideas): why "" = done (Name is the new name), else an MpNames.Say reason
        // ("taken" comes with ideas), "net" with no network
        public void ClaimName(string name, Action<string, string[]> done)
        {
            string shape = MpNames.Shape(name);
            if (shape.Length > 0) { done(shape, new string[0]); return; }
            Client.Rpc("mp_name_claim", new MpJson.W().Add("name", name).Done(), r =>
            {
                if (!r.Ok) { done(r.NoNet ? "net" : "bad", new string[0]); return; }
                string why = MpJson.Str(r.Json, "why");
                if (MpJson.Bool(r.Json, "ok"))
                {
                    Name = MpJson.Str(r.Json, "name", name);
                    NameDays = (int)MpJson.Num(r.Json, "nameDays");
                    Names.Forget();
                    LoadProfile();                       // keeps the saved profile in step
                    done("", new string[0]);
                    return;
                }
                if (why == "wait") NameDays = (int)MpJson.Num(r.Json, "nameDays", NameDays);
                done(why, MpJson.Strs(r.Json, "ideas"));
            });
        }

        // take a team name ("" gives it back). done(why): "" = done, else an MpNames.SayTeam reason; "net" when there is
        // no answer (also from a server that has no team names yet)
        public void ClaimTeam(string name, Action<string> done)
        {
            string shape = name.Length == 0 ? "" : MpNames.TeamShape(name);
            if (shape.Length > 0) { done(shape); return; }
            Client.Rpc("mp_team_claim", new MpJson.W().Add("name", name).Done(), r =>
            {
                if (!r.Ok) { done("net"); return; }
                if (!MpJson.Bool(r.Json, "ok")) { done(MpJson.Str(r.Json, "why")); return; }
                Team = MpJson.Str(r.Json, "name", name);
                done("");
            });
        }

        // cc: two capital letters (ISO 3166-1, "IN"), or "" for none
        public void SetCountry(string cc, Action<bool> done)
        {
            Client.Rpc("mp_set_country", new MpJson.W().Add("country", cc).Done(), r =>
            {
                bool ok = r.Ok && MpJson.Bool(r.Json, "ok");
                if (ok) { Country = cc; if (Changed != null) Changed(); }
                done(ok);
            });
        }
    }

    // The name field's live check. Type(text) on every change: a wrong shape is answered at once on the phone; a
    // good one is sent to the server 0.35 s after the last key press (typing fast sends one check, not one a letter),
    // and the answer is kept 20 s, so typing back to a checked name asks nothing.
    public sealed class MpNameCheck
    {
        readonly MpAccount acc;
        public string Text = "", Why = "short", Line = "";
        public string[] Ideas = new string[0];
        public bool Busy;                     // waiting for the server
        public Action Changed;

        int seq, timer;
        struct Known { public string Why; public string[] Ideas; public double At; }
        readonly Dictionary<string, Known> known = new Dictionary<string, Known>();
        const double Pause = 0.35, KeepSec = 20;

        public MpNameCheck(MpAccount acc) { this.acc = acc; Line = MpNames.Say(Why); }

        // Claim is allowed: free, or this player's own name with other capitals
        public bool CanClaim { get { return !Busy && (Why == "" || (Why == "yours" && Text != acc.Name)); } }

        public void Type(string text)
        {
            Text = text ?? "";
            seq++;
            if (timer != 0) { acc.Client.Cancel(timer); timer = 0; }
            string shape = MpNames.Shape(Text);
            if (shape.Length > 0) { Show(shape, null); return; }
            if (acc.Name.Length > 0 && Text == acc.Name) { Show("yours", null); return; }
            Known k;
            if (known.TryGetValue(Text, out k) && acc.Client.Clock() - k.At < KeepSec) { Show(k.Why, k.Ideas); return; }
            Busy = true; Line = "Checking...";
            if (Changed != null) Changed();
            int my = seq;
            timer = acc.Client.After(Pause, () => { timer = 0; Ask(my); });
        }

        void Ask(int my)
        {
            if (my != seq) return;
            string t = Text;
            acc.Client.Rpc("mp_name_check", new MpJson.W().Add("name", t).Done(), r =>
            {
                if (my != seq) return;                 // the player typed on; a newer check is coming
                if (!r.Ok)
                {
                    Busy = true; Line = MpNames.Say("net");
                    if (Changed != null) Changed();
                    timer = acc.Client.After(3, () => { timer = 0; Ask(my); });
                    return;
                }
                string why = MpJson.Str(r.Json, "why");
                if (why == "rate") { timer = acc.Client.After(1, () => { timer = 0; Ask(my); }); return; }
                var ideas = MpJson.Strs(r.Json, "ideas");
                if (known.Count > 64) known.Clear();
                known[t] = new Known { Why = why, Ideas = ideas, At = acc.Client.Clock() };
                Show(why, ideas);
            });
        }

        void Show(string why, string[] ideas)
        {
            Busy = false; Why = why; Ideas = ideas ?? new string[0];
            Line = MpNames.Say(why, acc.NameDays);
            if (Changed != null) Changed();
        }

        // answers can be stale after a claim
        public void Forget() { known.Clear(); }

        public void Stop()
        {
            seq++;
            if (timer != 0) { acc.Client.Cancel(timer); timer = 0; }
            Busy = false;
        }
    }
}
