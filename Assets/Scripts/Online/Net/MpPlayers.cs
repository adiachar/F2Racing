// MpPlayers.cs — finding other drivers, their driver card, and friends (Docs/MULTIPLAYER.md "Player search", "Friends";
// Server/nakama/src/search.ts, card.ts, friends.ts). Pure C# (NetCheck builds it alone): the screens (MpUiPlayers) read
// the lists and strings here, which are made once when an answer arrives, never while drawing.
//  * Search(q): a name start or a 10-digit Player ID; typed text waits SearchPause seconds so a word is one call.
//  * Online(): some of the drivers online now; Friends(): requests to you first, then friends online, then the rest.
//  * Card(id): the full card of one driver (the popup). Add / Remove: friend requests, accept, decline, unfriend.
//  * PushMyCard: the player's own card values go to the server (the phone keeps them for now; the server checks them).
using System;
using System.Collections.Generic;

namespace F2Online
{
    public sealed class MpPlayerRow
    {
        public string Id = "", Name = "", Country = "";
        public int Online;                 // 0 offline, 1 online, 2 racing
        public int Level = 1;
        public int Tier = -1, Div;         // ranked: -1 not placed this season; 0..5 Bronze .. Champion; div 0..2 = III II I
        public int Avatar, Photo;          // card picture 0..7 (255 = custom photo), photo version (0 = none)
        public int Friend = -1;            // -1 none, 0 friends, 1 you asked, 2 they asked you
        public string Sub = "", RankText = "", OnlineText = "", IdText = "";
        public bool Invited;               // sent an invite to the room from this list
        public bool Closed;                // a placeholder driver: no friend requests or invites (Server placeholder.ts)
    }

    public sealed class MpCard
    {
        public string Id = "", Name = "", Country = "";
        public int Num = 1, Helmet, Avatar, Background, Level = 1, Dr, Sr = 1, Races, Wins, Podiums;
        public int Tier = -1, Div, Rp, Photo, Friend = -1, Online;
        public bool Hidden, Closed;        // Closed: a placeholder driver (no friend requests or invites)
        public string IdText = "", OnlineText = "";
    }

    public sealed class MpPlayers
    {
        // the status title for a level ("ELITE"): the menus' own (MenuUI.StatusNames, set by MpUnity), not a copy here
        public static Func<int, string> StatusTitle = level => "";
        public static readonly string[] TierNames = { "BRONZE", "SILVER", "GOLD", "PLATINUM", "DIAMOND", "CHAMPION" };
        static readonly string[] Roman = { "III", "II", "I" };
        public const double SearchPause = 0.45;

        public static string RankName(int tier, int div)
        {
            if (tier < 0) return "UNRANKED";
            if (tier >= 5) return TierNames[5];
            return TierNames[tier] + " " + Roman[Math.Max(0, Math.Min(2, div))];
        }
        // "482 913 0571"
        public static string SpacedId(string id) { return id != null && id.Length == 10 ? id.Substring(0, 3) + " " + id.Substring(3, 3) + " " + id.Substring(6) : id ?? ""; }

        readonly MpClient client;
        public MpPlayers(MpClient client) { this.client = client; }

        // ---- lists: Results (the search), OnlineList, FriendsList; Busy while a call runs; Problem a line when one failed
        public readonly List<MpPlayerRow> Results = new List<MpPlayerRow>(), OnlineList = new List<MpPlayerRow>(), FriendsList = new List<MpPlayerRow>();
        readonly List<MpPlayerRow> spare = new List<MpPlayerRow>();
        public int OnlineCount = -1, FriendAsks, FriendsOnline, Friends;
        public bool Busy;
        public string Problem = "", Query = "";
        public int Version;                // +1 on every change (the screens rebuild their strings only then)
        public Action Changed;

        void Fire() { Version++; if (Changed != null) Changed(); }

        string typed = ""; int typedSeq;
        // the search box changed: wait for a pause, then ask (an empty box clears the results)
        public void Type(string q)
        {
            q = (q ?? "").Trim();
            if (q == typed) return;
            typed = q;
            int seq = ++typedSeq;
            if (q.Length == 0) { Recycle(Results); Query = ""; Problem = ""; Fire(); return; }
            client.After(SearchPause, () => { if (seq == typedSeq) Search(q); });
        }

        public void Search(string q)
        {
            Busy = true; Fire();
            client.Rpc("mp_player_search", new MpJson.W().Add("q", q).Done(), r =>
            {
                Busy = false;
                if (q != typed && typed.Length > 0) return;          // an older search: a newer one is on its way
                Query = q;
                Fill(Results, r);
            });
        }

