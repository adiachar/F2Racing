# Career — "The Promise"

The Championship mode is now a saved career: a rookie, a promise to his late mentor, a team to grow with, and the respect
of a seven-time champion to earn. Adi (Dec 7): "let it be not about beating or hating another team": no team to beat, no taunts.
Code: `Season.cs` (save, roster, tiers, round progress), `Career.cs` (goals), `Story.cs` (story cards), `SeasonUI.cs` (hub,
cards, contract page, quali results), `CareerDifficulty.cs` (presets), `CareerSession.cs` (GameManager hooks).

## Flow
1. Home: in Championship mode the black button is **Start career / Continue career** and opens the career (no circuit pick).
2. New career: **Contract offers** first (the six midfield teams + the difficulty preset) -> **Sign** -> the story, for that
   team, with the player in the team's suit (PlayerSuit): the team's box, Lena's welcome, the prologue (Teo, Raske), the
   first lap out of the box, Mia -> round 1 story + goals -> **hub**.
3. Hub: round X of 10, calendar strip, next-race line (circuit, tier car, laps, grid state), your position / points / team,
   gap to Raske, this round's goals and the season goals (boxes), drivers top 5 + you, teams top 3 + yours.
   Black button: **Qualifying** -> (results; grid saved) -> **Race**. Links: Back, Practice, Skip qualifying (= start from
   the back), Difficulty (tap = next preset), Setup (laps, quali length, weather, time of day). "All ›" = full tables and
   **New career** (asks twice).
4. Race finish -> results -> **Next round** -> result card (goals ticked, +XP) + a reaction -> next round's story + goals -> hub.
5. After round 10: season-end cards. Junior tier top 3 = promoted (Rookie -> Challenger -> Premier). Premier champion =
   "Promise kept". Otherwise "The road continues". **Next season** keeps the team, resets the table.

