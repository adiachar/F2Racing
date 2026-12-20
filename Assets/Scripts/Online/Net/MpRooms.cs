// MpRooms.cs — the contract between the multiplayer screens (Menus lane) and the netcode (Multiplayer lane), for rooms
// and events. Pure C#, no Unity. Adi, Dec 9: Multiplayer is open to all; its page has "Play multiplayer" (rooms: see
// every public room, join one, quick join, or host your own) on the left and events (locked for now) on the right.
//  * The screens use only IMpRooms, MpRoomInfo, MpRoomSettings, MpLobby, MpSeat and MpEvent (through Mp.Rooms and
//    Mp.Events in Online/MpUnity.cs). The server version is MpRoomsNet (Net/MpRoomsNet.cs); MpRoomsMock is for
//    screenshots only.
//  * Every call answers through a callback (why: "" = done, else a reason for MpRooms.Say) and Changed fires after
//    any change, on the main thread. Lists are kept between frames (no allocations while a screen just draws).
//  * Room sizes: 2 to 20 players. Ghost: each player picks before the start (off by default); a host can switch the
//    option off for the room (AllowGhost = false).
using System;
using System.Collections.Generic;

namespace F2Online
{
    public sealed class MpRoomInfo
    {
        public string Id = "";
        public string Name = "";          // the host's room name ("Sunday sprint")
        public string HostName = "", HostCountry = "";   // country: two capitals ("IN") or ""
        public int Track;                 // circuit index (the menus' circuit list)
        public string TrackName = "";     // as the host's game names it, for a player whose list differs
        public int Laps = 5;
        public int CarClass;              // the menus' car class index
        public int Players, Max = 20;
        public bool Private;              // friends only: joined by invite or code, never listed
        public bool AllowGhost = true;    // the host lets players choose ghost mode
        public bool Racing;               // a race is on: join waits in the lobby for the next one
        public int PingMs = -1;           // round trip to the room's server (-1 = not measured yet)
        public string Region = "";        // "Bangalore"
        public bool Full { get { return Players >= Max; } }
    }

    public sealed class MpRoomSettings
    {
        public string Name = "";
        public int Track, Laps = 5, CarClass, Max = 12;
        public bool Private;               // friends only (invite or code)
        public bool AllowGhost = true;
    }

    public sealed class MpSeat
    {
        public string PlayerId = "", Name = "", Country = "";
        public bool Host, Ready, Ghost, Me;
        public int PingMs = -1;
        public int Grid;                   // grid slot, 0 = pole (the host's order, or join order)
    }

    // one line of the room's chat (Adi, Dec 9: chat with the room before a race and after it, like Free Fire)
    public sealed class MpChatLine
    {
        public string PlayerId = "", Name = "", Text = "";
        public bool Me, System;            // System: "Kiran.R joined", "Race starts in 10 s" (no name shown)
    }

    public enum MpPhase { Lobby, Racing, Results }

    // one line of a race's result, as the server judged it (texts made once, when the result arrives)
    public sealed class MpResultRow
    {
        public string PlayerId = "", Name = "", Country = "";
        public int Pos;
        public string Time = "";           // the winner's race time, the others' gap ("+1.384", "1 LAP", "DNF")
        public int Xp;
        public string XpText = "";         // "+125 XP"
        public bool Me;
    }

    // the room the player is in (after Join / QuickJoin / Create), with its seats and chat. After a race everyone comes
    // back here (Phase = Results, then Lobby): the chat and the seats stay.
    public sealed class MpLobby
    {
        public MpRoomInfo Room = new MpRoomInfo();
        public MpPhase Phase = MpPhase.Lobby;
        public readonly List<MpSeat> Seats = new List<MpSeat>();
        public readonly List<MpChatLine> Chat = new List<MpChatLine>();   // oldest first, the last 100 kept
        public readonly List<MpResultRow> Results = new List<MpResultRow>(); // after a race: the finishing order
        public string InviteCode = "";     // 6 letters, for "join by code"
        public bool IAmHost;
        public bool IAmViewer;             // joined to watch: no seat, no ready (Docs/MULTIPLAYER.md, "Phase 3")
        public readonly List<string> Viewers = new List<string>();          // viewers' names
        public bool CanStart { get { if (!IAmHost || Seats.Count < 1) return false; foreach (var s in Seats) if (!s.Ready && !s.Host) return false; return true; } }
        public MpSeat Me { get { foreach (var s in Seats) if (s.Me) return s; return null; } }
    }

