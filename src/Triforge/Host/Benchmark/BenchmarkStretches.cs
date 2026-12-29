using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Triforge.Engine.Play;
using Triforge.Engine.Settings;
using Triforge.Modding;
using Triforge.ZeldaGame;

namespace Triforge.Host;

/// <summary>
/// Plays the stretches of a benchmark that can be given (<see cref="BenchmarkRecording.Stretches"/>), unseen: each from its new game
/// (<see cref="GameStarts"/>), with its buttons. Its sections get states of their own on the way, and are then played like any other's.
/// The benchmark editor does the same to take Link's way.
/// </summary>
internal static class BenchmarkStretches
{
    private const int kState = 30 * 60;   // frames between two states of a section
    private const double kAtOnce = 50;    // milliseconds of play between two pictures

    /// <summary>Runs a frame of the game aside.</summary>
    public static Action Frame { get; set; }
    /// <summary>Held while the game is used aside: the sound reads it too.</summary>
    public static object Sound { get; set; }

    /// <summary>What a game is played with now.</summary>
    public static ReplaySetup Now => new(SessionFingerprint.Current(), SettingsStore.Current, ModLoader.Loaded.Select(m => $"{m.Name} {m.Version}").ToArray(), GameCode.Revision.Label);

    /// <summary>The options that change play and how much of the game is seen, as they were for that one.</summary>
    public static void Impose(ReplaySetup setup)
    {
        if (setup.Options != null && !ReferenceEquals(SettingsStore.Imposed, setup.Options))
            SettingsStore.Impose(setup.Options);
        var shape = (setup.Same.ViewSides, setup.Same.ViewBottom != 0, setup.Same.WideCamera);
        if (GameStartup.ImposedShape != shape)
            GameHost.Services.ImposeViewShape(shape);
    }

    /// <summary>The new game of a part, made here once; InvalidDataException when it cannot be.</summary>
    public static ZeldaRtl.GameSnapshot Make(GameStart start)
    {
        try
        {
            lock (Sound)
            {
                Replay.StopPlaying();
                return GameStarts.Make(start, Frame);
            }
        }
        catch (InvalidOperationException ex) { throw new InvalidDataException(ex.Message, ex); }
    }

    /// <summary>Some more of <see cref="Play"/>, as much as fits between two pictures; false: it is done.</summary>
    public static bool Some(IEnumerator<float> playing)
    {
        lock (Sound)
            for (long began = Stopwatch.GetTimestamp(); Stopwatch.GetElapsedTime(began).TotalMilliseconds < kAtOnce;)
                if (!playing.MoveNext())
                    return false;
        return true;
    }

    /// <summary>
    /// Its sections with states of their own, played frame after frame: gives how far it is (0 to 1) after each, and fills
    /// <paramref name="made"/> by the end, in the sections' order. What plays now is lost: who calls keeps it.
    /// </summary>
    /// <param name="after">told of every frame played: the stretch, how many of its frames</param>
    /// <param name="takeWay">Link's way is this game's (a benchmark being made), not the recording's</param>
    public static IEnumerable<float> Play(BenchmarkRecording from, BenchmarkSection[] made, bool takeWay, Action<int, int> after = null)
    {
        int Last(int stretch) => from.Sections.Where(s => s.Stretch == stretch).Select(s => s.From + s.Length).DefaultIfEmpty(0).Max();
        double all = Math.Max(1, Enumerable.Range(0, from.Stretches.Count).Sum(Last)), done = 0;
        for (int i = 0; i < from.Stretches.Count; i++)
        {
            var stretch = from.Stretches[i];
            int last = Last(i);
            if (last == 0)
                continue;
            Impose(stretch.Setup);
            var game = new ReplayData { Fingerprint = SessionFingerprint.Current(), Start = Make(stretch.Begins) };
            game.Frames.AddRange(stretch.Frames.Take(last));
            Replay.Play(game, anyway: true);
            if (!Replay.Playing)
                throw new InvalidDataException("its start cannot be played");
            // (what it is compared with is this game: how it differs from the recording's shows in Link's way)
            var setup = stretch.Setup with { Same = game.Fingerprint };
            var its = from.Sections.Select((s, n) => (Section: s, At: n)).Where(s => s.Section.Stretch == i).ToList();
            for (int f = 0; f < last; f++)
            {
                foreach (var (s, at) in its)
                {
                    int into = f - (s.From - s.Lead);
                    if (into < 0 || f >= s.From + s.Length)
                        continue;
                    var m = made[at] ??= new BenchmarkSection { Name = s.Name, Lead = s.Lead, Track = takeWay ? new() : s.Track };
                    if (into % kState == 0)
                        m.Parts.Add(new ReplayPart(ZeldaRtl.CaptureState().ToBytes()) { From = into, GoesOn = into != 0, Setup = setup });
                    m.Parts[^1].Frames.Add(stretch.Frames[f]);
                }
                Frame();
                foreach (var (s, at) in its)
                {
                    int into = f + 1 - (s.From - s.Lead);
                    if (into <= 0 || f >= s.From + s.Length)
                        continue;
                    var part = made[at].Parts[^1];
                    if (part.Frames.Count % ReplayFile.HashEvery == 0)
                        part.Hashes.Add(SessionReplay.HashOfPlay());
                    if (takeWay && into % ReplayFile.HashEvery == 0)
                        made[at].Track.Add(TrackPoint.Now);
                }
                after?.Invoke(i, f + 1);
                yield return (float)(++done / all);
            }
            Replay.StopPlaying();
        }
    }
}
