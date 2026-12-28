using Avalonia.Controls;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class DungeonWindow
    {
        internal readonly ComboBox InteriorItems=Pick("Hookshot + hammer","Hookshot only","Hammer only","No item gates");
        internal readonly ComboBox RoomSize=Pick("Mixed room sizes","Compact rooms","Full halls");
        private readonly TextBlock _itemsNote=Note("");
        private void ItemControls(StackPanel left)
        {
            left.Children.Add(Head("Dungeon items"));left.Children.Add(InteriorItems);left.Children.Add(_itemsNote);
            left.Children.Add(RoomSize);
            ToolTip.SetTip(InteriorItems,"Place tools in reachable chests before each crossing. Short routes and loops may fit fewer gates.");
            ToolTip.SetTip(RoomSize,"Pull walls in on unused sides of automatic rooms. Stairs, arenas and custom styles keep their space.");
            InteriorItems.SelectionChanged+=(_,_)=>{if(!_mute)Refresh();};
            RoomSize.SelectionChanged+=(_,_)=>{if(!_mute)Refresh();};
        }
        private void ItemNotes(DungeonDraft.Chamber room)
        {
            if(room.Gear is {} item)_info.Text+="\nItem chest  ·  "+item;
            if(room.Passage is {} g)_info.Text+="\n"+new[]{"North","South","West","East"}[g.Side]+"  ·  Use "+g.Tool;
            if(_extend)return;
            var crossings=Levels.Where(l=>l.Chapter==Current.Chapter).SelectMany(l=>l.Rooms.Values)
                .Where(r=>r.Passage!=null).Select(r=>r.Passage.Tool).ToArray();
            _itemsNote.Text=InteriorItems.SelectedIndex==3?"No equipment needed.":crossings.Length==0?
                "No safe crossing fits this plan.":"Checked  ·  "+string.Join(" / ",crossings);
        }
        internal static void PassagePreview(Picture picture,DungeonItems.Gate gate)
        {
            foreach(var (t,x,y) in gate.Lanes())
                RoadArt.Draw(t,x*16,y*16,false,false,(img,u,v,_)=>{
                    var pixels=img.GetPixels();
                    for(int i=0;i<pixels.Length;i++)
                    {
                        uint c=pixels[i];if(c==0)continue;
                        int a=u+i%img.FrameWidth,b=v+i/img.FrameWidth;
                        if((uint)a>=picture.Width || (uint)b>=picture.Height)continue;
                        int j=(a+b*picture.Width)*4;
                        picture.Bgra[j]=(byte)(c>>16);picture.Bgra[j+1]=(byte)(c>>8);picture.Bgra[j+2]=(byte)c;
                    }
                });
        }
    }
    private static void WritePassage(EventBook book,int id,DungeonItems.Gate gate)
    {
        if(gate==null)return;
        string map=EventBook.MapKey(true,id);
        foreach(var (trial,x,y) in gate.Lanes())
        {
            if(book.Events.Any(e=>e.Map==map && e.X==x && e.Y==y))
                throw new InvalidOperationException("An event occupies the crossing.");
            var ev=new ScriptEvent{Id=book.NewEventId(),Name=gate.Name,Map=map,X=x,Y=y,DungeonGate=trial};
            var page=ev.Pages[0];page.Trigger=EventTrigger.Action;page.Priority=EventPriority.Below;
            page.Commands.Add(EventCommand.Say(gate.Tool==ItemId.Hookshot?
                "Use the Hookshot on the post across the gap.":"Use the Hammer to drive down the stakes."));
            ev.Pages.Add(new EventPage{SelfSwitch="A",Trigger=EventTrigger.Call,Priority=EventPriority.Below});
            book.Events.Add(ev);
        }
    }
}
