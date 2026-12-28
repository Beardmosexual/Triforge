using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;

namespace Triforge.Modding;

internal sealed partial class FieldTerrain
{
    private enum Help { Letter, Mushroom, Mooncap, Rescue, Water, Recipe, Song }
    private sealed record LocalPerson(ScriptEvent Actor,BookMap Home,RegionAddress Address,string Place,int Paid,bool Mushroom)
    {
        internal string Name=>Speaker(Actor).Name;
        internal bool Merchant=>Actor.Villager.Role=="Shopkeeper";
        internal string ShopKey=>$"Town.Friend.{Actor.Id}.{Actor.Map}";
    }
    private enum Reach { Friend, Counter, Neighbor }
    private sealed record TownContact(LocalPerson Source,LocalPerson Listener,Reach Role);
    private sealed record News(TownContact Pair,Help Kind,string Id)
    {
        internal LocalPerson Source=>Pair.Source;
        internal LocalPerson Listener=>Pair.Listener;
        internal string Shared=>"Town.Spread."+Id;
        internal string Key=>$"Town.Word.{Listener.Actor.Id}.{Id}";
        internal int Status=>Game.Scripts.SavedValues.Get(Key,0);
    }

    private static readonly Dictionary<ScriptEvent,LocalPerson> Residents=new();
    private static readonly Dictionary<ScriptEvent,List<TownContact>> Contacts=new();
    private static void ClearNeighborhood()
    {
        Residents.Clear();Contacts.Clear();ShopRooms.Clear();ShopBook=null;
    }

    private static void PlanNeighborhood(List<(ScriptEvent Actor,BookMap Home)> people,
        Dictionary<int,RegionAddress> grid,HashSet<(int From,int To)> roads,EventBook book)
    {
        ShopBook=book;
        foreach(var (actor,home) in people)
        {
            // Paid switches also work for finished jobs from older projects.
            // Ignore campaign journal stages, offers and carried replies.
            int paid=0;bool mushroom=false;
            foreach(var c in actor.Pages.SelectMany(p=>p.Commands))
            {
                if(c.Op!="journal" || c.Arg(0)!=4 || c.Arg(1)!=actor.Id || c.Arg(2)<=0)continue;
                string title=book.SwitchName(c.Arg(2));
                mushroom=title.EndsWith(" · Mushroom delivered",StringComparison.Ordinal);
                if(mushroom || title.EndsWith(" · Reply delivered",StringComparison.Ordinal)){paid=c.Arg(2);break;}
            }
            var resident=new LocalPerson(actor,home,grid.GetValueOrDefault(home.Id),Meeting(actor,home,grid),paid,mushroom);
            Residents[actor]=resident;Contacts[actor]=new();
            if(resident.Merchant)RegisterShop(resident,book);
        }
        foreach(var source in Residents.Values)
        {
            int Distance(LocalPerson other)
            {
                if(other==source || other.Actor.RescuedFrom>0)return -1;
                int a=source.Home.Id,b=other.Home.Id;
                if(a==b)return 0;
                if(source.Address==null || other.Address==null || source.Address.Group!=other.Address.Group ||
                    Dark(source.Home)!=Dark(other.Home))return -1;
                bool Route(int x,int y)=>roads.Contains((x,y)) && roads.Contains((y,x));
                if(Route(a,b))return 1;
                return roads.Any(e=>e.From==a && grid.TryGetValue(e.To,out var mid) &&
                    mid.Group==source.Address.Group && Route(a,e.To) && Route(e.To,b))?2:-1;
            }
            var nearby=Residents.Values.Select(p=>(Person:p,Distance:Distance(p))).Where(p=>p.Distance>=0)
                .OrderBy(p=>p.Distance).ThenBy(p=>Rank(source.Actor.Id,p.Person.Actor.Id,source.Home.Id,11,19)).ToList();
            var friend=nearby.FirstOrDefault(p=>!p.Person.Merchant).Person;
            var shop=nearby.FirstOrDefault(p=>p.Person.Merchant && ShopRooms.ContainsKey(p.Person.Actor.Villager.Home)).Person;
            var away=nearby.FirstOrDefault(p=>!p.Person.Merchant && p.Person!=friend && p.Distance>0).Person;
            void Connect(LocalPerson to,Reach role)
            {
                if(to==null)return;
                var pair=new TownContact(source,to,role);
                Contacts[to.Actor].Add(pair);
                if(role==Reach.Friend)Contacts[source.Actor].Add(pair);
            }
            Connect(friend,Reach.Friend);
            Connect(shop,Reach.Counter);
            if(friend!=null || shop!=null)Connect(away,Reach.Neighbor);
        }
    }

