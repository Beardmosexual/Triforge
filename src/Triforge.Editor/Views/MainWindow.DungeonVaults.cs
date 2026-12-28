using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class DungeonWindow
    {
        internal static WorldTool VaultTool(WorldTool[] tools,int chapter)=>
            tools!=null && chapter>=0 && chapter+1<tools.Length ? tools[chapter+1] : null;

        internal static void PlanVault(List<Level> levels,WorldTool[] tools)
        {
            var last=levels[^1];
            if(VaultTool(tools,last.Chapter) is not {} tool || levels.Any(l=>l.Quest?.Problem!=null) ||
                last.Boss<0 || last.Quest==null)return;
            int gold=last.Id(last.Quest.BossKey);
            int boss=last.Id(last.Boss);
            var graph=new DungeonKeys.Graph(levels);
            // A gold gate may have more than one face. Remove the arena entirely
            // when choosing a cache, even if a shortcut through it looks shorter.
            var from=graph.Distances(graph.Start,boss);
            if(!from.TryGetValue(gold,out int length) || !graph.Rooms[gold].Combination.Any(t=>t.Tool==tool.Item) ||
                graph.Rooms[gold].Key!=ReceiptId.BigKey || graph.Rooms[gold].Prize.HasValue)
            {
                last.Quest.Problem="The tool puzzle cannot reach the gold key before the boss.";
                return;
            }
            last.Rooms[last.Boss]=last.Rooms[last.Boss] with {Ward=tool.Item};
            var back=graph.Distances(gold,boss);
            // Prefer a room halfway along the route, including the stair links.
            // A side room or the gold key room works on short plans. Use
            // the entrance only when there is no other pre-boss chamber.
            int pick=from.Keys.Where(id=>graph.Rooms[id].Trial==null && back.ContainsKey(id))
                .OrderBy(id=>id==graph.Start?2:id==gold?1:0)
                .ThenBy(id=>from[id]+back[id]-length+Math.Abs(from[id]-back[id]))
                .ThenBy(id=>graph.Rooms[id].Guards.Count).ThenBy(id=>id).DefaultIfEmpty(-1).First();
            if(pick<0){last.Quest.Problem="Leave one room free for the dungeon tool.";return;}
            var level=levels.Single(f=>f.Bank==pick>>8);
            int cell=pick&255;
            level.Rooms[cell]=level.Rooms[cell] with {ToolChest=new(tool.Item)};
        }

        private static void VaultPreview(Picture picture,ItemId tool,bool ward=false,RoadTrial[] plan=null)
        {
            void Paint(ModImage image,int x,int y,int foot)
            {
                var pixels=image.GetPixels();
                for(int i=0;i<pixels.Length;i++)
                {
                    uint c=pixels[i];if(c==0)continue;
                    int u=x+i%image.Width,v=y+i/image.Width;
                    if((uint)u>=picture.Width || (uint)v>=picture.Height)continue;
                    int j=(v*picture.Width+u)*4;
                    picture.Bgra[j]=(byte)(c>>16);picture.Bgra[j+1]=(byte)(c>>8);
                    picture.Bgra[j+2]=(byte)c;picture.Bgra[j+3]=255;
                }
            }
            if(!ward)RoadArt.DrawVault(0,0,Paint);
            foreach(var step in plan??[new RoadTrial(tool,1,0)])
            for(int lane=0;lane<2;lane++)
            {
                var target=step with {Lane=lane};
                var (gx,gy)=ward?(VaultLayout.WardX+lane,VaultLayout.WardY):VaultLayout.Cell(target);
                RoadArt.Draw(target,gx*16,gy*16,false,false,Paint);
                if(lane==0 && plan is {Length:>1})RoadArt.StationMarker(target,gx*16,gy*16,step.Requires==0,Paint);
            }
        }

        private static void WriteVault(EventBook book,BookPlace place,List<Level> levels,WorldTool[] tools,int chapter,int permit)
        {
            if(VaultTool(tools,chapter) is not {} tool)return;
            var end=levels[^1];
            int key=end.Id(end.Quest.BossKey);
            var plan=end.Rooms[end.Quest.BossKey].Combination;
            string instructions=tool.Barrier+". Face north and press Y.";
            string clue=null;
            foreach(var level in levels)
            foreach(var (cell,room) in level.Rooms)
            {
                if(room.ToolChest is not {} chest)continue;
                // These are layout cells on the same floor. Describe the
                // treasure from the locked door, never from an editor index.
                int door=end.Quest.BossKey;
                var side=Address.Compass(cell%16-door%16,cell/16-door/16);
                var where=level==end?(side=="here"?"nearby":side+" of here"):"on "+FloorName(level.Number);
                clue=$"The {tool.Label} lies in a purple chest {where}.";
                var pickup=new ScriptEvent{Id=book.NewEventId(),Name="Tool chest · "+place.Name,
                    Map=EventBook.MapKey(true,level.Id(cell)),X=chest.X,Y=chest.Y};
                var page=pickup.Pages[0];
                page.Trigger=EventTrigger.Action;page.Sprite=(int)SpriteId.PurpleChest;
                page.FixedFacing=true;page.Stepping=false;page.GameBehavior=false;
                GiveTool(page.Commands,tool);
                page.Commands.Add(EventCommand.SetSwitch(permit,true));
                Tell(page.Commands,$"Use the {tool.Label} for the gold key and the boss shield.");
                if(plan.Length>1)ExplainVault(page.Commands,plan);
                else Tell(page.Commands,instructions);
                pickup.Pages.Add(new EventPage{Switch2=permit,Trigger=EventTrigger.Call,Priority=EventPriority.Below});
                book.Events.Add(pickup);
            }
            WriteStations(book,place,key,plan,permit,clue);
            for(int lane=0;lane<2;lane++)
            {
                var seal=new ScriptEvent{Id=book.NewEventId(),Name="Boss shield · "+place.Name,Map=EventBook.MapKey(true,place.BossRoom),
                    X=VaultLayout.WardX+lane,Y=VaultLayout.WardY,RoadGate=new(tool.Item,1,lane)};
                var hint=seal.Pages[0];
                hint.Trigger=EventTrigger.Action;hint.FixedFacing=true;hint.Stepping=false;
                Tell(hint.Commands,$"Break the guard with the {tool.Label}. "+instructions);
                seal.Pages.Add(new EventPage{Trigger=EventTrigger.Call,Priority=EventPriority.Below,Switch2=permit,Item=tool.PageItem,SelfSwitch="A"});
                book.Events.Add(seal);
            }
        }

        internal static void CheckVault(EventBook book,BookPlace place,WorldTool[] tools,int chapter,
            IEnumerable<int> rooms,int gold,int? expectedChest=null)
        {
            if(VaultTool(tools,chapter) is not {} tool)return;
            var keys=rooms.Select(r=>EventBook.MapKey(true,r)).ToHashSet();
            string boss=EventBook.MapKey(true,place.BossRoom);
            var local=book.Events.Where(e=>keys.Contains(e.Map)).ToList();
            void Require(bool ok,string why)
            {
                if(!ok)throw new InvalidOperationException($"{place.Name} · {why}");
            }
            Require(gold>=0 && gold!=place.BossRoom,"Missing gold key puzzle.");
            var plan=VaultPlan(tools,chapter,gold);
            int permit=0;
            var assigned=new HashSet<int>();
            foreach(bool ward in new[]{false,true})
            {
                string map=ward?boss:EventBook.MapKey(true,gold);
                var gates=local.Where(e=>e.Map==map && e.RoadGate!=null).ToList();
                RoadTrial[] expectedSteps=ward?[new RoadTrial(tool.Item,1,0)]:plan;
                Require(gates.Count==expectedSteps.Length*2,ward?"Missing boss shield.":"Missing vault target.");
                foreach(var step in expectedSteps)
                for(int i=0;i<2;i++)
                {
                    var target=step with {Lane=i};
                    var (x,y)=ward?(VaultLayout.WardX+i,VaultLayout.WardY):VaultLayout.Cell(target);
                    var e=gates.FirstOrDefault(v=>v.X==x && v.Y==y);
                    Require(e!=null && e.Pages.Count==2 && assigned.Add(e.Id) &&
                        !local.Any(v=>v!=e && v.Map==map && v.X==x && v.Y==y),"A puzzle target is missing or overlapped.");
                    if(permit==0)permit=e.Pages.Last().Switch2;
                    Require(e.RoadGate==target &&
                        e.Pages is [{Trigger:EventTrigger.Action,Switch1:0,Switch2:0,Variable:0,GearFamily:0} closed,
                         {Trigger:EventTrigger.Call,SelfSwitch:"A",Switch1:0,Variable:0,GearFamily:0,Commands:[]} open] &&
                        closed.Commands.All(c=>c.Op is "text" or "say" or "if" or "else" or "end") &&
                        open.Item==Arsenal.First(t=>t.Item==target.Tool).PageItem && permit>0 && open.Switch2==permit,
                        ward?"The boss shield needs its dungeon tool.":"A gold key barrier is missing or bypassed.");
                }
            }
            Require(book.Events.Count(e=>e.Name?.StartsWith("Tool chest · ")==true && e.Pages.Last().Switch2==permit)==1,
                "Each dungeon needs a separate chest for its shield.");
            var chests=local.Where(e=>e.Name.StartsWith("Tool chest · ")).ToList();
            Require(!local.Any(e=>e.Map==boss && e.Pages.Any(p=>p.Commands.Any(c=>c.Op is "item" or "itemlevel"))),
                "A tool is still behind its own boss.");
            Require(chests.Count==1,"Missing tool chest.");
            var chest=chests[0];
            Require(chest.Map!=boss && chest.X is >=18 and <=24 && chest.Y is >=18 and <=23 &&
                (expectedChest==null || chest.Map==EventBook.MapKey(true,expectedChest.Value)) &&
                chest.Pages is [{Trigger:EventTrigger.Action,Switch1:0,Switch2:0,Variable:0,GearFamily:0} first,
                    {Trigger:EventTrigger.Call,Switch1:0,Variable:0,GearFamily:0} done] && first.Item<0 && string.IsNullOrEmpty(first.SelfSwitch) &&
                done.Switch2==permit && done.Item<0 && first.Sprite==(int)SpriteId.PurpleChest && first.FixedFacing && !first.GameBehavior &&
                !local.Any(e=>e!=chest && e.Map==chest.Map && e.X==chest.X && e.Y==chest.Y),
                "The tool chest is locked or misplaced.");
            var commands=chest.Pages[0].Commands;
            var expected=new List<EventCommand>();GiveTool(expected,tool);expected.Add(EventCommand.SetSwitch(permit,true));
            Require(commands.Count>=expected.Count && expected.Select((c,i)=>c.Op==commands[i].Op &&
                c.N.SequenceEqual(commands[i].N)).All(ok=>ok),"The dungeon tool cannot be collected.");
        }
    }
}
