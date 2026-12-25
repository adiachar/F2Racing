// MpSettingsSync.cs — the player's settings travel with their online account (Adi, Dec 17: "when I log in through
// Google, you should also store my settings"; Net/MpSettings.cs, Server/nakama/src/settings.ts).
//  * Which: controls, assists, camera, HUD and sound (Adi chose it: graphics and car setup stay on each phone, career
//    and XP stay on the phone). The list is Keys below; a key the phone never set is not sent.
//  * When: after each sign-in (the account's copy is loaded; MpSettings.Decide says whether to take it or send the
//    phone's), and when the game goes to the background if the settings changed. Never while drawing or racing:
//    the account's copy is put in only on the menu pages (GameManager.ReloadAccountSettings), else at the next sign-in.
//  * The phone remembers its last sync in PlayerPrefs "mp.setFor" (Player ID), "mp.setAt" (server time) and
//    "mp.setHash" (Docs/SAVE-KEYS.md).
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using F2Online;
using UnityEngine;

public static class MpSettingsSync
{
    // 'i' int, 'f' float (the types the game saves them with, Docs/SAVE-KEYS.md)
    static readonly string[] Keys =
    {
        // controls
        "tilt", "tiltInv", "tiltSmooth", "tiltDz", "tiltDzF", "tiltLock", "tiltRT", "tiltRange", "tiltRangeF", "speedSteer",
        "steerGain", "steerCurve", "steerLock", "steerRet", "gasMode", "brakeMode", "brakeGain", "brakeCurve", "brakeJolt",
        "lookBackBtn", "haptics",
        // assists and race rules
        "tc", "abs", "steerAssist", "brakeAssist", "lineMode", "coach", "damage", "flags",
        // camera
        "cam", "fovChase", "fovCockpit", "camShake", "seatFwd", "seatUp", "haloBack", "haloCockpit",
        // HUD, units, race start and end
        "hudDelta", "hudInfo", "hudMap", "hudMapMode", "hudMapMode2", "hudSectors", "hudTower", "hudNameTags", "units",
        "showFps", "preRace", "postRace", "teamRadio", "commentaryMode",
        // sound
        "snd", "volMaster", "volEngine", "volFx", "volTyres", "volCommentary",
    };
    static readonly string Types = "iiiifiiififfffiiffiiiiiiiiiiiiffffffiiiiiiiiiiiiiiiifffff";   // one letter per key, in order
    const string PedalMark = "pedalV"; // only in the account's copy, never a key on the phone
    const string KFor = "mp.setFor", KAt = "mp.setAt", KHash = "mp.setHash";

    static MpAccount acc;
    static MpSettings net;
    static string syncedFor = "";     // the Player ID synced since the game started ("" = not yet)
    static bool busy;

    internal static void Hook(MpAccount account)
    {
        if (Types.Length != Keys.Length) { Debug.LogError("MpSettingsSync: Keys and Types differ"); return; }
        acc = account;
        net = new MpSettings(account.Client);
        account.Changed += OnChanged;
    }

    static void OnChanged()
    {
        if (busy || acc.State != MpState.Online || acc.PlayerId.Length == 0 || acc.PlayerId == syncedFor) return;
        busy = true;
        string pid = acc.PlayerId;
        net.Load((ok, t, v) =>
        {
            busy = false;
            if (!ok || acc.PlayerId != pid) return;           // tried again at the next change
            string snap = Snapshot();
            long.TryParse(Prefs.GetString(KAt, "0"), out long at);
            bool same = Prefs.GetString(KFor, "") == pid;
            var step = MpSettings.Decide(t, same, at, MpSettings.Hash(snap) != Prefs.GetString(KHash, ""));
            if (step == MpSettingsStep.Apply)
            {
                if (!Apply(v)) return;                        // not on a menu page: the next sign-in does it
                Synced(pid, t, Snapshot());
            }
            else if (step == MpSettingsStep.Push) Push(pid, snap);
            else syncedFor = pid;
        });
    }

    // the game went to the background: send the settings if they changed since the last sync
    internal static void Paused()
    {
        if (acc == null || busy || syncedFor.Length == 0 || acc.State != MpState.Online || acc.PlayerId != syncedFor) return;
        string snap = Snapshot();
        if (MpSettings.Hash(snap) != Prefs.GetString(KHash, "")) Push(syncedFor, snap);
    }

    static void Push(string pid, string snap)
    {
        busy = true;
        net.Save(snap, (ok, t) => { busy = false; if (ok) Synced(pid, t, snap); });
    }

    static void Synced(string pid, long t, string snap)
    {
        syncedFor = pid;
        Prefs.SetString(KFor, pid);
        Prefs.SetString(KAt, t.ToString(CultureInfo.InvariantCulture));
        Prefs.SetString(KHash, MpSettings.Hash(snap));
        Prefs.Save();
    }

    // the phone's settings on the list, as one JSON object (keys the phone never set are left out)
    static string Snapshot()
    {
        var sb = new StringBuilder(1024).Append('{');
        for (int i = 0; i < Keys.Length; i++)
        {
            if (!Prefs.HasKey(Keys[i])) continue;
            if (sb.Length > 1) sb.Append(',');
            sb.Append('"').Append(Keys[i]).Append("\":");
            if (Types[i] == 'f') sb.Append(((double)Prefs.GetFloat(Keys[i])).ToString("R", CultureInfo.InvariantCulture));
            else sb.Append(Prefs.GetInt(Keys[i]).ToString(CultureInfo.InvariantCulture));
        }
        // a slider pedal in here was chosen after everyone moved to press = full (settings v9, Dec 22): say so (see Apply).
        // Only with a pedal the player chose, so every other phone's copy and its hash stay as they were.
        // 10 (Dec 25): a simple brake in here was chosen too (the default is Auto, 2)
        if (Prefs.GetInt("gasMode", 1) == 0 || Prefs.GetInt("brakeMode", 2) != 2) sb.Append(",\"").Append(PedalMark).Append("\":10");
        return sb.Append('}').ToString();
    }

    // the account's copy onto the phone, then the game reads it again; false (nothing changed) when not on a menu page
    static bool Apply(Dictionary<string, object> v)
    {
        var gm = Object.FindAnyObjectByType<GameManager>();
        if (v == null || gm == null || !gm.CanReloadAccountSettings) return false;
        for (int i = 0; i < Keys.Length; i++)
        {
            if (!v.TryGetValue(Keys[i], out object o) || !(o is double d) || double.IsNaN(d) || double.IsInfinity(d)) continue;
            if (Types[i] == 'f') Prefs.SetFloat(Keys[i], (float)d);
            else Prefs.SetInt(Keys[i], (int)System.Math.Round(d));
        }
        // a copy from before Dec 22 still holds the old slider pedals: a sign-in on a new phone must not bring them back
        double mark = v.TryGetValue(PedalMark, out object pm) && pm is double pd ? pd : 0;
        if (mark < 9) { Prefs.SetInt("gasMode", 1); Prefs.SetInt("brakeMode", 2); }
        else if (mark < 10 && Prefs.GetInt("brakeMode", 2) == 1) Prefs.SetInt("brakeMode", 2); // the old default, not a choice
        Prefs.Save();
        gm.ReloadAccountSettings();
        return true;
    }
}
