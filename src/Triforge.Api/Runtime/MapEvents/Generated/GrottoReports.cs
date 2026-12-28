using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;

namespace Triforge.Modding;

internal sealed partial class FieldTerrain
{
    // Opening the cover resolves a search. Seeing the room is a separate
    // fact. Keep the original speaker's event ID even when costumes change.
    private enum Report { None, Seen, Told, Accepted, Ready, Paid }
    private static VillagePerson Speaker(ScriptEvent e)=>Game.Scripts.PresentedSpeaker(e)?.Villager??e.Villager;
    private static Report Progress(string key)=>(Report)ModLoader.CoreFileData.Get(key+".Report",0);
    private static void SetProgress(string key,Report state)=>ModLoader.CoreFileData.Set(key+".Report",(int)state);

    private static void SawGrotto(Visit v)
    {
        string key=v.Site.Key;
        if(Progress(key)!=Report.None || TravelJournal.GrottoEntry(key) is not {} note)return;
        SetProgress(key,Report.Seen);
        string found=v.Kind switch
        {
            Chamber.Spring=>"a fairy spring",Chamber.Dealer=>"Wick's underground tea room",
            Chamber.Runes=>"three singing stones",_=>"a cache of rupees"
        };
        TravelJournal.AppendFinding(note,$"I found {found}. I should tell {note.Who}.");
    }

    private static bool ToldBy(ScriptEvent actor,Tale tale)
    {
        var file=ModLoader.CoreFileData;
        string key=tale.Site.Key;
        int witness=file.Get(key+".Witness",0);
        if(witness>0)return witness==actor.Id;
        // Saves before return conversations have no event ID. Only the
        // original designated speaker and the name on the note qualify.
        return !tale.FollowupOnly && TravelJournal.GrottoEntry(key) is {} note &&
            (note.Who==actor.Villager.Name || note.Who==Speaker(actor).Name);
    }

    private static Report ReportFor(ScriptEvent actor,Tale tale)
    {
        var file=ModLoader.CoreFileData;
        string key=tale.Site.Key;
        if(!file.Get(key,false))return Report.None;
        var status=Progress(key);
        // The old loot mask or a solved puzzle proves a previous visit.
        if(status==Report.None && (file.Has(key+".Loot") || file.Get(key+".Solved",false)))status=Report.Seen;
        return (status is Report.Seen or Report.Ready) && ToldBy(actor,tale)?status:Report.None;
    }

    private sealed record Favor(string Title,string Offer,string Promise,string Found,string Thanks,int Fee);
    private static Favor Errand(Chamber kind)=>kind switch
    {
        Chamber.Spring=>new("A little spring water",
            "My rosemary's gone grey. Could you fill this vial at the spring? I'll pay 15 rupees.",
            "I promised to fill a vial at the fairy spring for a sick rosemary plant.",
            "I filled the vial. The water hums if I shake it.",
            "Look! A green shoot already. Here's your 15 rupees.",15),
        Chamber.Dealer=>new("Wick's secret",
            "My tea keeps the whole house awake. Ask Wick how he brews his. I'll pay 15 rupees.",
            "I promised to ask Wick for his recipe. I don't need to buy anything.",
            "Wick said one leaf of moonmint. Take it off the fire when it starts to hum.",
            "One leaf? I've been using the whole plant! Here, 15 rupees.",15),
        Chamber.Runes=>new("The missing verse",
            "That might be the end of my old song. Can you get all three stones ringing? I'll pay 25 rupees.",
            "I promised to solve the three stones and bring back the tune.",
            "The stones sang together. I've got the tune.",
            "That's it. My gran used to sing that part twice. Here's 25 rupees.",25),
        _=>null
    };

