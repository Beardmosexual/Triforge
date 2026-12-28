using Avalonia;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal static int PatrolBudget(int rate,int width,int height)=>rate<=0?0:
        Math.Clamp((int)Math.Round(rate*((double)width*height/1024)),rate,56);

    internal sealed partial class ShapeWindow
    {
        // The normal population brush still owns the initial sites, named
        // enemies and variants. Only ordinary wildlife fills the larger gaps.
        internal static int FillWilderness(BookMap map,WorldBook world,DecorBook decor,EventBook book,
            PixelPoint hub,int goal,int seed,IEnumerable<PixelPoint> roads)
        {
            if(goal<=0)return 0;
            string key=EventBook.FieldKey(map.Id);
            var local=book.Events.Where(e=>e.Map==key).ToArray();
            int have=local.Count(e=>e.Encounter is {Rank:<4,DefeatSwitch:0});
            if(have>=goal)return 0;
            int w=map.Width,h=map.Height;
            var marks=decor.Depth.GetValueOrDefault($"{FieldKey(map.Id)}/0/{w}/{h}");
            var types=world.Tilesets?.FirstOrDefault(t=>t.Id==map.Tileset)?.Types;
            if(marks==null || types==null)return 0;
            var lower=map.GetTiles();var upper=BookUpper.Decode(map.Upper,w*h);
            var stop=new HashSet<PixelPoint>();var busy=new HashSet<PixelPoint>();
            var sites=new List<PixelPoint>();
            var paths=roads.ToHashSet();
            var settlement=new SettlementSpace(w,h);
            void Keep(int x,int y,int radius)
            {
                for(int v=-radius;v<=radius;v++)for(int u=-radius;u<=radius;u++)busy.Add(new(x+u,y+v));
            }
            Keep(hub.X,hub.Y,4);
            if(world.Start is {Room:null} s && s.Map==map.Id)Keep(s.X,s.Y,6);
            foreach(var e in local)
            {
                if(e.Encounter is {} foe)
                {
                    sites.Add(new(e.X,e.Y));
                    if(foe.Rank==4 || foe.DefeatSwitch>0)Keep(e.X,e.Y,6);
                    continue;
                }
                Keep(e.X,e.Y,e.RoadGate!=null || e.Discovery>0?5:e.Villager!=null?4:3);
                if(e.Pages.Any(p=>p.Trigger==EventTrigger.Touch || p.Priority==EventPriority.Same))
                    stop.Add(new(e.X,e.Y));
                if(e.RoadGate is {} gate)
                    for(int i=0;i<=gate.Gap+2;i++)
                    {
                        int x=e.X-i*gate.DX,y=e.Y-i*gate.DY;
                        Keep(x,y,3);
                        if(i<=gate.Gap)stop.Add(new(x,y));
                    }
            }
            foreach(var e in book.Events)
            foreach(var page in e.Pages)
            foreach(var cmd in page.Commands)
                if(cmd.Op=="transfer" && cmd.Arg(0)==3 && cmd.Arg(1)==map.Id)Keep(cmd.Arg(2),cmd.Arg(3),4);
            foreach(var (pos,m) in marks)
            {
                int x=pos&65535,y=pos>>16;
                if(VillageRoad(m))paths.Add(new(x,y));
                if((m.Design!=null || m.Terrain=="structure") && (uint)x<w && (uint)y<h && lower[y*w+x]==m.Tile)
                    settlement.Building(x,y);
                if(m.Cascade!=null || m.Crossing!=null || m.Ramp)Keep(x,y,1);
            }
            settlement.Streets(paths.Select(p=>(p.X,p.Y)));
            goal=settlement.Budget(goal);
            if(have>=goal)return 0;
            // Follow actual ground from the hub with every item gate shut.
            var seen=new HashSet<PixelPoint>();
            var todo=new Queue<PixelPoint>();todo.Enqueue(hub);
            while(todo.TryDequeue(out var p))
            {
                int x=p.X,y=p.Y;
                if((uint)x>=w || (uint)y>=h || stop.Contains(p) || seen.Contains(p))continue;
                int i=y*w+x,t=lower[i]-BookMap.OwnBase;
                var m=marks.GetValueOrDefault((y<<16)|x);
                if((uint)t>=types.Length || types[t]!=0 || m==null || m.Tile!=lower[i] || m.Surface>0 ||
                    m.WaterArt || m.Terrain is "auto:lake" or "dark:pool" || m.Crossing!=null ||
                    upper[i]>=0 && world.UpperSolid?.Contains(upper[i])==true)continue;
                seen.Add(p);
                todo.Enqueue(new(x-1,y));todo.Enqueue(new(x+1,y));todo.Enqueue(new(x,y-1));todo.Enqueue(new(x,y+1));
            }
            static int Dist(PixelPoint a,PixelPoint b)=>Math.Max(Math.Abs(a.X-b.X),Math.Abs(a.Y-b.Y));
            // A road shoulder should be visible from a normal walk but never
            // occupy the path, its junctions or the two border lanes.
            var roadside=new HashSet<PixelPoint>();
            foreach(var p in paths)
                for(int y=-5;y<=5;y++)for(int x=-5;x<=5;x++)
                {
                    var q=new PixelPoint(p.X+x,p.Y+y);
                    if(Math.Abs(x)<=1 && Math.Abs(y)<=1)busy.Add(q);
                    else roadside.Add(q);
                }
            var choices=new List<(PixelPoint p,int habitat,int roll,bool road)>();
            var rng=new Random(seed^0x63fac);
            foreach(var p in seen.OrderBy(p=>p.Y).ThenBy(p=>p.X))
            {
                int x=p.X,y=p.Y;
                if(x<3 || y<3 || x>=w-3 || y>=h-3 || settlement.Quiet(x,y) || busy.Contains(p) || upper[y*w+x]>=0)continue;
                var m=marks[(y<<16)|x];
                if(m.Terrain is not ("wild:soil" or "auto:hill") || m.Stamp!=null || m.Crown>=0 ||
                    m.Detail>=0 || m.Plant!=0 || m.Rise>0 && m.Surface!=0 || m.Trail || m.Ramp)continue;
                if(!seen.Contains(new(x-1,y)) || !seen.Contains(new(x+1,y)) ||
                    !seen.Contains(new(x,y-1)) || !seen.Contains(new(x,y+1)))continue;
                int habitat=m.Biome switch{8=>1,4 or 5=>2,2 or 3=>3,6=>4,14=>6,>=10 and <=15=>5,_=>0};
                choices.Add((p,habitat,rng.Next(1000),roadside.Contains(p)));
            }
            // A water-heavy map may have hundreds of tiles but only one beach.
            // Leave breathing room and respect the live actor cap.
            int need=Math.Min(goal-have,(choices.Count+23)/24);
            var distance=choices.Select(c=>sites.Count==0?20:sites.Min(s=>Dist(c.p,s))).ToArray();
            int added=0;
            while(added<need)
            {
                int best=-1,top=int.MinValue;
                for(int i=0;i<choices.Count;i++)
                {
                    if(distance[i]<5)continue;
                    var c=choices[i];
                    int score=1000*Math.Min(distance[i],16)+c.roll+(c.road?(added%3==2?500:6300):0)
                        -(settlement.Fringe(c.p.X,c.p.Y)?12000:0);
                    if(score>top){top=score;best=i;}
                }
                if(best<0)break;
                var (point,habitat,_,road)=choices[best];
                if(road && habitat is 0 or 3 && rng.Next(3)==0)habitat=7;
                // Keep hard hitters for explicitly rolled sites and bosses.
                var pool=Residents[habitat].Where(t=>t is not (SpriteId.Hinox or SpriteId.Lynel or SpriteId.RedBari)).ToArray();
                int type=(int)pool[rng.Next(pool.Length)];
                book.Events.Add(new ScriptEvent{Id=book.NewEventId(),Map=key,X=point.X,Y=point.Y,
                    Name=SiteTitle(0,type),Pages=[EnemyPage(type)],Encounter=new FieldEncounter(Habitat:Habitats[habitat])});
                added++;
                for(int i=0;i<choices.Count;i++)distance[i]=Math.Min(distance[i],Dist(point,choices[i].p));
            }
            return added;
        }
    }
}
