# Save keys: everything the game keeps on the phone

A player's settings and progress live in PlayerPrefs under the keys below, and in a few files. **A key is never renamed
or reused for something else**: old saves keep the old name, so a renamed key silently resets that setting for every
player (and a reused one reads a stale value). Changing what a key holds goes through the `setVer` migration in
GameManagerSettings.cs.

Guard: `cd Tools/CompileCheck && dotnet run -c Release -- keys ../../Assets/Scripts` finds every key the code reads or
writes (constants folded, helpers followed to their callers) and fails if one is missing from this table or listed here
but gone from the code. New key: add a row. Removed on purpose: delete the row.

## PlayerPrefs (125 keys)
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
| `class` | Int | GameManager.cs |
| `classBeforeCareer` | Int | CareerSession.cs |
| `coach` | Int | GameManagerCoach.cs |
| `commentaryMode` | Int | Commentary.cs |
| `customDone` | Int | MenuWelcome.cs |
| `damage` | Int | GameManagerSettings.cs |
| `diff` | Int | GameManager.cs |
| `diffCoast` | Float | GameManagerSettings.cs |
| `diffPower` | Float | GameManagerSettings.cs |
| `diffRestarts` | Int | CareerDifficulty.cs |
| `difficulty` | Int | CareerDifficulty.cs, GameManagerSettings.cs |
| `drvCountry` | Int | MenuDriver.cs |
| `drvDr` | Int | MenuDriver.cs |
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
| `haloBack` | Float | GameManagerSettings.cs |
| `haloCockpit` | Int | GameManagerSettings.cs |
| `haptics` | Int | GameManager.cs |
| `hudDelta` | Int | GameManagerSettings.cs |
| `hudInfo` | Int | GameManagerSettings.cs |
| `hudMap` | Int | GameManagerSettings.cs, Radar.cs |
| `hudMapMode` | Int | Radar.cs |
| `hudMapMode2` | Int | Radar.cs |
| `hudSectors` | Int | GameManagerSettings.cs |
| `hudTower` | Int | GameManagerSettings.cs |
| `hudNameTags` | Int | GameManagerSettings.cs |
| `laps` | Int | MenuUI.cs, MenuPlay.cs |
| `lineMode` | Int | GameManager.cs |
| `livery` | Int | Livery.cs |
| `lookBackBtn` | Int | GameManagerLookBack.cs |
| `map` | Int | GameManager.cs |
| `onlineOpen` | Int | OnlineGate.cs |
| `perfStats` | Int | PerfStats.cs |
| `postRace` | Int | PostRace.cs |
| `preRace` | Int | GameManagerSettings.cs |
| `profileSet` | Int | MenuWelcome.cs |
| `qualiLen` | Int | MenuUI.cs, MenuPlay.cs |
| `raceDist` | Int | GameManagerSettings.cs |
| `renderAdapt` | Float | RenderScale.cs |
| `renderBase` | Int | RenderScale.cs |
| `renderHud` | Int | RenderScale.cs |
| `resScale` | Float | GameManagerSettings.cs |
| `rideF` | Float | GameManagerSettings.cs |
| `rideR` | Float | GameManagerSettings.cs |
| `rivals` | Int | GameManager.cs |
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
| `volCommentary` | Float | Commentary.cs |
| `volEngine` | Float | GameManagerSettings.cs |
| `volFx` | Float | GameManagerSettings.cs |
| `volMaster` | Float | GameManagerSettings.cs |
| `volTyres` | Float | GameManagerSettings.cs |
| `weather` | Int | Weather.cs |

## Files (Application.persistentDataPath)
| path | what | written by |
|---|---|---|
| `season.json` | the career season (JsonUtility), mirrored in PlayerPrefs `seasonJson` | Season.cs |
| `laps/<key>.rec`, `laps/<key>.ghost` | lap records per circuit and car class, and the record lap's ghost | LapRecords.cs |
| `gen/<key>.bin` | load-time cache of slow pure-maths generation (safe to delete: rebuilt) | LoadCache.cs |
