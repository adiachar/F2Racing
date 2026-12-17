// Story.cs — the career's story: short full-screen cards between rounds (SeasonUI.DrawCard draws them, Paper style).
//  The promise: Teo Varga, your late mentor, lost the world title twenty years ago in the rain, when he and Viktor Raske
//  touched wheel to wheel in the last corner that mattered: a racing accident, nobody's villain. He went home, built a
//  kart track and taught you. Last winter, from a hospital bed: "Bring it home, kid." You promised.
//  Adi (Dec 7): "let it be not about beating or hating another team". So the story is about Teo's promise, your team,
//  Mia, and earning respect: no team to beat, no taunts. Viktor Raske (seven-time champion, Tavrin, Livery.Teams[0])
//  respected Teo and watches his student with a mentor's eye; his son Nico (the junior tiers) is a rookie like you and a
//  friendly rival. Mia Varga (10), Teo's granddaughter, sends you messages. Lena Brandt is your team principal: she
//  builds the team one race at a time. Your team-mate (Career.TeammateId) is your partner, not your rival (Adi: "both of
//  us work on winning the championship"): he welcomes you, shares his notes and his tow, celebrates and picks you up.
//  Beats: the prologue and the contract, a chapter card + one voice + the weekend's goals before every round, the result
//  with the goals ticked + a reaction after it, and the season's end (promoted / "The road continues" / "Promise kept").
//  Docs/CAREER.md has the whole script. Cards are built once per event (never per frame).
//  Each card also names a short 3D scene (StoryCard.scene, StoryFilm.cs): with Settings > GAME "Story" = Film the
//  career page plays a run of such cards as one real-time film (the game's own circuit, cars and people) with the
//  card's lines as captions; the goals cards stay cards. 0 = no scene (always a card).
using System.Collections.Generic;

public sealed class StoryCard
{
    public const int Chapter = 0, Message = 1, Quote = 2, Goals = 3, Memory = 4;
    public const int Nobody = 0, Teo = 1, Mia = 2, Boss = 3, Viktor = 4, Nico = 5, Mate = 6;
    // the 3D scene the film shows for this card (StoryFilm.cs); SNone = a card only (the goals)
    public const int SNone = 0, SCrash = 1, SAftermath = 2, SHelmet = 3, SRival = 4, SPitLane = 5, SBriefing = 6, SMia = 7, SMiaCheer = 8,
                     SEstablish = 9, SRivalLeaves = 10, SMemory = 11, SDebrief = 12, SCelebrate = 13, SMate = 14, SCount = 15;
    public int kind, who, scene;
    public string kicker, title, body, figure, footer;
    public CareerGoal[] goals;   // Goals cards
    public bool judged;          // Goals: show met / missed
}

public static class Story
{
    public const string BossName = "Lena Brandt", MiaName = "Mia Varga", TeoName = "Teo Varga";
    static readonly string[] Figures = { "01", "02", "03", "04", "05", "06", "07", "08", "09", "10" };

    static StoryCard C(string kicker, string title, string body, string figure = null) => new StoryCard { kind = StoryCard.Chapter, kicker = kicker, title = title, body = body, figure = figure, scene = StoryCard.SEstablish };
    static StoryCard Msg(int who, string title, string body = null)
    {
        string k = who == StoryCard.Mia ? "Message  ·  " + MiaName + ", 10" : "Message  ·  " + BossName + ", team principal";
        return new StoryCard { kind = StoryCard.Message, who = who, kicker = k, title = Q(title), body = body, scene = who == StoryCard.Mia ? StoryCard.SMia : StoryCard.SBriefing };
    }
    static StoryCard Rival(string title, string body = null, string kicker = null)
    {
        bool v = Season.Viktor;
        return new StoryCard { kind = StoryCard.Quote, who = v ? StoryCard.Viktor : StoryCard.Nico, title = Q(title), body = body, scene = StoryCard.SRival,
                               kicker = kicker ?? (v ? "Viktor Raske  ·  seven-time champion" : "Nico Raske  ·  " + Livery.Teams[0].name + " junior") };
    }
    // the team-mate speaks: his handshake in the box (SMate)
    static StoryCard MateSays(string title, string body = null) => new StoryCard { kind = StoryCard.Quote, who = StoryCard.Mate, title = Q(Fill(title)), body = body != null ? Fill(body) : null, scene = StoryCard.SMate, kicker = MateFull + "  ·  your team-mate" };
    static StoryCard Memory(string kicker, string title, string body) => new StoryCard { kind = StoryCard.Memory, who = StoryCard.Teo, kicker = kicker, title = title, body = body, scene = StoryCard.SMemory };
    static StoryCard S(StoryCard c, int scene) { c.scene = scene; return c; } // a card with another scene than its kind's
    static string Q(string s) => "“" + s + "”";
    static string Pick(string[] a, int k) => a[((k % a.Length) + a.Length) % a.Length];

