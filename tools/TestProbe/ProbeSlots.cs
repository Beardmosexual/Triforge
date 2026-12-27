using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Triforge.Api;
using Triforge.ZeldaGame;
using GameSprite = Triforge.ZeldaGame.Sprite;

namespace Probe;

/// <summary>
/// PSLOTS=A[-B][,TYPE...]: each of the game's sprite types (or those given, hexa) played twice from the same moment, beside Link who strikes
/// at times: once in the game's slot A, once in the first extra slot (or slot B). Every byte the game keeps by slot, what is
/// drawn, Link and the objects must be the same at each frame. The second time, the state is also taken, the game led elsewhere and the
/// state put back. 'slots' lines: each type that differs, at which frame and by what, then the count.
/// PSLOTAT=DX:DY (Link's place + that, 28:0), PSLOTFRAMES=N (240), PSLOTLOG=FROM-TO: what is drawn at these frames, both times.
/// </summary>
internal static class ProbeSlots
{
    private const BindingFlags kAny = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;

    public static void Start(ModContext ctx)
    {
        if (Game.Launch.Get("PSLOTS") is not { Length: > 0 } asked)
            return;
        var words = asked.Split(',');
        var slots = words[0].Split('-').Select(int.Parse).ToArray();
        var types = words.Length > 1 ? words.Skip(1).Select(w => Convert.ToInt32(w, 16)).ToArray() : Enumerable.Range(0, 0xf3).ToArray();
        var at = (Game.Launch.Get("PSLOTAT") ?? "28:0").Split(':').Select(int.Parse).ToArray();
        int frames = int.Parse(Game.Launch.Get("PSLOTFRAMES") ?? "240"), t = 0;
        var log = Game.Launch.Get("PSLOTLOG")?.Split('-').Select(int.Parse).ToArray();
        Game.Events.Frame.Ended.Subscribe(_ =>
        {
            if (!Game.World.IsPlaying || ++t != 60)
                return;
            var start = ZeldaRtl.CaptureState();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            int same = 0, drawn = 0;
            foreach (int type in types)
            {
                var a = Play(start, type, slots[0], at, frames, false);
                var b = Play(start, type, slots.Length > 1 ? slots[1] : ExtSpriteSlots.First, at, frames, true);
                int f = Enumerable.Range(0, frames).FirstOrDefault(i => Difference(a[i], b[i]) != null, -1);
                if (a.Any(x => x.Drawn.Length > 0)) drawn++;
                if (f < 0)
                    same++;
                else
                    ctx.Log($"slots: type {type:x2} {(SpriteId)type} differs at frame {f}: {Difference(a[f], b[f])}");
                for (int i = log?[0] ?? 1; i <= (log?[^1] ?? 0) && i < frames; i++)
                    foreach (var (which, m) in new[] { ("first", a[i]), ("second", b[i]) })
                        ctx.Log($"slots: type {type:x2}, frame {i}, {which}: " + string.Join(" ", new[] { "sprite_state", "sprite_ai_state", "sprite_z", "sprite_obj_prio", "sprite_pause" }.Select(n => $"{n[7..]} {m.Slot[s_arrays.FindIndex(x => x.Name == n)]:x}"))
                            + "; others " + string.Join(",", m.Around.Where(v => v >= 0x10000).Select(v => $"{v & 0xff:x2}")) + "; drawn " + string.Join(" ", m.Drawn.Select(v => $"{v:x9}")));
                int other = slots.Length > 1 ? slots[1] : ExtSpriteSlots.First;
                if (Written(a, b, f < 0 ? frames : f, slots[0], other) is { } where)
                    ctx.Log($"slots: type {type:x2} {(SpriteId)type}: memory: {where}");
            }
            ZeldaRtl.RestoreState(start);
            ctx.Log($"slots: {types.Length} types, {same} the same in both slots over {frames} frames, {drawn} drawn; {watch.ElapsedMilliseconds} ms");
        });
    }

    private sealed record Moment(int[] Slot, ulong[] Drawn, int[] Around, byte[] Memory);

