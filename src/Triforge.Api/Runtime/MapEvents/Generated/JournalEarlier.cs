using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;

namespace Triforge.Modding;

internal static partial class TravelJournal
{
    // Village Stories shipped before journal commands. Listen to finished
    // paragraphs from those templates only. Never read an unchosen answer.
    private static string EarlierPlace(ScriptEvent speaker)
    {
        string map=speaker.Map;
        bool inside=map.StartsWith("room:");
        if(inside)
        {
            var door=_book.Events.FirstOrDefault(e=>e.Map.StartsWith("map:") && e.Name.StartsWith("Enter · ") &&
                e.Pages.Any(p=>p.Commands.Any(c=>c.Op=="transfer" && c.Arg(0)==2 && c.Arg(1)==speaker.Villager.Home)));
            map=door?.Map??"";
        }
        string spot=inside?speaker.Villager.Role=="Shopkeeper"?"Shop":"House":"Outdoors";
        if(!map.StartsWith("map:") || !int.TryParse(map.AsSpan(4),System.Globalization.NumberStyles.HexNumber,null,out int n) ||
            WorldBook.VisitedField(n) is not {} area)return spot;
        string region=area.Name??"";
        if(region.Length>=5 && region[0] is >= 'A' and <= 'Z' && char.IsDigit(region[1]) && region.Substring(2,3)==" · ")
            region=region[5..];
        return spot+(region.Length>0?" in "+region:"")+(area.Campaign?.Dark==true || area.Look==0x6c?" · Dark World":"");
    }

    internal static void Recall(ScriptEvent speaker,string heard,List<EventCommand> commands,int pc)
    {
        string words=heard.Replace("[2]"," ").Replace("[3]"," ").Trim();
        // Older witnesses sometimes gave both a bearing and the exact
        // corner of the next field. Only the broader clue goes in the book.
        int corner=words.IndexOf(", on the ",StringComparison.Ordinal);
        if(corner>0 && words.IndexOf(" side of ",corner,StringComparison.Ordinal) is >0 and var end &&
            end-corner<25)words=words[..corner]+" in "+words[(end+9)..];
        string who=speaker.Villager.Name;
        if(words.Length==0 || words.StartsWith(who+" - "))return;
        void Write(string title,string body,int stage=0,int thread=0,int done=0)=>
            Remember(speaker,new("journal",title+"\n"+EarlierPlace(speaker)+"\n"+body,stage,thread,done,0));
        if(words.Contains("I'll pay ") && words.Contains("rupees when you get back."))
        {
            Write("A favor for "+who,$"{who} asked me a favor. I wrote it down just as I heard it.\n\"{words}\"",1);return;
        }
        if(words.StartsWith("Find ") && words.Contains("Bring me the answer.") ||
            words.StartsWith("Look ") && (words.Contains("Pick it with A.") || words.Contains("Pick the ")))
        {
            string gist=words.Split(" Pick ")[0];
            var old=Read().FirstOrDefault(n=>n.Id=="job/"+speaker.Id);
            string detail=old?.Stage==1?old.Body+"\n":"";
            Write("A favor for "+who,detail+$"I gave {who} my word. This is how I remember the clue.\n\"{gist}\"",2);
            return;
        }
        if(words.StartsWith("You earned ") && words.EndsWith(" rupees."))
        {
            Write("A favor for "+who,"I kept my word to "+who+". "+words.Replace("You earned","I earned"),4);return;
        }
        string title=words.Contains("Ice Rod")?"A flame that froze":
            words.Contains("200 rupees.") && words.Contains("It's yours for")?"An offer from "+who:
            words.Contains("purple chest") || words.Contains("guardian is still alive") || words.Contains(". Look ")?"A guardian's trail":
            words.Contains("a chest ")?"The hidden chest":words.StartsWith("There's a cave ")?"A cave story":
            words.StartsWith("There's a dungeon ")?"An old dungeon":words.StartsWith("You'll find ")?"A friend of "+who:
            words.Contains("needs a hand") || words.Contains("rupees for a favor")?"Someone needs help":
            words.Contains("for 200 rupees. Ask")?"Something for sale":null;
        if(title==null)return;
        int flag=0;
        for(int i=pc-1;i>=0;i--)
        {
            var op=commands[i];
            if(op.Op=="text")continue;
            if(op.Op=="if" && op.Arg(0)==0 && op.Arg(2)==0 && _book.SwitchName(op.Arg(1)).EndsWith(" · Boss defeated"))
                flag=op.Arg(1);
            break;
        }
        Write(title,$"I want to remember what {who} told me.\n\"{words}\"",0,flag,flag);
    }

    internal static void OlderReply(ScriptEvent actor,int number)
    {
        if(Earlier.Count==0 || actor==null || number<1 || number>_book.Switches.Count)return;
        string name=_book.SwitchName(number);
        bool cap=name.EndsWith(" · Mushroom picked");
        if(!cap && !name.EndsWith(" · Reply carried"))return;
        string client=name.Split(" · ")[0];
        var owner=_book.Events.FirstOrDefault(e=>Earlier.Contains(e.Id) && e.Villager.Name==client);
        if(owner==null || cap && !(actor.Name==client+" · mooncap" || actor.Name==client+" · milk cap") ||
            !cap && !Legacy(actor))return;
        string memo=cap?$"I wrapped the mushroom in a leaf for {client}.":
            $"I spoke with {actor.Villager.Name} ({EarlierPlace(actor)}). I have an answer for {client}.";
        Remember(owner,new("journal","A favor for "+client+"\n"+EarlierPlace(owner)+"\n"+memo,3,owner.Id));
    }
}
