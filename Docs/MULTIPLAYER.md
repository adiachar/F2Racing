# Multiplayer

Adi's plan (Dec 9, approved): "Play with friends" (invite friends, they invite more, up to 20 on a grid, ready up, race)
and "Online" (host or join public rooms, browse hosts, random join). World events are out of scope. The full plan is the
Claude Doc "F2Racing multiplayer plan v2: friends, online rooms, IDs". This file is the technical reference. Owner:
the Multiplayer lane (branch `claude/project-thread-bquosx`).

## Rules
- Netcode is isolated: `Assets/Scripts/Online/` and `Server/`. Nothing outside them changes for phase 1. The menu entry
  point (the Multiplayer panel in `MenuPlay.cs`) is the Menus lane's file: ask there.
- Nothing runs before the Multiplayer panel opens (`Mp.Account` is made on first use), and nothing runs in a single-player
  race. Phase 3's race traffic will have its own fixed-size buffers (no per-frame allocations).
- Physics stays frozen: each phone drives its own car with the same physics; the server only judges.
- Adi, Dec 9: Multiplayer is open to all (no OnlineGate lock on the tile). Its page: "Play multiplayer" on the left
  (room browser with every public room, quick join, host your own, friends-only rooms by invite or code), events on
  the right, shown locked for now. Rooms give XP; public rooms also move safety and driver rating (1.5x). Ghost mode:
  each player chooses before the start (off by default); the host can switch the option off. Room chat before and
  after each race (Free Fire style), with quick lines, mute, and the name rules' rude-word filter.
- First launch (Menus lane's flow): splash, sign-in ("Race real drivers": Google or guest), racing name, the Drivers
  lane's suit and helmet page, Home. A guest gets "Continue with Google" in Settings. Skipped while `Mp.Ready` is false.
- Screens: the Menus lane owns the hub, first launch and the Settings row and calls `MpScreens` (Online/MpScreens.cs);
  this lane owns the screens behind it and the data (`Mp.Account`, `Mp.Rooms` = `IMpRooms` in Net/MpRooms.cs, fake
  rooms in `MpRoomsMock` until the server's rooms are live).

## Pieces
| piece | where | what |
|---|---|---|
| Nakama 3.42 | server | accounts, sessions, friends, parties, notifications (open source, Apache 2.0) |
| our module | `Server/nakama/src/*.ts` | sign-in hooks, Player IDs, names, limits, locked calls |
| race server | `Server/race/` (phase 3) | C# .NET 8, LiteNetLib UDP; laps and the result are judged here |
| game client | `Assets/Scripts/Online/` | `Net/` pure C# (namespace `F2Online`), `MpUnity.cs` the Unity glue |

## Phase 1: accounts (built)
- Sign-in: "Play as guest" (a random key kept on the phone, `mp.device`) or "Continue with Google" (a Google ID token;
  the server checks its audience against `GOOGLE_CLIENT_IDS`). Google also gets a fresh phone key, so every later
  sign-in is silent. A guest can add Google later (`LinkGoogle`); if that Google account already has a racer,
  `SwitchToGoogle` moves the phone to it. Every other Nakama sign-in, link, import, account update, storage write and
  group create is refused by the module.
- Player ID: 10 digits, unique (database key), made on the first profile call. Nakama's username is `p<ID>`.
- Racing name: 3 to 16 characters, starts with a letter, letters, digits, `_` and `.`, no two separators together, not
  last. Unique by a folded key (lower case, `_ .` dropped, rn=m, vv=w, 0=o, 1/i/l=l), so look-alikes are taken
  too. Rude (English and Hindi) and reserved names (staff words, our 11 teams) are refused by the server only. The
  first name and the first change are free, then one change per 30 days; capitals-only changes are free.
- Live check: the phone answers bad shapes itself; a good shape goes to the server 0.35 s after the last key press;
  answers are kept 20 s. A taken name comes with 3 free ideas.

### RPCs (`/v2/rpc/<id>?unwrap=true`, JSON in and out, a session needed)
| id | in | out |
|---|---|---|
| `mp_profile` | `{}` | `{ok, playerId, name, country, google, nameDays}` |
| `mp_name_check` | `{name}` | `{ok, why, ideas}`; why: "" free, `yours`, `taken`, `rate`, or a rule (`short long start chars double end rude reserved`) |
| `mp_name_claim` | `{name}` | `{ok, why, name, nameDays, ideas}`; why also `wait` (with nameDays) |
| `mp_set_country` | `{country}` | `{ok}`; two capitals (ISO 3166-1) or "" |

### Limits (per player unless said; approximate under load)
| what | limit |
|---|---|
| name check | 5 a second, 120 a minute, 3,000 a day |
| name claim | 10 a minute, 100 a day |
| profile, country | 60 a minute |
| sign-in | 60 a minute and 1,000 an hour per address (the proxy must overwrite X-Forwarded-For) |

### Weak network (client)
- No answer or 502/503/504: sent again after ~1 s and ~3 s (randomised). Every call is safe to send twice.
- A token that is about to run out is refreshed first; a 401 refreshes once and sends again; a refused refresh signs in
  again with the phone key (never makes a new account silently). Calls waiting on a refresh share it.
- Offline: the last profile stays on screen (`mp.profile`), the panel tries again after 3, 6, 12 ... 60 s while open.

### Saved on the phone
`mp.device`, `mp.token`, `mp.refresh`, `mp.relink`, `mp.profile` (Docs/SAVE-KEYS.md, "Online account").

### Server address
`Resources/mpserver.txt` (line 1 the URL, line 2 Nakama's client key), written by the build from its settings; the
repo holds none. Without it `Mp.Ready` is false and the panel stays "coming soon".

## Testing
- `cd Server/nakama && npm ci && npx tsc && node test/rules.test.mjs`: name rules.
- A local server (Postgres 16 + Nakama 3.42 with `--config test/local.yml --runtime.path <dir with build/index.js>`),
  then `node test/smoke.mjs http://127.0.0.1:7350 local-test-key 3000`: 48 checks with robot players (Dec 9:
  all pass; ~800 sign-ups a second; name check p95 ~34 ms).
- `cd Tools/NetCheck && dotnet run -c Release -- http://127.0.0.1:7350 local-test-key`: the game's own client code
  against that server (125 checks, Dec 9: all pass), including the phone's name rules against the server's.

## Next
- Phase 1 screens: sign-in and name (previews to Adi first), Google sign-in on Android, the server on DigitalOcean
  Bangalore (docker compose: Postgres, Nakama, Caddy TLS).
- Phase 2: friends, invites (friends can invite friends), rooms (friends and public), host list, random join, ready-up.
- Phase 3: the race server and race traffic (20 Hz states, interpolation, auto-ghost for stale or wrong-way cars).
- Phase 4: hardening (cheat checks, reconnect, load tests).
