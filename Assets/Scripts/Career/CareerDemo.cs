// CareerDemo.cs — the start of a career task, shown before the player drives (Adi, Dec 26: "We need to show what is to be
// done before throwing into race. I think the AI should take the control first before letting us control the car with
// the timer."). What the screens read; the driving itself is CareerSession.cs (CareerDemoRun), which is the only writer.
//  * Watch: the autopilot drives the player's own car through the task once (a launch to 100 km/h, the corner, the first
//    corner inside the white lines). A tap skips it. Only until the event has a star, and once per run of the game.
//  * Count: 3, 2, 1 with the autopilot still driving (corner, clean laps); the launch has its own lights instead.
//  * Go: the player drives; the phase stays for GoShow seconds so that a GO can be drawn.
// Nothing here runs by itself: plain values of one object (CareerDemo.Now), written by the task's own coroutine, which only a career task starts.
// No UnityEngine here.

public sealed class CareerDemo
{
    public static readonly CareerDemo Now = new CareerDemo();   // the one of the running task (the structure rules: no changeable public statics)

    public const int None = 0, Watch = 1, Count = 2, Go = 3;
    public const double CountS = 3.0, GoShow = 0.9;
    public const double PlacePace = 0.97;   // the car is put on the racing line at this share of its speed

    public int Phase { get; internal set; }
    public CareerKind Kind { get; internal set; }
    public float T { get; internal set; }        // 0..1 inside the phase (Watch: its progress; Count: over the three seconds; Go: over GoShow)
    public int Number { get; internal set; }     // Count: 3, 2, 1
    public float Frac { get; internal set; }     // Count: 0..1 inside the second of Number
    public double Value { get; internal set; }   // Watch: the demo's live number (s since lights out, s into the corner); NaN none
    public double Target { get; internal set; }  // the three-star target, NaN none

    public bool Driving => Phase == Watch || Phase == Count;   // the autopilot has the car
    // the corner and the laps are driven by a rival's driver (FormulaSim.AiDriver, as fast as the hardest level) in a car of
    // its own, shown in place of the player's; `own` is the player's car, which comes back at GO
    internal FormulaSim.AiDriver driver; internal FormulaSim.FormulaCar own;

    // a tap during Watch: on to the count
    public void Skip() { if (Phase == Watch) skip = true; }
    internal bool TakeSkip() { bool s = skip; skip = false; return s; }
    bool skip;
    internal int lineWas = -1;                   // his racing line setting while Watch shows the line (-1: not changed)

    // the demo is shown for this event: it has no star yet and was not shown since the game started
    internal bool Wanted(CareerEvent e, int stars) => stars == 0 && !ReferenceEquals(shown, e);
    internal void Shown(CareerEvent e) { shown = e; }
    CareerEvent shown;

    internal void Begin(CareerEvent e, int phase)
    {
        Kind = e.kind; Phase = phase; T = 0; Number = 3; Frac = 0; Value = double.NaN; skip = false;
        Target = e.targets != null && e.targets.Length > 0 ? e.targets[e.targets.Length - 1] : double.NaN;
    }
    internal void End() { Phase = None; T = 0; skip = false; }
}
