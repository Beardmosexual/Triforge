using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Triforge.Editor.Controls;
using Triforge.Editor.Engine;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class OverviewPanel
    {
        internal readonly ToggleButton StampTiles = new() { Content = "Stamp tiles", Name = "OverviewStampTiles" };
        internal readonly ComboBox TileScope = new() { ItemsSource = new[] { "Selected map", "All visible maps" }, SelectedIndex = 0, Width = 152 };
        private Step _tileStroke;
        private Sheet _tileScope;
        private readonly Dictionary<int, int[,]> _worldBrushes = new();
        private readonly HashSet<Sheet> _tileTouched = new();
        internal Task TileCommit = Task.CompletedTask;

        private void AddTilePainting(Panel bar)
        {
            bar.Children.Add(StampTiles); bar.Children.Add(TileScope);
            ToolTip.SetTip(StampTiles, "Paint with the tile or whole stamp chosen in Map. One stroke is one Undo. Lower tile layer only.");
            StampTiles.IsCheckedChanged += (_, _) =>
            {
                if (StampTiles.IsChecked == true)
                {
                    MoveMaps.IsChecked = false;
                    View.BeginStroke = BeginWorldTiles; View.DragStroke = PaintWorldTiles; View.EndStroke = FinishWorldTiles;
                }
                else
                {
                    FinishWorldTiles();
                    View.BeginStroke = null; View.DragStroke = null; View.EndStroke = null;
                }
                _status.Text = "Stamp with the current Map brush. Scope controls which maps may change. Right/middle drag pans; scroll zooms. Ctrl+Z undoes the stroke.";
            };
        }

        internal bool BeginWorldTiles(PixelPoint p, bool right)
        {
            if (StampTiles.IsChecked != true || right || View.Moving || !TileCommit.IsCompleted || _tileStroke != null) return false;
            if (_owner.Shapes != null || _owner._painting || _owner._gate.CurrentCount == 0 || _owner.EventsOn || _owner.UpperPainting || !_owner.OpenPaints)
            { _status.Text = "Finish the current tool and choose a lower-layer tile brush in Map first."; return true; }
            _tileScope = TileScope.SelectedIndex == 0 ? View.Selected ?? SheetAt(p.X, p.Y) : null;
            if (TileScope.SelectedIndex == 0 && _tileScope == null)
            { _status.Text = "Select a map before painting with Selected map scope."; return true; }
            var maps = View.World.Maps.Where(s => s.Node?.Kind is MapKind.Area or MapKind.Field && (_tileScope == null || s == _tileScope)).ToList();
            _worldBrushes.Clear(); _tileTouched.Clear();
            try
            {
                foreach (var sheet in maps)
                {
                    int key = KeyOf(sheet);
                    _worldBrushes[key] = _owner.BrushForMap(key);
                    if (!_owner._work.ContainsKey(key)) _owner._work[key] = _owner.LoadTiles(key);
                }
                _tileStroke = _owner.Begin("World Overview tile stroke", _worldBrushes.Keys.Select(k => $"tiles:{k}"), session: false);
                _owner._painting = true;
                PaintWorldTiles(p);
            }
            catch (Exception e)
            {
                var failed = _tileStroke; _tileStroke = null; _owner._painting = false;
                TileCommit = Restore();
                async Task Restore()
                {
                    if (failed != null) await _owner.Revert(failed);
                    _status.Text = "Tile stroke not applied: " + e.Message;
                }
            }
            return true;
        }

        private static int KeyOf(Sheet sheet) => sheet.Node.Kind == MapKind.Field ? FieldKey(sheet.Id) : sheet.Id;
        private Sheet SheetAt(double x, double y) => View.World.Maps.FirstOrDefault(s =>
            x >= s.Box.Left && x < s.Box.Right && y >= s.Box.Top && y < s.Box.Bottom);

        internal void PaintWorldTiles(PixelPoint p)
        {
            if (_tileStroke == null) return;
            int height = _owner._brush.GetLength(0), width = _owner._brush.GetLength(1);
            for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
            {
                var at = new Point(p.X + x, p.Y + y);
                // Map borders are half-open: the right/bottom edge belongs to the next map.
                var sheet = SheetAt(at.X, at.Y);
                if (sheet == null || _tileScope != null && sheet != _tileScope || sheet.Node == null) continue;
                int key = KeyOf(sheet);
                if (!_worldBrushes.TryGetValue(key, out var brush)) continue;
                int tile = brush[y, x]; if (tile < 0) continue;
                var tiles = _owner._work[key];
                int tx = (int)(at.X - sheet.Box.X), ty = (int)(at.Y - sheet.Box.Y);
                if (tx < 0 || ty < 0 || tx >= tiles.GetLength(1) || ty >= tiles.GetLength(0)) continue;
                if (tiles[ty, tx] == tile) continue;
                tiles[ty, tx] = tile; _tileTouched.Add(sheet);
                _owner._drawn.Remove(DrawnKey(key));
            }
            _status.Text = $"Painting {_tileTouched.Count} map(s) · Release to apply · Ctrl+Z restores the whole stroke";
        }

        internal void FinishWorldTiles()
        {
            if (_tileStroke == null) return;
            var step = _tileStroke; _tileStroke = null;
            var touched = _tileTouched.ToArray();
            _owner._painting = false;
            TileCommit = Commit();
            async Task Commit()
            {
                try
                {
                    foreach (var sheet in touched)
                    {
                        int key = KeyOf(sheet); _owner.StoreTiles(key, _owner._work[key]);
                        step.Maps.Add(DrawnKey(key));
                    }
                    _owner.End(step);
                }
                catch (Exception e)
                {
                    await _owner.Revert(step);
                    _status.Text = "Tile stroke restored: " + e.Message;
                    return;
                }
                try
                {
                    int version = _version;
                    foreach (var sheet in touched)
                    {
                        var (art, mask) = await _read(sheet);
                        if (version != _version) break;
                        sheet.Release(); sheet.Image = Bitmaps.From(art); sheet.Mask = Bitmaps.From(mask); sheet.Coverage = mask;
                    }
                    View.InvalidateVisual();
                    _status.Text = $"Painted {touched.Length} map(s). Ctrl+Z restores the whole stroke.";
                }
                catch (Exception e)
                {
                    // The edit is already journaled; a thumbnail failure must not revert a committed step.
                    View.InvalidateVisual();
                    _status.Text = "Tiles saved; reopen World Overview to refresh previews. " + e.Message;
                }
            }
        }
    }
}
