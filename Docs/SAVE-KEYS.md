# Save keys: everything the game keeps on the phone

A player's settings and progress live in PlayerPrefs under the keys below, and in a few files. The code reads and writes them through `Prefs` (`Core/Prefs.cs`, structure step 5), which passes each call on unchanged. **A key is never renamed
or reused for something else**: old saves keep the old name, so a renamed key silently resets that setting for every
player (and a reused one reads a stale value). Changing what a key holds goes through the `setVer` migration in
GameManagerSettings.cs.

Guard: `cd Tools/CompileCheck && dotnet run -c Release -- keys ../../Assets/Scripts` finds every key the code reads or
writes (constants folded, helpers followed to their callers) and fails if one is missing from this table or listed here
but gone from the code. New key: add a row. Removed on purpose: delete the row.

## PlayerPrefs (157 keys)
| key | type | used in |
|---|---|---|
| `abs` | Int | GameManager.cs |
| `aeroPct` | Int | GameManagerSettings.cs |
| `bal` | Int | GameManagerSettings.cs |
| `balF` | Float | GameManagerSettings.cs |
| `brakeAssist` | Int | GameManagerSettings.cs |
| `brakeBias` | Int | GameManagerSettings.cs |
| `brakeBiasF` | Float | GameManagerSettings.cs |
| `brakeCurve` | Float | GameManagerSettings.cs |
| `brakeGain` | Float | GameManagerSettings.cs |
| `brakeJolt` | Int | GameManagerSettings.cs |
| `brakeMig` | Float | GameManagerSettings.cs |
| `brakeMode` | Int | GameManagerSettings.cs |
| `cam` | Int | GameManager.cs |
| `camShake` | Float | GameManagerSettings.cs |
| `careerClass` | Int | CareerSession.cs |
| `careerClassOpen` | Int | MenuTeams.cs (TeamCard) |
| `careerStars` | String | CareerMode.cs: the career's stars and best results, `season.chapter.event=stars:best;...` by id |
| `chDpool` | Int | Challenges.cs |
| `chWpool` | Int | Challenges.cs |
| `class` | Int | GameManager.cs |
| `classBeforeCareer` | Int | CareerSession.cs |
| `coach` | Int | GameManagerCoach.cs |
| `commentaryMode` | Int | Commentary.cs |
| `chDay` | Int | Challenges.cs |
| `chDp` | Int | Challenges.cs |
| `chDm` | Int | Challenges.cs |
| `chStreak` | Int | Challenges.cs |
| `chStreakDay` | Int | Challenges.cs |
| `chWeek` | Int | Challenges.cs |
| `chWp` | Int | Challenges.cs |
| `chWm` | Int | Challenges.cs |
| `customDone` | Int | MenuWelcome.cs |
| `damage` | Int | GameManagerSettings.cs |
| `diff` | Int | GameManager.cs |
| `diffCoast` | Float | GameManagerSettings.cs |
| `diffPower` | Float | GameManagerSettings.cs |
| `diffRestarts` | Int | CareerDifficulty.cs |
| `difficulty` | Int | CareerDifficulty.cs, GameManagerSettings.cs |
| `drvCountry` | Int | MenuDriver.cs |
| `drvDr` | Int | MenuDriver.cs |
| `drvPicture` | Int | MenuCard.cs |
| `drvCardBg` | Int | MenuCard.cs |
| `drvName` | String | MenuDriver.cs |
| `drvNum` | Int | MenuDriver.cs |
| `drvPodiums` | Int | MenuDriver.cs |
| `drvPoles` | Int | MenuDriver.cs |
| `drvRaces` | Int | MenuDriver.cs |
| `drvSr` | Float | MenuDriver.cs |
| `drvWins` | Int | MenuDriver.cs |
| `drvXp` | Int | MenuDriver.cs |
| `engBrake` | Float | GameManagerSettings.cs |
| `flags` | Int | GameManagerSettings.cs |
| `fovChase` | Float | GameManagerSettings.cs |
| `fovCockpit` | Float | GameManagerSettings.cs |
| `fps` | Int | GameManagerSettings.cs |
| `fpsMode` | Int | GameManagerSettings.cs |
| `frameLog` | Int | FrameLog.cs |
| `gameMode` | Int | MenuUI.cs, MenuHome.cs, MenuPlay.cs, SeasonUI.cs |
| `gasMode` | Int | GameManagerSettings.cs |
| `gfx` | Int | GameManager.cs, GameManagerSettings.cs, WorldBuilder.cs, DebugShots.cs |
| `ghost` | Int | PracticeGhost.cs |
| `gridPos` | Int | MenuUI.cs |
| `guide_voice_off` | Int | GuideVoice.cs |
| `haloBack` | Float | GameManagerSettings.cs |
| `haloCockpit` | Int | GameManagerSettings.cs |
| `haptics` | Int | GameManager.cs |
| `hudDelta` | Int | GameManagerSettings.cs |
| `hudInfo` | Int | GameManagerSettings.cs |
| `hudMap` | Int | GameManagerSettings.cs, Radar.cs |
| `idMove1` | Int | LapRecords.cs |
| `hudMapMode` | Int | Radar.cs |
| `hudMapMode2` | Int | Radar.cs |
| `hudSectors` | Int | GameManagerSettings.cs |
| `hudTower` | Int | GameManagerSettings.cs |
| `hudLayout` | String | HudEditor.cs (Customize HUD: 7 x offset x, offset y, size) |
| `hudNameTags` | Int | GameManagerSettings.cs |
| `laps` | Int | MenuUI.cs, MenuPlay.cs |
| `lineMode` | Int | GameManager.cs |
| `livery` | Int | Livery.cs |
| `lookBackBtn` | Int | GameManagerLookBack.cs |
| `map` | Int | GameManager.cs |
| `mapId` | String | GameManager.cs |
| `mpIntro` | Int | MenuWelcome.cs |
| `mp.hide` | Int | MpUnity.cs |
| `mp.setAt` | String | MpSettingsSync.cs |
| `mp.setFor` | String | MpSettingsSync.cs |
| `mp.setHash` | String | MpSettingsSync.cs |
| `perfStats` | Int | PerfStats.cs |
| `postRace` | Int | PostRace.cs |
| `preRace` | Int | GameManagerSettings.cs |
| `profileSet` | Int | MenuWelcome.cs |
| `qualiLen` | Int | MenuUI.cs, MenuPlay.cs |
| `quickTeam` | Int | MenuTeams.cs |
| `raceDist` | Int | GameManagerSettings.cs |
| `recClean` | Int | GameManagerSettings.cs |
| `recRaces` | Int | GameManagerSettings.cs |
| `renderAdapt` | Float | RenderScale.cs |
| `renderBase` | Int | RenderScale.cs |
| `renderHud` | Int | RenderScale.cs |
| `resScale` | Float | GameManagerSettings.cs |
| `rideF` | Float | GameManagerSettings.cs |
| `rideR` | Float | GameManagerSettings.cs |
| `rivals` | Int | GameManager.cs |
| `rivalOwn` | Int | CareerDifficulty.cs |
| `seasonJson` | String | Season.cs |
| `seatFwd` | Float | GameManagerSettings.cs |
| `seatUp` | Float | GameManagerSettings.cs |
| `setVer` | Int | GameManagerSettings.cs |
| `shadows` | Int | GameManagerSettings.cs |
| `showFps` | Int | GameManagerSettings.cs |
| `snd` | Int | GameManager.cs |
| `speedSteer` | Int | GameManager.cs, GameManagerSettings.cs |
| `steerAssist` | Int | GameManagerSettings.cs |
| `steerCurve` | Float | GameManagerSettings.cs |
| `steerGain` | Float | GameManagerSettings.cs |
| `steerLock` | Float | GameManagerSettings.cs |
| `steerRet` | Float | GameManagerSettings.cs |
| `storyMode` | Int | StoryFilm.cs |
| `suit` | Int | PlayerSuit.cs |
| `helmet` | Int | PlayerHelmet.cs |
| `helmCol` | Int | PlayerHelmet.cs |
| `helmVisor` | Int | PlayerHelmet.cs |
| `kitGlove` | Int | PlayerKit.cs |
| `kitBoot` | Int | PlayerKit.cs |
| `tc` | Int | GameManager.cs, GameManagerSettings.cs |
| `steerWheel` | Int | GameManager.cs (Steering = Wheel, GameManagerWheel.cs) |
| `steerArrows` | Int | GameManager.cs (Steering = Arrows, GameManagerArrows.cs) |
| `teamRadio` | Int | GameManagerSettings.cs, TeamRadio.cs |
| `tilt` | Int | GameManager.cs |
| `tiltDz` | Int | GameManagerSettings.cs |
| `tiltDzF` | Float | GameManagerSettings.cs |
| `tiltInv` | Int | GameManager.cs |
| `tiltLock` | Int | GameManagerSettings.cs |
| `tiltRT` | Int | GameManagerSettings.cs |
| `tiltRange` | Int | GameManagerSettings.cs |
| `tiltRangeF` | Float | GameManagerSettings.cs |
| `tiltSmooth` | Int | GameManager.cs |
| `timeOfDay` | Int | TimeOfDay.cs |
| `tstDown` | Float | GameManagerSettings.cs |
| `tstGrip` | Float | GameManagerSettings.cs |
| `tstOn` | Int | GameManagerSettings.cs |
| `tstRear` | Float | GameManagerSettings.cs |
| `tstSlide` | Float | GameManagerSettings.cs |
| `tstThr` | Float | GameManagerSettings.cs |
| `tstYaw` | Float | GameManagerSettings.cs |
| `tyreSet` | Int | GameManager.cs, TyrePit.cs |
| `tyreWear` | Int | TyrePit.cs, GameManagerSettings.cs |
| `tyres` | Int | GameManager.cs |
| `units` | Int | GameManagerSettings.cs, SteeringWheel.cs |
| `videoHud` | Int | GameManagerSettings.cs |
| `volCommentary` | Float | Commentary.cs |
| `volEngine` | Float | GameManagerSettings.cs |
| `volFx` | Float | GameManagerSettings.cs |
| `volMaster` | Float | GameManagerSettings.cs |
| `volTyres` | Float | GameManagerSettings.cs |
| `weather` | Int | Weather.cs |

