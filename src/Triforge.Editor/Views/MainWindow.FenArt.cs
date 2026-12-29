using Avalonia;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class ShapeWindow
    {
        // Species indices and saved mark IDs differ: 23 is already a Skull Woods tree.
        private const int Seam=24, Cap=25, Flint=26, Bramble=27;
        private static int ValueOf(uint c)=>(int)((c&255)*3+(c>>8&255)*6+(c>>16&255))/10;
        private uint[] FenRamp(int color)
        {
            uint[] rgb=(color%4) switch {
                0=>[0x201828,0x482840,0x884060,0xc06080,0xf0a8a0,0xffe0b8],
                1=>[0x181830,0x283050,0x385078,0x508898,0x78c0c0,0xc0e0d8],
                2=>[0x201828,0x382848,0x584078,0x8860a8,0xc098c8,0xf0c8d8],
                _=>[0x201830,0x283048,0x404878,0x6068b0,0x98a0d0,0xc8d8e8]};
            return rgb.Select(Gem).ToArray();
        }

        // Tiny deposits have no boulder or ground plate. Sample the actual
        // seam at the foot, leaving the gaps between the spurs transparent.
        private uint[] Outcrop(PixelPoint p,DecorBook.Mark m,uint[] floor,uint[] face=null)
        {
            int v=Fleck(p.X,p.Y,903);
            var a=face==null?new uint[256]:(uint[])face.Clone();
            bool wall=m.Surface>0 && m.Terrain is "auto:hill" or "auto:cliff";
            int mask=wall?m.Surface:0x1111;
            bool Solid(int x,int y)=>((mask>>(((y>>3)*2+(x>>3))*4))&15)==1;
            int cx=6+(v%4),cy=13;
            if(!Solid(cx,cy))
            {
                int q=Enumerable.Range(0,4).Reverse().FirstOrDefault(i=>(mask>>(4*i)&15)==1);
                cx=(q%2)*8+4;cy=(q/2)*8+6;
            }
            int size=(v/4)%4;
            if(wall && !Solid(15-cx,cy))size=Math.Min(size,1);
            if(cy<=6)size=0;
            int lean=wall?(cx<7?1:-1):((v&32)==0?-1:1);
            var r=FenRamp(Fleck(p.X/4,p.Y/4,72)%4);
            uint Host(int k)=>face!=null && face[k]!=0?face[k]:floor[k];
            for(int i=-5;i<=5;i++)
            {
                int x=cx+i,y=cy+(Math.Abs(i)+v)%2;
                if(x<0 || x>15 || !Solid(x,y) || Math.Abs(i)>2+size)continue;
                int k=y*16+x;
                a[k]=Shade(Host(k),wall?62:72);
                if(y<15 && (i+v)%3==0)a[k+16]=Shade(Host(k+16),83);
            }
            void Point(int x0,int bottom,int h,int w,int dx)
            {
                for(int j=0;j<h;j++)
                {
                    int radius=Math.Min(w,j),y=bottom-h+j;
                    int center=x0+dx*(h-1-j)/(h-1);
                    for(int i=-radius;i<=radius;i++)
                    {
                        int x=center+i;
                        if((uint)x>15 || (uint)y>15)continue;
                        int band=Math.Abs(i)==radius?0:j<=w?(i<0?5:4):
                            i<0?4:i==0?3:i==radius-1?1:2;
                        if(j==h-1 && band!=0)band=1;
                        else if(j==h-2 && band>=2)band--;
                        a[y*16+x]=r[band];
                    }
                }
            }
            if(size>1)Point(cx-lean*3,cy-1,5+size,2,-2*lean);
            Point(cx,cy,Math.Min(cy,6+size*2),size==3?3:2,lean*(size>=2?2:1));
            if(size>0)Point(cx+lean*3,cy+1,4+size,2,lean*2);
            if(size>=2)Point(cx-lean*2,cy+1,5,1,-lean);
            return a;
        }

        // Preserve the original shrub's clumps and the little lifting stone's
        // chipped rim. Match the new colors to the donor's light and shade.
        private uint[] FenProp(int kind,int v)
        {
            if(_shadowArt.TryGetValue((kind,v),out var art))return art;
            var donor=_regionTiles[kind==Flint?49:58];
            var matte=_regionTiles[48][0];
            var colors=donor.Where(c=>c!=matte).Distinct().OrderBy(ValueOf).ToList();
            art=new uint[256];
            var ramp=FenRamp(v%4);
            for(int y=0;y<16;y++)for(int x=0;x<16;x++)
            {
                int i=y*16+x;
                uint c=donor[y*16+((v&4)!=0?15-x:x)];
                if(c==matte || c==0)continue;
                int k=colors.IndexOf(c);
                if(k<=0){art[i]=c;continue;}
                int tone=1+(k-1)*3/Math.Max(1,colors.Count-2);
                if(kind==Flint)
                {
                    int veinline=x+(y>>1)+((y%5)>>1)+(y>7 && v%2==1?2:0);
                    bool streak=veinline==8+v%6 || veinline==9+v%6 && y>5 && y<11 ||
                        v>=4 && y<=7 && x==v+(y>>1);
                    art[i]=streak?ramp[Math.Min(tone+1,5)]:Tint(Shade(c,67),ramp[2],28);
                }
                else art[i]=Tint(c,ramp[Math.Min(tone+1,4)],92);
            }
            if(kind==Bramble)
                for(int j=0;j<2+v%2;j++)
                {
                    int x=3+(3*j+v)%10,y=4+(j*5+v)%7,k=y*16+x;
                    if(art[k]!=0 && art[k+1]!=0 && art[k+16]!=0)
                    {art[k]=ramp[5];art[k+1]=ramp[3];art[k+16]=ramp[2];}
                }
            return _shadowArt[(kind,v)]=art;
        }

        // Sample the native tree crown for the cap and the lower trunk for
        // the foot. A ridged underside and small cream scales break up its rings.
        internal uint[] Mushroom(int width,int v)
        {
            if(_shadowArt.TryGetValue((50+width,v),out var cached))return cached;
            int w=width*16,h=width==4?64:48,mid=w/2,lip=width==2?21:width==3?27:34;
            var a=new uint[w*h];
            var src=SourceTree();
            var cap=FenRamp(v);
            var stem=FenRamp(0);
            uint edge=cap[0],cream=Gem(0xe0c098),gold=Gem(0xa87860),umber=Gem(0x704848);
            int baseX=width==2?((v&1)==0?8:24):mid;
            // Give the stalk a broken, spreading foot like the tree roots.
            int baseRadius=width==4?13:7;
            for(int y=h-6;y<h;y++)for(int i=-baseRadius;i<=baseRadius;i++)
            {
                int x=baseX+i;
                int d=Math.Abs(i),dy=h-y;
                if(d>baseRadius-dy || dy==1 && d>3 || d<3)continue;
                a[y*w+x]=dy<=2 || d==baseRadius-dy?edge:i<0?gold:umber;
            }
            for(int y=lip;y<h;y++)
            {
                double t=(double)(y-lip)/(h-lip-1);
                int axis=mid+(int)Math.Round((baseX-mid)*t+Math.Sin(t*3.14)*(v%2==1?2:-2));
                int rad=width+2+(int)(Math.Pow(t,5)*width*1.5);
                for(int i=-rad;i<=rad;i++)
                {
                    int x=axis+i;if((uint)x>=w)continue;
                    uint donor=src[(49+(int)(t*14))*64+32+i*13/rad];
                    int end=2+Math.Abs(i+1)/3;
                    if(y>h-end || t>.89 && Math.Abs(i)>rad-1-(int)((t-.89)*28))continue;
                    int shade=ValueOf(donor);
                    a[y*w+x]=Math.Abs(i)==rad || y==h-end?edge:t<.44?stem[1]:
                        t>.75 && (i==1 || i==-3) && y>=h-5?gold:
                        i<1 && i>-rad+1 && shade>38?cream:shade>61?gold:umber;
                }
            }
            for(int x=0;x<w;x++)
            {
                double u=(2*x+1.0-w)/w;
                int brim=lip-(int)Math.Round(6*u*u)+(Math.Abs(x-mid)/4%2);
                int bottom=brim+1+(int)Math.Round((1-u*u)*width*1.75);
                for(int y=brim;y<=bottom;y++)
                {
                    int tooth=(int)Math.Floor((x-mid)*1.0/(1+.08*(y-brim))+60)%5;
                    a[y*w+x]=y==bottom || x==0 || x==w-1?edge:
                        y==brim?gold:tooth==0?stem[1]:tooth<3?umber:gold;
                }
                int start=-1;
                int sx=Math.Clamp(x*64/w,1,62);
                for(int y=0;y<brim;y++)
                {
                    int sy=y*30/brim;
                    var donor=src[sy*64+sx];
                    if(donor==0 && start<0)continue;
                    if(start<0)start=y;
                    int lum=ValueOf(donor);
                    int tone=lum<46?1:lum<72?2:3;
                    if(y>brim-5)tone=2;
                    if(y==start || x==0 || x==w-1 || y==brim-1)tone=0;
                    a[y*w+x]=cap[tone];
                }
            }
            for(int n=0;n<width+3;n++)
            {
                int x=mid+(new[]{-7,5,-18,17,12,-11,0})[n]*w/48;
                int y=(new[]{7,12,17,16,7,15,20})[n]*lip/26;
                int rad=n%3==0?width:width-1;
                for(int j=-rad;j<=rad;j++)for(int i=-rad;i<=rad;i++)
                {
                    int k=(y+j)*w+x+i;
                    if(a[k]==0 || a[k]==edge || i*i+2*j*j>rad*rad+1)continue;
                    a[k]=j>0?cap[4]:j==0 && i>0?cream:cap[5];
                }
            }
            return _shadowArt[(50+width,v)]=a;
        }
    }
}
