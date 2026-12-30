using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Triforge.Editor.Controls;

/// <summary>A local map view. Clicking chooses only the disposable test's start.</summary>
public sealed class EventMapPreview : Control
{
    public IImage Map { get; init; }
    public IImage Upper { get; init; }
    public IImage Actor { get; set; }
    public PixelPoint EventTile { get; set; }
    public PixelPoint? TestTile { get; set; }
    public IReadOnlyList<PixelPoint> Neighbors { get; init; } = Array.Empty<PixelPoint>();
    public event Action<PixelPoint> Picked;

    public EventMapPreview()
    {
        Height = 148;
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Cross);
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
    }

    private (Rect Source, Rect Display) View()
    {
        if (Map == null || Bounds.Width <= 0 || Bounds.Height <= 0) return default;
        double width = Math.Min(256, Map.Size.Width), height = Math.Min(128, Map.Size.Height);
        double x = Math.Clamp((EventTile.X + .5) * 16 - width / 2, 0, Map.Size.Width - width);
        double y = Math.Clamp((EventTile.Y + .5) * 16 - height / 2, 0, Map.Size.Height - height);
        double scale = Math.Min(Bounds.Width / width, Bounds.Height / height);
        return (new Rect(Math.Floor(x / 16) * 16, Math.Floor(y / 16) * 16, width, height),
            new Rect((Bounds.Width - width * scale) / 2, (Bounds.Height - height * scale) / 2, width * scale, height * scale));
    }

    internal PixelPoint? TileAt(Point point)
    {
        var (source, display) = View();
        if (display.Width <= 0 || !display.Contains(point)) return null;
        return new PixelPoint((int)((source.X + (point.X - display.X) * source.Width / display.Width) / 16),
            (int)((source.Y + (point.Y - display.Y) * source.Height / display.Height) / 16));
    }

    internal Point PointAt(PixelPoint tile)
    {
        var (source, display) = View();
        return new Point(display.X + ((tile.X + .5) * 16 - source.X) * display.Width / source.Width,
            display.Y + ((tile.Y + .5) * 16 - source.Y) * display.Height / source.Height);
    }

    internal void Pick(PixelPoint tile) => Picked?.Invoke(tile);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && TileAt(e.GetPosition(this)) is { } tile)
        { Pick(tile); e.Handled = true; }
    }

    public override void Render(DrawingContext context)
    {
        context.DrawRectangle(new SolidColorBrush(Color.Parse("#150d12")), null, new Rect(Bounds.Size));
        var (source, display) = View();
        if (display.Width <= 0) return;
        using var clip = context.PushClip(display);
        context.DrawImage(Map, source, display);
        if (Upper != null) context.DrawImage(Upper, source, display);
        foreach (var other in Neighbors)
            context.DrawEllipse(Brushes.Black, new Pen(Brushes.White, 1), PointAt(other), 3, 3);
        double tileSize = 16 * display.Width / source.Width;
        var at = PointAt(EventTile);
        var square = new Rect(at.X - tileSize / 2, at.Y - tileSize / 2, tileSize, tileSize);
        if (Actor != null)
        {
            // The actor image is already at its authored size in map pixels.
            // Auto-fitting every actor to one tile concealed size differences.
            double scale = display.Width / source.Width;
            context.DrawImage(Actor, new Rect(Actor.Size), new Rect(at.X - Actor.Size.Width * scale / 2,
                square.Bottom - Actor.Size.Height * scale, Actor.Size.Width * scale, Actor.Size.Height * scale));
        }
        context.DrawRectangle(null, new Pen(Brushes.Black, 4), square);
        context.DrawRectangle(null, new Pen(new SolidColorBrush(Color.Parse("#f2c17d")), 2), square);
        if (TestTile is { } start)
        {
            var point = PointAt(start);
            context.DrawEllipse(new SolidColorBrush(Color.Parse("#8fe39e")), new Pen(Brushes.Black, 2), point, 6, 6);
            context.DrawLine(new Pen(Brushes.Black, 1.5), point + new Vector(-3, 0), point + new Vector(3, 0));
            context.DrawLine(new Pen(Brushes.Black, 1.5), point + new Vector(0, -3), point + new Vector(0, 3));
        }
    }
}