    private static IEnumerable<News> LocalNews(ScriptEvent actor)
    {
        if(!Contacts.TryGetValue(actor,out var contacts))yield break;
        foreach(var pair in contacts)
        {
            if(pair.Role==Reach.Counter && !ShopOpen(pair.Listener))continue;
            var source=pair.Source;var person=source.Actor;
            string id=person.Id+".";
            if(source.Paid>0 && MapEventRunner.Instance.Switch(source.Paid))
                yield return new(pair,!source.Mushroom?Help.Letter:Dark(source.Home)?Help.Mooncap:Help.Mushroom,id+"job."+source.Paid);
            if(person.RescuedFrom>0 && Game.Scripts.SavedValues.Get("Freed:"+person.RescuedFrom,false))
                yield return new(pair,Help.Rescue,id+"home."+person.RescuedFrom);
            if(!Tales.TryGetValue(person,out var sites))continue;
            foreach(var tale in sites)
            {
                if(Progress(tale.Site.Key)!=Report.Paid || !ToldBy(person,tale))continue;
                var kind=PeekChamber(tale.Site);
                if(kind==Chamber.Treasure)continue;
                yield return new(pair,kind==Chamber.Spring?Help.Water:kind==Chamber.Dealer?Help.Recipe:Help.Song,id+tale.Site.Key);
            }
        }
    }

    private static string NewsLine(News news)
    {
        string who=news.Source.Name;
        string deed=news.Kind switch
        {
            Help.Mushroom=>$"You found that milk cap for {who}!",
            Help.Mooncap=>$"You found a mooncap for {who}! The boy reads by it every night.",
            Help.Rescue=>$"{who} made it home. They say you got them out.",
            Help.Water=>$"{who} says you brought back singing water for the rosemary.",
            Help.Recipe=>$"{who} told me you got Wick to part with his recipe.",
            Help.Song=>$"I heard you found the missing verse for {who}.",
            _=>$"Word is you brought {who} an answer they'd been waiting for."
        };
        if(news.Pair.Role==Reach.Counter)return deed+" Take a fifth off here. Even the special stock.";
        string line=Speaker(news.Listener.Actor).Traits?.FirstOrDefault() switch
        {
            "Shy" or "Hushed" or "Superstitious"=>"Keep it quiet. I've only told two people.",
            "Dreamy" or "Artistic" or "Whimsical"=>"The story grows a verse on every doorstep.",
            "Warm" or "Tender" or "Gentle" or "Generous"=>"That meant more than you know.",
            "Curious" or "Restless" or "Bold"=>"Tell me everything. Start with the dangerous bits.",
            "Wry" or "Frugal" or "Practical"=>"I owe my brother a rupee. I bet you wouldn't.",
            _=>"I heard it twice before breakfast."
        };
        return deed+" "+line;
    }

    private sealed record Parcel(string Title,string Item,string Reason,string Reply,string Thanks);
    private static Parcel Delivery(Help kind)=>kind switch
    {
        Help.Mushroom=>new("Something for the pot","a bundle of thyme","Soup needs thyme. Mine's taking over the garden.",
            "Fresh thyme! I'll save a bowl for both of you.","A bowl for me? I'd better find my spoon."),
        Help.Mooncap=>new("One more chapter","a book of sky tales","I've a book about a boy who steals the moon.",
            "He'll be up all night! Tell them he saved a place for us.","I do all the voices. Even the moon."),
        Help.Rescue=>new("A light in the window","a little lantern","I kept a light in the window all that time.",
            "That light was the first thing I saw coming home.","I'll light another in my window tonight."),
        Help.Water=>new("Room to grow","a clay pot","Those roots need more room.",
            "Look at the little drain holes! Someone knows their herbs.","I knew that pot would find a home."),
        Help.Recipe=>new("Tea for two","a pair of cups","Wick taught me to throw pots. These came out almost round.",
            "Two cups! Tell them the crooked one is mine.","I wanted the crooked one! Oh, all right."),
        Help.Song=>new("An empty page","a sheet of music paper","My memory leaks like a sieve. We should write that song down.",
            "Good thick paper. Tell them I'll write out the harmony too.","The harmony! Now I can sing along."),
        _=>new("A proper reply","a stick of sealing wax","Last time we sent a letter, the goats ate it.",
            "Sealing wax! Now all I need is a goat-proof envelope.","I'll see what the leatherworker can do.")
    };

    private static string WayTo(LocalPerson dest,LocalPerson here)
    {
        string spot=dest.Actor.Map.StartsWith("map:")?"outside":dest.Merchant?"at the shop":"in the house";
        if(dest.Home.Id==here.Home.Id)return spot=="outside"?"outside in town":spot+" nearby";
        var a=here.Address;var b=dest.Address;
        string way=(b.Row<a.Row?"north":b.Row>a.Row?"south":"")+(b.Column<a.Column?"west":b.Column>a.Column?"east":"");
        return spot+" "+way+" of here";
    }

