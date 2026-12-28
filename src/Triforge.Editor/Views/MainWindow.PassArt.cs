using Avalonia;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    private static void PlacePass(EventBook book,ScriptEvent exit,Continent land,Continent.Link link,
        bool forward,int lane,int face,WorldTool tool)
    {
        // The obstacle and the actual map transfer are separate. Walking
        // across the repaired span never skips the section past the post.
        var at=land.Local(forward?link.A:link.B,land.Gate(link,forward,Continent.Post,lane));
        var block=new ScriptEvent{Id=book.NewEventId(),Name=tool.Family>0?tool.Label+" pass":tool.Item==ItemId.Hookshot?"Broken bridge":"Rockfall",
            Map=exit.Map,X=at.X,Y=at.Y,RoadGate=new RoadTrial(tool.Item,face,lane,tool.Family){Geographic=true}};
        block.Pages[0].Trigger=EventTrigger.Call;
        block.Pages[0].Priority=EventPriority.Same;
        block.Pages.Add(new EventPage{Trigger=EventTrigger.Call,SelfSwitch="A",Priority=EventPriority.Below});
        book.Events.Add(block);
        exit.Pages[0].Item=tool.PageItem;
        exit.Pages[0].GearFamily=tool.Family;
    }

    internal sealed partial class ShapeWindow
    {
        // The physical flanks run all the way to the rear of the exit.
        // Even on open turf there is no unguarded side entrance behind it.
        internal void DrawPasses(Continent land,WorldSites sites)
        {
            foreach(var e in land.Passes)
            {
                bool side=land.District[e.A]==0;
                bool lava=sites.Lock(side?e.A:e.B,side?e.B:e.A).Item==ItemId.Hookshot;
                PixelPoint Cell(int d,int k)=>land.Gate(e,side,d,k);
                int district=Math.Max(land.District[e.A],land.District[e.B]);
                var rock=land.Faults.Where(kv=>kv.Value==district && !land.Water.Contains(kv.Key))
                    .Select(kv=>kv.Key).ToHashSet();
                var heat=new HashSet<PixelPoint>();
                // Bend the channel into the escarpment beyond the deck.
                // On a coastline the same cut ends at the natural waterline.
                for(int k=-10;k<=11;k++)
                {
                    if(k is 0 or 1)continue;
                    int depth=k<0?-k:k-1;
                    int jitter=Noise(Cell(3,k).X,Cell(3,k).Y,3489)%3;
                    int lip=depth<=1?7:Math.Max(0,8-depth+(k>1?1:0));
                    int width=depth<=1?2:2+(jitter==1?1:0);
                    for(int d=0;d<=10;d++)
                    {
                        var p=Cell(d,k);
                        if(land.Water.Contains(p) || land.Road.Contains(p) || !land.Approaches.Contains(p))continue;
                        if(lava && depth<=9 && d>=lip && d<lip+width && d>=1)
                        {heat.Add(p);rock.Remove(p);}
                        else if(d<=8-depth+jitter/2 || depth==1 && d<=6)rock.Add(p);
                    }
                }
                if(lava)for(int d=7;d<=8;d++)for(int k=0;k<2;k++)heat.Add(Cell(d,k));
                // Use the terrain painter's own contour and animated molten palette.
                var brim=new Contour((x,y)=>heat.Contains(new(x,y)),true);
                foreach(var p in heat)
                {
                    var m=Output[p];
                    var px=SpringTile(p,brim,GroundPixels(m.Tile),out int surface,true);
                    if(land.Road.Contains(p))
                    {
                        // The intact deck is drawn by the runtime after a pull.
                        // A dry substrate keeps the player safe during flight.
                        Output[p]=m with{Terrain="pass:gap",Tile=Variant(px),Under=m.Tile,Surface=0};
                    }
                    else
                    {
                        bool wall=land.Faults.ContainsKey(p) || p==Cell(7,-1) || p==Cell(8,-1) || p==Cell(7,2) || p==Cell(8,2);
                        Output[p]=m with{Terrain="dark:pool",Detail=Variant(px),Under=m.Tile,
                            Plant=PoolKind(true),WaterArt=true,Surface=wall?0x1111:surface};
                    }
                }
                var rim=new Contour((x,y)=>rock.Contains(new(x,y)),true);
                foreach(var p in rock)
                {
                    var m=Output[p];
                    var tile=(uint[])GroundPixels(m.Tile).Clone();
                    for(int i=0;i<256;i++)
                    {
                        int x=p.X*16+i%16,y=p.Y*16+i/16;
                        double d=rim.Sample(x,y).d;
                        double g=Region(x/5.0,y/5.0,813)*4;
                        double r=d+g-2;
                        if(r<0)continue;
                        int band=(int)(r+Region(x/12.0,y/9.0,819)*6);
                        int value=band%7;
                        uint c=r<1.6?0x241d29u:r<3?0x4b3840u:
                            value==0?0x3b3039u:value<=2?0x534452u:value<=5?0x72606au:0x9a8275u;
                        if(r>11)c=value<2?0x544451u:value<6?0x675967u:0x83747bu;
                        tile[i]=Tint(Gem(c),tile[i],r<3?7:18);
                    }
                    Output[p]=m with{Terrain="pass:ridge",Tile=Variant(tile,1),Under=m.Tile,Surface=0x1111};
                }
                if(!lava)continue;
                for(int k=0;k<=1;k++)for(int d=4;d<=10;d++)
                {
                    if(d is 7 or 8)continue;
                    var p=Cell(d,k);var m=Output[p];
                    var tile=(uint[])GroundPixels(m.Tile).Clone();
                    for(int i=0;i<256;i++)
                    {
                        int x=i%16,y=i/16,across=(e.East?y:x)+16*k;
                        int along=e.East?x:y;
                        int grain=Noise((p.X*16+x)/3,(p.Y*16+y)/3,939)%9;
                        int edge=Math.Min(across,31-across);
                        uint rgb=edge switch{0=>0x302129u,1=>0xf1af64u,2=>0x8d5333u,3=>0x4a2825u,
                            _=>(along%8) switch{0=>0x43232bu,1=>0xdc904au,7=>0x76402cu,
                                _=>grain==0?0x995233u:0xb06a3cu}};
                        if(edge==5 && along%8==4)rgb=0xffda8b;
                        tile[i]=Gem(rgb);
                    }
                    Output[p]=m with{Terrain="pass:deck",Tile=Variant(tile),Under=m.Tile,Surface=0};
                }
            }
        }
    }
}
