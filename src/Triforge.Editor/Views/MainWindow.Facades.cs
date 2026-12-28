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

    // Existing campaign triggers have a longer return and sometimes a
    // two-lane tool puzzle. Reserve the complete approach to every chapter
    // before a single foundation is laid, then prove the routes again.
    internal static int[] PlanFronts(DungeonSite site,PixelPoint start,List<PixelPoint> doors,WorldTool[] tools,out bool[,] walk)
    {
        var widths=new int[doors.Count];
        var trial=(bool[,])site.Walk.Clone();
        var used=new HashSet<PixelPoint>{start};
        foreach(var p in doors)
            for(int y=-1;y<=3;y++)for(int x=-1;x<=2;x++)used.Add(new(p.X+x,p.Y+y));
        for(int n=0;n<doors.Count;n++)
        {
            var p=doors[n];
            foreach(int w in FrontSizes)
            {
                if(!FitsFront(site,p,w))continue;
                int top=p.Y-FrontDepth(w),left=p.X+1-w/2;
                bool ok=true;
                for(int y=top-1;y<=p.Y && ok;y++)for(int x=left-1;x<=left+w;x++)
                {
                    if(y>=p.Y-1 && x>=p.X-1 && x<=p.X+2)continue;
                    if(used.Contains(new(x,y))){ok=false;break;}
                }
                if(!ok)continue;
                void Wall(bool open)
                {
                    for(int y=top;y<p.Y;y++)for(int x=left;x<left+w;x++)trial[y,x]=open;
                }
                Wall(false);
                if(!DungeonWindow.Walkable(trial,start,doors,tools:tools)){Wall(true);continue;}
                widths[n]=w;
                foreach(var (x,y,_) in Panels(p,w))used.Add(new(x,y));
                break;
            }
        }
        walk=trial;
        return widths;
    }

    // Show the reserved lot at the same five-pixels-per-tile scale as the
    // continent map. The chapter badge sits over the gate, below the towers.
    internal static void KeepOutline(Picture pic,WorldLot lot,bool dark)
    {
        int left=(lot.Door.X+1-lot.Width/2)*5,top=(lot.Door.Y-lot.Depth)*5;
        int w=lot.Width*5,h=lot.Depth*5,tower=Math.Min(12,w/4);
        for(int y=0;y<h;y++)for(int x=0;x<w;x++)
        {
            int edge=Math.Min(x,w-1-x),mid=Math.Abs(x-w/2);
            bool flank=edge<tower;
            int lip=flank?0:mid<w/6?3:8;
            int row=y-lip;
            if(row<0 || row<2 && x%5>=3)continue;
            uint ink=0x221d2du,light=dark?0xc8ade2u:0xffe1b5u,deep=dark?0x4b3269u:0x694c4cu;
            uint c=dark?flank?0x956eabu:0x694f81u:flank?0xc79773u:0x967663u;
            if(row<4)c=light;
            else if(row==4 || edge==tower+1 || x>=w-3 || x==tower-1 || y==h-2)c=deep;
            else if(x==1 || x==w-tower+1 || y==h-4)c=light;
            else if(flank && edge==tower/2 && (row-6)%9 is >=0 and <4)c=ink;
            if(flank && tower>=8 && row>=6 && row<16-Math.Abs(edge-tower/2) && Math.Abs(edge-tower/2)<=2)
                c=Math.Abs(edge-tower/2)==2 || row==7?0xfbd67au:dark?0x8939aeu:0xa9334cu;
            if(mid<5 && y>=h-9+Math.Max(0,mid-1))c=mid==4?light:ink;
            if(edge==0 || edge==tower || y==h-1 || row==0)c=ink;
            int i=((top+y)*pic.Width+left+x)*4;
            pic.Bgra[i]=(byte)c;pic.Bgra[i+1]=(byte)(c>>8);pic.Bgra[i+2]=(byte)(c>>16);
        }
    }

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
