using Triforge.Api;
using Triforge.Modding;
using Triforge.Editor.Engine;
using D=Triforge.Editor.Views.MainWindow.DungeonWindow;
using T=Triforge.Api.TrialKind;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    private static void CheckGuardianPacing(Action<string> log)
    {
        var route=Enumerable.Range(0,6).Select(i=>new GuardianPacing(new CampaignDifficulty(i,6))).ToArray();
        if(!route.Select(p=>p.Step).SequenceEqual(Enumerable.Range(0,6)) ||
            !route.Select(p=>p.ExtraTell).SequenceEqual(new[]{25,20,15,10,5,0}) ||
            route[1].Rays(Spell.Fan,0,2)!=1 || route[2].Train(Spell.Prism)!=1 ||
            route[3].AllowEcho(2) || route[4].AllowEcho(1) || !route[4].AllowEcho(2) || !route[5].AllowEcho(0))
            throw new Exception("Guardian attacks skipped a learning step");
        for(int total=1;total<=32;total++)
        {
            int previous=0,delay=25;
            for(int won=0;won<total;won++)
            {
                var pace=new GuardianPacing(new CampaignDifficulty(won,total));
                if(pace.Step-previous is <0 or >1 || pace.ExtraTell>delay || pace.ExtraTell<0 ||
                    (pace.Step==0)!=(won==0))throw new Exception($"Guardian curve at {won}/{total}");
                previous=pace.Step;delay=pace.ExtraTell;
            }
        }
        var marks=new System.Collections.Generic.List<Sigil>();
        var original=new System.Collections.Generic.List<Sigil>();
        foreach(var pace in route)
        foreach(var style in GuardianStyle.All)
        foreach(bool minor in new[]{false,true})
        for(int hpPhase=0;hpPhase<3;hpPhase++)
        for(int turn=0;turn<2;turn++)
        {
            int phase=pace.PatternPhase(hpPhase);
            int end=GuardianRites.Plan(marks,style,172,147,256,256,phase,minor,turn,(_,_)=>true,pace);
            if(marks.Count is <1 or >32 || marks.Max(m=>m.End)!=end ||
                marks.Any(m=>m.Start<35+pace.ExtraTell || m.Hot(m.Start-1) || !m.Hot(m.Start) || m.Hot(m.End)) ||
                pace.Step==0 && (marks.Count!=1 || marks[0].X!=256 || marks[0].Y!=256 || marks[0].Hits(marks[0].Start,272,256)))
                throw new Exception("Unsafe guardian tell "+style.Name);
            if(pace.Step==5)
            {
                GuardianRites.Plan(original,style,172,147,256,256,hpPhase,minor,turn,(_,_)=>true);
                if(!original.SequenceEqual(marks))throw new Exception("Final pattern changed "+style.Name);
            }
            if(GuardianRites.Plan(marks,style,172,147,256,256,phase,minor,turn,(_,_)=>false,pace)!=0 || marks.Count!=0)
                throw new Exception("Guardian attacked through a wall");
        }
        log("PASS Guardian pacing on 1 to 32 dungeons and 2448 boss and miniboss pattern checks");
    }

    internal static void WardenRules(Action<string> log)
    {
        void Check(bool ok,string message)
        {
            if(!ok)throw new Exception(message);
            log("PASS "+message);
        }
        CheckGuardianPacing(log);
        var themes=Sanctum.Caves.Concat(Sanctum.Halls).ToArray();
        var styles=themes.Select(t=>GuardianStyle.Find(t.Guardian)).ToList();
        Check(styles.All(t=>t!=null) && styles.Distinct().Count()==34 &&
            styles.Select(t=>t.Second).Distinct().Count()==34 && styles.Select(t=>(t.Opening,t.Shift)).Distinct().Count()==34,
            "34 named guardians and 34 minibosses with distinct paired attacks");
        var palettes=new HashSet<int>();var swatches=new HashSet<string>();
        var runs=0;var patterns=new HashSet<string>();
        foreach(var style in styles)
        {
            foreach(bool minor in new[]{false,true})
            for(int phase=0;phase<3;phase++)
            {
                int key=style.Palette(minor,phase);
                if(!palettes.Add(key) || style.Dye(0,minor,phase)!=0 || style.Dye(32767,minor,phase)!=32767)
                    throw new Exception("Palette clash or lost outline "+style.Name);
                swatches.Add(string.Join(",",Enumerable.Range(5,22).Select(l=>style.Dye((ushort)(l*1057),minor,phase))));
                for(int turn=0;turn<4;turn++)
                {
                    var form=style.Form(minor,phase,turn);
                    var marks=new List<Sigil>();
                    int finish=GuardianRites.Plan(marks,style,172,147,256,256,phase,minor,turn,(_,_)=>true);
                    if(marks.Count is <1 or >32 || finish!=marks.Max(m=>m.End) || marks.Any(m=>
                        m.Start<35 || m.Hits(m.Start-1,m.X,m.Y) || !m.Hits(m.Start,m.X,m.Y) ||
                        !m.Hits(m.End-1,m.X+m.Radius,m.Y) || m.Hits(m.Start,m.X+m.Radius+1,m.Y) ||
                        m.Hits(m.End,m.X,m.Y)))throw new Exception("Tell mismatch "+form);
                    if(phase==0 && turn==0)patterns.Add((minor?"minor":"boss")+string.Join("|",marks));
                    var blocked=new List<Sigil>();
                    int end=GuardianRites.Plan(blocked,style,172,147,256,256,phase,minor,turn,(_,_)=>false);
                    if(end!=0 || blocked.Count!=0)throw new Exception("Cast through wall");
                    runs++;
                }
            }
            Check(style.Opening!=style.Shift && style.Form(true,0,0)!=style.Form(false,0,0),
                style.Name+" / "+style.Second+" · "+style.Signature);
        }
        Check(palettes.Count==204 && swatches.Count==204,"204 different palette ramps including hurt phases and both ranks");
        Check(patterns.Count==68,"Distinct opening attack geometry and timing for all 34 guardians and 34 minibosses");
        Check(runs==816,"816 casts and blocked casts, countdown, first and last hit frames, radius and projectile caps");
        var pack=new List<DungeonDraft.Patrol>{new(4,[(byte)SpriteId.Keese]),new(6,[(byte)SpriteId.GreenSwordSoldier])};
        int count=0,seals=0,keys=0,mini=0,boss=0;
        var used=new HashSet<ItemId>();
        foreach(var theme in themes)
        for(int i=0;i<8;i++)
        {
            bool cave=Sanctum.Caves.Contains(theme);
            int seed=171+i*113;
            var d=new DungeonDraft(0x77,[],[1]);d.Generate(seed,16,52,i%3*15);
            var settings=new DungeonDraft.Settings(seed,58,62,44,0,theme.Style);
            var foes=theme.Foes(pack);
            var rooms=cave?CaveDraft.Carve(d,settings,3,new byte[14],foes,_=>1,[]):
                d.Furnish(settings,3,new byte[14],foes,_=>1,[]);
            var level=new D.Level(0,3,d,rooms);
            D.PopulateTrials(level,seed,1,foes,true,-1,62,44,theme);
            if(!cave)
            {
                DungeonArchitecture.Dress(level,seed,theme.Style,58);
                var locked=DungeonKeys.Apply([level],i%3,seed);
                if(locked.Error!=null)throw new Exception(locked.Error);
                keys+=locked.Locks.Count;
                DungeonItems.Populate([level],i%3,0,settings,foes);
            }
            theme.Dress(level,cave,58);
            GuardianSeal.Plan([level]);
            var all=rooms.Values.Where(r=>r.Regent!=null).ToList();
            if(!all.Any(r=>r.Trial.Kind==T.Champion) || all.Count(r=>r.Trial.Kind==T.Boss)!=1 ||
                rooms[d.Start].Regent!=null || all.Any(r=>r.Regent!=theme.Guardian ||
                r.Trial.Title!=GuardianStyle.Find(theme.Guardian).Title(r.Trial.Kind==T.Champion)))
                throw new Exception("Arena binding "+theme.Name);
            var book=new RoomBook();
            foreach(var (cell,room) in rooms)
            {
                book.Rooms.Add(new BookRoom{Id=level.Id(cell),Regent=room.Regent});
                if(room.Ward is not {} need)continue;
                if(cave || room.Trial?.Seal!=need || !rooms.Values.Any(r=>r.Gear==need))
                    throw new Exception("Missing tool "+need);
                var graph=new DungeonKeys.Graph([level]);
                var gates=graph.Rooms.Where(p=>p.Value.Passage!=null).ToDictionary(p=>
                    DungeonKeys.Edge.Between(p.Key,level.Id(DungeonDraft.Next(p.Key&255,p.Value.Passage.Side))),p=>p.Value.Passage.Tool);
                var before=GuardianSeal.ReachWithout(graph,gates,need);
                if(before.Contains(level.Id(cell)) || !before.Any(id=>graph.Rooms[id].Gear==need))
                    throw new Exception("Bypass "+need);
                var ev=new EventBook();
                GuardianSeal.Write(ev,level.Id(cell),room.Trial);
                ev.Events.Add(new ScriptEvent{Id=ev.NewEventId(),Map=EventBook.MapKey(true,level.Id(cell)),Trial=room.Trial});
                var saved=EventBook.FromJson(ev.ToJson()).Events;
                if(saved.Count!=3 || !saved[0].RoadGate.Paired(saved[0],saved[1]) || saved[2].Trial.Seal!=need ||
                    saved[0].RoadGate.Tool!=need || saved.Any(e=>e.RoadGate!=null && e.Pages.Count!=2))
                    throw new Exception("Saved seal");
                used.Add(need);seals++;
                if(room.Trial.Kind==T.Champion)mini++;else boss++;
            }
            if(!book.Rooms.Select(r=>r.Regent).SequenceEqual(RoomBook.FromJson(book.ToJson()).Rooms.Select(r=>r.Regent)))
                throw new Exception("Saved arena");
            count++;
        }
        Check(count==272 && keys>0,$"{count} saved floor plans with correctly assigned leaders and {keys} key locks");
        Check(used.Count==2 && boss>0 && mini>0,$"{seals} verified guard pairs on {boss} bosses and {mini} minibosses, covering both permanent tools");
        // A one-way bypass invalidates the seal even though the two rooms
        // are separated by a physical crossing in the ordinary door graph.
        var demo=new DungeonDraft(0x77,[],[]);
        demo.Rooms.UnionWith([0x78,0x79]);
        demo.Doors.UnionWith([DungeonDraft.Edge(0x77,0x78),DungeonDraft.Edge(0x78,0x79)]);
        var model=demo.Furnish(new DungeonDraft.Settings(1,0,0,0,0,0),3,new byte[14],[],_=>1,[]);
        var floor=new D.Level(0,3,demo,model);
        var graph2=new DungeonKeys.Graph([floor]);
        Dictionary<DungeonKeys.Edge,ItemId> lock2=new(){{new(0x378,0x379),ItemId.Hammer}};
        Check(!GuardianSeal.ReachWithout(graph2,lock2,ItemId.Hammer).Contains(0x379),"Closed route stays closed");
        graph2.Falls.Add((0x377,0x379));
        Check(GuardianSeal.ReachWithout(graph2,lock2,ItemId.Hammer).Contains(0x379),"Reject a seal bypassed by a drop");
        graph2.Falls.Clear();graph2.Near[0x377].Add(0x379);
        Check(GuardianSeal.ReachWithout(graph2,lock2,ItemId.Hammer).Contains(0x379),"Reject a seal bypassed by a stairway");
        floor.Boss=0x79;
        model[0x79]=model[0x79] with {Ward=ItemId.Bow};
        var old=model[0x79];
        Sanctum.Halls[5].Dress(floor,false,0,true);
        Check(model[0x79].Regent==Sanctum.Halls[5].Guardian && (model[0x79] with {Regent=null})==old,
            "Campaign identity preserves native boss data and existing tool ward with decoration off");
        Check(GuardianStyle.Find("unknown")==null && GuardianStyle.Find(null)==null,"Legacy and unknown arena metadata stay unthemed");
    }
}
