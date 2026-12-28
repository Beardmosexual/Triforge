using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;

namespace Triforge.Modding;

internal static class WorldAtlas
{
    internal enum Sign { House,Shop,Keep,Cave,Gate,Stone,Rumor,Stairs,Treasure,Spring,Tea,Runes }
    internal sealed record Site(int X,int Y,Sign Kind,string Name,int Hidden=0,int Radius=0);
    internal sealed class Region(BookMap field,RegionAddress address,string title,bool dark)
    {
        internal readonly BookMap Field=field;
        internal readonly RegionAddress Address=address;
        internal readonly string Title=title;
        internal readonly bool Dark=dark;
        internal readonly List<Site> Sites=new();
        internal readonly uint[] Ground=new uint[field.Width*field.Height];
        internal readonly byte[] Features=new byte[field.Width*field.Height];
        internal int X,Y;
        internal int Width=>Field.Width;
        internal int Height=>Field.Height;
        internal string Key=>$"Atlas.1.{Field.Id}.{Width}.{Height}";
        private byte[] _fog;
        private int _last=-1;
        internal void Forget(){_last=-1;_fog=null;}
        internal byte[] Fog
        {
            get
            {
                if(_fog!=null)return _fog;
                int length=(Width*Height+7)/8;
                byte[] bits=ModLoader.EventsFileData.Get<byte[]>(Key);
                return _fog=bits?.Length==length?bits:new byte[length];
            }
        }
        internal bool Seen(int x,int y)
        {
            if((uint)x>=Width || (uint)y>=Height)return false;
            int i=y*Width+x;
            return (Fog[i>>3]&(1<<(i&7)))!=0;
        }
        // One bit per tile, updated only on a new footstep. No reveal on the
        // other plane, past a field edge or simply by looking around the map.
        internal bool Explore(int x,int y)
        {
            if((uint)x>=Width || (uint)y>=Height || y*Width+x==_last)return false;
            _last=y*Width+x;
            bool changed=false;
            var bits=Fog;
            for(int j=Math.Max(0,y-7);j<=Math.Min(y+7,Height-1);j++)
            for(int i=Math.Max(0,x-9);i<=Math.Min(x+9,Width-1);i++)
            {
                if((i-x)*(i-x)*49+(j-y)*(j-y)*81>3969)continue;
                int k=j*Width+i;byte mask=(byte)(1<<(k&7));
                if((bits[k>>3]&mask)!=0)continue;
                bits[k>>3]|=mask;changed=true;
            }
            if(changed)ModLoader.EventsFileData.Set(Key,bits);
            return changed;
        }
        internal IEnumerable<Site> Known(Dictionary<string,string> leads=null)
        {
            foreach(var s in Sites)
                if(Seen(s.X,s.Y) && (s.Hidden==0 ||
                    MapEventRunner.Instance.SelfSwitch(EventBook.FieldKey(Field.Id),s.Hidden,0)))
                    yield return s;
            // A lead can lie under the clouds. Never add it to the static map
            // or mark a tile explored merely because someone mentioned it.
            if(FieldTerrain.GrottoMarker(Field,leads??TravelJournal.GrottoLeads()) is {} pin)yield return pin;
        }
    }

    private static readonly Dictionary<int,Region> Fields=new();
    private static readonly Dictionary<ModWorld,Region> Live=new();
    internal static void Reset()
    {
        GuardianForks.Reset();
        foreach(var r in Fields.Values)r.Forget();
    }
    internal static void Walk(ModWorld world,int x,int y)
    {
        if(Live.TryGetValue(world,out var region))
        {
            region.Explore(x/16,y/16);
            GuardianForks.Draw(region,x,y);
        }
    }
    internal static AtlasScreen Open(ModWorld world,int x,int y)
    {
        if(world==null || world.MapPicture!=null || !Live.TryGetValue(world,out var r))return null;
        return Screen(r,x/16,y/16);
    }
    internal static AtlasScreen Screen(Region r,int x,int y)
    {
        x=Math.Clamp(x,0,r.Width-1);y=Math.Clamp(y,0,r.Height-1);
        r.Explore(x,y);
        var group=Fields.Values.Where(v=>v.Address.Group==r.Address.Group).ToArray();
        return new AtlasScreen(group,r,x,y);
    }
    internal static IEnumerable<Region> ForEnding()=>Fields.Values;
    internal static Region Find(int id)=>Fields.GetValueOrDefault(id);

