using Avalonia;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class Continent
    {
        internal readonly int[] District;
        internal bool Regional=>District.Any(z=>z>0);
        internal const int Post=6, Landing=10;
        internal readonly HashSet<PixelPoint> Approaches=new();
        internal readonly Dictionary<PixelPoint,int> Faults=new();
    }
}
