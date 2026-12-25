// CareerChapters.cs — the career as data: seasons, their chapters, their events. Rules and progress: CareerMode.cs; how an
// event is run on the track: CareerSession.cs (part of GameManager); the screens: UI.
//  * A new event in a chapter = one line. A new chapter = one entry in its season. A new season = one more entry in Seasons.
//  * Ids (season, chapter, event) are in the players' saves (Prefs "careerStars"): never rename one after release. The order
//    here is only the order played, so an event or a chapter may be put in anywhere.
//  * Targets are in the order one, two, three stars. Tools/CareerCheck fails on a wrong track, rival, id or target order.
// Pure C# (no UnityEngine): Tools/CareerCheck runs the same code.

public enum CareerKind { Launch, Corner, CleanLaps, Sprint, Rival }

public sealed class CareerEvent
{
    public readonly string id; public readonly CareerKind kind;
    public readonly double[] targets;     // one, two, three stars; null: the rival race (won or not)
    public readonly int laps, rivals;     // the session: race laps and the other cars (0 rivals: alone on the track)
    public readonly double at;            // Corner: where its apex is, m from the line

    public CareerEvent(string id, CareerKind kind, double[] targets, int laps, int rivals = 0, double at = 0)
    { this.id = id; this.kind = kind; this.targets = targets; this.laps = laps; this.rivals = rivals; this.at = at; }

    public bool IsRival => kind == CareerKind.Rival;
    public bool IsRace => kind == CareerKind.Sprint || kind == CareerKind.Rival;   // the other kinds: a task, alone, no menus' race rules
    public bool HighWins => kind == CareerKind.CleanLaps;                          // more is better; else less is

    public string Title => kind switch
    {
        CareerKind.Launch => "Perfect launch", CareerKind.Corner => "Corner master", CareerKind.CleanLaps => "Clean laps",
        CareerKind.Sprint => "Sprint race", _ => "Rival race",
    };
    // what the targets count
    public string Unit => kind switch
    {
        CareerKind.Launch => "s lost to a perfect start", CareerKind.Corner => "seconds", CareerKind.CleanLaps => "clean laps in a row", _ => "finish",
    };
    public string Text(double v) => kind switch
    {
        CareerKind.Launch => v.ToString("0.00", Inv), CareerKind.Corner => v.ToString("0.0", Inv), CareerKind.CleanLaps => ((int)v).ToString(Inv), _ => "P" + (int)v,
    };
    // a result, one digit finer than the target where that decides (9.24 s against a target of 9.2)
    public string ResultText(double v) => kind == CareerKind.Launch ? v.ToString("0.000", Inv) : kind == CareerKind.Corner ? v.ToString("0.00", Inv) : Text(v);

    static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;
}

public sealed class CareerChapter
{
    public readonly string id, track, rival;   // track: a circuit id (Circuits.ById); rival: a surname of DriverProfile.Grid
    public readonly int carClass;              // CarConfig.ForClass: 0 Premier, 1 Challenger, 2 Rookie
    public readonly CareerEvent[] events;      // the last one is the rival race

    public CareerChapter(string id, string track, string rival, int carClass, params CareerEvent[] events)
    { this.id = id; this.track = track; this.rival = rival; this.carClass = carClass; this.events = events; }

    public int MaxStars => (events.Length - 1) * 3;
    public int StarsForRival => (MaxStars * 55 + 99) / 100;    // a little over half of them, rounded up (7 of 12)
}

public sealed class ChapterSeason
{
    public readonly string id; public readonly CareerChapter[] chapters;
    public ChapterSeason(string id, params CareerChapter[] chapters) { this.id = id; this.chapters = chapters; }
}

public static class ChapterSeasons
{
    const int Rookie = 2;

    public static readonly ChapterSeason[] All =
    {
        new ChapterSeason("s1",
            new CareerChapter("parkside", "parkside", "Bergstrom", Rookie,
                new CareerEvent("launch", CareerKind.Launch, new[] { 0.40, 0.30, 0.20 }, laps: 1),
                // the last corner: the racing line takes 8.9 s in a Rookie car from 330 m before it to 60 m past it
                new CareerEvent("corner", CareerKind.Corner, new[] { 10.0, 9.6, 9.2 }, laps: 0, at: 4473),
                new CareerEvent("clean", CareerKind.CleanLaps, new[] { 1.0, 2, 3 }, laps: 0),
                new CareerEvent("sprint", CareerKind.Sprint, new[] { 10.0, 5, 3 }, laps: 3, rivals: 15),
                new CareerEvent("rival", CareerKind.Rival, null, laps: 3, rivals: 1))),
    };
}
