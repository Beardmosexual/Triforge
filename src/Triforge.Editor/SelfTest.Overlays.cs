using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;
using Triforge.Modding;
using Triforge.Snes;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    private static void OverlayTest(MainWindow w, string folder, string assets, Action<string> log)
    {
        void Check(bool ok, string what)
        {
            log((ok ? "PASS " : "FAIL ") + what);
            if (!ok) throw new Exception(what);
        }
        void Wait() { for (int i = 0; i < 500 && (i < 8 || w.RoomBusy); i++) Pump(Task.Delay(15)); }
        void Press(Button b) { b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Wait(); }
        void Done(string caption) => Press(w.MapWindowShown.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == caption));
        int id = w.OpenNode.Id;
        MainWindow.OverlayEditor Properties(bool create = false)
        {
            Pump(create ? w.NewMapWindow(0) : w.FieldProperties(id)); Wait();
            return w.MapWindowShown.GetVisualDescendants().OfType<MainWindow.OverlayEditor>().Single();
        }
        Check(w.World.Map(id).Overlay == null && !w.World.ToJson().Contains("\"Overlay\""), "Old fields default to None and omit the setting");
        var fx = new FieldAtmosphere();
        byte[] Pixels(FieldOverlay options, int tick, bool hud = false)
        {
            const int width = 256, height = 224;
            byte[] result = new byte[width * height * 4];
            var layer = hud ? Enumerable.Repeat((ushort)0xf200, width).ToArray() : null;
            fx.Render(width, height, options, tick);
            for (int y = 0; y < height; y++) fx.Composite(result, y * width * 4, y, 15, layer);
            return result;
        }
        Check(Pixels(null, 0).All(x => x == 0) && Pixels(new((AtmosphereKind)999), 5).All(x => x == 0), "Missing and unknown effects are clear");
        var seen = new HashSet<string>();
        foreach (var kind in Enum.GetValues<AtmosphereKind>().Skip(1))
        {
            var opt = new FieldOverlay(kind, 70, -35, 110);
            var first = Pixels(opt, 50);
            Check(first.Any(v => v != 0) && seen.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(first))), kind + " has its own artwork");
            Check(!first.SequenceEqual(Pixels(opt, 109)) && first.SequenceEqual(Pixels(opt, 50)), kind + " animates deterministically");
            Check(!first.SequenceEqual(Pixels(opt with { Amount = 15 }, 50)), kind + " amount");
            Check(!first.SequenceEqual(Pixels(opt with { Wind = 75 }, 50)), kind + " wind");
            Check(!first.SequenceEqual(Pixels(opt with { Speed = 200 }, 50)), kind + " speed");
            Check(Pixels(opt, 50, true).All(v => v == 0), kind + " respects the HUD mask");
            var clone = w.World.Clone();
            clone.Map(id).Overlay = opt;
            Check(clone.Clone().Map(id).Overlay == opt, kind + " settings round trip");
        }
        var ppu = new Ppu { renderFlags = Ppu.kPpuRenderFlags_NewRenderer, extraLeftRight = 112, extraLeftCur = 91,
            extraRightCur = 37, extraBottomCur = 16, renderPitch = 480 * 4, brightness = 15, renderBuffer = new byte[480 * 240 * 4] };
        try
        {
            FieldAtmosphere.Use(new(AtmosphereKind.Fog, 100));
            Ppu.FieldEffect(ppu, 239);
            var line = ppu.renderBuffer.AsSpan(239 * 480 * 4);
            Check(!line[..(21 * 4)].ContainsAnyExcept((byte)0) && line[21 * 4] > 0 && line[404 * 4] > 0 &&
                !line[(405 * 4)..].ContainsAnyExcept((byte)0), "Fog reaches both edges of a wide map and preserves black margins");
            ppu.renderFlags = 0;
            ppu.bgBuffers[0][Ppu.kPpuExtraLeftRight + 13] = 0x200;
            Ppu.FieldEffect(ppu, 15);
            Check(ppu.renderBuffer[15 * 480 * 4 + 500] == 0 && ppu.renderBuffer[15 * 480 * 4 + 504] != 0, "Classic renderer protects HUD pixels and covers the world alongside");
        }
        finally { FieldAtmosphere.Use(null); }
        Check(Ppu.FieldEffect == null, "No overlay hook left on a plain map");

        // A disposable field, so the live sample and saved Test play have real terrain underneath.
        w.DecorModel.Depth.Clear();
        w.OpenGenerator();
        var generator = w.Shapes;
        Pump(generator.Pending);
        generator.Climate.SelectedIndex = 2;
        generator.MatchSky.IsChecked = false; // Exercise the manual, empty-overlay workflow.
        Pump(generator.Pending);
        Press(generator.ApplyButton); Pump(w.GeneratorCommit); Wait();
        var before = w.OpenTiles.Cast<int>().ToArray();
        var control = Properties();
        Check(control.Choice.SelectedIndex == 0, "None selected in properties");
        control.Choice.SelectedIndex = 7; Wait();
        Done("Cancel");
        Check(w.World.Map(id).Overlay == null, "Cancel discards the preview");
        control = Properties();
        control.Choice.SelectedIndex = 2; control.Amount.Value = 80; control.Wind.Value = -40; control.Speed.Value = 90;
        var snow = w.MapWindowShown.GetVisualDescendants().OfType<ToggleButton>().First(b => b.Content as string == "Snow");
        Press(snow); Wait();
        Snap(w.MapWindowShown, Path.Combine(folder, "properties.png"));
        Done("OK");
        var saved = new FieldOverlay(AtmosphereKind.Blossoms, 80, -40, 90);
        Check(w.World.Map(id).Overlay == saved && w.World.Map(id).Weather == 2, "Weather and overlay coexist");
        Check(w.OpenTiles.Cast<int>().SequenceEqual(before), "Overlay leaves the field intact");
        Pump(w.UndoStep(true)); Wait();
        Check(w.World.Map(id).Overlay == null, "Undo overlay");
        Pump(w.UndoStep(false)); Wait();
        Check(w.World.Map(id).Overlay == saved, "Redo overlay");
        control = Properties();
        Check(control.Value == saved, "Controls reopen with exact settings");
        control.Choice.SelectedIndex = 0;
        Done("OK");
        Check(w.World.Map(id).Overlay == null && w.World.Map(id).Weather == 2, "None removes the layer and leaves snow alone");
        Pump(w.UndoStep(true)); Wait();
        var m = w.World.Map(id);
        w.ChangeField(id, "Bloom", m.Folder, m.Width, m.Height, m.Look, m.Music, 0);
        Wait();
        Check(w.World.Map(id).Overlay == saved && w.World.Map(id).Weather == 0, "Rename and weather-only edit keep the overlay");
        if (Environment.GetCommandLineArgs().Contains("--overlay-reel")) OverlayReel(w.OverlaySample(176, 104), folder);
        int copy = w.CopyField(id); Wait();
        Check(w.World.Map(copy).Overlay == saved, "Duplicate keeps its own overlay");
        control = Properties(true);
        control.Choice.SelectedIndex = 3; Wait(); Done("Create");
        Check(w.World.Map(w.OpenNode.Id).Overlay?.Kind == AtmosphereKind.Embers && w.World.Map(id).Overlay == saved, "New map has independent embers");
        Check(w.Save(), "Save book");
        var reload = new MainWindow(new GameDataChoice("Test","",assets)) { Width = 1400, Height = 860 };
        reload.Show(); Pump(reload.Ready); Pump(reload.Open(reload.OpenNode)); Wait();
        Check(reload.World.Map(id).Overlay == saved && reload.World.Map(copy).Overlay == saved &&
            reload.World.Maps.Any(b => b.Overlay?.Kind == AtmosphereKind.Embers), "Reopen with separate effects on three maps");
        reload.Close();
    }

    private static void OverlayReel(Picture scene, string folder)
    {
        const int width = 176, height = 104;
        var fx = new FieldAtmosphere();
        var panel = scene.Bgra;
        for (int kind = 1; kind <= 8; kind++)
        {
            using var stream = File.Create(Path.Combine(folder, $"effect-{kind}.bgra"));
            byte[] copy = new byte[panel.Length];
            for (int frame = 0; frame < 90; frame++)
            {
                panel.CopyTo(copy, 0);
                fx.Render(width, height, new((AtmosphereKind)kind, 97, 52, 100), frame * 3);
                for (int y = 0; y < height; y++) fx.Composite(copy, y * width * 4, y);
                stream.Write(copy);
            }
        }
    }
}
