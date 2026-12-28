using System;

namespace Triforge.Api;

// What the game is about to be heard of (Game.Sound).
public sealed partial class EventHub
{
    /// <summary>The game's sounds (<see cref="Game.Sound"/>).</summary>
    public SoundEvents Sound { get; } = new();

    /// <summary>The game's sounds (<see cref="Game.Sound"/>).</summary>
    public sealed class SoundEvents
    {
        internal SoundEvents() { }

        /// <summary>
        /// A sound effect of the game is about to be heard, whoever asked for it: handlers may have another in its place, move it to a side, or
        /// keep it away (<see cref="EffectPlayingArgs.Cancel"/>). What the game does stays the same. Not for the files mods play themselves.
        /// <code>
        /// Game.Events.Sound.EffectPlaying.Subscribe(e =>
        /// {
        ///     if (e.Effect == SoundEffect.LowHealthBeep) e.Cancel = true;
        /// });
        /// </code>
        /// </summary>
        public GameEvent<EffectPlayingArgs> EffectPlaying { get; } = new("Sound.EffectPlaying");

        // One of sound_effect_1 / _2 (bits 6 and 7: to the left, to the right).
        internal byte Sent(int channel, byte value)
        {
            if (!EffectPlaying.HasHandlers || (value & 0x3f) == 0) return value;
            var e = new EffectPlayingArgs(channel, value);
            EffectPlaying.Raise(e);
            return e.Cancel ? (byte)0 : (byte)(e.Id | (e.Side < 0 ? 0x40 : e.Side > 0 ? 0x80 : 0));
        }
    }
}

/// <summary>A sound effect of the game about to be heard (<see cref="EventHub.SoundEvents.EffectPlaying"/>).</summary>
public sealed class EffectPlayingArgs
{
    private readonly int _channel;

    internal EffectPlayingArgs(int channel, byte value)
    {
        _channel = channel;
        Id = value & 0x3f;
        Side = (value & 0x40) != 0 ? -1 : (value & 0x80) != 0 ? 1 : 0;
    }

    internal int Id { get; private set; }

    /// <summary>
    /// The effect. Another one may be set, of the same of the two channels: the game sends one to each in a frame. One of the other channel throws
    /// (cancel this one, and <see cref="GameSound.PlayEffect"/> it).
    /// </summary>
    public SoundEffect Effect
    {
        get => (SoundEffect)(_channel << 8 | Id);
        set
        {
            var (channel, id) = GameSound.Split(value);
            if (channel != _channel) throw new ArgumentException($"{value} is an effect of the other channel than {Effect}", nameof(value));
            Id = id;
        }
    }

    /// <summary>Where it is heard: -1 on the left, 0 in the middle, 1 on the right.</summary>
    public int Side { get; set; }

    /// <summary>True: it is not heard.</summary>
    public bool Cancel { get; set; }
}
