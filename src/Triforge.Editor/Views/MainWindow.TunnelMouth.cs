using Avalonia;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class ShapeWindow
    {
        // A crossing owns its upper artwork. Only the floor finish may change
        // during a regional blend, and only when the entire tunnel is intact.
        private HashSet<PixelPoint> BlendTunnelRoofs()
        {
            var painted=new HashSet<PixelPoint>();
            var top=SourceTop;
            var spans=_known.Where(k=>k.Value.Crossing is {Tunnel:true})
                .GroupBy(k=>k.Value.Crossing with {Art=-1,Previous=-1});
            foreach(var group in spans)
            {
                var span=group.Key;
                if(group.Count()!=span.W*span.H || group.Any(k=>
                    k.Key.X<span.X || k.Key.X>=span.X+span.W || k.Key.Y<span.Y || k.Key.Y>=span.Y+span.H ||
                    k.Value.Crossing.Art!=top[k.Key.Y,k.Key.X]))continue;
                foreach(var (p,old) in group)
                {
                    if(!Output.TryGetValue(p,out var next) || old.Rise!=next.Rise ||
                        old.Terrain is not (null or "wild:soil" or "auto:hill") ||
                        old.Tile==next.Tile && old.Biome==next.Biome && old.HillBase==next.HillBase)continue;
                    var floor=old with {Tile=next.Tile,HillBase=next.HillBase,Biome=next.Biome,
                        GroundSource=next.GroundSource,Terrain=OnHill(old)?old.Terrain:next.Terrain};
                    var art=TunnelMouth(p,floor,span,old.Crossing.Previous);
                    int id=Canopy[p]=art.Any(a=>a!=0)?Variant(art):-1;
                    Output[p]=floor with {Crossing=old.Crossing with {Art=id}};
                    painted.Add(p);
                }
            }
            return painted;
        }

        private string ReblendTunnels()
        {
            var top=SourceTop;
            var selected=_mask.Select(p=>_known.GetValueOrDefault(p)?.Crossing)
                .Where(c=>c is {Tunnel:true}).DistinctBy(c=>(c.X,c.Y));
            int count=0;
            foreach(var c in selected)
            {
                var cells=_known.Where(k=>k.Value.Crossing is {Tunnel:true} s &&
                    s.X==c.X && s.Y==c.Y && s.W==c.W && s.H==c.H && s.Vertical==c.Vertical).ToArray();
                if(cells.Length!=c.W*c.H || cells.Any(k=>k.Value.Crossing.Art!=top[k.Key.Y,k.Key.X]))continue;
                foreach(var (p,m) in cells)
                {
                    var art=TunnelMouth(p,m,c,m.Crossing.Previous);
                    int id=Canopy[p]=art.Any(a=>a!=0)?Variant(art):-1;
                    Output[p]=m with {Crossing=m.Crossing with {Art=id}};
                }
                count++;
            }
            return count==0?"Touch an intact tunnel.":$"Blend {count} tunnel{(count==1?"":"s")}  ·  one undo step";
        }

        // Sample an approach across all three cells, including a path that
        // turns sideways just before the opening. Both the painted and saved
        // versions refer to the lower layer, never to the old arch artwork.
        private (int Lanes,uint Earth) Approach(DecorBook.Passage span,bool far)
        {
            int along=far?(span.Vertical?span.H:span.W)-1:0;
            PixelPoint At(int u,int v)=>span.Vertical?new(span.X+v,span.Y+u):new(span.X+u,span.Y+v);
            var dirt=FieldTile(198);
            int lanes=0;
            uint earth=dirt[119];
            for(int i=0;i<2;i++)
            for(int v=0;v<3;v++)
            {
                var q=At(along+i*(far?1:-1),v);
                if(!InField(q))continue;
                var mark=RouteMark(q);
                if(mark?.Terrain!="auto:path" && mark?.Trail!=true)continue;
                if(lanes==0 || v==1 && (lanes&2)==0)
                {
                    var art=GroundPixels(mark.Tile)??_w.UpperPixels(mark.Tile);
                    earth=art?[119]??earth;
                }
                lanes|=1<<v;
            }
            return (lanes,earth);
        }

        // All distances are measured across the complete opening, in field
        // pixels. Keep the inside edge in phase with SpanRoute.Covered.
        private uint[] TunnelMouth(PixelPoint p,DecorBook.Mark m,DecorBook.Passage span,int previous)
        {
            bool vertical=span.Vertical;
            int length=(vertical?span.H:span.W)*16;
            int a=(vertical?p.Y-span.Y:p.X-span.X)*16;
            int b=(vertical?p.X-span.X:p.Y-span.Y)*16;
            var pixels=new uint[256];
            var baseArt=GroundPixels(m.Tile)??_w.UpperPixels(m.Tile);
            var detail=previous<0?null:GroundPixels(previous)??_w.UpperPixels(previous);
            var turf=m.HillBase<=0?null:GroundPixels(m.HillBase-1)??_w.UpperPixels(m.HillBase-1);
            uint soil=_atlas.Colors[2][7];
            uint ink=0xff202329,deep=0xff1e181b;
            var dirt=FieldTile(198);
            if(Math.Min(a,length-a-16)>=39)
            {
                if(detail!=null)detail.CopyTo(pixels,0);
                return pixels;
            }
            var approach=Approach(span,a>=length/2);
            int shift=(span.X*57+span.Y*23)&31;
            for(int y=0;y<16;y++)for(int x=0;x<16;x++)
            {
                int idx=y*16+x;
                int u=a+(vertical?y:x),v=b+(vertical?x:y);
                bool far=u>=length/2;
                int d=far?length-1-u:u,side=Math.Min(v,47-v);
                int worldX=p.X*16+x,worldY=p.Y*16+y;
                int salt=shift+(far?13:2);
                int grit=(worldX*17+worldY*41+((worldX*worldY)>>2)+salt)&31;
                int chip=((v/3*7+salt+v/5*3)%5)-2;
                int light=vertical?(far?8:-17):(far?-8:0)+(v<24?6:-4);
                uint under=baseArt?[idx]??soil;
                uint grass=turf?[idx]??under;
                uint rock=soil;
                uint floor=Tint(dirt[idx],approach.Earth,64);
                // The original wall and its hanging vegetation continue past
                // the shoulders. No rectangular frame is painted over the roof.
                if(detail!=null)pixels[idx]=detail[idx];
                if(d>=39 || side==0 || d==0)continue;
                int arc=Math.Max(0,17-side);
                int lip=26-(arc*arc+9)/19;
                int start=side<8?8+(8-side)*(8-side)/8:6+Math.Max(0,12-side)/2;
                int inner=Math.Min(side-7,lip-d-1);
                if(d<start || inner>=0)
                {
                    // Curve a shared apron across the lane. Its first row is
                    // untouched ground. The last uses one continuous bed,
                    // regardless of which quadrant contained the old road.
                    // Pull the apron back on the grassy side of a bend.
                    bool turn=approach.Lanes!=0 && (approach.Lanes&(v<24?1:4))==0;
                    int shoulder=Math.Max(0,(turn?20:14)-side);
                    int front=(approach.Lanes==0?2:0)+shoulder*shoulder/(turn?32:19);
                    int fade=Math.Clamp((d-front)*18+chip*4+(grit<4?9:0),0,100);
                    if(d>=start)fade=100;
                    if(fade<=0 || side<3)continue;
                    uint bed=fade>=100?floor:Tint(under,floor,fade);
                    int falloff=24-side;
                    int depth=d+(falloff*falloff+39)/72+(grit<2?1:0);
                    int dark=depth switch {<3=>0,<5=>7,<7=>17,<9=>30,<11=>46,<13=>62,<15=>76,<18=>87,<21=>94,_=>99};
                    if(d<start)dark=dark*fade/100;
                    uint c=Tint(bed,deep,dark);
                    if(d>=start)
                    {
                        if(inner==0)c=ink;
                        else if(inner<3 && d>start+1)c=Shade(rock,inner==1?34:26);
                        else if(d>start+5 && (grit&15)==2 && inner<5)c=Shade(rock,22);
                    }
                    else if(side<10 && grit<3 && fade>40)c=Shade(rock,grit==0?56:91);
                    if(side<7)c=Tint(under,c,Math.Max(0,(side-2)*20));
                    pixels[idx]=c;continue;
                }
                // Rough courses of the same stratified earth used by RenderHill.
                // Facets follow the arch, then turn down into the two piers.
                int bandOut=-inner-1;
                bool pier=side<7 && d<lip+7-side;
                int rim=6+(pier?0:chip/2);
                // The last few pixels of the arch return to the actual hill
                // face. This avoids cutting a vertical seam across its bands.
                int join=Math.Min(100,side*22+chip*3);
                uint backdrop=pixels[idx]==0?under:pixels[idx];
                if(bandOut<=rim)
                {
                    int along=pier?d+salt:v+Math.Sign(v-24)*arc/2+salt;
                    int joint=(along+2*(along/11)+(bandOut>=4?1:0))%9;
                    int face=(along/9*5+salt)%4;
                    int value=bandOut switch{0=>30,1=>48,2=>76,3=>92,4=>97,5=>74,_=>53};
                    value+=light+face*4;
                    if(joint==0 && bandOut>0)value-=32;
                    if(joint==1 && bandOut is 3 or 4)value+=14;
                    if(pier && d<start+2)value-=24;
                    if(grit<3)value-=8;
                    uint c=Shade(rock,Math.Clamp(value,24,122));
                    if(bandOut==0)c=ink;
                    // Curl the sod over the top edge in small tufts. Stay
                    // outside the playable arch and sample the actual hilltop.
                    if(!pier && turf!=null && bandOut>=3)
                    {
                        int tuft=(v+salt)%17;
                        int drape=tuft switch {0 or 12=>2,1=>3,2 or 11 or 13=>1,_=>0};
                        int reach=bandOut+drape-rim;
                        if(reach>=0)c=Shade(grass,reach==0?42:reach==1?66:84);
                    }
                    pixels[idx]=join<100?Tint(backdrop,c,join):c;
                }
                else if(!pier && side>=2)
                {
                    int fringe=bandOut-rim;
                    // Tie the outer rim into the shelf with an irregular sod
                    // fringe, a little moss in the cracks and exposed flecks.
                    int limit=3+chip/2+(grit<6?1:0);
                    if(fringe<=limit)
                    {
                        uint c=Shade(grass,fringe==1?65:fringe==2?85:97);
                        pixels[idx]=Tint(backdrop,c,join*(fringe==limit?45:84)/100);
                    }
                }
                if(side<7 && d>=start && d<=start+3)
                {
                    int stone=(side+(v<24?1:3))%5;
                    int value=d==start?35:stone==0?51:d==start+2?110:76;
                    pixels[idx]=Tint(backdrop,Shade(rock,value+light),join);
                }
            }
            return pixels;
        }
    }
}