    public sealed class MpEvent
    {
        public string Id = "", Title = "", Detail = "";
        public int Track;
        public bool Locked = true;
        public string LockLine = "";       // "Opens at level 10" etc.
    }

    public interface IMpRooms
    {
        IReadOnlyList<MpRoomInfo> List { get; }   // public rooms with space first, then full / racing ones
        bool Loading { get; }
        string Problem { get; }                   // one line when the last refresh failed, else ""
        MpLobby Lobby { get; }                    // null when not in a room
        Action Changed { get; set; }
        int DriversOnline { get; }                // signed-in drivers right now (the hub's live count), -1 unknown
        int RoomsOpen { get; }                    // public rooms with space
        int BestPingMs { get; }                   // the nearest room server, -1 unknown

        void Refresh();                           // the screen opened, or pull to refresh
        void Watch(bool on);                      // the screens are open: keep the link and the counts fresh
        Action<string> Said { get; set; }         // the room told this player something (a reason for MpRooms.Say)
        void Join(string roomId, Action<string> done);
        void JoinByCode(string code, Action<string> done);
        void QuickJoin(Action<string> done);      // the best public room with space (nearest, fullest), else hosts one
        void Create(MpRoomSettings s, Action<string> done);
        void Leave();
        void SetReady(bool ready);
        void SetGhost(bool ghost);                // ignored when the room doesn't allow it
        void Invite(string playerId, Action<string> done);   // a friend or a typed Player ID
        void Kick(string playerId);               // host only
        void StartRace(Action<string> done);      // host only, when every seat is ready
        // chat: up to 120 characters; the server drops rude words (the name rules' lists) and sends at most one
        // line a second per player. done: "" sent, "rude", "fast", "net"
        void SayChat(string text, Action<string> done);
        void Mute(string playerId, bool mute);    // hide that player's lines on this phone
        bool Muted(string playerId);
    }

    public static class MpRooms
    {
        // the line for a reason a room call gives
        public static string Say(string why)
        {
            switch (why)
            {
                case "": return "";
                case "full": return "That room just filled up";
                case "version": return "That room is on another version of the game. Both install the latest";
                case "gone": return "That room has closed";
                case "code": return "No room with that code";
                case "kicked": return "The host removed you from the room";
                case "notready": return "Waiting for every driver to be ready";
                case "net": return "No connection. Trying again";
                case "signin": return "Sign in to play online";
                case "player": return "No driver with that Player ID";
                case "rude": return "Keep the chat clean";
                case "offline": return "Online rooms open when the game's servers go live";
                case "fast": return "Slow down a little";
                case "name": return "Pick a racing name first";
                case "notin": return "Join the room first";
                default: return "Something went wrong. Try again";
            }
        }

        // the quick-chat lines (one tap, no typing while waiting on the grid)
        public static readonly string[] QuickLines = { "Ready!", "Wait for me", "Good luck", "GG", "Good race", "One more?", "Clean racing please" };
        public const int ChatMax = 120, ChatKeep = 100;

        // events (none run yet): shown locked
        public static readonly MpEvent[] Events =
        {
            new MpEvent { Id = "ev1", Title = "Weekend Sprint Cup", Detail = "3 rounds  ·  20 drivers", Track = 4, LockLine = "Coming soon" },
            new MpEvent { Id = "ev2", Title = "Night Endurance", Detail = "1 hour  ·  pit stops", Track = 1, LockLine = "Coming soon" },
            new MpEvent { Id = "ev3", Title = "Rookie Time Trial", Detail = "Best lap wins", Track = 2, LockLine = "Coming soon" },
            new MpEvent { Id = "ev4", Title = "Nations Grand Prix", Detail = "Race for your country", Track = 3, LockLine = "Coming soon" },
        };
    }

