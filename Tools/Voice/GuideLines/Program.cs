using FormulaSim;
using System.Text;
using System.Text.Json;
// Narration lines for the track guide (Adi, Dec 17: a woman's voice explaining each track and turn), built from the
// game's own guide data so every number said matches what the page shows.
static string Side(int s) => s > 0 ? "left" : s < 0 ? "right" : "middle";
static string Dir(int d) => d > 0 ? "left" : "right";
var all = new List<object>();
foreach (var def in Circuits.All)
{
    var t = def.Build();
    var cc = CarConfig.ForClass(0); cc.clA *= 0.36; cc.clAX *= 0.36;
    var line = RacingLine.Compute(t, cc);
    var g = TrackGuide.Build(t, line, cc);
    var lines = new List<string[]>();
    // the lap
    int big = -1; double drop = 0;
    for (int k = 0; k < g.turns.Length; k++) { double d = g.turns[k].vIn - g.turns[k].vApex; if (d > drop) { drop = d; big = k; } }
    double km = g.length / 1000.0;
    string kmS = km.ToString("0.0");
    string style = def.style == CircuitStyle.Street ? "A street circuit, with the walls right at the edge of the road, so there is little room for a mistake."
        : def.style == CircuitStyle.Test ? "The test circuit: a good place to learn the car."
        : "A permanent circuit, with run-off at most corners.";
    var sb = new StringBuilder();
    sb.Append($"{def.name}. {kmS} kilometres, {g.turns.Length} turns. {style}");
    if (big >= 0) sb.Append($" The biggest stop of the lap is turn {big + 1}. Tap any turn to see how to drive it.");
    lines.Add(new[] { "lap", sb.ToString() });
    for (int k = 0; k < g.turns.Length; k++)
    {
        var T = g.turns[k]; var s = new StringBuilder();
        string kind = T.kind switch { 0 => "hairpin", 1 => "slow corner", 2 => "medium-speed corner", 3 => "fast corner", _ => "kink" };
        s.Append($"Turn {k + 1}. A {Dir(T.dir)}-hand {kind}{(k > 0 && g.turns[k - 1].chicane ? $", straight out of turn {k}" : "")}{(T.chicane ? $", flicking straight into turn {k + 2}" : "")}. ");
        if (T.kind == 4 && T.brake == 0) s.Append("Flat out: a small, smooth input, and keep the car settled. ");
        else
        {
            s.Append(T.brake switch
            {
                4 => "Brake hard, in a straight line. ",
                3 => "A firm stop on the brakes. ",
                2 => "A short press of the brake. ",
                1 => "Just a lift off the throttle, no brake. ",
                _ => "Flat out, if the car is settled. ",
            });
            if (T.sideIn != 0 && T.sideApex != 0)
                s.Append($"Come in from the {Side(T.sideIn)}, touch the apex on the {Side(T.sideApex)}{(T.sideOut != 0 && T.sideOut != T.sideApex ? $", and let it run out to the {Side(T.sideOut)}" : "")}. ");
            else if (T.sideApex != 0) s.Append($"Apex on the {Side(T.sideApex)}. ");
        }
        if (T.straightAfter > 650) s.Append("A long straight follows, so the exit matters most: get on the power early.");
        else if (T.chicane && !(k > 0 && g.turns[k - 1].chicane)) s.Append("Take the straightest line through the sequence and use the kerbs.");
        else if (T.grade < -0.03 && T.brake >= 2) s.Append("You brake downhill here, so the car is light: brake a touch earlier.");
        else if (T.crest < -0.002) s.Append("The car goes light over the crest at the apex: wait for it to land before full throttle.");
        lines.Add(new[] { "t" + (k + 1), s.ToString().Trim() });
    }
    all.Add(new { id = def.id, name = def.name, lines });
}
File.WriteAllText(args.Length > 0 ? args[0] : "narration.json", JsonSerializer.Serialize(all, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine("ok");
