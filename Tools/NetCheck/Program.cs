// NetCheck: runs the game's online account code (Assets/Scripts/Online/Net) against a real server, the way the game
// does (callbacks on one thread, a ticking clock), with no Unity. README.md says how to start a local server.
//   dotnet run -c Release -- [server url] [server key]
// Checks: the JSON reader, the name rules against the server's own (Server/nakama/build/index.js, through node),
// then sign-up, the live name check, claims, silent sign-in, expired and bad sessions, a dead network and a weak
// one, rename rules, country, and account delete.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Text;
using F2Online;

static class Program
{
    static int fails, checks;
    static void Ok(string what, bool cond, string detail = null)
    {
        checks++;
        if (!cond) { fails++; Console.WriteLine("FAIL " + what + (detail != null ? ": " + detail : "")); }
    }

    static readonly Stopwatch watch = Stopwatch.StartNew();
    static double Clock() { return watch.Elapsed.TotalSeconds; }
    static readonly ConcurrentQueue<Action> main = new ConcurrentQueue<Action>();

    // the game's main loop, until cond holds (true) or the time runs out (false)
    static bool Pump(Func<bool> cond, double sec, params MpClient[] clients)
    {
        double end = Clock() + sec;
        while (Clock() < end)
        {
            Action a;
            while (main.TryDequeue(out a)) a();
            foreach (var c in clients) c.Tick();
            if (cond()) return true;
            Thread.Sleep(3);
        }
        return cond();
    }

    // HttpClient as IMpHttp: answers come back through the main-loop queue, like UnityWebRequest's
    sealed class Http : IMpHttp
    {
        static readonly HttpClient hc = new HttpClient();
        public string Ip;                   // X-Forwarded-For (a local server reads it): its own address per run
        public int Calls;                   // requests sent
        public int DropNext;                // the next N requests get no answer (a weak network)
        public readonly List<string> Paths = new List<string>();

