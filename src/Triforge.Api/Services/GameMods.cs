using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Modding;

namespace Triforge.Api;

/// <summary>
/// The mods running with this one, the mod itself included. A mod that builds on another names it in its
/// <see cref="Mod.Dependencies"/>; this tells what else is there, to go along with it when it is. All of them are there from
/// <see cref="Mod.PostLoad"/> on (during <see cref="Mod.Load"/>, those loaded before).
/// </summary>
public sealed class GameMods
{
    /// <summary>The one GameMods (<c>Game</c> gives it).</summary>
    internal static readonly GameMods Instance = new();

    private GameMods() { }

    /// <summary>Every mod running, in the order they loaded.</summary>
    public IReadOnlyList<Mod> All => ModLoader.Loaded.ToList();

    /// <summary>The mod of that id (<see cref="Mod.Id"/>), null when it does not run.</summary>
    public Mod Find(string id) => ModLoader.Loaded.FirstOrDefault(m => string.Equals(m.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>The mod of that id runs, in that version at least when one is given.</summary>
    public bool IsRunning(string id, Version atLeast = null) => Find(id) is { } mod && (atLeast == null || mod.Version >= atLeast);
}
