using Avalonia;
using Triforge.Editor.Engine;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed record Facade(PixelPoint Door,uint[][] Art,int First)
    {
        internal bool Insets {get;init;}
        internal int[] RockMasks {get;init;}
    }
    private static readonly int[] FrontSizes=[12,8,6,4];
    internal static int FrontDepth(int size)=>size switch {12=>8,8=>6,6=>5,4=>3,_=>throw new ArgumentOutOfRangeException(nameof(size))};
    internal static int FrontWidth(uint[][] art)=>FrontSizes.Single(w=>w*FrontDepth(w)+2==art.Length);

    // Prefix counts keep suggesting and dragging on large fields inexpensive.
    internal static int[,] BlockSums(int w,int h,Func<int,int,bool> blocked)
    {
        var n=new int[h+1,w+1];
        for(int y=0;y<h;y++)
        {
            int row=0;
            for(int x=0;x<w;x++)
            {
                if(blocked(x,y))row++;
                n[y+1,x+1]=n[y,x+1]+row;
            }
        }
        return n;
    }
    private static bool FreeBox(int[,] sums,int x,int y,int right,int bottom)=>
        x>=0 && y>=0 && right<sums.GetLength(1) && bottom<sums.GetLength(0) &&
        sums[bottom,right]-sums[y,right]-sums[bottom,x]+sums[y,x]==0;

    internal static bool FitsFront(DungeonSite s,PixelPoint p,int w)
    {
        int l=p.X+1-w/2,t=p.Y-FrontDepth(w);
        // Leave a full walking circuit, including the two front corners.
        // Road tiles can be part of the circuit, never the foundation.
        return FreeBox(s.Obstacles,l-1,t-1,l+w+1,p.Y+2) &&
            FreeBox(s.Obstructions,l,t,l+w,p.Y) &&
            FreeBox(s.Obstructions,p.X,p.Y,p.X+2,p.Y+1);
    }
    internal static int BestFront(DungeonSite s,PixelPoint p)=>FrontSizes.FirstOrDefault(w=>FitsFront(s,p,w));

    internal sealed partial class ShapeWindow
    {
        // Reuse the project's castle towers, windows and sanctuary gable at
        // native scale. The six-wide shrine omits two interior bays.
        internal static uint[][] DungeonFront(Dictionary<(int,int),uint[]> parts,int width,Sanctum theme,int chapter)
        {
            int depth=FrontDepth(width),span=Math.Max(8,width);
            bool keep=width==12 && (theme==null || theme.Motif is "banner" or "chain" or "lava" or "stone" or "storm" or "shutter" or "eye");
            var h=new House(0,depth,span,depth,keep?2:3,1,2,0,"",0);
            var pixels=DrawBuilding(h,parts);
            if(width<span)
            {
                // Preserve the central arch and the outer buttresses. Crop
                // equally from the wings, within the same roof course.
                var slim=new uint[width*16*(depth+1)*16];
                for(int y=0;y<(depth+1)*16;y++)for(int x=0;x<width;x++)
                    Array.Copy(pixels,(y*span+(x==0?0:x==width-1?span-1:x+1))*16,slim,(y*width+x)*16,16);
                pixels=slim;
            }
            Heraldry(pixels,width,depth,theme,chapter,keep);
            if(theme?.Warped==true)NightStone(pixels,theme.Region);
            var art=new uint[width*depth+2][];
            foreach(var (x,y,i) in Panels(new(width/2-1,depth),width))
            {
                var tile=new uint[256];
                for(int j=0;j<16;j++)Array.Copy(pixels,((y*16+j)*width+x)*16,tile,j*16,16);
                if(tile.Any(c=>c>>24>=128))art[i]=tile;
            }
            return art;
        }

        // Cloth hangs from the outer masonry, leaving the opening and
        // windows legible. Match the enamel in the keystone to the cloth.
        private static void Heraldry(uint[] art,int width,int depth,Sanctum theme,int chapter,bool keep,bool buried=false)
        {
            int W=width*16,H=depth*16;
            uint ink=Gem(0x251c2c),brass=Gem(0xb87940),gold=Gem(0xffdc87),light=Gem(0xfff3cb);
            uint cloth=Gem(theme?.Motif switch
            {
                "lava" or "furnace"=>0xe34832u,"roots" or "bog"=>0x399559u,
                "tide" or "frost"=>0x309db4u,"storm" or "moon" or "eye"=>0x8655cdu,
                "chain" or "stone"=>0x586487u,"sun"=>0xe38c25u,"books"=>0x963873u,
                _=>(chapter%5) switch {0=>0xb63250u,1=>0x147e84u,2=>0x7447b6u,3=>0x386ebaU,_=>0x499049u}
            });
            void Dot(int x,int y,uint c)=>art[y*W+x]=c;
            int pin=buried?26:keep?24:width==6?8:16;
            foreach(int cx in new[]{pin,W-1-pin})
            {
                int y=H-(keep?42:32);
                for(int dx=-7;dx<=7;dx++)
                {
                    int a=Math.Abs(dx),end=(keep?31:24)-a;
                    for(int j=0;j<3;j++)Dot(cx+dx,y+j,j==1 && a<7?gold:ink);
                    if(a>5)continue;
                    for(int j=3;j<=end;j++)
                    {
                        uint c=a==5 || j==end?ink:a==4 || j==end-1?brass:
                            j==3?Shade(cloth,50):dx<=-2?Shade(cloth,130):dx>=2?Shade(cloth,72):cloth;
                        if(Math.Abs(j-11)+a==3 || a==0 && j>=8 && j<=16)c=gold;
                        Dot(cx+dx,y+j,c);
                    }
                }
            }
            for(int y=-6;y<=6;y++)for(int x=-5;x<=5;x++)
            {
                int d=Math.Abs(x)*6+Math.Abs(y)*5;
                if(d<=30)Dot(W/2+x,H-36+y,d>24?ink:d>19?brass:d>14?gold:
                    x<=0 && y<=0?light:x<1?Shade(cloth,145):cloth);
            }
        }
    }
}
