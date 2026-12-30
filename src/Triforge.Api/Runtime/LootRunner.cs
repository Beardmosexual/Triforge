using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Triforge.Modding;
using Triforge.Presentation.Ui;
using Triforge.ZeldaGame;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Api;

/// <summary>Draws from the loot tables, keeps what lies on the ground, and all of it in saved states and the game file.</summary>
internal static class LootRunner
{
    internal sealed class Tally { public int Given { get; set; } public int Missed { get; set; } }

    private static readonly List<LootOnGround> s_ground = new();
    private static Dictionary<string, Tally> s_counts = new();
    private static List<LootRule> s_rules = new();
    private static bool s_installed;

    /// <summary>Some table counts by itself.</summary>
    public static bool Any => s_rules.Count > 0;
    public static IReadOnlyList<LootOnGround> OnGround => s_ground;

    public static void Install()
    {
        if (s_installed)
            return;
        s_installed = true;
        HudDrawings.Instance.AddFixed(Names);
        var hub = EventHub.Instance;
        hub.Sprites.Died.Subscribe(e =>
        {
            // (a boss of the game's: once, as its last part falls, below; a mod's own is one sprite)
            if (Any && e.Sprite is { IsShot: false } s && (s.Kind == ActorKind.Enemy || s.Kind == ActorKind.Boss && s.ModType != null))
                Fell(s, s.Kind == ActorKind.Boss ? LootSource.Boss : LootSource.Enemy);
        });
        hub.Bosses.Defeated.Subscribe(e => { if (Any && e.Boss is { } b) Fell(b, LootSource.Boss); });
        hub.World.TerrainBroken.Subscribe(e => { if (Any) Happened(At(SourceOf(e.Kind)) with { X = e.X + 8, Y = e.Y + 16 }); });
        hub.World.GroundDug.Subscribe(e => { if (Any) Happened(At(LootSource.Digging) with { X = e.X, Y = e.Y }); });
        hub.World.WaveCleared.Subscribe(e => { if (Any) Happened(InFront(LootSource.Wave) with { Wave = e.Run }); });
        hub.World.WavesCleared.Subscribe(e => { if (Any) Happened(InFront(LootSource.Waves) with { Wave = e.Run }); });
        hub.World.RoomWon.Subscribe(_ => { if (Any) Happened(InFront(LootSource.Room)); });
        hub.World.RoomEntered.Subscribe(_ => Entered());
        hub.World.AreaEntered.Subscribe(_ => Entered());
    }

    private static void Fell(Sprite s, LootSource source) => Happened(At(source) with { Sprite = s, X = s.X + 8, Y = s.Y + 16, Floor = s.Floor });

    public static void Changed() => s_rules = LootRegistry.Instance.SelectMany(t => t.Rules).ToList();

    private static LootSource SourceOf(Terrain kind) => kind switch
    {
        Terrain.Grass => LootSource.Grass,
        Terrain.Bush or Terrain.DarkBush => LootSource.Bush,
        Terrain.Pot => LootSource.Pot,
        _ => LootSource.Rock,
    };

    /// <summary>Here and now.</summary>
    public static LootRoll At(LootSource source)
    {
        var here = ItemSource.Here(ItemSourceKind.Other, -1, -1);
        var link = Game.Link;
        return new LootRoll { Source = source, Room = here.Room, Area = here.Area, Dungeon = here.Dungeon, X = link.X + 8, Y = link.Y + 24, Floor = link.Floor };
    }

    // Where he sees it fall: a step before him, or behind him if there is a wall.
    private static LootRoll InFront(LootSource source)
    {
        var at = At(source);
        var link = Game.Link;
        var (dx, dy) = link.Facing switch { Facing.Up => (0, -1), Facing.Down => (0, 1), Facing.Left => (-1, 0), _ => (1, 0) };
        for (int far = 32; far >= -32; far -= 16)
            if (link.CanStandAt(link.X + dx * far, link.Y + dy * far))
                return at with { X = at.X + dx * far, Y = at.Y + dy * far };
        return at;
    }