    // The game's memory without what is the slot's own and the drawings (0x800-0xa9f).
    private static byte[] Memory(int slot)
    {
        var m = (byte[])Ram.g_ram.Clone();
        Array.Clear(m, 0x800, 0x2a0);
        Array.Clear(m, 0xfe0, 0x30);   // (the regions of the drawings)
        Array.Clear(m, 0x90, 4);       // (where the drawing goes)
        Array.Clear(m, 0xbc0, 0x20);   // sprite_N, a byte or a word each
        m[0xfa0] = 0;                  // cur_object_index
        if (slot < ExtSpriteSlots.First)
            foreach (var f in typeof(Ram).GetFields(kAny))
                if (f.GetValue(null) is SpriteByteArray b) m[(int)typeof(SpriteByteArray).GetField("_offset", kAny).GetValue(b) + slot] = 0;
                else if (f.GetValue(null) is SpriteUshortArray w) Array.Clear(m, (int)typeof(SpriteUshortArray).GetField("_offset", kAny).GetValue(w) + slot * 2, 2);
        return m;
    }

    private static readonly List<(string Name, Func<int, int> At)> s_arrays = Arrays();
    private static readonly bool[] s_over = (bool[])typeof(OamOverflow).GetField("s_over", kAny).GetValue(null);
    private static readonly ulong[] s_written = (ulong[])typeof(OamOverflow).GetField("s_written", kAny).GetValue(null);
    private static readonly Array s_shown = (Array)typeof(OamOverflow).GetField("s_shown", kAny).GetValue(null);
    private static readonly FieldInfo s_entry = s_shown.GetType().GetElementType().GetField("Entry", kAny);

    // Every per-slot array of the game, by name.
    private static List<(string, Func<int, int>)> Arrays()
    {
        var all = new List<(string, Func<int, int>)>();
        foreach (var f in typeof(Ram).GetFields(kAny))
            if (f.GetValue(null) is SpriteByteArray b) all.Add((f.Name, k => b[k]));
            else if (f.GetValue(null) is SpriteUshortArray w) all.Add((f.Name, k => w[k]));
        return all;
    }

    private static Moment[] Play(ZeldaRtl.GameSnapshot start, int type, int slot, int[] at, int frames, bool states)
    {
        ZeldaRtl.RestoreState(start);
        for (int k = 0; k <= ExtSpriteSlots.Last; k++)
            Ram.sprite_state[k] = 0;
        if (slot >= ExtSpriteSlots.First)
        {
            var runner = typeof(Game).Assembly.GetType("Triforge.Api.ModSpriteRunner").GetField("Instance", kAny).GetValue(null);
            for (int k = -1; k < slot; Ram.sprite_state[k] = (byte)(k < slot ? 1 : 0))
                k = (int)runner.GetType().GetMethod("AllocGameSlot", kAny).Invoke(runner, null);
            for (int k = ExtSpriteSlots.First; k < slot; k++) Ram.sprite_state[k] = 0;
        }
        foreach (var (name, _) in s_arrays)
            if (typeof(Ram).GetField(name, kAny).GetValue(null) is SpriteByteArray b) b[slot] = 0;
            else if (typeof(Ram).GetField(name, kAny).GetValue(null) is SpriteUshortArray w && name != "sprite_N_word") w[slot] = 0;
        if (slot >= ExtSpriteSlots.First) ExtSpriteSlots.IsGame[slot] = 1;
        Ram.sprite_type[slot] = (byte)type;
        GameSprite.SpritePrep_LoadProperties(slot);
        Ram.sprite_floor[slot] = Ram.link_is_on_lower_level;
        if (Ram.player_is_indoors != 0) Ram.sprite_N[slot] = 0xff; else Ram.sprite_N_word[slot] = 0xffff;
        GameSprite.Sprite_SetX(slot, Ram.link_x_coord + at[0]);
        GameSprite.Sprite_SetY(slot, Ram.link_y_coord + at[1]);
        Ram.sprite_state[slot] = 8;
        var all = new Moment[frames];
        for (int f = 0; f < frames; f++)
        {
            if (states && f % 80 == 50)
            {
                var kept = ZeldaRtl.CaptureState();
                for (int i = 0; i < 20; i++)
                    ZeldaRtl.RunFrame(0x40);
                ZeldaRtl.RestoreState(kept);
            }
            ZeldaRtl.RunFrame(f % 40 is >= 20 and < 24 ? 1 : f is > 120 and < 140 ? 0x80 : 0);
            all[f] = Now(slot);
        }
        return all;
    }

