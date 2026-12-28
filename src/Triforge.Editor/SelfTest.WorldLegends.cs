using Triforge.Api;
using Triforge.Modding;

namespace Triforge.Editor;
internal static partial class SelfTest
{
    // Pure checks also run on archived worlds without starting a game client.
    internal static string LegendArchive(string folder)
    {
        var book=EventBook.FromJson(File.ReadAllText(Path.Combine(folder,"zelda3_events.json")));
        var rooms=RoomBook.FromJson(File.ReadAllText(Path.Combine(folder,"zelda3_rooms.json")));
        var world=WorldBook.FromJson(File.ReadAllText(Path.Combine(folder,"zelda3_world.json")));
        var log=new List<string>();
        void Check(bool ok,string title)
        {
            if(!ok)throw new Exception("Legend check failed: "+title);
            log.Add("PASS "+title);
        }
        var ids=world.Maps.Where(m=>m.Region!=null).Select(m=>EventBook.FieldKey(m.Id)).ToHashSet();
        var stones=book.Events.Where(e=>e.StoryStone>0).ToArray();
        var people=book.Events.Where(e=>e.Villager!=null && e.RescuedFrom==0).ToArray();
        Check(stones.Length>0 && stones.All(s=>ids.Contains(s.Map) && s.Pages[0].Through &&
            s.Pages[0].Priority==EventPriority.Below && s.Pages[0].Trigger==EventTrigger.Action) &&
            stones.Select(s=>s.Map).Distinct().Count()==stones.Length,$"{stones.Length} reachable-map stone scripts across {ids.Count} fields");
        Check(people.Length>0 && people.All(e=>e.Pages[0].Commands.Any(c=>c.Op=="choices" &&
            c.T.Contains("Realm quest"))),$"Realm quest topic for {people.Length} residents");
        var story=people.Concat(stones).Select(e=>e.Pages[0].Commands).ToArray();
        Check(story.SelectMany(c=>c).Where(c=>c.Op=="text").All(c=>c.T.Split(["[2]","[3]"],
            StringSplitOptions.None).All(s=>s.Length<=18)),"Messages fit the dialogue box");
        int blessing=stones.Select(s=>s.StoryStone).Distinct().Single();
        Check(stones.All(e=>e.Pages[0].Commands.Any(c=>c.Op=="fullheal")) &&
            story.Count(line=>line.Any(c=>c.Op=="switch" && c.Arg(0)==blessing))==1,
            "One ending restores all stones");
        var proof=book.Events.Where(e=>e.Encounter?.DefeatSwitch>0).GroupBy(e=>e.Encounter.DefeatSwitch).ToArray();
        Check(proof.Length>0,"Placed a named hunt");
        foreach(var group in proof)
        {
            var leader=group.Single(e=>!e.Encounter.Escort);
            int credit=0;
            foreach(var follower in group.Where(e=>e.Encounter.Escort))
                FieldEncounters.RecordVictory(follower.Encounter,(id,on)=>credit=id);
            Check(credit==0 && group.Count()==3 && group.All(e=>e.Map==leader.Map),"Two retainers cannot claim "+leader.Name);
            FieldEncounters.RecordVictory(leader.Encounter,(id,on)=>credit=on?id:0);
            var drop=book.Events.Single(e=>e.Map==leader.Map && e.Pages[0].Switch1==group.Key &&
                e.Pages[0].Trigger==EventTrigger.Autorun);
            int paid=drop.Pages[1].Switch1;
            Check(credit==group.Key && paid!=0 && drop.Pages[1].Trigger==EventTrigger.Call &&
                drop.Pages[0].Commands.Count(c=>c.Op=="item")==1 &&
                drop.Pages[0].Commands.Last().Arg(0)==paid &&
                story.All(line=>line.Any(c=>c.Op=="if" && c.Arg(1)==paid)),"Saved single reward for "+leader.Name);
        }
        var inscriptions=book.Events.Where(e=>e.Name.StartsWith("Inscription · ")).ToArray();
        Check(inscriptions.Length>=1,"Side dungeon objective");
        foreach(var clue in inscriptions)
        {
            var r=rooms.Room(Convert.ToInt32(clue.Map.Split(':')[1],16));
            Check(rooms.Place(r.Place).GuardianSwitch==0 && clue.Pages[0].Trigger==EventTrigger.Enter &&
                clue.Pages[1].Switch1==clue.Pages[0].Commands.Last().Arg(0),"Optional chamber "+clue.Name);
            if(clue.Name.Contains("Glass Nursery"))
            {
                var bytes=Convert.FromHexString(r.Sprites);
                Check(r.Chests.Any(a=>a[0]==(int)ReceiptId.MirrorShield) && bytes.Length>=8 &&
                    bytes[3]==(int)SpriteId.RedBari && bytes[6]==(int)SpriteId.RedBari,"Shield and both red jellies share a room");
            }
        }
        return string.Join(Environment.NewLine,log);
    }
}