    // ---- which rules count

    private static bool Counts(LootRule rule, LootRoll at)
    {
        if (rule.Paused || (rule.Source & at.Source) == 0)
            return false;
        bool yes = true;
        if (rule.When != null)
            Safe(rule.Table, "When", () => yes = rule.When(at with { Table = rule.Table, Random = GameRandom.Instance }));
        return yes;
    }

    private static bool Replaces(LootRoll at) => s_rules.Exists(r => r.Replaces && Counts(r, at));

    public static bool ReplacesPrize(int k) => ActorTable.At(k) is { Kind: ActorKind.Enemy or ActorKind.Boss } s && Replaces(At(s.Kind == ActorKind.Boss ? LootSource.Boss : LootSource.Enemy) with { Sprite = s, X = s.X + 8, Y = s.Y + 16 });
    public static bool ReplacesSecret(int kind) => Replaces(At(SourceOf((Terrain)kind)));

    private static void Happened(LootRoll at)
    {
        foreach (var rule in s_rules.ToArray())
            if (Counts(rule, at))
                Drop(Roll(rule.Table, at, null));
    }

    // ---- the draw

    private static string Key(LootEntry e) => $"{e.Table.FullId}/{e.Id}";
    private static readonly Tally s_none = new();
    public static Tally Count(LootEntry e) => s_counts.GetValueOrDefault(Key(e)) ?? s_none;
    private static Tally Counted(LootEntry e) => s_counts.TryGetValue(Key(e), out var t) ? t : s_counts[Key(e)] = new Tally();

    public static void Reset(LootTable table)
    {
        foreach (var key in s_counts.Keys.Where(k => k.StartsWith(table.FullId + "/", StringComparison.Ordinal)).ToArray())
            s_counts.Remove(key);
    }

    public static LootRoll Roll(LootTable table, LootRoll at, GameRandom random)
    {
        var roll = at with { Table = table, Random = random ?? GameRandom.Instance, Got = new List<LootGot>() };
        int before = s_draws;   // (a table may be drawn from while another is)
        s_draws = 0;
        Draw(table, roll, 0);
        s_draws = before;
        Safe(table, "Rolled", () => table.Rolled?.Invoke(roll));
        LootRegistry.Instance.Rolled.Raise(roll);
        foreach (var got in roll.Got)
            got.Source = at.Source;
        return roll;
    }

    private const int kDraws = 1000;
    private static int s_draws;   // how many so far of this roll, tables in tables too: a circle of them ends

    private static bool TooMany(LootTable table)
    {
        if (++s_draws == kDraws)
            ModLog.Write(table.Mod.Id, ModLogLevel.Warning, $"{table.FullId}: more than {kDraws} draws at once (tables in a circle?), the others are left out");
        return s_draws >= kDraws;
    }

    private static void Draw(LootTable table, LootRoll roll, int deep)
    {
        if (deep > 8 || TooMany(table))
            return;
        var entries = table.Entries.ToArray();
        foreach (var e in entries.Where(e => e.Always && CanCome(e, roll)))
            Come(e, roll, deep);
        int times = table.Rolls;
        Safe(table, "RollsFor", () => times = table.RollsFor?.Invoke(roll) ?? times);
        var gone = new HashSet<LootEntry>();
        for (int i = 0; i < Math.Min(times, 100) && !TooMany(table); i++)
        {
            var from = entries.Where(e => !e.Always && !gone.Contains(e) && CanCome(e, roll)).Select(e => (Entry: e, Weight: WeightOf(e, roll))).Where(e => e.Weight > 0).ToArray();
            double all = from.Sum(e => e.Weight) + Math.Max(0, table.Nothing);
            if (all <= 0)
                return;
            double at = roll.Random.NextDouble() * all;
            LootEntry drawn = null;
            foreach (var (e, weight) in from)
                if ((at -= weight) < 0)
                {
                    drawn = e;
                    break;
                }
            foreach (var (e, _) in from)
                if (e.Grows != 0 && e != drawn)
                    Counted(e).Missed++;
            if (drawn == null)
                continue;
            if (table.Distinct)
                gone.Add(drawn);
            Come(drawn, roll, deep);
        }
    }