    static string TeamName => Season.Data != null ? Season.Teams[Season.Data.team] : "";
    static string MateFull => Career.TeammateId() > 0 ? Season.Name(Career.TeammateId()) : "Your team-mate";
    static string Mate => Career.TeammateId() > 0 ? Career.MateName : "your team-mate";
    static string Fill(string s) => s.Replace("{RF}", Season.RivalFull).Replace("{RS}", Season.RivalShort).Replace("{T}", TeamName).Replace("{M}", Mate);

    // ------------------------------------------------------------ the start
    // The career's story starts at the signing (SeasonUI: the contract is picked first, Season.New(team) has set PlayerSuit): the
    // team's box and the team's colours on the player, Lena's welcome, then why he is here (Teo, Viktor), his first lap out of
    // the box and Mia. "Prologue" on the full tables page plays it again.
    public static List<StoryCard> Prologue()
    {
        var w = Welcome();
        bool prem = Season.Active && Season.Viktor;
        string tier = Season.TierNames[Season.Active ? Season.Tier : 0];
        return new List<StoryCard>
        {
            S(C(TeamName + "  ·  " + tier + " tier", "You signed for " + TeamName + ".", "New overalls, a box with your name on it, and one promise to keep."), StoryCard.SEstablish),
            w[0],
            MateSays("Two cars, one team. Let's win this championship together.", "Three seasons at {T}. He hands you his setup notes before you have even unpacked."),
            S(C("Why you are here", "Twenty years ago, Teo Varga was one corner from the world title.", "Rain, the title on the line, wheel to wheel with Viktor Raske. They touched. Teo hit the wall."), StoryCard.SCrash),
            S(Memory(TeoName + "  ·  your mentor", "He never raced at the top again.", "He came home, built a kart track by the harbour, and found a kid who always wanted one more lap. You."), StoryCard.SAftermath),
            S(Memory("Last winter", Q("Bring it home, kid."), "His old helmet is in your bag now, next to the " + TeamName + " overalls. You promised."), StoryCard.SHelmet),
            new StoryCard { kind = StoryCard.Quote, who = StoryCard.Viktor, kicker = "Viktor Raske  ·  seven-time champion", title = Q("Teo Varga. The bravest man I ever raced."), body = "Seven titles, and he still talks about that wet afternoon. He wants to see what Teo's student can do.", scene = StoryCard.SRival },
            S(prem
                ? C("Premier class", "The world title starts here.", "Ten rounds in " + TeamName + " colours, side by side with " + Mate + ". One trophy: the one Teo never got to lift.")
                : C("Rookie tier", "Every champion starts somewhere.", "Ten rounds in " + TeamName + " colours, side by side with " + Mate + ". The top three move up. Raske's son Nico is a rookie too."), StoryCard.SPitLane),
            w[1],
        };
    }
    // Lena's welcome and Mia's first message (inside Prologue)
    public static List<StoryCard> Welcome()
    {
        return new List<StoryCard>
        {
            Msg(StoryCard.Boss, "Welcome to " + TeamName + ". We build this team one race at a time, and now you're part of it.", "Season goal: grow together. Both cars in the points, every weekend we can."),
            Msg(StoryCard.Mia, "Grandpa said you brake later than anyone. Prove it!!", "Teo's granddaughter. She has never missed one of your races."),
        };
    }
    // the first card of a new season (season 2 on)
    public static StoryCard SeasonStart()
    {
        var d = Season.Data;
        string tier = Season.TierNames[Season.Tier];
        var last = Season.LastSeason;
        string title = last != null && last.promoted ? (Season.Viktor ? "The Premier class." : tier + " tier.")
                     : last != null && last.champion && Season.Viktor ? "Number one on the nose." : "Back to work.";
        string body = Season.Viktor && last != null && last.promoted ? "The world title. The class Teo raced in. The best drivers in the world, and now you."
                    : "New season, same promise: you and " + Mate + ", both cars in the points, " + TeamName + " higher up the table.";
        return C("Season " + d.seasonNo + "  ·  " + tier + " tier", title, body);
    }

