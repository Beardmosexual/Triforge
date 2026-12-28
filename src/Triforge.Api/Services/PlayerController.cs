using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Triforge.Presentation.Input;

namespace Triforge.Api;

/// <summary>
/// Another player's controller (<see cref="ModContext.AddPlayer"/>): its buttons, sticks and triggers, apart from Link's. The
/// controllers go to the players in the order they are plugged in, Link's first, and each keeps theirs until it is unplugged. Its
/// buttons are the ones the player chose for the game's (<see cref="GameControls.Controller"/>).
/// <code>
/// using Microsoft.Xna.Framework;
///
/// var second = ctx.AddPlayer();
/// var at = Vector2.Zero;
/// second.Connected.Subscribe(() => at = new Vector2(Game.Link.X, Game.Link.Y));
/// Game.Events.Frame.Starting.Subscribe(_ => at += second.LeftStick * 2);
/// </code>
/// Read by the game's frames, it is kept in the replays and the bug reports as Link's buttons are: what it changes in the game
/// happens again the same. In the menus every controller still does everything.
/// </summary>
public sealed class PlayerController
{
    private ulong _now, _before;

    internal PlayerController(int player)
    {
        if (player is < 2 or > OtherPads.Players)
            throw new ArgumentOutOfRangeException(nameof(player), "2, 3 or 4 (Link is the first player)");
        Player = player;
        Connected = new GameEvent($"Player{player}.Connected");
        Disconnected = new GameEvent($"Player{player}.Disconnected");
    }

    /// <summary>Which player: 2, 3 or 4.</summary>
    public int Player { get; }

    /// <summary>
    /// This player plays: their controller no longer moves Link (true from the start). False: it is Link's too, and is still read
    /// here, so that a mod can wait for them to press Start before they join (the button they join with does nothing to Link).
    /// </summary>
    public bool IsUsed { get; set; } = true;

    /// <summary>
    /// With no more controllers than other players, they are the others', and Link is played on the keyboard (false from the start:
    /// the first one is Link's, and with a single one this player has none).
    /// </summary>
    public bool TakesTheOnlyOne { get; set; }

    /// <summary>They have a controller.</summary>
    public bool IsConnected => (_now & OtherPads.Connected) != 0;

    /// <summary>They have got a controller.</summary>
    public GameEvent Connected { get; }

    /// <summary>Their controller is gone.</summary>
    public GameEvent Disconnected { get; }

    /// <summary>The buttons they hold, for the coming frame of the game (the left stick counts as the cross where the player's options say so).</summary>
    public Buttons Held => Of(_now);

    /// <summary>The buttons held now that were not at the frame before.</summary>
    public Buttons Pressed => Of(_now & ~_before);

    /// <summary>The buttons held at the frame before that no longer are.</summary>
    public Buttons Released => Of(_before & ~_now);

    /// <summary>All of these buttons are held.</summary>
    public bool IsHeld(Buttons b) => b != Buttons.None && (Held & b) == b;

    /// <summary>One of these buttons has just been pressed.</summary>
    public bool IsPressed(Buttons b) => (Pressed & b) != 0;

    /// <summary>One of these buttons has just been let go.</summary>
    public bool IsReleased(Buttons b) => (Released & b) != 0;

    /// <summary>The left stick: X to the right, Y down as in the world, -1 to 1 each; with no push past the player's dead zone, zero.</summary>
    public Vector2 LeftStick => Stick(16);

    /// <summary>The right stick, as <see cref="LeftStick"/>.</summary>
    public Vector2 RightStick => Stick(32);

    /// <summary>The left trigger, 0 to 1.</summary>
    public float LeftTrigger => OtherPads.Part(_now, 48);

    /// <summary>The right trigger, 0 to 1.</summary>
    public float RightTrigger => OtherPads.Part(_now, 56);

    /// <summary>The left stick is pressed in.</summary>
    public bool IsLeftStickHeld => (_now & OtherPads.LeftClick) != 0;

    /// <summary>The right stick is pressed in.</summary>
    public bool IsRightStickHeld => (_now & OtherPads.RightClick) != 0;

    /// <summary>
    /// Which way they push, as one direction with a length of 1 at most: the left stick, or the cross.
    /// </summary>
    public Vector2 Direction
    {
        get
        {
            var d = LeftStick;
            if (d == Vector2.Zero)
                d = new Vector2((IsHeld(Buttons.Right) ? 1 : 0) - (IsHeld(Buttons.Left) ? 1 : 0), (IsHeld(Buttons.Down) ? 1 : 0) - (IsHeld(Buttons.Up) ? 1 : 0));
            return d.LengthSquared() > 1 ? Vector2.Normalize(d) : d;
        }
    }

    /// <summary>Trades controllers with another player (1: Link's), as if each had been handed the other's.</summary>
    public void SwapWith(int player)
    {
        if (player is < 1 or > OtherPads.Players)
            throw new ArgumentOutOfRangeException(nameof(player), "1 to 4");
        OtherPads.Swap(Player, player);
    }

    /// <summary>
    /// Makes their controller vibrate at a strength from 0 to 1 for each of its motors, until it is set again (0, 0: still). It is
    /// left alone where the player turned the vibrations off.
    /// </summary>
    public void Vibrate(float strong, float weak)
    {
        int device = OtherPads.DeviceOf(Player);
        if (device is < 0 or >= InputBindings.kPads || !Rumble.Enabled && strong + weak > 0)
            return;
        try { GamePad.SetVibration(device, Math.Clamp(strong, 0, 1), Math.Clamp(weak, 0, 1)); }
        catch (Exception) { }   // (a controller without motors, or gone)
    }

    private Buttons Of(ulong word) => (Buttons)(int)(word & 0xfff);

    private Vector2 Stick(int at)
    {
        var s = new Vector2(OtherPads.Part(_now, at), OtherPads.Part(_now, at + 8));
        return s.Length() <= InputBindings.Deadzone ? Vector2.Zero : s;
    }

    internal void Frame(ulong word)
    {
        (_before, _now) = (_now, word);
        bool was = (_before & OtherPads.Connected) != 0;
        if (IsConnected && !was) Connected.Raise();
        if (was && !IsConnected) Disconnected.Raise();
    }

    /// <summary>"Player 2".</summary>
    public override string ToString() => $"Player {Player}";
}
