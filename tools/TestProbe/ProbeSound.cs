using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using Triforge.Api;
using Triforge.ZeldaGame;

namespace Probe;

/// <summary>
/// PSOUND=N: the music's place each N frames: the same at the same frame with an output, without one, or with one lost for a time
/// (the engine's --TF_AUDIOAWAY). PSOUNDMOVE=F1;F2: at these frames, as if another output had been chosen in the system.
/// The game must run at its real pace (TF_FAST off).
/// </summary>
internal static class ProbeSound
{
    public static void Start(ModContext ctx)
    {
        if (!int.TryParse(Game.Launch.Get("PSOUND"), out int every) || every <= 0)
            return;
        int[] moves = (Game.Launch.Get("PSOUNDMOVE") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
        int frame = 0;
        double longest = 0;
        var clock = Stopwatch.StartNew();
        double before = 0;
        Game.Events.Frame.Ended.Subscribe(_ =>
        {
            double now = clock.Elapsed.TotalMilliseconds;
            longest = Math.Max(longest, now - before);
            before = now;
            if (moves.Contains(++frame))
                Of(Device(), "_name").SetValue(Device(), "another");
            if (frame % every != 0)
                return;
            ctx.Log($"son: f{frame} {(int)now} ms, song at {ZeldaRtl.Env.player.MusicPtrToplevel:X4}, longest frame {longest:0} ms | {Told()}");
            longest = 0;
        });
    }

    private static readonly Type s_output = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("Triforge.Host.AudioOutput")).First(t => t != null);
    private static object Told() => s_output.GetProperty("Told").GetValue(null);
    private static object Device() => Of(s_output, "s_playing").GetValue(null) is { } o ? Of(o, "_device").GetValue(o) : null;
    private static FieldInfo Of(object o, string name) => (o as Type ?? o.GetType()).GetField(name, BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance);
}
