# System map: which lane owns what (keep this short and current)

Every lane reads this with `Docs/COORDINATION.md` before it starts and before each commit. File-by-file list: `Docs/CODEMAP.md`.
Changed what you own, added a system or a folder? Fix your line here in the same commit. Need a change in someone else's file? Ask that lane (a request line in COORDINATION), don't edit it.

## Lanes, their branches and what they own
| Lane | Branch | Owns |
|---|---|---|
| Builds and merges (single merger) | `claude/project-thread-hprsk9` | `.github/`, `Assets/Editor/BuildScript.cs`, merging to `main`, this map |
| Performance | `claude/project-thread-yaei7k` | `Docs/PERFORMANCE.md`, `Tools/PerfAudit` (perf gates, `lowend.py` low-end UI check), frame pacing, `RenderScale` perf knobs; small shared edits in the `PerfStats` / `PerfLab` / `DebugShots` diagnostics; low-end phone numbers for every UI build |
| Car physics | (frozen) | `Physics/*`: nobody changes it unless Adi asks; `Tools/PhysicsCheck` golden must stay identical |
| AI and race flow | `claude/rivals-*` | `Physics/AiDriver.cs`, `Physics/AiRacecraft.cs` (decisions only), `Race/` (race control, penalties, retire) |
| Cars | `claude/project-thread-cxll40` | `Car/` (except `CarSunShadow.cs`: Lighting), `Assets/Resources/CarPaint.shader`, tyres' look |
| Drivers and people | (driver threads) | `People/`, driver models and suits |
| Camera | `claude/camera-*` | `Cinematics/` (RaceTape, RaceRecorder, replay and its video export, films), race cameras, `Plugins/Android/RaceRec*.java`, `RaceExport.java`, `Resources/Camera/` |
| Race HUD | `claude/project-thread-m7vxpn` | `UI/RaceHud.cs`, results tables (`Cinematics/PostRace.cs` layout) |
| Menus | `claude/ui-b` | `UI/Menu*.cs`, `UI/UiKit.cs`, `UI/SettingsUI.cs`, `UI/SeasonUI.cs` (look only, Dec 14), `Career/` (Progression, Challenges), `Assets/Resources/Ui/*.png`, `Tools/UiIcons` |
| Multiplayer | `claude/mp-*` | `Online/` (Net = pure C#, UI = its screens), `UI/MpMenu.cs` (the one seam the menus call), `Server/`, `Tools/NetCheck`, `Docs/MULTIPLAYER.md` |
| Sound | `claude/project-thread-9u5muw` | `Sound/`, `Tools/SoundLab`, `Docs/SOUND.md` |
| Tracks and road | `claude/project-thread-hribpa` | the road, kerbs, verges, run-offs and gravel (`WorldBuilder` road/verge/strip parts, `RoadSurface.cs`, `Road*.shader`/`Road.cginc`, `Ground.shader`/`Ground.cginc`, `EnvTex` ground/turf), barriers, catch fences and the pit road's surface and lines (`Trackside.cs` barrier/fence/pit-road parts), barrier collision line (`Traffic.Wall`/`WallOffset`, with the Car physics lane told) |
| Trees and scenery | `claude/project-thread-nwuthz` | trees (card trees: `Environment.cs` EmitTree/EmitBand/Trees, `EnvTex.Foliage` + `LeafGrade`; model trees: `ModelLib.cs`, `ModelInstancing.cs`; far/hill trees: `RealWorld.cs` HillTrees/TreeLine; `Foliage.shader`, `FoliageInst.shader`, `Foliage.cginc`), trackside dressing (`Trackside.cs` start gantry, ad gantries, boards, banners; `TracksideArt.cs`), crowds/stands/buildings dressing; shot tool `Diagnostics/TreeStudio.cs`. One home each: leaf colour = `EnvTex.LeafGrade` only; tree light = `LightBake` + `Foliage.shader` `_ViewSide` |
| Lighting and shadows | `claude/project-thread-fz8qcm` | sun, sky light, time of day and grade (`Rendering/Sky.cs`, `Grade.cs`, `LensFlare.cs`, `UltraLook.cs`, `UltraShadow.cs`, `World/LightBake.cs`, `World/RoadShadow.cs`); the sun shadows printed on the real land (`World/LandShadowPrint.cs`: the one place that puts shadows into RealWorld's land map; a scenery lane calls it, never prints its own); car shadows (`Car/CarSunShadow.cs`: the one file in `Car/` that belongs to Lighting); shaders `CarBlob`, `CarShadow`, `UltraCaster`, `UltraShadow.cginc`, `Grade.cginc`, `Bloom`, `LensFlare`; shared with Tracks: the sun parts of `Road.cginc` and `Foliage.cginc` |
| Other graphics | (ask the lane closest to it) | the rest of `World/` and `Rendering/` (RenderScale perf knobs: Performance) |
| Logo / store | `claude/project-thread-97z1g2` | `Assets/Icons/`, the website (`gh-pages`) |

## Where the Dec 13 systems live (one home each: don't build a second one)
Ranked, driver card, challenges, badges, Players page and friends are on `claude/ui-b` and `claude/mp-ranked-*` until they merge (checked Dec 13: both merge cleanly on main together and compile).

| System | Game side | Server side | Owner |
|---|---|---|---|
| Ranked seasons (points, tiers, divisions, placement, shield, reset) | state the menus read: `Online/MpRank.cs` (filled only by Multiplayer); Home Ranked card `UI/MenuRanked.cs` | `Server/nakama/src/ranked.ts`, `rankrules.ts` | Multiplayer (rules, data), Menus (card look) |
| Rank badges and medals | `UiKit.Badge` in `UI/UiKit.cs`, `Assets/Resources/Ui/UiBadges.png` (built by `Tools/UiIcons`) | none | Menus |
| Rank-change animation (not built yet) | build it in `UI/MenuRanked.cs` on `UiKit.Badge`, reading `MpRank` (animate only while it moves) | none | Menus |
| Driver card | drawn once by `UI/MenuCard.cs` / `MenuUI.DriverCard`; lobby, results and Players page reuse it | `Server/nakama/src/card.ts` (look, career numbers, photo, report and hide) | Menus (drawing), Multiplayer (data) |
| Player search, online now, online status, appear offline | `Online/Net/MpPlayers.cs` (data), `Online/UI/MpUiPlayers.cs` (Players page) | `Server/nakama/src/search.ts` | Multiplayer |
| Friends (request, accept, decline, remove) | `Online/Net/MpPlayers.cs`, `Online/UI/MpUiPlayers.cs` | `Server/nakama/src/friends.ts` (Nakama's friend graph) | Multiplayer |
| Online presence (online, racing, away in background, appear offline) | `Online/MpUnity.cs` (MpPause, Mp.HideOnline), `Net/MpRoomsNet.cs` (Hello) | `Server/nakama/src/search.ts` (playerOnline), `rooms.ts` (mp_hello, racing flag) | Multiplayer |
| Placeholder drivers (12, temporary; always offline, off ranked, no friends or invites) | none on the phone (they are ordinary rows; `closed` hides the buttons) | `Server/nakama/src/placeholder.ts` (env PLACEHOLDERS=0 removes them all) | Multiplayer |
| Accounts (guest placeholder account, Google sign-in, delete account) | `Online/Net/MpAccount.cs`, `Online/MpGoogle.cs`, `Online/UI/MpUiSignIn.cs`, `MpUiAccount.cs` | Nakama auth (`Server/deploy`) | Multiplayer |
| Challenges (daily, weekly, streak) and XP | `Career/Challenges.cs` (logic, save keys), `UI/MenuChallenges.cs` (page), Home chip in `MenuHome.cs` | none (seeded by date) | Menus |
| Driver rating (DR / SR), levels | `Career/Progression.cs` | none | Menus |
| Running order / positions | `GameManager.LiveProg` (`Core/GameManager.cs`): the one measure for the race card, tower, name tags, radar, radio, commentary and the online stream; rival penalties only in results. Guard: `Tools/Guards/one_running_order.sh` (CI) | none | Race HUD |
| Race HUD drawing helpers (layout units, text, glass, discs) | `UI/HudDraw.cs` (static, no fields), colours in `UI/HudPalette.cs`; a class that draws on the race HUD writes `using static HudDraw;` and never reaches into `GameManager` for them | none | Race HUD (moved out of GameManager by Performance, structure step 6a) |
| Race recording and replay | `Cinematics/RaceTape.cs`, `GameManagerReplay.cs`; live Record races `RaceRecorder.cs` (+ `RaceRec*.java`); the replay's video Download `GameManagerVideo.cs` (a Downloads item, its sound), `VideoExport.cs`, `ReplayHud.cs`, `Resources/Camera/VideoYuv.shader`, `RaceExport.java` | none | Camera |
| Downloads (background saves and fetches, their page) | `Core/Downloads.cs` (the list and its scheduler), `UI/MenuDownloads.cs` (page), `UiKit.DownloadsNav` (masthead button); kinds: race videos (`GameManagerVideo.cs`), later server bundles / outfits | none yet | Camera (list, videos), Menus (page look) |

## Rules every lane keeps
- One system, one home: before adding a class, search CODEMAP and this map. Menus never talk to the server directly: only through `UI/MpMenu.cs` and the `Online/` read-only state (e.g. `MpRank`).
- New file: in its feature's folder, with a one-line header comment, and a CODEMAP line in the same commit.
- New save key: listed in `Docs/SAVE-KEYS.md` (`CompileCheck -- keys`). Never rename one.
- Before asking for a merge: SyntaxCheck, CompileCheck (Android and WebGL), keys check, branch build with 0 `Shader error|Invalid Bytecode|error CS`; PhysicsCheck golden and guards if you touched anything near the game loop; `Tools/NetCheck` and `Server/nakama` `npm run build` + `node test/rules.test.mjs` if you touched `Online/` or `Server/`.
- UI changes also need the Performance lane's low-end phone numbers before merging (standing rule at the top of COORDINATION).
