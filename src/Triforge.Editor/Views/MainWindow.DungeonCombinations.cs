using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class DungeonWindow
    {
        // Slot i contains the previous chapter's reward. Never sample the
        // remaining deck, road chests, random drops, or optional purchases.
        internal static RoadTrial[] VaultPlan(WorldTool[] tools,int chapter,int cell)
        {
            if(VaultTool(tools,chapter) is not {} prize)return [];
            var earlier=tools.Take(chapter+1).Where(t=>t!=null && t.Item!=prize.Item)
                .Select(t=>t.Item).Distinct().ToArray();
            int seed=unchecked((cell&255)*137+chapter*301+(int)prize.Item);
            foreach(var item in earlier)seed=unchecked(seed*31+(int)item);
            var random=new Random(seed);
            random.Shuffle(earlier);
            int count=chapter==0?1:chapter<3?2:3;
            if(earlier.Length<count-1)throw new InvalidOperationException("A vault needs a tool from a later dungeon.");
            var items=earlier.Take(count-1).Append(prize.Item).ToArray();
            // Alternate a familiar opener, a new opener, and two independent
            // side targets. The new item always has a role in this chamber.
            if(chapter==2 || chapter>2 && chapter%3==1)
                (items[0],items[^1])=(items[^1],items[0]);
            else if(count==3 && chapter%3==2)
                (items[1],items[^1])=(items[^1],items[1]);
            int first=chapter==1?VaultLayout.East:chapter==2?VaultLayout.West:random.Next(1,3);
            bool parallel=count==3 && chapter%3==0;
            var plan=new List<RoadTrial>();
            int required=0;
            for(int n=0;n<count;n++)
            {
                int spot=n==count-1?VaultLayout.Gate:n==0?first:3-first;
                var tool=items[n];
                plan.Add(new RoadTrial(tool,VaultLayout.Face(spot,tool),0)
                    {Station=spot,Requires=parallel && n==1?0:required});
                required|=1<<spot;
            }
            if(!VaultLayout.Solvable(plan))throw new InvalidOperationException("The vault targets cannot be completed in order.");
            return plan.ToArray();
        }

        private static string NameOf(ItemId item)=>Arsenal.First(t=>t.Item==item).Label;
        private static string StationName(RoadTrial step)=>step.Station switch
        {
            VaultLayout.East=>"East",VaultLayout.West=>"West",_=>"Gate"
        };
        private static string Aim(RoadTrial step)=>step.Face switch {4=>"right",3=>"left",_=>"up"};
        private static string CombinationInfo(RoadTrial[] plan)
        {
            bool both=plan.Length==3 && plan[1].Requires==0;
            return (both?"Sides in either order\n":"")+string.Join("\n",plan.Select(t=>
                StationName(t)+"  ·  "+NameOf(t.Tool)+"  ·  "+Aim(t)));
        }

        private static void ExplainVault(List<EventCommand> text,RoadTrial[] plan)
        {
            bool both=plan.Length==3 && plan[1].Requires==0;
            if(both)Tell(text,"Start on either side. Both release the gate.");
            foreach(var t in plan)
                Tell(text,$"{StationName(t)} - {NameOf(t.Tool)}. Face {Aim(t)} and press Y.");
        }

        private static void WriteStations(EventBook book,BookPlace place,int key,RoadTrial[] plan,int permit,string clue)
        {
            foreach(var stage in plan)
            for(int i=0;i<2;i++)
            {
                var t=stage with {Lane=i};
                var tool=Arsenal.First(p=>p.Item==t.Tool);
                var (x,y)=VaultLayout.Cell(t);
                string title=t.Station==0?"Gold key":StationName(t)+" switch";
                var e=new ScriptEvent{Id=book.NewEventId(),Name=title+" · "+place.Name,
                    Map=EventBook.MapKey(true,key),X=x,Y=y,RoadGate=t};
                var page=e.Pages[0];
                page.Trigger=EventTrigger.Action;page.FixedFacing=true;page.Stepping=false;
                if(clue!=null)page.Commands.Add(new("if",null,0,permit,1));
                if(plan.Length>1)ExplainVault(page.Commands,plan);
                Tell(page.Commands,$"Use the {tool.Label}. {tool.Barrier}. Face {Aim(t)} and press Y.");
                if(clue!=null){page.Commands.Add(new("else"));Tell(page.Commands,clue);page.Commands.Add(new("end"));}
                e.Pages.Add(new EventPage{Trigger=EventTrigger.Call,Priority=EventPriority.Below,Switch2=permit,
                    Item=tool.PageItem,SelfSwitch="A"});
                book.Events.Add(e);
            }
        }
    }
}