    private static bool CanCome(LootEntry e, LootRoll roll)
    {
        if (e.Most is { } most && Count(e).Given >= most)
            return false;
        bool yes = true;
        if (e.When != null)
            Safe(e.Table, "entry's When", () => yes = e.When(roll));
        return yes;
    }

    private static double WeightOf(LootEntry e, LootRoll roll)
    {
        double weight = e.Weight, luck = 1 + LootRegistry.Instance.Luck.Now;
        Safe(e.Table, "WeightFor", () => weight = e.WeightFor?.Invoke(roll) ?? weight);
        if (e.Grows != 0)
            weight += e.Grows * Count(e).Missed;
        Safe(e.Table, "Luck", () => luck = e.Table.Luck?.Invoke(roll) ?? luck);
        return e.Rarity is { Rank: not 0 } r && luck > 0 && luck != 1 ? weight * Math.Pow(luck, r.Rank) : weight;
    }

    private static void Come(LootEntry e, LootRoll roll, int deep)
    {
        if (e.Chance < 1 && roll.Random.NextDouble() >= e.Chance)
            return;
        int count = roll.Random.Next(e.Min, e.Max + 1);
        Safe(e.Table, "CountFor", () => count = e.CountFor?.Invoke(roll) ?? count);
        if (count <= 0)
            return;
        if (e.Most != null || e.Grows != 0)
        {
            var tally = Counted(e);
            tally.Given++;
            tally.Missed = 0;
        }
        if (e.From != null)
            for (int i = 0; i < Math.Min(count, 20); i++)
                Draw(e.From, roll, deep + 1);
        else if (e.What != null)
            roll.Got.Add(new LootGot(e, count));
    }

    // ---- it falls out, or he gets it

    public static LootRoll Drop(LootRoll roll)
    {
        Install();
        int i = 0, all = roll.Got.Count;
        foreach (var got in roll.Got.Where(g => g?.What != null).ToArray())
            Fall(roll, got, i++, all);
        return roll;
    }

    public static LootRoll Give(LootRoll roll)
    {
        Install();
        foreach (var got in roll.Got.Where(g => g?.What != null).ToArray())
            Got(roll.Table, got);
        return roll;
    }

    private static void Got(LootTable table, LootGot got)
    {
        Safe(table, "OnTaken", () => got.What.OnTaken(got));
        Told(table, got);
    }

    private static void Told(LootTable table, LootGot got)
    {
        Safe(table, "Taken", () => table.Taken?.Invoke(got));
        LootRegistry.Instance.Taken.Raise(got);
    }

    /// <summary>How far beside the middle the i-th of several falls.</summary>
    public static int Beside(int i, int all) => all <= 1 ? 0 : (int)Math.Round((i - (all - 1) / 2.0) * Math.Min(18, 90.0 / (all - 1)));

    private static void Fall(LootRoll roll, LootGot got, int i, int all)
    {
        int x = roll.X, y = roll.Y, toX = x + Beside(i, all), toY = y + (all > 1 ? 4 : 0);
        bool done = false;
        if (got.Rarity?.DropSound is { } sound)
            GameSound.Instance.PlayEffect(sound);
        Safe(roll.Table, "OnDropped", () => done = got.What.OnDropped(got, toX, y, roll.Floor));
        if (done)
            return;
        if (!Game.Link.CanStandAt(toX - 8, toY - 24))
            (toX, toY) = (x, y);
        s_ground.Add(new LootOnGround(roll.Table, got)
        {
            Xd = x, Yd = y, Z = 4, Floor = roll.Floor, Left = roll.Table.Lasts, Place = Here(),
            StepX = (toX - x) / 24.0, StepY = (toY - y) / 24.0, Rise = 2.4,
        });
    }

