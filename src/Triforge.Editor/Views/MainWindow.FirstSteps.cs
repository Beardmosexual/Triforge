using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Triforge.Editor.Engine;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    private Control InspectorContext()
    {
        var name = new TextBlock { Foreground = Ui.Gold, TextWrapping = TextWrapping.Wrap };
        name.Bind(TextBlock.TextProperty, _where.GetObservable(TextBlock.TextProperty));
        var selection = new Button { Content = "Selection" };
        var map = new Button { Content = "Map details" };
        selection.Click += (_, _) => ShowTab(SideTab.Edit);
        map.Click += (_, _) => ShowTab(SideTab.Map);
        return new StackPanel
        {
            Margin = new Thickness(12, 6), Spacing = 6,
            Children =
            {
                name,
                new WrapPanel { ItemSpacing = 6, Children = { selection, map } }
            }
        };
    }

    private bool CanGuideEdit => _open?.Kind == MapKind.Field && !_worldBroken && TerrainTools;
    private Action _endPractice, _practiceChanged;

    // Observe the normal journal. The guide never adds, replays or discards edits.
    internal void StartFirstSteps()
    {
        _endPractice?.Invoke();
        if (_paintBar.Parent is not DockPanel root) return;
        var hint = new TextBlock { Name = "FirstEditHint", TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Foreground = Ui.Cream };
        var skip = new Button { Content = "End guide", Classes = { "flat" }, Padding = new Thickness(8, 4) };
        var row = new DockPanel { Children = { Docked(skip, Dock.Right), hint } };
        var bar = new Border { Background = Ui.Island2, Child = row, Padding = new Thickness(10, 4) };
        root.Children.Insert(0, Docked(bar, Dock.Top));
        long baseline = Position;
        var startMap = _open;
        Step change = null;
        bool undone = false;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        void Stop()
        {
            timer.Stop();
            root.Children.Remove(bar);
            _endPractice = _practiceChanged = null;
        }
        string Prompt()
        {
            if (startMap != _open)
            {
                startMap = _open;
                baseline = Position;
                change = null;
                undone = false;
            }
            if (!TerrainTools) return "Enable Paint and Generate workflows in Tools to practice painting.";
            if (!CanGuideEdit) return "Open one of your outdoor maps or choose New map > Outside to practice. Your existing maps stay available.";
            skip.Content = "End guide";
            if (GeneratorsOpen) return "Press Esc to return to Stamp for this exercise.";
            if (Shapes != null)
            {
                if (Shapes.Instant && Position > baseline) return "Stroke applied. Choose Done to return to the map and practice undo.";
                if (Shapes.BuildWorkspace || Shapes.AreaGenerator) return "Finish this preview, then choose Paint for the exercise.";
                if (Shapes.HasDraft && !Shapes.Instant) return "Review the preview. Apply it to change the map, or cancel to leave the map alone.";
                return "Choose Dirt path and drag on open ground. " + (Shapes.Instant ? "Release to apply." : "Release to preview.");
            }
            if (change != null && !_journal.Contains(change)) { change = null; undone = false; }
            if (Position > baseline && _at > 0)
            {
                if (change != _journal[_at - 1])
                {
                    change = _journal[_at - 1];
                    baseline = Position - 1;
                    undone = false;
                }
                if (undone)
                {
                    skip.Content = "Finish";
                    return "Restored! Press F9 to play from the gold star with your edits. Ctrl+S saves the project.";
                }
                return $"Applied {change.Label}. Press Ctrl+Z to undo that edit.";
            }
            if (change != null && _at < _journal.Count && _journal[_at] == change)
            {
                undone = true;
                return "Undone. Press Ctrl+Y to restore your edit.";
            }
            baseline = Position;
            return _layer == EditLayer.Lower ? "Try a path on this map. Choose Paint, then Dirt path. This is a real edit you can undo." :
                "Select Lower layer (F5) to work on the ground.";
        }
        void Refresh()
        {
            if (bar.IsEffectivelyVisible && !_committingPaint && !_preparingPaint && !_painting) hint.Text = Prompt();
        }
        skip.Click += (_, _) => Stop();
        timer.Tick += (_, _) => Refresh();
        bar.DetachedFromVisualTree += (_, _) => timer.Stop();
        _endPractice = Stop;
        _practiceChanged = () => hint.Text = Prompt();
        Refresh();
        timer.Start();
    }
}