Rules: only the 10 calendar circuits, in order; the tier sets the car class (Rookie = Apex Rookie, Challenger = Apex
Challenger, Premier = Apex Premier; the player's own class comes back for quick races). The full 22-car grid.

### No retries
- Qualifying: no restart button, no Restart setting. Leaving it (or killing the app) = no time = start from the back.
- Race: restart button / Restart setting only on Easy and Medium (Custom: "Career restarts"). On Hard+ leaving the race (or
  killing the app) = retired (DNF, no points; the others finish in grid order).
- During a career session the settings that would restart it (car, track, rivals, rival level, grid, time of day) and
  the damage / difficulty rows are locked.

## Save format
`Application.persistentDataPath/season.json` (JsonUtility), mirrored in PlayerPrefs `seasonJson` (WebGL). Saved after
every session (quali start, grid set, race start, race recorded) and every story step.
```
SeasonData { version 2, team, displaced, round (0-9; 10 = season over), points[22], prevRank[22],
  results: [SeasonRound { circuit, order[] (roster ids), grid[], fastest, quali (player's quali pos, 0 = none),
                          diff (difficulty), goals (bit mask met), goalCount, dnf }],
  tier (0 Rookie, 1 Challenger, 2 Premier), seasonNo, rivalTeam (always -1 since Dec 7; kept for old saves),
  stage (0 none, 1 qualifying started, 2 grid set, 3 race started), qualiGrid[] (roster ids), qualiPos, raceRestarts,
  goals: [CareerGoal { kind (0 finish top n, 1 qualify top n, 2 ahead of who (old saves), 3 team: n > 0 = both cars score n+ points, n = 0 = old saves' outscore team who, 4 finish higher than the grid slot), n, who, text, done }], goalsFor,
  prologue, storyPre, storyPost, endShown, bonusXp,
  history: [CareerSeason { seasonNo, tier, team, rank, points, champion, promoted }] }
```
Roster id 0 = the player, id k = `DriverProfile.Grid[k-1]`. Id 1 (the grid's fastest, Tavrin) is shown as **N. Raske**
in the junior tiers and **V. Raske** in Premier (same pace and AI; HUD code RAS). A version-1 save (the old championship)
is taken over as a Premier season.

## Difficulty (Settings > ASSISTS "Difficulty", the hub, the contract page, the career's Setup step)

| | Easy | Medium | Hard | Pro | Master | Custom |
|---|---|---|---|---|---|---|
| Rival level | Easy (0.82) | Medium (0.89) | Hard (0.95) | Real (1.0) | Real (1.0) | yours |
| Damage, quick race | Off | Visual | Full | Full | Full | yours |
| Damage, career | Visual | Visual | Full | Full | Full | yours, at least Visual |
| Racing line | Full | Full | Braking only | Off | Off | yours |
| Braking assist | High | Low | Off | Off | Off | yours |
| Steering assist | High | Low | Off | Off | Off | yours |
| ABS | On | On | On | Off | Off | yours |
| Traction control | High | Low | Low | Low | Off | yours |
| Career race restarts | Yes | Yes | No | No | No | "Career restarts" |
| XP multiplier | ×0.8 | ×1 | ×1.25 | ×1.5 | ×2 | from the settings (0.6-2) |

Custom XP: rival level (0.8 / 1 / 1.25 / 1.5) + line off 0.15 (braking only 0.05) + ABS off 0.1 + TC off 0.1 (High -0.05)
- 0.05 per level of braking / steering assist. Changing any preset setting by hand turns the preset into Custom. Existing
players start on Custom (nothing changes for them). The multiplier applies to all race XP (`Progression.WithDifficulty`)
and the career's goal bonus (+50 XP per round goal).

## Goals
Round goals (two, frozen when the round is first shown; positions adapt to your last three results, never easier):

| Round | Goal 1 | Goal 2 |
|---|---|---|
| 1 Ise Bay | Score points (top 10) | Score N+ points with your team-mate |
| 2 Porto Reale | Qualify top 10 | Score points |
| 3 Vallès | Score N+ points with your team-mate | Top 8 |
| 4 Murtal | Finish higher than you start | Qualify top 10 |
| 5 Old Airfield | Top 8 | Score N+ points with your team-mate |
| 6 Ardennes | Finish higher than you start | Top 8 |
| 7 Danube Valley | Qualify top 8 | Finish higher than you start |
| 8 North Sea | Top 6 | Score N+ points with your team-mate |
| 9 Parco | Finish higher than you start | Qualify top 6 |
| 10 Hill Country | Win (in the title fight: ≤25 pts behind) or top 5 | Score N+ points with your team-mate |

Team goals (Adi, Dec 7: "both of us work on winning the championship"): your points plus your team-mate's in that race
reach N (`Career.GoalTeam`, n = N), N from where the team's driver pace puts it in the teams' table (P1-2: 25, P3-4: 12,
P5-6: 6, lower: 2). "Finish higher than you start" (`GoalGain`): finish ahead of your grid slot (a win always counts).
No goal names another team or driver (Adi, Dec 7: "let it be not about beating or hating another team"). Goals frozen
by older builds keep their text and rule (GoalAhead; GoalTeam with n = 0 = outscore team `who`).

Season goals: lift your team one place above where its pace puts it in the teams' table ("Keep {team} on top" when it is
already the strongest); top 3 = promotion (junior tiers) / win the world title (Premier); stand on a podium (junior) /
win a race (Premier).

## Story

**Cast.** *You* — a rookie from a harbour town. *Teo Varga* — your late mentor; twenty years ago he was one corner from
the world title when he and Viktor Raske touched, wheel to wheel in the rain (a racing accident, nobody's villain).
*Viktor Raske* — seven-time champion, Tavrin; he respected Teo and watches Teo's student with a mentor's eye. *Nico
Raske* — his son, Tavrin junior, a rookie like you and a friendly rival in the Rookie and Challenger tiers. *Mia Varga*
(10) — Teo's granddaughter, your biggest fan. *Lena Brandt* — your team principal; she builds the team one race at a time.

**Prologue** (plays after "Sign", for the team he chose; every card with the team's name is built from it).
0. {TEAM} · ROOKIE TIER — You signed for {team}. — New overalls, a box with your name on it, and one promise to keep. / Lena: "Welcome to {team}..." (below) /
   your team-mate (the team's other driver; the film: he walks out of the garage and shakes your hand): "Two cars, one team. Let's win this championship together." — Three seasons at {team}. He hands you his setup notes before you have even unpacked.
1. Twenty years ago, Teo Varga was one corner from the world title. — Rain, the title on the line, wheel to wheel with Viktor Raske. They touched. Teo hit the wall.
2. He never raced at the top again. — He came home, built a kart track by the harbour, and found a kid who always wanted one more lap. You.
3. LAST WINTER — "Bring it home, kid." — His old helmet is in your bag now, next to the {team} overalls. You promised.
4. RASKE — "Teo Varga. The bravest man I ever raced." — Seven titles, and he still talks about that wet afternoon. He wants to see what Teo's student can do.
5. ROOKIE TIER — Every champion starts somewhere. — Ten rounds in {team} colours, side by side with {team-mate}. The top three move up. Raske's son Nico is a rookie too. (Premier: One trophy: the one Teo never got to lift.)

**Welcome** (Lena's is card 0.5, right after the signing; Mia's is the last prologue card). Lena: "Welcome to {team}. We build this team one race at a time, and now you're part of it." (Season goal: grow together. Both cars in the points, every weekend we can.) Mia:
"Grandpa said you brake later than anyone. Prove it!!"

**Before each round** (chapter card with the red round number, one voice, the goals):
1. Ise Bay. Your first race. — Lena's orders: bring the car home. Mia has set three alarms. / Lena: "Clean race, clean car. The rest will come."
2. Porto Reale. No room for mistakes. — Teo won here once, in the rain. / Raske: "Porto Reale forgives nobody. Teo knew that. Be patient, and the walls stay away." (Nico: "Nice helmet. My dad has a photo of the man who wore it.")
3. Vallès. Nowhere to hide. — {team-mate} shares his notes: 'Turn three is where you win it.' / Mia: "Grandpa's café has your poster up now. The baker says it's crooked. It's not."
4. Murtal. A short lap, long straights. — The factory brought a new floor. Lena: 'Show them what it can do.' / Lena: "New parts, same plan: learn, improve, bring both cars home."
5. Old Airfield. Fast, cold, flat out. — The paddock has started to say your name the right way. / Raske: "Fast is a start. Fast every lap, that is a champion." (Nico: "Dad says rookies learn the hard way. We're both rookies. Race you clean on Sunday?")
6. Ardennes. Teo's favourite. — 'The dip before the climb is a question. Answer it flat.' / Teo (memory): "Flat through the dip and up the hill, kid. Your heart lifts before the car does."
7. Danube Valley. Tight, hot, relentless. — Saturday decides Sunday. / {team-mate}: "Saturday decides it here. I'll give you my tow in qualifying. Then we bring both cars home."
8. North Sea. Banked corners, orange smoke. — Mia's whole class is watching. / Mia: "I'm calling my school project 'The Promise'."
9. Parco. Nothing but speed. — Long straights, big slipstreams. Lena: 'Use every tow you can find. Brave, but clean.' / Raske: "Teo was fearless here. I hope he taught you that too." (Nico: "Parco is all slipstream. Want to trade tows in qualifying?")
10. Hill Country. The last round. — Whatever happens, finish it the way Teo taught you. (In the title fight: "Everything comes down to this. N points behind. Teo's helmet is in the garage.") / Mia: "Whatever happens, Grandpa would be proud. (But WIN.)"

**After each round**: the result card (P, points, championship position, goals MET / MISSED, +XP), then one voice: a win
-> Mia ("YOU WON!!! I screamed so loud the dog hid under the bed.") and, if you beat him, Raske; a podium -> Mia; beat
Raske -> Raske, with respect ("Well driven. Teo would have liked that pass." / Nico: "Good race! Next time I'll make you work harder."); points -> your team-mate when he
scored too ("Both cars in the points. That's how a team grows."), else Lena ("That's the drive we signed you for."); Raske won and you were out of the points -> Raske, with advice ("Points come with patience. They came slowly for me too." / Nico: "Tough day? Mine was last month. You'll bounce back."); otherwise
Lena ("Reset. Debrief at eight. We go again.") and then Mia ("Grandpa said the bad days are the ones that make
you.") or your team-mate ("Shake it off. We fix it tonight, together, and go again."); retired on Hard+ -> Lena ("A retirement hurts. We find out why, together, and come back stronger.").

**Season end.**
- Premier champion: WORLD CHAMPION — **Promise kept.** You cross the line, look up at the sky and say his name. / Raske,
  behind the podium: "He would have been proud. So am I." / Mia: "Grandpa's helmet is on the shelf next to your trophy." /
  You brought it home. Next season you race with number 1. Mia has already drawn it.
- Junior tier top 3: Promoted to Challenger ("Nico Raske moves up with you"; Nico: "See you in Challenger. Save me a spot
  next to you on the grid.") / Promoted to Premier ("The world title. Teo's dream." Raske: "Welcome to the top. Teo told
  me about you once, years ago.") + Mia.
- Every ending has your team-mate too: "We did it, partner. Your number 1, our team." / "Up we go, partner. Same garage,
  faster cars." / "Next year it's us. Both cars, all season."
- Otherwise: **The road continues.** Lena: "We learned more this year than in the last three. Next year, we use it." Mia: "Grandpa lost too,
  sometimes. He never stopped. Neither will you."

## Story films (StoryFilm.cs)
Settings > GAME "Story": **Film** (default) plays each run of story cards as short real-time 3D scenes (the circuit loaded behind the menu, the game's cars and People rigs; the card's lines as captions; tap = next scene, SKIP ends it), **Cards** = the text cards, **Off** = only the goals cards. Scenes: prologue crash in the rain (Teo and Raske wheel to wheel, they touch, slow motion, the wall), Teo at his car, the player at his car ("Bring it home, kid"), Raske at the Tavrin garage, Mia waving in the pit lane; per round Lena's briefing / debrief, Mia waving / cheering, Raske's garage or his car leaving, a Teo memory lap, a chapter crane over the team's box (the two drivers by their car), the season-end celebration; your team-mate (Dec 7): his handshake in the box, Lena briefing you both, his car leading yours out of the pits, his hand on your shoulder in the debrief and the celebration. The goals cards stay cards. Shots: `story=prologue&t=1,5,10` (DebugShots.cs).
