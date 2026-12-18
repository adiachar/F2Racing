// MpRoomsNet.cs — the rooms on the real server (IMpRooms, Net/MpRooms.cs), Docs/MULTIPLAYER.md "Rooms". Pure C#.
// The server's side is Server/nakama/src/rooms.ts; the op codes below mirror it.
//  * Counts are the server's: drivers online (phones with the online screens open), public rooms with space, and the
//    ping of the live link. -1 until known; nothing is made up (Adi, Dec 9: "make sure the numbers are real").
//  * The list and the counts come through RPCs; a room itself is a live match on the socket (MpRealtime): its state,
//    chat lines, notes ("fast", "rude", "kicked") and the race start arrive as messages.
//  * Weak network: a dropped link comes back by itself and joins the room again (the room keeps the seat 20 s).
//  * Watch(true) while the screens are open keeps the link and the counts fresh (every 15 s); Watch(false) closes the
//    link unless the player is in a room.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace F2Online
{
    // a room race starting (phase 3 starts the race from this)
    public sealed class MpRaceGo
    {
        public int Seed, Track, Laps, CarClass;
        public string TrackName = "";
        public double AtUnixMs;                          // the lights, in the server's clock
        public string[] Grid = new string[0];           // Player IDs, pole first
        public string[] Ghosts = new string[0];         // Player IDs racing as ghosts
    }

    public sealed class MpRoomsNet : IMpRooms
    {
        // phone -> room, room -> phone (rooms.ts)
        public const int OpReady = 1, OpGhost = 2, OpChat = 3, OpKick = 4, OpStart = 5, OpFinish = 6, OpAgain = 7, OpPing = 8, OpLoaded = 10;
        public const int OpState = 100, OpLine = 101, OpHistory = 102, OpNote = 103, OpGo = 104, OpPong = 108, OpRetime = 109;

        readonly MpAccount account;
        readonly MpClient client;
        readonly MpRealtime rt;
        readonly List<MpRoomInfo> list = new List<MpRoomInfo>();
        readonly List<MpRoomInfo> spare = new List<MpRoomInfo>();
        readonly HashSet<string> muted = new HashSet<string>();
        readonly Dictionary<string, MpSeat> seatOf = new Dictionary<string, MpSeat>();
        string roomId = "", joinCode = "", region = "";
        // a room being joined: what it says before the join's answer arrives is kept, then read in order
        string pendingId = "";
        readonly List<KeyValuePair<int, string>> pendingMsgs = new List<KeyValuePair<int, string>>();
        bool watching, rejoining;
        int refreshTimer, pingTimer, lastRtt = -1, online = -1, open = -1;
        double lastSay = -10;
        int resultsFor = -1;

        public IReadOnlyList<MpRoomInfo> List { get { return list; } }
        public bool Loading { get; private set; }
        public string Problem { get; private set; }
        public MpLobby Lobby { get; private set; }
        public Action Changed { get; set; }
        public Action<string> Said { get; set; }
        public int DriversOnline { get { return online; } }
        public int RoomsOpen { get { return open; } }
        public int BestPingMs { get { return rt.Connected ? rt.PingMs : -1; } }

        public MpRaceGo Go;                                // the race being started (Lobby.Phase = Racing)
        public Action RaceGo;                              // fired when Go arrives
        public readonly MpRace Race = new MpRace();        // the race stream of the room's running race (Go != null)
        bool watchJoin;                                    // the room was joined to watch
        public Action<int> XpEarned;                       // once per room race: the XP this player got
        public Func<int, string> TrackNameOf = i => "";    // the game's circuit names (the room shows the host's otherwise)
        public Func<int> QuickTrack = () => 0;             // the circuit for a room quick join makes

        public MpRoomsNet(MpAccount account, MpRealtime rt)
        {
            this.account = account; client = account.Client; this.rt = rt;
            Problem = "";
            rt.Opened = OnOpened;
            rt.Lost = OnLost;
            rt.MatchData = OnData;
            rt.RaceData = (id, b, n) => { if (Go != null && id == roomId) Race.Take(b, n, client.Clock()); };
        }

        // ---- the race (GameManagerOnline) ----
        // this phone's car, called every frame of a room race: goes out about 10 times a second
        public void SendCar(ref MpCar c)
        {
            if (Go == null || roomId.Length == 0 || !Race.SendDue(client.Clock())) return;
            rt.SendCar(roomId, Race.Encode(ref c));
        }
        public double Now { get { return client.Clock(); } }
        // a time of the room's clock (unix ms, as Go.AtUnixMs) on this phone's clock (Now); NaN until a ping came back
        public double LocalTime(double unixMs) { return double.IsNaN(serverOffsetMs) ? double.NaN : (unixMs - serverOffsetMs) / 1000.0; }
        double serverOffsetMs = double.NaN; int bestRtt = int.MaxValue;

        // join a room to watch its races (no seat): the room list's Watch, or a friend's room
        public void JoinWatch(string id, Action<string> done) { Enter(id, "", done, true); }

        void Fire() { if (Changed != null) Changed(); }
        void Say(string why) { if (Said != null) Said(why); }

        // ---- the screens ----
        public void Watch(bool on)
        {
            watching = on;
            if (on) { rt.Connect(); if (refreshTimer == 0) Stats(); }
            else
            {
                if (refreshTimer != 0) { client.Cancel(refreshTimer); refreshTimer = 0; }
                if (roomId.Length == 0) rt.Disconnect();
            }
        }

        void Again()
        {
            if (refreshTimer != 0) client.Cancel(refreshTimer);
            refreshTimer = watching ? client.After(15, () => { refreshTimer = 0; Stats(); }) : 0;
        }

        void Counts(object j)
        {
            int n = MpJson.Int(j, "online", -1), o = MpJson.Int(j, "open", -1);
            string reg = MpJson.Str(j, "region");
            if (n >= 0) online = n;
            if (o >= 0) open = o;
            if (reg.Length > 0) region = reg;
        }

        void Stats()
        {
            client.Rpc("mp_stats", "{}", r =>
            {
                if (r.Ok && MpJson.Bool(r.Json, "ok")) { Counts(r.Json); Fire(); }
                Again();
            });
        }

        public void Refresh()
        {
            Loading = true; Fire();
            if (watching) rt.Connect();
            client.Rpc("mp_rooms", ProtoBody, r =>
            {
                Loading = false;
                if (!r.Ok || !MpJson.Bool(r.Json, "ok"))
                {
                    Problem = MpRooms.Say(r.NoNet ? "net" : r.Status == 401 ? "signin" : "x");
                    Fire(); return;
                }
                Problem = "";
                Counts(r.Json);
                spare.AddRange(list); list.Clear();
                var rooms = MpJson.Arr(r.Json, "rooms");
                if (rooms != null)
                    foreach (var o in rooms)
                    {
                        var ri = spare.Count > 0 ? spare[spare.Count - 1] : new MpRoomInfo();
                        if (spare.Count > 0) spare.RemoveAt(spare.Count - 1);
                        ri.Id = MpJson.Str(o, "id"); ri.Name = MpJson.Str(o, "name");
                        ri.HostName = MpJson.Str(o, "host"); ri.HostCountry = MpJson.Str(o, "hcc");
                        ri.Track = MpJson.Int(o, "track"); ri.TrackName = MpJson.Str(o, "tn");
                        ri.Laps = MpJson.Int(o, "laps", 5); ri.CarClass = MpJson.Int(o, "car");
                        ri.Players = MpJson.Int(o, "n"); ri.Max = MpJson.Int(o, "max", 12);
                        ri.AllowGhost = MpJson.Int(o, "ghost") == 1; ri.Racing = MpJson.Int(o, "racing") == 1;
                        ri.Private = false; ri.Region = region; ri.PingMs = BestPingMs;
                        list.Add(ri);
                    }
                Fire();
            });
        }

        // ---- joining ----
        void Connected(Action<bool> then)
        {
            if (rt.Connected) { then(true); return; }
            rt.Connect();
            double until = client.Clock() + 10;
            Action check = null;
            check = () =>
            {
                if (rt.Connected) then(true);
                else if (client.Clock() > until) then(false);
                else client.After(0.1, check);
            };
            client.After(0.1, check);
        }

        void Enter(string id, string code, Action<string> done, bool watch = false)
        {
            if (Lobby != null && roomId == id && watchJoin == watch) { done(""); return; }
            if (roomId.Length > 0) Leave();
            if (account.State != MpState.Online) { done("signin"); return; }
            if (account.Name.Length == 0) { done("name"); return; }
            Connected(ok =>
            {
                if (!ok) { done("net"); return; }
                pendingId = id; pendingMsgs.Clear();
                rt.Join(id, JoinMeta(code, watch), why =>
                {
                    if (pendingId == id) pendingId = "";
                    if (why.Length > 0) { pendingMsgs.Clear(); done(why); return; }
                    roomId = id; joinCode = code; watchJoin = watch;
                    var l = new MpLobby();
                    l.IAmViewer = watch;
                    var known = Find(id);
                    if (known != null) { l.Room.Name = known.Name; l.Room.Track = known.Track; l.Room.TrackName = known.TrackName; l.Room.Laps = known.Laps; l.Room.Max = known.Max; l.Room.AllowGhost = known.AllowGhost; }
                    l.Room.Id = id; l.Room.Region = region;
                    seatOf.Clear();
                    Lobby = l;
                    PingRoom(0.5);
                    if (pendingMsgs.Count > 0)
                    {
                        var early = pendingMsgs.ToArray(); pendingMsgs.Clear();
                        foreach (var m in early) OnData(id, m.Key, m.Value);
                    }
                    Fire();
                    done("");
                });
            });
        }

        // the room's racing code version: a room refuses a phone with another one ("version"), so drivers on different
        // game builds don't race with mismatched tracks or car streams. Raise it when the stream, the room messages,
        // the tracks or the race rules change in a way an older build can't follow.
        public const int Proto = 1;
        // what the room compares: Proto and a fingerprint of the game's circuits (MpUnity sets it from their outlines),
        // so two builds whose tracks differ never share a room even if nobody raised Proto (Dec 18: a friend on an
        // older build started away from the grid, his car placed on his build's version of the circuit)
        public static int Version = Proto;
        static string ProtoBody { get { return "{\"proto\":" + Version.ToString(CultureInfo.InvariantCulture) + "}"; } }

        static string JoinMeta(string code, bool watch)
        {
            var mw = new MpJson.W().Add("proto", Version.ToString(CultureInfo.InvariantCulture));   // metadata values are strings
            if (code.Length > 0) mw.Add("code", code);
            if (watch) mw.Add("watch", "1");                // metadata values are strings
            return mw.Done();
        }

        MpRoomInfo Find(string id) { foreach (var r in list) if (r.Id == id) return r; return null; }

        public void Join(string id, Action<string> done) { Enter(id, "", done); }

        public void JoinByCode(string code, Action<string> done)
        {
            string c = (code ?? "").Trim().ToUpperInvariant();
            client.Rpc("mp_room_code", new MpJson.W().Add("code", c).Done(), r =>
            {
                if (!r.Ok) { done(r.NoNet ? "net" : "x"); return; }
                if (!MpJson.Bool(r.Json, "ok")) { done(MpJson.Str(r.Json, "why", "code") == "rate" ? "fast" : "code"); return; }
                Enter(MpJson.Str(r.Json, "id"), c, done);
            });
        }

        public void QuickJoin(Action<string> done) { Quick("", done); }

        void Quick(string skip, Action<string> done)
        {
            int t = QuickTrack();
            var w = new MpJson.W().Add("track", t).Add("tn", TrackNameOf(t)).Add("car", 0).Add("proto", Version);
            if (skip.Length > 0) w.Add("skip", skip);
            client.Rpc("mp_quick", w.Done(), r =>
            {
                if (!r.Ok) { done(r.NoNet ? "net" : "x"); return; }
                if (!MpJson.Bool(r.Json, "ok")) { done(Why(MpJson.Str(r.Json, "why"))); return; }
                string id = MpJson.Str(r.Json, "id");
                Enter(id, "", why =>
                {
                    // filled just now, or a room this driver was removed from: once more, without it
                    if ((why == "full" || why == "kicked" || why == "version") && skip.Length == 0) { Quick(id, done); return; }
                    done(why);
                });
            });
        }

        static string Why(string server) { return server == "rate" ? "fast" : server; }

        public void Create(MpRoomSettings s, Action<string> done)
        {
            var w = new MpJson.W().Add("name", s.Name ?? "").Add("track", s.Track).Add("tn", TrackNameOf(s.Track)).Add("laps", s.Laps)
                .Add("car", s.CarClass).Add("max", s.Max).Add("priv", s.Private).Add("ghost", s.AllowGhost).Add("proto", Version);
            client.Rpc("mp_room_create", w.Done(), r =>
            {
                if (!r.Ok) { done(r.NoNet ? "net" : "x"); return; }
                if (!MpJson.Bool(r.Json, "ok")) { done(Why(MpJson.Str(r.Json, "why"))); return; }
                Enter(MpJson.Str(r.Json, "id"), MpJson.Str(r.Json, "code"), done);
            });
        }

        public void Leave()
        {
            if (roomId.Length > 0) rt.Leave(roomId);
            roomId = ""; joinCode = ""; Lobby = null; Go = null; rejoining = false; resultsFor = -1;
            if (pingTimer != 0) { client.Cancel(pingTimer); pingTimer = 0; }
            if (!watching) rt.Disconnect();
            Fire();
        }

        // the room ended for this player (kicked, closed, or could not be joined again)
        void Out(string why)
        {
            roomId = ""; joinCode = ""; Lobby = null; Go = null; rejoining = false; resultsFor = -1;
            if (pingTimer != 0) { client.Cancel(pingTimer); pingTimer = 0; }
            if (!watching) rt.Disconnect();
            Say(why);
            Fire();
        }

        // ---- the link ----
        // "appear offline" (the Players page's switch): player search never shows this driver online
        public Func<bool> HideOnline = () => false;
        // counts this driver as online while the link is up (sent again when "appear offline" changes)
        // away: the game went to the background (shown offline until the next hello, when it comes back)
        public void Hello(bool away = false)
        {
            if (!rt.Connected) return;
            if (away) { rt.Rpc("mp_hello", HideOnline() ? "{\"away\":true,\"hide\":true}" : "{\"away\":true}", r => { }); return; }
            rt.Rpc("mp_hello", HideOnline() ? "{\"hide\":true}" : "{}", r => { if (r.Ok && MpJson.Bool(r.Json, "ok")) { Counts(r.Json); Fire(); } });
        }
        void OnOpened()
        {
            Hello();
            if (roomId.Length > 0 && rejoining)
            {
                string id = roomId;
                rt.Join(id, JoinMeta(joinCode, watchJoin), why =>
                {
                    if (roomId != id) return;
                    rejoining = false;
                    if (why.Length > 0) Out(why == "net" ? "net" : "gone");
                    else PingRoom(0.5);
                });
            }
        }

        void OnLost()
        {
            if (roomId.Length > 0) { rejoining = true; Fire(); }
        }

        // ---- in the room ----
        void Send(int op, string json) { if (roomId.Length > 0) rt.Send(roomId, op, json); }

        void PingRoom(double sec)
        {
            if (pingTimer != 0) client.Cancel(pingTimer);
            pingTimer = client.After(sec, () =>
            {
                pingTimer = 0;
                if (roomId.Length == 0) return;
                Send(OpPing, "{\"c\":" + ((long)(client.Clock() * 1000)).ToString(CultureInfo.InvariantCulture) + ",\"rtt\":" + lastRtt + "}");
                PingRoom(5);
            });
        }

        public void SetReady(bool ready)
        {
            var l = Lobby; var me = l != null ? l.Me : null;
            if (me == null) return;
            if (l.Phase == MpPhase.Results && l.IAmHost && ready) { Send(OpAgain, "{}"); return; }   // the host: back to the grid
            me.Ready = ready;
            Send(OpReady, ready ? "{\"r\":1}" : "{\"r\":0}");
            Fire();
        }

        public void SetGhost(bool ghost)
        {
            var l = Lobby; var me = l != null ? l.Me : null;
            if (me == null || !l.Room.AllowGhost) return;
            me.Ghost = ghost;
            Send(OpGhost, ghost ? "{\"g\":1}" : "{\"g\":0}");
            Fire();
        }

        public void Kick(string playerId)
        {
            if (Lobby == null || !Lobby.IAmHost) return;
            Send(OpKick, new MpJson.W().Add("id", playerId).Done());
        }

        public void StartRace(Action<string> done)
        {
            if (Lobby == null) { done("gone"); return; }
            if (!Lobby.CanStart) { done("notready"); return; }
            Send(OpStart, "{}");
            done("");
        }

        // phase 3's race reports the finish through this until the race server times races itself
        // this phone has the race's track loaded and its car on the grid: the room starts the lights when every racer
        // has said so (or after its wait, Server/nakama/src/rooms.ts ROOM_LOAD_WAIT_MS), and sends the new time (op 109)
        public void Loaded() { Send(OpLoaded, "{}"); }

        public void Finish(double raceSeconds, bool dnf)
        {
            Send(OpFinish, dnf ? "{\"dnf\":1}" : "{\"ms\":" + ((long)Math.Round(raceSeconds * 1000)).ToString(CultureInfo.InvariantCulture) + "}");
        }

        public void Invite(string playerId, Action<string> done)
        {
            if (Lobby == null) { done("gone"); return; }
            client.Rpc("mp_room_invite", new MpJson.W().Add("room", roomId).Add("to", playerId ?? "").Done(), r =>
            {
                if (!r.Ok) { done(r.NoNet ? "net" : "x"); return; }
                done(MpJson.Bool(r.Json, "ok") ? "" : Why(MpJson.Str(r.Json, "why")));
            });
        }

        public void SayChat(string text, Action<string> done)
        {
            text = (text ?? "").Trim();
            if (Lobby == null) { done("gone"); return; }
            if (text.Length == 0) { done(""); return; }
            if (text.Length > MpRooms.ChatMax) text = text.Substring(0, MpRooms.ChatMax);
            if (client.Clock() - lastSay < 1) { done("fast"); return; }
            if (!rt.Connected) { done("net"); return; }
            lastSay = client.Clock();
            Send(OpChat, new MpJson.W().Add("t", text).Done());
            done("");
        }

        public void Mute(string playerId, bool mute)
        {
            if (mute) muted.Add(playerId); else muted.Remove(playerId);
            if (mute && Lobby != null) Lobby.Chat.RemoveAll(c => c.PlayerId == playerId && !c.System);
            Fire();
        }

        public bool Muted(string playerId) { return muted.Contains(playerId); }

        // ---- what the room says ----
        void OnData(string matchId, int op, string json)
        {
            if (matchId == pendingId && pendingId.Length > 0) { pendingMsgs.Add(new KeyValuePair<int, string>(op, json)); return; }
            if (matchId != roomId || Lobby == null) return;
            var j = MpJson.TryParse(json);
            if (j == null) return;
            switch (op)
            {
                case OpState: State(j); break;
                case OpLine: AddLine(j); break;
                case OpHistory:
                    Lobby.Chat.Clear();
                    var lines = MpJson.Arr(j, "lines");
                    if (lines != null) foreach (var o in lines) AddLine(o);
                    break;
                case OpNote:
                    string why = MpJson.Str(j, "why");
                    if (why == "kicked" || why == "gone") { Out(why); return; }
                    Say(why);
                    break;
                case OpGo:
                    Go = new MpRaceGo
                    {
                        Seed = MpJson.Int(j, "seed"), Track = MpJson.Int(j, "track"), TrackName = MpJson.Str(j, "tn"), Laps = MpJson.Int(j, "laps", 5),
                        CarClass = MpJson.Int(j, "car"), AtUnixMs = MpJson.Num(j, "at"), Grid = MpJson.Strs(j, "grid"), Ghosts = MpJson.Strs(j, "ghosts")
                    };
                    Lobby.Phase = MpPhase.Racing;
                    Race.Begin(Go.Grid.Length, watchJoin ? -1 : Array.IndexOf(Go.Grid, account.PlayerId));
                    if (RaceGo != null) RaceGo();
                    break;
                case OpRetime:
                    // the lights' new time (every racer is on the track): the same race, so Go stays the same object
                    if (Go != null) { double at = MpJson.Num(j, "at", 0); if (at > 0) Go.AtUnixMs = at; }
                    break;
                case OpPong:
                    double c = MpJson.Num(j, "c", -1);
                    if (c >= 0) lastRtt = (int)Math.Max(0, Math.Round(client.Clock() * 1000 - c));
                    double sn = MpJson.Num(j, "now", -1);
                    // the room's clock: from the quickest round trip seen (its half is the error at most)
                    if (c >= 0 && sn > 0 && lastRtt >= 0 && lastRtt <= bestRtt)
                    {
                        bestRtt = lastRtt; serverOffsetMs = sn - (c + lastRtt * 0.5);
                    }
                    var me = Lobby.Me;
                    if (me != null && lastRtt >= 0) me.PingMs = lastRtt;
                    break;
            }
            Fire();
        }

        void AddLine(object o)
        {
            string id = MpJson.Str(o, "id");
            bool sys = MpJson.Int(o, "s") == 1;
            if (!sys && muted.Contains(id)) return;
            Lobby.Chat.Add(new MpChatLine { PlayerId = id, Name = MpJson.Str(o, "n"), Text = MpJson.Str(o, "t"), System = sys, Me = !sys && id == account.PlayerId });
            if (Lobby.Chat.Count > MpRooms.ChatKeep) Lobby.Chat.RemoveAt(0);
        }

        void State(object j)
        {
            var l = Lobby;
            l.Viewers.Clear();
            var vs = MpJson.Arr(j, "watch");
            if (vs != null) foreach (var v in vs) l.Viewers.Add(MpJson.Str(v, "n"));
            var room = MpJson.Obj(j, "room");
            l.Room.Name = MpJson.Str(room, "name", l.Room.Name);
            l.Room.Track = MpJson.Int(room, "track", l.Room.Track);
            l.Room.TrackName = MpJson.Str(room, "tn", l.Room.TrackName);
            l.Room.Laps = MpJson.Int(room, "laps", l.Room.Laps);
            l.Room.CarClass = MpJson.Int(room, "car", l.Room.CarClass);
            l.Room.Max = MpJson.Int(room, "max", l.Room.Max);
            l.Room.Private = MpJson.Int(room, "priv") == 1;
            l.Room.AllowGhost = MpJson.Int(room, "ghost") == 1;
            string reg = MpJson.Str(room, "region"); if (reg.Length > 0) l.Room.Region = reg;
            l.InviteCode = MpJson.Str(j, "code");
            string host = MpJson.Str(j, "host");
            string me = account.PlayerId;
            l.IAmHost = host.Length > 0 && host == me;
            int phase = MpJson.Int(j, "phase");
            l.Phase = phase == 1 ? MpPhase.Racing : phase == 2 ? MpPhase.Results : MpPhase.Lobby;

            // seats: the same objects while the same drivers sit in them
            l.Seats.Clear();
            var seats = MpJson.Arr(j, "seats");
            var keep = new HashSet<string>();
            if (seats != null)
                foreach (var o in seats)
                {
                    string id = MpJson.Str(o, "id");
                    if (!seatOf.TryGetValue(id, out var st)) { st = new MpSeat { PlayerId = id }; seatOf[id] = st; }
                    st.Name = MpJson.Str(o, "n"); st.Country = MpJson.Str(o, "cc");
                    st.Host = MpJson.Int(o, "h") == 1; st.Ready = MpJson.Int(o, "r") == 1; st.Ghost = MpJson.Int(o, "g") == 1;
                    st.Grid = MpJson.Int(o, "grid"); st.Me = id == me;
                    int p = MpJson.Int(o, "p", -1);
                    st.PingMs = st.Me && lastRtt >= 0 ? lastRtt : p;
                    l.Seats.Add(st); keep.Add(id);
                }
            if (seatOf.Count != keep.Count)
            {
                var gone = new List<string>();
                foreach (var k in seatOf.Keys) if (!keep.Contains(k)) gone.Add(k);
                foreach (var k in gone) seatOf.Remove(k);
            }
            l.Room.Players = l.Seats.Count;

            // results: made once per race (texts and the XP)
            if (l.Phase == MpPhase.Results)
            {
                var res = MpJson.Arr(j, "results");
                int key = res == null ? 0 : res.Count * 1000003 + (Go != null ? Go.Seed : 0);
                if (key != resultsFor)
                {
                    resultsFor = key;
                    l.Results.Clear();
                    double best = -1;
                    if (res != null)
                        foreach (var o in res)
                        {
                            double ms = MpJson.Num(o, "ms", -1);
                            int pos = MpJson.Int(o, "pos"), xp = MpJson.Int(o, "xp");
                            string id = MpJson.Str(o, "id");
                            string time = ms <= 0 ? "DNF" : best < 0 ? Clock(ms) : "+" + ((ms - best) / 1000.0).ToString("0.000", CultureInfo.InvariantCulture);
                            if (ms > 0 && best < 0) best = ms;
                            var row = new MpResultRow { PlayerId = id, Name = MpJson.Str(o, "n"), Country = MpJson.Str(o, "cc"), Pos = pos, Time = time, Xp = xp, XpText = "+" + xp + " XP", Me = id == me };
                            l.Results.Add(row);
                            if (row.Me && xp > 0 && XpEarned != null) XpEarned(xp);
                        }
                }
            }
            else if (l.Phase == MpPhase.Lobby) { l.Results.Clear(); resultsFor = -1; Go = null; }
        }

        // 1:23.456 or 32:41.207
        static string Clock(double ms)
        {
            long t = (long)Math.Round(ms);
            long m = t / 60000, s = (t / 1000) % 60, f = t % 1000;
            return m.ToString(CultureInfo.InvariantCulture) + ":" + s.ToString("00", CultureInfo.InvariantCulture) + "." + f.ToString("000", CultureInfo.InvariantCulture);
        }
    }
}
