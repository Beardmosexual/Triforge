using Avalonia;
using Triforge.Api;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    private sealed partial class TownBoard
    {
        private static string TradeVoice(Local p)=>p.Person.Traits[0] switch {
            "Warm" or "Generous" or "Tender"=>"Have my chair. It knows how to listen.",
            "Curious" or "Studious"=>"Don't mind the ink. I keep track of who comes back.",
            "Proud" or "Bold"=>"The last one through here had a bigger sword. Less sense, too.",
            "Careful" or "Watchful"=>"I've counted the doors. You watch the windows.",
            "Wry" or "Playful"=>"You look expensive to mend.",
            "Hushed" or "Shy"=>"Keep it down. Even the floorboards gossip.",
            "Restless" or "Practical"=>"Boots still on? Good. I've got a lead.",
            "Solemn" or "Superstitious"=>"Don't whistle after dark. Something knows the tune.",
            "Diligent" or "Frugal"=>"I've got a minute. Two if you make them interesting.",
            "Whimsical"=>"I asked the kettle who was coming. It just whistled.",
            "Nostalgic"=>"You walk like my brother. Same squeak in the left boot.",
            "Dreamy" or "Wistful"=>"I know your face. You were older in the dream.",
            "Artistic" or "Observant"=>"You favor your sword arm. I notice things.",
            "Gourmand" or "Cheerful"=>"I hope you like onions. The whole street does now.",
            "Gentle" or "Patient"=>"Sit a moment. The road can wait its turn.",
            _=>"The kettle's on. So is the argument next door."};

        private static string AfterVictory(Local p,string name)=>p.Person.Traits[0] switch {
            "Warm" or "Tender" or "Generous"=>$"Since {name} fell, we set a place for you every night.",
            "Studious" or "Curious" or "Observant"=>$"I felt {name} fall. Every compass turned your way.",
            "Wry" or "Playful" or "Frugal"=>$"I bet against you at {name}. Cost me a good hat.",
            "Shy" or "Gentle" or "Wistful"=>$"After {name}, the birds came back. I'd forgotten how loud they are.",
            "Superstitious" or "Hushed" or "Solemn"=>$"The bells at {name} finally stopped. No ropes on those bells.",
            _=>$"Word of {name} got here before you did. The story gets better every mile."};

        private static string Witness(Local p)=>p.Person.Traits[0] switch {
            "Practical" or "Diligent" or "Studious"=>"I mended a surveyor's torn coat. She drew me the way on the lining.",
            "Proud" or "Bold" or "Restless"=>"I've been as far as the door.",
            "Curious" or "Observant" or "Watchful"=>"Followed a set of tracks out there.",
            "Dreamy" or "Superstitious" or "Hushed"=>"My brother talks in his sleep. Last week he gave directions. Yesterday I followed them.",
            "Frugal" or "Wry" or "Playful"=>"I let the ferryman keep his boots. Asked for directions instead.",
            _=>p.At.Region.Night?"A voice in the well told me.":"A peddler came through yesterday."};

        private static string AddressOf(Local target,Local speaker)
        {
            if(target.Person.Home==speaker.Person.Home && target.Person.Home!=0 && target.At.Distance(speaker.At)<=3)
                return target.Actor.Map==target.At.Region.Key?"outside my door":"inside this house";
            return (target.Shop?"in the shop ":target.Actor.Map==target.At.Region.Key?"on the road ":"in the house ")+target.At.From(speaker.At);
        }

        private void Gossip(List<EventCommand> c,Local p)
        {
            var others=People.Where(q=>q!=p && q.Actor.RescuedFrom==0 && !oldPeople.Contains(q.Actor.Id) && !Returning.Contains(q.Actor.Id))
                .OrderBy(q=>q.At.Distance(p.At)).ThenBy(q=>q.Actor.Id).ToArray();
            var trader=others.FirstOrDefault(q=>Shops.ContainsKey(q.Actor.Id) && !p.Shop && p.Actor.Id%3!=0);
            if(trader!=null)
            {
                if(ClosedStores.TryGetValue(trader.Actor.Id,out var market))
                {
                    If(c,market.Story.Flag,false);
                    Tell(c,$"{trader.Name} had to close the shop. We need help in {Places[market.Town]}.");
                    Directions(c,market.Story,p.At,p);Leave(c);Close(c);
                }
                var deal=Shops[trader.Actor.Id];
                c.Add(new("if",null,3,(int)deal.Item));c.Add(new("else"));
                Tell(c,$"{trader.Name} has a {deal.Name} for 200 rupees. Ask {AddressOf(trader,p)}.");
                Ink(c,p,"Word of the "+deal.Name,$"{p.Name} thinks I can buy the {deal.Name} from {trader.Name} for 200 rupees. I heard the shop is {Hint(trader.At,p)}.",item:deal.Item);
                Leave(c);Close(c);
            }
            var work=others.FirstOrDefault(q=>Jobs.ContainsKey(q.Actor.Id) && (p.Shop || p.Actor.Id%3!=1));
            if(work!=null)
            {
                var j=Jobs[work.Actor.Id];
                If(c,j.Paid,false);
                If(c,j.Carried);
                Tell(c,$"{work.Name} is still waiting {AddressOf(work,p)}. Go get your {j.Fee} rupees.");
                c.Add(new("else"));
                Tell(c,$"{work.Name} needs a hand {AddressOf(work,p)}. The job pays {j.Fee} rupees.");
                Ink(c,p,"A favor for "+work.Name,$"{p.Name} said {work.Name} could use a hand. I remember hearing {Hint(work.At,p)}. A chance to earn {j.Fee} rupees.",flag:j.Accepted);
                Close(c);
                Leave(c);Close(c);
            }
            if(others.FirstOrDefault() is {} friend)
            {
                Tell(c,$"You'll find {friend.Name} {AddressOf(friend,p)}.");
                string anecdote=(p.Actor.Id%5) switch {
                    0=>$"{friend.Name} knows every shortcut. Ask how we got lost on our own street.",
                    1=>$"I owe {friend.Name} a pie. If anyone asks, it's still cooling.",
                    2=>$"{friend.Name} and I share a birthday. Only one of us admits the year.",
                    3=>$"We used to dare each other to cross the mirror. {friend.Name} always went first.",
                    _=>$"{friend.Name} taught me to read by changing the prices on the signs."};
                Tell(c,anecdote);
                Ink(c,p,"Someone named "+friend.Name,$"I might meet {friend.Name} {Hint(friend.At,p)}. I liked what {p.Name} said. \"{anecdote}\"");
            }
            else Tell(c,p.Person.Quirk);
        }

        private static string GateWhisper(Local p,GateStory g)=>((g.Order+p.Actor.Id)%8) switch {
            0=>$"My brother hauled salt to {g.Title}. His mule came home alone.",
            1=>$"The guards at {g.Title} take no wages. No meals either.",
            2=>$"Even the crows go quiet over {g.Title}.",
            3=>$"Last night every dog in town faced {g.Title} and howled.",
            4=>$"The last map of {g.Title} was drawn from a prison cell.",
            5=>$"They sent a tax man to {g.Title}. For once I'm rooting for the monster.",
            6=>$"The lamps at {g.Title} burn blue now. I sell them yellow oil.",
            _=>$"I know where the next guardian sleeps. {g.Title}."};

        private void RoadNews(List<EventCommand> c,Local p)
        {
            // An outdoor tool stays in the rumour pool until the player
            // owns it. Enchanted gear has no ordinary inventory flag.
            foreach(var l in Roads.Where(l=>l.Item!=ItemId.None))
            {
                c.Add(new("if",null,3,(int)l.Item));c.Add(new("else"));
                Tell(c,$"The road crew left a chest {l.At.From(p.At)}.");
                Tell(c,l.Detail);NoteSite(c,p,l);Leave(c);Close(c);
            }
            var magic=Roads.Where(l=>l.Item==ItemId.None).OrderBy(l=>l.At.Distance(p.At)).ToList();
            if(magic.Count==0){Tell(c,"You've got the road crew's whole kit. If they offer you a job, ask for double.");return;}
            foreach(var l in magic.Take(2))
            {
                Tell(c,$"The old road wardens kept a chest {l.At.From(p.At)}.");
                Tell(c,l.Detail);
                NoteSite(c,p,l);
            }
        }

        private bool KnowsRoute(Local p)=>Guides.Contains(p.Actor.Id) || Gates.Count>0 && p.At.Region==Hearth;

        private void News(List<EventCommand> c,Local p)
        {
            if(KnowsRoute(p) && Gates.Count>0)
            {
                foreach(var gate in Gates)
                {
                    If(c,gate.Flag,false);
                    Tell(c,GateWhisper(p,gate));
                    Tell(c,$"The next guardian holds {gate.Title}. Head {gate.At.From(p.At)}.");
                    if(gate.Prize!=null)Tell(c,$"Last I heard, they kept the {gate.Prize} in a purple chest there.");
                    Ink(c,p,gate.Title,$"{p.Name} spoke of {gate.Title}, {Hint(gate.At,p)}. "+(gate.Prize!=null?
                        $"If the tale is true, the {gate.Prize} is somewhere inside.":"I don't think the guardian there sleeps."),thread:gate.Flag,flag:gate.Flag);
                    Leave(c);Close(c);
                }
                Tell(c,"No more bells from the towers. I can hear my own clock again.");
                return;
            }
            var near=Leads.OrderBy(l=>l.At.Distance(p.At)).ToList();
            if(near.Count==0 && Gates.Count>0)
            {
                var g=Gates.MinBy(g=>g.At.Distance(p.At));
                If(c,g.Flag);Tell(c,AfterVictory(p,g.Title));c.Add(new("else"));
                Tell(c,$"The road to {g.Title} lies {g.At.From(p.At)}. Its guardian is still alive.");
                Ink(c,p,g.Title,$"I heard from {p.Name} that the guardian of {g.Title} still lives. The road lies {Hint(g.At,p)}.",thread:g.Flag,flag:g.Flag);
                Close(c);return;
            }
            if(near.Count==0){Gossip(c,p);return;}
            // Keep good rumours moving. A local witness and a trader can
            // point to the same real chest from opposite sides of the world.
            var useful=near.Where(l=>l.Item!=ItemId.None || l.What=="a chest").ToList();
            var lead=IceWitness==p.Actor.Id?near.First(t=>t.Item==ItemId.IceRod):useful.Count>0 && (p.Actor.Id%3!=0 || Guides.Contains(p.Actor.Id))?
                useful[p.Actor.Id%Math.Min(3,useful.Count)]:near[p.Actor.Id%Math.Min(3,near.Count)];
            if(lead.Item!=ItemId.None)
            {
                c.Add(new("if",null,3,(int)lead.Item));
                Tell(c,lead.Item==ItemId.IceRod?"So the ice story was true. Would you mind pointing that away from my toes?":
                    $"You found the {EventCommands.Spaced(lead.Item.ToString())}! I owe somebody an apology.");
                Leave(c);Close(c);
            }
            Tell(c,$"There's {lead.What} {lead.At.From(p.At)}.");
            if(lead.Item==ItemId.IceRod)
            {
                Tell(c,p.Person.Traits[0] switch {
                    "Wry" or "Frugal" or "Playful"=>"Lost a tooth on a frozen peach there. In July.",
                    "Restless" or "Proud" or "Bold"=>"I went in with a torch. I came out with an icicle.",
                    "Curious" or "Studious"=>"The wind comes out white. It snows on just one side of the trees.",
                    "Warm" or "Generous" or "Tender"=>"I used to keep cream by the mouth. Cold all summer.",
                    _=>p.At.Region.Night?"I heard ice cracking in my mirror. Someone found a way to freeze a reflection.":"My cousin took a torch inside. The flame froze."});
                Tell(c,"They say there's an Ice Rod in a chest inside.");
            }
            else Tell(c,lead.Detail);
            NoteSite(c,p,lead);
        }

        private void WriteLines(Local p)
        {
            var e=p.Actor;var c=e.Pages[0].Commands;
            // Preserve the rescue trigger and the actual counterpart's name
            // from the first meeting. These are the generator's own new NPCs.
            int first=c.FindIndex(a=>a.Op=="selfswitch" && a.Arg(0)==0);
            if(first<0)return;
            var greeting=c.Take(first+2).ToList();
            c.Clear();
            if(Contacts.TryGetValue(e.Id,out var parcel))
            {
                If(c,parcel.Accepted);If(c,parcel.Carried,false);
                Tell(c,parcel.Response);
                c.Add(EventCommand.SetSwitch(parcel.Carried,true));
                Tell(c,$"Take the reply to {parcel.Client.Name} {AddressOf(parcel.Client,p)}.");
                NoteJob(c,parcel,3);
                Leave(c);Close(c);Close(c);
            }
            VillageNews(c,p);
            var nearest=Gates.MinBy(g=>g.At.Distance(p.At));
            var job=Jobs.GetValueOrDefault(e.Id);
            var special=Shops.GetValueOrDefault(e.Id);
            if(job!=null)
            {
                If(c,job.Carried);HandIn(c,job);Close(c);
                If(c,job.Paid);Tell(c,job.After);c.Add(new("else"));
            }
            if(nearest!=null)
            {
                If(c,nearest.Flag);Tell(c,AfterVictory(p,nearest.Title));c.Add(new("else"));
            }
            // The first lines establish a motive. On return visits the player
            // can get directly to an offer or a lead.
            int start=greeting.FindIndex(a=>a.Op=="else");
            if(start>=0)
            {
                int end=greeting.FindIndex(start+1,a=>a.Op!="text" || !a.T.StartsWith(p.Name+" - "));
                if(end<0)end=start+2;
                if(end>start+1)
                {
                    greeting.RemoveRange(start+1,end-start-1);
                    var intro=new List<EventCommand>();
                    Tell(intro,p.Name+" - "+(Guides.Contains(e.Id)?Witness(p):TradeVoice(p)));
                    greeting.InsertRange(start+1,intro);
                }
            }
            c.AddRange(greeting);
            if(nearest!=null)Close(c);
            if(job!=null)Close(c);
            string action=job!=null?"About work":special!=null?"Special stock":p.Actor.RescuedFrom>0?"How are you?":"Local gossip";
            if(action=="Local gossip" && Guides.Contains(e.Id) && Roads.Count>0)action="Road trouble";
            string lead=KnowsRoute(p) && Gates.Count>0?"Next guardian":Leads.Count>0?"Any leads?":"Local news";
            if(action=="Local gossip" && (Leads.Count==0 && Gates.Count==0 ||
                !People.Any(q=>q!=p && q.Actor.RescuedFrom==0 && !oldPeople.Contains(q.Actor.Id))))action="Take a rest";
            string ask=Atlas==null?lead:"Ask around";
            c.Add(new("choices",$"\n{ask}\n{action}\nGoodbye"));
            c.Add(new("when",null,0));
            if(Atlas!=null)
            {
                c.Add(new("choices",$"\n{lead}\nLocal tales\nRealm quest"));
                c.Add(new("when",null,0));
            }
            if(KnowsRoute(p) && Gates.Count>0 || action=="Local gossip")
            {
                c.Add(new("selfswitch",null,1,1));
                News(c,p);
            }
            else
            {
                c.Add(new("if",null,2,1,1));c.Add(new("selfswitch",null,1,0));Gossip(c,p);
                c.Add(new("else"));c.Add(new("selfswitch",null,1,1));News(c,p);Close(c);
            }
            if(Atlas!=null)
            {
                c.Add(new("when",null,1));LocalTale(c,p.At,p);
                c.Add(new("when",null,2));QuestTale(c,p.At,p);Close(c);
            }
            c.Add(new("when",null,1));
            if(job!=null)TaskTalk(c,job);
            else if(special!=null){ShopStatus(c,p);Trade(c,special,p);}
            else if(action=="Road trouble")RoadNews(c,p);
            else if(e.RescuedFrom>0)
            {
                Tell(c,"I still sleep with the door open. Stay for supper. It's the least I can do.");
                c.Add(new("fullheal"));
            }
            else if(action=="Take a rest")
            {
                Tell(c,p.Person.Quirk);
                Confirm(c,"Rest a while?","Rest",()=>{c.Add(new("fullheal"));Tell(c,"Better? Keep the blanket.");});
            }
            else Gossip(c,p);
            c.Add(new("when",null,2));Close(c);
        }
    }
}
