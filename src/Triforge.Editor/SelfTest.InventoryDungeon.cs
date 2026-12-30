using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;
using Triforge.Modding;
using Triforge.ZeldaGame;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    private static void InventoryDungeonTest(MainWindow w, string folder, Action<string> log)
    {
        int checks = 0;
        void Check(bool ok, string title)
        {
            if (!ok) throw new InvalidOperationException("Inventory and dungeon: " + title);
            log($"PASS Inventory and dungeon {++checks:00}: {title}");
        }
        void Settle() => Pump(Task.Delay(100));
        T Named<T>(Window window, string name) where T : Control => window.GetVisualDescendants().OfType<T>().Single(c => c.Name == name && c.IsEffectivelyVisible);
        void Click(Button button) { button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Settle(); }
        var field = Find(w.Maps, w.EmptyProject ? MapKind.Field : MapKind.Area, w.EmptyProject ? 1 : 0x2c);
        Pump(w.Open(field));
        Pump(w.EnterMapEvents()); Settle();
        int itemId = 0;
        try
        {
            w.TestDatabaseWindow = db =>
            {
                db.Show(); Settle();
                Click(Named<Button>(db, "NewInventoryItem"));
                Named<TextBox>(db, "InventoryItemName").Text = "Moon Charm";
                Settle();
                var model = w.SpritesModel.More.OwnItems.Single(i => i.Name == "Moon Charm");
                itemId = model.Id;
                Check(Named<ComboBox>(db, "InventoryItemAction").SelectedIndex == 0 && model.Does == "", "the new item is an optional-use inventory definition");
                Check(db.GetVisualDescendants().OfType<TextBlock>().Count(t => t.Text?.StartsWith("Moon Charm") == true) >= 2,
                    "typing the name refreshes the item preview and selected list row");
                Snap(db, Path.Combine(folder, "inventory-item.png"));
                Click(Named<Button>(db, "PlaceInventoryChest"));
            };
            Pump(w.EditDatabase("Items", 0)); Settle();
            Check(w.EventPlacementActive && itemId > 0 && w.ChosenEventTitle != "Chest · Moon Charm", "Place in a chest arms one placement on the current map");
            var tile = Enumerable.Range(15, 8).Select(x => new PixelPoint(x, 14)).First(t => !w.OpenEvents.Any(e => e.X == t.X && e.Y == t.Y));
            w.TestClickKitMap(tile); Settle();
            var chest = w.BookModel.Events.Single(e => e.X == tile.X && e.Y == tile.Y && e.Name == "Chest · Moon Charm");
            Check(!w.EventPlacementActive && chest.Pages[0].Commands.Any(c => c.Op == "ownitem" && c.Arg(0) == itemId && c.Arg(1) == 1)
                && chest.Pages[1].SelfSwitch == "A", "a map click places an editable one-time chest with the selected inventory reward");
            Pump(w.UndoStep(true)); Settle();
            Check(!w.BookModel.Events.Any(e => e.Id == chest.Id) && w.SpritesModel.More.OwnItems.Any(i => i.Id == itemId), "chest placement has its own undo step");
            Pump(w.UndoStep(false)); Settle();
            Check(w.BookModel.Events.Any(e => e.Id == chest.Id), "redo restores the placed chest");

            int room = w.TestMakePlace("Kit test room", 0, w.TestLooks(0).First().Room);
            Settle();
            var node = Find(w.Maps, MapKind.Room, room);
            Pump(w.Open(node)); Pump(w.EnterMapEvents()); Settle();
            Check(Named<Button>(w, "DungeonKitRewardChest").IsEnabled && Named<Button>(w, "DungeonKitDungeonTrap3").IsEnabled,
                "the room palette exposes a treasure chest and real dungeon traps");
            Snap(w, Path.Combine(folder, "dungeon-kit.png"));
            var trapTile = new PixelPoint(11, 10);
            var drop = w.TestDropDungeonKit(new(MainWindow.PlaceKind.DungeonTrap, (int)TrapKind.RollingBalls, "Rolling balls"), trapTile);
            Settle();
            Check(drop == (DragDropEffects.Copy, DragDropEffects.Copy)
                && w.RoomEventsModel.Sprites(room).Any(s => s.IsOverlord && s.Type == (int)TrapKind.RollingBalls && s.X == trapTile.X && s.Y == trapTile.Y),
                "dropping a trap on the map creates the native room trap at that tile");
            var occupied = w.TestDropDungeonKit(new(MainWindow.PlaceKind.DungeonTrap, (int)TrapKind.RoomCannons, "Room cannons"), trapTile);
            Check(occupied == (DragDropEffects.None, DragDropEffects.None) && w.RoomEventsModel.Sprites(room).Count(s => s.IsOverlord) == 1,
                "the drag target refuses a tile that already contains an event");
            Pump(w.UndoStep(true)); Settle();
            Check(!w.RoomEventsModel.Sprites(room).Any(s => s.IsOverlord), "drag placement can be undone like the existing room objects");
            Pump(w.UndoStep(false)); Settle();
            var before = w.RoomModel.Get(room);
            Check(Named<Button>(w, "DungeonKitBlock").IsEnabled && Named<Button>(w, "DungeonKitTorch").IsEnabled,
                "a project room can add obstacles even when the game's shared tables are full");
            var block = w.TestDropDungeonKit(new(MainWindow.PlaceKind.Block, 0, "Push block"), new PixelPoint(13, 12));
            for (int i = 0; i < 15 && w.RoomModel.Get(room).Blocks.Count == before.Blocks.Count; i++) Settle();
            Check(block.Drop == DragDropEffects.Copy && w.RoomModel.Get(room).Blocks.Count == before.Blocks.Count + 1,
                "dropping a push block uses the existing physical room object");
            Settle();
            Click(Named<Button>(w, "DungeonKitTorch"));
            w.TestClickKitMap(new PixelPoint(17, 12));
            for (int i = 0; i < 15 && w.RoomModel.Get(room).Torches.Count == before.Torches.Count; i++) Settle();
            Check(w.RoomModel.Get(room).Torches.Count == before.Torches.Count + 1, "click placement adds a lightable torch");
            Settle();
            w.TestChestRewardWindow = win =>
            {
                win.Show(); Settle();
                Check(Named<ComboBox>(win, "ChestInventoryReward").SelectedIndex >= 0, "the chest picker offers inventory item definitions by name");
                Snap(win, Path.Combine(folder, "chest-reward.png"));
                Check(win.TestOk() == null, "a chest can be accepted with its selected reward");
            };
            Click(Named<Button>(w, "DungeonKitRewardChest"));
            w.TestClickKitMap(new PixelPoint(15, 16)); Settle();
            var chestRoom = w.BookModel.Events.Single(e => e.Map == EventBook.MapKey(true, room) && e.Name == "Chest · Moon Charm");
            Check(chestRoom.Pages[0].Commands.Any(c => c.Op == "ownitem" && c.Arg(0) == itemId),
                "the room palette can place the same reusable item in another chest");
            Snap(w, Path.Combine(folder, "dungeon-kit-placed.png"));
            w.TestChestRewardWindow = null;

            w.TestDatabaseWindow = db =>
            {
                db.Show(); db.TestSelectOwnItem(itemId); Settle();
                Check(!Named<Button>(db, "RemoveInventoryItem").IsEnabled, "reward items referenced by chests cannot be removed accidentally");
                db.Close();
            };
            Pump(w.EditDatabase("Items", 0)); Settle();
            Check(w.Save(), "the room kit and inventory item save together");
            var savedDb = GameDatabase.Read(w.DataPath);
            var savedChest = EventBook.Beside(w.DataPath).Events.Single(e => e.Id == chest.Id);
            Check(savedDb.OwnItems.Single(i => i.Id == itemId).Name == "Moon Charm" && savedChest.Pages.Count == 2,
                "the item definition and its chest reference survive writing the project");
            var savedRoom = RoomBook.Beside(w.DataPath).Room(room);
            byte[] sprites = Convert.FromHexString(savedRoom.Sprites);
            bool savedTrap = Enumerable.Range(0, (sprites.Length - 2) / 3).Any(i =>
                sprites[1 + i * 3] == trapTile.Y && sprites[2 + i * 3] == (0xe0 | trapTile.X) && sprites[3 + i * 3] == (int)TrapKind.RollingBalls);
            Check(savedRoom.Blocks.Count == before.Blocks.Count + 1 && savedRoom.Torches.Count == before.Torches.Count + 1
                && savedTrap, "the new room stores its push block, torch and trap in its own data");
            var runtime = GameEngine.Run(() => PlayInventoryChest(w.DataPath, savedChest, itemId));
            Pump(runtime);
            foreach (var (ok, title) in runtime.Result) Check(ok, title);
        }
        finally { w.TestDatabaseWindow = null; w.TestChestRewardWindow = null; }
        log($"Inventory and dungeon: {checks} passed");
    }

    private static List<(bool, string)> PlayInventoryChest(string assets, ScriptEvent chest, int itemId)
    {
        var results = new List<(bool, string)>();
        var snapshot = ZeldaRtl.CaptureState();
        var runner = MapEventRunner.Instance;
        Buttons previous = Buttons.None;
        void Frame(Buttons buttons = Buttons.None)
        {
            ZeldaRtl.RunFrame((int)runner.Filter(buttons, previous));
            previous = buttons;
            runner.AfterFrame(); TextRegistry.Instance.AfterFrame();
        }
        void Dismiss()
        {
            for (int f = 0; f < 400 && runner.Busy; f++) Frame(main_module_index == 0x0e && f % 18 == 0 ? Buttons.A : Buttons.None);
            Frame();
        }
        try
        {
            runner.Use(new()); sram_progress_indicator = 2;
            Game.World.ModWorlds.Warp(null, 0x2c, 18, 12);
            for (int f = 0; f < 400 && !(f > 44 && main_module_index == 9 && submodule_index == 0); f++) Frame();
            Game.Link.MaxHealth = Game.Link.Health = 160; link_player_handler_state = 0;
            foreach (var sprite in Game.Actors.Sprites.ToArray()) sprite.Remove();
            Frame(); Frame();
            GameDatabase.Apply(assets);
            ProjectItems.Give(itemId, false);
            chest.Map = "area:2C"; chest.X = 21; chest.Y = 12;
            var book = new EventBook { Events = [chest] };
            runner.Use(book);
            for (int i = 0; i < 12; i++) Frame();
            var box = runner.LookOf(chest.Id);
            if (box is not { IsAlive: true }) throw new InvalidOperationException("The chest event actor was not drawn.");
            void OpenChest()
            {
                Game.Link.X = box.X - 19; Game.Link.Y = box.Y;
                link_direction_facing = 6;
                Frame(); Frame(Buttons.A); Dismiss();
            }
            OpenChest();
            results.Add((ProjectItems.Has(itemId) && runner.SelfSwitch(chest.Map, chest.Id, 0) && !runner.Busy,
                "pressing A at the chest grants the actual inventory item, displays the reward, and records it as opened"));
            var held = Game.Items.Mods.Equipped;
            if (held is not ProjectItems.Item equipped || equipped.Number != itemId)
            {
                held = Game.Items.Mods.Types.Values.FirstOrDefault(i => i is ProjectItems.Item own && own.Number == itemId);
            }
            results.Add((held?.Icon is { } icon && icon.GetPixel(7, 7) != 0, "an item without imported art has a visible default inventory icon"));
            ProjectItems.Give(itemId, false);
            box = runner.LookOf(chest.Id);
            OpenChest();
            results.Add((!ProjectItems.Has(itemId) && runner.SelfSwitch(chest.Map, chest.Id, 0),
                "opening the same chest a second time does not pay its reward again"));
            return results;
        }
        finally { ProjectItems.Give(itemId, false); runner.Use(new()); ZeldaRtl.RestoreState(snapshot); }
    }
}
