using Avalonia;
using Triforge.Api;
using Triforge.Modding;
using Triforge.Editor.Engine;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed record WorldOptions(bool Towns,bool Depths,bool Loot,bool Locks,bool Residents,bool Gear=false,bool Puzzles=true,IReadOnlyDictionary<int,int> Crossings=null);
    internal sealed record WorldLot(int Region,int Kind,PixelPoint Door,int Width,int Depth,int Finish,string Name,int Floors=1,bool Buried=false);
    internal sealed record WorldTool(ItemId Item,ReceiptId Prize,string Label,string Barrier,int Family=0)
    {
        // Native item IDs and enchanted families are separate inventories.
        internal int Key=>Family==0?(int)Item:256+Family;
        // A bomb count can reach zero after opening a gate. Its self switch
        // keeps the solved route usable even when the pouch is empty.
        internal int PageItem=>Family==0 && Item!=ItemId.Bombs?(int)Item:-1;
        internal bool Span=>Item==ItemId.Hookshot || EnchantedRoad.Span(Family);
        internal static WorldTool Magic(int f)=>new(ItemId.None,default,EnchantedRoad.Name(f),EnchantedRoad.Hint(f),f);
    }
    internal sealed record WorldChest(int Region,PixelPoint Cell,ReceiptId Prize,WorldTool Tool,int Relic=-1,int Charm=0);
    private static void AdventureMarkers(Picture pic,Continent land,WorldSites sites)
    {
        void Mark(PixelPoint at,uint ink)
        {
            for(int j=-5;j<=5;j++)for(int i=-5;i<=5;i++)
            {
                uint c=Math.Max(Math.Abs(i),Math.Abs(j))>=4?0x2a1b2eu:ink;
                int pos=((at.Y*5+2+j)*pic.Width+at.X*5+2+i)*4;
                pic.Bgra[pos]=(byte)c;pic.Bgra[pos+1]=(byte)(c>>8);pic.Bgra[pos+2]=(byte)(c>>16);
            }
        }
        foreach(var e in land.Links)
            if(sites.Lock(e.A,e.B)!=null || sites.Lock(e.B,e.A)!=null)Mark(land.Gate(e,true,0),0xef435au);
        if(land.Dark)return;
        foreach(var lot in sites.Lots)
        {
            if(lot.Kind==WorldSites.Cavern)
            {
                CaveOutline(pic,lot,Sanctum.Regional(true,land.ClimateOf(lot.Region),land.Dark,
                    land.Seed+lot.Region*101+lot.Kind*517));
                continue;
            }
            if(lot.Kind==WorldSites.Fortress)KeepOutline(pic,lot,false);
            Mark(new(lot.Door.X,lot.Door.Y-2),lot.Kind switch{1=>0x59fff0u,4=>0xab8cefu,5=>0xe96191u,_=>0xf69258u});
        }
        foreach(var chest in sites.Chests)Mark(chest.Cell,chest.Relic>=0?0x77e8a8u:chest.Tool==null?0xffce45u:0xffffecu);
    }
    internal sealed partial class WorldSites
    {
        internal readonly List<WorldLot> Lots=new();
        internal readonly List<WorldChest> Chests=new();
        internal readonly List<WorldTool> Keys=new();
        internal int ReservedFamilies=>Keys.Where(k=>k.Family!=0).Aggregate(0,(bits,k)=>bits|(1<<(k.Family-1)));
        internal PixelPoint[] Portals;
        internal readonly Dictionary<int,int> Depth=new();
        internal readonly HashSet<PixelPoint> Taken=new();
        internal readonly Dictionary<int,string> Settlements=new();
        internal const int Cavern=4,Fortress=5;
        internal bool Residents;
        internal bool Natural;
        internal WorldTool EntryTool(int chapter)=>Natural?null:ChapterTools[chapter];
        // Keep targets out from under the HUD at the north edge. The
        // footprint of a two-tile gap includes its near-bank launch square.
        internal int ExitInset(int from,int to,int face)=>!Natural && face==1 && Lock(from,to) is {} tool
            ? tool.Span?2:3 : 1;
        internal int ReturnInset(int from,int to,int face)=>
            Natural && Lock(from,to)!=null?Continent.Landing:Math.Max(3,ExitInset(from,to,face)+(Lock(from,to)?.Span==true?3:1));
        internal WorldTool Lock(int from,int to)
        {
            // A Dark World shortcut may cross several bands at once.
            // Its strongest prerequisite has to be met on the light side.
            if(Natural)return Depth[from]==0 && Depth[to]>0?Keys[Depth[to]-1]:null;
            int level=Math.Min(Keys.Count,Depth[to]);
            return level>Depth[from]?Keys[level-1]:null;
        }
        private static string Count(int n,string text)=>n+" "+text+(n==1?"":"s");
        internal string Summary=>string.Join("   ·   ",new[]{Count(Settlements.Count,"settlement"),
            Count(Lots.Count(l=>l.Kind==1),"shop"),Count(Lots.Count(l=>l.Kind==Cavern),"cave"),
            Count(Lots.Count(l=>l.Kind==Fortress),"dungeon"),Count(Chests.Count,"chest"),Count(Keys.Count,"road tool")});

        internal WorldSites(Continent a,WorldOptions options,Continent night=null,JourneyOptions journey=null)
        {
            Residents=options.Residents;
            var random=new Random(a.Seed^0x25bd8);
            int count=a.Hubs.Length;
            var fields=Enumerable.Range(0,count).ToArray();
            var wave=new Queue<int>();
            wave.Enqueue(a.Home);Depth[a.Home]=0;
            while(wave.TryDequeue(out int here))
            foreach(var e in a.Links)
            {
                int there=e.A==here?e.B:e.B==here?e.A:-1;
                if(there>=0 && Depth.TryAdd(there,Depth[here]+1))wave.Enqueue(there);
            }
            if(Depth.Count!=count)throw new InvalidOperationException("Unreachable region in the road plan.");
            Natural=a.Regional;
            if(Natural)
            {
                foreach(int n in fields)Depth[n]=a.District[n];
                Taken.UnionWith(a.Approaches);
                if(night!=null)Taken.UnionWith(night.Approaches);
            }
            if(journey!=null)
            {
                if(journey.Count is <2 or >12)throw new InvalidOperationException("Choose between 2 and 12 dungeons.");
                ChapterTools=DungeonWindow.PlanTools(a.Seed,journey.Count,journey.Tools?0:4);
            }
            // Assign requirements to entire distance bands, including loop
            // roads. Returning to an earlier band is always free.
            if(options.Locks || Natural)
            {
                WorldTool[] tools=[
                    new(ItemId.Hammer,ReceiptId.Hammer,"Hammer","Hammer a stake down"),
                    new(ItemId.Hookshot,ReceiptId.Hookshot,"Hookshot","Hookshot to the post"),
                    new(ItemId.Lamp,ReceiptId.Lamp,"Lamp","Use Lamp on both fires")];
                var roadOrder=tools.OrderBy(_=>random.Next()).ToList();
                if(journey?.Tools==true)
                {
                    // A tool first obtained inside the finale cannot be
                    // required on its approach or handed out on the road.
                    var earned=ChapterTools.Skip(1).Take(journey.Count-1).ToList();
                    roadOrder=earned.Concat(roadOrder.Where(t=>t.Item!=ChapterTools[^1].Item)).DistinctBy(t=>t.Item).ToList();
                    if(Natural && roadOrder.Count(t=>t.Item!=ItemId.Lamp)<Depth.Values.Max())
                        roadOrder=roadOrder.Concat(DungeonWindow.Arsenal.Where(t=>t.Item!=ChapterTools[^1].Item &&
                            t.Item!=ItemId.Bombs)).DistinctBy(t=>t.Item).ToList();
                }
                if(Natural)roadOrder=roadOrder.Where(t=>t.Item!=ItemId.Lamp).ToList();
                if(options.Gear && options.Puzzles)
                {
                    // Keep the native route in order, alternating in seeded
                    // puzzles. Always teach ice on a road out of the home map.
                    var choice=new Random(a.Seed^0x72d39);
                    int[] families=[EnchantedRoad.Sun,EnchantedRoad.Wind,EnchantedRoad.Earth,EnchantedRoad.Fire];
                    var magic=families.OrderBy(_=>choice.Next()).Prepend(EnchantedRoad.Ice).ToArray();
                    if(Natural)
                    {
                        // One elemental crossing per adventure. Keep the first
                        // guardian's native tool useful on a two-pass continent.
                        int slot=journey?.Tools==true && Depth.Values.Max()>1?1:0;
                        roadOrder.Insert(slot,WorldTool.Magic(magic[choice.Next(magic.Length)]));
                    }
                    else for(int i=0;i<magic.Length;i++)roadOrder.Insert(Math.Min(i*2,roadOrder.Count),WorldTool.Magic(magic[i]));
                }
                Keys.AddRange(roadOrder.Take(Depth.Values.Max()));
                ChooseCrossings(Keys,options,Natural,ChapterTools);
            }
            foreach(var p in a.Hubs)Taken.Add(p);
            if(night!=null)
            {
                Portals=fields.Select(n=>PortalPoint(a,night,n)).ToArray();
                for(int g=0;g<Portals.Length;g++)
                {
                    var p=Portals[g];
                    for(int j=-1;j<=3;j++)for(int i=-1;i<=1;i++)Taken.Add(new(p.X+i,p.Y+j));
                    Taken.UnionWith(DiscoveryTrail(p,a.Hubs[g]));
                }
            }
            foreach(var link in a.Links)foreach(bool side in new[]{true,false})
                for(int i=0;i<=4;i++)for(int k=-1;k<=2;k++)Taken.Add(a.Gate(link,side,i,k));

            bool Interior(int n,PixelPoint p)
            {
                var q=a.Local(n,p);
                return q.X>=2 && q.X<a.Wide(n)-2 && q.Y>=2 && q.Y<a.Tall(n)-2;
            }
            bool Dry(int n,PixelPoint p)=>Interior(n,p) && !a.Water.Contains(p) && !Taken.Contains(p) && !a.Ramps.Contains(p);
            static IEnumerable<PixelPoint> Next(PixelPoint p)
            {
                yield return new(p.X,p.Y+1);yield return new(p.X-1,p.Y);
                yield return new(p.X+1,p.Y);yield return new(p.X,p.Y-1);
            }
            void Keep(PixelPoint p)
            {
                a.Reserve.Add(p);a.Rise[p.Y,p.X]=0;
            }
            // Every tool is immediately beside a guaranteed walkable road,
            // never behind a shop price, an enemy, or its own gate.
            bool Chest(int n,WorldTool key,int spacing=5,bool pearl=false)
            {
                var hub=a.Hubs[n];
                var choices=a.Cells(n).Where(p=>Dry(n,p) && !a.Road.Contains(p) && a.Rise[p.Y,p.X]==0 &&
                    (!pearl || (Math.Abs(hub.X-p.X)+Math.Abs(hub.Y-p.Y)>=12 &&
                        Lots.Concat(Chapters.Where(c=>!c.Dark).Select(c=>c.Lot)).Where(l=>l.Region==n)
                            .All(l=>Math.Abs(l.Door.X-p.X)+Math.Abs(l.Door.Y-p.Y)>=12))) &&
                    !Chests.Any(c=>Math.Abs(c.Cell.X-p.X)+Math.Abs(c.Cell.Y-p.Y)<spacing) &&
                    Next(p).Any(q=>a.Road.Contains(q) && !Taken.Contains(q))).ToList();
                if(choices.Count==0)return false;
                // Keep optional prizes away from the town square and each other.
                var at=key==null?choices.MaxBy(p=>
                    Math.Min(11,Math.Abs(hub.X-p.X)+Math.Abs(hub.Y-p.Y))*.45+
                    Math.Min(12,Chests.Where(c=>c.Region==n).Select(c=>Math.Abs(c.Cell.X-p.X)+Math.Abs(c.Cell.Y-p.Y)).DefaultIfEmpty(12).Min())+
                    (Lots.Any(l=>l.Region==n && Math.Abs(l.Door.X-p.X)+Math.Abs(l.Door.Y-p.Y)<5)?-7:0)+random.NextDouble()*3):Natural?choices.MaxBy(p=>
                    Math.Min(18,Math.Abs(hub.X-p.X)+Math.Abs(hub.Y-p.Y))+(a.Road.Contains(new(p.X,p.Y+1))?2:0)
                    +random.NextDouble()):choices.MinBy(p=>
                    Math.Abs(hub.X-p.X)+Math.Abs(hub.Y-p.Y)+(a.Road.Contains(new(p.X,p.Y+1))?0:3));
                ReceiptId[] supplies=[ReceiptId.FiveRupees,ReceiptId.TwentyRupees,ReceiptId.FiftyRupees,ReceiptId.ThreeBombs,ReceiptId.TenArrows,ReceiptId.PieceOfHeart];
                Chests.Add(new(n,at,key?.Prize??supplies[random.Next(supplies.Length)],key));
                Taken.Add(at);Keep(at);
                return true;
            }
            for(int stage=0;stage<Keys.Count;stage++)
            {
                // The open heartland must offer a genuine detour, away from
                // the blocked road, with no required purchase or random drop.
                var donors=fields.Where(n=>Depth[n]==(Natural?0:stage)).OrderBy(_=>random.Next()).ToArray();
                if(Natural)
                {
                    int Entrance(Continent p)
                    {
                        var e=p.Passes.Single(l=>p.District[l.A]+p.District[l.B]==stage+1);
                        return p.District[e.A]==0?e.A:e.B;
                    }
                    int front=Entrance(a),twin=night==null?front:Entrance(night);
                    donors=donors.Where(n=>n!=front && n!=twin)
                        .OrderBy(n=>Chests.Any(c=>c.Region==n)).ThenBy(n=>n==a.Home)
                        .ThenByDescending(n=>Math.Abs(n%a.Columns-front%a.Columns)+Math.Abs(n/a.Columns-front/a.Columns)).ToArray();
                }
                if(!donors.Any(n=>Chest(n,Keys[stage])))
                    throw new InvalidOperationException("No reachable tool chest. Try Shuffle.");
            }
            int salt=random.Next(10000);
            int Rank(int n)=>a.Cells(n).Count(p=>Dry(n,p) && !a.Road.Contains(p));
            string[] first=["Willow","Cinder","Briar","Fox","Alder","Mist","Amber","Bell","Ash","Hollow","Rowan","Thorn"];
            string[] last=["haven","fall","mere","wick","ford","bank","vale","watch","stead"];
            string Name(int n)=>first[(salt+n)%first.Length]+last[(salt/3+n*5+n/first.Length)%last.Length];
            var darkTaken=new HashSet<PixelPoint>(Taken);
            if(night!=null)
                foreach(var link in night.Links)foreach(bool side in new[]{true,false})
                    for(int i=0;i<=4;i++)for(int k=-1;k<=2;k++)darkTaken.Add(night.Gate(link,side,i,k));
            bool Place(int n,int kind,string name,Continent campaignLand=null,bool embankment=false,int fit=0,bool full=false)
            {
                var land=campaignLand??a;
                var reserved=land.Dark?darkTaken:Taken;
                bool Available(int index,PixelPoint p)=>Interior(index,p) && (embankment || !land.Water.Contains(p)) &&
                    !reserved.Contains(p) && !land.Ramps.Contains(p);
                void Retain(PixelPoint p)
                {
                    land.Reserve.Add(p);land.Rise[p.Y,p.X]=0;
                    if(embankment){land.Water.Remove(p);land.River.Remove(p);}
                }
                // Fit a full facade before considering a compact entrance. Size
                // and storeys are planned before the road or the rooms exist.
                int index=Lots.Count(l=>l.Region==n && l.Kind<Cavern);
                int style=(int)((uint)(a.Seed+n*331+index*137+Chapters.Count*3319)%17);
                bool shrine=kind==Fortress && fit<2;
                int width=kind switch{
                    Fortress when shrine=>fit==0?12:8,
                    Fortress when fit==2=>6,
                    Cavern when fit==0=>8,Cavern when fit==1=>6,>=Cavern=>4,2=>12,3=>8,
                    _=>fit==0 && style%4==0?8:6};
                int floors=kind>=Cavern || fit==2?1:fit==1?2:
                    kind==2?2:kind==3?(style%3==0?2:1):kind==1?2:
                    index==1 || style%4==0?2:style%5==0?3:1;
                // Reserve the full chasm before drawing the approach road.
                // A later building can never consume the launch bank.
                int gap=campaignLand==null?0:DoorReturn(Chapters.Count)-1;
                int height=(kind switch{2=>7,3=>6,>=Cavern=>FrontDepth(width),_=>4})+2*(floors-1)+gap;
                // Grow a shortest-path tree out from the finished main roads.
                // A doorstep may claim a spur only if it misses all foundations.
                var queue=new Queue<PixelPoint>();
                var parent=new Dictionary<PixelPoint,PixelPoint>();
                foreach(var p in land.Cells(n))
                    if(land.Road.Contains(p) && Available(n,p)){parent[p]=p;queue.Enqueue(p);}
                var choices=new List<(PixelPoint p,double cost)>();
                while(queue.TryDequeue(out var p))
                {
                    if(Available(n,new(p.X+1,p.Y)))choices.Add((new(p.X,p.Y-1),random.NextDouble()));
                    foreach(var q in Next(p))
                        if(Available(n,q) && land.Rise[q.Y,q.X]==0 && parent.TryAdd(q,p))queue.Enqueue(q);
                }
                PixelPoint hub=land.Hubs[n];
                bool broad=Math.Min(land.Wide(n),land.Tall(n))>=56;
                bool wilderness=kind>=Cavern;
                var neighbours=(land.Dark?Enumerable.Empty<WorldLot>():Lots)
                    .Concat(Chapters.Where(c=>c.Dark==land.Dark).Select(c=>c.Lot))
                    .Where(l=>l.Region==n).ToArray();
                var best=default(PixelPoint);
                List<PixelPoint> path=null;
                double price=double.PositiveInfinity;
                foreach(var (p,roll) in choices)
                {
                    int left=p.X-(width-2)/2;
                    if(!Interior(n,new(left,p.Y-height)) || !Interior(n,new(left+width-1,p.Y)))continue;
                    bool clear=true;
                    int high=0,wet=0;
                    for(int j=p.Y-height;j<=p.Y && clear;j++)for(int i=left;i<left+width;i++)
                    {
                        PixelPoint q=new(i,j);
                        if(!Available(n,q) || land.Road.Contains(q)){clear=false;break;}
                        if(land.Rise[j,i]>0)high++;
                        if(embankment && land.Water.Contains(q))wet++;
                    }
                    if(!clear || (!parent.ContainsKey(new(p.X+1,p.Y+1))))continue;
                    var walk=new List<PixelPoint>();
                    for(var q=new PixelPoint(p.X,p.Y+1);;q=parent[q])
                    {
                        if(q.X>=left && q.X<left+width && q.Y>=p.Y-height && q.Y<=p.Y){clear=false;break;}
                        walk.Add(q);
                        if(parent[q]==q)break;
                    }
                    if(!clear || walk.Count>(broad && wilderness?28:15))continue;
                    if(embankment)wet+=walk.Count(land.Water.Contains)+(land.Water.Contains(new(p.X+1,p.Y+1))?1:0);
                    // Prefer a short spur and some breathing room, with the
                    // shop on the square, homes along streets and ruins up-slope.
                    int distance=Math.Abs(p.X-hub.X)+Math.Abs(p.Y-hub.Y);
                    if(broad && wilderness && distance<24)continue;
                    double crowd=0;
                    foreach(var prior in neighbours)
                    {
                        int dx=Math.Abs(p.X-prior.Door.X),dy=Math.Abs(p.Y-prior.Door.Y);
                        int lane=Math.Max(dx-(width+prior.Width)/2,dy-(p.Y>prior.Door.Y?height:prior.Depth));
                        if(broad && wilderness!=(prior.Kind>=Cavern) && lane<14){clear=false;break;}
                        crowd+=Math.Max(0,3-lane)*3.6;
                    }
                    if(!clear)continue;
                    double score=walk.Count*1.07+roll*3+high*(kind==Cavern?-.92:kind==Fortress?-.42:.38)+wet*5+crowd+
                        .37*Math.Abs(distance-(kind==1?6:wilderness?(broad?36:17):12));
                    if(score>=price)continue;
                    price=score;path=walk;best=p;
                }
                if(path==null)
                {
                    if(kind==Fortress && fit==2)return !full && Place(n,kind,name,campaignLand,embankment,3,full);
                    if(fit>=2)return false;
                    int next=fit==0 && (kind==Cavern || shrine && width>8 || floors>2 || kind<Cavern && width==8 && floors==2)?1:2;
                    return (!full || next<2) && Place(n,kind,name,campaignLand,embankment,next,full);
                }
                int x0=best.X-(width-2)/2;
                bool buried=kind==Cavern && width>=6 || kind==Fortress && width>=8 && (style%2==0 ||
                    campaignLand==null && !Lots.Any(l=>l.Kind==Fortress) || campaignLand!=null && Chapters.Count==0 ||
                    Enumerable.Range(x0,width).Any(x=>land.Rise[best.Y-height,x]>0));
                for(int j=best.Y-height;j<=best.Y;j++)for(int i=x0;i<x0+width;i++)
                {
                    PixelPoint q=new(i,j);reserved.Add(q);Retain(q);
                    // Keep a stepped headland behind the door. The two front
                    // lanes and the complete tool approach always stay flat.
                    int edge=Math.Min(i-x0,x0+width-1-i),row=j-(best.Y-height);
                    if(buried && j<best.Y-gap && (row<2 || edge==0 || edge==1 && row<height-gap-2))
                        land.Rise[j,i]=row==0 && edge>=2?2:1;
                }
                path.Add(new(best.X+1,best.Y+1));
                foreach(var q in path)
                {
                    land.Road.Add(q);Retain(q);
                    foreach(var b in Next(q))land.Reserve.Add(b);
                }
                int finish=kind switch{1=>3,2=>6,3=>5,_=>random.Next(3)};
                var lot=new WorldLot(n,kind,new(best.X,best.Y-gap),width,height-gap-2*(floors-1),finish,name,floors,buried);
                if(campaignLand==null)Lots.Add(lot);
                else Chapters.Add(new(land.Dark,lot));
                return true;
            }
            if(journey!=null)
            {
                Journey=journey;
                PlanChapters(a,night,(land,n,title,shore,full)=>Place(n,Fortress,title,land,shore,full:full));
                AssignRoadRewards();
            }
            if(options.Towns)
            {
                int goal=Math.Max(1,(count+2)/5);
                foreach(int n in fields.OrderByDescending(n=>n==a.Home).ThenByDescending(Rank))
                {
                    if(Settlements.Count>=goal)break;
                    var name=Name(n);
                    if(!Place(n,1,name+" shop"))continue;
                    Settlements[n]=name;
                    int homes=Settlements.Count==1?4:2;
                    for(int i=1;i<=homes;i++)if(!Place(n,0,$"{name} house {i}"))break;
                }
                if(Settlements.Count==0)throw new InvalidOperationException("No land for a settlement. Try a lower sea level.");
            }
            if(options.Depths)
            {
                int pairs=Math.Max(1,(count+5)/10);
                foreach(int kind in new[]{Fortress,Cavern})
                for(int i=0;i<pairs;i++)
                {
                    var order=fields.OrderBy(n=>Lots.Count(l=>l.Region==n)).ThenByDescending(n=>kind==Fortress?Depth[n]:-Depth[n]).ThenByDescending(Rank);
                    bool Try(bool full)=>order.Any(n=>Place(n,kind,Name(n)+(kind==Fortress?" Keep":" Caverns"),full:full));
                    if(!Try(true) && !Try(false) && i==0)
                        throw new InvalidOperationException("No land for an entrance. Lower the sea or shuffle.");
                }
            }
            if(options.Towns)
            {
                int placed=0;
                foreach(int n in fields.Where(n=>!Settlements.ContainsKey(n)).OrderByDescending(Rank))
                {
                    int kind=placed%3==0?2:placed%3==1?3:0;
                    if(Place(n,kind,Name(n)+(kind==2?" Castle":kind==3?" Temple":" Lodge")) ||
                       Place(n,3,Name(n)+" Shrine") || Place(n,0,Name(n)+" Lodge"))placed++;
                    if(placed>=Math.Max(1,count/3))break;
                }
            }
            if(options.Loot)
            {
                foreach(int n in fields.OrderBy(_=>random.Next()).Take((count*2+2)/3))Chest(n,null);
            }
            // These optional draws come last. Neither features nor the
            // permanent tool order depend on the loot roll or inventory.
            if(options.Gear)
            {
                int index=0;
                foreach(int n in fields.OrderBy(n=>n==a.Home?0:1).ThenBy(_=>random.Next())
                    .Concat(fields.OrderBy(_=>random.Next()).Take((count+2)/3)))
                {
                    if(index==RelicShape.All.Length-Keys.Count(t=>t.Family>0))break;
                    if(!Chest(n,null))continue;
                    Chests[^1]=Chests[^1] with {Relic=index++};
                }
                if(index==0)throw new InvalidOperationException("No safe space for enchanted gear. Try another world seed.");
            }
            // Reserve these last, after every required route, tool and relic
            // roll. The pearl must be accessible without entering the dark.
            if(night!=null && (journey!=null || options.Loot || options.Gear))
            {
                foreach(int kind in new[]{0,1,2})
                {
                    var order=fields.Where(n=>kind!=0 || Depth[n]==0)
                        .OrderBy(n=>kind==0 && n==a.Home?1:0)
                        .ThenBy(n=>Chests.Count(c=>c.Region==n)).ThenBy(n=>random.Next()).ToArray();
                    if(!order.Any(n=>Chest(n,null,5,kind==0)) && !order.Any(n=>Chest(n,null,2,kind==0)))
                        throw new InvalidOperationException("No reachable space for the pearl and charm chests. Try a larger field.");
                    Chests[^1]=kind==0?Chests[^1] with {Prize=ReceiptId.MoonPearl}:Chests[^1] with {Charm=kind};
                }
            }
        }
    }
}
