using System;
using System.Collections.Generic;
using System.Linq;
using Keys = Microsoft.Xna.Framework.Input.Keys;
using Triforge.Api;
using Triforge.Presentation.Ui;
using Z = Triforge.ZeldaGame;

namespace Probe;

/// <summary>
/// The mods' own controls (ModContext.AddControl), Triforge's shortcuts, the mods' lines in the options, the order of an event's
/// handlers, the list of the mods, what the A button would do. Keys held by TF_KEYS, a controller by PPAD.
/// <list type="bullet">
/// <item>PCONTROLS=1: three controls added (journal: J / left stick's click; taken: the key of the game's Y; chord: left Shift + K /
/// Lb + Rb), four lines in the options; what they do and what the API answers is logged</item>
/// <item>PCONTROLSET="ID=WORD & WORD;...": a control changed at the start (nothing after the '=': none; '*': as it came)</item>
/// <item>PCONTROLSCREEN=1: a screen of the mod's in place of Triforge's Change buttons</item>
/// <item>PCONTROLREPLAY=rupees|file: the journal's key held gives a rupee every 4 frames; the chord opens a screen that closes by
/// itself, and changes the game (100 rupees) or the mod's data alone (from then on a rupee every 16 frames): for a replay of it</item>
/// <item>PTURBO="FROM-TO": the turbo kept on between these frames of play</item>
/// <item>PAOF=1: what A would do, at every change, and what it did when it is pressed</item>
/// <item>PAOFPERSON=1: a person of the mod's three steps under Link, who answers A</item>
/// <item>PAOFALL="FRAME[:STEP];...": at those frames of play, Link put everywhere on the picture (every STEP pixels, 8), turned the
/// four ways, A pressed: what the game does beside what was told, counted, with the first places where they differ</item>
/// </list>
/// </summary>
internal static class ProbeControls
{
    public static void Start(ModContext ctx)
    {
        if (Game.Launch.Has("PAOF"))
            WhatA(ctx);
        if (Game.Launch.Has("PAOFPERSON"))
        {
            int n = 0;
            Game.Events.Frame.Ended.Subscribe(_ =>
            {
                if (!Game.World.IsPlaying || ++n != 30) return;
                var person = Game.Actors.Spawn(PersonId.RunningMan, Game.Link.X, Game.Link.Y + 48, Facing.Up);
                person.Talked.Subscribe(() => Game.Texts.Show("I am a person\nof the mod."));
            });
        }
        if (Game.Launch.Get("PAOFALL") is { Length: > 0 } all)
        {
            var asked = all.Split(';').Select(a => Array.ConvertAll(a.Split(':'), int.Parse)).ToDictionary(a => a[0], a => a.Length > 1 ? a[1] : 8);
            int at = 0;
            Game.Events.Frame.Ended.Subscribe(_ =>
            {
                if (asked.TryGetValue(++at, out int step))
                    Everywhere(ctx, at, step);
            });
        }
        if (!Game.Launch.Has("PCONTROLS"))
            return;
        Words(ctx);
        Order(ctx);
        var controls = new Dictionary<string, ModControl>
        {
            ["journal"] = ctx.AddControl("journal", "Open the journal", "What happened in Hyrule today.", ControlInput.OfKey(Keys.J), ControlInput.OfController("L3")),
            ["taken"] = ctx.AddControl("taken", "A key already taken", "The mod wants the key of the Y button.", Game.Controls.Keyboard(Buttons.Y), null),
            ["chord"] = ctx.AddControl("chord", "Two held together", "Shift and K, or both shoulder buttons.",
                new[] { ControlInput.OfKey(Keys.LeftShift), ControlInput.OfKey(Keys.K) }, new[] { ControlInput.OfController("Lb"), ControlInput.OfController("Rb") }),
        };
        foreach (var (id, c) in controls)
        {
            c.Pressed.Subscribe(() => ctx.Log($"controls f{Game.Memory.frame_counter:x2} {id} pressed (held {c.IsHeld}, now {c.IsHeldNow})"));
            c.Released.Subscribe(() => ctx.Log($"controls f{Game.Memory.frame_counter:x2} {id} let go"));
        }
        int choice = 1;
        bool on = true;
        ctx.AddOption(OptionsPage.Controls, "Probe's keys", "A screen of the mod's, opened from the options.", () => new ProbeHello("Opened from the options"));
        ctx.AddOption(OptionsPage.Video, "Probe's picture", "One of three choices.", new[] { "Small", "Medium", "Large" }, () => choice, v => { choice = v; ctx.Log($"controls: choice {v}"); });
        ctx.AddOption(OptionsPage.Video, "Probe's frame", "Off or on.", () => on, v => { on = v; ctx.Log($"controls: on {v}"); });
        ctx.AddOption(OptionsPage.System, "Probe's menu", "A menu the mod describes.", () => new ModMenu("Probe").Button("A line", () => ctx.Log("controls: the menu's line")));
        if (Game.Launch.Has("PCONTROLSCREEN"))
            Game.Controls.ChangeScreen = () => new ProbeHello("In place of Change buttons");
        foreach (string set in (Game.Launch.Get("PCONTROLSET") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = set.Split('=', 2);
            var c = controls[p[0]];
            if (p[1] == "*") c.Reset();
            else if (p[1] == "") c.Clear(true);
            else ctx.Log($"controls: {p[0]} set to {p[1]}: {c.Set(p[1].Split('&').Select(ControlInput.Parse).ToArray()) ?? "done"}");
        }
        if (Game.Launch.Get("PCONTROLREPLAY") is { Length: > 0 } replay)
            ForReplay(ctx, controls, replay == "file");
        int frame = 0;
        var turbo = Array.ConvertAll((Game.Launch.Get("PTURBO") ?? "0-0").Split('-'), int.Parse);
        Game.Events.Frame.Ended.Subscribe(_ =>
        {
            frame++;
            if (frame == 5)
                Told(ctx, controls);
            if (frame == turbo[0] || frame == turbo[1])
                Game.Controls.Turbo = frame == turbo[0];
            if (turbo[1] > 0 && (frame == turbo[0] + 5 || frame == turbo[1] + 5))
                ctx.Log($"controls: frame {frame} at {Environment.TickCount64} ms, turbo {Game.Controls.Turbo}, runs faster {Game.Controls.RunsFaster}");
        });
    }

    // Rupees that only a control held, a choice on a screen, or the mod's data give: a recording that forgets one of them differs.
    private static void ForReplay(ModContext ctx, Dictionary<string, ModControl> controls, bool data)
    {
        int n = 0;
        Game.Events.Frame.Ended.Subscribe(_ =>
        {
            n++;
            if (controls["journal"].IsHeld && Game.Memory.frame_counter % 4 == 0)
                Game.Link.Rupees++;
            if (ctx.FileData.Get("gifts", 0) > 0 && Game.Memory.frame_counter % 16 == 0)
                Game.Link.Rupees++;
            if (n % 60 == 0)
                ctx.Log($"controls: frame {n}, {Game.Link.Rupees} rupees, gifts {ctx.FileData.Get("gifts", 0)}");
        });
        controls["chord"].Pressed.Subscribe(() =>
        {
            var screen = new ProbeGift();
            screen.Closed += () =>
            {
                ctx.Log($"controls: frame {n}, the screen closed, {(screen.Chosen ? "chosen" : "nothing chosen")}");
                if (!screen.Chosen) return;
                if (data) ctx.FileData.Set("gifts", ctx.FileData.Get("gifts", 0) + 1);
                else Game.Link.Rupees += 100;
            };
            Game.Ui.Screens.Open(screen);
        });
    }

    private sealed class ProbeGift : ModHdScreen
    {
        public bool Chosen { get; private set; }
        private int _n;
        public override void Update(UiInput input)
        {
            if (++_n == 20) { Chosen = true; Close(); }
        }
        public override void Draw(UiPainter p) => p.Background();
    }

    private static string Names(IEnumerable<ControlInput> inputs) => string.Join(" + ", inputs.Select(i => i.Name)) is { Length: > 0 } s ? s : "nothing";

    private static void Told(ModContext ctx, Dictionary<string, ModControl> controls)
    {
        foreach (var c in Game.Controls.OfMods)
            ctx.Log($"controls: {c.Mod.Id}.{c.Id} '{c.Name}' keyboard {Names(c.Keyboard)}, controller {Names(c.Controller)}");
        foreach (var s in Enum.GetValues<GameShortcut>())
            ctx.Log($"controls: {s} keyboard {Names(Game.Controls.Shortcut(s, true))}, controller {Names(Game.Controls.Shortcut(s, false))}");
        ctx.Log($"controls: J kept for {Game.Controls.KeptFor(ControlInput.OfKey(Keys.J)) ?? "nothing"}, P for {Game.Controls.KeptFor(ControlInput.OfKey(Keys.P)) ?? "nothing"}, L3 for {Game.Controls.KeptFor(ControlInput.OfController("L3")) ?? "nothing"}, K for {Game.Controls.KeptFor(ControlInput.OfKey(Keys.K)) ?? "nothing"}");
        ctx.Log("controls: refused: " + string.Join(" / ",
            controls["journal"].Set() ?? "-", controls["journal"].Set(ControlInput.OfKey(Keys.F5)) ?? "-", controls["journal"].Set(Game.Controls.Keyboard(Buttons.A)) ?? "-",
            controls["journal"].Set(ControlInput.OfKey(Keys.U), ControlInput.OfController("A")) ?? "-", Game.Controls.SetShortcut(GameShortcut.SaveAndQuit, ControlInput.OfKey(Keys.U)) ?? "-",
            Game.Controls.SetShortcut(GameShortcut.Screenshot, ControlInput.OfKey(Keys.J)) ?? "-", Game.Controls.SetShortcut(GameShortcut.MenuBack, Game.Controls.Keyboard(Buttons.Up)) ?? "-",
            Game.Controls.Set(Buttons.Y, ControlInput.OfKey(Keys.J), out _) ?? "-"));
        // each shortcut set, read back, and put as it was
        foreach (var s in Enum.GetValues<GameShortcut>())
        {
            var was = Game.Controls.Shortcut(s, true).ToArray();
            bool own = s == GameShortcut.Turbo && Game.Controls.TurboIsLeftOfOne;
            var asked = s == GameShortcut.SaveAndQuit ? new[] { ControlInput.OfKey(Keys.N), ControlInput.OfKey(Keys.U) } : new[] { ControlInput.OfKey(Keys.N) };
            string why = Game.Controls.SetShortcut(s, asked);
            string now = Names(Game.Controls.Shortcut(s, true));
            if (was.Length == 0) Game.Controls.ClearShortcut(s, true); else Game.Controls.SetShortcut(s, was);
            ctx.Log($"controls: {s} set {why ?? "done"}, reads {now}, back to {Names(Game.Controls.Shortcut(s, true))}{(own ? " (its own key before)" : "")}");
        }
        ctx.Log($"mods: {string.Join(", ", Game.Mods.All.Select(m => m.Id + " " + m.Version))}; Probe runs {Game.Mods.IsRunning("probe")}, in version 99 {Game.Mods.IsRunning("Probe", new Version(99, 0))}, Nobody {Game.Mods.Find("Nobody") != null}");
        ctx.Log($"controls: keyboard active {Game.Controls.KeyboardActive}, controllers active {Game.Controls.ControllersActive}, touch {Game.Controls.HeldByTouch}");
    }

    private static void Words(ModContext ctx)
    {
        int bad = 0, n = 0;
        foreach (Keys k in Enum.GetValues<Keys>())
            if (ControlInput.OfKey(k) is { } key)
            {
                n++;
                if (!key.Equals(ControlInput.Parse(key.Word))) { bad++; ctx.Log($"words: {k} '{key.Word}' read back as {ControlInput.Parse(key.Word)?.Name ?? "nothing"}"); }
            }
        foreach (string name in new[] { "A", "B", "X", "Y", "Back", "Start", "Guide", "L1", "R1", "Lb", "Rb", "L2", "R2", "Lt", "Rt", "L3", "R3", "DpadUp", "DpadLeft", "LsUp", "LsLeft", "RsDown", "RsRight" })
            if (ControlInput.OfController(name) is { } pad)
            {
                n++;
                if (!pad.Equals(ControlInput.Parse(pad.Word)) || !pad.Equals(ControlInput.OfController(pad.ControllerName))) { bad++; ctx.Log($"words: {name} '{pad.Word}' not read back"); }
            }
            else
                ctx.Log($"words: no controller input named {name}");
        ctx.Settings.Set("probe.input", ControlInput.OfKey(Keys.Tab));
        ctx.Settings.Set("probe.none", (ControlInput)null);
        ctx.Log($"words: {n} inputs, {bad} not read back; kept in the settings: {ctx.Settings.Get<ControlInput>("probe.input")?.Word}, none: {ctx.Settings.Get<ControlInput>("probe.none") == null}, nonsense: {ControlInput.Parse("Key Nonsense") == null} {ControlInput.Parse("J") == null} {ControlInput.Parse(null) == null}");
        ctx.Settings.Remove("probe.input");
        ctx.Settings.Remove("probe.none");
    }

    private static void Order(ModContext ctx)
    {
        var called = new List<string>();
        var tokens = new List<IDisposable>();
        foreach (var (name, order) in new[] { ("n1", HandlerOrder.Normal), ("last", HandlerOrder.Last), ("first1", HandlerOrder.First), ("early", HandlerOrder.Early), ("n2", HandlerOrder.Normal), ("late", HandlerOrder.Late), ("first2", HandlerOrder.First), ("n3", HandlerOrder.Normal) })
            tokens.Add(Game.Events.Frame.Ended.Subscribe(_ => called.Add(name), order));
        int frame = 0;
        IDisposable end = null;
        end = Game.Events.Frame.Ended.Subscribe(_ =>
        {
            if (++frame == 1) { ctx.Log("order: " + string.Join(" ", called)); tokens[2].Dispose(); tokens[4].Dispose(); called.Clear(); }
            if (frame != 2) return;
            ctx.Log("order without first1 and n2: " + string.Join(" ", called));
            foreach (var t in tokens) t.Dispose();
            end.Dispose();
        }, HandlerOrder.Last);
    }

    // What A would do, told as it changes; and beside what the game did of it, eight frames after it is pressed.
    private static void WhatA(ModContext ctx)
    {
        LinkAction was = (LinkAction)(-1);
        Actor whom = null;
        int frame = 0, look = 0;
        string before = "";
        Game.Events.Frame.Ended.Subscribe(_ =>
        {
            frame++;
            byte[] copy = look == 0 && frame % 16 == 0 ? (byte[])Triforge.ZeldaGame.Ram.g_ram.Clone() : null;
            var now = Game.Link.ActionOfA;
            if (copy != null && !copy.AsSpan().SequenceEqual(Triforge.ZeldaGame.Ram.g_ram))
                ctx.Log($"AOF f{frame}: THE GAME WAS CHANGED by looking");
            var who = Game.Link.ActionTarget;
            if (now != was || who?.Name != whom?.Name)
                ctx.Log($"AOF f{frame} area {Game.Memory.overworld_screen_index & 0xff:x2} room {Game.Memory.dungeon_room_index:x4} at {Game.Link.X & 0x1ff:x3},{Game.Link.Y & 0x1ff:x3} {Game.Link.Facing}: {now}{(who != null ? " " + who.Name : "")}");
            if (look > 0 && --look == 0)
                ctx.Log($"AOF f{frame}: A was {before}; the game: action {Game.Memory.tile_action_index}, carrying {Game.Link.IsCarrying}, dash {Game.Memory.link_is_running}, module {Game.Memory.main_module_index:x2}, holds {Game.Memory.link_grabbing_wall}, item over his head {Game.Memory.link_pose_for_item}");
            if ((Game.Memory.filtered_joypad_L & 0x80) != 0 && look == 0)
                (before, look) = ($"{was}{(whom != null ? " " + whom.Name : "")}", 8);
            (was, whom) = (now, who);
        });
    }

    private static void Everywhere(ModContext ctx, int frame, int step)
    {
        int left = Game.Memory.BG2HOFS_copy2, top = Game.Memory.BG2VOFS_copy2, n = 0, wrong = 0;
        if (Game.World.IsIndoors)   // (a shopkeeper greets who comes near: let him say it first)
        {
            (Game.Memory.link_x_coord, Game.Memory.link_y_coord) = ((ushort)(left + 120), (ushort)(top + 112));
            for (int f = 0; f < 900 && (f < 60 || Game.Memory.main_module_index == 14); f++)
                Run(Game.Memory.main_module_index == 14 && f % 8 >= 4 ? 256 : 0);   // (A for his words only: it would buy)
        }
        var start = Z.ZeldaRtl.CaptureState();
        var counts = new SortedDictionary<string, int>();
        var where = new Dictionary<string, List<string>>();
        void Run(int buttons)
        {
            (Z.Sprite.AskedForA, Z.Sprite.WareTouched) = (-1, -1);
            Z.ZeldaRtl.RunFrame(buttons);
        }
        for (int y = top; y < top + 208; y += step)
            for (int x = left; x <= left + 240; x += step)
                for (int way = 0; way < 8; way += 2)
                {
                    Z.ZeldaRtl.RestoreState(start);
                    (Game.Memory.link_x_coord, Game.Memory.link_y_coord, Game.Memory.link_direction_facing) = ((ushort)x, (ushort)y, (byte)way);
                    Run(0);
                    if (Game.Memory.submodule_index != 0 || Game.Memory.main_module_index is not (7 or 9 or 11))
                    {
                        string gone = $"(left out: module {Game.Memory.main_module_index:x2} {Game.Memory.submodule_index:x2})";   // (put in a door's way, a hole...)
                        counts[gone] = counts.GetValueOrDefault(gone) + 1;
                        where.TryAdd(gone, new());
                        continue;
                    }
                    var told = Z.Player.WhatAWouldDo();
                    string who = told.Sprite >= 0 ? " " + (SpriteId)Z.Ram.sprite_type[told.Sprite] : "";
                    byte state = Game.Memory.link_player_handler_state;
                    string held = $"state {state} stopped {Game.Memory.link_incapacitated_timer} still {Game.Memory.flag_is_link_immobilized} aux {Game.Memory.link_auxiliary_state} hand {Game.Memory.link_item_in_hand} mode {Game.Memory.link_position_mode}";
                    Run(256);
                    string did = Did(state);
                    if (did == "nothing") { Run(256); did = Did(state); }
                    if (did == "nothing" && state == 4)   // (he swims faster only as he swims)
                    {
                        for (int f = 0; f < 6; f++) Run(16 << way / 2);
                        for (int f = 0; f < 2; f++) Run(256 | 16 << way / 2);   // (the buttons given are read the frame after)
                        did = Did(state);
                    }
                    bool right = told.What switch
                    {
                        Z.AWouldDo.Nothing => did == "nothing", Z.AWouldDo.Ask => did is "message" or "item", Z.AWouldDo.Read => did == "message",
                        Z.AWouldDo.Buy => did is "message" or "item" or "nothing", Z.AWouldDo.Open => did is "item" or "message" or "opened", _ => did == told.What.ToString(),
                    };
                    n++;
                    if (!right) wrong++;
                    if (!right && wrong == 1)
                        ctx.Log($"AOF first wrong at {x:x},{y:x} {(Facing)(way >> 1)}: ware {Z.Sprite.WareTouched} asked {Z.Sprite.AskedForA} message {Z.Ram.dialogue_message_index:x3} swim {Z.Ram.g_ram[0x34f]:x2}/{Z.Ram.link_maybe_swim_faster}/{Z.Ram.swimcoll_var7[0]}/{Z.Ram.swimcoll_var7[1]} v9 {Z.Ram.swimcoll_var9[0]} count {Z.Ram.swimming_countdown} sfx {Z.Ram.sound_effect_1:x2} moving {Z.Ram.link_flag_moving} state {Game.Memory.link_player_handler_state} flippers {Z.Ram.link_item_flippers}; sprites "
                            + string.Join(" ", Enumerable.Range(0, 16).Where(k => Z.Ram.sprite_state[k] != 0).Select(k => $"{k}:{Z.Ram.sprite_type[k]:x2}.{Z.Ram.sprite_subtype2[k]}@{Z.Sprite.Sprite_GetX(k):x},{Z.Sprite.Sprite_GetY(k):x} state {Z.Ram.sprite_state[k]} floor {Z.Ram.sprite_floor[k]}")));
                    if (!right && told.What == Z.AWouldDo.Open)
                    {
                        string after = "";
                        for (int f = 0; f < 6; f++) { after += $" f{f}: receipt {Z.Ram.item_receipt_method} item {Z.Ram.link_receiveitem_index} state {Game.Memory.link_player_handler_state} tile {Z.Ram.index_of_interacting_tile:x2} sfx {Z.Ram.sound_effect_1:x2} {Z.Ram.sound_effect_2:x2};"; Run(0); }
                        held += after;
                    }
                    string key = $"{(right ? "ok   " : "WRONG")} told {told.What}{who}, the game: {did}";
                    counts[key] = counts.GetValueOrDefault(key) + 1;
                    if (!where.TryGetValue(key, out var l)) where[key] = l = new();
                    if (!right && l.Count < 16) l.Add($"{x:x3},{y:x3} {(Facing)(way >> 1)} ({held})");
                }
        Z.ZeldaRtl.RestoreState(start);
        ctx.Log($"AOF everywhere f{frame} area {Game.Memory.overworld_screen_index & 0xff:x2} room {Game.Memory.dungeon_room_index:x4} indoors {Game.World.IsIndoors}: {n} places, {wrong} wrong");
        foreach (var (key, c) in counts)
            ctx.Log($"AOF   {c,5} {key} {string.Join("; ", where[key])}");
    }

    private static string Did(byte before) =>
        Game.Memory.main_module_index == 14 ? "message"
        : Enumerable.Range(0, 16).Any(k => Z.Ram.sprite_type[k] == 0x62 && Z.Ram.sprite_state[k] == 9 && Z.Ram.sprite_ai_state[k] != 0) ? "item"   // (the Master Sword comes out)
        : Game.Memory.link_player_handler_state == 17 ? "Dash" : (Game.Memory.link_state_bits & 0x80) != 0 ? "Lift"
        : Game.Memory.link_grabbing_wall != 0 ? "Grab" : Game.Memory.link_player_handler_state == 21 ? "item" : Game.Memory.link_player_handler_state != before ? "state " + Game.Memory.link_player_handler_state
        : Game.Memory.link_pose_for_item != 0 || Z.Ram.item_receipt_method != 0 ? "item" : before == 4 && Game.Memory.link_maybe_swim_faster != 0 ? "Swim" : "nothing";

    private sealed class ProbeHello : ModHdScreen
    {
        private readonly string _words;
        public ProbeHello(string words) { _words = words; }
        public override void Update(UiInput input) { if (input.Back) Close(); }
        public override void Draw(UiPainter p)
        {
            p.Background();
            p.Text(_words, 40 * p.S, 40 * p.S, UiTheme.Gold, UiTextSize.Title);
        }
    }
}