        public void Online()
        {
            client.Rpc("mp_online_list", "{}", r =>
            {
                if (r.Ok && MpJson.Bool(r.Json, "ok")) OnlineCount = MpJson.Int(r.Json, "online", -1);
                Fill(OnlineList, r);
            });
        }

        public void LoadFriends()
        {
            client.Rpc("mp_friends", "{}", r =>
            {
                if (r.Ok && MpJson.Bool(r.Json, "ok")) { FriendAsks = MpJson.Int(r.Json, "asks"); FriendsOnline = MpJson.Int(r.Json, "online"); }
                Fill(FriendsList, r);
                int n = 0; for (int i = 0; i < FriendsList.Count; i++) if (FriendsList[i].Friend == 0) n++;
                Friends = n;
                Fire();
            });
        }

        void Recycle(List<MpPlayerRow> list) { for (int i = 0; i < list.Count; i++) spare.Add(list[i]); list.Clear(); }

        void Fill(List<MpPlayerRow> list, MpResult r)
        {
            if (!r.Ok || !MpJson.Bool(r.Json, "ok"))
            {
                Problem = r.NoNet ? "No connection" : MpJson.Str(r.Json, "why") == "rate" ? "Too fast, try again in a moment" :
                          MpJson.Str(r.Json, "why") == "short" ? "Type two letters or a Player ID" : "Couldn't load drivers";
                Fire(); return;
            }
            Problem = "";
            Recycle(list);
            var rows = MpJson.Arr(r.Json, "rows");
            if (rows != null)
                foreach (var o in rows)
                {
                    MpPlayerRow p;
                    if (spare.Count > 0) { p = spare[spare.Count - 1]; spare.RemoveAt(spare.Count - 1); } else p = new MpPlayerRow();
                    p.Id = MpJson.Str(o, "id"); p.Name = MpJson.Str(o, "n"); p.Country = MpJson.Str(o, "cc");
                    p.Online = MpJson.Int(o, "on"); p.Level = MpJson.Int(o, "lv", 1);
                    p.Tier = MpJson.Int(o, "t", -1); p.Div = MpJson.Int(o, "dv");
                    p.Avatar = MpJson.Int(o, "av"); p.Photo = MpJson.Int(o, "ph"); p.Friend = MpJson.Int(o, "fs", -1); p.Closed = MpJson.Int(o, "cl") == 1;
                    p.Invited = invited.Contains(p.Id);
                    Strings(p);
                    list.Add(p);
                }
            Fire();
        }

        public static void Strings(MpPlayerRow p)
        {
            p.Sub = (p.Country.Length > 0 ? p.Country + "  ·  " : "") + "LV " + p.Level + "  ·  " + StatusTitle(p.Level);
            p.RankText = RankName(p.Tier, p.Div);
            p.OnlineText = p.Online == 2 ? "RACING" : p.Online == 1 ? "ONLINE" : "OFFLINE";
            p.IdText = SpacedId(p.Id);
        }

        // ---- one driver's card (the popup); Shown is the last one asked for (null while loading)
        public MpCard Shown;
        public string ShownId = "";
        public void Card(string id, Action<MpCard> done)
        {
            ShownId = id ?? ""; Shown = null; Fire();
            client.Rpc("mp_card", new MpJson.W().Add("id", ShownId).Done(), r =>
            {
                if (id != ShownId) return;
                if (!r.Ok || !MpJson.Bool(r.Json, "ok")) { Problem = r.NoNet ? "No connection" : "Couldn't load this driver"; Fire(); if (done != null) done(null); return; }
                var j = r.Json;
                var c = new MpCard
                {
                    Id = MpJson.Str(j, "id"), Name = MpJson.Str(j, "n"), Country = MpJson.Str(j, "cc"), Num = MpJson.Int(j, "num", 1),
                    Helmet = MpJson.Int(j, "helmet"), Avatar = MpJson.Int(j, "avatar"), Background = MpJson.Int(j, "bg"), Level = MpJson.Int(j, "level", 1),
                    Dr = MpJson.Int(j, "dr"), Sr = MpJson.Int(j, "sr", 1), Races = MpJson.Int(j, "races"), Wins = MpJson.Int(j, "wins"),
                    Podiums = MpJson.Int(j, "podiums"), Photo = MpJson.Int(j, "photo"), Friend = MpJson.Int(j, "fs", -1),
                    Online = MpJson.Int(j, "on"), Hidden = MpJson.Int(j, "hidden") == 1, Closed = MpJson.Int(j, "closed") == 1,
                };
                var rk = MpJson.Obj(j, "rank");
                if (rk != null) { c.Tier = MpJson.Int(rk, "t", -1); c.Div = MpJson.Int(rk, "dv"); c.Rp = MpJson.Int(rk, "rp"); }
                c.IdText = SpacedId(c.Id);
                c.OnlineText = c.Online == 2 ? "RACING NOW" : c.Online == 1 ? "ONLINE" : "OFFLINE";
                Shown = c; Problem = "";
                Fire();
                if (done != null) done(c);
            });
        }

