using Avalonia;
using Avalonia.Controls;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class DungeonWindow
    {
        internal readonly ComboBox Journey=Pick("Floor plan","Dungeon quest","World campaign");
        internal readonly NumericUpDown Chapters=new(){Minimum=2,Maximum=12,Value=3,Width=96,FormatString="0",Increment=1};
        internal readonly NumericUpDown KeyCount=new(){Minimum=1,Maximum=3,Value=2,Width=96,FormatString="0",Increment=1};
        internal readonly CheckBox Rewards=new(){Content="Heart and sword upgrades",IsChecked=true};
        internal readonly ComboBox Puzzles=Pick("Key chests","Runes + chests","Rune puzzles");
        internal readonly ComboBox ChapterBox=new(){Width=126};
        private readonly TextBlock _guide=Note("");
        private readonly StackPanel _questTools=new(){Spacing=5,IsVisible=false};
        internal bool QuestMode=>!_extend && !Cave && Journey.SelectedIndex>0;
        internal bool Campaign=>QuestMode && Journey.SelectedIndex==2;
        internal int ChapterCount=>Campaign?(int)(Chapters.Value??2):1;
        private int Total=>Math.Min(ChapterCount*Count,_banks.Count);
        // Fixed slots keep drawings on their own floor when the maker changes the count.
        private int Slot(int i)=>i/Count*6+i%Count;
        internal string ChapterName(int n)=>PlaceName.Text.Trim()+(Campaign?$" {n+1}":"");
        internal List<PixelPoint> Portals=new();
        private DungeonSite _savedSite;
        private PixelPoint? _savedDoor;
        private bool _wasCampaign,_savedLinked;
        private string _routeProblem;
        private (DungeonSite Site,int Seed,int Count,PixelPoint? Pick,int Mode) _cachedRoute;
        private Action _caption;
        private void JourneyTools(StackPanel right)
        {
            Puzzles.SelectedIndex=1;
            right.Children.Insert(0,_questTools);
            var row=Line(Chapters,ChapterBox);
            var label=Head("Dungeons");
            _questTools.Children.Add(label);_questTools.Children.Add(row);
            _questTools.Children.Add(Line(KeyCount,Note("Small locks / floor")));
            _questTools.Children.Add(Puzzles);_questTools.Children.Add(ToolOrder);_questTools.Children.Add(Rewards);_questTools.Children.Add(_guide);
            ToolTip.SetTip(ToolOrder,"Later vaults combine up to three tools you have found. Break each boss shield with the new one. All nine appear before any repeat.");
            ToolOrder.SelectionChanged+=(_,_)=>{if(!_mute && Campaign)Refresh();};
            ToolTip.SetTip(Rewards,"Before the final dungeon, each boss adds one heart and improves a weaker sword up to level 3. Stronger equipment stays equipped.");
            ToolTip.SetTip(Chapters,"Number of new dungeons, each with the selected floor count.");
            ToolTip.SetTip(KeyCount,"Up to this many small locks per floor. The final floor also reserves a boss key. Short branches may fit fewer.");
            Journey.SelectionChanged+=(_,_)=>{
                if(_mute || _busy)return;
                _mute=true;
                if(QuestMode && KeyValue==7241)
                {
                    Seed.Value=Random.Shared.Next(1000000);
                    for(int i=0;i<_plans.Count;i++)Fill(_plans[i],i);
                }
                _questTools.IsVisible=QuestMode;ToolOrder.IsVisible=Rewards.IsVisible=label.IsVisible=row.IsVisible=Campaign;
                ((TextBlock)ApplyButton.Content).Text=Campaign?"Create campaign":"Create dungeon";
                if(Campaign)
                {
                    _savedSite=Site;_savedDoor=Door;_savedLinked=Outside.IsChecked==true;
                    var home=_owner._project.Start;
                    var field=home is {Room:null}?_owner.GateMaps().FirstOrDefault(m=>m.Kind==MapKind.Field && m.Id==home.Map):null;
                    Site=field==null || _owner._worldBroken || _owner._bookBroken?null:_owner.GateSite(field,false,campaign:true);
                    _cachedRoute=default;_manualPortal=null;Door=null;Outside.IsChecked=true;Outside.IsEnabled=false;MoveEntrance.IsEnabled=Site!=null;
                }
                else if(_wasCampaign)
                {
                    Site=_savedSite;Door=_savedDoor;Outside.IsChecked=_savedLinked;
                    Outside.IsEnabled=MoveEntrance.IsEnabled=Site!=null;Portals.Clear();_caption();
                }
                _wasCampaign=Campaign;_mute=false;_history.Clear();_index=0;ResizeFloors();
            };
            Chapters.ValueChanged+=(_,_)=>{if(!_mute && Campaign){_history.Clear();ResizeFloors();}};
            ChapterBox.SelectionChanged+=(_,_)=>{if(!_mute && Campaign && ChapterBox.SelectedIndex>=0)SwitchFloor(ChapterBox.SelectedIndex*Count);};
            KeyCount.ValueChanged+=(_,_)=>{if(!_mute)Refresh();};
            Puzzles.SelectionChanged+=(_,_)=>{if(!_mute)Refresh();};
        }
        private void DressQuest(Level f,bool last,int seed)=>DressQuest(_owner,f,last,seed,_owner._sprites,Campaign?Tools:null);
        internal static void DressQuest(MainWindow owner,Level f,bool last,int seed,GameSprites data,WorldTool[] tools=null)
        {
            var q=f.Quest;
            foreach(var (p,room) in f.Rooms.ToArray())
            {
                var doors=room.Shape.Doors[2];
                for(int k=0;k<doors.Count;k++)
                {
                    int side=(int)doors[k].Side;
                    int edge=DungeonDraft.Edge(p,DungeonDraft.Next(p,side));
                    if(q.Locks.Contains(edge))doors[k]=new RoomDoor((Facing)side,MiddlePlace(side),RoomDoorType.SmallKey);
                }
                if(q.Keys.ContainsKey(p))
                    f.Rooms[p]=q.Runes.ContainsKey(p)?room with {Name="Rune puzzle"}:room with {Name="Key chest",Prize=ReceiptId.SmallKey};
            }
            if(!last)return;
            f.Boss=q.Goal;
            if(VaultTool(tools,f.Chapter) is {} tool)
            {
                // A column gallery keeps the central aisle and vault approach
                // open while retaining the dungeon's own pillars and floor trim.
                var vault=f.Rooms[q.BossKey];
                var plan=VaultPlan(tools,f.Chapter,q.BossKey);
                f.Rooms[q.BossKey]=vault with {Name=plan.Length==1?tool.Label+" · Gold key":plan.Length+" tools · Gold key",
                    Vault=plan[^1].Tool,Combination=plan,Prize=null,Guards=[]};
            }
            SpriteId[] roster=[SpriteId.Moldorm,SpriteId.Mothula,SpriteId.Kholdstare];
            var viable=roster.Where(t=>CanFight(owner,t,data)).ToArray();
            if(viable.Length==0){q.Problem="No available guardian can be hurt with a starting sword. Check the weapon settings.";return;}
            f.Guardian=viable[((seed&int.MaxValue)+f.Chapter)%viable.Length];
            var arena=f.Rooms[q.Goal];
            arena.Shape.Objects[0].Clear();
            f.Rooms[q.Goal]=arena with {Name="Boss arena",Guards=[new RmSprite(15,15,(byte)f.Guardian)],Prize=null};
        }
        internal bool CanFight(SpriteId boss,GameSprites data,int sword=1)=>CanFight(_owner,boss,data,sword);
        internal static bool CanFight(MainWindow owner,SpriteId boss,GameSprites data,int sword=1)
        {
            // The first sword's ordinary slash is weapon class 1. Stun,
            // freeze and transformation codes never count as damage.
            int row=owner._props.Weakness((int)boss,sword)&7;
            int damage=data?.WeaponDamages[sword*8+row]??Triforge.ZeldaGame.Sprite.GameEnemyDamage(sword,row);
            return damage is >0 and <249;
        }
        private GameSprites _combatData;
        private void UpdatePortals()
        {
            var key=(Site,KeyValue,ChapterCount,_manualPortal,ToolOrder.SelectedIndex);
            if(Campaign && _cachedRoute!=key)
            {
                Tools=PlanTools(KeyValue,ChapterCount,ToolOrder.SelectedIndex);
                _routeProblem=PlanPortals(Site,_manualPortal,out var gates);
                Portals=gates;Door=gates.Count>0?gates[0]:null;_caption();_cachedRoute=key;
            }
        }
        private void JourneySummary()
        {
            var f=Current;
            _guide.Text="R Runes   K Key   T Tool   G Gold   B Boss"+
                (Campaign && Portals.Count>f.Chapter?$"\nEntrance {f.Chapter+1} at {Portals[f.Chapter].X}, {Portals[f.Chapter].Y}  ·  {Site.Map.Name}"+ToolNote(f.Chapter):"")+
                (f.Quest.Runes.TryGetValue(Board.Selected,out var seq)?"\n"+RuneHint(seq):"");
        }
        private string JourneyNotice()
        {
            return Campaign?(Tools.Length>1 && Tools[1]!=null?
                "Find the tool. Use it for the gold key, the boss shield and the next entrance. Beat the last boss to win.":
                "Paths checked from your start. Beat each boss to open the next entrance. The last boss wins the game.") :
                "Each floor supplies its own keys. Defeat the boss to clear this dungeon.";
        }
        private string JourneyProblem()
        {
            if(Total<ChapterCount*Count)return "There aren’t enough free floors. Reduce the number of dungeons or floors.";
            if(Campaign && _routeProblem!=null)return _routeProblem;
            foreach(var level in Levels)
            {
                var q=level.Quest;
                if(q.Problem!=null)return q.Problem;
                if(q.Keys.Keys.Any(p=>!q.Runes.ContainsKey(p) && level.Rooms[p].Prize!=ReceiptId.SmallKey))
                    return "A required key chest is missing.";
                foreach(int e in q.Locks)
                foreach(int p in new[]{e>>8,e&255})
                    if(!level.Rooms[p].Shape.Doors[2].Any(d=>d.Type==(byte)RoomDoorType.SmallKey &&
                        DungeonDraft.Edge(p,DungeonDraft.Next(p,(int)d.Side))==e))return "A lock needs both door faces.";
                if(level.Boss<0 && !level.Ways.ContainsKey(q.Goal))return "A locked route has no stairs.";
            }
            return null;
        }

        private PixelPoint? _manualPortal;
        internal string PlanPortals(DungeonSite site,PixelPoint? pinned,out List<PixelPoint> result)
        {
            result=[];
            if(site==null || !site.Field || site.Arch || _owner._project.Start is not {Room:null} home || home.Map!=site.Map.Id)
                return "Choose an overworld starting tile in the project before creating a campaign.";
            var start=new PixelPoint(home.X,home.Y);
            if((uint)start.X>=site.Walk.GetLength(1) || (uint)start.Y>=site.Walk.GetLength(0) || !site.Walk[start.Y,start.X])
                return "The starting tile is blocked. Choose a walkable start on the field.";
            if(pinned is {} at && !site.Spots.Contains(at))return "Move the first portal to a clear approach.";
            var random=new Random(KeyValue^0x5ca17);
            var options=site.Spots.OrderBy(p=>p.Y).ThenBy(p=>p.X).ToList();
            for(int n=options.Count;n>1;n--)
            {
                int j=random.Next(n);(options[j],options[n-1])=(options[n-1],options[j]);
            }
            // Preserve the random tie order. Keep the unrestricted shuffle
            // for later attempts on divided or crowded maps.
            var roomy=options.OrderByDescending(p=>BestFront(site,p)).ToList();
            if(options.Count<ChapterCount)return "There isn’t enough clear ground for these entrances on the starting map.";
            int Dist(PixelPoint a,PixelPoint b)=>Math.Abs(a.X-b.X)+Math.Abs(a.Y-b.Y);
            for(int attempt=0;attempt<16;attempt++)
            {
                var gates=new List<PixelPoint>();
                if(pinned is {} p)gates.Add(p);
                while(gates.Count<ChapterCount)
                {
                    var choices=(attempt<8?roomy:options).Where(s=>Dist(start,s)>=5 && gates.All(k=>Dist(k,s)>=7) && FitsTool(site,s,Tools[gates.Count]));
                    if(gates.Count!=0)choices=choices.Take(320).OrderByDescending(s=>gates.Min(k=>Dist(k,s)));
                    var top=choices.Take(24).ToArray();if(top.Length==0)break;
                    gates.Add(top[random.Next(top.Length)]);
                }
                if(gates.Count==ChapterCount && Walkable(site.Walk,start,gates,tools:Tools)){result=gates;return null;}
            }
            return "No safe round trip from your starting tile. Move entrance 1, clear a path or reduce the dungeon count.";
        }
        // Treat every portal as a live touch trigger even before it unlocks.
        // All return points must still connect to the start and to one another.
        internal static bool Walkable(bool[,] walk,PixelPoint start,List<PixelPoint> gates,List<List<PixelPoint>> paths=null,WorldTool[] tools=null)
        {
            int w=walk.GetLength(1),h=walk.GetLength(0);
            var from=paths==null?null:new PixelPoint[h,w];
            var seen=new bool[h,w];
            var blocked=new bool[h,w];
            if(tools!=null && tools.Length!=gates.Count+1)return false;
            for(int n=0;n<gates.Count;n++)
            {
                var p=gates[n];var tool=tools?[n];
                if(p.X<1 || p.Y<1 || p.Y+3>=h || p.X+(tool==null?1:2)>=w)return false;
                for(int j=-1;j<=1;j++)for(int i=-1;i<=(tool==null?1:2);i++)
                    blocked[p.Y+j,p.X+i]=true;
                if(tool?.Item==ItemId.Hookshot)
                    blocked[p.Y+2,p.X]=blocked[p.Y+2,p.X+1]=true;
            }
            var q=new Queue<PixelPoint>();
            void Visit(int x,int y,PixelPoint previous)
            {
                if((uint)x>=w || (uint)y>=h || !walk[y,x] || blocked[y,x] || seen[y,x])return;
                if(from!=null)from[y,x]=previous;
                seen[y,x]=true;q.Enqueue(new(x,y));
            }
            Visit(start.X,start.Y,start);
            if(q.Count==0)return false;
            while(q.TryDequeue(out var p))
            {
                Visit(p.X-1,p.Y,p);Visit(p.X+1,p.Y,p);Visit(p.X,p.Y-1,p);Visit(p.X,p.Y+1,p);
            }
            // Keep the whole route usable with every gate closed. Both
            // lamp bowls must be reachable before either lane can open.
            for(int n=0;n<gates.Count;n++)
            {
                var p=gates[n];var tool=tools?[n];
                for(int x=p.X;x<=p.X+(tool==null?0:1);x++)
                {
                    if(!seen[p.Y+3,x] || tool?.Item!=ItemId.Hookshot && !seen[p.Y+2,x])return false;
                    for(int j=0;j<3;j++)if(!walk[p.Y+j,x])return false;
                }
            }
            if(paths!=null)
            foreach(var gate in gates)
            {
                var path=new List<PixelPoint>{gate,new(gate.X,gate.Y+1),new(gate.X,gate.Y+2)};
                for(var pos=new PixelPoint(gate.X,gate.Y+3);pos!=start;pos=from[pos.Y,pos.X])path.Add(pos);
                path.Add(start);path.Reverse();paths.Add(path);
            }
            return true;
        }
    }
}
