using Avalonia;
using Avalonia.Controls;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Modding;
using T=Triforge.Api.TrialKind;
using Chamber=Triforge.Editor.Engine.DungeonDraft.Chamber;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class DungeonWindow
    {
        internal readonly ComboBox Adventure=Pick("Classic rooms","Adventure mix","Trap gauntlet","Combat trials");
        internal static readonly string[] Purposes=["Automatic","Guard room","Treasury","Sanctuary",
            "Spike pits","Fall to floor below","Fire wheel","Rising spikes","Energy beam","Rune sequence",
            "Ice hall","Shallow water","Dark chamber","Enemy waves","Miniboss","Boss","Wandering shop","Prisoner","Reward room","Treasure vault"];
        private void TrialTools(StackPanel left)
        {
            left.Children.Add(Head("Encounters"));left.Children.Add(Adventure);PowerTools(left);
            ToolTip.SetTip(Adventure,"Mix challenges into automatic rooms. Inspect a room to choose its exact purpose. The entrance and stairs stay clear.");
            Adventure.SelectionChanged+=(_,_)=>{if(!_mute)Refresh();};
        }
        internal static string TrialNote(DungeonTrial t)=> t.Kind switch
        {
            T.Drop=>"Step into the chasm to reach the lower landing.",
            T.Fire=>"Dodge the rotating arms of fire.",
            T.SpikePit when t.Molten=>"Stay on the central causeway or skirt the lava channels.",
            T.Beam when t.Warped=>"Dotted lines warn before both beams fire.",
            T.SpikePit=>"Cross between the spike beds or circle around.",
            T.Beam=>"A dotted line warns before the beam fires.",
            T.Spikes=>"Flashing sockets warn before the spikes rise.",
            T.Dark=>"Low light obscures the way. The floor stays visible even without a lamp.",
            T.Runes=>"Follow the compass hints. Light all four seals in order to open the doors.",
            T.Waves=>$"Defeat {t.Waves} rounds to open the doors and earn a prize.",
            T.Champion=>t.Title+" · Defeat the guardian to claim the prize.",
            T.Boss=>t.Title+" · Defeat the escort, then dodge the guardian’s fire bursts.",
            T.Merchant=>"Talk to the traveling merchant to buy supplies.",
            T.Prisoner=>"Press A to free the captive. They move into a reachable village home when one is available.",
            T.Hoard=>"Three chests with different seeded rewards.",
            T.Reward=>"Recover health and magic on the first visit. One prize chest.",
            T.Ice=>"Slippery floor. Steer early or skirt the edge.",
            T.Water=>"A shallow pool slows your movement.",
            _=>""
        };
        private string TrialProblem()
        {
            if(Levels.Any(f=>f.Rooms.Values.Any(r=>r.Trial!=null)) && _owner._bookBroken)
                return "Restore the event file before adding encounters.";
            foreach(var f in Levels)
            foreach(var (p,r) in f.Rooms)
            {
                if(f.Ways.ContainsKey(p) && (int)f.Draft.Role(p)>=4)return "Choose a room without stairs for this challenge.";
                if(r.Trial is not {} trial)continue;
                if(QuestMode && trial.Kind==T.Drop)return "A fall could skip locked doors. Choose a different challenge for this quest.";
                if(QuestMode && trial.Kind==T.Boss)return "The quest already places a final boss. Use Miniboss for another fight.";
                if(trial.Kind==T.Drop && trial.Below<0)return "A fall needs a floor directly below. Add a lower floor or choose another room.";
                if(trial.Combat && trial.Foe<0)return "No suitable enemy graphics found for this room.";
            }
            if(Levels.Sum(f=>f.Rooms.Values.Count(r=>r.Trial?.Kind==T.Boss))+(_extend && _owner._places.Place(_owner._places.Room(_look)?.Place??-1)?.BossRoom>=0?1:0)>1)
                return "Choose one boss. You can add more minibosses.";
            return null;
        }
        private void TrialPlan()
        {
            bool explicitBoss=Levels.Any(l=>l.Draft.Roles.Values.Contains(DungeonDraft.Purpose.Boss));
            foreach(var f in Levels)
            {
                // A floor skip could bypass a mandatory lock. Leave authored
                // drops for the checker to identify instead of redirecting them.
                var below=QuestMode?null:Levels.FirstOrDefault(k=>k.Number==f.Number-1);
                int target=below==null?-1:below.Id(below.Draft.Start);
                PopulateTrials(f,FloorSeed(Levels.IndexOf(f)),Adventure.SelectedIndex,ThemePatrols,
                    !QuestMode && !_extend && !explicitBoss && f==Levels.Last(),target,Dial("Enemies"),Dial("Treasure"),InteriorTheme,keepPatrols:true);
            }
        }
        internal static void PopulateTrials(Level f,int seed,int mode,List<DungeonDraft.Patrol> patrols,
            bool boss,int below,int enemies,int treasure,Sanctum theme=null,bool keepPatrols=false)
        {
            var plan=f.Draft;var dist=plan.Distances();
            var rng=new Random(unchecked(seed+plan.Variation*7763));
            var chosen=new Dictionary<int,T>();
            foreach(var cell in f.Rooms.Keys.Order())
                if(cell!=plan.Start && !f.Ways.ContainsKey(cell) && (int)plan.Role(cell)>=4)chosen[cell]=(T)plan.Role(cell);
            var pool=f.Rooms.Keys.Where(p=>p!=plan.Start && !f.Ways.ContainsKey(p) &&
                plan.Role(p)==DungeonDraft.Purpose.Auto && !plan.Styles.ContainsKey(p)).Order().OrderBy(_=>rng.Next()).ToList();
            bool fight=mode!=2 && enemies>0 && patrols.Count>0;
            int limit=mode==0?0:Math.Min(pool.Count,(pool.Count*(mode==1?8:9)+9)/10);
            int quota=pool.Count-limit;
            void PickRoom(T kind,bool far=false,bool branch=false)
            {
                if(pool.Count<=quota)return;
                int cell=far?pool.OrderByDescending(x=>dist.GetValueOrDefault(x)).First():
                    branch?pool.OrderBy(x=>plan.Sides(x).Count()).First():pool[0];
                chosen[cell]=kind;pool.Remove(cell);
            }
            if(fight && boss)PickRoom(T.Boss,true);
            // Standalone adventure sketches have already rolled the Enemies
            // slider. Reserve some of those occupied rooms before the themed
            // trials replace them. Explicit roles and the arena take priority.
            if(keepPatrols && fight && mode==1 && pool.Count>1)
            {
                int keep=Math.Min(pool.Count-1,Math.Max(1,quota));
                foreach(int cell in pool.Where(p=>f.Rooms[p].Guards.Count>0).Take(keep).ToArray())
                {
                    pool.Remove(cell);
                    if(quota>0)quota--;
                }
            }
            if(mode==1 && theme!=null)
            {
                var mix=theme.Trials.Where(k=>fight || k is not (T.Waves or T.Champion))
                    .Where(k=>treasure>0 || k is not (T.Hoard or T.Reward)).ToArray();
                if(mix.Length!=0)PickRoom(mix[0]);
                if(theme.Warped && fight && pool.Count>quota+1)PickRoom(T.Waves);
                if(treasure>0 && pool.Count>quota)PickRoom(T.Hoard,branch:true);
                if(fight && pool.Count>quota+2)PickRoom(T.Champion,true);
                if(below>=0 && pool.Count>quota+3)PickRoom(T.Drop);
                if(pool.Count>quota+4)PickRoom(T.Merchant,branch:true);
                for(int i=1;pool.Count>quota && mix.Length!=0;i++)PickRoom(mix[i%mix.Length]);
            }
            if(mode==1 && treasure>0)PickRoom(T.Hoard,branch:true);
            if(mode is 1 or 2 && below>=0)PickRoom(T.Drop);
            if(mode==1 && pool.Count>=4)PickRoom(T.Runes);
            if(mode==1 && pool.Count>=5)PickRoom(T.Prisoner,branch:true);
            if(mode==1 && pool.Count>=4)PickRoom(T.Merchant,branch:true);
            if(mode==1 && pool.Count>=6 && treasure>0)PickRoom(T.Reward,branch:true);
            if(fight && pool.Count>3)PickRoom(T.Champion);
            if(fight && pool.Count>2)PickRoom(T.Waves);
            List<T> cards=mode==3 && fight?[T.Waves,T.Waves,T.Champion,T.Runes]:
                [T.Fire,T.Spikes,T.Beam,T.SpikePit,T.Runes,T.Water,T.Dark,T.Ice];
            if(below>=0)cards.Add(T.Drop);
            if(mode==1 && treasure>0)cards.Add(T.Reward);
            if(mode==1 && fight)cards.Add(T.Waves);
            if(mode==1 && pool.Count<4)cards.Add(rng.Next(2)==0?T.Merchant:T.Prisoner);
            if(mode==3 && !fight)cards.Clear();
            if(cards.Count>0)while(pool.Count>quota)
                foreach(var kind in cards.OrderBy(_=>rng.Next()))PickRoom(kind);
            foreach(var (cell,kind) in chosen)
            {
                int key=unchecked(seed*5003+cell*131+plan.Variation*9499);
                var random=new Random(key);var old=f.Rooms[cell];
                var shape=old.Shape.Clone();shape.Objects[0].Clear();
                var h=(byte[])old.Header.Clone();
                int foe=-1;string title=null;
                if(kind==T.Dark)h[0]|=1;
                if(kind is T.Champion or T.Waves or T.Boss && patrols.Count>0)
                {
                    var choices=patrols.SelectMany(g=>g.Types.Select(t=>(g.Sheet,Type:t))).ToArray();
                    var best=choices.Where(p=>(SpriteId)p.Type is SpriteId.GreenSwordSoldier or SpriteId.BlueSwordSoldier or SpriteId.GreenSpearSoldier).ToArray();
                    var list=best.Length>0?best:choices;
                    var enemy=list[random.Next(list.Length)];
                    h[3]=enemy.Sheet;foe=enemy.Type;
                    string[] names=kind==T.Boss?["Lord of Cinders","The Hollow King","Keeper of Ash","The Last Warden"]:
                        ["Vesper","Morrow","Iron Thorn","Pale Lance","Flint"];
                    title=names[random.Next(names.Length)];
                }
                var trial=new DungeonTrial(kind,key,plan.Sides(cell).Sum(side=>1<<side),foe,kind==T.Drop?below:-1,title);
                var objects=shape.Objects[0];
                // Use the selected room's own runners and carved figures. Never put a
                // blocking object on an arrival, a plate, a chest approach or the arena floor.
                void Carpet(int x,int y)
                {
                    for(int i=0;i<16;i+=4)objects.Add(RoomObjectBytes.Make(1,0x33,x,y+i,0,1));
                    foreach(int edge in new[]{x,x+7})objects.Add(RoomObjectBytes.Make(1,0x71,edge,y,3,0));
                    foreach(int edge in new[]{y,y+15})objects.Add(RoomObjectBytes.Make(1,0x34,x,edge,1,0));
                }
                if(kind is T.Merchant or T.Reward or T.Hoard or T.Boss or T.Champion)
                    Carpet(28,kind==T.Hoard?18:24);
                if(kind is T.Boss or T.Champion or T.Waves)
                    foreach(int x in new[]{19,42})foreach(int y in new[]{12,46})
                        objects.Add(RoomObjectBytes.Make(1,0x38,x,y));
                if(kind==T.Runes)
                {
                    // Short partitions force a turn between plates. Leave a route
                    // around either end of each partition, including the centre.
                    foreach(int x in new[]{19,43})foreach(int y in new[]{29,33})
                        objects.Add(RoomObjectBytes.Make(1,0x39,x,y));
                    foreach(int x in new[]{29,33})foreach(int y in new[]{19,41})
                        objects.Add(RoomObjectBytes.Make(1,0x38,x,y));
                }
                if(kind==T.Prisoner)
                    foreach(int x in new[]{26,36})
                        objects.Add(RoomObjectBytes.Make(1,0x39,x,26));
                foreach(int x in new[]{13,48})foreach(int y in new[]{12,46})
                    objects.Add(RoomObjectBytes.Make(1,0x39,x,y));
                if(kind is T.Prisoner or T.Merchant or T.Reward or T.Hoard)
                    foreach(int x in new[]{18,44})foreach(int y in new[]{20,36})
                        objects.Add(RoomObjectBytes.Make(3,0x2f,x,y));
                var loot=new List<ReceiptId>();
                if(kind is T.Reward or T.Hoard)
                {
                    ReceiptId[] bag=[ReceiptId.PieceOfHeart,ReceiptId.OneHundredRupees,ReceiptId.TenBombs,
                        ReceiptId.FiftyRupees,ReceiptId.TenArrows,ReceiptId.TwentyRupees];
                    random.Shuffle(bag);
                    for(int i=0;i<(kind==T.Hoard?3:1);i++)
                    {
                        objects.Add(RoomObjectBytes.Make(3,0x19,22+8*i,20));loot.Add(bag[i]);
                    }
                }
                f.Rooms[cell]=new Chamber(Purposes[(int)kind],shape,h,[],loot.Count==0?null:loot[0])
                    {Trial=trial,ExtraLoot=loot.Skip(1).ToArray()};
            }
        }
        internal static void TrialPreview(Picture picture,DungeonTrial trial)
        {
            if(trial.Kind==T.Dark)
                for(int i=0;i<picture.Bgra.Length;i+=4)
                {
                    double x=(i/4%picture.Width)-256,y=(i/4/picture.Width)-256;
                    double f=Math.Clamp((148-Math.Sqrt(x*x+y*y))/65,.14,1);
                    for(int j=0;j<3;j++)picture.Bgra[i+j]=(byte)(picture.Bgra[i+j]*f);
                }
            TrialArt.Draw(trial,110,0,trial.Seals,false,(image,x,y,front)=>{
                var pixels=image.GetPixels();
                for(int i=0;i<256;i++)
                {
                    uint c=pixels[i];if(c==0)continue;
                    int u=x+i%16,v=y+i/16;if(u>=picture.Width || v>=picture.Height)continue;
                    int j=(v*picture.Width+u)*4;
                    picture.Bgra[j]=(byte)(c>>16);picture.Bgra[j+1]=(byte)(c>>8);picture.Bgra[j+2]=(byte)c;picture.Bgra[j+3]=255;
                }
            });
        }
    }
    private void WriteTrial(BookPlace place,int id,Chamber room,EventBook target=null)
    {
        target??=_book;
        WritePassage(target,id,room.Passage);
        if(room.Trial is not {} t)return;
        GuardianSeal.Write(target,id,t);
        var actor=new ScriptEvent{Id=target.NewEventId(),Name=room.Name,Trial=t,Map=EventBook.MapKey(true,id),X=16,Y=14};
        var page=actor.Pages[0];page.Trigger=EventTrigger.Call;page.Priority=EventPriority.Below;
        var rng=new Random(t.Seed);
        switch(t.Kind)
        {
            case T.Waves:case T.Champion:case T.Boss:case T.Runes:
                if(t.Kind==T.Boss)place.BossRoom=id;
                page.Commands.Add(EventCommand.Give(t.Kind switch {T.Boss=>ReceiptId.HeartContainer,T.Champion=>ReceiptId.PieceOfHeart,
                    T.Waves when t.Warped=>ReceiptId.OneHundredRupees,T.Waves=>ReceiptId.FiftyRupees,_=>ReceiptId.TwentyRupees}));
                break;
            case T.Merchant:
                actor.Name=GivenNames[rng.Next(GivenNames.Length)]+" · Merchant";
                page.Trigger=EventTrigger.Action;page.Sprite=(int)SpriteId.Shopkeeper;page.Priority=EventPriority.Same;
                var offers=new (ReceiptId item,int cost)[]{(ReceiptId.Heart,5),(ReceiptId.TenArrows,12),(ReceiptId.ThreeBombs,15),(ReceiptId.TenBombs,40)};
                rng.Shuffle(offers);
                page.Commands.Add(new("shop",rng.Next(2)==0?"Need supplies?":"A bargain, traveler?",(int)offers[0].item,offers[0].cost,(int)offers[1].item,offers[1].cost));
                break;
            case T.Prisoner:
                page.Trigger=EventTrigger.Action;page.Sprite=(int)TownLooks[rng.Next(TownLooks.Length)];page.Priority=EventPriority.Same;
                page.Commands.Add(EventCommand.Say("Please open this cage!"));
                page.Commands.Add(new("release"));
                page.Commands.Add(EventCommand.Say("I'm free! I'll head for the nearest village."));
                actor.Pages.Add(new EventPage{SelfSwitch="A",Priority=EventPriority.Below,Trigger=EventTrigger.Call});
                break;
            case T.Reward:
                page.Trigger=EventTrigger.Enter;
                page.Commands.Add(new("fullheal"));page.Commands.Add(new("selfswitch",null,0,1));
                actor.Pages.Add(new EventPage{SelfSwitch="A",Priority=EventPriority.Below,Trigger=EventTrigger.Call});break;
        }
        target.Events.Add(actor);
    }
}
