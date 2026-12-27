using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Triforge.Api;

namespace Probe;

/// <summary>
/// Presses quicker than the picture, made as a player's fingers would, at their own pace, whatever the game does: how many of
/// them the game gets.
/// <list type="bullet">
/// <item>PTAPS="N:DOWN:UP:BUTTON;..." : N presses of the controller's BUTTON (SDL's number; "z", "x"...: that key of the keyboard),
/// DOWN milliseconds held, UP between two; one series after the other, from frame PTAPSAT (600)</item>
/// <item>PTAPSHOLD=1: the other way round: held, let go DOWN milliseconds between two UP</item>
/// <item>PSLOW=MS: each picture takes that long more (a slow computer or phone)</item>
/// </list>
/// The controller is the one of PPAD (<see cref="ProbePad"/>). The log: "taps: made N, seen N".
/// </summary>
internal static class ProbeTaps
{
    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)] private static extern int SDL_JoystickSetVirtualButton(IntPtr joystick, int button, byte value);
    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)] private static extern void SDL_JoystickUpdate();
    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)] private static extern int SDL_PushEvent(byte[] e);

    private sealed record Series(int Count, int Down, int Up, string Button);

    private static readonly Dictionary<string, int> s_seen = new();
    private static int s_frame, s_pictures;
    private static bool s_started;
    private static volatile string s_done;

    public static void Start(ModContext ctx)
    {
        if (int.TryParse(Game.Launch.Get("PSLOW"), out int slow) && slow > 0)
            Game.Ui.Hud.AddFixed(_ =>
            {
                s_pictures++;
                Thread.Sleep(slow);
            });
        if (Game.Launch.Get("PTAPS") is not { Length: > 0 } asked)
            return;
        bool hold = Game.Launch.Get("PTAPSHOLD") == "1";
        int from = int.TryParse(Game.Launch.Get("PTAPSAT"), out int at) ? at : 600;
        var series = asked.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(s =>
        {
            var p = s.Split(':');
            return new Series(int.Parse(p[0]), int.Parse(p[1]), int.Parse(p[2]), p[3]);
        }).ToArray();
        int pictures = 0, frames = 0;
        void Step()
        {
            s_frame++;
            // the game's own new presses at this frame, a name each
            int now = Game.Memory.filtered_joypad_H << 8 | Game.Memory.filtered_joypad_L;
            foreach (var (name, bit) in s_bits)
                if ((now & bit) != 0)
                    s_seen[name] = s_seen.GetValueOrDefault(name) + 1;
            if (!s_started && s_frame >= from)
            {
                s_started = true;
                s_seen.Clear();
                (pictures, frames) = (s_pictures, s_frame);
                new Thread(() => Play(series, hold)) { IsBackground = true, Priority = ThreadPriority.Highest }.Start();
            }
            if (s_done is { } done)
            {
                s_done = null;
                ctx.Log($"taps: made {done} | seen {string.Join(" ", s_seen.OrderBy(s => s.Key).Select(s => $"{s.Key} {s.Value}"))} | {s_frame - frames} frames, {s_pictures - pictures} pictures");
            }
        }
        Game.Events.Frame.Ended.Subscribe(_ => Step());
    }

    // the joypad's bits (high byte: B Y Select Start Up Down Left Right; low byte: A X L R)
    private static readonly (string, int)[] s_bits =
    {
        ("B", 0x8000), ("Y", 0x4000), ("Select", 0x2000), ("Start", 0x1000), ("Up", 0x800), ("Down", 0x400), ("Left", 0x200), ("Right", 0x100),
        ("A", 0x80), ("X", 0x40), ("L", 0x20), ("R", 0x10),
    };

    private static void Play(Series[] series, bool hold)
    {
        var made = new List<string>();
        foreach (var s in series)
        {
            if (hold) { Press(s.Button, true); Thread.Sleep(200); }
            for (int i = 0; i < s.Count; i++)
            {
                Press(s.Button, !hold);
                Wait(s.Down);
                Press(s.Button, hold);
                Wait(s.Up + i * 7 % 11);   // (never in step with the pictures)
            }
            if (hold) Press(s.Button, false);
            made.Add($"{s.Count} of {s.Button} ({s.Down} ms{(hold ? " let go" : "")})");
            Thread.Sleep(400);
        }
        s_done = string.Join(", ", made);
    }

    private static void Wait(int ms)
    {
        long until = System.Diagnostics.Stopwatch.GetTimestamp() + ms * System.Diagnostics.Stopwatch.Frequency / 1000;
        while (System.Diagnostics.Stopwatch.GetTimestamp() < until)
            Thread.Sleep(1);
    }

    private static void Press(string button, bool down)
    {
        if (int.TryParse(button, out int b))
        {
            if (ProbePad.Pad == IntPtr.Zero)
                return;
            SDL_JoystickSetVirtualButton(ProbePad.Pad, b, (byte)(down ? 1 : 0));
            SDL_JoystickUpdate();   // (its driver tells it now, as a real one tells each of its reports)
            return;
        }
        var e = new byte[56];   // SDL_KeyboardEvent
        BitConverter.GetBytes(down ? 0x300 : 0x301).CopyTo(e, 0);
        BitConverter.GetBytes(1u).CopyTo(e, 8);
        e[12] = (byte)(down ? 1 : 0);
        BitConverter.GetBytes((int)button[0]).CopyTo(e, 20);
        SDL_PushEvent(e);
    }
}
