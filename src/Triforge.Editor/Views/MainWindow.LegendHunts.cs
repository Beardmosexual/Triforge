using Avalonia;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Modding;
using Kind=Triforge.Modding.PlaceKind;

namespace Triforge.Editor.Views;
public sealed partial class MainWindow
{
    // Use a sprite bank that contains this enemy in the current project.
    // The ordinary cave collision and guard reachability probes run afterwards.
    private void GuardReef(DungeonDraft draft,Dictionary<int,DungeonDraft.Chamber> layout)
    {
        int bank=Enumerable.Range(0,MapCatalog.RoomCount).FirstOrDefault(n=>
            _rm.Sprites(n).Any(g=>g.B0<32 && g.B1<32 && g.Type==(byte)SpriteId.RedBari),-1);
        if(bank<0)return;
        var distances=draft.Distances();
        int cell=layout.Keys.Where(k=>k!=draft.Start && layout[k].Prize is ReceiptId.TwentyRupees or
            ReceiptId.FiftyRupees or ReceiptId.TenArrows or ReceiptId.FiveRupees or ReceiptId.ThreeBombs or ReceiptId.TenBombs)
            .OrderByDescending(k=>distances[k]).FirstOrDefault(-1);
        if(cell<0)return;
        var room=layout[cell];
        room.Header[3]=_props.Header(bank)[3];
        room.Guards.Clear();
        room.Guards.Add(new RmSprite(13,16,(byte)SpriteId.RedBari));
        room.Guards.Add(new RmSprite(17,16,(byte)SpriteId.RedBari));
        layout[cell]=room with {Prize=ReceiptId.MirrorShield,Name="The Glass Nursery"};
    }

    private sealed partial class TownBoard
    {
        private void ChartRuins(QuestFlags flags,int theme)
        {
            var choices=new List<(Address entry,BookPlace place,BookRoom room,bool reef)>();
            foreach(var (id,at) in Doors)
            {
                var first=rooms.Room(id);
                if(first==null || rooms.Place(first.Place) is not {} place ||
                    place.Kind==Kind.House || place.GuardianSwitch>0 || at.Region.Map.Campaign?.Gate>0 &&
                    at.Region.Map.Campaign.X==at.Point.X && at.Region.Map.Campaign.Y==at.Point.Y)continue;
                var cells=rooms.Rooms.Where(r=>r.Place==place.Id && r.Id!=first.Id &&
                    !book.Events.Any(e=>e.Map==EventBook.MapKey(true,r.Id) &&
                        e.Pages.Any(p=>p.Trigger is EventTrigger.Autorun or EventTrigger.Enter))).ToArray();
                bool Reef(BookRoom r)=>owner._rm.ChestsOf(r.Id).Any(c=>c.Item==(int)ReceiptId.MirrorShield) &&
                    owner._rm.Sprites(r.Id).Count(s=>s.Type==(byte)SpriteId.RedBari)>=2;
                var room=cells.OrderByDescending(Reef).ThenByDescending(r=>owner._rm.ChestsOf(r.Id).Count)
                    .ThenBy(r=>r.Id).FirstOrDefault();
                if(room!=null)choices.Add((at,place,room,Reef(room)));
            }
            // Keep the two branches distinct. No guardian, key lock or prize
            // is changed by reading a fragment, even on an early visit.
            foreach(var kind in new[]{Kind.Cave,Kind.Dungeon})
            {
                var pick=choices.Where(x=>x.place.Kind==kind).OrderByDescending(x=>x.reef)
                    .ThenBy(x=>x.entry.Region.Night).ThenBy(x=>(x.room.Id*47+WorldSeed)%101).FirstOrDefault();
                if(pick.room==null)continue;
                string title=pick.reef?"Glass Nursery":kind==Kind.Cave?"Whisper Cave":"Forgotten Keep";
                int found=flags.New(Myth.Title+" / "+title);
                var ev=new ScriptEvent{Id=book.NewEventId(),Map=EventBook.MapKey(true,pick.room.Id),
                    Name="Inscription · "+title,X=1,Y=1};
                var p=ev.Pages[0];p.Trigger=EventTrigger.Enter;p.Priority=EventPriority.Below;p.Through=true;
                var c=p.Commands;
                string fragment=kind==Kind.Cave?"Tide":"Stone";
                Tell(c,$"Under the dust you find the {fragment} {Myth.Token}. You trace it onto your map.");
                if(pick.reef)Tell(c,"Red jellies pulse in the dark. The old carving shows a mirror on a shield.");
                c.Add(EventCommand.SetSwitch(found,true));
                ev.Pages.Add(Dormant(found));book.Events.Add(ev);
                Ruins.Add(new(pick.entry,title,found,pick.reef));
            }
        }

        private static EventPage Dormant(int flag)=>new(){Switch1=flag,Trigger=EventTrigger.Call,
            Through=true,Priority=EventPriority.Below,Sprite=-1};

