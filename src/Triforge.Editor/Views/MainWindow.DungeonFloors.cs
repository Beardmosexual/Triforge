using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class DungeonWindow
    {
        internal sealed record Level(int Number,int Bank,DungeonDraft Draft,Dictionary<int,DungeonDraft.Chamber> Rooms)
        {
            internal int Chapter;
            internal DungeonQuest Quest;
            internal int Boss=-1;
            internal SpriteId Guardian;
            internal readonly Dictionary<int,int> Ways=new();
            internal int Id(int cell)=>Bank*256+cell;
        }
        internal readonly List<Level> Levels=new();
        private readonly List<DungeonDraft> _plans=new();
        private readonly List<int> _banks=new();
        internal readonly NumericUpDown FloorCount=new(){Minimum=1,Maximum=6,Value=1,Increment=1,FormatString="0",Width=113};
        internal readonly ComboBox Direction=Pick("Tower ↑","Depths ↓");
        private readonly StackPanel _tabs=new(){Orientation=Orientation.Horizontal,Spacing=4};
        internal readonly Button _go=new(){Padding=new(9,6),IsVisible=false};
        private int _index;
        private int Count=>(int)(FloorCount.Value??1);
        private int Number(int i)=>Direction.SelectedIndex==1?-(i%Count):i%Count;
        private int FloorSeed(int i)=>KeyValue+i*104729;
        private Level Current=>Levels[_index];
        private void InitFloors(DockPanel middle)
        {
            _plans.Add(Plan);_banks.Add(Bank);
            if(_extend)return;
            _banks.AddRange(FreeRoomBanks(_owner._places,_owner._book).Where(b=>b!=Bank).Take(71));
            FloorCount.Maximum=Math.Min(6,_banks.Count);
            var label=Note("Floors");label.VerticalAlignment=VerticalAlignment.Center;
            var row=new WrapPanel{Children={Line(label,FloorCount,Direction),_tabs}};
            _tabs.Margin=new(6,0,0,0);
            row.Margin=new(0,0,0,8);
            DockPanel.SetDock(row,Dock.Top);middle.Children.Add(row);
            ToolTip.SetTip(FloorCount,"Choose up to six floors. The Rooms slider sets the target on each floor.");
            ToolTip.SetTip(Direction,"Start at 1F and build up or down. The stairs work in both directions.");
            FloorCount.ValueChanged+=(_,_)=>{if(!_mute)ResizeFloors();};
            Direction.SelectionChanged+=(_,_)=>{if(!_mute)ResizeFloors();};
            _go.Click+=(_,_)=>{
                if(!Current.Ways.TryGetValue(Board.Selected,out int id))return;
                SwitchFloor(Levels.FindIndex(f=>f.Bank==(id>>8)),id&255);
            };
            UpdateTabs();
        }
        private void ResizeFloors()
        {
            while(_plans.Count<=Slot(Total-1))
            {
                var floor=new DungeonDraft(0x77,[],_plans.Count%6==0?[1]:[]);
                Fill(floor,_plans.Count);_plans.Add(floor);
            }
            SwitchFloor(Math.Min(_index,Total-1));
        }
        private void Fill(DungeonDraft plan,int i)=>plan.Generate(FloorSeed(i),Dial("Rooms"),Dial("Branching"),Dial("Loops"));
        internal void SwitchFloor(int i,int cell=-1)
        {
            if(i<0 || i>=Total || _busy)return;
            _index=i;Plan=_plans[Slot(i)];Board.Selected=cell<0?Plan.Start:cell;
            _last=-1;Board.RevealAll();FitButton.Content="Fit";
            UpdateTabs();Refresh();
        }
        private void UpdateTabs()
        {
            _tabs.Children.Clear();
            for(int n=0;n<Count;n++)
            {
                int i=n+_index/Count*Count;
                var tab=ButtonFor(FloorName(Number(i)),()=>SwitchFloor(i));
                tab.Padding=new Thickness(7,6);
                if(i==_index)tab.Classes.Add("accent");
                _tabs.Children.Add(tab);
            }
            Direction.IsEnabled=Count>1;
            if(Campaign)
            {
                bool was=_mute;_mute=true;
                ChapterBox.ItemsSource=Enumerable.Range(1,ChapterCount).Select(n=>$"Dungeon {n}").ToArray();
                ChapterBox.SelectedIndex=_index/Count;_mute=was;
            }
        }
        private void PreviewFloors(DungeonDraft.Settings settings)
        {
            UpdatePortals();
            Levels.Clear();Board.Stairs.Clear();int next=-1;
            var patrols=ThemePatrols;
            for(int i=0;i<Total;i++)
            {
                bool first=i%Count==0,last=i%Count==Count-1;
                var raw=_plans[Slot(i)];
                int seed=FloorSeed(Slot(i));
                var q=QuestMode?DungeonQuest.Plan(raw,seed+raw.Variation,(int)(KeyCount.Value??1),Puzzles.SelectedIndex,last):null;
                var draft=q?.Layout??raw;
                int forward=draft.Distances().Where(k=>k.Key!=draft.Start)
                    .OrderByDescending(k=>k.Value).ThenBy(k=>k.Key).Select(k=>k.Key).DefaultIfEmpty(-1).First();
                var stairs=new HashSet<int>();
                if(!first)stairs.Add(draft.Start);
                if(q is {Problem:null})
                {
                    forward=q.Goal;
                    foreach(int p in q.Keys.Keys)draft.Roles[p]=q.Runes.ContainsKey(p)?DungeonDraft.Purpose.Rest:DungeonDraft.Purpose.Treasure;
                    // The three interactive rune seals and their inscription need a clear aisle.
                    foreach(int p in q.Runes.Keys)draft.Styles[p]=1;
                    if(last)
                    {
                        draft.Roles[forward]=DungeonDraft.Purpose.Rest;
                        draft.Roles[q.BossKey]=DungeonDraft.Purpose.Rest;
                        if(Campaign && VaultTool(Tools,i/Count)!=null)draft.Styles[q.BossKey]=1;
                    }
                }
                if(!last && forward>=0)stairs.Add(forward);
                var options=settings with {Seed=seed};
                var floor=_owner._ro.Get(_look).FloorByte;
                var header=NewHeader(_owner._props.Header(_look));
                var rooms=Cave?CaveDraft.Carve(draft,options,floor,header,patrols,MiddlePlace,stairs):
                    draft.Furnish(options,floor,header,patrols,MiddlePlace,stairs);
                if(Cave)foreach(var chamber in rooms.Values)chamber.Shape.RockWalls=_rockWalls;
                if(!first)rooms[draft.Start]=rooms[draft.Start] with {Name="Landing"};
                var f=new Level(Number(i),_banks[i],draft,rooms){Chapter=i/Count,Quest=q};
                if(q is {Problem:null})DressQuest(f,last,seed);
                Levels.Add(f);
                if(!first && next>=0)
                {
                    Pair(Levels[i-1],next,f,draft.Start);
                    Pair(f,draft.Start,Levels[i-1],next);
                }
                next=forward;
            }
            void Pair(Level src,int cell,Level dest,int target)
            {
                var chamber=src.Rooms[cell];int to=dest.Id(target);
                bool up=dest.Number>src.Number;
                src.Ways.Add(cell,to);
                chamber.Shape.Objects[0].Add(RoomObjectBytes.Make(2,up?0x2d:0x2e,42,18));
                chamber.Header[10]=(byte)to;
                if(src.Bank==_banks[_index])Board.Stairs[cell]=(up?"↑":"↓")+FloorName(dest.Number);
            }
            if(Linked)
            foreach(var entry in Levels.Where(f=>f.Number==0))
            {
                var objects=entry.Rooms[entry.Draft.Start].Shape.Objects[0];
                objects.Add(RoomObjectBytes.Make(1,0xc5,30,54));
                objects.Add(RoomObjectBytes.Make(3,0x2f,27,56));
                objects.Add(RoomObjectBytes.Make(3,0x2f,35,56));
            }
            TrialPlan();
            if(!Cave)
                for(int i=0;i<Levels.Count;i++)
                    DungeonArchitecture.Dress(Levels[i],FloorSeed(Slot(i)),settings.Style,settings.Decor);
            KeyRoute=Cave || _extend || QuestMode?DungeonKeys.Result.Empty:DungeonKeys.Apply(Levels,LockMode.SelectedIndex,KeyValue);
            if(QuestMode)
                foreach(var level in Levels)
                    if(level.Boss>=0 && level.Quest.Problem==null)DungeonKeys.FinishQuest(level);
            if(Campaign)foreach(var group in Levels.GroupBy(l=>l.Chapter))
                PlanVault(group.ToList(),Tools);
            if(!Cave && !_extend && KeyRoute.Error==null)
                DungeonItems.Populate(Levels,InteriorItems.SelectedIndex,RoomSize.SelectedIndex,settings,patrols,
                    campaign:Campaign?Tools.Select(t=>t?.Item??ItemId.None).ToArray():null);
            if(InteriorTheme is {} theme)
            {
                foreach(var level in Levels)theme.Dress(level,Cave,settings.Decor);
                if(!Cave && !_extend && !QuestMode)GuardianSeal.Plan(Levels);
            }
            if(!Cave)foreach(var level in Levels)ChamberDetails.Furnish(level,settings,InteriorTheme,_extend);
            Board.Plan=Current.Draft;
            Board.Quest=Current.Quest;Board.Boss=Current.Boss;
            Board.Preview=Current.Rooms;
            if(QuestMode)JourneySummary();
        }
        private string FloorProblem()
        {
            if(_owner._bookBroken && (Count>1 || Linked || QuestMode))return "Restore the event file before connecting floors.";
            foreach(var f in Levels)
            {
                string floor=(Campaign?$"Dungeon {f.Chapter+1} · ":"")+FloorName(f.Number);
                if(f.Quest?.Problem is {} reason)return $"{floor} · {reason}";
                if(f.Rooms.Count<2 && (!Cave || _extend || Count>1))return $"{floor} needs at least two rooms. Draw from the starting room or use Generate.";
                if(f.Draft.Distances().Count!=f.Rooms.Count)return $"Some rooms on {floor} are cut off. Draw a link or use Refine there.";
            }
            return null;
        }
    }
}