    // ------------------------------------------------------------ before a round
    static readonly string[] RoundTitle =
    {
        "Ise Bay. Your first race.", "Porto Reale. No room for mistakes.", "Vallès. Nowhere to hide.", "Murtal. A short lap, long straights.",
        "Old Airfield. Fast, cold, flat out.", "Ardennes. Teo's favourite.", "Danube Valley. Tight, hot, relentless.", "North Sea. Banked corners, orange smoke.",
        "Parco. Nothing but speed.", "Hill Country. The last round.",
    };
    static readonly string[] RoundBody =
    {
        "Lena's orders: bring the car home. Mia has set three alarms for the start.",
        "Qualifying is the race here. Teo won in these streets once, in the rain.",
        "Every team knows this lap by heart. {M} shares his notes: ‘Turn three is where you win it.’",
        "The factory brought a new floor. Lena: ‘Show them what it can do.’",
        "Halfway. The paddock has started to say your name the right way.",
        "‘The dip before the climb is a question,’ he used to say. ‘Answer it flat.’",
        "Nowhere to pass. Saturday decides Sunday.",
        "Mia's whole class is watching on the big screen at school.",
        "Long straights, big slipstreams. Lena: ‘Use every tow you can find. Brave, but clean.’",
        "The last round. Whatever happens, finish it the way Teo taught you.",
    };

    public static List<StoryCard> PreRound()
    {
        var d = Season.Data; int r = d.round; var l = new List<StoryCard>();
        if (r == 0 && d.seasonNo > 1) l.Add(SeasonStart());
        string kicker = "Round " + (r + 1) + " of " + Season.Rounds + "  ·  " + Season.GpNames[r] + "  ·  " + Season.TierNames[Season.Tier] + " tier";
        string title = RoundTitle[r], body = Fill(RoundBody[r]);
        if (r == 0 && d.seasonNo > 1) { title = "Ise Bay. A new season starts here."; body = "Lena's orders: start the way you mean to finish."; }
        if (r == Season.Rounds - 1 && Career.TitleFight())
        {
            var st = Season.Standings(); int gap = d.points[st[0]] - d.points[0];
            title = "Hill Country. Everything comes down to this.";
            body = gap <= 0 ? "You lead the championship. One race. Teo's helmet is in the garage." : gap + " points behind. One race. Teo's helmet is in the garage.";
        }
        l.Add(C(kicker, title, body, Figures[r]));
        bool v = Season.Viktor;
        switch (r)
        {
            case 0: l.Add(Msg(StoryCard.Boss, "Clean race, clean car. The rest will come.")); break;
            case 1: l.Add(Rival(v ? "Porto Reale forgives nobody. Teo knew that. Be patient, and the walls stay away." : "Nice helmet. My dad has a photo of the man who wore it.")); break;
            case 2: l.Add(Msg(StoryCard.Mia, "Grandpa's café has your poster up now. The baker says it's crooked. It's not.")); break;
            case 3: l.Add(Msg(StoryCard.Boss, "New parts, same plan: learn, improve, bring both cars home.")); break;
            case 4: l.Add(Rival(v ? "Fast is a start. Fast every lap, that is a champion." : "Dad says rookies learn the hard way. We're both rookies. Race you clean on Sunday?")); break;
            case 5: l.Add(Memory("A memory", Q("Flat through the dip and up the hill, kid. Your heart lifts before the car does."), "Teo, the first time he showed you an onboard lap of the Ardennes.")); break;
            case 6: l.Add(MateSays("Saturday decides it here. I'll give you my tow in qualifying. Then we bring both cars home.")); break;
            case 7: l.Add(Msg(StoryCard.Mia, "My teacher said I can do my project on you. I'm calling it ‘The Promise’.")); break;
            case 8: l.Add(Rival(v ? "Teo was fearless here. I hope he taught you that too." : "Parco is all slipstream. Want to trade tows in qualifying?")); break;
            default: l.Add(Msg(StoryCard.Mia, "Whatever happens, Grandpa would be proud. (But WIN.)")); break;
        }
        if (d.goalsFor != r) Career.FreezeGoals();
        l.Add(new StoryCard { kind = StoryCard.Goals, kicker = "This weekend  ·  " + Season.GpNames[r], title = "Your goals", goals = d.goals.ToArray(), footer = "+" + Season.XpPerGoal + " XP each" });
        return l;
    }