        private void PlanHunts(QuestFlags flags,Random rng,int theme)
        {
            var occupied=People.Select(p=>p.At.Region).ToHashSet();
            int limit=fields.Count>=12?2:1;
            foreach(var area in fields.OrderBy(a=>a==Hearth).ThenBy(a=>a.Night)
                .ThenByDescending(a=>Places[a].Contains('(')).ThenByDescending(occupied.Contains).ThenBy(_=>rng.Next()))
            {
                if(Hunts.Count>=limit)break;
                var free=OpenGround(area);
                if(free.Count<4)continue;
                int Dist(PixelPoint a,PixelPoint b)=>Math.Abs(a.X-b.X)+Math.Abs(a.Y-b.Y);
                bool haunted=Hunts.Count==0 && occupied.Contains(area) && (theme==1 || theme==3 || WorldSeed%3==0);
                var focus=People.Where(p=>p.At.Region==area).Select(p=>p.At.Point).FirstOrDefault(area.Hub);
                // Keep all three enemies on the same reachable patch, out of
                // the spawn square, shops, through roads and door landings.
                bool Safe(PixelPoint p)=>Dist(p,area.Hub)>=7 && !book.Events.Any(e=>e.Map==area.Key &&
                    (e.Villager!=null || e.RoadGate!=null || e.Discovery>0 || e.Name.StartsWith("Enter · ")) &&
                    Math.Abs(e.X-p.X)+Math.Abs(e.Y-p.Y)<5);
                var ground=free.Where(Safe).ToHashSet();
                PixelPoint lead=default;PixelPoint[] followers=[];
                foreach(var pos in ground.OrderBy(p=>Math.Abs(Dist(p,focus)-(haunted?8:14))).ThenBy(p=>p.Y).ThenBy(p=>p.X))
                {
                    var bands=ground.Where(p=>Dist(p,pos) is >=2 and <=4 && Math.Abs(p.X-pos.X)<4 && Math.Abs(p.Y-pos.Y)<4)
                        .OrderBy(p=>Dist(p,pos)).ThenBy(p=>p.X).ThenBy(p=>p.Y).ToList();
                    if(bands.Count<2)continue;
                    var second=bands.MaxBy(q=>Dist(q,bands[0]));
                    if(Dist(bands[0],second)<3)continue;
                    lead=pos;followers=[bands[0],second];break;
                }
                if(lead==default)continue;
                string name=new[]{"Orrin","Vesper","Calla","Lark","Sable","Alba","Gannet","Rusk"}[(WorldSeed+Hunts.Count*3)%8];
                var (title,species,guard,band)=haunted?($"Mage {name}",SpriteId.Poe,SpriteId.Poe,"two lost spirits"):
                    ((Hunts.Count+theme)%3) switch {
                        0=>($"Captain {name}",SpriteId.BlueSwordSoldier,SpriteId.GreenSpearSoldier,"two spearmen"),
                        1=>($"Warden {name}",SpriteId.Moblin,SpriteId.Moblin,"two moblins"),
                        _=>($"Binder {name}",SpriteId.RedBari,SpriteId.BlueBari,"two blue jellies")};
                int slain=flags.New(title+" / Defeated"),collected=flags.New(title+" / Spoils");
                var token=(Hunts.Count==0?"Moon ":"Sun ")+Myth.Token;
                var prize=Hunts.Count==0?ReceiptId.PieceOfHeart:ReceiptId.OneHundredRupees;
                void Spawn(PixelPoint at,SpriteId sprite,bool boss)
                {
                    var rule=new FieldEncounter(boss?4:1,Habitat:area.Land,BossName:boss?title:null){
                        DefeatSwitch=slain,Escort=!boss,Traits=boss?new EncounterTraits(Hunt.Follow,
                            haunted?Arm.IceRod:Arm.Native,Build:Build.Tough,Hue:haunted?Hue.Dusk:Hue.Amber):null};
                    var e=new ScriptEvent{Id=book.NewEventId(),Map=area.Key,X=at.X,Y=at.Y,Name=boss?title:title+" · retainer",
                        Encounter=rule,Pages=[new EventPage{Sprite=(int)sprite,GameBehavior=true,Trigger=EventTrigger.Call}]};
                    book.Events.Add(e);
                    if(boss)Tally.Bosses++;else Tally.Enemies++;
                    free.RemoveAll(p=>Dist(at,p)<4);
                }
                Spawn(lead,species,true);foreach(var f in followers)Spawn(f,guard,false);
                var drop=new ScriptEvent{Id=book.NewEventId(),Map=area.Key,Name="Spoils · "+title,X=lead.X,Y=lead.Y};
                var win=drop.Pages[0];win.Switch1=slain;win.Trigger=EventTrigger.Autorun;
                win.Priority=EventPriority.Below;win.Through=true;
                Tell(win.Commands,$"{title} carried the {token}. It is yours now.");
                win.Commands.Add(EventCommand.Give(prize));
                win.Commands.Add(EventCommand.SetSwitch(collected,true));
                drop.Pages.Add(Dormant(collected));book.Events.Add(drop);
                Hunts.Add(new(new(area,lead),title,token,slain,collected,band));
            }
        }
    }
}
