using Avalonia;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Modding;
using PlaceType=Triforge.Modding.PlaceKind;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    // A house may share a bank with a dozen neighbours. Only its own low
    internal sealed partial class ShapeWindow
    {
        internal bool NightField=>_w._open?.Kind==MapKind.Field && _w._decor.WorldPairs?.Any(p=>p.Dark==_w._open.Id)==true;
        internal static void NightStone(uint[] pixels,int tone)
        {
            uint ink=Gem((tone%3) switch {0=>0x583878u,1=>0x204868u,_=>0x702848u});
            for(int i=0;i<pixels.Length;i++)
            {
                uint p=pixels[i];
                if(p>>24==0)continue;
                int r=(int)(p&255),g=(int)(p>>8&255),b=(int)(p>>16&255),v=(r*3+g*6+b)/10;
                if(v<28)continue;
                pixels[i]=r>195 && g>126 && b<102?
                    Tint(p,Gem(0x78fff0),76):
                    Tint(Shade(p,93),v<65?Gem(0x181028):v>167?Gem(0x98a0d8):ink,v<65?38:48);
            }
        }
    }
}
