using System;
using Triforge.Engine.Play;
using Triforge.ZeldaGame;

namespace Triforge.Api;

/// <summary>A moment of the game kept in memory (<see cref="GameTrial.Remember"/>).</summary>
public sealed class GameMoment
{
    internal GameMoment(ZeldaRtl.GameSnapshot state) => State = state;
    internal ZeldaRtl.GameSnapshot State { get; }
}

/// <summary>
/// The player's game put aside to try something in it (<see cref="GameReplay.Try"/>): a test played until it works, a fight practiced, a
/// jump shown before it is made. While it goes on nothing is written to the player's files and no achievement is earned; at its end their
/// game is back as it was, to the pixel.
/// <code>
/// var trial = Game.Replay.Try();
/// if (trial == null)
///     return;   // not now: a replay plays, a game is played together, no game is on
/// // ... Link lost: once more from the start
/// trial.Again();
/// // ... he won: the player's own game is back
/// trial.End();
/// </code>
/// </summary>
public sealed class GameTrial
{
    internal static GameTrial Now { get; private set; }

    private GameTrial(ZeldaRtl.GameSnapshot start) => Start = new GameMoment(start);

    static GameTrial() => Trial.Ended += () =>
    {
        var over = Now;
        Now = null;
        over?.Ended.Raise();
    };

    internal static GameTrial Begin() => !Trial.Can || Game.Net.Session.IsConnected ? null : Now = new GameTrial(Trial.Begin());

    /// <summary>It goes on: the player's game is still aside.</summary>
    public bool IsRunning => Now == this;

    /// <summary>The moment it began: the player's game as it was.</summary>
    public GameMoment Start { get; }

    /// <summary>How often the game was put back in it.</summary>
    public int TimesPutBack { get; private set; }

    /// <summary>The game was put at a moment (<see cref="PutBack"/>, <see cref="Again"/>): its next frame goes on from there.</summary>
    public GameEvent WasPutBack { get; } = new("Trial.WasPutBack");

    /// <summary>It is over and the player's game is back: <see cref="End"/> was called, it came to the title screen, or the program closes.</summary>
    public GameEvent Ended { get; } = new("Trial.Ended");

    /// <summary>The game as it is now, to go back to it (<see cref="PutBack"/>): halfway through a long test.</summary>
    public GameMoment Remember() => new(ZeldaRtl.CaptureState());

    /// <summary>
    /// Before the next frame the game is as it was then: Link, his things, the enemies, chance, the mods' data in the game file. A replay
    /// being recorded ends there; what a mod keeps in its own fields stays as it is.
    /// </summary>
    public void PutBack(GameMoment moment)
    {
        ArgumentNullException.ThrowIfNull(moment);
        if (!IsRunning)
            throw new InvalidOperationException("the trial is over");
        Trial.Put(moment.State, () => { TimesPutBack++; WasPutBack.Raise(); });
    }

    /// <summary>Back to its start (<see cref="Start"/>).</summary>
    public void Again() => PutBack(Start);

    /// <summary>Over: before the next frame the player's own game is back as it was.</summary>
    public void End()
    {
        if (IsRunning)
            Trial.End();
    }
}
