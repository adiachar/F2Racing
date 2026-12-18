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
`Resources/mpserver.txt` (line 1 the URL, line 2 Nakama's client key, line 3 the Google web client ID), written by the build from its settings; the
repo holds none. Without it `Mp.Ready` is false and the panel stays "coming soon".

### Delete account (Dec 13, Google Play's rule)
- "Your account" page (`Online/UI/MpUiAccount.cs`): tap the player chip on the multiplayer page, or `MpMenu.OpenAccount()`
  from Settings. Add Google (guest), Sign out, Delete account (asks once more). Delete calls Nakama's `DELETE /v2/account`:
  the account goes, `f2_player` (ID, name, country) goes with it (ON DELETE CASCADE), the name is free again, and the
  phone's keys are wiped (tests: NetCheck 14, smoke "account delete").
- Play Console also wants a web link for deletion requests: the Play Store thread owns that page.

### Google sign-in (Dec 13)
- Phone: `Plugins/Android/F2Google.androidlib` (Credential Manager 1.3.0 + googleid 1.1.1, Java, no Firebase) gives a
  Google ID token whose audience is the **web** client ID; `Online/MpGoogle.cs` calls it only when the button is
  tapped (a one-off waiter object hands the answer to the main thread). Web builds keep the guest sign-in.
- Settings: repo variable `MP_GOOGLE_CLIENT_ID` (the web client ID; the build writes it as line 3); the server's
  `GOOGLE_CLIENT_IDS` (`setup.sh`): the web **and** the Android client ID, comma separated (Nakama checks the token's
  `azp`, which is the Android client: with only the web ID every sign-in failed, Dec 13); and an **Android** OAuth client in the same Google Cloud project for
  `com.adiachar.realgridgp` with each signing key's SHA-1: the cloud build's fixed key (secrets `F2_KEYSTORE_B64`,
  `F2_KEYSTORE_PASS`, `F2_KEY_ALIAS`, `F2_KEY_PASS`; without them test APKs use a throwaway key and Google says no)
  and Play's app-signing key (Play Console, App integrity).

## Rooms (built, Dec 9)
Each room is a Nakama authoritative match (`f2_room`, `Server/nakama/src/rooms.ts`, 5 ticks a second) that owns the
seats, ready and ghost flags, the host, the chat and the race phase. The game side is `Net/MpRoomsNet.cs` (IMpRooms)
over `Net/MpSocket.cs` (the real-time socket); the web build has no sockets, so its rooms stay off.
- Live counts (never made up): drivers online = phones with the online screens open (a hidden presence in a stream,
  joined by `mp_hello` over the socket); rooms open = public rooms with space; ping = the socket's own round trip, and
  each seat's ping from the room's ping messages. Counts are cached 3 s on the server.
- A room: 8, 12, 16 or 20 seats; 3, 5, 10 or 15 laps; everyone or friends only (by code or invite); ghost allowed or
  off. Codes are 6 letters without I or O, never listed. Grid slots in join order; the host role passes to the next
  slot when the host leaves; an empty room ends after 30 s; any room ends after 6 hours.
- Chat: 120 characters, at most one line a second and 5 in 10 s, rude words starred (the name rules' lists, also
  spelled out "f u c k"), control and direction characters dropped; mute is per phone. A newcomer gets the last 30.
- Weak network: a dropped link keeps the seat 20 s; the phone reconnects (1, 2, 4, 8, 15 s) and joins again by itself.
  Leaving on purpose frees the seat at once. The host can remove a player (10 minutes out).
- Race: the host starts when every connected seat is ready; the room sends GO (seed, the lights' time 6 s ahead,
  grid, ghosts). Until phase 3's race server times races, each phone reports its own finish; the room orders them,
  gives XP (50 + 10 per driver beaten + 50 for the win; 10 without a finish; 25 alone) and shows the results for
  90 s or until the host takes the room back to the grid. The phone adds the XP to the player's level.

### Room RPCs and messages
| id | in | out |
|---|---|---|
| `mp_hello` (socket) | `{}` | `{ok, online, open, region}`; counts this phone as online while the socket is open |
| `mp_stats` | `{}` | `{ok, online, open, region}` |
| `mp_rooms` | `{}` | `{ok, rooms: [{id, name, host, hcc, track, tn, laps, car, n, max, ghost, racing}], online, open, region}` (space first, 50 at most) |
| `mp_room_create` | `{name, track, tn, laps, car, max, priv, ghost}` | `{ok, id, code}`; why `rude`, `name`, `rate` |
| `mp_room_code` | `{code}` | `{ok, id}`; why `code`, `rate` |
| `mp_quick` | `{track, tn, car, skip}` | `{ok, id, made}`: the fullest public lobby with space, else a new room |
| `mp_room_invite` | `{room, to}` | `{ok}`; why `player`, `gone`, `notin`, `rate`; the friend gets notification 110 |

Phone to room: 1 ready `{r}`, 2 ghost `{g}`, 3 chat `{t}`, 4 kick `{id}`, 5 start, 6 finish `{ms}` or `{dnf}`,
7 again (host, results to grid), 8 ping `{c, rtt}`. Room to phone: 100 state, 101 chat line `{id, n, t, s}`,
102 history `{lines}`, 103 note `{why}` (fast, rude, notready, kicked, gone), 104 go, 108 pong `{c}`. Client
ListMatches, match create, matchmaker, chat channels, parties and status calls are refused.

Room limits: list and counts 20 in 10 s; making rooms 10 a minute; codes 10 a minute; invites 20 a minute.

## Players, driver card and friends (built, Dec 14)
The Players page (hub's PLAYERS pill, `MpUiPlayers.cs`): search any driver, who is online now, friends and requests,
your Player ID and "appear offline"; tap a driver for their driver card (the Menus lane's `MenuUI.DriverCard`) with
Invite to room (a private room is made when you are in none), Add friend and Copy ID. The room's "+ Invite" opens the
same friends list and search. Client: `F2Online.MpPlayers` (`Mp.Players`). Server: `search.ts`, `card.ts`, `friends.ts`.
A row is `{id, n, cc, on (0 offline, 1 online, 2 racing), lv, t, dv (rank, -1 unplaced), av, ph, fs}`;
fs is the friend state: -1 none, 0 friends, 1 you asked, 2 they asked you.

| RPC | in | out |
|---|---|---|
| `mp_player_search` | `{q}`: a name start (2+ letters, compared like names: `nameKey`) or a 10-digit Player ID | `{ok, rows}` (20, online first); why `short`, `rate` |
| `mp_online_list` | `{}` | `{ok, rows, online}`: up to 30 drivers online now (a different slice per caller, read every 10 s) |
| `mp_card` | `{id}` | the card: `{n, cc, num, helmet, avatar, bg, level, dr, sr, races, wins, podiums, rank {t, dv, rp}, badge, photo, hidden, fs, on}` |
| `mp_card_set` | `{num, helmet, avatar, bg, level, dr, sr, races, wins, podiums}` | `{ok}`; why `bad` (range, or a number going down), `locked` (bg above the level) |
| `mp_card_photo_set` | `{jpg}`: base64 JPEG 128x128, 16 KB at most; `""` removes it | `{ok, photo}`; why `format`, `size`, `day` (3 a day) |
| `mp_card_photo` | `{id}` | `{ok, photo, jpg}`; a hidden photo only to its owner |
| `mp_card_report` | `{id}` | `{ok, hidden}`: 3 players reporting the same photo hide it (admin: `f2_card.photo_hidden` 0 shows it, 2 keeps it hidden) |
| `mp_friends` | `{}` | `{ok, rows, asks, online}`: requests to you, friends online, friends, requests you sent |
| `mp_friend_add` | `{id}` | `{ok, fs}`: a request, or accept theirs; why `self`, `player`, `full` (300), `theirs` (their list or 100 waiting requests), `rate` |
| `mp_friend_remove` | `{id}` | `{ok, fs: -1}`: decline, take back, unfriend |

* Online = the socket said `mp_hello` (multiplayer screens open or in a room); `{hide: true}` = appear offline.
  Racing is set by the room for the race's length.
* Friends live in Nakama's own friend graph (`user_edge`, indexed both ways); Nakama's own friend calls are refused
  (hooks) so the limits above hold. Names search a `COLLATE "C"` index on `name_key`: 0.1 ms at a million players.
* The phone still owns level, DR, safety and career numbers (XP stays on the phone: Adi, Dec 13); the server only
  checks they are in range and never go down. Ranked rank is always the server's.
* Tests: `node test/card.mjs`, `node test/search.mjs`, `node test/friends.mjs` (local server).

## Room start and versions (Dec 18)
- **Frozen car (fixed).** The room drops a car packet that jumps more than 30 m (cheat check). Before Dec 18 it kept the
  old position after a drop, so every later packet counted as a jump too: after one Back to track or one slow frame
  that car stayed frozen on every other phone for the whole race (Adi could not see his friend; the friend saw him).
  Now the limit grows with the time since the last packet (120 m/s), the room takes the car where it is after 10
  dropped jumps in a row, and the phone sends a jump of more than 25 m with flag 8 (MpRace.Encode).
The lights wait for every racer: each phone sends op 10 when its track is loaded and its car is on the grid; when every racer still in the room has (or after 30 s, so one stuck phone can't hold the rest) the room sends op 109 `{at}` with the lights 10 s later. Ranked rooms and rooms of builds with `MpRoomsNet.Proto` >= 1 wait; older rooms keep the fixed 12 s. A room keeps the version of the phone that made it and refuses another (`version`); the room list and quick join show only rooms of the caller's version. The version a phone sends is `MpRoomsNet.Version` = Proto x 1,000,000 + a fingerprint of every circuit's outline, heights and grid (`Mp.CircuitsPrint`), so builds with different tracks never share a room even if Proto was not raised (Dec 18: a friend on an older build started away from the grid). Ranked matchmaking keeps to the same version too. Raise `Proto` whenever the car stream, room messages or race rules change in a way an older build can't follow. Ghost racers are drawn see-through.

## Settings on the account (Dec 17)
A signed-in player's controls, assists, camera, HUD and sound settings are kept on their account (`f2_settings`, `mp_settings` / `mp_settings_set`, Server/nakama/src/settings.ts) and come back on another phone. Graphics, car setup, career and XP stay on each phone. After each sign-in the phone loads the account's copy and `MpSettings.Decide` picks: nothing saved yet → send the phone's; a different account or a new phone → take the account's; changed on another phone and not here → take it; changed here → send it. Changes go up when the game goes to the background. The account's copy is put in only on the menu pages (`GameManager.ReloadAccountSettings`); the list of keys is `MpSettingsSync.Keys`.

## Ranked lock (Dec 14)
Ranked opens at driver level 7 (Adi). The phone shows a small lock on the Ranked card (`MenuUI.RankedLocked`, `MenuUI.RankedLevel`); any Ranked entry in the Multiplayer hub uses the same check. The server checks it too: `mp_ranked_find` answers `{ok:false, why:"level", level:7}` and a ranked room refuses the join ("level") while the card's level (`f2_card.level`, sent by `mp_card_set`, only goes up) is under 7, so the phone sends its card (`MpUiPlayers.PushMyCard`) before it looks for a ranked race.

## Phase 3: racing in rooms and watching (plan, Dec 10)
Adi, Dec 10: viewers who watch the race like a real F1 broadcast (pick a car, TV cameras, a view from above, live timing),
and every car shows its driver's full name above it.

**Server.** No separate race server for now: the room itself relays the race (one t3.small in Sydney carries it).
- The room ticks 10 times a second (all room times are in seconds, so nothing else changes).
- Racing phones send their car about 10 times a second (op 9, 16 bytes, binary): grid slot, lap, flags, x, y
  (float32), heading, speed, steer. The room keeps the newest per seat and, each tick of a race, sends every phone and
  viewer one packet with all cars (op 105, 4 + 16 bytes a car: 20 cars = 324 bytes, about 3 KB/s down).
- Viewers join a room with `watch: 1`: no seat, no grid slot, up to 30 a room, not in the room list's seat count. They get
  the room state, the chat (they may chat), the car stream and the results. A racer can't become a viewer mid-race.
- Cheats: speeds over 120 m/s and jumps over 30 m between packets are dropped and counted; the race result stays
  as each phone reports it until phase 4 judges laps on the server.

**Phone (racer).** The race is the normal race with the other racers in place of the AI cars: each remote racer is a
rival whose car is placed from the stream (interpolated 150 ms behind, extrapolated up to 300 ms when packets are
late), never stepped by the physics or the AI (Physics/ stays frozen). Contact: with ghosts off, the player's car
touches the remote cars as it touches rivals (only the player's car reacts); ghosts on: no contact, drawn see-through.
A remote car that sends nothing for 3 s fades out until it is back. Name tags: the Race HUD lane's full-name tag
(16 letters, then "…") from each rival's name.

**Phone (viewer).** No player car. The camera follows the chosen car (tap a car in the timing tower), and the
buttons switch: chase, onboard, TV (the trackside cameras), above (a view straight down over the chosen car that
pulls back with speed), and the whole track (the map, big). The timing tower shows every car's position, gap and
last lap. The HUD tags centre on the followed car (GameManager.tagFocus).

**Performance.** Fixed buffers for the stream (no allocation per packet or per frame), one packet in and one out per
tick, remote cars drawn with the AI cars' level of detail.

**Order of work.** 1) room relay and viewers (server + tests); 2) the stream in the phone (MpRace: buffers,
interpolation, NetCheck tests); 3) the race with remote rivals (GameManagerOnline.cs, asked of the gameplay lane);
4) the viewer cameras and tower; 5) preview shots for Adi, then the build.

