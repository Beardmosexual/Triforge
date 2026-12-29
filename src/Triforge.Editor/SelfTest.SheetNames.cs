using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;

namespace Triforge.Editor;

/// <summary>
/// <c>--sheetnames</c>: the game's sheets by their names. Link's shields looked for in the database: found in Simple as in
/// Advanced, a click opens their sheet in the colours the game gives them; the shields' palette, a row each; the colours
/// chosen kept for each kind of sheet; every sheet named.
/// </summary>
internal static partial class SelfTest
{
    private static void SheetNames(MainWindow w, string folder, Action<string> Log)
    {
        void Settle(int k = 12) { for (int i = 0; i < k; i++) Pump(Task.Delay(25)); }
        void Check(string what, bool good, string seen = "") => Log($"sheetnames: {(good ? "OK" : "FAIL")}: {what}{(seen.Length > 0 ? " (" + seen + ")" : "")}");
        // the parts of sheet 0x5F: the fighter's shield, the fire shield, the mirror shield (three pictures of 16 x 16 each)
        var parts = new[] { ("the fighter's shield", 32, 0, 0), ("the fire shield", 80, 0, 1), ("the mirror shield", 0, 16, 2) };
        w.TestDatabaseWindow = win =>
        {
            var data = win.SheetsData;
            win.Show(); Settle(30);
            Check("every sheet of the game has a name of its own", data.Sprites.Concat(data.Scenery).All(s => s.Title.Length > 2 && s.Title != "Your own")
                && data.Sprites.Concat(data.Scenery).Where(s => s.Title != "Empty").GroupBy(s => (s.Kind, s.Title)).All(g => g.Count() == 1),
                string.Join(", ", data.Sprites.Concat(data.Scenery).Where(s => s.Title != "Empty").GroupBy(s => (s.Kind, s.Title)).Where(g => g.Count() > 1).Select(g => g.Key.Title)));

            // Simple: the shields' sheet and colours found; the search follows Advanced
            (int Sheet, int Colours) Found() => (win.TestHits.ToList().FindIndex(h => h.Title == "Link's swords and shields" && h.Where.StartsWith("Sheets")), win.TestHits.ToList().FindIndex(h => h.Title == "Shields" && h.Where == "Colours"));
            win.TestSearch("shield"); Settle(20);
            var f = Found();
            Check("Simple: \"shield\" finds the sheet and the colours", f.Sheet >= 0 && f.Colours >= 0, string.Join("; ", win.TestHits.Select(h => h.Title)));
            Check("the items with their apostrophe", win.TestHits.Any(h => h.Title == "Fighter's Shield") && !win.TestHits.Any(h => h.Title.StartsWith("Fighters")));
            Snap(win, Path.Combine(folder, "sheetnames_search.png"));
            int simple = win.TestHits.Count(h => h.Where.Contains("message 0x"));
            win.SetAdvanced(true); Settle(20);
            Check("the search made again as Advanced is chosen", simple == 0 && win.TestHits.Any(h => h.Where.Contains("message 0x")) && Found().Sheet >= 0);
            win.SetAdvanced(false); Settle(20);

            // a click on the sheet, from Simple
            win.TestGo(Found().Sheet); Settle(20);
            Check("a click opens it, in Advanced", win.CategoryShown == "Sheets" && win.Sheet == data.Sprites[0x5F] && win.TestAdvanced && win.TestRow == win.Sheet, $"{win.CategoryShown}, {win.Sheet?.Name}, row {win.TestRow?.Name}");
            Snap(win, Path.Combine(folder, "sheetnames_5f.png"));
            uint[] swords = data.Palettes.First(p => p.Name == "kPalette_Sword").Colors, shields = data.Palettes.First(p => p.Name == "kPalette_Shield").Colors;
            for (int g = 0; g < 4; g++)
            {
                win.TestGear(g); Settle(4);
                int shield = Math.Min(g, 2);
                var c = win.Colours();
                Check($"as in the game: {Engine.SheetNames.Gear[g].Name}", c.Skip(1).Take(3).SequenceEqual(swords.Skip(g * 3).Take(3).Select(x => x | 0xFF000000u)) && c.Skip(4).SequenceEqual(shields.Skip(shield * 4).Take(4).Select(x => x | 0xFF000000u)));
                if (g is 1 or 2) Snap(win, Path.Combine(folder, $"sheetnames_gear{g}.png"));
            }
            var sheet = data.Sprites[0x5F];
            foreach (var (name, x0, y0, _) in parts)
            {
                var n = new int[8];
                for (int y = 0; y < 16; y++) for (int x = 0; x < 48; x++) n[sheet.Indexes[(y0 + y) * 128 + x0 + x]]++;
                Check($"{name} is drawn with its four colours only", n[1] + n[2] + n[3] == 0 && n[4] > 0 && n[5] > 0 && n[6] > 0 && n[7] > 0, string.Join(" ", n));
            }

            // the colours kept for each kind of sheet
            win.TestSheet(data.Sprites[0x0C]); Settle(4);
            string sprites = win.TestColours;
            win.TestSheet(data.Scenery[0x4D]); Settle(4);
            string scenery = win.TestColours;
            Check("a scenery sheet in the scenery's colours, a sprite sheet in the sprites'", sprites.StartsWith("Sprites (extra 1)") && scenery.StartsWith("Overworld scenery"), sprites + " / " + scenery);
            Snap(win, Path.Combine(folder, "sheetnames_kakariko.png"));
            win.TestSheet(data.Sprites[0x6B]); Settle(4);
            Check("a sheet of 4 colours in the HUD's", win.TestColours.StartsWith("HUD"), win.TestColours);
            Snap(win, Path.Combine(folder, "sheetnames_hud.png"));
            win.TestSheet(data.Sprites[0x0D]); Settle(4);
            Check("back on a sprite sheet: its colours again, nothing of the gear's left in the list", win.TestColours == sprites && win.TestColoursCount == data.Palettes.Count + 1);
            win.TestSheet(data.Sprites[0x5E]); Settle(4);
            Check("back on the swords: the gear chosen before", win.TestColours.EndsWith(Engine.SheetNames.Gear[3].Name), win.TestColours);

            // the shields' palette: a row each, the preview as in the game; its picture saved and brought back, an old one too
            win.SetAdvanced(false);
            win.TestSearch("shield"); Settle(20);
            win.TestGo(Found().Colours); Settle(12);
            Check("a click opens the colours, in Advanced", win.CategoryShown == "Colours" && win.Palette?.Name == "kPalette_Shield" && win.TestAdvanced);
            win.TestColourIndex(5); Settle(8);
            Snap(win, Path.Combine(folder, "sheetnames_colours.png"));
            var pal = win.Palette;
            uint[] before = pal.Colors.ToArray();
            win.TestPaletteExportPath = Path.Combine(folder, "sheetnames_shields.png");
            Pump(win.ExportPalette());
            var (px, pw, ph) = DatabaseWindow.ReadPng(win.TestPaletteExportPath);
            win.TestColourIndex(6); win.TestTypeHex("#FF00FF"); Settle(4);
            bool changed = pal.Colors[6] != before[6];
            win.TestPaletteImportPath = win.TestPaletteExportPath;
            Pump(win.ImportPalette()); Settle(4);
            Check("their picture: a row a shield, brought back as it was", pw == 64 && ph == 48 && changed && pal.Colors.SequenceEqual(before), $"{pw} x {ph}");
            string old = Path.Combine(folder, "sheetnames_oldrow.png");
            int wide = DatabaseWindow.RowLength(pal.Colors.Length) * 16;
            var line = new uint[wide * 16];
            for (int i = 0; i < line.Length; i++) { int k = i % wide / 16; line[i] = k >= before.Length ? 0 : k == 6 ? 0xFF0000FFu : before[k] | 0xFF000000u; }
            SavePng(old, line, wide, 16);
            win.TestPaletteImportPath = old;
            Pump(win.ImportPalette()); Settle(4);
            Check("a picture of an older editor (one row) is read too", pal.Colors[6] == (0xFF0000FFu & 0xFFFFFFu | pal.Colors[6] & 0xFF000000u) && pal.Colors[5] == before[5], $"{pal.Colors[6]:X8}");
            win.TestSheet(data.Sprites[0x5F]); win.TestGear(1); Settle(4);
            Check("the sheet shows the colour changed", win.Colours()[6] == (pal.Colors[6] | 0xFF000000u));

            // a sheet painted from another page: opened as from the list
            win.SetAdvanced(false);
            win.TestPlaceArea(0x18); Settle(12);
            Snap(win, Path.Combine(folder, "sheetnames_places.png"));
            win.Close();
        };
        Pump(w.EditDatabase());
        w.TestDatabaseWindow = null;
    }

    // RGBA (0xAABBGGRR) pixels as a PNG
    private static void SavePng(string path, uint[] px, int w, int h)
    {
        var bmp = new Avalonia.Media.Imaging.WriteableBitmap(new Avalonia.PixelSize(w, h), new Avalonia.Vector(96, 96), Avalonia.Platform.PixelFormat.Rgba8888, Avalonia.Platform.AlphaFormat.Unpremul);
        using (var fb = bmp.Lock())
        {
            var row = new byte[w * 4];
            for (int y = 0; y < h; y++) { Buffer.BlockCopy(px, y * w * 4, row, 0, w * 4); System.Runtime.InteropServices.Marshal.Copy(row, 0, fb.Address + y * fb.RowBytes, w * 4); }
        }
        bmp.Save(path);
    }
}