    // ------------------------------------------------------------ after a round
    static readonly string[] MiaWin = { "YOU WON!!! I screamed so loud the dog hid under the bed.", "Grandpa always said you'd do it. I didn't cry. (I cried.)", "The whole café stood on the chairs. Mum says that's not allowed. Nobody listened." };
    static readonly string[] MiaPodium = { "YOU WERE ON THE BIG SCREEN!! Everyone at the café cheered.", "A podium!! I put a gold sticker on the calendar. Grandpa would've put two.", "Mum let me stay up for the podium. Worth it." };
    // the Raskes after you finish ahead of them: respect, never a grudge
    static readonly string[] ViktorBeaten = { "Well driven. Teo would have liked that pass.", "Clean and fast. You earned that one.", "I remember my first race ahead of a champion. Enjoy it." };
    static readonly string[] NicoBeaten = { "Good race! Next time I'll make you work harder.", "You were quicker today. I'm taking notes.", "Clean fight. Same again next round?" };
    static readonly string[] MateGood = { "Both cars in the points. That's how a team grows.", "Good points, partner. Next time we both go higher.", "Double points for {T}. Lena is almost smiling." };
    static readonly string[] MateBad = { "Shake it off. We fix it tonight, together, and go again.", "One bad Sunday. The championship is long, and we're in it together.", "My car was a handful too. We find the answer as a team." };
    static readonly string[] BossGood = { "That's the drive we signed you for.", "Points on the board. The factory is buzzing.", "Solid. Now let's find another tenth." };
    static readonly string[] BossBad = { "Reset. Debrief at eight. We go again.", "Bad days teach the most. Learn fast.", "Not our weekend. The next one is." };
    // a Raske won and your day was hard: a word of advice / encouragement
    static readonly string[] ViktorTaunt = { "Points come with patience. They came slowly for me too.", "Teo had days like this. He always came back faster.", "Watch the leaders' lines. Then find your own." };
    static readonly string[] NicoTaunt = { "Tough day? Mine was last month. You'll bounce back.", "Dad says keep going. So do I.", "See you at the next one. Bring your best." };

    // the round just recorded (index ri in the results)
    public static List<StoryCard> PostRound(int ri)
    {
        var d = Season.Data; var res = d.results[ri]; var l = new List<StoryCard>();
        int me = Season.FinishOf(ri), him = Season.FinishOf(ri, Season.RivalId), mate = Career.TeammateId() > 0 ? Season.FinishOf(ri, Career.TeammateId()) : 0;
        bool v = Season.Viktor, beat = !res.dnf && me > 0 && (him <= 0 || me < him);
        // the result and the goals, ticked
        var goals = new CareerGoal[res.goalCount];
        if (ri == d.results.Count - 1 && d.goals.Count == res.goalCount) for (int i = 0; i < goals.Length; i++) goals[i] = d.goals[i];
        int met = 0; for (int i = 0; i < 32 && i < res.goalCount; i++) if ((res.goals & (1 << i)) != 0) met++;
        string pts = me > 0 && me <= Season.Points.Length && !res.dnf ? "+" + Season.Points[me - 1] + " pts" : "No points";
        int xp = ri == d.results.Count - 1 && Season.LastOutcome.goalCount == res.goalCount ? Season.LastOutcome.bonusXp : UnityEngine.Mathf.RoundToInt(met * Season.XpPerGoal * MenuProfile.XpMult);
        l.Add(new StoryCard
        {
            kind = StoryCard.Goals, judged = true, goals = goals,
            kicker = "Round " + (ri + 1) + "  ·  " + Season.GpNames[ri] + "  ·  result",
            figure = res.dnf ? "DNF" : "P" + me,
            title = pts + "  ·  championship P" + Season.Rank(0),
            footer = met > 0 ? met + " of " + res.goalCount + " goals  ·  +" + xp + " XP" : "No goals met",
        });
        // one voice (two after a big day)
        if (res.dnf) l.Add(S(Msg(StoryCard.Boss, "A retirement hurts. We find out why, together, and come back stronger.", "Retired  ·  no points."), StoryCard.SDebrief));
        else if (me == 1) { l.Add(S(Msg(StoryCard.Mia, Pick(MiaWin, ri)), StoryCard.SMiaCheer)); if (beat) l.Add(Rival(Pick(v ? ViktorBeaten : NicoBeaten, ri))); }
        else if (me <= 3) l.Add(S(Msg(StoryCard.Mia, Pick(MiaPodium, ri)), StoryCard.SMiaCheer));
        else if (beat) l.Add(Rival(Pick(v ? ViktorBeaten : NicoBeaten, ri)));
        else if (me <= 10) l.Add(mate > 0 && mate <= 10 ? MateSays(Pick(MateGood, ri)) : Msg(StoryCard.Boss, Pick(BossGood, ri)));
        else if (him == 1) l.Add(S(Rival(Pick(v ? ViktorTaunt : NicoTaunt, ri)), StoryCard.SRivalLeaves));
        else { l.Add(S(Msg(StoryCard.Boss, Pick(BossBad, ri)), StoryCard.SDebrief)); l.Add(ri % 2 == 0 ? Msg(StoryCard.Mia, "Grandpa said the bad days are the ones that make you. Next one's yours.") : MateSays(Pick(MateBad, ri))); }
        return l;
    }

