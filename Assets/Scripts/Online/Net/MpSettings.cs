// MpSettings.cs — the player's game settings on their online account (Adi, Dec 17: "when I log in through Google, you
// should also store my settings"; Server/nakama/src/settings.ts). Pure C# (NetCheck builds it alone): which settings
// travel and how they are read and written on the phone is MpSettingsSync (Online/MpSettingsSync.cs).
//  * Load: the account's copy {t (server save time, ms; 0 = none), v (key -> number or string)}.
//  * Save: the phone's copy as a flat JSON object; answers the server's save time.
//  * Decide: what to do after a sign-in, from what the phone remembers of its last sync.
using System;
using System.Collections.Generic;

namespace F2Online
{
    public enum MpSettingsStep { Nothing, Push, Apply }

    public sealed class MpSettings
    {
        readonly MpClient client;
        public MpSettings(MpClient client) { this.client = client; }

        public void Load(Action<bool, long, Dictionary<string, object>> done)
        {
            client.Rpc("mp_settings", "{}", r =>
            {
                bool ok = r.Ok && MpJson.Bool(r.Json, "ok");
                done(ok, ok ? (long)MpJson.Num(r.Json, "t") : 0, ok ? MpJson.Obj(r.Json, "v") : null);
            });
        }

        // values: the settings as a JSON object ("{...}")
        public void Save(string values, Action<bool, long> done)
        {
            client.Rpc("mp_settings_set", "{\"v\":" + values + "}", r =>
            {
                bool ok = r.Ok && MpJson.Bool(r.Json, "ok");
                done(ok, ok ? (long)MpJson.Num(r.Json, "t") : 0);
            });
        }

        // serverT: the account copy's save time (0 = none). sameAccount: the phone last synced with this account.
        // syncedT: the save time of that last sync. localEdited: the phone's settings changed since then.
        //  - nothing on the account: send the phone's;
        //  - another account, or a new phone: the account's copy wins (it is "my settings");
        //  - changed on another phone since, and not here: take it; changed here: send it (the phone in hand wins).
        public static MpSettingsStep Decide(long serverT, bool sameAccount, long syncedT, bool localEdited)
        {
            if (serverT <= 0) return MpSettingsStep.Push;
            if (!sameAccount) return MpSettingsStep.Apply;
            if (localEdited) return MpSettingsStep.Push;
            return serverT > syncedT ? MpSettingsStep.Apply : MpSettingsStep.Nothing;
        }

        // a short stable hash of the phone's settings text (FNV-1a), to tell whether they changed since the last sync
        public static string Hash(string s)
        {
            uint h = 2166136261;
            for (int i = 0; i < s.Length; i++) { h ^= s[i]; h *= 16777619; }
            return h.ToString("x8");
        }
    }
}