    internal static void Load(WorldBook book,EventBook events,FieldTerrain.Book terrain,
        Dictionary<int,(ModImage Image,int[] Types)> sheets)
    {
        GuardianForks.Reset();
        Fields.Clear();Live.Clear();
        var grid=OpenBorders.Addresses(book,events);
        var byMap=events.Events.ToLookup(e=>e.Map);
        var native=new Dictionary<(int,int),uint>();
        foreach(var map in book.Maps)
        {
            if(map.Width is <1 or >256 || map.Height is <1 or >256)continue;
            // A damaged optional map must not prevent playing the other fields.
            try { Chart(map); }
            catch(Exception ex) { Game.Log.Error("Atlas",$"Map {map.Id} ({map.Name}): {ex.Message}"); }
        }
        void Chart(BookMap map)
        {
            var address=grid.GetValueOrDefault(map.Id)??new RegionAddress(-map.Id-1,0,0,false);
            string title=book.Folders?.FirstOrDefault(f=>f.Id==map.Folder)?.Name??map.Name??"Overworld";
            var local=byMap[EventBook.FieldKey(map.Id)];
            bool dark=map.Campaign?.Dark??(terrain?.WorldPairs?.Any(p=>p.Dark==map.Id)==true ||
                local.Any(e=>e.Discovery==3) || title.EndsWith(" · Dark World"));
            var region=new Region(map,address,title,dark);
            var marks=terrain?.Depth?.GetValueOrDefault($"{0x100000+map.Id}/0/{map.Width}/{map.Height}");
            var tiles=map.GetTiles();
            var sheet=sheets.GetValueOrDefault(map.Tileset);
            var palette=new Dictionary<int,uint>();
            uint Sample(int tile)
            {
                if(palette.TryGetValue(tile,out uint ink))return ink;
                int index=tile-BookMap.OwnBase;
                int red=0,green=0,blue=0,count=0;
                void Add(uint c)
                {
                    if(c>>24<128)return;
                    red+=(int)(c&255);green+=(int)(c>>8&255);blue+=(int)(c>>16&255);count++;
                }
                if(index>=0 && sheet.Image is {} image && index<image.FrameCount)
                {
                    image.FrameOrigin(index,out int sx,out int sy);
                    for(int v=2;v<16;v+=4)for(int u=2;u<16;u+=4)Add(image.GetPixel(sx+u,sy+v));
                }
                else if(index<0 && tile>=0 && tile<Game.World.Overworld.Map16Count)
                {
                    if(native.TryGetValue((map.Look,tile),out uint cached))return cached;
                    foreach(uint c in Game.Graphics.TilePixels((AreaId)(map.Look&127),tile,true))Add(c);
                }
                ink=count==0?0x679659u:(uint)((red/count<<16)|(green/count<<8)|blue/count);
                if(index<0)native[(map.Look,tile)]=ink;
                return palette[tile]=ink;
            }
            for(int i=0;i<tiles.Length;i++)
            {
                int x=i%map.Width,y=i/map.Width;
                var m=marks?.GetValueOrDefault((y<<16)|x);
                if(m?.Tile!=tiles[i])m=null;
                uint c=Sample(tiles[i]);
                region.Features[i]=m?.Terrain switch
                {
                    _ when m?.Crossing!=null=>6,
                    "auto:lake" or "dark:pool"=>1,
                    "wild:tree" or "wild:grove"=>2,
                    "auto:path"=>3,
                    "auto:hill"=>4,
                    "structure"=>5,
                    _=>0
                };
                region.Ground[i]=m?.Terrain switch
                {
                    _ when m?.Crossing!=null=>0xe0b470u,
                    "auto:path"=>dark?0xe2ad87u:0xf5cc80u,
                    "auto:lake"=>((x+3*y)%19==0)?0x5297bcu:0x356897u,
                    "wild:tree" or "wild:grove"=>dark?0x463655u:0x24563fu,
                    "auto:hill" when m.Surface>0=>dark?0x604454u:0x845a3au,
                    "structure"=>dark?0xb76562u:0xbc623bu,
                    "dungeon:gate"=>0x4c4040u,
                    _=>c
                };
            }
            foreach(var e in local.OrderBy(e=>e.Y).ThenBy(e=>e.X))
            {
                string name=e.Name??"";
                Sign kind;
                if(e.Discovery>0){kind=Sign.Gate;name=dark?"Light World gate":"Dark World gate";}
                else if(e.StoryStone>0){kind=Sign.Stone;name="Story stone";}
                else if(e.Pages.Any(p=>p.Trigger==EventTrigger.Touch && p.Commands.Any(c=>c.Op=="transfer" && c.Arg(0)==2)))
                {
                    if(region.Sites.Any(s=>s.Y==e.Y && Math.Abs(s.X-e.X)<=1))continue;
                    string word=name.ToLowerInvariant();
                    kind=word.Contains("shop")?Sign.Shop:word.Contains("cave")?Sign.Cave:
                        word.Contains("quest") || word.Contains("keep") || word.Contains("dungeon") ||
                        word.Contains("castle") || word.Contains("temple") ||
                        marks?.GetValueOrDefault(e.Y<<16|e.X)?.Terrain=="dungeon:gate"?Sign.Keep:Sign.House;
                    if(name.StartsWith("Enter") && name.IndexOf(" · ",StringComparison.Ordinal) is int cut && cut>=0)
                        name=name[(cut+3)..];
                }
                else continue;
                region.Sites.Add(new(e.X,e.Y,kind,name,e.Discovery is 1 or 2?e.Id:0));
            }
            Fields[map.Id]=region;
            if(WorldBook.WorldOf(map.Id) is {} world)Live[world]=region;
        }
        // Different columns and rows can have different sizes. Keep missing
        // regions blank and never combine folders or mirrored planes by name.
        foreach(var group in Fields.Values.GroupBy(r=>r.Address.Group))
        {
            var columns=group.GroupBy(r=>r.Address.Column).ToDictionary(g=>g.Key,g=>g.Max(r=>r.Width));
            var rows=group.GroupBy(r=>r.Address.Row).ToDictionary(g=>g.Key,g=>g.Max(r=>r.Height));
            foreach(var r in group)
            {
                r.X=columns.Where(k=>k.Key<r.Address.Column).Sum(k=>k.Value);
                r.Y=rows.Where(k=>k.Key<r.Address.Row).Sum(k=>k.Value);
            }
        }
    }
}
