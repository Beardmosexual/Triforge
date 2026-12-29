using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Triforge.Editor.Controls;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    // Keep the sample small even on 256 x 256 fields. Prefer a view near the center with
    // both scenery and clear ground to judge the effect against.
    internal Picture OverlaySample(int w, int h)
    {
        var source = _openPicture?.Picture;
        var result = new Picture(w, h);
        if (source == null || source.Width < w || source.Height < h)
        {
            for (int i = 0; i < w * h; i++)
            {
                result.Bgra[i * 4] = 67; result.Bgra[i * 4 + 1] = 49;
                result.Bgra[i * 4 + 2] = 39; result.Bgra[i * 4 + 3] = 255;
            }
            return result;
        }
        var top = _upperPic?.Width == source.Width && _upperPic.Height == source.Height ? _upperPic.Bgra : null;
        int cx = (source.Width - w) / 2, cy = (source.Height - h) / 2;
        int x0 = cx, y0 = cy, best = int.MaxValue;
        if (top != null)
        {
            for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                {
                    int left = Math.Clamp(cx + i * w / 2, 0, source.Width - w);
                    int y = Math.Clamp(cy + j * h / 2, 0, source.Height - h);
                    int cover = 0;
                    for (int r = 0; r < h; r += 4)
                        for (int col = 0; col < w; col += 4)
                            if (top[((y + r) * source.Width + left + col) * 4 + 3] > 0) cover++;
                    int score = Math.Abs(cover - w * h / 64) + 10 * (Math.Abs(i) + Math.Abs(j));
                    if (score < best) { best = score; x0 = left; y0 = y; }
                }
        }
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int pos = ((y0 + y) * source.Width + x0 + x) * 4, dst = (y * w + x) * 4;
                int a = top?[pos + 3] ?? 0;
                for (int c = 0; c < 3; c++)
                    result.Bgra[dst + c] = a == 0 ? source.Bgra[pos + c] :
                        (byte)((top[pos + c] * a + source.Bgra[pos + c] * (255 - a)) / 255);
                result.Bgra[dst + 3] = 255;
            }
        return result;
    }

    internal sealed class OverlayEditor : StackPanel
    {
        private static readonly string[] Names =
        {
            "None", "Blowing leaves", "Cherry blossoms", "Fire embers", "Stardust",
            "Fungal spores", "Dust", "Fog", "Enchanted magic", "Wandering wisps", "Upward rain"
        };
        internal static string Label(FieldOverlay value) => value?.Enabled == true
            ? Names[(int)value.Kind]+(value.Stacked?" + "+Names[(int)value.Second]:"") : Names[0];
        internal static string Describe(FieldOverlay value) => value?.Enabled == true
            ? $"{Names[(int)value.Kind]} · {value.Amount}%"+
                (value.Stacked?$" + {Names[(int)value.Second]} · {value.SecondAmount}%":"") : Names[0];

        internal readonly ComboBox Choice, Second;
        internal readonly Slider Amount, Wind, Speed, SecondAmount;
        private readonly FieldOverlay _initial;
        internal event Action Changed;
        internal FieldOverlay Value
        {
            get
            {
                var result=new FieldOverlay((AtmosphereKind)Math.Max(0,Choice.SelectedIndex),
                    (int)Amount.Value,(int)Wind.Value,(int)Speed.Value);
                if(result.Enabled && Second.SelectedIndex>0 && Second.SelectedIndex!=Choice.SelectedIndex)
                    result=result with {Second=(AtmosphereKind)Second.SelectedIndex,SecondAmount=(int)SecondAmount.Value};
                // Opening properties or changing music must not pin a generated sky.
                return _initial?.FromBiome==true && _initial with {FromBiome=false}==result?_initial:result;
            }
        }

        internal OverlayEditor(Window window, FieldOverlay value, Picture baseImage, bool current)
        {
            value ??= new FieldOverlay();
            _initial=value;
            Spacing = 5;
            Choice = new ComboBox
            {
                ItemsSource = Names, SelectedIndex = value.Enabled ? (int)value.Kind : 0,
                HorizontalAlignment = HorizontalAlignment.Stretch, MinWidth = 218
            };
            Children.Add(Choice);
            Second=new ComboBox{ItemsSource=Names,SelectedIndex=value.Stacked?(int)value.Second:0,
                HorizontalAlignment=HorizontalAlignment.Stretch};
            var pair=new DockPanel{Children={
                Docked(new TextBlock{Text="Second effect",Margin=new Thickness(0,0,10,0),
                    Foreground=Ui.Muted,VerticalAlignment=VerticalAlignment.Center},Dock.Left),Second}};
            Children.Add(pair);
            bool compact = baseImage.Width < 144;
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = compact ? 12 : 20 };
            var settings = new StackPanel { Width = compact ? 196 : 246, Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
            Slider Add(string label, int min, int max, int initial, Func<int, string> format)
            {
                var slider = new Slider
                {
                    Minimum = min, Maximum = max, Value = Math.Clamp(initial, min, max), Height = 32,
                    IsSnapToTickEnabled = true, TickFrequency = 5, SmallChange = 5, LargeChange = 20
                };
                var number = new TextBlock { Text = format((int)slider.Value), Foreground = Ui.Gold };
                slider.ValueChanged += (_, _) => { number.Text = format((int)slider.Value); Changed?.Invoke(); };
                settings.Children.Add(new DockPanel { Children =
                {
                    Docked(number, Dock.Right), new TextBlock { Text = label, Foreground = Ui.Muted }
                } });
                settings.Children.Add(slider);
                return slider;
            }
            Amount = Add("Amount", 5, 100, value.Amount, n => n + "%");
            SecondAmount = Add("Second amount", 5, 100, value.Stacked?value.SecondAmount:30, n => n + "%");
            var secondLabel=settings.Children[^2];
            Wind = Add("Wind", -100, 100, value.Wind, n => n == 0 ? "Calm" : n < 0 ? $"← {-n}%" : $"{n}% →");
            Speed = Add("Speed", 25, 200, value.Speed, n => n + "%");
            row.Children.Add(settings);
            int w = baseImage.Width, h = baseImage.Height;
            var picture = new Picture(w, h);
            var bitmap = Bitmaps.From(baseImage);
            var image = new Image { Source = bitmap, Width = w * 2, Height = h * 2 };
            RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.None);
            ToolTip.SetTip(image, current ? "Live preview on this map." : "Live preview on a sample background.");
            row.Children.Add(new Border { BorderBrush = Ui.Muted, BorderThickness = new Thickness(1), Child = image });
            Children.Add(row);
            var fx = new FieldAtmosphere();
            var clock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1000.0 / 30) };
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            void Draw()
            {
                fx.Render(w, h, Value, elapsed.ElapsedMilliseconds * 60 / 1000);
                baseImage.Bgra.CopyTo(picture.Bgra, 0);
                for (int y = 0; y < h; y++) fx.Composite(picture.Bgra, y * w * 4, y);
                Bitmaps.Update(bitmap, picture, new PixelRect(0, 0, w, h));
                image.InvalidateVisual();
            }
            clock.Tick += (_, _) => Draw();
            void Refresh()
            {
                pair.IsVisible = row.IsVisible = Choice.SelectedIndex > 0;
                secondLabel.IsVisible=SecondAmount.IsVisible=Value.Stacked;
                if (row.IsVisible && IsLoaded) { Draw(); clock.Start(); }
                else clock.Stop();
            }
            Choice.SelectionChanged += (_, _) =>
            {
                if(Second.SelectedIndex==Choice.SelectedIndex || Choice.SelectedIndex<=0)Second.SelectedIndex=0;
                Refresh();
                Changed?.Invoke();
                if (row.IsVisible) Dispatcher.UIThread.Post(() => row.BringIntoView(), DispatcherPriority.Loaded);
            };
            Second.SelectionChanged+=(_,_)=>{
                if(Second.SelectedIndex>0 && Choice.SelectedIndex==Second.SelectedIndex){Second.SelectedIndex=0;return;}
                Refresh();Changed?.Invoke();
                if(SecondAmount.IsVisible)Dispatcher.UIThread.Post(()=>row.BringIntoView(),DispatcherPriority.Loaded);
            };
            Loaded += (_, _) => Refresh();
            Unloaded += (_, _) => clock.Stop();
            window.Closed += (_, _) => { clock.Stop(); image.Source = null; bitmap.Dispose(); };
            Refresh();
        }
    }

    private void RoomAtmosphere(EventWindow window, int room)
    {
        var page = window.Page("Screen overlay");
        if (_placesBroken)
        {
            page.Children.Add(EventWindow.Note("Restore the project's rooms file to edit indoor effects."));
            return;
        }
        var editor = new OverlayEditor(window, _places.Overlay(room), OverlaySample(128, 78), true);
        page.Children.Add(editor);
        var status = EventWindow.Note("Changes affect this room. Choose None to clear its overlay.");
        editor.Changed += () =>
        {
            _places.SetOverlay(room, editor.Value);
            status.Text = "Editing this room only.";
        };
        if (_places.Room(room) is { } r && _places.Place(r.Place) is { } place)
        {
            var rooms = _places.Rooms.Where(other => other.Place == place.Id).Select(other => other.Id).ToArray();
            if (rooms.Length > 1)
            {
                var all = new Button { Content = $"Copy overlay to all {rooms.Length} rooms", Name = "CopyRoomOverlay" };
                ToolTip.SetTip(all, $"Replace each room’s overlay throughout {place.Name}. Cancel discards unapplied changes.");
                all.Click += (_, _) =>
                {
                    var value = editor.Value;
                    foreach (int id in rooms) _places.SetOverlay(id, value);
                    status.Text = $"{OverlayEditor.Describe(value)} for all {rooms.Length} rooms in {place.Name}.";
                };
                page.Children.Add(all);
            }
        }
        page.Children.Add(status);
    }
}