    private static string Answer(VillagePerson person,Chamber kind,bool solved)
    {
        var traits=person.Traits??[];
        int voice=traits.FirstOrDefault() switch
        {
            "Shy" or "Superstitious" or "Careful" or "Hushed" or "Solemn"=>0,
            "Warm" or "Patient" or "Tender" or "Generous" or "Gentle" or "Nostalgic"=>1,
            "Dreamy" or "Whimsical" or "Artistic" or "Wistful"=>2,
            "Curious" or "Bold" or "Restless" or "Observant"=>3,
            _=>person.Role=="Shopkeeper" || traits.Contains("Frugal")?4:5
        };
        string[] lines=kind switch
        {
            Chamber.Spring=>[
                "A fairy? Oh, thank goodness. I was afraid it was singing my name.",
                "A fairy spring! Sit a while next time. Even a fairy gets lonely.",
                "So that's where the rain goes to practice before it falls.",
                "A fairy! Did she sing both parts? I could swear I heard a harmony.",
                "A spring that heals for free? There goes my tonic business.",
                "A singing fairy. Good. I owe the frogs an apology."],
            Chamber.Dealer=>[
                "Wick? He used to read tea leaves. Some days they read him back.",
                "Wick's still there? He kept a pot warm for me all winter.",
                "A tea shop down there! Imagine all those roots sipping from below.",
                "Wick sells tea? Where does the smoke go? I must find that chimney.",
                "Wick! Still selling by the cup and paying no rent. Clever old fox.",
                "So Wick finally opened a shop. He always did hate windows."],
            Chamber.Runes when solved=>[
                "You made them sing? Please tell me nothing sang back.",
                "You got the tune! My gran used to tap it on the table.",
                "Three stones, one song. I wish I could tuck it in my pocket.",
                "You solved it! Was the trick in the order? Let me try it on these cups.",
                "You found the right order? I should put a lock like that on my till.",
                "You solved it? I've been arguing with the middle one for a year."],
            Chamber.Runes=>[
                "Three stones? I only stepped on one. It hissed. I took the hint.",
                "Three singing stones. I used to hear them through my pillow.",
                "Three stones waiting for someone to teach them a song.",
                "Three marks on the wall too? I'd try reading them like a tune.",
                "A lock made of music. There goes my spare key business.",
                "Three stones? That's two more musicians than our last festival."],
            _=>[
                "Rupees? Good. I was picturing a mouthful of little gold teeth.",
                "A stash of rupees! Buy yourself a hot meal for once, will you?",
                "A pocket full of coins under the earth. Even the hills save for a rainy day.",
                "Rupees! Were any stamped on both sides? I collect those.",
                "Coins buried for years and never a speck of interest. Tragic.",
                "Real rupees? And here I've been watering that spot like a fool."]
        };
        return lines[voice];
    }

    private static bool OfferReport(ScriptEvent actor,List<Tale> tales,List<EventCommand> lines)
    {
        // A return with a promised item gets priority over fresh news.
        foreach(var stage in new[]{Report.Ready,Report.Seen})
        foreach(var tale in tales)
        {
            if(ReportFor(actor,tale)!=stage)continue;
            string key=tale.Site.Key;
            var kind=PeekChamber(tale.Site);
            var job=Errand(kind);
            void Finish(Report state)=>lines.Add(new("grottoReport",key,(int)state));
            void Ask(string menu){lines.Add(new("choices",menu));lines.Add(new("when",null,0));}
            void Otherwise()=>lines.Add(new("when",null,1));
            void Close()=>lines.Add(new("end"));
            if(stage==Report.Ready)
            {
                if(job==null)continue;
                Ask("My favor?\nHand it in\nLater");
                if(CanPay(job)) {SayToLink(lines,job.Thanks);Finish(Report.Paid);}
                else SayToLink(lines,"Your purse is full. Make a little room. I'll hold your pay.");
            }
            else
            {
                string topic=kind switch {Chamber.Spring=>"The singing?",Chamber.Dealer=>"That kettle?",
                    Chamber.Runes=>"Those notes?",_=>"The coins?"};
                Ask(topic+"\nTell them\nLater");
                bool solved=ModLoader.CoreFileData.Get(key+".Solved",false);
                SayToLink(lines,Answer(Speaker(actor),kind,solved));
                var next=tale.FollowupOnly?null:tales.FirstOrDefault(Unheard);
                bool lead=next!=null && (kind==Chamber.Treasure || solved || !next.FollowupOnly ||
                    kind!=Chamber.Runes && Rank(actor.Id,tale.Site.Map,tale.Site.Plant.X,7,13)%2==0);
                if(lead)
                {
                    SayToLink(lines,"Then maybe you'll believe this one.");
                    AddTale(actor,next,lines);
                    Finish(Report.Told);
                }
                else if(job!=null && !solved && !tale.FollowupOnly)
                {
                    SayToLink(lines,job.Offer);
                    Ask("Can you help?\nI'll do it\nNo thanks");
                    SayToLink(lines,"Thank you. I'll be here.");
                    Finish(Report.Accepted);
                    Otherwise();
                    SayToLink(lines,"Fair enough. I'm glad you told me.");
                    Finish(Report.Told);
                    Close();
                }
                else Finish(Report.Told);
            }
            Otherwise();Close();
            return true;
        }
        return false;
    }