        // ---- friends: add (a request, or accept one) and remove (decline, take back, unfriend); done(fs or why)
        public void Add(string id, Action<string> done) { FriendCall("mp_friend_add", id, done); }
        public void Remove(string id, Action<string> done) { FriendCall("mp_friend_remove", id, done); }
        void FriendCall(string rpc, string id, Action<string> done)
        {
            client.Rpc(rpc, new MpJson.W().Add("id", id ?? "").Done(), r =>
            {
                string why = !r.Ok ? (r.NoNet ? "net" : "x") : MpJson.Bool(r.Json, "ok") ? "" : MpJson.Str(r.Json, "why");
                if (why.Length == 0)
                {
                    int fs = MpJson.Int(r.Json, "fs", -1);
                    SetFriend(Results, id, fs); SetFriend(OnlineList, id, fs); SetFriend(FriendsList, id, fs);
                    if (Shown != null && Shown.Id == id) Shown.Friend = fs;
                    LoadFriends();
                }
                else Fire();
                if (done != null) done(why);
            });
        }
        static void SetFriend(List<MpPlayerRow> l, string id, int fs) { for (int i = 0; i < l.Count; i++) if (l[i].Id == id) l[i].Friend = fs; }
        public static string FriendSay(string why)
        {
            switch (why)
            {
                case "": return "";
                case "full": return "Your friends list is full";
                case "theirs": return "Their friends list is full";
                case "closed": return "Not taking friend requests right now";
                case "rate": return "Too fast, try again in a moment";
                case "net": return "No connection";
                default: return "Couldn't do that";
            }
        }

        // ---- invites sent from these lists (kept per room: the screens clear it on a new room)
        readonly HashSet<string> invited = new HashSet<string>();
        public void MarkInvited(string id)
        {
            invited.Add(id);
            SetInvited(Results, id); SetInvited(OnlineList, id); SetInvited(FriendsList, id);
            Fire();
        }
        public bool IsInvited(string id) { return invited.Contains(id); }
        public void UnmarkInvited(string id)
        {
            invited.Remove(id);
            SetInvited(Results, id, false); SetInvited(OnlineList, id, false); SetInvited(FriendsList, id, false);
            Fire();
        }
        static void SetInvited(List<MpPlayerRow> l, string id, bool on = true) { for (int i = 0; i < l.Count; i++) if (l[i].Id == id) l[i].Invited = on; }
        public void ClearInvited() { invited.Clear(); ClearInvited(Results); ClearInvited(OnlineList); ClearInvited(FriendsList); }
        static void ClearInvited(List<MpPlayerRow> l) { for (int i = 0; i < l.Count; i++) l[i].Invited = false; }

        public void Report(string id, Action<bool> done)
        {
            client.Rpc("mp_card_report", new MpJson.W().Add("id", id ?? "").Done(), r => { if (done != null) done(r.Ok && MpJson.Bool(r.Json, "ok")); });
        }

        // ---- the player's own card to the server (checked there: ranges, unlocks, numbers that only go up)
        long pushedKey = long.MinValue;
        public void PushMyCard(int num, int avatar, int bg, int level, int dr, int sr, int races, int wins, int podiums)
        {
            long key = ((((((((long)num * 9 + avatar) * 7 + bg) * 101 + level) * 100003 + dr) * 7 + sr) * 1000003 + races) * 1009 + wins) * 1013 + podiums;
            if (key == pushedKey) return;
            pushedKey = key;
            var w = new MpJson.W().Add("num", num).Add("helmet", 0).Add("avatar", avatar).Add("bg", bg).Add("level", level).Add("dr", dr)
                .Add("sr", sr).Add("races", races).Add("wins", wins).Add("podiums", podiums);
            client.Rpc("mp_card_set", w.Done(), r => { if (!r.Ok) pushedKey = long.MinValue; });   // try again next time on no answer
        }
    }
}
