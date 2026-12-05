// UltraLook.cs — when the Ultra-only look extras (CarMirrors, bloom in RenderScaleRT, live CarEnv reflections) run.
// The Ultra level itself (settings row, QualitySettings, shadows) belongs to its own work: Ultra = graphics level 4,
// WorldBuilder.Gfx / LiveGfx return 4 there. Live reads LiveGfx at most once a second (it reads QualitySettings and,
// before the first SetGraphics, PlayerPrefs). DebugShots ultralook=1 forces the extras on for screenshots.
using UnityEngine;

public static class UltraLook
{
    public static bool Force;
    static int at = -1000; static bool live;
    public static bool Live
    {
        get
        {
            if (Time.frameCount - at > 60) { at = Time.frameCount; live = WorldBuilder.LiveGfx >= 4; }
            return live || Force;
        }
    }
    public static bool Built => WorldBuilder.Gfx >= 4 || Force;
}