    // No server yet (or none reachable): no rooms, no counts (Adi, Dec 9: "make sure the numbers are real"; nothing
    // made up is ever shown to a player). Every call answers "offline".
    public sealed class MpRoomsOff : IMpRooms
    {
        static readonly List<MpRoomInfo> none = new List<MpRoomInfo>();
        public IReadOnlyList<MpRoomInfo> List { get { return none; } }
        public bool Loading { get { return false; } }
        public string Problem { get { return "Online rooms open when the game's servers go live"; } }
        public MpLobby Lobby { get { return null; } }
        public Action Changed { get; set; }
        public Action<string> Said { get; set; }
        public int DriversOnline { get { return -1; } }
        public int RoomsOpen { get { return -1; } }
        public int BestPingMs { get { return -1; } }
        public void Refresh() { }
        public void Watch(bool on) { }
        public void Join(string roomId, Action<string> done) { done("offline"); }
        public void JoinByCode(string code, Action<string> done) { done("offline"); }
        public void QuickJoin(Action<string> done) { done("offline"); }
        public void Create(MpRoomSettings s, Action<string> done) { done("offline"); }
        public void Leave() { }
        public void SetReady(bool ready) { }
        public void SetGhost(bool ghost) { }
        public void Invite(string playerId, Action<string> done) { done("offline"); }
        public void Kick(string playerId) { }
        public void StartRace(Action<string> done) { done("offline"); }
        public void SayChat(string text, Action<string> done) { done("offline"); }
        public void Mute(string playerId, bool mute) { }
        public bool Muted(string playerId) { return false; }
    }

    // Test rooms for screenshots and tests only (never shown to players: Mp.TestRooms), with the same behaviour as
    // the server version (answers after a short wait), so the screens can be
    // built and tested now. Replaced by the server version behind IMpRooms.
    public sealed class MpRoomsMock : IMpRooms
    {
        readonly MpClient clock;
        readonly List<MpRoomInfo> list = new List<MpRoomInfo>();
        readonly Random rnd = new Random(7);
        public IReadOnlyList<MpRoomInfo> List { get { return list; } }
        public bool Loading { get; private set; }
        public string Problem { get; private set; }
        public MpLobby Lobby { get; private set; }
        public Action Changed { get; set; }
        public Action<string> Said { get; set; }
        public void Watch(bool on) { }
        public string MyName = "You", MyCountry = "IN", MyId = "1000000000";
        public int DriversOnline { get { return 1284; } }
        public int RoomsOpen { get { int n = 0; foreach (var r in list) if (!r.Full && !r.Racing) n++; return list.Count == 0 ? 96 : n; } }
        public int BestPingMs { get { return 24; } }

        public MpRoomsMock(MpClient clock) { this.clock = clock; Problem = ""; }

        void Fire() { if (Changed != null) Changed(); }
        void Later(Action a) { clock.After(0.4 + rnd.NextDouble() * 0.3, () => { a(); Fire(); }); }

        static readonly string[] RoomNames = { "Sunday sprint", "No ghosts, real racing", "Clean racers only", "Parkside flat out",
            "Rookies welcome", "Late braking club", "India GP night", "Quick 3 laps", "Pro lobby", "Friends of Adi?" };
        static readonly string[] Hosts = { "Speedy_Adi", "Kiran.R", "apex_hunter", "Meera_07", "LateBraker", "turbo.tanvi",
            "Rohit_GP", "Nina.F2", "slipstream_sam", "Arjun99" };
        static readonly string[] Countries = { "IN", "IN", "GB", "IN", "DE", "IN", "IN", "BR", "US", "IN" };

        public void Refresh()
        {
            Loading = true; Fire();
            Later(() =>
            {
                Loading = false; Problem = "";
                list.Clear();
                for (int i = 0; i < RoomNames.Length; i++)
                {
                    int max = i % 3 == 0 ? 20 : i % 3 == 1 ? 12 : 8;
                    list.Add(new MpRoomInfo
                    {
                        Id = "room" + i, Name = RoomNames[i], HostName = Hosts[i], HostCountry = Countries[i],
                        Track = 1 + i % 10, Laps = 3 + (i % 3) * 2, Players = Math.Min(max, 1 + (i * 7) % max), Max = max,
                        AllowGhost = i % 2 == 0, Racing = i == 4, PingMs = 18 + (i * 13) % 90, Region = "Bangalore",
                    });
                }
                list.Sort((a, b) => Rank(a).CompareTo(Rank(b)));
            });
        }