    // ------------------------------------------------------------ the season's end
    public static List<StoryCard> SeasonEnd()
    {
        var d = Season.Data; var l = new List<StoryCard>();
        int rank = Season.Rank(0);
        string kicker = "Season " + d.seasonNo + "  ·  " + Season.TierNames[Season.Tier] + " tier  ·  final standings";
        if (Season.Viktor && rank == 1)
        {
            bool again = Season.Titles > 0;
            l.Add(S(C(again ? "World champion again" : "World champion", "Promise kept.", "You cross the line, look up at the sky and say his name.", "1"), StoryCard.SCelebrate));
            l.Add(new StoryCard { kind = StoryCard.Quote, who = StoryCard.Viktor, kicker = "Viktor Raske  ·  behind the podium", title = Q("He would have been proud. So am I."), body = "He shakes your hand and holds it a moment longer.", scene = StoryCard.SRival });
            l.Add(MateSays("We did it, partner. Your number 1, our team."));
            l.Add(S(Msg(StoryCard.Mia, "Grandpa's helmet is on the shelf next to your trophy. Mum says it can stay there forever."), StoryCard.SMiaCheer));
            l.Add(S(C(again ? "The crown, kept" : "The end of the beginning", again ? "Still number one." : "You brought it home.", "Next season you race with number 1 on the car. Mia has already drawn it."), StoryCard.SCelebrate));
        }
        else if (!Season.Viktor && rank <= Season.PromoteTop)
        {
            bool toPremier = Season.Tier + 1 >= Season.TierPremier;
            l.Add(S(C(kicker, toPremier ? "Promoted to Premier." : "Promoted to Challenger.", toPremier ? "The top class. The world title. Teo's dream." : "Faster cars, bigger crowds. Nico Raske moves up with you.", "P" + rank), StoryCard.SCelebrate));
            if (toPremier) l.Add(new StoryCard { kind = StoryCard.Quote, who = StoryCard.Viktor, kicker = "Viktor Raske  ·  seven-time champion", title = Q("Welcome to the top. Teo told me about you once, years ago."), scene = StoryCard.SRival });
            else l.Add(Rival("See you in Challenger. Save me a spot next to you on the grid."));
            l.Add(MateSays(toPremier ? "The Premier class. Same garage, faster cars, and we go for it together." : "Up we go, partner. Same garage, faster cars."));
            l.Add(S(Msg(StoryCard.Mia, toPremier ? "PREMIER!!! I told everyone at school. Twice." : "Challenger!! That sounds like a superhero. You're a superhero."), StoryCard.SMiaCheer));
        }
        else
        {
            l.Add(S(C(kicker, "The road continues.", "Lena: ‘I’ve put both your fastest laps side by side. Come see where we can gain.’", "P" + rank), StoryCard.SDebrief));
            l.Add(MateSays("First morning back, follow me. Second run, we swap."));
            l.Add(Msg(StoryCard.Mia, "Your poster’s still up. I even straightened it. A little."));
        }
        return l;
    }
}
