using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    // Reserve the names and anonymous references used by hand-authored events.
    // Never borrow the range that mirrors the game's story state.
    private sealed class QuestFlags
    {
        private readonly EventBook _book;
        private readonly HashSet<int> _taken=new();
        internal QuestFlags(EventBook book)
        {
            _book=book;
            foreach(var g in book.Gates??[])if(g.Kind is GateKind.Switch or GateKind.Variable)_taken.Add(g.A);
            foreach(var e in book.Common){_taken.Add(e.Switch);Scan(e.Commands);}
            foreach(var p in book.Events.SelectMany(e=>e.Pages))
            {
                _taken.Add(p.Switch1);_taken.Add(p.Switch2);_taken.Add(p.Variable);Scan(p.Commands);
            }
            void Scan(List<EventCommand> commands)
            {
                foreach(var c in commands)
                {
                    foreach(int i in c.N)if(i>0 && i<GameState.First)_taken.Add(i);
                    if(c.Op is "switch" or "variable")
                        for(int n=Math.Max(1,c.Arg(0));n<=Math.Min(c.Arg(1),GameState.First-1);n++)_taken.Add(n);
                }
            }
        }
        internal int New(string name,bool variable=false)
        {
            var list=variable?_book.Variables:_book.Switches;
            int id=list.Count+1;
            while(_taken.Contains(id))id++;
            if(id>=GameState.First)throw new InvalidOperationException("There isn’t enough event space for this campaign.");
            while(list.Count<id-1)list.Add("");
            list.Add(name);_taken.Add(id);return id;
        }
    }

    internal sealed partial class DungeonWindow
    {
        private static readonly string[] RunePositions=["left","middle","right"];
        private static string RuneHint(int[] order)=>
            $"Begin on the {RunePositions[order[0]]}. The {RunePositions[order[1]]} comes before the {RunePositions[order[2]]}.";
        private static EventPage Spent(int flag=0)=>new(){Priority=EventPriority.Below,Trigger=EventTrigger.Call,
            SelfSwitch=flag==0?"A":"",Switch1=flag};
        private static EventCommand MarkUsed()=>new("selfswitch",null,0,1);
        private static EventCommand SetStep(int n,int step)=>new("variable",null,n,n,0,0,step);

        internal sealed record QuestExit(int Kind,int Map,int X,int Y);
        internal void WriteQuests(EventBook book,List<BookPlace> places)
        {
            var exits=new List<QuestExit>();
            if(Linked)for(int i=0;i<ChapterCount;i++)
            {
                var p=Campaign?Portals[i]:Door.Value;
                exits.Add(new(Site.Field?3:0,Site.Map.Id,p.X,p.Y+Site.ReturnGap));
            }
            WriteJourney(_owner,book,places,Levels,exits,Campaign,Rewards.IsChecked==true,_combatData,Campaign?Tools:null);
        }
        internal static void WriteJourney(MainWindow owner,EventBook book,List<BookPlace> places,List<Level> floors,
            List<QuestExit> exits,bool campaign,bool rewards,GameSprites data,WorldTool[] tools=null)
        {
            var flags=new QuestFlags(book);
            ScriptEvent Make(string title,int room,int x,int y,EventTrigger trigger,int sprite=-1)
            {
                var e=new ScriptEvent{Id=book.NewEventId(),Name=title,Map=EventBook.MapKey(true,room),X=x,Y=y};
                var page=e.Pages[0];
                page.Trigger=trigger;page.Priority=EventPriority.Below;page.Sprite=sprite;
                book.Events.Add(e);return e;
            }
            for(int chapter=0;chapter<places.Count;chapter++)
            {
                var place=places[chapter];
                var levels=floors.Where(f=>f.Chapter==chapter).ToList();
                var entry=levels.First();
                var arena=levels.Last();
                place.BossRoom=arena.Id(arena.Boss);
                place.GuardianType=(int)arena.Guardian;
                if(campaign)place.CampaignMap=exits[chapter].Map;
                place.GuardianSwitch=flags.New(place.Name+" · Boss defeated");
                // A standalone dungeon or an existing file may arrive unarmed.
                // Keep the safety net and never downgrade the starting sword.
                var welcome=Make("Enter quest · "+place.Name,entry.Id(entry.Draft.Start),14,25,EventTrigger.Enter);
                welcome.Pages[0].Commands.AddRange([new("if",null,18,(int)Equipment.Sword,1),new("else"),
                    new("equip",null,(int)Equipment.Sword,1),new("end"),new("fullheal")]);
                foreach(var f in levels)
                foreach(var (cell,order) in f.Quest.Runes)
                {
                    int room=f.Id(cell);
                    string name=$"{place.Name} · {FloorName(f.Number)} · {cell%16+1},{cell/16+1}";
                    int done=flags.New("Rune key · "+name),progress=flags.New("Rune order · "+name,true);
                    var clue=Make("Inscription · "+name,room,15,20,EventTrigger.Action,(int)SpriteId.MedallionTablet);
                    clue.Pages[0].Commands.Add(EventCommand.Say("Press A at the three seals. "+RuneHint(order)));
                    clue.Pages.Add(Spent(done));
                    for(int i=0;i<3;i++)
                    {
                        int pos=order[i];
                        var rune=Make("Seal "+(i+1)+" · "+name,room,10+pos*5,15,EventTrigger.Action,
                            (int)new[]{SpriteId.CrystalSwitch,SpriteId.Whirlpool,SpriteId.SparkClockwise}[pos]);
                        var list=rune.Pages[0].Commands;
                        list.Add(new("if",null,1,progress,0,i,0));
                        if(i<2)list.AddRange([SetStep(progress,i+1),EventCommand.Say(i==0?"One seal glows.":"Two seals glow.")]);
                        else list.AddRange([EventCommand.SetSwitch(done,true),new("keys",null,1),
                            new("sound",null,(int)SoundEffect.KeyPickup),EventCommand.Say("The seals yield a small key!")]);
                        list.AddRange([new("else"),SetStep(progress,0),EventCommand.Say("The seals dim. Try again."),new("end")]);
                        rune.Pages.Add(Spent(done));
                    }
                }
                var cleared=Make("Victory · "+place.Name,place.BossRoom,15,22,EventTrigger.Autorun);
                var victory=cleared.Pages[0];victory.Switch1=place.GuardianSwitch;
                victory.Commands.Add(new("boss",null,1));
                if(campaign && VaultTool(tools,chapter) is {} required)
                {
                    // After a full deck, using a familiar item still requires
                    // discovering this dungeon's chest. Keep existing upgrades.
                    int permit=flags.New(place.Name+" · Found "+required.Label);
                    WriteVault(book,place,levels,tools,chapter,permit);
                }
                if(campaign && chapter+1<places.Count && rewards)
                {
                    // These are earned only once. Respect a better sword and
                    // skip a tier if the maker made a later boss immune to it.
                    victory.Commands.AddRange([new("if",null,19,5,20),new("else"),new("maxhearts",null,1),new("end")]);
                    int tier=Math.Min(3,chapter+2);
                    if(floors.Where(l=>l.Chapter>chapter && l.Boss>=0).All(l=>CanFight(owner,l.Guardian,data,tier)))
                        victory.Commands.AddRange([new("if",null,18,(int)Equipment.Sword,tier),new("else"),
                            new("equip",null,(int)Equipment.Sword,tier),new("end")]);
                }
                victory.Commands.AddRange([new("fullheal"),MarkUsed()]);
                if(campaign && chapter==places.Count-1)
                {
                    victory.Commands.Add(EventCommand.Say("The last guardian falls. Your journey is complete!"));
                    victory.Commands.Add(new("endgame"));
                }
                else
                {
                    if(!campaign)victory.Commands.Add(EventCommand.Say("The guardian has fallen!"));
                    if(exits.Count>0)
                    {
                        var p=exits[chapter];
                        victory.Commands.Add(new("transfer",null,p.Kind,p.Map,p.X,p.Y,2,1));
                    }
                }
                cleared.Pages.Add(Spent());
            }
        }
    }
}
