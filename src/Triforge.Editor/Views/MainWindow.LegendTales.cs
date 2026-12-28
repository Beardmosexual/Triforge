using Avalonia;
using Triforge.Api;
using Triforge.Modding;

namespace Triforge.Editor.Views;
public sealed partial class MainWindow
{
    private sealed partial class TownBoard
    {
        private string Where(Address at,Address from)
        {
            if(at.Region==from.Region)return at.From(from);
            int x=at.Region.Origin.X-from.Region.Origin.X,y=at.Region.Origin.Y-from.Region.Origin.Y;
            string direction=Address.Compass(x,y);
            string side=Address.Compass(at.Point.X-at.Region.Hub.X,at.Point.Y-at.Region.Hub.Y);
            string across=at.Region.Night==from.Region.Night?"":at.Region.Night?"Cross to the Dark World. ":"Return to the Light World. ";
            return across+(direction=="here"?"":direction+" to ")+Places[at.Region]+
                (side=="here"?", near the middle":", "+side+" of the clearing");
        }
        private string FindLocal(Local person,Address from)
        {
            if(person==null)
            {
                var m=Stones[Hearth];
                return "the stone "+Where(new(Hearth,new(m.X,m.Y)),from);
            }
            string place=person.Shop?"in the shop":person.Actor.Map==person.At.Region.Key?"outdoors":"at home";
            return person.Name+" "+place+", "+Where(person.At,from);
        }
        private void LocalTale(List<EventCommand> c,Address here,Local speaker)
        {
            var area=here.Region;
            c.Add(new("choices","\nThis place\nHidden ways\nRoad tools"));
            c.Add(new("when",null,0));
            if(speaker!=null)Tell(c,Witness(speaker));
            Tell(c,Places[area]+" near "+area.Land+". "+Histories[area]);
            LocalRecovery(c,here,speaker);
            foreach(var q in Hunts.Where(q=>q.Site.Region==area))
            {
                If(c,q.Slain);Tell(c,q.Name.StartsWith("Mage ")?"At last the window panes stay warm at night.":"The patrols are gone. We have the road back.");
                c.Add(new("else"));Tell(c,q.Name.StartsWith("Mage ")?$"The ghost of {q.Name} haunts this place. The wells freeze when the mage is close.":
                    $"{q.Name} has posted lookouts around our clearing.");
                Tell(c,$"Look {Where(q.Site,here)} for {q.Name} and {q.Band}. They carry the {q.Prize}.");
                Close(c);
            }
            c.Add(new("when",null,1));
            var gate=book.Events.FirstOrDefault(e=>e.Map==area.Key && e.Discovery>0);
            if(gate!=null)
            {
                string near=Where(new(area,new(gate.X,gate.Y)),here);
                Tell(c,gate.Discovery switch {
                    1=>$"Push the lone statue {near}. Step on the blue tile beneath it.",
                    2=>$"Three stones form a triangle {near}. Push the middle rock and step on the blue tile.",
                    _=>$"The blue tile {near} takes you home."});
            }
            var aim=Ruins.MinBy(q=>q.Site.Distance(here));
            if(aim!=null)
            {
                Tell(c,$"{aim.Name} lies {Where(aim.Site,here)}.");
                if(aim.Shield)Tell(c,"Red jellyfish guard a mirror shield in the chest. Wait for the sparks to fade.");
            }
            else if(Gates.MinBy(q=>q.At.Distance(here)) is {} g)Tell(c,$"Look for {g.Title} {Where(g.At,here)}.");
            else if(gate==null)Tell(c,"The paths here are open. Look for dry ground on both sides of a border.");
            c.Add(new("when",null,2));ToolAdvice(c,here);Close(c);
        }

        private void ToolAdvice(List<EventCommand> c,Address here)
        {
            var sites=Atlas[0].Plan.Sites;
            var trials=book.Events.Where(e=>e.Map==here.Region.Key && e.RoadGate is {Lane:0})
                .OrderBy(e=>Math.Abs(e.X-here.Point.X)+Math.Abs(e.Y-here.Point.Y)).ToList();
            var t=trials.FirstOrDefault();
            var lockAt=t?.RoadGate;
            var tool=sites?.Keys.FirstOrDefault(k=>lockAt!=null && k.Item==lockAt.Tool && k.Family==lockAt.Family);
            var lead=tool==null?Roads.MinBy(r=>r.At.Distance(here)):Roads.FirstOrDefault(r=>r.RoadKey==tool.Key);
            if(lockAt!=null)
            {
                string where=Where(new(here.Region,new(t.X,t.Y)),here);
                string how=lockAt.Family>0?EnchantedRoad.Hint(lockAt.Family):lockAt.Tool switch {
                    ItemId.Hammer=>lockAt.Geographic?"Smash the boulders with the Hammer":"Hammer the stakes down",
                    ItemId.Hookshot=>"Aim the Hookshot across the gap at the post",
                    _=>"Use the Lamp at both torches"};
                Tell(c,$"At the crossing {where}. {how}.");
            }
            if(lead!=null)
            {
                Tell(c,$"Search the chest {Where(lead.At,here)}.");
                Tell(c,lead.Detail);
            }
            else if(tool!=null && sites.RoadRewards.TryGetValue(tool.Item,out int index) && index>0 && index<=Gates.Count)
            {
                var keeper=Gates[index-1];
                Tell(c,$"Seek the {tool.Label} in {keeper.Title} {Where(keeper.At,here)}.");
            }
            else if(lockAt==null)
            {
                if(Gates.FirstOrDefault() is {} g)Tell(c,$"The first guardian waits at {g.Title} {Where(g.At,here)}.");
                else Tell(c,"Walk across dry edges where the ground on both sides meets. Roads are the surest route.");
            }
        }

