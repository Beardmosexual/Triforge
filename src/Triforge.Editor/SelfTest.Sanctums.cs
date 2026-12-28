using Triforge.Api;
using Triforge.Modding;
using Triforge.Editor.Engine;
using D=Triforge.Editor.Views.MainWindow.DungeonWindow;
using T=Triforge.Api.TrialKind;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    // Pure generator checks. No game or editor window, ROM or save is needed.
    internal static void SanctumRules(Action<string> log)
    {
        void Check(bool ok,string what)
        {
            if(!ok)throw new Exception(what);
            log("PASS "+what);
        }
        var themes=Sanctum.Caves.Concat(Sanctum.Halls).ToArray();
        Check(themes.Select(t=>t.Name).Distinct().Count()==34,"34 distinct presets");
        var patrols=new List<DungeonDraft.Patrol>{new(4,[(byte)SpriteId.Keese]),new(6,[(byte)SpriteId.GreenSwordSoldier])};
        int count=0,storyPlans=0;
        foreach(var theme in themes)
        {
            bool cave=Sanctum.Caves.Contains(theme);
            int active=0;
            foreach(int seed in new[]{9,873,78561,91922,375,42564,40404,697})
            {
                var draft=new DungeonDraft(0x77,[],[1]);
                draft.Generate(seed,14,54,27);
                int stairs=draft.Rooms.First(x=>x!=draft.Start);
                int shrine=draft.Rooms.First(x=>x!=draft.Start && x!=stairs);
                int manual=draft.Rooms.First(x=>x!=draft.Start && x!=stairs && x!=shrine);
                draft.Roles[shrine]=DungeonDraft.Purpose.Rest;
                draft.Roles[manual]=DungeonDraft.Purpose.Fire;
                var settings=new DungeonDraft.Settings(seed,65,60,40,0,theme.Style);
                var foes=theme.Foes(patrols);
                var rooms=cave?CaveDraft.Carve(draft,settings,3,new byte[14],foes,_=>1,[stairs]):
                    draft.Furnish(settings,3,new byte[14],foes,_=>1,[stairs]);
                var level=new D.Level(0,3,draft,rooms);
                level.Ways.Add(stairs,0x477);
                D.PopulateTrials(level,seed,1,foes,!cave,-1,60,40,theme);
                if(!cave)DungeonArchitecture.Dress(level,seed,theme.Style,65);
                var story=rooms.ToDictionary(p=>p.Key,p=>(Room:p.Value,Data:p.Value.Shape.Encode(out _)));
                theme.Dress(level,cave,65,artOnly:true);
                foreach(var (cell,original) in story)
                {
                    var current=rooms[cell];
                    if((current with {Relief=null})!=original.Room ||
                        !current.Shape.Encode(out _).SequenceEqual(original.Data))
                        throw new Exception("Art changed a story room in "+theme.Name);
                }
                storyPlans++;
                theme.Dress(level,cave,65);
                if(rooms[draft.Start].Trial!=null || rooms[stairs].Trial!=null || rooms[shrine].Trial!=null ||
                    rooms[manual].Trial is not {Kind:T.Fire,Warped:false})throw new Exception("Authored rooms or access changed in "+theme.Name);
                var special=rooms.Where(p=>p.Key!=manual && p.Value.Trial!=null).Select(p=>p.Value.Trial).ToList();
                if(!special.Any(t=>t.Kind==theme.Trials[0]) || special.Any(t=>t.Warped!=theme.Warped || t.Kind==T.Drop))
                    throw new Exception("Unexpected challenge mix in "+theme.Name);
                if(!cave && special.Single(t=>t.Kind==T.Boss).Title!=theme.Guardian)
                    throw new Exception("Missing guardian in "+theme.Name);
                foreach(var room in rooms.Values)
                {
                    var bytes=room.Shape.Encode(out _);
                    if(!room.Shape.SameAs(RoomShape.Decode(bytes,0,out _)))throw new Exception("Object stream "+theme.Name);
                    if(room.Relief!=null)
                    {
                        room.Relief.Draw(seed,(art,x,y)=>{
                            if(art.GetPixels().All(c=>c==0) || x<0 || y<0 || x>496 || y>496)
                                throw new Exception("Invalid relief "+theme.Name);
                            active++;
                        });
                    }
                }
                var saved=new RoomBook();
                saved.Rooms.Add(new BookRoom{Id=0x377,Relief=rooms[draft.Start].Relief});
                saved.SetOverlay(0x377,theme.Sky);
                var copy=RoomBook.FromJson(saved.ToJson());
                if(copy.Rooms[0].Relief?.Motif!=theme.Motif || copy.Overlay(0x377)!=theme.Sky)
                    throw new Exception("Saved theme "+theme.Name);
                count++;
            }
            Check(active>0,theme.Name+" · eight seeded layouts, entrances, stairs, assigned rooms, art and saved atmosphere");
        }
        Check(count==272,"272 seeded floor plans");
        Check(storyPlans==272,"Story decoration retained room data, rewards, encounters and encoded geometry across every plan");
        var lava=new DungeonTrial(T.SpikePit,0,15){Molten=true};
        for(int seed=0;seed<4;seed++)
        {
            var t=lava with {Seed=seed};var drawn=new HashSet<(int,int)>();
            TrialArt.Draw(t,38,0,false,false,(art,x,y,_)=>drawn.Add((x/16,y/16)));
            for(int x=0;x<32;x++)for(int y=0;y<32;y++)
                if(t.DamageAt(38,x*16+8,y*16+8)!=drawn.Contains((x,y)) || x is >=14 and <=17 && drawn.Contains((x,y)))
                    throw new Exception("Magma mismatch");
            Check(drawn.Count==60,"Lava art matches damage and leaves the central path open "+seed);
        }
        var beam=new DungeonTrial(T.Beam,0,15){Warped=true};
        Check(!beam.DamageAt(85,256,176) && beam.DamageAt(115,256,176) && beam.DamageAt(115,176,256)
            && !beam.DamageAt(115,176,176) && !(beam with {Warped=false}).DamageAt(115,256,176),"Crossfire warning and both axes");
        var fire=new DungeonTrial(T.Fire,0,15){Warped=true};
        Check(fire.Arms==3 && (fire with {Warped=false}).Arms==2,"Warped fire wheel and ordinary fire wheel");
        Check((fire with {Kind=T.Waves}).Waves==4 && (fire with {Kind=T.Waves,Warped=false}).Waves==3,"Extra dark round");
        Check(Enumerable.Range(0,16).All(b=>new[]{true,false}.All(c=>Sanctum.Regional(c,b,true,100).Warped &&
            !Sanctum.Regional(c,b,false,100).Warped)),"Light and dark regional choices");
        var script=new EventBook();
        script.Events.Add(new ScriptEvent{Id=4,Name="Lava",Map="room:377",Trial=lava});
        Check(EventBook.FromJson(script.ToJson()).Events.Single().Trial==lava,"Lava marker persists through event serialization");
    }
}
