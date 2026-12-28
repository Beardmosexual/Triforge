using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;

namespace Triforge.Modding;

// Only the branch the player reached can write a note. No scan of future
// dialogue or treasure. The campaign guide is a separate, read-only view.
internal static partial class TravelJournal
{
    private const string Key="VillageJournal.1";
    private static readonly JournalPage Page=new();
    private static bool _registered,_enabled;
    private static EventBook _book;
    private static readonly HashSet<int> Earlier=new();
    internal sealed record Entry(string Id,string Title,string Who,string Place,string Body,
        int Stage,int Flag,int Item,string Update="",bool Saved=false,bool Filed=false)
    {
        internal bool Done=>Stage==4 || (Id.StartsWith("Grotto.",StringComparison.Ordinal) && ModLoader.CoreFileData.Get(Id,false)) ||
            (Flag>0 && Flag<GameState.First && MapEventRunner.Instance.Switch(Flag)) ||
            (Item>0 && Item!=(int)ItemId.Bombs && Enum.IsDefined((ItemId)Item) && Game.Items[(ItemId)Item].Has);
    }

    internal static void Bind(EventBook book)
    {
        _book=book;_enabled=false;Earlier.Clear();
        foreach(var actor in book.Events)
        {
            bool tagged=actor.Pages.Any(p=>p.Commands.Any(c=>c.Op=="journal"));
            if(!tagged && actor.Villager!=null && actor.Pages.Any(p=>p.Commands.Any(c=>c.Op=="choices" &&
                (c.T.Contains("About work") || c.T.Contains("The guardians") || c.T.Contains("Any leads?") ||
                 c.T.Contains("Local news") || c.T.Contains("Special stock")))))Earlier.Add(actor.Id);
            _enabled|=tagged;
        }
        _enabled|=Earlier.Count>0 || book.Switches.Any(s=>s?.EndsWith(" · Boss defeated")==true);
        if(_enabled && !_registered){Inventory.Instance.AddPage(Page);_registered=true;}
        Page.Reset();
    }

    private static string ShortName(string name)
    {
        int cut=name.IndexOf(" · ",StringComparison.Ordinal);
        return cut>0 && int.TryParse(name[..cut],out _)?name[(cut+3)..]:name;
    }

    internal static void Milestone(ScriptEvent actor,int flag)
    {
        if(_book==null || actor?.Name==null)return;
        string name=_book.SwitchName(flag);
        if(actor.Name.StartsWith("Spoils · ") && name.EndsWith(" / Spoils"))
            Notifications.Instance.Show(null,0,"Side hunt complete",actor.Name["Spoils · ".Length..]);
        else if(actor.Name.StartsWith("Inscription · ") && name.Contains(" / ") && name.EndsWith(actor.Name["Inscription · ".Length..]))
            Notifications.Instance.Show(null,0,"Legend clue found",actor.Name["Inscription · ".Length..]);
        else return;
        Page.Reset();
    }

    internal static void GuardianWin(int flag)
    {
        Page.Reset();
        var route=RoomBook.Chapters().OrderBy(c=>c.Map.Campaign.Gate).ToArray();
        if(!route.Any(c=>c.Flag==flag))return;
        var next=route.FirstOrDefault(c=>!Game.Scripts.Switch(c.Flag));
        Notifications.Instance.Show(null,0,"Guardian defeated",next.Map==null?"All guardians defeated":
            "Next · "+ShortName(next.Dungeon.Name),big:true);
    }

    private static string RouteKey(BookMap map)=>$"GuardianRoad.1.{map.Campaign.Home}.{map.Id}.{map.Campaign.Gate}";