        // One journal entry for each objective, regardless of which villager
        // or stone repeated it. Use the actual completion switch. Only the
        // branch the player reached can reveal the next lead.
        private void RememberStep(List<EventCommand> c,Address here,Local speaker,string title,string body,int flag,int stage=2,string source=null)
        {
            string origin=source??(speaker==null?"Reading stone in "+Places[here.Region]:Meeting(speaker));
            // Town errands use event IDs as threads. Legend switches get
            // their own range and cannot overwrite a host's existing job.
            c.Add(new("journal",title+"\n"+origin+"\n"+body,stage,900000+flag,flag,(int)ItemId.None));
        }

        private void QuestTale(List<EventCommand> c,Address here,Local speaker)
        {
            bool atSource=Caller==null?here.Region==Hearth && speaker==null:speaker==Caller;
            If(c,Blessing);Tell(c,Myth.Ending);Tell(c,"Read any lit stone to restore your health and magic.");Leave(c);Close(c);
            If(c,FirstWord,false);
            Tell(c,Myth.Origin);
            if(!atSource)
            {
                string request="Ask "+FindLocal(Caller,here)+" about the prophecy.";
                Tell(c,request);
                RememberStep(c,here,speaker,Myth.Title,request,FirstWord,1);
                Leave(c);
            }
            else
            {
                Tell(c,Myth.Verse);
                Tell(c,"The old stones can heal us. Help me wake them.");
                c.Add(EventCommand.SetSwitch(FirstWord,true));
            }
            Close(c);
            if(Archivist!=null)
            {
                If(c,Answer,false);
                if(speaker!=Archivist)
                {
                    string message="Find "+FindLocal(Archivist,here)+". Ask about the realm quest.";
                    Tell(c,message);
                    RememberStep(c,here,speaker,"The last page",message,Answer);
                    Leave(c);
                }
                else
                {
                    Tell(c,$"{Caller.Name} sent you? I kept the last page all these years.");
                    Tell(c,Myth.Verse);
                    c.Add(EventCommand.SetSwitch(Answer,true));
                }
                Close(c);
            }
            for(int index=0;index<Math.Max(Ruins.Count,Hunts.Count);index++)
            {
                if(index<Hunts.Count)
                {
                    var q=Hunts[index];
                    If(c,q.Collected,false);
                    Tell(c,q.Name.StartsWith("Mage ")?$"The ghost of {q.Name} holds the {q.Prize}.":$"{q.Name} carries the {q.Prize}.");
                    Tell(c,$"Go {Where(q.Site,here)}. Watch for {q.Band}. Defeat their leader.");
                    RememberStep(c,here,speaker,q.Prize,$"Find {q.Name} and {q.Band}. Go {Where(q.Site,here)}. Defeat the leader and take the {q.Prize}.",q.Collected);
                    Leave(c);Close(c);
                }
                if(index<Ruins.Count)
                {
                    var site=Ruins[index];
                    If(c,site.Found,false);
                    Tell(c,$"Seek the carving inside {site.Name}. Search the rooms beyond the entrance.");
                    Tell(c,"Go "+Where(site.Site,here)+".");
                    if(site.Shield)Tell(c,"Red jellies guard a mirror shield in the same chamber.");
                    RememberStep(c,here,speaker,site.Name,"Find the carving inside "+site.Name+". Go "+Where(site.Site,here)+"."+
                        (site.Shield?" Red jellies guard a mirror shield.":""),site.Found);
                    Leave(c);Close(c);
                }
            }
            if(!atSource)
            {
                string final="Bring the news to "+FindLocal(Caller,here)+".";
                Tell(c,final);RememberStep(c,here,speaker,"The awakening",final,Blessing);
                return;
            }
            c.Add(EventCommand.SetSwitch(Blessing,true));
            RememberStep(c,here,speaker,"The awakening",Myth.Ending+" The stones can heal me now.",Blessing,4);
            Tell(c,Myth.Ending);Tell(c,"The stones have awakened! Read one to refill your hearts and magic.");
            c.Add(new("fullheal"));
        }
    }
}