    private const int ThanksFee=20;
    private static List<EventCommand> AddressNews(ScriptEvent actor,News news,int status)
    {
        var lines=new List<EventCommand>();
        var gift=Delivery(news.Kind);
        void Say(string words)=>SayToLink(lines,words);
        void Save(int stage)=>lines.Add(new("villageWord",news.Key,stage));
        void Ask(string prompt){lines.Add(new("choices",prompt));lines.Add(new("when",null,0));}
        void Else()=>lines.Add(new("when",null,1));
        void End()=>lines.Add(new("end"));
        if(status==3)
        {
            Ask("Any word?\nTell them\nLater");
            if(Game.Link.Limits.MaxRupees-Game.Link.Rupees<ThanksFee)Say("Make room for 20 rupees first. I'm good for it.");
            else {Say(gift.Thanks+" Here are your 20 rupees.");Save(4);}
            Else();End();
        }
        else if(status==2)
        {
            Ask("A delivery?\nHand it over\nLater");
            Say($"From {news.Listener.Name}? "+gift.Reply);Save(3);
            Else();End();
        }
        else
        {
            Say(NewsLine(news));
            if(news.Pair.Role==Reach.Friend && !Game.Scripts.SavedValues.Has("Town.Asked."+actor.Id))
            {
                Say($"{gift.Reason} Take {gift.Item} to {news.Source.Name}? I'll pay 20 rupees when you get back.");
                Ask("Can you help?\nI'll do it\nNo thanks");
                Say($"Look for {news.Source.Name} {WayTo(news.Source,news.Listener)}.");Save(2);
                Else();Say("Fair enough. I'll manage.");Save(1);End();
            }
            else Save(1);
        }
        return lines;
    }

    internal static List<EventCommand> VillageTalk(ScriptEvent actor,List<EventCommand> original)
    {
        if(!Residents.TryGetValue(actor,out var person))return GrottoTalk(actor,original);
        int menu=original.FindIndex(TownMenu);
        if(menu<0)return original;
        var data=Game.Scripts.SavedValues;
        bool friendly=person.Merchant && data.Has(person.ShopKey);
        News pending=null,fresh=null;
        foreach(var news in LocalNews(actor))
        {
            int s=news.Status;
            if((s==2 && news.Source==person) || (s==3 && news.Listener==person)){pending=news;break;}
            if(s!=0 || news.Listener!=person || friendly || fresh!=null ||
                news.Pair.Role==Reach.Neighbor && !data.Has(news.Shared))continue;
            fresh=news;
        }
        // An accepted delivery takes precedence over fresh chatter. Never
        // put two unrelated introductions in front of the usual choices.
        var commands=pending==null?GrottoTalk(actor,original):original;
        if(ReferenceEquals(commands,original) && (pending??fresh) is {} story)
        {
            commands=new(original);
            commands.InsertRange(menu,AddressNews(actor,story,story.Status));
        }
        if(friendly)
        {
            if(ReferenceEquals(commands,original))commands=new(original);
            FriendStock(commands);
        }
        return commands;
    }

    internal static void HeardWord(ScriptEvent actor,EventCommand c,List<EventCommand> commands)
    {
        if(actor==null || !Residents.TryGetValue(actor,out var person) ||
            LocalNews(actor).FirstOrDefault(n=>n.Key==c.T) is not {} news)return;
        int next=c.Arg(0),old=news.Status;
        var data=Game.Scripts.SavedValues;
        var gift=Delivery(news.Kind);
        void Note(int stage,string line)=>TravelJournal.NoteGrotto(new("favor/"+news.Key,gift.Title,
            news.Listener.Name,news.Listener.Place,line,stage,0,0));
        if(old==0 && (next is 1 or 2) && news.Listener==person)
        {
            if(news.Pair.Role==Reach.Neighbor && !data.Has(news.Shared))return;
            if(next==2)
            {
                if(news.Pair.Role!=Reach.Friend || data.Has("Town.Asked."+actor.Id))return;
                Note(2,$"I promised {person.Name} I'd take {gift.Item} to {news.Source.Name} ({news.Source.Place}). I should come back for 20 rupees.");
            }
            if(news.Pair.Role==Reach.Friend)data.Set("Town.Asked."+actor.Id,true);
            if(news.Pair.Role==Reach.Counter)
            {
                data.Set(person.ShopKey,true);
                FriendStock(commands);
                TravelJournal.ShopThanks(person.Actor.Id,person.Name,person.Place,news.Source.Name);
            }
            data.Set(news.Shared,true);
        }
        else if(old==2 && next==3 && news.Source==person)
            Note(3,$"I made the delivery. {person.Name} said, \"{gift.Reply}\" I should tell {news.Listener.Name}.");
        else if(old==3 && next==4 && news.Listener==person && Game.Link.Limits.MaxRupees-Game.Link.Rupees>=ThanksFee)
        {
            Note(4,$"I brought the reply back to {person.Name} and earned 20 rupees.");
            Game.Link.Rupees+=ThanksFee;
            Game.Sound.PlayEffect(SoundEffect.Chime);
        }
        else return;
        data.Set(news.Key,next);
    }
}