        // screenshots: the list now, and straight into a room (results: after a race in it)
        public void FillNow()
        {
            Refresh();
            clock.CancelAll();
            Loading = false;
            list.Clear();
            for (int i = 0; i < RoomNames.Length; i++)
            {
                int max = i % 3 == 0 ? 20 : i % 3 == 1 ? 12 : 8;
                list.Add(new MpRoomInfo { Id = "room" + i, Name = RoomNames[i], HostName = Hosts[i], HostCountry = Countries[i], Track = 1 + i % 10,
                    Laps = 3 + (i % 3) * 2, Players = Math.Min(max, 1 + (i * 7) % max), Max = max, AllowGhost = i % 2 == 0, Racing = i == 4,
                    PingMs = 18 + (i * 13) % 90, Region = "Bangalore" });
            }
            list.Sort((a, b) => Rank(a).CompareTo(Rank(b)));
            Fire();
        }

        public void EnterNow(bool results)
        {
            if (list.Count == 0) FillNow();
            var r = list[0];
            r.Players = Math.Min(r.Max - 1, 8);
            Enter(r, false);
            var me = Lobby.Me;
            if (me != null) { me.Grid = 1; Lobby.Seats.Remove(me); Lobby.Seats.Insert(1, me); }
            for (int i = 0; i < Lobby.Seats.Count; i++) Lobby.Seats[i].Grid = i;
            if (results)
            {
                Lobby.Phase = MpPhase.Results;
                string[] gaps = { "32:41.207", "+1.384", "+4.910", "+9.552", "+15.031", "+21.770", "+33.402", "1 LAP", "DNF" };
                for (int i = 0; i < Lobby.Seats.Count; i++)
                {
                    var st = Lobby.Seats[i]; int xp = Math.Max(40, 140 - i * 15);
                    Lobby.Results.Add(new MpResultRow { PlayerId = st.PlayerId, Name = st.Name, Country = st.Country, Pos = i + 1, Time = gaps[Math.Min(i, gaps.Length - 1)], Xp = xp, XpText = "+" + xp + " XP", Me = st.Me });
                    st.Ready = i % 2 == 0 && !st.Me;
                }
                Lobby.Chat.Clear();
                Add(new MpChatLine { Text = "Race over: " + Lobby.Seats[0].Name + " wins", System = true });
                Add(new MpChatLine { PlayerId = Lobby.Seats[0].PlayerId, Name = Lobby.Seats[0].Name, Text = "GG! That last lap was close" });
                Add(new MpChatLine { PlayerId = MyId, Name = MyName, Text = "GG, almost had you at the last chicane", Me = true });
                if (Lobby.Seats.Count > 2) Add(new MpChatLine { PlayerId = Lobby.Seats[2].PlayerId, Name = Lobby.Seats[2].Name, Text = "Good race everyone" });
                if (Lobby.Seats.Count > 3) Add(new MpChatLine { PlayerId = Lobby.Seats[3].PlayerId, Name = Lobby.Seats[3].Name, Text = "One more?" });
            }
            Fire();
        }

        static int Rank(MpRoomInfo r) { return (r.Full || r.Racing ? 1000 : 0) + r.PingMs; }

        MpRoomInfo Find(string id) { foreach (var r in list) if (r.Id == id) return r; return null; }

        void Enter(MpRoomInfo r, bool host)
        {
            var l = new MpLobby { Room = r, IAmHost = host, InviteCode = "K7Q2XD" };
            if (!host)
                for (int i = 0; i < r.Players; i++)
                    l.Seats.Add(new MpSeat { PlayerId = "20000000" + i.ToString("00"), Name = i == 0 ? r.HostName : Hosts[(i + 3) % Hosts.Length] + i,
                        Country = Countries[i % Countries.Length], Host = i == 0, Ready = i % 3 != 2, PingMs = 20 + i * 4, Grid = i });
            l.Seats.Add(new MpSeat { PlayerId = MyId, Name = MyName, Country = MyCountry, Host = host, Me = true, Grid = l.Seats.Count, PingMs = 24 });
            r.Players = l.Seats.Count;
            Lobby = l;
            if (!host)
            {
                Add(new MpChatLine { PlayerId = l.Seats[0].PlayerId, Name = l.Seats[0].Name, Text = "Welcome! 2 more and we go" });
                if (l.Seats.Count > 2) Add(new MpChatLine { PlayerId = l.Seats[1].PlayerId, Name = l.Seats[1].Name, Text = "Ghost off, clean racing please" });
            }
            Add(new MpChatLine { Text = MyName + " joined", System = true });
        }