    internal static bool RoadPinned(BookMap map)=>Game.Scripts.SavedValues.Get(RouteKey(map)+".Pinned",false);
    internal static List<(WorldAtlas.Region Region,int Cell)> PinnedTrail(BookMap map,int flag)
    {
        var points=new List<(WorldAtlas.Region,int)>();
        if(!RoadPinned(map))return points;
        int speaker=Game.Scripts.SavedValues.Get(RouteKey(map)+".Speaker",0);
        if(speaker==0)
        {
            var note=Read().FirstOrDefault(n=>n.Flag==flag && n.Stage==0 && n.Id.StartsWith("tale/"));
            if(note!=null)int.TryParse(note.Id.Split('/').ElementAtOrDefault(1),out speaker);
        }
        GuardianDirections.Describe(_book,map,_book.Events.FirstOrDefault(e=>e.Id==speaker && e.Villager!=null),points);
        return points;
    }

    internal static bool HeardGuardian(BookMap map,int flag)=>Game.Scripts.SavedValues.Get(RouteKey(map),"").Length>0 ||
        Read().Any(n=>n.Flag==flag && n.Stage==0);

    internal static List<EventCommand> ExplainRoad(ScriptEvent actor,EventCommand clue)
    {
        if(actor?.Villager==null || clue.Arg(0)!=0 || clue.Arg(1)!=clue.Arg(2) || clue.Arg(2)<=0)return null;
        var chapter=RoomBook.Chapters().FirstOrDefault(c=>c.Flag==clue.Arg(2));
        if(chapter.Map==null || !clue.T.StartsWith(ShortName(chapter.Dungeon.Name)+"\n",StringComparison.Ordinal))return null;
        string route=GuardianDirections.Describe(_book,chapter.Map,actor);
        if(route.Length==0)return null;
        var rows=new List<string>();string line="";
        foreach(string word in route.Split(' '))
        {
            if(line.Length>0 && line.Length+1+word.Length>18){rows.Add(line);line="";}
            line+=(line.Length>0?" ":"")+word;
        }
        if(line.Length>0)rows.Add(line);
        var speech=rows.Chunk(3).Select(r=>EventCommand.Say(r[0]+(r.Length>1?"[2]"+r[1]:"")+(r.Length>2?"[3]"+r[2]:""))).ToList();
        speech.Add(new("guardianRoad",route,chapter.Map.Id,chapter.Flag,actor.Id));
        speech.Add(new("heardGuardian",clue.T,clue.N));
        return speech;
    }

    internal static void KeepRoad(EventCommand cmd)
    {
        if(WorldAtlas.Find(cmd.Arg(0))?.Field is not {Campaign.Gate:>0} field)return;
        GuardianForks.Reset();
        Game.Scripts.SavedValues.Set(RouteKey(field),cmd.T);
        Game.Scripts.SavedValues.Set(RouteKey(field)+".Speaker",cmd.Arg(2));
        Page.Reset();
    }

    private static Entry MainQuest()
    {
        var route=RoomBook.Chapters().OrderBy(c=>c.Map.Campaign.Gate).ToArray();
        if(route.Length==0 || _book==null)return null;
        var next=route.FirstOrDefault(c=>!Game.Scripts.Switch(c.Flag));
        int won=route.Count(c=>Game.Scripts.Switch(c.Flag));
        string count=$"{won}/{route.Length} guardians";
        string list=string.Join("\n",route.Select(c=>
            (Game.Scripts.Switch(c.Flag)?"Won":c.Flag==next.Flag?"Next":"Later")+" · "+ShortName(c.Dungeon.Name)+
            " · "+(c.Map.Campaign.Dark?"Dark ":"Light ")+c.Map.Campaign.Region));
        if(next.Map==null)return new("route","Guardians defeated",count,"Complete",list,4,0,0);
        var map=next.Map;var sign=map.Campaign;
        string world=sign.Dark?"Dark":"Light";
        string part(int x,int width,string a,string b)=>x*3<width?a:x*3>=2*width?b:"";
        string corner=part(sign.Y,map.Height,"north","south")+part(sign.X,map.Width,"west","east");
        string location=corner==""?"near the center":"in the "+corner;
        string title=next.Dungeon.Name;
        string prefix=title+" · Found ";
        int tool=_book.Switches.FindIndex(s=>s?.StartsWith(prefix,StringComparison.Ordinal)==true);
        string item=tool<0?"":_book.Switches[tool][prefix.Length..];
        bool key=Triforge.ZeldaGame.DungeonStore.Has(next.Dungeon.Number*2,Triforge.ZeldaGame.DungeonStore.BigKey);
        string goal=tool>=0 && !Game.Scripts.Switch(tool+1)?$"Find the {item} in the purple chest.":
            key?"Gold key found. Go to the guardian."+(tool>=0?$" Use the {item} on its shield.":""):
            tool>=0?$"{item} found. Solve the gold key room, then break the guardian's shield with the {item}.":
            "Explore the dungeon and defeat its guardian.";
        string routeText=Game.Scripts.SavedValues.Get(RouteKey(map),"");
        if(routeText.Length==0)routeText=GuardianDirections.Describe(_book,map);
        return new("route",ShortName(title),count,world+" "+sign.Region,
            routeText+"\n\n"+$"{goal}\n\n{world} World · {map.Name}\nLook {location} of this region. Press X inside for the dungeon map.\n\n"+list+
            "\n\nVillage jobs and roaming bosses are optional.",2,next.Flag,0,Saved:RoadPinned(map));
    }

