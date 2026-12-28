using Triforge.Api;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    private sealed partial class TownBoard
    {
        // A memory of the speaker's surroundings, never a destination marker.
        private static string Meeting(Local p)
        {
            string scene=p.Shop?"Shop":p.Actor.Map!=p.At.Region.Key?"House":
                p.Person.Role=="Wayfarer"?"Roadside":"Village lane";
            var d=p.At.Region;
            var zone=Address.Compass(p.At.Point.X-d.Map.Width/2,p.At.Point.Y-d.Map.Height/2);
            string land=d.Land.StartsWith("the ")?d.Land[4..]:d.Land;
            return scene+" · "+(zone=="here"?"central":zone)+" "+land+(d.Night?" · Dark World":"");
        }

        // The speaker's compass direction is useful. Drop the second bearing
        // that singles out a corner of another map. Do not add unseen facts.
        private static string Hint(Address there,Local speaker)
        {
            var here=speaker.At;
            if(here.Region==there.Region)
            {
                var side=Address.Compass(there.Point.X-here.Point.X,there.Point.Y-here.Point.Y);
                return side=="here"?"near where we spoke":side+" of where we spoke";
            }
            string way=Address.Compass(there.Region.Origin.X-here.Region.Origin.X,there.Region.Origin.Y-here.Region.Origin.Y);
            string realm=there.Region.Night==here.Region.Night?"":there.Region.Night?"across the mirror, ":"back in the Light World, ";
            return realm+(way=="here"?"":"somewhere "+way+", ")+"in "+there.Region.Land;
        }

        private static void Ink(List<EventCommand> c,Local p,string title,string memory,int stage=0,int thread=0,int flag=0,ItemId item=ItemId.None)=>
            c.Add(new("journal",title+"\n"+Meeting(p)+"\n"+memory,stage,thread,flag,(int)item));

        private static void NoteSite(List<EventCommand> c,Local p,Lead l)
        {
            string place=Hint(l.At,p);
            string head=l.Item==ItemId.IceRod?"The frozen flame":l.Treasure!=null?l.Treasure+" cache":l.What switch {
                "a cave"=>"Under the hillside","a chest"=>"The wardens' cache",_=>"Behind stone doors"};
            string line=l.Item==ItemId.IceRod?
                $"{p.Name} told me about a cave {place}. An Ice Rod, if the story holds. I keep thinking about how cold it must be in there.":
                l.What=="a chest"?$"I heard of a chest {place}. {p.Name} said, \"{l.Detail}\"":
                $"{p.Name} spoke of {l.What} {place}. {l.Detail}";
            int topic=l.At.Region.Map.Id;
            Ink(c,p,head,line,thread:topic, item:l.Item);
        }

        private static string JobTitle(Errand j)=>j.Tale switch {
            0=>"A place at supper",1=>"The borrowed ladder",2=>"A letter without ink",
            3=>"A ring in the bread",4=>"The wedding tune",5=>"Borrowed time",
            _=>j.Client.At.Region.Night?"A light for the night":"A taste of home"};

        private static void NoteJob(List<EventCommand> c,Errand j,int stage)
        {
            var p=j.Client;
            string name=p.Name,other=j.Contact?.Name;
            bool night=p.At.Region.Night;
            string request=j.Tale switch {
                0=>$"{name} said something cruel to {other}. What a hard thing to ask. Is there still a place at supper?",
                1=>$"{name} lent {other} a ladder last spring. I wonder why it never came back.",
                2=>$"{name} has a letter for {other}. No ink, only the smell of smoke. What does it mean?",
                3=>$"{name} found a silver ring baked into a loaf. Perhaps {other} knows whose finger it fits.",
                4=>$"{name} needs the song they played when the river froze. Maybe {other} remembers it.",
                5=>$"{name}'s clock runs backward. I wonder what {other} makes of that.",
                _=>night?$"{name}'s little boy is afraid of the dark. A mooncap might give him enough light to sleep.":
                    $"{name}'s sister can't taste a thing. A milk cap in the soup might help."};
            string memory;
            if(stage==1)memory=request+$"\n{name} offered {j.Fee} rupees. I haven't said yes.";
            else if(stage==2)
            {
                string hint=other!=null?$"I gave my word I'd ask {other}. I heard they were {Hint(j.Contact.At,p)}.":
                    $"I promised to look. Red cap, pale stem. {name} gestured {j.Direction}.";
                memory=request+"\n"+hint+$" I was offered {j.Fee} rupees.";
            }
            else if(stage==3)memory=other==null?$"I wrapped the {(night?"mooncap":"milk cap")} in a leaf. I hope it helps.":
                $"I found {other} ({Meeting(j.Contact)}). I ought to remember the exact words. \"{j.Response}\"";
            else memory=$"I kept my word. {name} paid me {j.Fee} rupees.\n\"{j.Return}\"";
            Ink(c,p,JobTitle(j),memory,stage,p.Actor.Id,j.Paid);
        }
    }
}
