using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;
using Triforge.Modding;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    private static void EnemyStudioTest(MainWindow w, string folder, string assets, Action<string> log)
    {
        void Check(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException("Enemy Studio: " + name);
            log("PASS Enemy Studio " + name);
        }
        void Settle(int steps = 8)
        {
            for (int i = 0; i < steps; i++) Pump(Task.Delay(25));
        }

        const int octorok = 0x08, health = 20;
        int variant = 0;
        bool keep = false;
        w.TestDatabaseWindow = win =>
        {
            win.Show(); Settle(20);
            var model = win.SpritesModel;
            SpriteEntry Original() => model.All.Single(s => s.Id == octorok);
            SpriteEntry Copy() => model.Variants.Single(s => s.Variant == variant);
            Check(model.Variants.Count == 0 && !Original().Changed, keep ? "Cancel restored original" : "clean fixture");
            int initial = Original().Health;
            win.ShowCategory("Enemies"); Settle();
            Pump(win.ChooseSprite(Original())); Settle();
            var button = win.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "OpenEnemyStudio");
            button.BringIntoView(); Settle();
            var point = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), win).Value;
            win.MouseDown(point, MouseButton.Left);
            win.MouseUp(point, MouseButton.Left);
            Control Panel() => win.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.Name == "EnemyStudioPanel" && c.IsEffectivelyVisible);
            for (int i = 0; i < 60 && Panel() == null; i++) Settle(2);
            Check(Panel() != null && model.Variants.Count == 1, "opens the new variant in the studio");
            variant = model.Variants.Single().Variant;
            Check(Copy().Id == octorok && Copy().Health == initial && Copy().Name != Original().Name, "copies Octorok");
            var hp = Panel().GetVisualDescendants().OfType<NumericUpDown>().Single(c => c.Name == "EnemyHealth");
            hp.Value = health; Settle(); win.Checkpoint();
            Check(Copy().Health == health && !Original().Changed, "health changes only on the copy");
            if (!keep) { win.Close(); return; }


            Pump(win.Undo()); Settle();
            Check(Copy().Health == initial && !Original().Changed, "undo keeps the copy");
            Pump(win.Redo()); Settle();
            Check(Copy().Health == health && !Original().Changed, "redo preserves original");
            Pump(win.ChooseSprite(Copy())); Settle();
            win.TestDetailTab("Enemy Studio"); Settle();
            T Field<T>(string name) where T : Control =>
                Panel().GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
            Field<NumericUpDown>("EnemySpeed").Value = 150;
            Field<NumericUpDown>("EnemySize").Value = 175;
            Field<ComboBox>("EnemyDamage").SelectedIndex = 3;
            Field<ComboBox>("EnemyPrize").SelectedIndex = 4;
            win.TestOwnColour(3, 0x7c00); Settle(); win.Checkpoint();
            bool Tuned() => Copy() is { Speed: 150, Size: 175, Damage: 3, Prize: 4, Health: health } && Copy().Colors?[2] == 0x7c00;
            Check(Tuned() && !Original().Changed, "combat, palette and prize pack isolated");
            Snap(win, Path.Combine(folder, "enemy-studio.png"));
            Field<Button>("EnemyReset").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Settle();
            Check(Copy().Health == initial && Copy().Speed == 100 && Copy().Size == 100 &&
                Copy().Prize == Original().Prize && Copy().Damage == Original().Damage && Copy().Colors?[2] == 0x7c00, "reset keeps palette");
            Pump(win.Undo()); Settle();
            Check(Tuned(), "undo reset in one step");
            Pump(win.ChooseSprite(Copy())); Settle();
            win.TestDetailTab("Enemy Studio"); Settle();
            Field<Button>("OpenEnemyStudio").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Settle();
            Field<NumericUpDown>("EnemyHealth").Value = 7;
            win.TestOwnColour(3, 0x001f); Settle(); win.Checkpoint();
            var other = model.Variants.Single(v => v.Variant != variant);
            Check(other.Health == 7 && other.Colors?[2] == 0x001f && Tuned() && !Original().Changed, "two independent copies");
            win.Accept();
        };
        try
        {
            Pump(w.EditDatabase()); Settle();
            keep = true;
            Pump(w.EditDatabase()); Settle();
        }
        finally { w.TestDatabaseWindow = null; }

        Check(w.Save(), "saved");
        var path = Path.Combine(Path.GetDirectoryName(assets), "zelda3_database.json");
        var db = GameDatabase.FromJson(File.ReadAllText(path));
        Check(db.Variants?.GetValueOrDefault(variant.ToString()) is { Base: octorok, Health: health, Speed: 150, Size: 175, Damage: 3, Prize: 4 } stored && stored.Colors?[2] == 0x7c00, "reopened variant");
        Check(db.Variants.Count == 2 && db.Variants.Values.Any(v => v.Health == 7 && v.Colors?[2] == 0x001f), "second copy saved");
        Check(!db.Sprites.ContainsKey(GameDatabase.Key(octorok)), "no base sprite override on disk");
    }
}