    /// <summary>One of the game's pickups, falling as from an enemy.</summary>
    public static void Pickup(int type, int x, int y, int floor, int i)
    {
        int k = ModSpriteRunner.Instance.SpawnGame(type, x - (type is >= 0xdc and <= 0xde or 0xe0 or 0xe3 ? 8 : 4), y - 16);
        if (k < 0)
            return;
        sprite_floor[k] = (byte)floor;
        if (type is < 0xd8 or > 0xe6)
            return;   // (a bee, an enemy: set up by its own code)
        sprite_state[k] = 9;
        sprite_ignore_projectile[k]++;
        sprite_z_vel[k] = (byte)(type == 0xe3 ? 0 : 16 + 4 * (i & 3));
        sprite_z[k] = 1;
        sprite_delay_aux4[k] = 21;
        sprite_stunned[k] = 255;
    }

    // ---- a chest

    /// <summary>What Link holds up from a chest in place of the game's item; null: the game's stays.</summary>
    public static byte? FromChest(ItemSource source, int item)
    {
        if (!Any || source.Kind != ItemSourceKind.Chest)
            return null;
        var link = Game.Link;
        var at = At(LootSource.Chest) with { Item = (ReceiptId)item, X = link.X + 8, Y = link.Y + 36 };
        byte? held = null;
        foreach (var rule in s_rules.ToArray())
        {
            if (!Counts(rule, at))
                continue;
            var roll = Roll(rule.Table, at, null);
            if (held == null && rule.Replaces && (rule.AnyChest && (ReceiptId)item is not (ReceiptId.SmallKey or ReceiptId.BigKey) || IsRefill((ReceiptId)item)) && roll.Got.FirstOrDefault(g => g?.What is { FitsChest: true }) is { } first)
            {
                roll.Got.Remove(first);
                held = Hold(rule.Table, first);
            }
            Drop(roll);
        }
        return held;
    }

    private static byte Hold(LootTable table, LootGot got)
    {
        bool item = got.What is ItemLoot or ModItemLoot;   // (the first is what he holds up, the others come after it)
        if (item) got.Count--;
        Safe(table, "OnTaken", () => got.What.OnTaken(got));
        if (item) got.Count++;
        Told(table, got);
        return got.What switch
        {
            ItemLoot games => (byte)games.Item,
            ModItemLoot mods => ModItemRegistry.HoldUp(mods.Item),
            _ => ModItemRegistry.HoldUp(got.What.Picture ?? LootPictures.Bag, 0),
        };
    }

    private static bool IsRefill(ReceiptId item) => item is ReceiptId.Bomb or ReceiptId.ThreeBombs or ReceiptId.TenBombs or ReceiptId.OneRupee or ReceiptId.FiveRupees or
        ReceiptId.TwentyRupees or ReceiptId.TwentyRupees2 or ReceiptId.FiftyRupees or ReceiptId.OneHundredRupees or ReceiptId.ThreeHundredRupees or ReceiptId.Heart or
        ReceiptId.Arrow or ReceiptId.TenArrows or ReceiptId.SmallMagic;

    // ---- on the ground

    private static int Here() => player_is_indoors != 0 ? RoomStore.Here : -1 - (overworld_screen_index >> 6);

    private static bool IsHere(LootOnGround l)
    {
        int here = Here();
        return l.Place == here || here >= 0 && l.Place >= 0 && DungBigRoom.SameBigRoom(l.Place, here);
    }

    private static void Entered()
    {
        foreach (var l in s_ground.Where(l => !l.Table.Stays && (!IsHere(l) || l.Place < 0 && Math.Abs(l.X - Game.Link.X) + Math.Abs(l.Y - Game.Link.Y) > 800)).ToArray())
            Remove(l);
    }

    public static void Remove(LootOnGround l)
    {
        l.Exists = false;
        s_ground.Remove(l);
    }

