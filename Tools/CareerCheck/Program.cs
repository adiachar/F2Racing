// CareerCheck: the career's data and rules (Assets/Scripts/Career/CareerChapters.cs, CareerMode.cs), run by every build.
//   cd Tools/CareerCheck && dotnet run -c Release
// Fails on a chapter with an unknown track or rival, a repeated or badly written id, targets in the wrong order, a chapter
// without its rival race at the end, or stars, locks and saves that do not behave.
using System;
using System.Collections.Generic;
using System.Linq;
using FormulaSim;

// the game's saved values, in memory
public static class Prefs
{
    public static readonly Dictionary<string, string> Store = new Dictionary<string, string>();
    public static string GetString(string key, string d) => Store.TryGetValue(key, out var v) ? v : d;
    public static void SetString(string key, string v) => Store[key] = v;
    public static void Save() { }
}

static class Program
{
    static int bad, n;
    static void Ok(bool ok, string what) { n++; if (!ok) { bad++; Console.WriteLine("FAIL  " + what); } }
    static bool IdOk(string id) => !string.IsNullOrEmpty(id) && id.All(c => c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '-');

    static int Main()
    {
        Data(); Rules(); SaveKept();
        Console.WriteLine(bad == 0 ? $"CareerCheck: PASS ({n} checks)" : $"CareerCheck: {bad} of {n} FAILED");
        return bad == 0 ? 0 : 1;
    }

    static void Data()
    {
        var seasons = new HashSet<string>();
        foreach (var s in ChapterSeasons.All)
        {
            Ok(IdOk(s.id) && seasons.Add(s.id), "season id " + s.id);
            var chapters = new HashSet<string>();
            foreach (var c in s.chapters)
            {
                string at = s.id + "." + c.id;
                Ok(IdOk(c.id) && chapters.Add(c.id), "chapter id " + at);
                Ok(Circuits.ById(c.track) != null, at + ": no track " + c.track);
                Ok(DriverProfile.Grid.Any(d => d.name == c.rival), at + ": no driver " + c.rival);
                Ok(c.carClass >= 0 && c.carClass < CarConfig.ClassNames.Length, at + ": car class");
                Ok(c.events.Length >= 2 && c.events[c.events.Length - 1].IsRival && c.events.Count(e => e.IsRival) == 1, at + ": the rival race is the last event");
                Ok(c.StarsForRival <= c.MaxStars, at + ": the rival race can be opened");
                var ids = new HashSet<string>();
                foreach (var e in c.events)
                {
                    Ok(IdOk(e.id) && ids.Add(e.id), "event id " + at + "." + e.id);
                    Ok(e.IsRace ? e.laps > 0 && e.rivals > 0 : e.rivals == 0, at + "." + e.id + ": laps and rivals");
                    if (e.IsRival) { Ok(e.targets == null && e.rivals == 1, at + "." + e.id + ": one against one, no targets"); continue; }
                    Ok(e.targets != null && e.targets.Length == 3, at + "." + e.id + ": three targets");
                    for (int i = 1; i < e.targets.Length; i++) Ok(e.HighWins ? e.targets[i] > e.targets[i - 1] : e.targets[i] < e.targets[i - 1], at + "." + e.id + ": targets get harder");
                }
            }
        }
    }

    static CareerResult Play(int ev, double v, string why = null)
    {
        Ok(CareerMode.Start(0, ev), "event " + ev + " starts"); CareerMode.SessionBegins(false);
        return CareerMode.Finish(v, why);
    }

    static void Rules()
    {
        var ev = CareerMode.Events(0); int rival = ev.Length - 1;
        Ok(!CareerMode.Open(0, rival) && !CareerMode.Start(0, rival), "the rival race starts locked");
        Ok(CareerMode.Finish(1) == null, "no event running: nothing to finish");
        var r = Play(0, double.NaN, "Jump start"); Ok(r.stars == 0 && r.why == "Jump start" && !r.newBest && CareerMode.Best(0, 0) == null, "a jump start gives nothing");
        r = Play(0, 0.25); Ok(r.stars == 2 && r.newBest && r.xp == 120, "launch 0.25 = 2 stars");
        r = Play(0, 0.35); Ok(r.stars == 1 && !r.newBest && r.xp == 0 && CareerMode.Stars(0, 0) == 2, "a worse run keeps the best");
        r = Play(0, 0.20); Ok(r.stars == 3 && r.xp == 60, "on the target counts; only the new star pays");
        r = Play(1, 10.01); Ok(r.stars == 0 && r.newBest, "corner over the target");
        r = Play(1, 9.6); Ok(r.stars == 2 && !r.rivalOpened, "corner 9.6");
        r = Play(2, 2); Ok(r.stars == 2 && r.rivalOpened && CareerMode.Open(0, rival), "7 stars open the rival race");
        r = Play(3, 4); Ok(r.stars == 2 && r.value == "P4", "sprint P4");
        CareerMode.Start(0, 0); CareerMode.SessionBegins(true); Ok(CareerMode.Now == null, "an online race is no career event");
        CareerMode.SessionBegins(false); Ok(CareerMode.Now == null, "nor is the session after it");
        r = Play(rival, 2); Ok(!r.won && !CareerMode.Won(0), "losing to the rival");
        r = Play(rival, 1); Ok(r.won && r.chapterWon && r.xp == 250 && CareerMode.Won(0), "beating the rival wins the chapter");
        r = Play(rival, 1); Ok(r.won && !r.chapterWon && r.xp == 0, "and only once");
        CareerMode.Load();
        Ok(CareerMode.ChapterStars(0) == 9 && CareerMode.Won(0) && CareerMode.Best(0, 0) == "0.200", "all of it is in the save");
        Ok(string.Join(" ", CareerMode.Targets(0, 0)) == "0.40 0.30 0.20", "targets as text");
    }

    // an entry of an event this build does not have, and a broken one, are written back as they were
    static void SaveKept()
    {
        Prefs.Store["careerStars"] = "s2.later.x=3:1.5;broken;s1.parkside.launch=2:0.25;";
        CareerMode.Load();
        Ok(CareerMode.Stars(0, 0) == 2, "a good entry beside a broken one");
        Play(0, 0.19);
        string s = Prefs.Store["careerStars"];
        Ok(s.Contains("s2.later.x=3:1.5;") && s.Contains("broken;") && s.Contains("s1.parkside.launch=3:0.19;"), "unknown entries kept: " + s);
        CareerMode.ResetAll(); Ok(CareerMode.ChapterStars(0) == 0 && Prefs.Store["careerStars"] == "", "reset");
    }
}