## Online account (PlayerPrefs through `MpPrefs` in Online/MpUnity.cs, listed by hand)
The keys reach PlayerPrefs through an interface (IMpStore), so the `keys` guard can't see them: keep this list by hand.
| key | type | what | used in |
|---|---|---|---|
On Android (Dec 22) `mp.device`, `mp.token`, `mp.refresh`, `mp.relink` and `mp.guest` are not in PlayerPrefs: they live in `mp.keys` in the app's no-backup folder (MpUnity.cs MpPrefs), so Android backups never copy a login; an older build's values move there on first read. Same key names.

| `mp.device` | String | this phone's sign-in key for its online account ("f2-" + 32 hex); empty = no account on this phone | Net/MpAccount.cs |
| `mp.token` | String | the current session token (2 h) | Net/MpAccount.cs |
| `mp.refresh` | String | the session's refresh token (30 days, renewed on use) | Net/MpAccount.cs |
| `mp.guest` | String | a guest racer's sign-in key kept after Sign out / moving to Google; "Back to my guest racer" signs in with it (Dec 22) | Net/MpAccount.cs |
| `mp.relink` | String | "1" while `mp.device` still has to be added to a Google account | Net/MpAccount.cs |
| `mp.profile` | String | the last profile the server sent (JSON: Player ID, name, country), shown when offline | Net/MpAccount.cs |

## Files (Application.persistentDataPath)
| path | what | written by |
|---|---|---|
| `season.json` | the career season (JsonUtility), mirrored in PlayerPrefs `seasonJson` | Season.cs |
| `laps/<key>.rec`, `laps/<key>.ghost` | lap records per circuit and car class, and the record lap's ghost; `<key>` = the circuit's `SaveId` + `_` + class: the id, or `<id>-L<n>` once the game's own layout replaced the road (Dec 17: `sanddunes-L1`), so old times stay on the old road. Corner-training bests (`ct_<SaveId>_<class>_<corner>`, PlayerPrefs) follow the same rule | LapRecords.cs, GameManagerTrain.cs |
| (Dec 20) circuit ids | the ids moved to the names players see (`parkside`, `greenwood` ...): `LegacyIds.Migrate` renames old `laps/` files and copies old `ct_` keys once (`idMove1`); a missing new file or key falls back to the old name | LapRecords.cs |
| `gen/<key>.bin` | load-time cache of slow pure-maths generation (safe to delete: rebuilt) | LoadCache.cs |