## Testing
- `cd Server/nakama && npm ci && npx tsc && node test/rules.test.mjs`: name rules.
- A local server (Postgres 16 + Nakama 3.42 with `--config test/local.yml --runtime.path <dir with build/index.js>`),
  then `node test/smoke.mjs http://127.0.0.1:7350 local-test-key 3000`: 48 checks with robot players (Dec 9:
  all pass; ~800 sign-ups a second; name check p95 ~34 ms).
- `cd Tools/NetCheck && dotnet run -c Release -- http://127.0.0.1:7350 local-test-key`: the game's own client code
  against that server (174 checks, Dec 9: all pass), including the phone's name rules against the server's and the
  rooms (create, list, join, chat, ready, ghost, start, results, XP, code, cut network and back, invite, kick, leave).
- `node test/rooms.mjs http://127.0.0.1:7350 local-test-key [--long]`: rooms with robot players over the socket
  (61 checks; --long adds the empty-room close and 200 robots in 20 rooms: Dec 9, 64 pass, chat line p95 172 ms).

## Next
- Google sign-in on Android; the server (Adi, Dec 9: paid with Google Pay, so AWS Mumbai on its free plan or a
  Hostinger India VPS; docker compose: Postgres, Nakama, Caddy TLS). The whole world plays from day one on one server;
  more regions later (accounts and rooms stay on the main server, races go to the nearest race server).
- Phase 2: friends list, receiving invites in the game (the server already sends them).
- Phase 3: racing in rooms and watching (see "Phase 3" above).
- Phase 4: hardening (cheat checks, reconnect, load tests).