    internal static void Reopen()=>Page.Reset();
    internal static bool Legacy(ScriptEvent actor)=>Earlier.Contains(actor.Id);
    internal static List<Entry> Read()
    {
        var rows=Game.Scripts.SavedValues.Get<List<Entry>>(Key)??new();
        rows.RemoveAll(n=>n==null || string.IsNullOrWhiteSpace(n.Id) || string.IsNullOrWhiteSpace(n.Title) ||
            n.Body==null || n.Update==null || n.Place==null || n.Who==null);
        return rows;
    }

    // Rumors from two people are distinct witnesses. For a job the first
    // meeting stays put while a messenger, a find and payment share one leaf.
    internal static bool Record(List<Entry> rows,Entry next)
    {
        int i=rows.FindIndex(x=>x.Id==next.Id);
        if(i>=0)
        {
            var old=rows[i];
            if(next.Stage<=old.Stage)return false;
            next=next with {Title=old.Title, Who=old.Who, Place=old.Place, Saved=old.Saved,
                Body=next.Stage<=2?next.Body:old.Body, Update=next.Stage<3?"":
                    old.Update.Length==0?next.Body:old.Update+"\n\n"+next.Body,
                Flag=old.Flag,Item=old.Item, Filed=false};
            rows.RemoveAt(i);
        }
        rows.Insert(0,next);
        return true;
    }

    internal static void Remember(ScriptEvent actor,EventCommand cmd)
    {
        if(actor==null || string.IsNullOrWhiteSpace(cmd.T))return;
        var text=cmd.T.Replace("\r","").Split('\n',3);
        if(text.Length!=3 || string.IsNullOrWhiteSpace(text[0]) || string.IsNullOrWhiteSpace(text[2]))return;
        int stage=Math.Clamp(cmd.Arg(0),0,4),topic=cmd.Arg(1)>0?cmd.Arg(1):actor.Id;
        string who=actor.Villager?.Name??"On the road";
        if(stage>0 && topic!=actor.Id)
            who=_book?.Events.FirstOrDefault(v=>v.Id==topic)?.Villager?.Name??who;
        string id=stage>0?"job/"+topic:"tale/"+actor.Id+"/"+topic+"/"+text[0];
        var note=new Entry(id,text[0].Trim(),who,text[1].Trim(),text[2].Trim(),stage,cmd.Arg(2),cmd.Arg(3));
        var rows=Read();
        if(Record(rows,note))
        {
            Game.Scripts.SavedValues.Set(Key,rows);Page.Reset();
            if(stage>=2)Notifications.Instance.Show(null,0,stage>=4?"Quest complete":stage==3?"Return to "+rows[0].Who:"Quest accepted",rows[0].Title);
        }
    }
}
