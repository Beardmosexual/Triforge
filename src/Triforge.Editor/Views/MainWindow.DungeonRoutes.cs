using Triforge.Api;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    // Keep the two assisted landing events in sync if the maker later
    // redirects the generated stair with the room inspector. Only touch
    // untouched landing commands, never a custom event at the same spot.
    private List<ScriptEvent> DungeonLanding(int room,int way)
    {
        if(way!=1 || _bookBroken || _places.Room(room) is not {} r ||
            _places.Place(r.Place) is not {Kind:Triforge.Modding.PlaceKind.Dungeon} place)return [];
        int old=WayOf(room,way);
        if(old<0)return [];
        string map=EventBook.MapKey(true,room);
        return _book.Events.Where(e=>e.Map==map && e.X is 21 or 22 && e.Y is 8 or 11 &&
            e.Name==(e.Y==11?"Up · ":"Down · ")+place.Name &&
            e.Pages is [{Trigger:EventTrigger.Touch,Priority:EventPriority.Below,Sprite:<0,Commands:[{Op:"transfer"} c]}] &&
            c.N.SequenceEqual(new[]{2,old,e.X,e.Y==11?6:13,1,1})).ToList();
    }

    internal sealed partial class DungeonWindow
    {
        internal sealed record Route(string Map,int X,int Y,string Name,int Type,int To,int TX,int TY,int Chapter=0,WorldTool Tool=null,int Lane=0);
        internal IEnumerable<Route> Routes()
        {
            foreach(var group in Levels.GroupBy(f=>f.Chapter))
            {
                Avalonia.PixelPoint? portal=Campaign && Linked?Portals[group.Key]:Door;
                foreach(var link in PlanRoutes(group.ToList(),Linked?Site:null,portal))
                {
                    var tool=Campaign && link.Map==Site.Script?Tools[group.Key]:null;
                    yield return link with {Chapter=group.Key,Tool=tool};
                    if(tool!=null || Campaign && link.Map==Site.Script && Facades.ContainsKey(group.Key))yield return link with {Chapter=group.Key,Tool=tool,Lane=1,X=link.X+1,TX=link.TX+1};
                }
            }
        }
        internal static IEnumerable<Route> PlanRoutes(List<Level> levels,DungeonSite site,Avalonia.PixelPoint? door)
        {
            if(site!=null && door is {} p)
            {
                int first=levels[0].Id(levels[0].Draft.Start);
                for(int i=0;i<2;i++)
                {
                    int x=p.X+(site.Arch?i:0);
                    if(site.Arch || i==0)yield return new(site.Script,x,p.Y,"Enter",2,first,15+i,26);
                    yield return new(EventBook.MapKey(true,first),15+i,28,"Leave",site.Field?3:0,site.Map.Id,x,p.Y+site.ReturnGap);
                }
            }
            // The engine can require exact half-tile alignment to start a spiral
            // stair. Also accept a walk onto either half of the open landing.
            foreach(var f in levels)
            foreach(var (cell,to) in f.Ways)
            {
                bool up=levels.Single(l=>l.Bank==to>>8).Number>f.Number;
                for(int x=21;x<=22;x++)
                    yield return new(EventBook.MapKey(true,f.Id(cell)),x,up?11:8,up?"Up":"Down",2,to,x,up?6:13);
            }
        }
        private IEnumerable<(int,int)> Thresholds(int room)
        {
            var level=Levels.First(f=>f.Bank==room>>8);
            if(level.Quest?.Runes.ContainsKey(room&255)==true)
            {
                foreach(int x in new[]{10,15,20})yield return(x,15);
                yield return(15,20);
            }
            foreach(var r in Routes())
            {
                if(r.Map==EventBook.MapKey(true,room))yield return(r.X,r.Y);
                if(r.Type==2 && r.To==room)yield return(r.TX,r.TY);
            }
        }
    }
}