    private static bool CanPay(Favor job)=>Game.Link.Limits.MaxRupees-Game.Link.Rupees>=job.Fee;

    internal static void ReportedGrotto(ScriptEvent actor,EventCommand command)
    {
        string key=command.T;
        var goal=(Report)command.Arg(0);
        if(goal==Report.Ready)
        {
            if(actor?.Id==int.MaxValue && key==MerchantSite)CollectFavor(key,Chamber.Dealer);
            return;
        }
        if(actor==null || !Tales.TryGetValue(actor,out var stories) ||
            stories.FirstOrDefault(t=>t.Site.Key==key) is not {} tale ||
            TravelJournal.GrottoEntry(key) is not {} note)return;
        var stage=ReportFor(actor,tale);
        var kind=PeekChamber(tale.Site);
        var job=Errand(kind);
        if(stage==Report.Seen && (goal is Report.Told or Report.Accepted))
        {
            bool solved=ModLoader.CoreFileData.Get(key+".Solved",false);
            if(goal==Report.Accepted && (job==null || solved || tale.FollowupOnly))return;
            TravelJournal.AppendFinding(note,$"I told {note.Who}. \"{Answer(Speaker(actor),kind,solved)}\"");
            if(goal==Report.Accepted)TravelJournal.FavorStep(note,job.Title,2,
                $"{job.Promise} I'll go back to {note.Who} for {job.Fee} rupees.");
        }
        else if(stage==Report.Ready && goal==Report.Paid && job!=null && CanPay(job))
        {
            TravelJournal.FavorStep(note,job.Title,4,$"I went back to {note.Who} and earned {job.Fee} rupees.");
            Game.Link.Rupees+=job.Fee;
            Game.Sound.PlayEffect(SoundEffect.Chime);
        }
        else return;
        SetProgress(key,goal);
    }

    internal static void WickRecipe(List<EventCommand> lines)
    {
        if(MerchantSite is not {} key || Progress(key)!=Report.Accepted)return;
        SayToLink(lines,"My recipe? One leaf of moonmint. Take it off the fire when it starts to hum.");
        lines.Add(new("grottoReport",key,(int)Report.Ready));
    }

    private static void CollectFavor(string key,Chamber kind)
    {
        if(Progress(key)!=Report.Accepted || ModLoader.CoreFileData.Get(key+".Chamber",-1)!=(int)kind ||
            TravelJournal.GrottoEntry(key) is not {} note || Errand(kind) is not {} job)return;
        TravelJournal.FavorStep(note,job.Title,3,job.Found+" I should tell "+note.Who+".");
        SetProgress(key,Report.Ready);
        if(kind==Chamber.Dealer)return;
        var lines=new List<EventCommand>();
        SayToLink(lines,kind==Chamber.Spring?"The little vial is full. It hums!":"You learned the missing verse!");
        MapEventRunner.Instance.RunCommands(lines);
    }
}

internal static partial class TravelJournal
{
    internal static Entry GrottoEntry(string key)=>Read().FirstOrDefault(n=>n.Id==key);

    internal static void AppendFinding(Entry note,string words)
    {
        var rows=Read();
        rows.RemoveAll(n=>n.Id==note.Id);
        rows.Insert(0,note with {Update=note.Update.Length==0?words:note.Update+"\n\n"+words});
        Game.Scripts.SavedValues.Set(Key,rows);
        Page.Reset();
    }

    internal static void FavorStep(Entry note,string title,int stage,string body)=>
        NoteGrotto(new("errand/"+note.Id,title,note.Who,note.Place,body,stage,0,0));
}
