using Avalonia;
using Triforge.Api;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    private sealed record Relief(int Flag,Address Cause,string Name,string Before,string Task,string After);
    private sealed record Homecoming(Relief Story,District Town,Local Merchant,List<Local> Away);

    private sealed partial class TownBoard
    {
        private readonly Dictionary<District,Homecoming> Recoveries=new();
        private readonly Dictionary<int,Homecoming> ClosedStores=new();
        private readonly HashSet<int> Returning=new();

        // These are the exact objective switches set by the reward or the
        // inscription. No parallel quest state to fall out of sync on load.
        private IEnumerable<Relief> Consequences()
        {
            for(int i=0;i<Math.Max(Hunts.Count,Ruins.Count);i++)
            {
                if(i<Hunts.Count)
                {
                    var hunt=Hunts[i];
                    bool mage=hunt.Name.StartsWith("Mage ");
                    yield return new(hunt.Collected,hunt.Site,hunt.Name,
                        mage?"Frost grew inside the shutters. Half the street fled the curse.":"The gang cut off our supply carts. Families fled before dawn.",
                        $"Defeat {hunt.Name} and recover the {hunt.Prize}.",
                        mage?$"You broke {hunt.Name}'s curse. The well has thawed.":$"You drove off {hunt.Name}. The wagons made it through.");
                }
                if(i<Ruins.Count)
                {
                    var ruin=Ruins[i];
                    yield return new(ruin.Found,ruin.Site,ruin.Name,
                        ruin.Shield?"The spring turned to glass. We left before the last bucket froze.":"Every night the old stones called our names. We had to leave.",
                        $"Find the carving inside {ruin.Name}.",
                        ruin.Shield?"You woke the spring. The mill wheel turned this morning.":"You found the carving. Last night the stones were silent.");
                }
            }
        }

        private void PlanReturns(Local[] cast,Func<District,List<PixelPoint>> open)
        {
            var shops=cast.Where(p=>p.Shop && p.Actor.RescuedFrom==0 && p.Actor.Map==EventBook.MapKey(true,p.Person.Home))
                .OrderBy(p=>p.At.Region!=Hearth).ThenBy(p=>p.At.Region.Night).ThenBy(p=>p.Actor.Id).ToArray();
            if(shops.Length<2)return;
            // Keep the first market and the starting field trading throughout.
            var protectedMarket=shops[0].At.Region;
            var candidates=shops.Where(p=>p.At.Region!=protectedMarket && p.At.Region!=Hearth)
                .DistinctBy(p=>p.At.Region).ToList();
            var households=cast.Where(p=>!p.Shop && p.Person.Home>0 &&
                p.Actor.RescuedFrom==0 && p!=Caller && p!=Archivist && !Guides.Contains(p.Actor.Id) &&
                p.Actor.Id!=IceWitness && !Jobs.ContainsKey(p.Actor.Id) && !Contacts.ContainsKey(p.Actor.Id) &&
                p.Actor.Pages.Count==1 && p.Actor.Pages[0] is {Switch1:0,Switch2:0,Sprite:>=0,Trigger:EventTrigger.Action})
                .ToLookup(p=>p.At.Region);
            int budget=Math.Min(3,(candidates.Count+1)/2);
            foreach(var story in Consequences())
            {
                if(Recoveries.Count>=budget)break;
                foreach(var shop in candidates.OrderBy(p=>p.At.Region!=story.Cause.Region)
                    .ThenBy(p=>!households.Contains(p.At.Region)).ThenBy(p=>p.At.Distance(story.Cause)).ThenBy(p=>p.Actor.Id).ToArray())
                {
                    var town=shop.At.Region;
                    var wares=book.Events.Where(e=>e.Map==shop.Actor.Map && e.Pages.Count==1 &&
                        e.Pages[0].Trigger==EventTrigger.Enter && e.Pages[0].Commands.Any(c=>c.Op=="displayware")).ToList();
                    if(wares.Count!=3 || wares.Any(e=>e.Pages[0].Switch1!=0))continue;
                    var local=households[town].OrderBy(p=>p.Actor.Map==town.Key).ThenBy(p=>p.Actor.Id).Take(2);
                    var result=new Homecoming(story,town,shop,new());
                    foreach(var person in local)
                    {
                        // The shelter and original event use complementary pages.
                        // Only the home event owns the resident's identity and job.
                        var safe=fields.Where(d=>d.Night==town.Night && d!=town && !Recoveries.ContainsKey(d) &&
                                !candidates.Any(s=>s.At.Region==d))
                            .OrderBy(d=>d!=protectedMarket && d!=Hearth).ThenBy(d=>!Stones.ContainsKey(d))
                            .ThenBy(d=>new Address(d,d.Hub).Distance(shop.At)).FirstOrDefault(d=>open(d).Count>0);
                        if(safe==null)break;
                        var spots=open(safe);
                        var pt=spots[0];
                        spots.RemoveAll(q=>Math.Abs(q.X-pt.X)+Math.Abs(q.Y-pt.Y)<4);
                        var page=person.Actor.Pages[0];
                        var displaced=new ScriptEvent{Id=book.NewEventId(),Map=safe.Key,X=pt.X,Y=pt.Y,
                            Name="Shelter · "+person.Name};
                        var temp=displaced.Pages[0];
                        temp.Sprite=page.Sprite;temp.Trigger=EventTrigger.Action;temp.GameBehavior=false;
                        temp.Priority=EventPriority.Below;temp.Through=true;temp.Stepping=false;
                        var c=temp.Commands;
                        Tell(c,$"I'm {person.Name}. My home is in {Places[town]}.");
                        Tell(c,story.Before);
                        Directions(c,story,new(safe,pt),null,person.Name+" in "+Places[safe]);
                        displaced.Pages.Add(Dormant(story.Flag));book.Events.Add(displaced);
                        page.Switch1=story.Flag;
                        Returning.Add(person.Actor.Id);result.Away.Add(person);
                    }
                    foreach(var shelf in wares)shelf.Pages[0].Switch1=story.Flag;
                    // The doorway and the keeper remain available even if
                    // this shop owns a lead, a delivery or the last page.
                    foreach(var gate in book.Events.Where(e=>e.Map==town.Key && e.Name.StartsWith("Enter · ") &&
                        e.Pages.Any(p=>p.Commands.Any(c=>c.Op=="transfer" && c.Arg(0)==2 && c.Arg(1)==shop.Person.Home))))
                        gate.ShopRecovery=story.Flag;
                    ClosedStores[shop.Actor.Id]=result;
                    Recoveries.Add(town,result);candidates.Remove(shop);
                    break;
                }
            }
        }

        private void Directions(List<EventCommand> c,Relief story,Address at,Local speaker,string source=null)
        {
            string route=story.Task+" Look "+Where(story.Cause,at)+".";
            Tell(c,route);
            RememberStep(c,at,speaker,"Road home",route,story.Flag,source:source);
        }

        private void ShopStatus(List<EventCommand> c,Local p)
        {
            if(!ClosedStores.TryGetValue(p.Actor.Id,out var change))return;
            If(c,change.Story.Flag,false);
            Tell(c,"No stock today. I stayed behind to keep watch.");
            Directions(c,change.Story,p.At,p);Leave(c);Close(c);
        }

        private void VillageNews(List<EventCommand> c,Local p)
        {
            if(Atlas==null)return;
            if(Recoveries.TryGetValue(p.At.Region,out var change))
            {
                var story=change.Story;
                If(c,story.Flag);
                // C and D belong to this particular resident. A and B remain
                // available for the usual introductions and rotating gossip.
                c.Add(new("if",null,2,2,0));
                Tell(c,story.After);
                string response=p==change.Merchant?"I opened at dawn. Three full shelves, thanks to you.":
                    Returning.Contains(p.Actor.Id)?p.Person.Interest switch {
                        "Baking"=>"I'm home! The oven is warm. Take the first loaf next time.",
                        "Birds"=>"My little wren was still here when I got home.",
                        _=>"I slept in my own bed last night. I owe you that."}:
                    change.Away.Count>0?$"{change.Away[0].Name} is home. We carried the boxes in together.":
                    $"You should see the crowd at {change.Merchant.Name}'s counter!";
                Tell(c,response);
                c.Add(new("selfswitch",null,2,1));Close(c);
                c.Add(new("else"));
                c.Add(new("if",null,2,3,0));
                Tell(c,story.Before);
                Tell(c,p==change.Merchant?"I had to close the shop. I could use your help.":"The shop is closed. Ask at the counter if you can help.");
                c.Add(new("selfswitch",null,3,1));Close(c);Close(c);
            }
            else if(Recoveries.Count>0)
            {
                // News travels beyond the affected settlement as well.
                var heard=Recoveries.Values.MinBy(t=>t.Merchant.At.Distance(p.At));
                If(c,heard.Story.Flag);c.Add(new("if",null,2,2,0));
                Tell(c,heard.Away.Count>0?$"Word from {Places[heard.Town]}! You got {heard.Away[0].Name} home. They're trading again.":
                    $"Word from {Places[heard.Town]}! Thanks to you the market is open again.");
                c.Add(new("selfswitch",null,2,1));Close(c);Close(c);
            }
        }

        private void LocalRecovery(List<EventCommand> c,Address at,Local p)
        {
            if(!Recoveries.TryGetValue(at.Region,out var change))return;
            var story=change.Story;
            If(c,story.Flag);
            Tell(c,story.After);Tell(c,$"{change.Merchant.Name} has opened the shop again.");
            c.Add(new("else"));Tell(c,story.Before);Directions(c,story,at,p);Close(c);
        }
    }
}
