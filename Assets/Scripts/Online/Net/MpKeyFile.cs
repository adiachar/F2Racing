// MpKeyFile.cs — the account's sign-in keys in a small file outside Android's backups (MpUnity.cs MpPrefs gives it the
// app's no-backup folder; Dec 22 audit: auto backup copied PlayerPrefs, and so a working login). Pure C#: tested in
// Tools/NetCheck ("key file"). Built so a login is never lost:
//  * keys an older build left in the other store (PlayerPrefs) move here, and leave that store only once the file was
//    written; while the file can't be written (a full disk) they stay where they were and are read from there.
//  * the file is written to "<file>.tmp" and then swapped in (File.Replace); a phone killed in between leaves the .tmp,
//    which the next start reads (and writes back as the file).
// Lines "key<TAB>value"; values are tokens and keys (no tab, no line break). Read once, written on a sign-in change.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace F2Online
{
    public sealed class MpKeyFile : IMpStore
    {
        readonly string file;
        readonly IMpStore other;          // everything that isn't a sign-in key (and an older build's keys)
        readonly string[] secret;
        readonly Dictionary<string, string> keys = new Dictionary<string, string>();
        bool dirty, migrating, broken, fromTmp;   // broken: the file is there but can't be read: never written over, the old store is used
        public bool LastWriteOk = true;  // (tests)
        public bool TestNoReplace;         // (tests) File.Replace throws, as it might on a phone: the fallback swap

        public MpKeyFile(string file, IMpStore other, string[] secret)
        {
            this.file = file; this.other = other; this.secret = secret;
            if (!ReadInto(file))
            {
                if (File.Exists(file) || Directory.Exists(file)) { broken = true; return; } // there but unreadable: leave it alone
                if (File.Exists(file + ".tmp") && ReadInto(file + ".tmp", true)) { dirty = true; fromTmp = true; }   // killed mid-swap
            }
            foreach (var k in secret)
            {
                string v = other.Get(k);
                // a .tmp may be cut short (a phone that died during the first write): the old store's value wins then
                if (v.Length > 0 && (fromTmp || !keys.ContainsKey(k))) { if (!keys.TryGetValue(k, out string o) || o != v) { keys[k] = v; dirty = true; } }
                if (v.Length > 0) migrating = true;
            }
            Save();
        }

        // whole lines only: a line without its line break is the cut end of a write (Write ends every line with one)
        bool ReadInto(string path, bool tmp = false)
        {
            try
            {
                if (!File.Exists(path)) return false;   // (a folder of that name too: Directory.Exists above)
                string text = File.ReadAllText(path);
                int at = 0;
                while (at < text.Length)
                {
                    int nl = text.IndexOf('\n', at);
                    if (nl < 0) break;                  // cut short
                    int t = text.IndexOf('\t', at, nl - at);
                    if (t > at) keys[text.Substring(at, t - at)] = text.Substring(t + 1, nl - t - 1);
                    at = nl + 1;
                }
                return true;
            }
            catch (Exception) { return false; }
        }

        bool IsSecret(string k) { return Array.IndexOf(secret, k) >= 0; }

        public string Get(string k)
        {
            if (broken || !IsSecret(k)) return other.Get(k);
            return keys.TryGetValue(k, out string v) ? v : "";
        }

        public void Set(string k, string v)
        {
            if (broken || !IsSecret(k)) { other.Set(k, v); return; }
            v = v ?? "";
            if (!keys.TryGetValue(k, out string o) || o != v) { keys[k] = v; dirty = true; }
            if (migrating) other.Set(k, v);       // the file isn't safe yet: the old store keeps the newest too
        }

        public void Delete(string k)
        {
            if (broken || !IsSecret(k)) { other.Delete(k); return; }
            if (keys.Remove(k)) dirty = true;
            if (migrating) other.Delete(k);
        }

        public void Save()
        {
            if (broken) { other.Save(); return; }
            if (dirty) Write();
            // the file holds every key: only now do the old copies go
            if (migrating && !dirty)
            {
                foreach (var k in secret) other.Delete(k);
                migrating = false;
            }
            other.Save();
        }

        void Write()
        {
            string tmp = file + ".tmp";
            try
            {
                var sb = new StringBuilder();
                foreach (var kv in keys) sb.Append(kv.Key).Append('\t').Append(kv.Value).Append('\n');
                File.WriteAllText(tmp, sb.ToString());
                if (File.Exists(file))
                {
                    try { if (TestNoReplace) throw new PlatformNotSupportedException(); File.Replace(tmp, file, null); }
                    catch (Exception) when (File.Exists(tmp)) { File.Delete(file); File.Move(tmp, file); }   // a kill in between: the .tmp is read
                }
                else File.Move(tmp, file);
                dirty = false; LastWriteOk = true;
            }
            catch (Exception) { LastWriteOk = false; }   // kept dirty: tried again at the next Save; the old store still has the keys while migrating
        }
    }
}