    private static Moment Now(int slot)
    {
        var ram = Ram.g_ram;
        var drawn = new List<ulong>();
        for (int e = 0; e < 128; e++)
        {
            ulong entry = BitConverter.ToUInt32(ram, 0x800 + e * 4) | (ulong)(ram[0xa20 + e] & 3) << 32;
            if (s_over[e] && s_written[e] == entry)   // written over by a piece too many ("No sprite limit"): the picture shows what was there, the piece is in the extra entries
                entry = (ulong)s_entry.GetValue(s_shown.GetValue(e));
            if ((byte)(entry >> 8) != 0xf0)
                drawn.Add(entry);
        }
        foreach (var (entry, high) in ExtSpriteSlots.Oam)
            if ((byte)(entry >> 8) != 0xf0)
                drawn.Add(entry | (ulong)(high & 3) << 32);
        drawn.Sort();
        var around = new List<int> { Ram.link_x_coord, Ram.link_y_coord, Ram.link_health_current, Ram.link_player_handler_state, Ram.link_actual_vel_x, Ram.link_actual_vel_y, Ram.main_module_index, Ram.submodule_index };
        for (int i = 0; i < 10; i++) around.Add(Ram.ancilla_type[i]);
        for (int i = 0; i < 30; i++) around.Add(Ram.garnish_type[i]);
        for (int k = 0; k <= ExtSpriteSlots.Last; k++)   // the others: how many, of which type
            if (k != slot && Ram.sprite_state[k] != 0) around.Add(0x10000 | Ram.sprite_type[k]);
        string other = Ram.player_is_indoors != 0 ? "sprite_N_word" : "sprite_N";   // (the game's two names of the same memory)
        return new Moment(s_arrays.Select(a => a.Name == other ? 0 : a.At(slot)).ToArray(), drawn.ToArray(), around.ToArray(), Memory(slot));
    }

    // The rest of the memory, up to the first difference: the bytes that are not the same, without those that hold one of the two slots (or its
    // number + 1) nor the first ones, where the game computes; the slot's own part of the trails' tables is told apart ("its own").
    private static string Written(Moment[] a, Moment[] b, int frames, int slotA, int slotB)
    {
        var where = new SortedDictionary<int, string>();
        for (int f = 0; f < frames; f++)
            for (int i = 0x10; i < a[f].Memory.Length; i++)
                if (a[f].Memory[i] is var x && b[f].Memory[i] is var y && x != y && !(x - slotA == y - slotB && x - slotA is 0 or 1) && i is not (0xfa8 or 0xfa9))
                    where.TryAdd(i, $"{i:x} at {f}: {x:x2}/{y:x2}");
        return where.Count == 0 ? null : $"{where.Count} bytes, {where.Keys.First():x}-{where.Keys.Last():x}: " + string.Join(", ", where.Values.Take(6));
    }

    // The entries of one picture that are not in the other, each as many times as it is drawn more.
    private static string Not(ulong[] a, ulong[] b)
    {
        var left = b.ToList();
        return string.Join(" ", a.Where(v => !left.Remove(v)).Take(12).Select(v => $"{v:x9}"));
    }

    private static string Difference(Moment a, Moment b)
    {
        var s = Enumerable.Range(0, s_arrays.Count).Where(i => a.Slot[i] != b.Slot[i]).Select(i => $"{s_arrays[i].Name} {a.Slot[i]:x}/{b.Slot[i]:x}").ToList();
        if (!a.Around.SequenceEqual(b.Around)) s.Add("around: " + string.Join(",", a.Around.Except(b.Around).Select(v => $"{v:x}")) + " / " + string.Join(",", b.Around.Except(a.Around).Select(v => $"{v:x}")));
        if (!a.Drawn.SequenceEqual(b.Drawn))
            s.Add($"drawn {a.Drawn.Length}/{b.Drawn.Length}: " + Not(a.Drawn, b.Drawn) + " / " + Not(b.Drawn, a.Drawn));
        return s.Count == 0 ? null : string.Join("; ", s.Take(8));
    }
}
