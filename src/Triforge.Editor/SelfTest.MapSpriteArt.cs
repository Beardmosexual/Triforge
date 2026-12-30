using Avalonia;
using Avalonia.Input;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;
using Triforge.Modding;
using Triforge.ZeldaGame;
using Sprite = Triforge.Api.Sprite;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    private sealed record MapSpriteArtCheck(SpriteId Type, bool Preview, bool Native, bool Art, bool Drawn, string Detail)
    {
        public bool Passed => SpritePlacementArt.IsHiddenTrap(Type) ? !Preview && Native && !Drawn
            : SpritePlacementArt.UseFieldFigure(Type) ? Preview && !Native && Drawn
            : Preview && Native && Art && Drawn;
    }

    private static void MapSpriteArtTest(MainWindow w, string folder, Action<string> log)
    {
        int field = w.MakeField("Sprite art test field", 0, 30, 30, 0x2c);
        Pump(w.Open(Find(w.Maps, MapKind.Field, field)));
        Pump(w.EnterMapEvents());
        var types = Enum.GetValues<HazardId>().Select(t => (SpriteId)t).Concat(
            [SpriteId.Buzzblob, SpriteId.KakarikoAdult, SpriteId.CrystalSwitch, SpriteId.Raven, SpriteId.PurpleChest, SpriteId.Cucco]).ToArray();
        var previews = new Dictionary<SpriteId, bool>();
        for (int i = 0; i < types.Length; i++)
        {
            var picture = w.SpritePreview((int)types[i]);
            Pump(picture);
            previews.Add(types[i], picture.Result != null);
            Drop(new(MainWindow.PlaceKind.Sprite, (int)types[i], types[i].ToString()), new(4 + i % 9 * 2, 4 + i / 9 * 2));
        }
        var map = EventBook.FieldKey(field);
        var variantIds = new Dictionary<int, (int Size, uint Color)>();
        w.TestDatabaseWindow = db =>
        {
            foreach (var type in new[] { SpriteId.AntiFairy2, SpriteId.KakarikoAdult, SpriteId.PurpleChest })
            {
                var model = w.SpritesModel;
                var variant = model.Duplicate(model.All.Single(s => s.Id == (int)type));
                variant.Name = $"Art check {type}";
                variant.Size = 180;
                variant.Colors = Enumerable.Repeat(0x7c1f, 15).ToArray();
                uint color = 0xffff00ffu;
                if (type == SpriteId.PurpleChest)
                {
                    color = 0xff00ffffu;
                    variant.Look = new LookModel { FrameWidth = 12, FrameHeight = 12, Otherwise = "Idle" };
                    variant.Look.Pictures.Add(Enumerable.Repeat(color, 144).ToArray());
                    variant.Look.Animations.Add(new() { Name = "Idle", Frames = [0], Times = [8] });
                }
                variantIds.Add(variant.Variant, (variant.Size, color));
            }
            db.Accept();
        };
        try { Pump(w.EditDatabase("Traps", 0)); }
        finally { w.TestDatabaseWindow = null; }
        int nextX = 10;
        foreach (int id in variantIds.Keys)
        {
            var variant = w.SpritesModel.Variants.Single(v => v.Variant == id);
            var picture = w.SpritePreview(variant.Id, id);
            Pump(picture);
            if (picture.Result == null) throw new InvalidOperationException($"Missing variant preview for {variant.Name}.");
            Drop(MainWindow.TrapBrush(variant), new(nextX++, 15));
        }
        int room = w.TestMakePlace("Sprite art test room", 0, w.TestLooks(0)[0].Room);
        Pump(w.Open(Find(w.Maps, MapKind.Room, room)));
        Pump(w.EnterMapEvents());
        SpriteId[] roomTraps = [SpriteId.RollerUpFirst, SpriteId.AntiFairy2, SpriteId.LaserEyeBottom];
        for (int i = 0; i < roomTraps.Length; i++)
            Drop(new(MainWindow.PlaceKind.Sprite, (int)roomTraps[i], roomTraps[i].ToString()), new(12 + i * 2, 10));
        Drop(new(MainWindow.PlaceKind.DungeonTrap, (int)TrapKind.RollingBalls, "Rolling balls"), new(11, 9));
        Drop(new(MainWindow.PlaceKind.DungeonTrap, (int)TrapKind.RoomCannons, "Room cannons"), new(15, 12));
        if (!w.Save()) throw new InvalidOperationException("Could not save the sprite art fixture.");
        var entries = EventBook.Beside(w.DataPath).Events.Where(e => e.Map == map).ToArray();
        if (entries.Length != types.Length + variantIds.Count) throw new InvalidOperationException("A drop did not survive saving and reopening.");
        var task = GameEngine.Run(() => AuditMapSpriteArt(w.DataPath, field, room, entries, roomTraps, previews, variantIds, folder));
        Pump(task);
        var (results, details) = task.Result;
        foreach (var r in results)
            log($"{(r.Passed ? "PASS" : "AUDIT")} Map sprite {r.Type} · preview {r.Preview}, native {r.Native}, art {r.Art}, drawn {r.Drawn}{r.Detail}");
        foreach (var (passed, detail) in details) log($"{(passed ? "PASS" : "AUDIT")} {detail}");
        if (results.Count != types.Length || results.Any(r => !r.Passed) || details.Any(r => !r.Passed))
            throw new InvalidOperationException($"Sprite art audit covered {results.Count} of {types.Length} base entries; {results.Count(r => !r.Passed) + details.Count(r => !r.Passed)} differed.");
        log($"Map sprite art: {results.Count + details.Count} passed (field {field:X}, room {room:X})");

        void Drop(MainWindow.PlaceBrush brush, PixelPoint tile)
        {
            if (w.TestDropPlacement(brush, tile) != (DragDropEffects.Copy, DragDropEffects.Copy))
                throw new InvalidOperationException($"The map refused the {brush.Name} drop.");
            for (int i = 0; i < 50 && !w.OpenEvents.Any(e => e.X == tile.X && e.Y == tile.Y); i++) Pump(Task.Delay(10));
            if (!w.OpenEvents.Any(e => e.X == tile.X && e.Y == tile.Y))
                throw new InvalidOperationException($"{brush.Name} did not appear on the map.");
        }
    }

    private static (List<MapSpriteArtCheck> Base, List<(bool Passed, string Detail)> Details) AuditMapSpriteArt(
        string path, int field, int room, ScriptEvent[] entries, SpriteId[] roomTraps,
        Dictionary<SpriteId, bool> previews, Dictionary<int, (int Size, uint Color)> variants, string folder)
    {
        var restore = ZeldaRtl.CaptureState();
        var runner = MapEventRunner.Instance;
        bool tracking = OamOwners.Track;
        var results = new List<MapSpriteArtCheck>();
        var details = new List<(bool Passed, string Detail)>();
        var started = new HashSet<Sprite>();
        void Frame()
        {
            GraphicsRegistry.Instance.BeginFrame();
            ZeldaRtl.RunFrame((int)runner.Filter(Buttons.None, Buttons.None));
            runner.AfterFrame(); TextRegistry.Instance.AfterFrame();
            foreach (var actor in Game.Actors.Sprites)
                if (actor is { IsAlive: true, ModType: null } && started.Add(actor)) SpriteFit.Check(actor);
            GraphicsRegistry.Instance.SortForDrawing();
        }
        void Check(bool passed, string detail) => details.Add((passed, detail));
        static bool BankMatches(Sprite actor, SpriteFrame preview)
        {
            int offset = Triforge.Snes.Ppu.AreaBank.ObjFirst - Triforge.Snes.Ppu.AreaBank.LowFirst;
            var bank = actor is { IsAlive: true } ? Triforge.ZeldaGame.Sprite.BankOf(actor.Slot) : null;
            return preview?.SpriteVram != null && bank != null &&
                bank.ObjChars.SequenceEqual(preview.SpriteVram.Skip(offset).Take(bank.ObjChars.Length)) &&
                bank.Colors.Skip(128).Take(128).SequenceEqual(preview.Colours.Take(128));
        }
        int CaptureVariantColor(string name, uint color)
        {
            int side = ZeldaRtl.Env.ppu.extraLeftRight, width = 256 + side * 2;
            var buffer = new byte[width * 240 * 4];
            ZeldaRtl.DrawPpuFrame(buffer, width * 4, Triforge.Snes.Ppu.kPpuRenderFlags_NewRenderer);
            var pixels = new uint[256 * 224];
            for (int y = 0; y < 224; y++)
            for (int x = 0; x < 256; x++)
            {
                int at = (y * width + x + side) * 4;
                pixels[y * 256 + x] = 0xff000000u | (uint)buffer[at + 2] | (uint)buffer[at + 1] << 8 | (uint)buffer[at] << 16;
            }
            Controls.Png.Write(Path.Combine(folder, name + ".png"), pixels, 256, 224);
            return pixels.Count(p => p == color);
        }
        try
        {
            OamOwners.Track = true;
            runner.Use(new());
            sram_progress_indicator = 2;
            GameDatabase.Apply(path);
            RoomBook.Apply(path);
            WorldBook.Apply(path);
            var world = WorldBook.WorldOf(field);
            Game.World.ModWorlds.Warp(world, world.AddExit(0, 15, 17), Facing.Up);
            for (int i = 0; i < 600 && !(main_module_index == 9 && submodule_index == 0 && i > 50); i++) Frame();
            foreach (var a in Game.Actors.Sprites.ToArray()) a.Remove();
            Game.Link.Health = Game.Link.MaxHealth = 160;
            link_player_handler_state = 0;
            Frame();
            var empty = ZeldaRtl.CaptureState();

            foreach (var entry in entries)
            {
                var page = entry.Pages[0];
                var type = (SpriteId)page.Sprite;
                try
                {
                    runner.Use(new());
                    ZeldaRtl.RestoreState(empty);
                    started.Clear();
                    var preview = DatabaseWindow.CardSpriteFrame((int)type);
                    entry.X = 15; entry.Y = 12;
                    runner.Use(new EventBook { Events = [entry] });
                    for (int i = 0; i < 5; i++) Frame();
                    var actor = runner.LookOf(entry.Id);
                    bool native = actor is { IsAlive: true } && actor.GameType == type;
                    bool same = native && BankMatches(actor, preview);
                    if (variants.TryGetValue(page.EnemyVariant, out var variant))
                    {
                        Frame(); Frame();
                        int colored = CaptureVariantColor(type + "-variant", variant.Color);
                        Check(actor is { IsAlive: true } && Math.Abs(actor.ActiveScale - variant.Size / 100.0) < .001 &&
                            (SpritePlacementArt.UseFieldFigure(type) ? !native : same) && colored >= 20,
                            $"Map variant {type} keeps its {variant.Size}% size and authored color in the game ({colored} pixels)");
                        continue;
                    }
                    bool drawn = false;
                    for (int i = 0; i < 24 && native && actor.IsAlive; i++)
                    {
                        Frame();
                        drawn |= OamOwners.Of.Contains((byte)(actor.Slot + 2));
                    }
                    string detail = "";
                    if (SpritePlacementArt.UseFieldFigure(type) && actor is { IsAlive: true } && EventActorType.LookOf(actor) == (int)type)
                    {
                        int drawStart = GraphicsRegistry.Instance.QueueMark;
                        EventActorType.Instance.Draw(actor);
                        drawn = GraphicsRegistry.Instance.QueueMark > drawStart;
                        detail = " · editable figure";
                    }
                    results.Add(new(type, previews[type], native, same, drawn, detail));
                    if (type is >= SpriteId.WallCannonLeft and <= SpriteId.WallCannonBottom ||
                        type is >= SpriteId.LaserEyeLeft and <= SpriteId.LaserEyeBottom)
                    {
                        int facing = type <= SpriteId.WallCannonBottom ? type - SpriteId.WallCannonLeft : type - SpriteId.LaserEyeLeft;
                        Check(native && preview?.Direction == facing && sprite_D[actor.Slot] == facing,
                            $"Map sprite {type} preview matches its native facing ({facing})");
                    }
                    if (type == SpriteId.AntiFairyCircle)
                    {
                        var group = Game.Actors.Sprites.Where(a => a.GameType == type && a.IsAlive).ToArray();
                        Check(group.Length == 4 && group.All(a => BankMatches(a, preview)), "All four outdoor Anti Fairies keep their circle and pictured graphics");
                    }
                    if (type == SpriteId.WallCannonLeft)
                    {
                        Sprite shot = null;
                        for (int i = 0; i < 64 && shot == null; i++)
                        {
                            Frame();
                            shot = Game.Actors.Sprites.FirstOrDefault(a => a.GameType == SpriteId.CannonTrooper && a.Maker == actor && a.IsAlive);
                        }
                        Check(BankMatches(shot, preview), "A wall cannon's actual projectile carries the cannon's graphics bank");
                    }
                }
                catch (Exception e)
                {
                    Check(false, $"Map sprite {type} could not be audited: {e.Message}");
                }
            }
            runner.Use(new());
            started.Clear();
            Game.World.Rooms.Enter(room, 14, 13);
            for (int i = 0; i < 600 && !(Game.World.IsIndoors && MapEventRunner.MapNow() == EventBook.MapKey(true, room) && submodule_index == 0 && i > 40); i++) Frame();
            foreach (var type in roomTraps)
            {
                var actor = Game.Actors.Sprites.FirstOrDefault(s => s.GameType == type && s.IsAlive);
                var preview = SpritePlacementArt.Reference(type, indoors: true)?.Frame;
                bool drawn = actor != null && OamOwners.Of.Contains((byte)(actor.Slot + 2));
                Check(drawn && BankMatches(actor, preview), $"Custom room {type} draws with the same donor art as its card");
            }
            var cannonball = SpritePlacementArt.Reference(SpriteId.Cannonball, indoors: true)?.Frame;
            bool rolling = false, cannon = false;
            for (int i = 0; i < 240 && (!rolling || !cannon); i++)
            {
                Frame();
                foreach (var ball in Game.Actors.Sprites.Where(a => a.GameType == SpriteId.Cannonball && a.IsAlive))
                {
                    if (!BankMatches(ball, cannonball) || !OamOwners.Of.Contains((byte)(ball.Slot + 2))) continue;
                    rolling |= ball.VelocityY > 0 && ball.X >> 4 == Game.World.Rooms.WorldX((RoomId)room, 11 * 16) >> 4;
                    cannon |= ball.VelocityX != 0 || ball.VelocityY < 0;
                }
            }
            Check(rolling, "The rolling-ball room mechanism draws its moving ball with the source graphics");
            Check(cannon, "The room cannon mechanism draws its moving shots with the source graphics");
        }
        finally
        {
            runner.Use(new());
            ZeldaRtl.RestoreState(restore);
            OamOwners.Track = tracking;
        }
        return (results, details);
    }
}
