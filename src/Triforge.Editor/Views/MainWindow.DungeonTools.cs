using Avalonia;
using Avalonia.Controls;
using Triforge.Api;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class DungeonWindow
    {
        // Preserve the original five menu indices, including the no-tool preset.
        internal static readonly WorldTool[] Arsenal=[
            new(ItemId.Hookshot,ReceiptId.Hookshot,"Hookshot","Hook the far post"),
            new(ItemId.Hammer,ReceiptId.Hammer,"Hammer","Hammer a stake down"),
            new(ItemId.Lamp,ReceiptId.Lamp,"Lamp","Light both braziers"),
            new(ItemId.Bow,ReceiptId.BowAndArrows,"Bow","Shoot the bullseye"),
            new(ItemId.Bombs,ReceiptId.ThreeBombs,"Bombs","Bomb the cracked stone"),
            new(ItemId.FireRod,ReceiptId.FireRod,"Fire Rod","Melt the ice with fire"),
            new(ItemId.IceRod,ReceiptId.IceRod,"Ice Rod","Freeze the flame"),
            new(ItemId.CaneOfSomaria,ReceiptId.CaneOfSomaria,"Cane of Somaria","Make a block at the plate"),
            new(ItemId.Boomerang,ReceiptId.Boomerang,"Boomerang","Hit the spinning switch")
        ];
        internal readonly ComboBox ToolOrder=Pick("Shuffled tools","Hookshot first","Hammer first","Lamp first","Boss seals only",
            "Bow first","Bombs first","Fire Rod first","Ice Rod first","Cane of Somaria first","Boomerang first");
        // Slot zero is the open entrance. Slot i+1 is the tool taught by
        // dungeon i. The last tool is for the finale, with no outgoing gate.
        internal WorldTool[] Tools=[];

        internal static WorldTool[] PlanTools(int seed,int count,int mode)
        {
            var result=new WorldTool[count+1];
            if(mode==4 || count<2)return result;
            var rng=new Random(seed^0x4d6170);
            var deck=(WorldTool[])Arsenal.Clone();
            for(int i=1;i<result.Length;i++)
            {
                int slot=(i-1)%deck.Length;
                if(slot==0)
                {
                    rng.Shuffle(deck);
                    int first=i==1 && mode>0 ? Array.IndexOf(deck,Arsenal[mode<=3?mode-1:mode-2]) :
                        deck[0]==result[i-1]?1:0;
                    (deck[0],deck[first])=(deck[first],deck[0]);
                }
                result[i]=deck[slot];
            }
            return result;
        }

        internal string ToolLegend()=>Tools.Length<2 || Tools[1]==null
            ?"Gold leads to the first portal. Blue portals open after their guardians fall."
            :string.Join("    ",Tools.Take(ChapterCount).Select((t,i)=>t==null?"1 · Open":$"{i+1} · {t.Label}"));
        private string ToolNote(int chapter)
        {
            if(Tools.Length<2 || Tools[1]==null)return "";
            var earned=Tools[chapter+1];
            return "\nEnter with "+(Tools[chapter]?.Label??"no tool")+
                (Tools.Take(chapter+1).Contains(earned)?"   ·   Reuse ":"   ·   Earn ")+earned.Label;
        }

        // The actual road targets and both cells of the chasm need clear
        // ground. Never cover an authored decoration with a temporary bridge.
        internal static bool FitsTool(DungeonSite site,PixelPoint p,WorldTool tool)
        {
            if(tool==null)return true;
            if(p.Y<2 || site.Clear==null || p.X<0 || p.X+1>=site.Clear.GetLength(1) || p.Y+3>=site.Clear.GetLength(0))return false;
            for(int i=0;i<2;i++)
            for(int j=0;j<=(tool.Item==ItemId.Hookshot?2:0);j++)
                if(!site.Clear[p.Y+j,p.X+i])return false;
            return true;
        }

        private static void GiveTool(List<EventCommand> list,WorldTool tool)
        {
            // Use the normal pickup. Its animation can time out during a
            // transition, so confirm receipt before marking the reward spent.
            int id=(int)tool.Item;
            list.AddRange([new("if",null,3,id),new("else"),EventCommand.Give(tool.Prize),new("end"),
                new("if",null,3,id),new("else"),new("itemlevel",null,id,1),new("end")]);
        }

        // Validate what will actually be saved, independently of the preview.
        // Assume a fresh inventory, no purchases, drops or story equipment.
        internal void VerifyToolChain(EventBook book,List<BookPlace> places)
        {
            if(!Campaign)return;
            var home=_owner._project.Start;
            var walk=(bool[,])Site.Walk.Clone();
            foreach(var f in Facades.Values)
            foreach(var (x,y,k) in Panels(f.Door,FrontWidth(f.Art)))
                if(y<f.Door.Y && f.Art[k]!=null)walk[y,x]=false;
            if(places.Count!=ChapterCount || Tools.Length!=places.Count+1 || Tools[0]!=null ||
                Portals.Count!=places.Count || home is not {Room:null} || home.Map!=Site.Map.Id ||
                !Walkable(walk,new(home.X,home.Y),Portals,tools:Tools))
                throw new InvalidOperationException("The entrances no longer have safe approaches and returns.");
            var owned=new HashSet<ItemId>();
            int previous=0;
            for(int i=0;i<places.Count;i++)
            {
                var place=places[i];var point=Portals[i];var need=Tools[i];
                var level=Levels.First(f=>f.Chapter==i);
                int entry=level.Id(level.Draft.Start);
                void Require(bool ok,string message)
                {
                    if(!ok)throw new InvalidOperationException($"Dungeon {i+1} · {message}");
                }
                Require(need==null || owned.Contains(need.Item),"The tool is behind its own gate.");
                Require(FitsTool(Site,point,need),"A tool target would cover scenery.");
                for(int lane=0;lane<(need==null && !Facades.ContainsKey(i)?1:2);lane++)
                {
                    var ev=book.Events.SingleOrDefault(e=>e.Map==Site.Script && e.X==point.X+lane && e.Y==point.Y);
                    var open=ev?.Pages.LastOrDefault();
                    Require(open!=null && open.Trigger==EventTrigger.Touch && open.Switch1==previous &&
                        open.Commands is [{Op:"transfer"} cmd] && cmd.Arg(0)==2 && cmd.Arg(1)==entry &&
                        cmd.Arg(2)==15+lane && cmd.Arg(3)==26,"The entrance or its guardian seal is missing.");
                    Require(need==null?ev.RoadGate==null && open.Item<0 && string.IsNullOrEmpty(open.SelfSwitch):
                        ev.RoadGate==new RoadTrial(need.Item,1,lane) && ev.Pages.Count==2 &&
                        ev.Pages[0].Trigger==EventTrigger.Action && ev.Pages[0].Commands.All(c=>c.Op=="text") &&
                        open.Item==need.PageItem && open.SelfSwitch=="A","A gate could be skipped or cannot be operated.");
                }
                for(int lane=0;lane<2;lane++)
                    Require(book.Events.Any(e=>e.Map==EventBook.MapKey(true,entry) && e.X==15+lane && e.Y==28 &&
                        e.Pages is [{Trigger:EventTrigger.Touch,Commands:[{Op:"transfer"} r]}] &&
                        r.Arg(0)==3 && r.Arg(1)==Site.Map.Id && r.Arg(2)==point.X && r.Arg(3)==point.Y+Site.ReturnGap),
                        "A return landing is missing.");
                var victory=book.Events.SingleOrDefault(e=>e.Map==EventBook.MapKey(true,place.BossRoom) &&
                    e.Pages[0].Trigger==EventTrigger.Autorun && e.Pages[0].Switch1==place.GuardianSwitch);
                Require(victory!=null && place.GuardianSwitch>0 && place.GuardianSwitch!=previous,"Missing guardian reward.");
                var commands=victory.Pages[0].Commands;
                Require(commands.Any(c=>c.Op=="selfswitch") && (i==places.Count-1
                    ?commands.LastOrDefault()?.Op=="endgame"
                    :commands.LastOrDefault() is {Op:"transfer"} back && back.Arg(0)==3 && back.Arg(1)==Site.Map.Id &&
                        back.Arg(2)==point.X && back.Arg(3)==point.Y+Site.ReturnGap),
                    "The boss must return to safe ground or finish the campaign.");
                var floors=Levels.Where(f=>f.Chapter==i).ToList();
                var end=floors.Last();
                CheckVault(book,place,Tools,i,floors.SelectMany(f=>f.Rooms.Keys.Select(f.Id)),end.Id(end.Quest.BossKey),
                    floors.SelectMany(f=>f.Rooms.Where(p=>p.Value.ToolChest!=null).Select(p=>f.Id(p.Key))).DefaultIfEmpty(-1).Single());
                if(i+1<places.Count && Tools[i+1] is {} reward)owned.Add(reward.Item);
                previous=place.GuardianSwitch;
            }
        }
    }
}
