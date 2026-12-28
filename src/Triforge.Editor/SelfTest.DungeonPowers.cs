using Triforge.Modding;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    private static void CheckCampaignDifficulty(Action<string> log)
    {
        var route=Enumerable.Range(0,7).Select(i=>new CampaignDifficulty(i,6)).ToArray();
        var guard=new EncounterTraits(Hunt.Blink,Arm.FireRod,Curse.Burning,Build:Build.Tough);
        if(!route.Select(d=>(int)d.Hit(16)).SequenceEqual(new[]{4,6,8,10,12,14,16}) ||
           !route.Select(d=>100*d.Group(1)+10*d.Group(2)+d.Group(3)).SequenceEqual(new[]{111,111,112,122,122,123,123}) ||
           !route.Select(d=>d.Health(6,12)).SequenceEqual(new[]{6,7,8,9,10,11,12}) ||
           route[1].Patrol(guard,0,true)!=null || route[2].Patrol(guard,1,true)!=null ||
           route[2].Patrol(guard,0,true) is not { Hunt:Hunt.Follow, Arm:Arm.Native, Curse:Curse.None } ||
           route[3].Patrol(guard,0,true)?.Arm!=Arm.Native || route[6].Patrol(guard,1,false)!=guard)
            throw new Exception("Campaign wave, health or ability pacing changed");
        CampaignDifficulty free=default;
        if(free.Hit(32)!=32 || free.Group(4)!=4 || free.Health(6,24)!=24 || free.BossTier(3)!=3 ||
           free.Patrol(guard,2,false)!=guard || new CampaignDifficulty(1,2).BossTier(3)!=0)
            throw new Exception("Authored encounters or short campaign opening changed");
        for(int total=1;total<=32;total++)
        for(int win=1;win<=total;win++)
        {
            var before=new CampaignDifficulty(win-1,total);
            var after=new CampaignDifficulty(win,total);
            if(after.Hit(16)-before.Hit(16)>2 || after.BossTier(3)-before.BossTier(3) is <0 or >1)
                throw new Exception($"Difficulty skipped a step at {win}/{total}");
            for(int raw=0;raw<=160;raw++)
            {
                int hit=after.Hit((byte)raw);
                if(hit<before.Hit((byte)raw) || hit>raw || raw<=4 && hit!=raw)
                    throw new Exception($"Damage regression at {win}/{total} for {raw}");
            }
            for(int size=1;size<=4;size++)
                if(after.Group(size)-before.Group(size) is <0 or >1 || after.Group(size)>size)
                    throw new Exception($"Wave regression at {win}/{total} for {size}");
        }
        log("PASS Campaign difficulty across 1 to 32 guardians and unchanged standalone encounters");
    }

    private static void CheckDungeonPowers(RoomBook rooms,bool enabled,int count,Action<string> log)
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);log("PASS "+message);}
        CheckCampaignDifficulty(log);
        var dungeons=rooms.Places.Where(p=>p.Kind==PlaceKind.Dungeon).ToArray();
        Check(dungeons.Length>=count && dungeons.All(p=>(p.Powers!=null)==enabled),"All generated dungeons obey the variant option");
        Check(rooms.Places.Where(p=>p.Kind!=PlaceKind.Dungeon).All(p=>p.Powers==null),"Never modify village interiors, shops or caves");
        if(enabled)
        {
            var linear=dungeons.Where(p=>p.GuardianSwitch>0).Select(p=>p.Powers).OrderBy(p=>p.Chapter).ToArray();
            Check(linear.Select(p=>p.Chapter).SequenceEqual(Enumerable.Range(1,count)) && linear.All(p=>p.Length==count &&
                p.Progress.Distinct().Count()==count),"Campaign order and progression flags saved");
            Check(linear.First().Tier(0)==0 && linear.Last().Tier(0)==3,"Opening and final danger tiers");
            Check(linear.Select((p,i)=>p.Biome>=10==(i%2==1)).All(ok=>ok) || linear.All(p=>p.Biome<10),"Boss affinity matches its side");
        }
        var types=new HashSet<string>();
        for(int kind=2;kind<=15;kind++)
        {
            var r=new DungeonPowers(kind,113,0,7);
            types.Add(r.Theme.Name);
            for(int stage=0;stage<=3;stage++)
            {
                var spells=r.Sequence(stage,0x277);
                Check(r.Tier(stage*2)==stage && spells.Length==2+stage && spells.Distinct().Count()==spells.Length &&
                    spells.SequenceEqual(r.Sequence(stage,0x277)) && spells[0]==r.Theme.First && spells[1]==r.Theme.Second,
                    $"{r.Theme.Name} tier {stage} · {string.Join(" / ",spells)}");
                for(int q=0;q<50;q++)
                {
                    var v=r.Patrol(q+0x200,q%4,stage);
                    if(v!=r.Patrol(q+0x200,q%4,stage) || v?.Ward is >Ward.None || v?.Curse==Curse.Displace)
                        throw new Exception("Unstable or gated roll");
                }
            }
        }
        Check(types.Count==14,"Fourteen distinct affinities and 2800 safe seeded patrol rolls");
        Check(FieldEncounters.PhaseFor(51,100)==0 && FieldEncounters.PhaseFor(50,100)==1 &&
            FieldEncounters.PhaseFor(25,100)==2 && FieldEncounters.ChoiceCount(3,1)==5 &&
            FieldEncounters.SpellDelay(0,0)>FieldEncounters.SpellDelay(3,2),"Half and quarter health attack phases");
    }
}