    public static void Take(LootOnGround l)
    {
        if (!l.Exists)
            return;
        Remove(l);
        if (l.Got.Rarity?.TakeSound is { } sound)
            GameSound.Instance.PlayEffect(sound);
        Got(l.Table, l.Got);
    }

    private static bool Playing => main_module_index is 7 or 9 or 0x0b;

    public static void AfterFrame()
    {
        if (s_ground.Count == 0)
            return;
        if (main_module_index is 0 or 1)
        {
            s_ground.Clear();
            return;
        }
        if (!Playing)
            return;
        if (submodule_index == 0 && !PerkRunner.IsChoosing)
            foreach (var l in s_ground.ToArray())
                if (IsHere(l))
                    Run(l);
        foreach (var l in s_ground)
            if (IsHere(l) && !(l.Left is < 120 && l.Left / 4 % 2 == 0))
            {
                if (l.Table.Draw == null)
                    DrawReady(l);
                else
                    Safe(l.Table, "Draw", () => l.Table.Draw(l));
            }
    }

    private static void Run(LootOnGround l)
    {
        l.Age++;
        if (l.Left is { } left && (l.Left = left - 1) <= 0)
        {
            Remove(l);
            return;
        }
        if (l.Z > 0 || l.Rise > 0)
        {
            l.Z += l.Rise;
            l.Rise -= 0.2;
            l.Xd += l.StepX;
            l.Yd += l.StepY;
            if (l.Z <= 0)
            {
                l.Z = 0;
                l.StepX = l.StepY = 0;
                l.Rise = l.Bounces++ == 0 ? 1.2 : 0;
            }
        }
        var link = Game.Link;
        if (l.Age < 24 || l.Floor != link.Floor || !link.IsAlive || player_near_pit_state == 2)
            return;
        double dx = link.X + 8 - l.Xd, dy = link.Y + 22 - l.Yd, far = Math.Sqrt(dx * dx + dy * dy);
        bool near = Math.Abs(dx) < 14 && Math.Abs(dy) < 14, caught = !near && IsCaught(l);
        double reach = PerkRegistry.Instance.Reach.Now;
        if (!near && !caught && far > reach || !CanTake(l))
            return;
        if (near)
        {
            Take(l);
            return;
        }
        double step = Math.Min(far, caught ? 6 : Math.Max(0, PerkRegistry.Instance.ReachSpeed.Now));
        l.Xd += dx / far * step;
        l.Yd += dy / far * step;
    }

    private static bool CanTake(LootOnGround l)
    {
        // (what he holds up waits: not as a rabbit, not while he swims)
        if (l.Got.What is ItemLoot or ModItemLoot { HeldUp: true } && (link_is_bunny_mirror != 0 || link_player_handler_state == 4))
            return false;
        bool yes = true;
        if (l.Table.CanTake != null)
            Safe(l.Table, "CanTake", () => yes = l.Table.CanTake(l));
        return yes;
    }

    // The boomerang and the hookshot bring it along, as they do the game's pickups.
    private static bool IsCaught(LootOnGround l)
    {
        for (int i = 0; i < 10; i++)
            if (ancilla_type[i] is 0x05 or 0x1f && Math.Abs((ancilla_x_lo[i] | ancilla_x_hi[i] << 8) + 8 - l.Xd) < 14 && Math.Abs((ancilla_y_lo[i] | ancilla_y_hi[i] << 8) + 12 - l.Yd) < 16)
                return true;
        return false;
    }

    public static void DrawReady(LootOnGround l)
    {
        var g = GraphicsRegistry.Instance;
        var image = l.Picture;
        int x = l.X, y = l.Y;
        g.DrawWorldStanding(LootPictures.Shadow, 0, x - 5, y - 2, y - 8);
        if (l.Got.Rarity is { Light: > 0 } r && l.Z == 0)
        {
            var light = LootPictures.Light(Math.Min(200, Math.Max(4, r.Light * Math.Min(l.Age, 40) / 40)), r.Color, (int)(ModHooks.Frame / 8 % 8));
            g.DrawWorldStanding(light, 0, x - light.Width / 2, y - light.Height, y - 1);
        }
        g.DrawWorldStanding(image, 0, x - image.FrameWidth / 2, y - image.FrameHeight - (int)Math.Round(l.Z), y);
    }

