# Tools/NetCheck: the game's online account code against a real server

Compiles `Assets/Scripts/Online/Net/*.cs` (pure C#, C# 9 like Unity) with an HttpClient in place of UnityWebRequest
and a dictionary in place of PlayerPrefs, and runs it the way the game does: answers handled on one thread, timers
ticked from a loop. Docs/MULTIPLAYER.md has the details.

```bash
cd Tools/NetCheck
dotnet run -c Release -- [server url] [server key]    # default http://127.0.0.1:7350 local-test-key
```
Then delete `bin/` and `obj/` (CLAUDE.md).

- Without a server it still checks the JSON reader and the phone's name rules; with node and a built
  `Server/nakama/build/index.js` it compares the phone's name rules with the server's on a list of names.
- With a server (Server/README.md, Docs/MULTIPLAYER.md "Testing"): guest sign-up, the live name check (one call for
  fast typing, answers kept), claims, look-alikes, silent restart, expired and refused tokens (one refresh for many
  calls), a dead network (retries, the saved profile shown, nothing left running when the panel closes), a weak one
  (lost calls sent again), rename rules, country, forged Google tokens, account delete, sign out.
