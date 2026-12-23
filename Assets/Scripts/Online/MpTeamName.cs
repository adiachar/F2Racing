// MpTeamName.cs — the own team's name and the server (Adi, Dec 23: no real team names, and no name twice, "like how we do
// the naming thing"). The server judges it (Server/nakama/src/team.ts); PlayerTeam.cs keeps it.
//  * Ask(name): the My Team page's typed name. The phone answers a bad shape and the game's 11 teams itself; else the
//    server does. With no network or no account the name is kept on this phone, not yet checked (PlayerTeam.CheckedFor).
//  * A name not checked yet is sent the next time the account is online (the My Team page or the multiplayer screens). If
//    it is refused there, the team is "My team" again. A phone new to the account takes the account's name.
//  * Nothing runs in a race: a name changes on the menu pages only.
using System;
using F2Online;
using UnityEngine;

public static class MpTeamName
{
    static MpAccount acc;
    static bool busy;

    internal static void Hook(MpAccount account) { acc = account; account.Changed += OnChanged; }

    // the My Team page is up: connect, if this phone has an account (nothing is made for one that has none)
    public static void Open() { if (Mp.Ready && !MpScreens.Open && PlayerPrefs.GetString(MpAccount.KDevice, "").Length > 0) Mp.Account.Start(); }
    public static void Close() { if (acc != null && !MpScreens.Open) acc.Stop(); }

    static bool Online => acc != null && acc.State == MpState.Online && acc.PlayerId.Length > 0;
    static bool OnMenu() { var gm = UnityEngine.Object.FindAnyObjectByType<GameManager>(); return gm != null && gm.CanReloadAccountSettings; }

    // done(why): "" = the name is his, "net" = kept on this phone, else refused (nothing changed; MpNames.SayTeam says it)
    public static void Ask(string name, Action<string> done)
    {
        name = PlayerTeam.Clean(name);
        string why = name.Length == 0 ? "" : MpNames.TeamShape(name);
        if (why.Length == 0 && PlayerTeam.Taken(name)) why = "game";
        if (why.Length > 0) { done(why); return; }
        if (!Online || busy) { PlayerTeam.SetName(name, ""); done("net"); return; }
        busy = true; string pid = acc.PlayerId;
        acc.ClaimTeam(name, w =>
        {
            busy = false;
            if (w == "rate") w = "net";
            if ((w == "" || w == "net") && OnMenu()) PlayerTeam.SetName(name, w == "" ? pid : "");
            done(w);
        });
    }

    static void OnChanged()
    {
        if (busy || !Online) return;
        string pid = acc.PlayerId;
        bool mine = PlayerTeam.CheckedFor == pid;
        if (mine ? acc.Team.Length > 0 && acc.Team != PlayerTeam.Name : !PlayerTeam.HasName && acc.Team.Length > 0)
        {
            if (OnMenu()) PlayerTeam.SetName(acc.Team, pid);       // another phone changed it, or this one is new
            return;
        }
        if (mine || !PlayerTeam.HasName) return;
        busy = true; string name = PlayerTeam.Name;
        acc.ClaimTeam(name, w =>
        {
            busy = false;
            if (w == "net" || w == "rate" || PlayerTeam.Name != name || !OnMenu()) return;    // tried again next time
            PlayerTeam.SetName(w == "" ? name : "", w == "" ? pid : "");
        });
    }
}