    /// <summary>The names over what lies near Link, on the HUD's layer.</summary>
    public static void Names(UiPainter p)
    {
        if (s_ground.Count == 0 || !Playing || submodule_index != 0 || PerkRunner.IsChoosing)
            return;
        var link = Game.Link;
        var near = s_ground.Where(l => l.Table.ShowsName && l.Z == 0 && IsHere(l) && !string.IsNullOrEmpty(l.Got.Name))
            .Select(l => (Loot: l, Far: Math.Abs(l.X - link.X - 8) + Math.Abs(l.Y - link.Y - 22))).Where(l => l.Far < 56).OrderBy(l => l.Far).FirstOrDefault().Loot;
        if (near == null)
            return;
        float u = p.GameScale;
        var at = WorldRegistry.Instance.PointOn(p, near.X, near.Y - near.Picture.FrameHeight - 12);
        FightDrawing.Written(p, near.Got.Name, at.X, at.Y, 9 * u, Color.Lerp(near.Got.Rarity?.Color ?? Color.White, Color.White, 0.35f), 0.5f);
    }

    private static void Safe(LootTable table, string what, Action act)
    {
        try { act(); }
        catch (Exception ex) { ModLog.Error(table.Mod, $"{table.FullId}.{what}", ex); }
    }

    // ---- saved moments, and the game file

    internal sealed record Kept(string Table, string Of, string Entry, int Count, string Rarity, int Source, double X, double Y, double Z, double StepX, double StepY, double Rise, int Bounces, int Floor, int Place, int Age, int? Left);

    public static Kept[] Keep() => s_ground.Count == 0 ? null : s_ground.Select(l => new Kept(l.Table.FullId, l.Got.Entry.Table.FullId, l.Got.Entry.Id, l.Got.Count, l.Got.Rarity?.Name, (int)l.Got.Source,
        l.Xd, l.Yd, l.Z, l.StepX, l.StepY, l.Rise, l.Bounces, l.Floor, l.Place, l.Age, l.Left)).ToArray();

    public static void PutBack(Kept[] kept)
    {
        foreach (var l in s_ground)
            l.Exists = false;
        s_ground.Clear();
        s_counts = ModLoader.CoreFileData.Get<Dictionary<string, Tally>>(kFile, null) ?? new();
        foreach (var k in kept ?? Array.Empty<Kept>())
        {
            var table = LootRegistry.Instance.Find(k.Table);
            if (table == null || LootRegistry.Instance.Find(k.Of)?.Entry(k.Entry) is not { } entry)
            {
                ModLog.Write("states", $"the loot {k.Of}/{k.Entry} is gone");
                continue;
            }
            Install();
            var got = new LootGot(entry, k.Count) { Source = (LootSource)k.Source };
            if (got.Rarity.Name != k.Rarity && LootRegistry.Instance.SelectMany(t => t.Entries).Select(e => e.Rarity).FirstOrDefault(r => r?.Name == k.Rarity) is { } other)
                got.Rarity = other;
            s_ground.Add(new LootOnGround(table, got)
            {
                Xd = k.X, Yd = k.Y, Z = k.Z, StepX = k.StepX, StepY = k.StepY, Rise = k.Rise, Bounces = k.Bounces, Floor = k.Floor, Place = k.Place, Age = k.Age, Left = k.Left,
            });
        }
    }

    private const string kFile = "Loot";

    public static void ToFileData()
    {
        if (s_counts.Count == 0)
            ModLoader.CoreFileData.Remove(kFile);
        else
            ModLoader.CoreFileData.Set(kFile, s_counts);
    }

    /// <summary>A game file starts: the counts as they were saved.</summary>
    public static void FromFileData() => PutBack(null);
}
