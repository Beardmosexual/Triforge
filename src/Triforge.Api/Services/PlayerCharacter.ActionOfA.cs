using Triforge.Modding;
using Triforge.ZeldaGame;

namespace Triforge.Api;

/// <summary>What the A button does (<see cref="PlayerCharacter.ActionOfA"/>).</summary>
public enum LinkAction
{
    /// <summary>Nothing.</summary>
    None,
    /// <summary>Lifts what is before him: a bush, a pot, a stone his gloves can take, a bomb, a stunned enemy.</summary>
    Lift,
    /// <summary>Throws what he carries.</summary>
    Throw,
    /// <summary>Holds the wall before him, or what it bears: a lever, a statue, rupees to pull.</summary>
    Grab,
    /// <summary>Reads what is written before him: a sign, a tablet, a wall.</summary>
    Read,
    /// <summary>Opens the chest before him.</summary>
    Open,
    /// <summary>Talks to someone.</summary>
    Talk,
    /// <summary>Buys the ware he touches.</summary>
    Buy,
    /// <summary>Something else that waits for A: a sword to pull out, powder to pour, an event of a game made with the GD Editor.</summary>
    Use,
    /// <summary>Runs with the Pegasus boots.</summary>
    Dash,
    /// <summary>Swims faster.</summary>
    Swim,
}

// What the A button would do where Link stands.
public sealed partial class PlayerCharacter
{
    private long _actionAt = -1, _toldAt = -1;
    private (LinkAction What, Actor Who) _action, _told;

    /// <summary>
    /// What the A button would do if it were pressed now, where Link stands and as the game would choose: for a hint on the
    /// screen, or a control of one of its actions alone (a button that only dashes). Read as often as wanted: it is worked
    /// out once a frame, and changes nothing in the game.
    /// </summary>
    public LinkAction ActionOfA => Now().What;

    /// <summary>Who or what <see cref="ActionOfA"/> is about when it is a sprite: the one he would talk to, the ware he would buy. Null otherwise.</summary>
    public Actor ActionTarget => Now().Who;

    /// <summary>
    /// Something of the mod's waits for A where Link stands (a board, a character it talks for itself): <see cref="ActionOfA"/> gives
    /// it instead of the game's own. Told at each frame it does, from Input.Read or Frame.Starting.
    /// </summary>
    public void TellAction(LinkAction what, Actor who = null) => (_told, _toldAt, _actionAt) = ((what, who), ModHooks.Frame, -1);

    private (LinkAction What, Actor Who) Now()
    {
        if (_actionAt == ModHooks.Frame)
            return _action;
        _actionAt = ModHooks.Frame;
        return _action = Look();
    }

    private (LinkAction, Actor) Look()
    {
        if (!WorldRegistry.Instance.IsPlaying || GameCutscenes.Instance.IsRunning)
            return (LinkAction.None, null);
        if (IsCarrying)
            return (LinkAction.Throw, null);
        if (_toldAt >= ModHooks.Frame - 1 && _told.What != LinkAction.None)   // (told as the last frame began, read after it)
            return _told;
        if (GamePeople.Asked is { Exists: true } person)
            return (LinkAction.Talk, person);
        var (what, slot) = ZeldaGame.Player.WhatAWouldDo();
        var who = slot < 0 ? null : ActorTable.At(slot);
        return (what switch
        {
            AWouldDo.Lift => LinkAction.Lift, AWouldDo.Throw => LinkAction.Throw, AWouldDo.Grab => LinkAction.Grab, AWouldDo.Read => LinkAction.Read,
            AWouldDo.Open => LinkAction.Open, AWouldDo.Buy => LinkAction.Buy, AWouldDo.Dash => LinkAction.Dash, AWouldDo.Swim => LinkAction.Swim,
            AWouldDo.Ask => Asks(who), _ => LinkAction.None,
        }, who);
    }

    // What a sprite of the game that waits for A is: written things are read, the sword and the powder used, the others talk.
    private static LinkAction Asks(Sprite who) => who?.GameType switch
    {
        null or SpriteId.MasterSword => LinkAction.Use,
        SpriteId.MedallionTablet or SpriteId.PedestalPlaque => LinkAction.Read,
        SpriteId.Witch when who.Subtype2 != 0 => LinkAction.Use,   // (her powder and her cauldrons)
        _ => LinkAction.Talk,
    };
}
