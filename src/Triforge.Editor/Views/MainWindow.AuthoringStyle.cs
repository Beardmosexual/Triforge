using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal bool VanillaOnly => _project?.VanillaTilesOnly == true;
    private bool NativeAuthoringTile(int tile) => tile == -1 || tile >= 0 && BookMap.GameTile(tile) < _tiles.GameCount;
    private bool AllowedBrush(int[,] brush) => !VanillaOnly || brush.Cast<int>().All(NativeAuthoringTile);

    internal void SetAuthoringStyle(bool vanilla)
    {
        if (vanilla == VanillaOnly || _painting || PaintingOnMap || Shapes != null || _clipboardBusy) return;
        var step = Begin("Authoring style: " + (vanilla ? "Vanilla tiles only" : "Expanded"), new[] { "world" });
        _project.VanillaTilesOnly = vanilla;
        End(step);
        if (!AllowedBrush(_brush)) SetBrush(new[,] { { AreaGround(LookArea) } });
        if (vanilla && _tool == PaintTool.Surface) SetTool(PaintTool.Pencil);
        _recent.Clear();
        BuildPalette();
        _state.Text = (vanilla ? "Vanilla tiles only: new edits use native tiles. Corners may show seams. " : "Expanded painting enabled. ") +
            "Existing artwork retained; no map tiles converted. Ctrl+Z undoes the setting.";
    }

    private Control AuthoringStyleControl()
    {
        var mode = Combo(new[] { "Expanded (default)", "Vanilla tiles only" }, VanillaOnly ? 1 : 0);
        mode.Name = "AuthoringStyle";
        mode.SelectionChanged += (_, _) => { if (mode.SelectedIndex >= 0) SetAuthoringStyle(mode.SelectedIndex == 1); };
        var panel = new StackPanel { Spacing = 4, Margin = new Thickness(4, 2, 4, 6) };
        panel.Children.Add(Head("Tile style")); panel.Children.Add(mode);
        var neighbors = new CheckBox { Content = "Show neighboring edges · N", IsChecked = _showBeside };
        neighbors.IsCheckedChanged += (_, _) => SetBesideView(neighbors.IsChecked == true);
        panel.Children.Add(neighbors);
        var library = new Button { Content = "All-game tile library…", HorizontalAlignment = HorizontalAlignment.Stretch };
        library.Click += (_, _) => _ = OpenTileLibrary(); panel.Children.Add(library);
        panel.Children.Add(Muted(VanillaOnly ? "Retain existing expanded tiles. New edits use native tiles; corner seams are possible." :
            "Original blends, biomes, Paint Shapes and Paint with tools."));
        if (VanillaOnly)
        {
            var generate = new Button { Content = "Preview native field…", HorizontalAlignment = HorizontalAlignment.Stretch };
            generate.Click += (_, _) => StartNativeField(); panel.Children.Add(generate);
        }
        return panel;
    }

    private void StartNativeField()
    {
        if (!OpenPaints || UpperPainting || Shapes != null) return;
        StartPaint("Native field");
        Shapes?.PreviewNativeField();
    }

    internal sealed partial class ShapeWindow
    {
        internal void PreviewNativeField()
        {
            Material.SelectedItem = "Native field";
            _instant.IsChecked = false;
            _mask = (from y in Enumerable.Range(0, _height) from x in Enumerable.Range(0, _width) select new PixelPoint(x, y)).ToHashSet();
            Refresh();
        }

        private void PlanNativeField()
        {
            var reserved = _w._events.Select(e => new PixelPoint(e.X, e.Y)).ToHashSet();
            bool Keep(PixelPoint p) => reserved.Contains(p) || _protect.IsChecked == true && !_ground.Contains(_w.Painted[p.Y, p.X]);
            var floor = _local.Where(_w.NativeAuthoringTile).Prepend(_base).ToArray();
            foreach (var p in _mask.Where(p => !Keep(p)))
                Output[p] = new(floor[Noise(p.X, p.Y) % floor.Length], 0);
            var stamps = _trees.Concat(_shrubs).Where(_w.AllowedBrush).ToList();
            if (stamps.Count == 0) return;
            var occupied = new HashSet<PixelPoint>();
            foreach (var p in _mask.OrderBy(p => p.Y).ThenBy(p => p.X))
            {
                if (Noise(p.X, p.Y, 73) >= _density.Value * 5) continue;
                var stamp = stamps[Noise(p.X, p.Y, 19) % stamps.Count];
                var cells = (from y in Enumerable.Range(0, stamp.GetLength(0)) from x in Enumerable.Range(0, stamp.GetLength(1))
                    select new PixelPoint(p.X + x, p.Y + y)).ToArray();
                if (cells.Any(q => !_mask.Contains(q) || occupied.Contains(q) || Keep(q))) continue;
                foreach (var q in cells)
                {
                    occupied.Add(q);
                    int tile = stamp[q.Y - p.Y, q.X - p.X];
                    if (tile >= 0) Output[q] = new(tile, 0);
                }
            }
        }

        private int NativeCorner(ushort[] words)
        {
            // Whole native tile, same four collision attributes. Never synthesize a corner.
            var model = _w._tiles;
            int best = -1, score = -1;
            for (int t = 0; t < model.GameCount; t++)
            {
                int matches = 0;
                for (int q = 0; q < 4; q++)
                {
                    if (model.TypeOf(model.Square(t, q)) != model.TypeOf(words[q])) { matches = -1; break; }
                    if (model.Square(t, q) == words[q]) matches++;
                }
                if (matches > score) { best = t; score = matches; }
                if (score == 4) break;
            }
            if (best < 0) throw new InvalidOperationException("No native tile fits this corner's collision. Adjust the shape or switch to Expanded.");
            return best;
        }
    }
}