        public void Join(string roomId, Action<string> done)
        {
            Later(() =>
            {
                var r = Find(roomId);
                if (r == null) { done("gone"); return; }
                if (r.Full) { done("full"); return; }
                Enter(r, false); done("");
            });
        }

        public void JoinByCode(string code, Action<string> done)
        {
            Later(() =>
            {
                if (code == null || code.Trim().ToUpperInvariant() != "K7Q2XD") { done("code"); return; }
                Enter(new MpRoomInfo { Id = "private1", Name = "Friends race", HostName = "Kiran.R", HostCountry = "IN", Players = 3, Max = 12, Private = true, PingMs = 22 }, false);
                done("");
            });
        }

        public void QuickJoin(Action<string> done)
        {
            Later(() =>
            {
                foreach (var r in list) if (!r.Full && !r.Racing) { Enter(r, false); done(""); return; }
                Enter(new MpRoomInfo { Id = "mine", Name = MyName + "'s room", HostName = MyName, HostCountry = MyCountry, Max = 12, PingMs = 20 }, true);
                done("");
            });
        }

        public void Create(MpRoomSettings s, Action<string> done)
        {
            Later(() =>
            {
                var r = new MpRoomInfo { Id = "mine", Name = s.Name.Length > 0 ? s.Name : MyName + "'s room", HostName = MyName, HostCountry = MyCountry,
                    Track = s.Track, Laps = s.Laps, CarClass = s.CarClass, Max = Math.Max(2, Math.Min(20, s.Max)), Private = s.Private,
                    AllowGhost = s.AllowGhost, PingMs = 20, Region = "Bangalore" };
                Enter(r, true);
                done("");
            });
        }

        public void Leave() { Lobby = null; Fire(); }

        readonly HashSet<string> muted = new HashSet<string>();
        public void Mute(string playerId, bool mute) { if (mute) muted.Add(playerId); else muted.Remove(playerId); Fire(); }
        public bool Muted(string playerId) { return muted.Contains(playerId); }

        double lastSay = -10;
        public void SayChat(string text, Action<string> done)
        {
            text = (text ?? "").Trim();
            if (Lobby == null || text.Length == 0) { done("gone"); return; }
            if (text.Length > MpRooms.ChatMax) text = text.Substring(0, MpRooms.ChatMax);
            if (clock.Clock() - lastSay < 1) { done("fast"); return; }
            lastSay = clock.Clock();
            Add(new MpChatLine { PlayerId = MyId, Name = MyName, Text = text, Me = true });
            Fire(); done("");
            if (Lobby.Seats.Count > 1)
                Later(() => { var o = Lobby != null && Lobby.Seats.Count > 1 ? Lobby.Seats[0] : null; if (o != null && !o.Me) Add(new MpChatLine { PlayerId = o.PlayerId, Name = o.Name, Text = MpRooms.QuickLines[rnd.Next(MpRooms.QuickLines.Length)] }); });
        }

        void Add(MpChatLine l)
        {
            if (Lobby == null) return;
            Lobby.Chat.Add(l);
            if (Lobby.Chat.Count > MpRooms.ChatKeep) Lobby.Chat.RemoveAt(0);
        }

        public void SetReady(bool ready) { var m = Lobby != null ? Lobby.Me : null; if (m != null) { m.Ready = ready; Fire(); } }

        public void SetGhost(bool ghost)
        {
            var m = Lobby != null ? Lobby.Me : null;
            if (m != null && Lobby.Room.AllowGhost) { m.Ghost = ghost; Fire(); }
        }

        public void Invite(string playerId, Action<string> done)
        {
            Later(() => done(playerId != null && playerId.Length == 10 ? "" : "player"));
        }

        public void Kick(string playerId)
        {
            if (Lobby == null || !Lobby.IAmHost) return;
            Lobby.Seats.RemoveAll(s => s.PlayerId == playerId && !s.Me);
            Lobby.Room.Players = Lobby.Seats.Count;
            Fire();
        }

        public void StartRace(Action<string> done)
        {
            Later(() => done(Lobby != null && Lobby.CanStart ? "" : "notready"));
        }
    }
}
