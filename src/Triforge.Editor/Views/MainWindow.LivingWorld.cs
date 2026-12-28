using Avalonia;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    // The trail is kept clear of foundations, hostile spawns and trunks on
    // both sides. It can still carry grass, gravel and other low plants.
    private static IEnumerable<PixelPoint> DiscoveryTrail(PixelPoint at,PixelPoint hub)
    {
        int x=at.X,y=at.Y+3;
        while(x!=hub.X || y!=hub.Y)
        {
            if(Math.Abs(x-hub.X)>Math.Abs(y-hub.Y))x+=Math.Sign(hub.X-x);
            else y+=Math.Sign(hub.Y-y);
            yield return new(x,y);
        }
    }

    private static bool ConnectedHome(RoomBook rooms,EventBook events,int first,WorldLot lot)
    {
        var room=rooms.Room(first);
        int centre=HomeWidth(lot.Kind)/4,bottom=HomeHeight(lot.Kind)/2-6;
        int target=first;
        for(int i=0;i<lot.Floors;i++)
        {
            var current=rooms.Room(target);
            if(current==null || current.Place!=room.Place || current.Floor!=i)return false;
            var header=Convert.FromHexString(current.Header);
            int Stair(int slot)=>current.TravelHigh[slot]<<8 | header[9+slot];
            bool Leads(int y,int to,int arrival)=>Enumerable.Range(centre-1,2).All(x=>
                events.Events.Any(e=>e.Map==EventBook.MapKey(true,current.Id) && e.X==x && e.Y==y &&
                    e.Pages.Any(p=>p.Trigger==EventTrigger.Touch && p.Commands.Any(c=>c.Op=="transfer" &&
                        c.Arg(0)==2 && c.Arg(1)==to && c.Arg(2)==x && c.Arg(3)==arrival))));
            if(i>0 && (Stair(i+1<lot.Floors?2:1)!=room.Id || !Leads(bottom,room.Id,8)))return false;
            if(i+1<lot.Floors)
            {
                target=Stair(1);
                if(!Leads(6,target,bottom-2))return false;
            }
            room=current;
        }
        return true;
    }

    private int BuildWorldHome(RoomBook rooms,BookPlace place,EventBook book,WorldLot lot,int seed,int cottage=0)
    {
        int number=rooms.Rooms.Count(r=>r.Place==place.Id && r.Floor==0);
        int kind=lot.Kind,centre=HomeWidth(kind)/4,bottom=HomeHeight(kind)/2-6;
        int[] ids=new int[lot.Floors];
        for(int i=0;i<ids.Length;i++)
        {
            if(place.Floors.Count<=i)
            {
                int bank=FreeRoomBanks(rooms,book).FirstOrDefault(-1);
                if(bank<0)throw new InvalidOperationException("No room for an upstairs floor at "+lot.Name+".");
                place.Floors.Add(new BookFloor{Floor=i,Bank=bank});
            }
            ids[i]=(place.Floors[i].Bank<<8)|number;
        }
        var layouts=rooms.Rooms.Where(r=>r.Place==place.Id).Select(r=>r.Data).ToHashSet();
        for(int i=0;i<ids.Length;i++)
        {
            int id=ids[i],look=InteriorLook(kind,number,i);
            var header=NewHeader(_props.Header(look));
            if(i==0 && kind==1)PrepareStorefront(header);
            var room=new BookRoom{Id=id,Place=place.Id,Floor=i,Cottage=i==0?cottage:0,Music=(int)HomeSong(kind,false),Name=i==0?lot.Name:$"{lot.Name} · {i+1}F",
                Sprites="00FF",Secrets="FFFF"};
            var pair=HouseStairs(kind);
            var steps=new List<RoomObject>();
            void Stair(int to,int y,int arrival,bool up)
            {
                steps.Add(pair[up?0:1]);
                room.TravelHigh[steps.Count]=to>>8;
                header[9+steps.Count]=(byte)to;
                for(int x=centre-1;x<=centre;x++)
                {
                    var ev=new ScriptEvent{Id=book.NewEventId(),Map=EventBook.MapKey(true,id),X=x,Y=y,
                        Name=(up?"Up · ":"Down · ")+lot.Name};
                    var page=ev.Pages[0];page.Trigger=EventTrigger.Touch;page.Priority=EventPriority.Below;
                    page.Commands.Add(new("transfer",null,2,to,x,arrival,up?1:2,1));
                    book.Events.Add(ev);
                }
            }
            if(i+1<ids.Length)Stair(ids[i+1],6,bottom-2,true);
            if(i>0)Stair(ids[i-1],bottom,8,false);
            for(int retry=0;retry<=128;retry++)
            {
                int sample=seed%73+lot.Region*7+number+i*37+retry;
                var shape=FurnishHome(kind,lot.Finish,sample,i,_ro.Get(look).FloorByte,passage:true);
                if(i==0 && cottage is 1 or 2)ClearCottage(shape);
                room.Relief=new RoomRelief("home",[]){Home=PartitionHome(shape,kind,lot.Finish,sample,i,0,0)};
                shape.Objects[0].InsertRange(0,steps);
                room.Data=Convert.ToHexString(shape.Encode(out _));
                if(layouts.Add(room.Data))break;
            }
            room.Header=Convert.ToHexString(header);
            rooms.Rooms.Add(room);
        }
        return ids[0];
    }

    internal sealed partial class ShapeWindow
    {
        // Let the quiet areas break into patches. Reuse the brush art and
        // never change the ground collision, the painted road or a stamp.
        private void DressVerge(Continent land,int density)
        {
            if(density<=0)return;
            var gardens=new HashSet<PixelPoint>();
            if(land.Sites!=null)
                foreach(var lot in land.Sites.Lots.Where(l=>l.Kind<WorldSites.Cavern))
                    for(int i=1-lot.Width/2;i<=lot.Width/2;i++)
                        if(i is <0 or >1)gardens.Add(new(lot.Door.X+i,lot.Door.Y+1));
            for(int n=0;n<land.Hubs.Length;n++)
            foreach(var p in land.Cells(n))
            {
                var m=Output[p];
                if(m.Terrain!="wild:soil" || m.Detail>=0 || m.Crown>=0 || m.Rise>0 || _poolMargin.Contains(p) ||
                    land.Approaches.Contains(p) || land.Sites?.Taken.Contains(p)==true)continue;
                bool garden=gardens.Contains(p);
                double patch=Region(p.X/4.3,p.Y/4.3,913);
                if(!garden && patch<.39)continue;
                bool near=false,water=false;
                for(int j=-1;j<=1;j++)for(int i=-1;i<=1;i++)
                {
                    PixelPoint q=new(p.X+i,p.Y+j);
                    water|=land.Water.Contains(q);
                    near|=land.Road.Contains(q) || Output.TryGetValue(q,out var other) && other.Rise>0;
                }
                int roll=Noise(p.X,p.Y,917);
                if(roll>density*(garden?117:(near||water?45:18)*Math.Max(0,(patch-.28)*2.1)))continue;
                int v=Noise(p.X,p.Y,915)%6;
                int plant=land.Dark?21+v%2:m.Biome is Sand or Stone or Dunes?8:garden?5:
                    water && v<4?7:patch>.64 && v<3?5:6;
                var art=land.Dark?SpectralFlower(plant,v):Flora(plant,v);
                Output[p]=m with {Under=m.Tile,Terrain="wild:plant",Plant=plant,Detail=Variant(art)};
            }
        }

        internal async Task SetWarpTiles(PixelPoint[] points)
        {
            // The game's Warp secret (0x82) uncovers map16 0x212. Keep its
            // actual graphic, with the destination supplied by the event.
            var tile=await GameEngine.Run(()=>Game.Graphics.TilePixels((AreaId)0x2c,0x212,false));
            int id=Variant(tile);
            foreach(var p in points)
            {
                var ground=Output[p];
                Output[p]=new(id,0,"world:warp",Under:ground.Tile,Biome:ground.Biome,
                    GroundSource:ground.GroundSource);
            }
        }

        // Put the gate inside the same native stonework used by the brush.
        // The cliff remains visible in the eroded wings and above the roof.
        private async Task Monument(WorldLot lot,int home,bool dark,int chapter)
        {
            var p=lot.Door;
            int width=lot.Width,depth=lot.Depth,kind=width>=12?2:3;
            int left=p.X-(width-2)/2;
            _masonry??=await LoadMasonry();
            var h=new House(left,p.Y,width,depth,kind,1,2,0,"dungeon:"+home,lot.Buried?6:kind==2?8:7);
            var art=DrawBuilding(h);
            DressStructure(art,h,h.Finish);
            if(lot.Kind==WorldSites.Fortress)Heraldry(art,width,depth,null,chapter,kind==2,lot.Buried);
            foreach(var (col,row,_) in Panels(p,width))
            {
                int i=col-left,j=row-p.Y+depth;
                bool stairs=j==depth;
                if(stairs && lot.Kind==WorldSites.Cavern)continue;
                var q=new PixelPoint(col,row);
                var m=Output[q];
                int edge=Math.Min(i,width-1-i);
                if(lot.Kind==WorldSites.Cavern && (edge<2 || j<2))continue;
                if(lot.Buried && (edge==0 || j==0))continue;
                var piece=new uint[256];
                for(int y=0;y<16;y++)for(int x=0;x<16;x++)
                {
                    int u=i*16+x,v=j*16+y;
                    uint c=art[v*width*16+u];
                    if(lot.Buried)
                    {
                        int inset=Math.Min(u,width*16-1-u);
                        int cut=17+Math.Max(0,40-inset)/2+(int)(3*Math.Sin(u*.13)+2*Math.Cos(u*.31));
                        if(v<cut || inset<16+Math.Max(0,depth*16-v)/13+(int)(2*Math.Cos(v*.37)))c=0;
                        else if(v<cut+4 && c!=0)c=Shade(c,67);
                    }
                    piece[y*16+x]=c;
                }
                if(!piece.Any(c=>c!=0))continue;
                if(dark)NightStone(piece,home);
                var pixels=(uint[])GroundPixels(m.Tile).Clone();
                for(int k=0;k<256;k++)if(piece[k]>>24>=128)pixels[k]=piece[k];
                Output[q]=new(Variant(pixels,stairs?0:1),p.Y,"dungeon:gate","dungeon:"+home,m.Tile,
                    Biome:m.Biome,GroundSource:m.GroundSource);
            }
        }
    }
}
