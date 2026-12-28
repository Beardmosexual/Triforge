using Avalonia;
using Triforge.Api;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    // Accepted, carried and settled are independent saved switches. A quest
    // mushroom must never replace a player's powder in the shared item slot.
    private sealed record Errand(Local Client,Local Contact,int Accepted,int Carried,int Paid,
        int Fee,string Offer,string Reminder,string Response,string Return,string After,int Tale=-1,string Direction="");
    private sealed partial class TownBoard
    {
        private void PlanJobs(Local[] cast,bool fresh)
        {
            var flags=new QuestFlags(book);
            var picked=new HashSet<bool>();
            var order=Enumerable.Range(0,6).ToArray();
            var stories=new Random(Atlas==null?fields[0].Map.Id:WorldSeed);
            stories.Shuffle(order);
            int deliveries=0;
            foreach(var group in cast.Where(p=>p.Actor.RescuedFrom==0 && p.Person.Home>0).GroupBy(p=>p.At.Region))
            {
                var a=group.Key;
                var locals=group.Where(p=>!p.Shop && !Contacts.ContainsKey(p.Actor.Id)).OrderByDescending(p=>p.Actor.Map==a.Key).ThenBy(p=>p.Actor.Id).ToList();
                if(locals.Count==0 || book.Switches.Count>GameState.First-128)continue;
                var client=locals[0];
                int Flag(string what)=>flags.New(client.Name+" · "+what);
                if(fresh && !picked.Contains(a.Night))
                {
                    int trip=Math.Clamp(Math.Min(a.Map.Width,a.Map.Height)/2,12,36);
                    var at=OpenGround(a).Where(q=>Math.Abs(client.At.Point.X-q.X)+Math.Abs(client.At.Point.Y-q.Y)>=trip)
                        .OrderBy(q=>Math.Abs(Math.Abs(client.At.Point.X-q.X)+Math.Abs(client.At.Point.Y-q.Y)-trip-6))
                        .FirstOrDefault();
                    if(at!=default)
                    {
                        picked.Add(a.Night);
                        string mushroom=a.Night?"mooncap":"milk cap";
                        string direction=new Address(a,at).From(client.At);
                        string hint=$"Look {direction}. Red cap, pale stem. Pick it with A.";
                        string offer=a.Night?"My son is afraid of the dark. In this town. A mooncap will light his room.":
                            "My sister lost her sense of taste. A milk cap might wake it up. My cooking hasn't.";
                        var job=new Errand(client,null,Flag("Mushroom requested"),Flag("Mushroom picked"),Flag("Mushroom delivered"),
                            200,offer,hint,"",a.Night?"Look at that glow. Now I can read to him.":"She tasted the soup! She said it needs salt.",
                            a.Night?"He reads under the covers now. I pretend I can't see the glow.":"She cooks now. Apparently that was the cure all along.",
                            Direction:direction.Replace(" of here",""));
                        Jobs[client.Actor.Id]=job;
                        var ev=new ScriptEvent{Id=book.NewEventId(),Map=a.Key,Name=client.Name+" · "+mushroom,X=at.X,Y=at.Y};
                        EventPage Hidden(int flag)=>new(){Priority=EventPriority.Below,Trigger=EventTrigger.Call,Switch1=flag};
                        var live=new EventPage{Switch1=job.Accepted,Sprite=(int)SpriteId.Mushroom,GameBehavior=false,
                            Stepping=false,FixedFacing=true,Through=true,Trigger=EventTrigger.Action,Priority=EventPriority.Below};
                        Tell(live.Commands,$"You wrap the {mushroom} in a leaf for {client.Name}.");
                        live.Commands.Add(EventCommand.SetSwitch(job.Carried,true));
                        NoteJob(live.Commands,job,3);
                        ev.Pages.Clear();ev.Pages.AddRange([Hidden(0),live,Hidden(job.Carried),Hidden(job.Paid)]);
                        book.Events.Add(ev);
                        locals.RemoveAt(0);
                    }
                }
                if(locals.Count==0 || deliveries>=6)continue;
                client=locals[0];
                var contact=cast.Where(p=>p.Actor.RescuedFrom==0 && p.At.Region.Night==a.Night && p.Person.Home>0 &&
                    p.At.Distance(client.At)>=24 && !Contacts.ContainsKey(p.Actor.Id) && p.Person.Home!=client.Person.Home &&
                    p.Actor.Map==EventBook.MapKey(true,p.Person.Home) && !Jobs.ContainsKey(p.Actor.Id))
                    .OrderBy(p=>p.At.Region==a?1:0).ThenBy(p=>p.At.Distance(client.At)).ThenBy(p=>p.Actor.Id).FirstOrDefault();
                if(contact==null)continue;
                string n=contact.Name,who=client.Name;
                string house=contact.Shop?"shop":"house";
                string visit=$"Find {n} in the {house} {contact.At.From(client.At)}. Bring me the answer.";
                (string task,string reply,string back,string later)=order[deliveries] switch {
                    0=>($"Ask {n} if there's still a place for me at supper. I sold our mother's table. Didn't think to ask.",
                        $"Tell {who} to bring a board and two crates. I've still got the tablecloth.",
                        "I'll bring the good board. Nobody wants splinters in their elbows.","The cloth hung all the way to the floor. For a minute it looked like our old table."),
                    1=>($"I lent {n} a ladder last spring. Will you ask for it back?",
                        $"Tell {who} a wren built a nest on the top rung. Two eggs. I won't move it.",
                        "Two eggs? Fair enough. I'll borrow a rope.","Three chicks now. I sent them a rent bill."),
                    2=>($"A letter came for {n}. No ink. Just the smell of smoke. Ask what it means.",
                        $"I sent that. Last time the kiln blew, I couldn't make myself strike a match for months. Tell {who} the blue cups came out whole.",
                        "She fired the blue ones? I packed that clay away after the accident. I'll fetch the cart.","She gave me the first blue cup. I use the cracked one for buttons now."),
                    3=>($"I found a silver ring in a loaf. Ask {n} if it belongs to anyone.",
                        $"I wondered why my finger felt so light. Tell {who} I owe them a tooth.",
                        "A tooth! I only chipped it. Here's your fee.","The new loaves come with a warning."),
                    4=>($"Ask {n} which tune we played the night the river froze. It's for a wedding.",
                        $"Tell {who} it was the ferry song. We played it slow so nobody fell over.",
                        "The ferry song! I'll need a second fiddle.","We played it slow. They fell over anyway."),
                    _=>($"Ask {n} why the clock runs backward. My rent was due tomorrow.",
                        $"Tell {who} to turn the dial around. They bought the back half of a clock.",
                        "So it's Tuesday. This is terrible news.","I sold the clock. It paid the rent.")};
                var letter=new Errand(client,contact,Flag("Message sent"),Flag("Reply carried"),Flag("Reply delivered"),
                    75+25*(deliveries%3),task,visit,reply,back,later,order[deliveries]);
                Jobs[client.Actor.Id]=letter;Contacts[contact.Actor.Id]=letter;deliveries++;
            }
        }

        private static void If(List<EventCommand> c,int flag,bool on=true)=>c.Add(new("if",null,0,flag,on?1:0));
        private static void Close(List<EventCommand> c)=>c.Add(new("end"));
        private static void Leave(List<EventCommand> c)=>c.Add(new("exit"));
        private static void Confirm(List<EventCommand> c,string ask,string yes,Action accept)
        {
            c.Add(new("choices",ask+"\n"+yes+"\nPass"));
            c.Add(new("when",null,0));accept();
            c.Add(new("when",null,1));Close(c);
        }
        private static void HandIn(List<EventCommand> c,Errand j)
        {
            c.Add(new("if",null,4,1000-j.Fee));
            Tell(c,"Your purse is too full. Spend some. I owe you every last rupee.");
            Leave(c);Close(c);
            Tell(c,j.Return);
            c.Add(new("rupees",null,j.Fee));
            c.Add(EventCommand.SetSwitch(j.Paid,true));
            c.Add(EventCommand.SetSwitch(j.Carried,false));
            c.Add(EventCommand.SetSwitch(j.Accepted,false));
            NoteJob(c,j,4);
            Tell(c,$"You earned {j.Fee} rupees.");Leave(c);
        }
        private static void TaskTalk(List<EventCommand> c,Errand j)
        {
            If(c,j.Paid);Tell(c,j.After);c.Add(new("fullheal"));Leave(c);Close(c);
            If(c,j.Accepted);Tell(c,j.Reminder);NoteJob(c,j,2);Leave(c);Close(c);
            Tell(c,j.Offer);
            Tell(c,$"I'll pay {j.Fee} rupees when you get back.");
            NoteJob(c,j,1);
            Confirm(c,"Take the job?","Yes",()=>{c.Add(EventCommand.SetSwitch(j.Accepted,true));Tell(c,j.Reminder);NoteJob(c,j,2);});
        }

        private static void Trade(List<EventCommand> c,Stock stock,Local seller)
        {
            c.Add(new("if",null,3,(int)stock.Item));
            Tell(c,"You've got one already. I'm trying to earn a living, not a reputation.");
            Leave(c);Close(c);
            Tell(c,stock.Name+". "+stock.Pitch);
            Tell(c,"It's yours for 200 rupees.");
            Ink(c,seller,stock.Name+" for sale",$"{seller.Name} offered me the {stock.Name} for 200 rupees. I should count my purse before I go back.",item:stock.Item);
            Confirm(c,"Buy for 200?","Buy",()=>
            {
                c.Add(new("if",null,4,200));
                c.Add(EventCommand.Give(stock.Gift));
                // A failed or interrupted item animation must not cost money.
                c.Add(new("if",null,3,(int)stock.Item));
                c.Add(new("rupees",null,-200));
                Tell(c,"Two hundred even. I'll get the next round.");
                c.Add(new("else"));Tell(c,"That didn't take. Keep your money.");Close(c);
                c.Add(new("else"));Tell(c,"Come back with 200. I can wait.");Close(c);
            });
        }
    }
}
