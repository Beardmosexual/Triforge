using Avalonia.Controls;
using Triforge.Api;
using Triforge.Editor.Engine;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class DungeonWindow
    {
        internal readonly ComboBox LockMode=Pick("Balanced locks","More locks","Boss key only","Open doors");
        internal DungeonKeys.Result KeyRoute=DungeonKeys.Result.Empty;
        private readonly TextBlock _routeInfo=Note("");
        private void KeyTools(StackPanel left)
        {
            left.Children.Add(Head("Keys and doors"));left.Children.Add(LockMode);left.Children.Add(_routeInfo);
            ToolTip.SetTip(LockMode,"Silver keys open one door. The gold boss key opens every entrance to the boss. The planner checks all possible spending orders.");
            ItemControls(left);
            LockMode.SelectionChanged+=(_,_)=>{if(!_mute)Refresh();};
        }
        private void ShowKeyInfo(DungeonDraft.Chamber room)
        {
            ItemNotes(room);
            if(room.Architecture!=null)_info.Text+="\n"+room.Architecture;
            if(room.Key is {} key)_info.Text+="\nChest  ·  "+(key==ReceiptId.BigKey?"Boss key":"Small key");
            var locks=room.Shape.Doors.SelectMany(list=>list)
                .Where(d=>d.DoorType is RoomDoorType.BigKey or RoomDoorType.SmallKey)
                .Select(d=>new[]{"North","South","West","East"}[(int)d.Side]+(d.DoorType==RoomDoorType.BigKey?" · Boss key":" · Small key"));
            foreach(string door in locks)_info.Text+="\n"+door;
            if(_extend)return;
            LockMode.IsVisible=!QuestMode;
            if(QuestMode)
            {
                _routeInfo.Text="Silver locks use the puzzle settings. One gold key opens the boss room.";
                return;
            }
            _routeInfo.Text=LockMode.SelectedIndex==3?"No keys required.":KeyRoute.Error!=null?"Change the route to continue.":
                KeyRoute.Locks.Count==0?"No suitable locks on this plan.":
                (KeyRoute.Small==0?"":$"{KeyRoute.Small} silver"+(KeyRoute.Boss>0?"  ·  ":""))+
                (KeyRoute.Boss>0?"1 gold boss key":"")+"\nAll key orders checked";
        }
    }
}