        public void Send(string method, string url, string auth, string body, int timeoutSec, Action<int, string> done)
        {
            Calls++;
            Paths.Add(new Uri(url).AbsolutePath);
            if (DropNext > 0)
            {
                DropNext--;
                Task.Delay(50).ContinueWith(_ => main.Enqueue(() => done(0, "")));
                return;
            }
            var req = new HttpRequestMessage(new HttpMethod(method), url);
            if (!string.IsNullOrEmpty(auth)) req.Headers.TryAddWithoutValidation("Authorization", auth);
            if (Ip != null) req.Headers.TryAddWithoutValidation("X-Forwarded-For", Ip);
            if (body != null) req.Content = new StringContent(body, Encoding.UTF8, "application/json");
            var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSec));
            hc.SendAsync(req, cts.Token).ContinueWith(async t =>
            {
                int status = 0; string text = "";
                if (t.Status == TaskStatus.RanToCompletion)
                {
                    status = (int)t.Result.StatusCode;
                    text = await t.Result.Content.ReadAsStringAsync();
                }
                main.Enqueue(() => done(status, text));
            });
        }
    }

    sealed class Store : IMpStore
    {
        public readonly Dictionary<string, string> D = new Dictionary<string, string>();
        public int Saves;
        public string Get(string k) { string v; return D.TryGetValue(k, out v) ? v : ""; }
        public void Set(string k, string v) { D[k] = v; }
        public void Delete(string k) { D.Remove(k); }
        public void Save() { Saves++; }
    }

    static string url = "http://127.0.0.1:7350", key = "local-test-key";
    static readonly Random rnd = new Random();
    static readonly string runIp = "10.251." + rnd.Next(256) + "." + rnd.Next(256);

    sealed class Phone
    {
        public Http Http = new Http { Ip = runIp };
        public Store Store;
        public MpClient Client;
        public MpAccount Acc;
        public Phone(Store store = null)
        {
            Store = store ?? new Store();
            Client = new MpClient(Http, new MpConfig { Url = url, ServerKey = key }, Clock);
            Acc = new MpAccount(Client, Store);
        }
        public bool Wait(Func<bool> cond, double sec = 10) { return Pump(cond, sec, Client); }
        public bool Online(double sec = 10) { return Wait(() => Acc.State == MpState.Online && !Client.Busy, sec); }
    }

    static int Main(string[] args)
    {
        if (args.Length > 0) url = args[0].TrimEnd('/');
        if (args.Length > 1) key = args[1];
        JsonChecks();
        NameRuleChecks();
        ServerChecks();
        RaceChecks();
        KeyFileChecks();
        RoomChecks();
        SettingsChecks();
        Console.WriteLine(fails == 0 ? "netcheck: all " + checks + " passed" : "netcheck: " + fails + " of " + checks + " FAILED");
        return fails == 0 ? 0 : 1;
    }

    static void JsonChecks()
    {
        var o = MpJson.Parse("{\"a\":1.5,\"b\":\"x\\\"y\\u00e9\",\"c\":[true,false,null],\"d\":{\"e\":-2e3},\"f\":1234567890}");
        Ok("json number", MpJson.Num(o, "a") == 1.5);
        Ok("json string escapes", MpJson.Str(o, "b") == "x\"yé");
        Ok("json array", MpJson.Arr(o, "c").Count == 3 && (bool)MpJson.Arr(o, "c")[0]);
        Ok("json nested", MpJson.Num(MpJson.Obj(o)["d"], "e") == -2000);
        Ok("json 10-digit id as text", MpJson.Str(o, "f") == "1234567890", MpJson.Str(o, "f"));
        Ok("json missing field falls back", MpJson.Str(o, "zz", "fb") == "fb" && MpJson.Num(o, "b", 7) == 7 && !MpJson.Bool(o, "a"));
        Ok("json bad text", MpJson.TryParse("{\"a\":}") == null && MpJson.TryParse("[1,2") == null && MpJson.TryParse("{} x") == null);
        Ok("json too deep refused", MpJson.TryParse(new string('[', 100) + new string(']', 100)) == null);
        string w = new MpJson.W().Add("name", "a\"b\\c\n").Add("n", 3L).Add("t", true).Add("s", (string)null).Done();
        Ok("json writer", w == "{\"name\":\"a\\\"b\\\\c\\u000a\",\"n\":3,\"t\":true,\"s\":null}", w);
        Ok("json writer round trip", MpJson.Str(MpJson.Parse(w), "name") == "a\"b\\c\n");
        var c = MpSession.Claims("x." + Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"exp\":99,\"uid\":\"u-1\"}")).TrimEnd('=').Replace('+', '-').Replace('/', '_') + ".y");
        Ok("token claims", MpJson.Num(c, "exp") == 99 && MpJson.Str(c, "uid") == "u-1");
        Ok("bad token claims", MpSession.Claims("nonsense") == null && MpSession.Claims("a.%%%.b") == null);
    }

    // the phone's name rules must match the server's (rules.ts) on the same names
    static void NameRuleChecks()
    {
        string[] names = { "ab", "abc", "Adi", "9lives", "ad min", "a__b", "a._b", "adi_", "adi.", "Rn_Racer", "rnracer", "M.Racer",
            "Vvolf", "W0LF", "wolf", "Lili1", "iiii", "Speed.Demon_7", "abcdefghijklmnop", "abcdefghijklmnopq", "Zé_racer", "_adi",
            "a.b.c.d", "ABCxyz019", "x" };
        foreach (var n in names)
        {
            string shape = MpNames.Shape(n);
            Ok("phone shape of " + n, shape == "" || shape == "short" || shape == "long" || shape == "start" || shape == "chars" || shape == "double" || shape == "end");
        }
        string js = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../Server/nakama/build/index.js"));
        if (!File.Exists(js)) js = Path.GetFullPath("../../Server/nakama/build/index.js");
        if (!File.Exists(js)) { Console.WriteLine("(name rules vs server: skipped, build Server/nakama first)"); return; }
        string script = "const vm=require('vm'),fs=require('fs');const c={};vm.createContext(c);vm.runInContext(fs.readFileSync(process.argv[1],'utf8'),c);" +
            "const n=JSON.parse(process.argv[2]);console.log(JSON.stringify(n.map(x=>[c.nameShape(x),c.nameKey(x)])));";
        var psi = new ProcessStartInfo("node") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        psi.ArgumentList.Add("-e"); psi.ArgumentList.Add(script); psi.ArgumentList.Add(js);
        var sb = new StringBuilder("[");
        for (int i = 0; i < names.Length; i++) { if (i > 0) sb.Append(','); MpJson.Quote(sb, names[i]); }
        psi.ArgumentList.Add(sb.Append(']').ToString());
        string outText;
        try { using (var p = Process.Start(psi)) { outText = p.StandardOutput.ReadToEnd(); p.WaitForExit(); } }
        catch (Exception e) { Console.WriteLine("(name rules vs server: skipped, no node: " + e.Message + ")"); return; }
        var arr = MpJson.TryParse(outText.Trim()) as List<object>;
        Ok("server rules answered", arr != null && arr.Count == names.Length, outText);
        if (arr == null) return;
        for (int i = 0; i < names.Length; i++)
        {
            var pair = (List<object>)arr[i];
            string shape = (string)pair[0], k = (string)pair[1];
            Ok("same shape as server: " + names[i], MpNames.Shape(names[i]) == shape, MpNames.Shape(names[i]) + " vs " + shape);
            if (shape == "") Ok("same key as server: " + names[i], MpNames.Key(names[i]) == k, MpNames.Key(names[i]) + " vs " + k);
        }
    }

    static string Tag()
    {
        var sb = new StringBuilder();
        for (int i = 0; i < 6; i++) sb.Append((char)('a' + rnd.Next(26)));
        return sb.ToString();
    }

    // settings on the account (MpSettings.cs, settings.ts)
    static void SettingsChecks()
    {
        Ok("settings: none on the account -> send", MpSettings.Decide(0, false, 0, false) == MpSettingsStep.Push);
        Ok("settings: new phone -> take the account's", MpSettings.Decide(5, false, 0, true) == MpSettingsStep.Apply);
        Ok("settings: changed elsewhere -> take it", MpSettings.Decide(9, true, 5, false) == MpSettingsStep.Apply);
        Ok("settings: changed here -> send", MpSettings.Decide(9, true, 5, true) == MpSettingsStep.Push);
        Ok("settings: in step -> nothing", MpSettings.Decide(5, true, 5, false) == MpSettingsStep.Nothing);
        Ok("settings: hash stable", MpSettings.Hash("{\"a\":1}") == MpSettings.Hash("{\"a\":1}") && MpSettings.Hash("{\"a\":1}") != MpSettings.Hash("{\"a\":2}"));
        var probe = new Phone();
        int probeStatus = -1;
        probe.Http.Send("GET", url + "/healthcheck", null, null, 3, (st, t) => probeStatus = st);
        Pump(() => probeStatus >= 0, 5);
        if (probeStatus != 200) return;
        var a = new Phone();
        a.Acc.Start(); a.Acc.PlayAsGuest();
        if (!a.Online()) { Ok("settings: sign-in", false); return; }
        var ms = new MpSettings(a.Client);
        bool done = false, ok = false; long t = -1; Dictionary<string, object> v = null;
        ms.Load((o, tt, vv) => { ok = o; t = tt; v = vv; done = true; });
        Ok("settings: empty load", a.Wait(() => done) && ok && t == 0 && v != null && v.Count == 0);
        done = false;
        ms.Save("{\"tilt\":1,\"volMaster\":0.75}", (o, tt) => { ok = o; t = tt; done = true; });
        Ok("settings: save", a.Wait(() => done) && ok && t > 0);
        long saved = t; done = false;
        ms.Load((o, tt, vv) => { ok = o; t = tt; v = vv; done = true; });
        Ok("settings: load back", a.Wait(() => done) && ok && t == saved && MpJson.Int(v, "tilt") == 1 && Math.Abs(MpJson.Num(v, "volMaster") - 0.75) < 1e-9);
    }

    static void ServerChecks()
    {
        // is a server there?
        var probe = new Phone();
        int probeStatus = -1;
        probe.Http.Send("GET", url + "/healthcheck", null, null, 3, (s, t) => probeStatus = s);
        Pump(() => probeStatus >= 0, 5);
        if (probeStatus != 200) { Console.WriteLine("(server checks: skipped, no server at " + url + ")"); return; }

        // 1. a new phone: asks how to sign in, then a guest sign-up
        var a = new Phone();
        a.Acc.Start();
        Ok("new phone asks to sign in", a.Acc.State == MpState.NeedSignIn && a.Http.Calls == 0);
        a.Acc.PlayAsGuest();
        Ok("guest sign-up", a.Online(), a.Acc.State + " " + a.Acc.Problem);
        Ok("guest has a 10-digit Player ID", a.Acc.PlayerId.Length == 10 && a.Acc.PlayerId[0] != '0', a.Acc.PlayerId);
        Ok("guest has no name yet", a.Acc.Name == "");
        Ok("phone key saved", a.Store.Get(MpAccount.KDevice).StartsWith("f2-") && a.Store.Get(MpAccount.KRefresh).Length > 0);

        // 2. the live name check
        var nc = a.Acc.Names;
        int before = a.Http.Calls;
        nc.Type("ab");
        Ok("short name answered on the phone", nc.Why == "short" && !nc.Busy && a.Http.Calls == before);
        nc.Type("a__b");
        Ok("double separator answered on the phone", nc.Why == "double" && a.Http.Calls == before);
        string tag = Tag(), mine = "Racer_" + tag;
        // typing fast: one check for the last text only
        foreach (var part in new[] { "Rac", "Race", "Racer", "Racer_", "Racer_" + tag.Substring(0, 3), mine }) { nc.Type(part); Pump(() => false, 0.05, a.Client); }
        Ok("name check while typing", a.Wait(() => !nc.Busy && nc.Text == mine), nc.Line);
        Ok("free name", nc.Why == "" && nc.CanClaim && nc.Line == "Available", nc.Why + " / " + nc.Line);
        int checksSent = a.Http.Paths.Count(p => p.EndsWith("mp_name_check"));
        Ok("fast typing sends one check", checksSent == 1, checksSent.ToString());
        nc.Type("Racer_x"); nc.Type(mine);
        Ok("re-typed name answered from memory", !nc.Busy && nc.Why == "" && a.Http.Paths.Count(p => p.EndsWith("mp_name_check")) == 1);
        nc.Type("fuckboy" + tag.Substring(0, 2));
        a.Wait(() => !nc.Busy);
        Ok("rude name refused by the server", nc.Why == "rude" && !nc.CanClaim, nc.Why);
        nc.Type("Tavrin");
        a.Wait(() => !nc.Busy);
        Ok("team name reserved", nc.Why == "reserved" && nc.Ideas.Length == 3, nc.Why + " " + nc.Ideas.Length);

        // 3. claim it
        string why = null; string[] ideas = null;
        a.Acc.ClaimName(mine, (w, i) => { why = w; ideas = i; });
        Ok("claim", a.Wait(() => why != null) && why == "", why);
        Ok("profile has the name", a.Online() && a.Acc.Name == mine && a.Acc.NameDays == 0, a.Acc.Name + " " + a.Acc.NameDays);
        nc.Type(mine);
        Ok("own name says yours", nc.Why == "yours" && !nc.CanClaim);

        // 4. another player: taken, look-alikes taken, ideas offered
        var b = new Phone();
        b.Acc.Start(); b.Acc.PlayAsGuest();
        Ok("second guest", b.Online());
        Ok("second guest has another Player ID", b.Acc.PlayerId != a.Acc.PlayerId && b.Acc.PlayerId.Length == 10);
        b.Acc.Names.Type(mine.ToUpperInvariant());
        b.Wait(() => !b.Acc.Names.Busy);
        Ok("name taken in other capitals", b.Acc.Names.Why == "taken" && b.Acc.Names.Ideas.Length == 3, b.Acc.Names.Why);
        b.Acc.Names.Type("Racer." + tag.Replace('l', '1'));
        b.Wait(() => !b.Acc.Names.Busy);
        Ok("look-alike taken", b.Acc.Names.Why == "taken", b.Acc.Names.Why);
        string idea = b.Acc.Names.Ideas.Length > 0 ? b.Acc.Names.Ideas[0] : "";
        why = null;
        b.Acc.ClaimName(mine, (w, i) => { why = w; ideas = i; });
        Ok("claiming a taken name refused with ideas", b.Wait(() => why != null) && why == "taken" && ideas.Length == 3, why);
        why = null;
        b.Acc.ClaimName(idea, (w, i) => why = w);
        Ok("an idea can be claimed", b.Wait(() => why != null) && why == "", why + " " + idea);
        b.Online();

        // 5. the app starts again: silent, no sign-in call while the token is good
        var a2 = new Phone(a.Store);
        a2.Acc.Start();
        Ok("restart shows the saved profile at once", a2.Acc.Name == mine && a2.Acc.PlayerId == a.Acc.PlayerId);
        Ok("restart is silent", a2.Online() && a2.Http.Paths.All(p => p.StartsWith("/v2/rpc/")), string.Join(",", a2.Http.Paths));

        // 6. an expired token: refreshed, once, for calls made together
        var a3 = new Phone(a.Store);
        a3.Acc.Start(); a3.Online();
        a3.Client.Session.Exp = 0;
        int done3 = 0;
        for (int i = 0; i < 5; i++) a3.Client.Rpc("mp_profile", "{}", r => { if (r.Ok) done3++; });
        a3.Wait(() => done3 == 5);
        Ok("expired token refreshed once for 5 calls", done3 == 5 && a3.Http.Paths.Count(p => p.EndsWith("/session/refresh")) == 1,
            done3 + " " + string.Join(",", a3.Http.Paths));

        // 7. a token the server refuses (401): refreshed and sent again
        var a4 = new Phone(a.Store);
        a4.Acc.Start(); a4.Online();
        var bad = a4.Client.Session.Token.Split('.');
        a4.Client.Session.Token = bad[0] + "." + bad[1] + ".AAAA";
        int st4 = -1;
        a4.Client.Rpc("mp_profile", "{}", r => st4 = r.Status);
        Ok("refused token: refreshed and sent again", a4.Wait(() => st4 >= 0) && st4 == 200, st4.ToString());

        // 8. refresh token refused too: signed in again with the phone key
        var a5 = new Phone(a.Store);
        a5.Acc.Start(); a5.Online();
        a5.Client.Session.Exp = 0;
        a5.Client.Session.Refresh = a5.Client.Session.Refresh.Substring(0, a5.Client.Session.Refresh.Length - 4) + "AAAA";
        a5.Acc.LoadProfile();
        Ok("bad refresh token: phone key signs in again", a5.Online() && a5.Acc.Name == mine && a5.Http.Paths.Any(p => p.Contains("authenticate/device")),
            a5.Acc.State + " " + string.Join(",", a5.Http.Paths));

        // 9. no network at all: shows the saved profile, retries, comes back
        var a6 = new Phone(a.Store);
        a6.Client.Config.Url = "http://127.0.0.1:1";
        a6.Acc.Start();
        Ok("no network: profile still shown", a6.Acc.Name == mine);
        Ok("no network: says so", a6.Wait(() => a6.Acc.State == MpState.NoNet, 15), a6.Acc.State.ToString());
        Ok("no network: a retry is waiting", a6.Client.HasTimers);
        a6.Client.Config.Url = url;
        a6.Acc.Retry();
        Ok("network back: online again", a6.Online(), a6.Acc.State + " " + a6.Acc.Problem);
        a6.Acc.Stop();
        Ok("panel closed: nothing left running", !a6.Client.HasTimers);

        // 10. a weak network: calls lost on the way are sent again
        var a7 = new Phone(a.Store);
        a7.Acc.Start(); a7.Online();
        a7.Http.DropNext = 2;
        int st7 = -1;
        a7.Client.Rpc("mp_profile", "{}", r => st7 = r.Status);
        Ok("two lost calls, then through", a7.Wait(() => st7 >= 0, 15) && st7 == 200, st7.ToString());
        a7.Http.DropNext = 3;
        a7.Acc.Names.Type("Weak_" + tag);
        a7.Wait(() => a7.Acc.Names.Line == MpNames.Say("net"), 15);
        Ok("name check says no connection", a7.Acc.Names.Line == MpNames.Say("net") && !a7.Acc.Names.CanClaim, a7.Acc.Names.Line);
        Ok("name check recovers", a7.Wait(() => !a7.Acc.Names.Busy, 15) && a7.Acc.Names.Why == "", a7.Acc.Names.Why);

        // 11. rename rules: one free change, then 30 days; capitals any time
        string second = "Second_" + tag;
        why = null;
        a.Acc.ClaimName(second, (w, i) => why = w);
        Ok("first change free", a.Wait(() => why != null) && why == "" && a.Acc.NameDays == 30, why + " " + a.Acc.NameDays);
        a.Online();
        why = null;
        a.Acc.ClaimName("Third_" + tag, (w, i) => why = w);
        Ok("second change waits", a.Wait(() => why != null) && why == "wait" && a.Acc.NameDays == 30, why);
        Ok("wait text", MpNames.Say("wait", a.Acc.NameDays) == "You can change your name again in 30 days");
        why = null;
        a.Acc.ClaimName(second.ToUpperInvariant(), (w, i) => why = w);
        Ok("capitals change allowed", a.Wait(() => why != null) && why == "", why);
        a.Online();
        b.Acc.Names.Type(mine);
        b.Wait(() => !b.Acc.Names.Busy);
        Ok("old name freed", b.Acc.Names.Why == "", b.Acc.Names.Why);

        // 12. country
        bool? okC = null;
        a.Acc.SetCountry("IN", r => okC = r);
        Ok("country set", a.Wait(() => okC != null) && okC == true && a.Acc.Country == "IN");
        okC = null;
        a.Acc.SetCountry("india", r => okC = r);
        Ok("bad country refused", a.Wait(() => okC != null) && okC == false && a.Acc.Country == "IN");

        // 13. Google with a token Google never made: refused, the phone asks again
        var g = new Phone();
        g.Acc.Start();
        g.Acc.SignInGoogle("x.eyJhdWQiOiJ0ZXN0In0.y");
        Ok("forged Google token refused", g.Wait(() => g.Acc.State == MpState.NeedSignIn && !g.Client.Busy) && g.Acc.Problem.Length > 0 && g.Store.Get(MpAccount.KDevice) == "",
            g.Acc.State + " " + g.Acc.Problem);
        int linkSt = -1; string linkWhy = null;
        b.Acc.LinkGoogle("x.eyJhdWQiOiJ0ZXN0In0.y", w => linkWhy = w);
        Ok("forged Google link refused", b.Wait(() => linkWhy != null) && linkWhy == "bad", linkWhy);
        _ = linkSt;

        // 14. delete: the name is free again, the phone asks to sign in
        bool? del = null;
        b.Acc.DeleteAccount(r => del = r);
        Ok("account deleted", b.Wait(() => del != null) && del == true && b.Acc.State == MpState.NeedSignIn && b.Store.D.Count == 0);
        a.Acc.Names.Type(idea);
        a.Wait(() => !a.Acc.Names.Busy);
        Ok("deleted player's name is free", a.Acc.Names.Why == "", a.Acc.Names.Why + " " + idea);
        // the deleted account's phone key can't come back silently
        var b2 = new Phone();
        b2.Store.Set(MpAccount.KDevice, "f2-" + Guid.NewGuid().ToString("N"));
        b2.Acc.Start();
        Ok("unknown phone key: asks to sign in", b2.Wait(() => b2.Acc.State == MpState.NeedSignIn && !b2.Client.Busy) && b2.Store.D.Count == 0,
            b2.Acc.State + " " + b2.Acc.Problem);

        // 15. sign out ends the session on the server
        string refresh = a.Client.Session.Refresh, aId = a.Acc.PlayerId; bool aGuest = !a.Acc.Google;
        a.Acc.SignOut();
        Pump(() => !a.Client.Busy, 5, a.Client);
        var a8 = new Phone();
        a8.Client.Session = MpSession.From("", refresh);
        int st8 = -1;
        a8.Client.Refresh(r => st8 = r.Status);
        Ok("signed-out refresh token refused", a8.Wait(() => st8 >= 0) && st8 == 401, st8.ToString());
        // a guest who signs out gets the same racer back with "Back to my guest racer" (Dec 22)
        if (aGuest)
        {
            Ok("guest key kept after sign out", a.Acc.HasSavedGuest && a.Store.Get(MpAccount.KDevice).Length == 0);
            a.Acc.PlayAsGuest();
            Ok("same guest racer back", a.Wait(() => a.Acc.State == MpState.Online) && a.Acc.PlayerId == aId && !a.Acc.HasSavedGuest,
                a.Acc.State + " " + a.Acc.PlayerId + " / " + aId);
        }
        else Ok("guest check skipped (not a guest)", false);
    }
    // ---- rooms: the game's MpRoomsNet and MpRealtime against the server's rooms (Server/nakama/src/rooms.ts) ----

    // a WebSocket that a test can cut, as a lost mobile network does (no goodbye, the phone just hears nothing)
    sealed class CutWire : IMpWire
    {
        readonly MpWebSocket inner = new MpWebSocket();
        bool cut;
        public void Open(string u) { cut = false; inner.Open(u); }
        public void Send(string t) { inner.Send(t); }
        public void Close() { inner.Close(); }
        public void Cut() { inner.Close(); cut = true; }
        public bool Take(out int kind, out string text)
        {
            if (cut) { cut = false; kind = MpWire.Closed; text = null; return true; }
            return inner.Take(out kind, out text);
        }
    }

    sealed class RoomPhone
    {
        public Phone P = new Phone();
        public CutWire Wire;
        public MpRealtime Rt;
        public MpRoomsNet Rooms;
        public readonly List<string> Said = new List<string>();
        public int Xp;
        public RoomPhone(string name)
        {
            P.Acc.Start();
            P.Acc.PlayAsGuest();
            P.Online();
            string w = null;
            P.Acc.ClaimName(name, (why, ideas) => w = why);
            P.Wait(() => w != null);
            Rt = new MpRealtime(P.Client, () => Wire = new CutWire());
            Rooms = new MpRoomsNet(P.Acc, Rt);
            Rooms.Said = why => Said.Add(why);
            Rooms.XpEarned = x => Xp += x;
            Rooms.TrackNameOf = i => "Track " + i;
        }
        public string Id { get { return P.Acc.PlayerId; } }
    }

    static bool RoomPump(Func<bool> cond, double sec, params RoomPhone[] phones)
    {
        double end = Clock() + sec;
        while (Clock() < end)
        {
            Action a;
            while (main.TryDequeue(out a)) a();
            foreach (var p in phones) { p.Rt.Poll(); p.P.Client.Tick(); }
            if (cond()) return true;
            Thread.Sleep(3);
        }
        return cond();
    }

    static string Done(Action<Action<string>> call, params RoomPhone[] phones)
    {
        string why = null;
        call(w => why = w);
        RoomPump(() => why != null, 15, phones);
        return why ?? "(no answer)";
    }

    static MpSeat SeatOf(MpLobby l, string pid) { if (l == null) return null; foreach (var s in l.Seats) if (s.PlayerId == pid) return s; return null; }

    // MpKeyFile (MpUnity.cs MpPrefs on Android): sign-in keys out of PlayerPrefs without ever losing them (Dec 24 review)
    static void KeyFileChecks()
    {
        string dir = Path.Combine(Path.GetTempPath(), "mpkeys-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string f = Path.Combine(dir, "mp.keys");
        string[] sec = { MpAccount.KDevice, MpAccount.KToken, MpAccount.KRefresh, MpAccount.KRelink, MpAccount.KGuest };
        // 1. an older build's keys move into the file and leave PlayerPrefs; the profile stays
        var old = new Store(); old.Set(MpAccount.KDevice, "f2-abc"); old.Set(MpAccount.KToken, "tok"); old.Set(MpAccount.KProfile, "{}");
        var k1 = new MpKeyFile(f, old, sec);
        Ok("key file: keys moved", File.Exists(f) && k1.Get(MpAccount.KDevice) == "f2-abc" && old.Get(MpAccount.KDevice) == "" && old.Get(MpAccount.KToken) == "" && old.Get(MpAccount.KProfile) == "{}");
        // 2. read back by the next start; a change is saved
        var k2 = new MpKeyFile(f, new Store(), sec);
        k2.Set(MpAccount.KRefresh, "ref"); k2.Save();
        var k3 = new MpKeyFile(f, new Store(), sec);
        Ok("key file: read back", k3.Get(MpAccount.KDevice) == "f2-abc" && k3.Get(MpAccount.KToken) == "tok" && k3.Get(MpAccount.KRefresh) == "ref");
        // 3. killed between writing .tmp and swapping it in: the .tmp is read, and becomes the file
        File.Move(f, f + ".tmp");
        var k4 = new MpKeyFile(f, new Store(), sec);
        Ok("key file: .tmp after a kill", k4.Get(MpAccount.KDevice) == "f2-abc" && File.Exists(f) && !File.Exists(f + ".tmp"));
        // 4. the file can't be written (a full disk): the keys stay in PlayerPrefs and are read from there
        string bad = Path.Combine(dir, "missing-dir", "mp.keys");
        var old2 = new Store(); old2.Set(MpAccount.KDevice, "f2-guest");
        var k5 = new MpKeyFile(bad, old2, sec);
        Ok("key file: write fails, keys kept", !k5.LastWriteOk && old2.Get(MpAccount.KDevice) == "f2-guest" && k5.Get(MpAccount.KDevice) == "f2-guest");
        k5.Set(MpAccount.KToken, "t2"); k5.Save();
        Ok("key file: newest kept while it fails", old2.Get(MpAccount.KToken) == "t2" && k5.Get(MpAccount.KToken) == "t2");
        // 5. an unreadable file is never written over: the old store is used
        string locked = Path.Combine(dir, "locked"); Directory.CreateDirectory(locked);   // a folder where the file should be: can't be read
        var old3 = new Store(); old3.Set(MpAccount.KDevice, "f2-x");
        var k6 = new MpKeyFile(locked, old3, sec);
        Ok("key file: unreadable file left alone", Directory.Exists(locked) && !File.Exists(locked + ".tmp") && k6.Get(MpAccount.KDevice) == "f2-x" && old3.Get(MpAccount.KDevice) == "f2-x");
        // 6. the first write cut short (no mp.keys, a .tmp missing its end): PlayerPrefs' full keys win, the cut line is dropped
        string f7 = Path.Combine(dir, "cut.keys");
        File.WriteAllText(f7 + ".tmp", MpAccount.KToken + "\tgood-token\n" + MpAccount.KDevice + "\tf2-gu");
        var old4 = new Store(); old4.Set(MpAccount.KDevice, "f2-guest-full");
        var k7 = new MpKeyFile(f7, old4, sec);
        Ok("key file: cut .tmp, old store wins", k7.Get(MpAccount.KDevice) == "f2-guest-full" && k7.Get(MpAccount.KToken) == "good-token" && File.Exists(f7));
        var old5 = new Store(); File.WriteAllText(f7 + "2.tmp", MpAccount.KDevice + "\tf2-cu");
        var k8 = new MpKeyFile(f7 + "2", old5, sec);
        Ok("key file: cut last line ignored", k8.Get(MpAccount.KDevice) == "");
        // 7. File.Replace throws (a phone without it): the fallback swap still saves every change
        k3.TestNoReplace = true;
        k3.Set(MpAccount.KToken, "tok2"); k3.Save();
        var k9 = new MpKeyFile(f, new Store(), sec);
        Ok("key file: no File.Replace, still saved", k3.LastWriteOk && k9.Get(MpAccount.KToken) == "tok2" && !File.Exists(f + ".tmp"));
        try { Directory.Delete(dir, true); } catch (Exception) { }
    }

    // MpRace without a server: the packet layout, base64, interpolation, late packets, stale cars, the tick wrap
    static void RaceChecks()
    {
        var r = new MpRace();
        r.Begin(3, 0);
        var car = new MpCar { Lap = 3, Flags = MpCar.Ghost, Steer = -0.5f, X = 1234.5f, Y = -77.25f, Progress = 2.75f, Heading = 4.0f, Speed = 81.37f };
        var bytes = r.Encode(ref car);
        var back = new MpCar();
        MpRace.Decode(bytes, 0, ref back);
        Ok("car bytes round trip", back.Lap == 3 && back.Flags == MpCar.Ghost && Math.Abs(back.Steer + 0.5f) < 0.01f && back.X == 1234.5f && back.Y == -77.25f
            && back.Progress == 2.75f && Math.Abs(back.Heading - 4.0f) < 0.001f && Math.Abs(back.Speed - 81.37f) < 0.006f, back.X + " " + back.Heading + " " + back.Speed);
        var near = new MpCar { X = 1244.5f, Y = -77.25f }; MpRace.Decode(r.Encode(ref near), 0, ref back);
        bool noFlag = (back.Flags & MpCar.Reset) == 0;
        var far = new MpCar { X = 1300f, Y = -77.25f }; MpRace.Decode(r.Encode(ref far), 0, ref back);
        Ok("a jump goes out as a reset", noFlag && (back.Flags & MpCar.Reset) != 0, back.Flags.ToString());
        r.Begin(3, 0); bytes = r.Encode(ref car);
        var sb = new System.Text.StringBuilder();
        MpRace.ToBase64(bytes, MpRace.CarBytes, sb);
        Ok("base64 like .NET", sb.ToString() == Convert.ToBase64String(bytes, 0, MpRace.CarBytes));
        var into = new byte[64];
        string b64 = Convert.ToBase64String(new byte[] { 1, 2, 3, 250, 251 });
        int n = MpRace.FromBase64(b64, 0, b64.Length, into);
        Ok("base64 decode", n == 5 && into[0] == 1 && into[3] == 250 && into[4] == 251, n.ToString());
        Ok("base64 bad", MpRace.FromBase64("ab$d", 0, 4, into) == -1);

        // a viewer gets slot 1 moving at 40 m/s along x, a packet every 0.1 s of room time, arriving 50 ms later
        var v = new MpRace();
        v.Begin(3, -1);
        var pkt = new byte[4 + MpRace.CarBytes];
        Action<int, double, float, int> send = (tick, at, x, flags) =>
        {
            var cc = new MpCar { Lap = 1, Flags = flags, X = x, Y = 0, Heading = 0, Speed = 40, Progress = x / 4000f };
            var enc = new MpRace(); enc.Begin(3, 1);
            var e = enc.Encode(ref cc);
            pkt[0] = (byte)tick; pkt[1] = (byte)(tick >> 8); pkt[2] = 1; pkt[3] = 0;
            Array.Copy(e, 0, pkt, 4, MpRace.CarBytes);
            v.Take(pkt, pkt.Length, at);
        };
        for (int k = 0; k < 10; k++) send(65530 + k, 100.05 + k * 0.1, k * 4f, 0);  // the tick wraps past 65535
        MpCar p;
        bool got = v.Pose(1, 100.95, out p);    // newest room time 0.9 s in, drawn 0.2 s behind: x about 28
        Ok("interpolated across the tick wrap", got && Math.Abs(p.X - 28) < 0.6, got ? p.X.ToString("0.00") : "none");
        got = v.Pose(1, 101.25, out p);         // 0.1 s past the newest: extrapolated, x about 40
        Ok("extrapolated", got && Math.Abs(p.X - 40) < 0.6, got ? p.X.ToString("0.00") : "none");
        got = v.Pose(1, 102.5, out p);          // long past: held at most 0.3 s ahead (x 36 + 12)
        Ok("extrapolation capped", got && Math.Abs(p.X - 48) < 0.6, got ? p.X.ToString("0.00") : "none");
        Ok("stale car hidden", !v.Pose(1, 104.0, out p));
        Ok("no other cars", !v.Pose(0, 100.95, out p) && !v.Pose(2, 100.95, out p));
        send(65532, 104.1, 99f, 0);             // an old packet arriving late is ignored
        v.Newest(1, out p);
        Ok("late packet ignored", Math.Abs(p.X - 36) < 0.01, p.X.ToString());
        v.Take(new byte[7], 7, 105);
        Ok("bad packet counted", v.BadPackets == 1);
        var s = new MpRace(); s.Begin(2, 0);
        int sent = 0;
        for (double t = 0; t < 1.0; t += 1.0 / 120) if (s.SendDue(t)) sent++;
        Ok("sends 10 a second", sent >= 10 && sent <= 11, sent.ToString());
        var w = new MpRace(); w.Begin(2, -1);
        Ok("viewer never sends", !w.SendDue(5));
    }

    static void RoomChecks()
    {
        var probe = new Phone();
        int probeStatus = -1;
        probe.Http.Send("GET", url + "/healthcheck", null, null, 3, (s, t) => probeStatus = s);
        Pump(() => probeStatus >= 0, 5);
        if (probeStatus != 200) { Console.WriteLine("(room checks: skipped, no server at " + url + ")"); return; }

        string tag = Tag();
        var a = new RoomPhone("Host_" + tag); var b = new RoomPhone("Guest_" + tag); var c = new RoomPhone("Third_" + tag);
        var all = new[] { a, b, c };
        Ok("room phones signed in with names", a.P.Acc.Name.Length > 0 && b.P.Acc.Name.Length > 0 && c.P.Acc.Name.Length > 0);

        // 1. the screens open: the live link, the counts and the ping
        a.Rooms.Watch(true); b.Rooms.Watch(true);
        Ok("live link up", RoomPump(() => a.Rt.Connected && b.Rt.Connected, 10, all));
        Ok("drivers online counted", RoomPump(() => a.Rooms.DriversOnline >= 1 && b.Rooms.DriversOnline >= 1, 10, all), a.Rooms.DriversOnline + " " + b.Rooms.DriversOnline);
        Ok("rooms open counted", RoomPump(() => a.Rooms.RoomsOpen >= 0, 10, all), a.Rooms.RoomsOpen.ToString());
        Ok("ping measured", RoomPump(() => a.Rooms.BestPingMs >= 0, 5, all) && a.Rooms.BestPingMs < 1000, a.Rooms.BestPingMs.ToString());

        // 2. host a room
        string why = Done(d => a.Rooms.Create(new MpRoomSettings { Name = "NetCheck " + tag, Track = 2, Laps = 5, Max = 8, AllowGhost = true }, d), all);
        Ok("create a room", why == "", why);
        Ok("room state arrives", RoomPump(() => a.Rooms.Lobby != null && a.Rooms.Lobby.Seats.Count == 1 && a.Rooms.Lobby.IAmHost, 5, all));
        var la = a.Rooms.Lobby;
        Ok("room details", la != null && la.Room.Name == "NetCheck " + tag && la.Room.Laps == 5 && la.Room.Max == 8 && la.Room.TrackName == "Track 2" && la.InviteCode.Length == 6,
            la == null ? "null" : la.Room.Name + " " + la.Room.Laps + " " + la.Room.Max + " " + la.Room.TrackName + " " + la.InviteCode);
        Ok("my seat", la != null && la.Me != null && la.Me.Name == a.P.Acc.Name && la.Me.Host && la.Me.PlayerId == a.Id);
        string roomId = la != null ? la.Room.Id : "";

        // 3. the room list shows it (the server indexes rooms about once a second)
        RoomPump(() => false, 1.3, all);
        b.Rooms.Refresh();
        RoomPump(() => !b.Rooms.Loading, 10, all);
        MpRoomInfo listed = null;
        foreach (var r in b.Rooms.List) if (r.Id == roomId) listed = r;
        Ok("listed", listed != null && listed.Players == 1 && listed.HostName == a.P.Acc.Name && listed.AllowGhost && !listed.Racing && listed.Max == 8, b.Rooms.Problem);

        // 4. join: both see two seats; the newcomer gets the chat so far
        why = Done(d => b.Rooms.Join(roomId, d), all);
        Ok("join", why == "", why);
        Ok("both see two seats", RoomPump(() => a.Rooms.Lobby.Seats.Count == 2 && b.Rooms.Lobby != null && b.Rooms.Lobby.Seats.Count == 2, 5, all));
        Ok("guest is not host", b.Rooms.Lobby != null && !b.Rooms.Lobby.IAmHost && b.Rooms.Lobby.Me != null && !b.Rooms.Lobby.Me.Host);
        Ok("joined line", RoomPump(() => b.Rooms.Lobby.Chat.Exists(l => l.System && l.Text == b.P.Acc.Name + " joined"), 5, all));

        // 5. chat both ways; too fast is answered on the phone
        why = Done(d => b.Rooms.SayChat("Good luck everyone", d), all);
        Ok("chat sent", why == "", why);
        Ok("chat arrives", RoomPump(() => a.Rooms.Lobby.Chat.Exists(l => !l.System && l.Text == "Good luck everyone" && l.Name == b.P.Acc.Name && !l.Me), 5, all));
        Ok("own line marked", RoomPump(() => b.Rooms.Lobby.Chat.Exists(l => l.Text == "Good luck everyone" && l.Me), 5, all));
        why = Done(d => b.Rooms.SayChat("again", d), all);
        Ok("too fast", why == "fast", why);
        RoomPump(() => false, 1.1, all);
        Done(d => b.Rooms.SayChat("you fucking noob", d), all);
        Ok("rude words starred", RoomPump(() => a.Rooms.Lobby.Chat.Exists(l => l.Text == "you ******* noob"), 5, all));
        Ok("rude note", RoomPump(() => b.Said.Contains("rude"), 5, all), string.Join(",", b.Said));
        b.Rooms.Mute(b.Id, false);
        a.Rooms.Mute(b.Id, true);
        Ok("mute hides the lines", !a.Rooms.Lobby.Chat.Exists(l => !l.System && l.PlayerId == b.Id) && a.Rooms.Muted(b.Id));
        a.Rooms.Mute(b.Id, false);

        // 6. ghost and ready, then the start
        b.Rooms.SetGhost(true);
        Ok("ghost shown to the host", RoomPump(() => SeatOf(a.Rooms.Lobby, b.Id) != null && SeatOf(a.Rooms.Lobby, b.Id).Ghost, 5, all));
        why = Done(d => a.Rooms.StartRace(d), all);
        Ok("can't start before everyone is ready", why == "notready", why);
        b.Rooms.SetReady(true);
        Ok("ready shown to the host", RoomPump(() => a.Rooms.Lobby.CanStart, 5, all));
        Ok("room pings shown", RoomPump(() => SeatOf(a.Rooms.Lobby, b.Id).PingMs >= 0, 8, all), SeatOf(a.Rooms.Lobby, b.Id).PingMs.ToString());
        why = Done(d => a.Rooms.StartRace(d), all);
        Ok("start", why == "", why);
        Ok("race starts for both", RoomPump(() => a.Rooms.Go != null && b.Rooms.Go != null && b.Rooms.Lobby.Phase == MpPhase.Racing, 5, all));
        Ok("race details", a.Rooms.Go != null && a.Rooms.Go.Laps == 5 && a.Rooms.Go.Track == 2 && a.Rooms.Go.Grid.Length == 2 && a.Rooms.Go.Grid[0] == a.Id
            && a.Rooms.Go.Ghosts.Length == 1 && a.Rooms.Go.Ghosts[0] == b.Id && b.Rooms.Go.Seed == a.Rooms.Go.Seed);

        // 6b. the race stream (phase 3): a viewer joins; the host's car reaches the guest and the viewer, moving
        why = Done(d => c.Rooms.JoinWatch(roomId, d), all);
        Ok("viewer joins", why == "", why);
        Ok("viewer gets the race", RoomPump(() => c.Rooms.Go != null && c.Rooms.Lobby.IAmViewer && c.Rooms.Race.MySlot == -1 && c.Rooms.Go.Seed == a.Rooms.Go.Seed, 5, all));
        Ok("viewer listed, no seat", RoomPump(() => a.Rooms.Lobby.Viewers.Count == 1 && a.Rooms.Lobby.Seats.Count == 2, 5, all), a.Rooms.Lobby.Viewers.Count + " " + a.Rooms.Lobby.Seats.Count);
        Ok("racer slots", a.Rooms.Race.MySlot == 0 && b.Rooms.Race.MySlot == 1, a.Rooms.Race.MySlot + " " + b.Rooms.Race.MySlot);
        double t0 = Clock();
        Func<bool> drive = () =>
        {
            double t = Clock() - t0;
            var car = new MpCar { Lap = 1, X = (float)(t * 50), Y = 5, Heading = 0, Speed = 50, Progress = (float)(t / 90), Steer = 0.1f };
            a.Rooms.SendCar(ref car);
            return false;
        };
        Func<bool> seesA = () => { drive(); MpCar p1, p2; return b.Rooms.Race.Pose(0, b.Rooms.Now, out p1) && c.Rooms.Race.Pose(0, c.Rooms.Now, out p2) && p1.X > 10 && p2.X > 10; };
        Ok("host's car reaches guest and viewer", RoomPump(seesA, 5, all));
        MpCar q1, q2;
        RoomPump(drive, 1.0, all);
        b.Rooms.Race.Pose(0, b.Rooms.Now, out q1);
        double lag = (Clock() - t0) * 50 - q1.X;
        Ok("drawn about 0.2-0.4 s behind", lag > 3 && lag < 30, lag.ToString("0.0") + " m");
        RoomPump(drive, 0.5, all);
        b.Rooms.Race.Pose(0, b.Rooms.Now, out q2);
        Ok("moves on smoothly", q2.X > q1.X + 15 && q2.X < q1.X + 35 && Math.Abs(q2.Y - 5) < 0.01 && q2.Lap == 1, q1.X.ToString("0.0") + " -> " + q2.X.ToString("0.0"));
        MpCar none;
        Ok("own car not drawn", !a.Rooms.Race.Pose(0, a.Rooms.Now, out none));
        // the lights wait for both phones' tracks (up to 30 s), then come 10 s after the last one is in
        double waitA = a.Rooms.LocalTime(a.Rooms.Go.AtUnixMs) - a.Rooms.Now;
        Ok("lights wait for loading", waitA > 25 && waitA < 41, waitA.ToString("0.0"));
        double atBefore = a.Rooms.Go.AtUnixMs;
        a.Rooms.Loaded(); b.Rooms.Loaded();
        Ok("lights moved up once both loaded", RoomPump(() => a.Rooms.Go.AtUnixMs < atBefore && b.Rooms.Go.AtUnixMs == a.Rooms.Go.AtUnixMs, 5, all));
        double lightsA = a.Rooms.LocalTime(a.Rooms.Go.AtUnixMs), lightsB = b.Rooms.LocalTime(b.Rooms.Go.AtUnixMs);
        Ok("room clock known, lights in the future", !double.IsNaN(lightsA) && !double.IsNaN(lightsB) && lightsA - a.Rooms.Now > -10 && lightsA - a.Rooms.Now < 14,
            (lightsA - a.Rooms.Now).ToString("0.000") + " " + (lightsB - b.Rooms.Now).ToString("0.000"));
        Ok("stream packets", c.Rooms.Race.Packets >= 10 && c.Rooms.Race.BadPackets == 0, c.Rooms.Race.Packets + " " + c.Rooms.Race.BadPackets);
        c.Rooms.Leave();
        Ok("viewer left", RoomPump(() => a.Rooms.Lobby.Viewers.Count == 0, 5, all));

        // 7. the result, the XP (once), and the host takes the room back to the grid
        a.Rooms.Finish(90.0, false); b.Rooms.Finish(91.234, false);
        Ok("results", RoomPump(() => a.Rooms.Lobby.Phase == MpPhase.Results && b.Rooms.Lobby.Results.Count == 2, 5, all));
        var res = b.Rooms.Lobby.Results;
        Ok("result rows", res.Count == 2 && res[0].PlayerId == a.Id && res[0].Time == "1:30.000" && res[1].Time == "+1.234" && res[1].Me && res[1].XpText == "+50 XP",
            res.Count == 2 ? res[0].Time + " " + res[1].Time + " " + res[1].XpText : res.Count.ToString());
        RoomPump(() => false, 0.5, all);
        Ok("xp given once", a.Xp == 110 && b.Xp == 50, a.Xp + " " + b.Xp);
        a.Rooms.SetReady(true);
        Ok("host: back to the grid", RoomPump(() => a.Rooms.Lobby.Phase == MpPhase.Lobby && b.Rooms.Lobby.Phase == MpPhase.Lobby, 5, all));

        // 8. a friend joins by code; a lost network keeps the seat and comes back by itself
        string code = a.Rooms.Lobby.InviteCode;
        c.Rooms.Watch(true);
        why = Done(d => c.Rooms.JoinByCode(code.ToLowerInvariant(), d), all);
        Ok("join by code", why == "", why);
        Ok("three seats", RoomPump(() => a.Rooms.Lobby.Seats.Count == 3, 5, all));
        why = Done(d => c.Rooms.JoinByCode("ZZZZZZ", d), all);
        Ok("wrong code (already in a room: answered, room kept)", why == "code" || why == "", why);
        if (c.Rooms.Lobby == null) Done(d => c.Rooms.JoinByCode(code, d), all);
        c.Wire.Cut();
        Ok("dropped: the room still holds the seat", RoomPump(() => a.Rooms.Lobby.Seats.Count == 3, 1, all));
        Ok("back by itself", RoomPump(() => c.Rt.Connected && c.Rooms.Lobby != null, 15, all));
        int before = a.Rooms.Lobby.Chat.Count;
        RoomPump(() => false, 1.5, all);
        why = Done(d => c.Rooms.SayChat("back", d), all);
        Ok("chat after coming back", why == "" && RoomPump(() => a.Rooms.Lobby.Chat.Exists(l => l.Text == "back"), 5, all), why);
        Ok("still three seats", a.Rooms.Lobby.Seats.Count == 3);

        // 9. invites and kicks
        why = Done(d => a.Rooms.Invite("123", d), all);
        Ok("invite: bad Player ID", why == "player", why);
        why = Done(d => a.Rooms.Invite(c.Id, d), all);
        Ok("invite sent", why == "", why);
        a.Rooms.Kick(b.Id);
        Ok("kicked: out of the room, told why", RoomPump(() => b.Rooms.Lobby == null && b.Said.Contains("kicked"), 5, all), string.Join(",", b.Said));
        Ok("host sees two seats", RoomPump(() => a.Rooms.Lobby.Seats.Count == 2, 5, all));
        why = Done(d => b.Rooms.Join(roomId, d), all);
        Ok("kicked can't come back", why == "kicked", why);

        // 10. leaving: the seat frees at once; the host leaving hands the room on
        c.Rooms.Leave();
        Ok("leave frees the seat", RoomPump(() => a.Rooms.Lobby.Seats.Count == 1, 5, all));
        why = Done(d => c.Rooms.Join(roomId, d), all);
        Ok("join again", why == "", why);
        a.Rooms.Leave();
        Ok("host hands on", RoomPump(() => c.Rooms.Lobby != null && c.Rooms.Lobby.IAmHost && c.Rooms.Lobby.Seats.Count == 1, 5, all));

        // 11. quick join finds a room with space
        RoomPump(() => false, 2.1, all);
        why = Done(d => b.Rooms.QuickJoin(d), all);
        Ok("quick join", why == "" && b.Rooms.Lobby != null, why);

        // 12. screens closed and out of rooms: the link closes
        foreach (var p in all) { p.Rooms.Leave(); p.Rooms.Watch(false); }
        Ok("link closed", RoomPump(() => !a.Rt.Active && !b.Rt.Active && !c.Rt.Active, 5, all));
    }
}
