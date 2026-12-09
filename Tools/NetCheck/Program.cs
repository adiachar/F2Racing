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
        string refresh = a.Client.Session.Refresh;
        a.Acc.SignOut();
        Pump(() => !a.Client.Busy, 5, a.Client);
        var a8 = new Phone();
        a8.Client.Session = MpSession.From("", refresh);
        int st8 = -1;
        a8.Client.Refresh(r => st8 = r.Status);
        Ok("signed-out refresh token refused", a8.Wait(() => st8 >= 0) && st8 == 401, st8.ToString());
    }
}
