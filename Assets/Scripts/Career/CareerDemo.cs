// CareerDemo.cs — the start of a career task: the count before the player drives, and the pauses that show him what to do
// (Adi, Dec 26: "right before some action, we'll show how to do it, like an UI animation ... the game pauses and the UI
// tells what to do next. When he really does that, the animation goes and the user takes the control"; only for the first
// two events of chapter 1; the AI driving the whole task first was "too much time"). What the screens read; the game side
// is CareerSession.cs, the only writer.
//  * Count: 3, 2, 1 while a driver brings the car to where he takes over (corner, clean laps); the launch has its lights.
//  * Go: the player drives; the phase stays for GoShow seconds so that a GO can be drawn.
//  * Hold: the game stands still right before an action (Step) until he does it. Only where CareerSession's Guided says
//    so, on the first start of the event while it has no star.
// Nothing here runs by itself: plain values of one object (CareerDemo.Now), written by the task's own coroutine, which
// only a career task starts. No UnityEngine here.

public sealed class CareerDemo
{
    public static readonly CareerDemo Now = new CareerDemo();   // the one of the running task (the structure rules: no changeable public statics)

    public const int None = 0, Watch = 1, Count = 2, Go = 3, Hold = 4;   // (Watch: no longer used)
    public const int Revs = 1, Floor = 2, Brake = 3, Turn = 4, Gas = 5;  // Step: hold the revs in the band (first red light), full gas (lights out), brake, turn in, gas (the apex)
    public const double CountS = 3.0, GoShow = 0.9;
    public const double PlacePace = 0.97;   // the car is put on the racing line at this share of its speed

    public int Phase { get; internal set; }
    public CareerKind Kind { get; internal set; }
    public float T { get; internal set; }        // 0..1 inside the phase (Count: over the three seconds; Go: over GoShow)
    public int Number { get; internal set; }     // Count: 3, 2, 1
    public float Frac { get; internal set; }     // Count: 0..1 inside the second of Number
    public int Step { get; internal set; }       // Hold: what he has to do (Revs .. Gas)
    public int Dir { get; internal set; }        // Hold, Turn: -1 a left-hander, +1 a right-hander
    public float HoldAt { get; internal set; }   // Hold: the unscaled time it began (game time stands still: animate on unscaled time)
    public double Value { get; internal set; }   // (no longer used: NaN)
    public double Target { get; internal set; }  // the three-star target, NaN none

    public bool Driving => Phase == Count;       // a driver has the car
    public void Skip() { }                       // (no longer used)

    // the count's approach is driven by a rival's driver (FormulaSim.AiDriver) in a car of its own, shown in place of the
    // player's; `own` is the player's car, which comes back at GO
    internal FormulaSim.AiDriver driver; internal FormulaSim.FormulaCar own;
    // the pauses still to come on this start (-1: none), and where the corner's braking begins (track points past its start)
    internal int next = -1, brakeRel, serial;

    internal void Begin(CareerEvent e, int phase)
    {
        Kind = e.kind; Phase = phase; T = 0; Number = 3; Frac = 0; Value = double.NaN; Step = 0;
        Target = e.targets != null && e.targets.Length > 0 ? e.targets[e.targets.Length - 1] : double.NaN;
    }
    internal void End() { Phase = None; T = 0; Step = 0; }
}
