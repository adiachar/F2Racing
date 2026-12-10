// MpSocket.cs — the live link to the server for rooms (Nakama's real-time socket: a WebSocket with JSON envelopes),
// Docs/MULTIPLAYER.md, "Rooms". Pure C#, no Unity.
//  * IMpWire is the bare WebSocket: MpWebSocket (below) reads it on a background task into a queue; Poll() hands the
//    messages over on the main thread, so every callback here runs on the main thread like the rest of Online/Net.
//    WebGL has no threads and no ClientWebSocket: there the game makes no wire (Mp.Rooms stays off on the web build).
//  * MpRealtime speaks Nakama's envelopes: RPCs, joining and leaving a room, room messages, notifications, and a
//    ping every 10 s (the ping shown to the player; no answer in 10 s = the link is dead). While wanted, a lost link
//    comes back by itself after 1, 2, 4, 8, 15 s (a little random, so phones coming back after a network drop don't
//    all arrive at the same moment); Opened fires each time it is up again, so a room can be joined again.
//  * Nothing here runs unless the multiplayer screens are open or the player is in a room.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace F2Online
{
    public interface IMpWire
    {
        void Open(string url);                     // then Take gives Opened (or Closed when it failed)
        void Send(string text);
        void Close();
        bool Take(out int kind, out string text);  // kind: MpWire.Opened, Message, Closed
    }

    public static class MpWire { public const int Opened = 1, Message = 2, Closed = 3; }

    // a WebSocket on .NET's ClientWebSocket (Android, desktop, the tests); one reader task, one sender task
    public sealed class MpWebSocket : IMpWire
    {
        struct Item { public int Kind; public string Text; public int Gen; }
        readonly ConcurrentQueue<Item> inbox = new ConcurrentQueue<Item>();
        readonly ConcurrentQueue<string> outbox = new ConcurrentQueue<string>();
        readonly SemaphoreSlim outReady = new SemaphoreSlim(0);
        ClientWebSocket ws;
        CancellationTokenSource cts;
        volatile int gen;                          // one per Open: what an older socket still says is dropped
        const int MaxMessage = 1 << 20;

        public void Open(string url)
        {
            Close();
            var sock = new ClientWebSocket();
            sock.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
            var c = new CancellationTokenSource();
            ws = sock; cts = c;
            int g = ++gen;
            Task.Run(() => Run(sock, new Uri(url), c.Token, g));
        }

        async Task Run(ClientWebSocket sock, Uri uri, CancellationToken token, int g)
        {
            try
            {
                using (var connectBy = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    connectBy.CancelAfter(TimeSpan.FromSeconds(10));
                    await sock.ConnectAsync(uri, connectBy.Token).ConfigureAwait(false);
                }
                inbox.Enqueue(new Item { Kind = MpWire.Opened, Gen = g });
                var sender = Task.Run(() => SendLoop(sock, token));
                var buf = new byte[16384];
                var msg = new MemoryStream();
                while (!token.IsCancellationRequested && sock.State == WebSocketState.Open)
                {
                    var r = await sock.ReceiveAsync(new ArraySegment<byte>(buf), token).ConfigureAwait(false);
                    if (r.MessageType == WebSocketMessageType.Close) break;
                    msg.Write(buf, 0, r.Count);
                    if (msg.Length > MaxMessage) break;
                    if (!r.EndOfMessage) continue;
                    inbox.Enqueue(new Item { Kind = MpWire.Message, Text = Encoding.UTF8.GetString(msg.GetBuffer(), 0, (int)msg.Length), Gen = g });
                    msg.SetLength(0);
                }
            }
            catch (Exception) { }                 // no network, refused, reset: all the same to the game
            inbox.Enqueue(new Item { Kind = MpWire.Closed, Gen = g });
            try { sock.Abort(); sock.Dispose(); } catch (Exception) { }
        }

        async Task SendLoop(ClientWebSocket sock, CancellationToken token)
        {
            try
            {
                while (!token.IsCancellationRequested)
                {
                    await outReady.WaitAsync(token).ConfigureAwait(false);
                    while (outbox.TryDequeue(out var text))
                    {
                        var bytes = Encoding.UTF8.GetBytes(text);
                        await sock.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, token).ConfigureAwait(false);
                    }
                }
            }
            catch (Exception) { }
        }

        public void Send(string text)
        {
            if (ws == null) return;
            outbox.Enqueue(text);
            outReady.Release();
        }

        public void Close()
        {
            if (cts != null) { try { cts.Cancel(); } catch (Exception) { } }
            if (ws != null) gen++;
            ws = null; cts = null;
            while (outbox.TryDequeue(out _)) { }
        }

        public bool Take(out int kind, out string text)
        {
            while (inbox.TryDequeue(out var it))
            {
                if (it.Gen != gen) continue;
                kind = it.Kind; text = it.Text; return true;
            }
            kind = 0; text = null; return false;
        }
    }

    public sealed class MpRealtime
    {
        readonly MpClient client;
        readonly Func<IMpWire> makeWire;
        IMpWire wire;
        bool wanted, open, opening;
        int seq, pingTimer, pingDead, retryTimer, retries;
        double pingSent;
        readonly Dictionary<string, Action<object>> waiting = new Dictionary<string, Action<object>>();
        readonly Dictionary<string, int> waitTimers = new Dictionary<string, int>();
        readonly Random rnd = new Random();

        public bool Connected { get { return open; } }
        public bool Active { get { return wanted || open || opening; } }     // keep polling
        public int PingMs = -1;                                               // the last ping's round trip
        public Action Opened, Lost;
        public Action<string, int, string> MatchData;                         // room id, op code, the JSON text
        public Action<object> Notification;                                   // one parsed notification

        public MpRealtime(MpClient client, Func<IMpWire> makeWire) { this.client = client; this.makeWire = makeWire; }

        public void Connect()
        {
            wanted = true;
            if (open || opening || retryTimer != 0) return;
            opening = true;
            if (client.Wake != null) client.Wake();
            client.EnsureSession(st =>
            {
                if (!wanted) { opening = false; return; }
                if (st != 200) { opening = false; Retry(); return; }
                string url = client.Config.Url;
                url = (url.StartsWith("https://") ? "wss://" + url.Substring(8) : url.StartsWith("http://") ? "ws://" + url.Substring(7) : url)
                    + "/ws?lang=en&status=false&format=json&token=" + Uri.EscapeDataString(client.Session.Token);
                if (wire == null) wire = makeWire();
                wire.Open(url);
            });
        }

        // no longer needed (the screens closed, not in a room)
        public void Disconnect()
        {
            wanted = false;
            if (retryTimer != 0) { client.Cancel(retryTimer); retryTimer = 0; }
            if (wire != null && (open || opening)) wire.Close();
            Down(false);
        }

        void Retry()
        {
            if (!wanted || retryTimer != 0) return;
            double wait = Math.Min(15.0, Math.Pow(2, retries)) * (0.8 + 0.4 * rnd.NextDouble());
            retries++;
            retryTimer = client.After(wait, () => { retryTimer = 0; Connect(); });
        }

        void Down(bool tellLost)
        {
            bool was = open;
            open = false; opening = false;
            if (pingTimer != 0) { client.Cancel(pingTimer); pingTimer = 0; }
            if (pingDead != 0) { client.Cancel(pingDead); pingDead = 0; }
            // calls waiting for an answer get none: they fail now (with null), not after their timeout
            if (waiting.Count > 0)
            {
                var fns = new List<Action<object>>(waiting.Values);
                foreach (var t in waitTimers.Values) client.Cancel(t);
                waiting.Clear(); waitTimers.Clear();
                foreach (var f in fns) f(null);
            }
            if (was && tellLost && Lost != null) Lost();
        }

        // ---- main thread: hand over what the wire got ----
        public void Poll()
        {
            if (wire == null) return;
            while (wire.Take(out int kind, out string text))
            {
                if (kind == MpWire.Opened)
                {
                    if (!wanted) { wire.Close(); continue; }
                    opening = false; open = true; retries = 0;
                    PingSoon(1.0);
                    if (Opened != null) Opened();
                }
                else if (kind == MpWire.Closed)
                {
                    if (!open && !opening) continue;          // an old wire's last word
                    Down(true);
                    Retry();
                }
                else if (open) Handle(text);
            }
        }

        // the race stream (op 105) skips the JSON parser: its bytes go straight into raceBuf (MpRace.Take)
        public Action<string, byte[], int> RaceData;                         // room id, bytes, count
        readonly byte[] raceBuf = new byte[4 + MpRace.MaxCars * MpRace.CarBytes];
        const string RaceTag = "\"op_code\":\"105\"";
        bool RaceFast(string text)
        {
            if (RaceData == null || text.IndexOf(RaceTag, StringComparison.Ordinal) < 0) return false;
            int d = text.IndexOf("\"data\":\"", StringComparison.Ordinal);
            if (d < 0) return true;
            d += 8;
            int e = text.IndexOf('"', d);
            if (e < 0) return true;
            int n = MpRace.FromBase64(text, d, e - d, raceBuf);
            if (n < 0) return true;
            int m = text.IndexOf("\"match_id\":\"", StringComparison.Ordinal);
            string id = "";
            if (m >= 0) { m += 12; int me = text.IndexOf('"', m); if (me > m) id = matchIdOf(text, m, me); }
            RaceData(id, raceBuf, n);
            return true;
        }
        string lastMatchId = "";
        string matchIdOf(string text, int from, int to)     // the room id, made into a string once per room
        {
            if (lastMatchId.Length == to - from && string.CompareOrdinal(text, from, lastMatchId, 0, to - from) == 0) return lastMatchId;
            lastMatchId = text.Substring(from, to - from);
            return lastMatchId;
        }

        // this phone's car (MpRace.Encode's bytes), not acknowledged: a lost one is followed by the next
        readonly StringBuilder carSb = new StringBuilder(256);
        public void SendCar(string matchId, byte[] bytes)
        {
            if (!open) return;
            carSb.Length = 0;
            carSb.Append("{\"match_data_send\":{\"match_id\":\"").Append(matchId).Append("\",\"op_code\":\"9\",\"data\":\"");
            MpRace.ToBase64(bytes, MpRace.CarBytes, carSb);
            carSb.Append("\",\"reliable\":false}}");
            wire.Send(carSb.ToString());
        }

        void Handle(string text)
        {
            if (RaceFast(text)) return;
            var env = MpJson.TryParse(text) as Dictionary<string, object>;
            if (env == null) return;
            string cid = MpJson.Str(env, "cid");
            if (cid.Length > 0 && waiting.TryGetValue(cid, out var fn))
            {
                waiting.Remove(cid);
                if (waitTimers.TryGetValue(cid, out var t)) { client.Cancel(t); waitTimers.Remove(cid); }
                fn(env);
                return;
            }
            if (env.TryGetValue("match_data", out var md) && MatchData != null)
            {
                string data = MpJson.Str(md, "data");
                string json = "";
                if (data.Length > 0) { try { json = Encoding.UTF8.GetString(Convert.FromBase64String(data)); } catch (FormatException) { return; } }
                int op = (int)MpJson.Num(md, "op_code");
                MatchData(MpJson.Str(md, "match_id"), op, json);
            }
            else if (env.TryGetValue("notifications", out var ns) && Notification != null)
            {
                var list = MpJson.Arr(ns, "notifications");
                if (list != null) foreach (var n in list) Notification(n);
            }
        }

        // ---- requests (an answer with the same cid; null = no answer: the link went down or 10 s passed) ----
        void Ask(string body, Action<object> answer)
        {
            if (!open) { answer(null); return; }
            string cid = (++seq).ToString();
            waiting[cid] = answer;
            waitTimers[cid] = client.After(10, () =>
            {
                waitTimers.Remove(cid);
                if (waiting.TryGetValue(cid, out var f)) { waiting.Remove(cid); f(null); }
            });
            wire.Send("{\"cid\":\"" + cid + "\"," + body + "}");
        }

        // an RPC over the socket (the server knows this connection: mp_hello counts the driver as online)
        public void Rpc(string id, string json, Action<MpResult> done)
        {
            Ask("\"rpc\":{\"id\":" + MpJson.Quote(id) + ",\"payload\":" + MpJson.Quote(json ?? "{}") + "}", env =>
            {
                if (env == null) { done(MpResult.Of(0, "")); return; }
                var rpc = MpJson.Obj(env, "rpc");
                if (rpc != null) { done(MpResult.Of(200, MpJson.Str(rpc, "payload"))); return; }
                done(MpResult.Of(400, ""));
            });
        }

        // join a room: done("") in, else the server's reason ("full", "code", "kicked", "name", "gone") or "net"
        public void Join(string matchId, string metaJson, Action<string> done)
        {
            Ask("\"match_join\":{\"match_id\":" + MpJson.Quote(matchId) + (metaJson != null ? ",\"metadata\":" + metaJson : "") + "}", env =>
            {
                if (env == null) { done("net"); return; }
                if (MpJson.Obj(env, "match") != null) { done(""); return; }
                string msg = MpJson.Str(MpJson.Obj(env, "error"), "message").ToLowerInvariant();
                done(msg.Contains("full") ? "full" : msg.Contains("kicked") ? "kicked" : msg.Contains("code") ? "code"
                    : msg.Contains("name") ? "name" : msg.Contains("not found") ? "gone" : "net");
            });
        }

        public void Leave(string matchId)
        {
            if (open) wire.Send("{\"match_leave\":{\"match_id\":" + MpJson.Quote(matchId) + "}}");
        }

        public void Send(string matchId, int op, string json)
        {
            if (!open) return;
            wire.Send("{\"match_data_send\":{\"match_id\":" + MpJson.Quote(matchId) + ",\"op_code\":\"" + op + "\",\"data\":\""
                + Convert.ToBase64String(Encoding.UTF8.GetBytes(json)) + "\",\"reliable\":true}}");
        }

        // ---- ping: the round trip for the screens, and the dead-link check ----
        void PingSoon(double sec)
        {
            if (pingTimer != 0) client.Cancel(pingTimer);
            pingTimer = client.After(sec, () =>
            {
                pingTimer = 0;
                if (!open) return;
                pingSent = client.Clock();
                pingDead = client.After(10, () => { pingDead = 0; if (open) { wire.Close(); Down(true); Retry(); } });
                Ask("\"ping\":{}", env =>
                {
                    if (env == null) return;
                    if (pingDead != 0) { client.Cancel(pingDead); pingDead = 0; }
                    PingMs = (int)Math.Round((client.Clock() - pingSent) * 1000.0);
                    PingSoon(10);
                });
            });
        }
    }
}
