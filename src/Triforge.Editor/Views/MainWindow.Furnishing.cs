using Avalonia;
using Avalonia.Controls;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class ShapeWindow
    {
        internal bool Furnishing=>_room && Style=="Furnish room";
        internal ComboBox Furniture;
        private sealed record FurnishStroke(string Tool,HashSet<PixelPoint> Area,bool Tap,int Plan=-1);
        private readonly List<FurnishStroke> _furniture=new();
        private readonly Stack<List<FurnishStroke>> _priorFurniture=new();
        private bool _wasFurnishing;
        private bool Domestic=>_room && _w._props.Header(_w._open.Id)[2]==3;
        internal ComboBox RoomPlan;
        internal Button TryPlan;
        private bool LinkedHome=>Domestic && _w._roomLayer<=0 && _w.HasHomeLinks(_w._open.Id) &&
            (RoomTemplates.LayoutOf(_w._ro.Get(_w._open.Id).LayoutByte)==0 || _w._places.Room(_w._open.Id)?.Relief?.Home!=null);
        private readonly StackPanel _kitTray=new(){Spacing=4,IsVisible=false};
        private Control FurnitureTools()
        {
            int pack=_room?_w._props.Header(_w._open.Id)[2]:-1;
            string[] kits=pack switch {
                3=>["Mix furniture",..HomeKits.Keys,"Clear furniture"],
                4=>["Mix furniture","Pews","Paired lamps","Columns","Lamp","Clear furniture"],
                _=>["Mix furniture","Columns","Paired lamps","Lamp","Clear furniture"] };
            Furniture=Options(kits);
            Furniture.MaxDropDownHeight=318;
            _kitTray.Children.Add(Furniture);
            if(pack==3)
            {
                BuildKitTray();
                if(LinkedHome)
                {
                    RoomPlan=Options(HomeStyles);
                    RoomPlan.Width=158;
                    TryPlan=ActionButton("Try plan",()=>
                    {
                        _priorFurniture.Push(new(_furniture));
                        if(_furniture.Count>0 && _furniture[^1].Plan>=0)_furniture.RemoveAt(_furniture.Count-1);
                        _furniture.Add(new("Room plan",[],false,RoomPlan.SelectedIndex));
                        Refresh();
                    });
                    ToolTip.SetTip(TryPlan,"Preview replacing furniture in this home. The floor, doors, stairs and treasures stay in place.");
                    _kitTray.Children.Add(Head("Refurnish this room"));
                    _kitTray.Children.Add(Row(RoomPlan,TryPlan));
                }
            }
            return _kitTray;
        }
        private void FurnitureSettings()
        {
            if(Furniture==null)return;
            _kitTray.IsVisible=Furniture.IsVisible=Furnishing;
            if(_wasFurnishing!=Furnishing)
            {
                _wasFurnishing=Furnishing;
                _mask.Clear();_undo.Clear();
                if(Furnishing)Shape.SelectedIndex=1;
            }
            if(!Furnishing)return;
            _amount.IsVisible=_density.IsVisible=false;
            _shuffle.IsEnabled=true;
            FurnitureHint();
            _help.Text="Right-drag clears furniture on this layer. Stairs, doors, events and treasure stay in place.";
        }
        private void RecordFurniture()
        {
            if(_mask.Count==0)return;
            _priorFurniture.Push(new(_furniture));
            _furniture.Add(new(_regionErase?"Clear furniture":(string)Furniture.SelectedItem,new(_mask),_anchor==_last));
            _mask.Clear();
        }
        private void ClearFurniture()
        {
            if(_furniture.Count>0)_priorFurniture.Push(new(_furniture));
            _furniture.Clear();Refresh();
        }
        private void UndoFurniture()
        {
            if(!_priorFurniture.TryPop(out var old))return;
            _furniture.Clear();_furniture.AddRange(old);Refresh();
        }
        private bool Removable(Ent e)=>e.Chest==null && e.Pot==null &&
            (RoomObjectBytes.Family(e.O),RoomObjectBytes.Id(e.O)) switch {
                (1,0x39 or 0x4c or 0x4f)=>true,
                (2,0x20 or 0x23 or 0x27 or 0x28 or 0x29 or 0x3e)=>true,
                (3,0x5c or 0x5e or 0x5f)=>true,
                (1,0x55) or (2,0x2a or 0x21) or (3,0x4e or 0x5a or 0x5b or 0x5d)=>Domestic,
                _=>false };
        private static KitProp[] Layout(string name)=>name switch {
            "Pews"=>[new(2,0x3e,0,0,6,3)],
            "Paired lamps"=>[new(2,0x20,0,0,2,2),new(2,0x20,6,0,2,2)],
            "Columns"=>[new(1,0x39,0,0,2,4)],
            _=>HomeKits[name].Parts };

        private int Furnish(Work work,int layer,List<DecorBook.Run> preserved=null)
        {
            int room=_w._open.Id;
            var target=work.Layers[layer];
            var initial=target.ToArray();
            var protectedArea=new bool[64,64];
            var lane=new bool[64,64];
            var furniturePixels=new bool[64,64];
            var bounds=new Dictionary<Ent,PixelRect>();
            var sets=new Dictionary<Ent,Ent[]>();
            var rugs=new HashSet<Ent>();
            void Guard(PixelRect r,bool[,] flags)
            {
                for(int y=Math.Max(0,r.Y);y<Math.Min(64,r.Bottom);y++)
                for(int x=Math.Max(0,r.X);x<Math.Min(64,r.Right);x++)flags[x,y]=true;
            }
            // A hearth contains the same stone as a doorstep. Only recognize
            // complete, consecutively stored arrangements, including all trim.
            // A bare floor object or an unrelated platform is never removable.
            if(Domestic)
            {
                var multi=HomeKits.Values.Where(k=>k.Parts.Length>1).OrderByDescending(k=>k.Parts.Length).ToArray();
                for(int i=0;i<initial.Length;i++)
                foreach(var kit in multi)
                {
                    var first=initial[i].O;
                    var parts=kit.Parts;
                    if(i+parts.Length>initial.Length || RoomObjectBytes.Family(first)!=parts[0].Family ||
                       RoomObjectBytes.Id(first)!=parts[0].Id)continue;
                    int x=first.X-parts[0].X,y=first.Y-parts[0].Y;
                    if(x<0 || y<0 || x+kit.Width>64 || y+kit.Height>64)continue;
                    bool match=true;
                    for(int j=0;j<parts.Length;j++)
                    {
                        var item=initial[i+j];
                        if(item.Chest!=null || item.Pot!=null || item.O!=parts[j].At(x,y)){match=false;break;}
                    }
                    if(!match)continue;
                    var group=initial[i..(i+parts.Length)];
                    foreach(var item in group)
                    {
                        sets[item]=group;
                        if(kit.Group=="Rugs")rugs.Add(item);
                    }
                    i+=parts.Length-1;break;
                }
            }
            foreach(var item in _w.RoomItems)
            {
                var r=new PixelRect(item.X/8,item.Y/8,item.W/8,item.H/8);
                if(item.Kind==RoomItemKind.Object)
                {
                    var e=work.Layers[item.Layer][item.Index];
                    if(item.Layer==layer && (sets.ContainsKey(e) || Removable(e)))
                    {
                        bounds[e]=r;Guard(r,furniturePixels);continue;
                    }
                    if(IsHouseStair(e.O))Guard(new(r.X-1,r.Y-3,r.Width+2,r.Height+6),lane);
                }
                Guard(r,protectedArea);
            }
            // Keep the four usable hearth fixtures and the aisle to the front door open.
            if(_w._places.Room(room)?.Cottage is 1 or 2)
                foreach(var (x,y) in Hearth.Fixtures)Guard(new(x-1,y-1,2,2),lane);
            if(_w._places.Room(room)?.Relief?.Home is {Valid:true} plan)
                for(int y=0;y<64;y++)for(int x=0;x<64;x++)if(plan.Reserved(x,y))lane[x,y]=true;
            foreach(var ev in _w.BookModel.Events.Where(e=>e.Map==EventBook.MapKey(true,room)))
            {
                bool transfer=ev.Name.StartsWith("Leave · ") || ev.Name.StartsWith("Up · ") || ev.Name.StartsWith("Down · ");
                Guard(new(2*ev.X-1,2*ev.Y-2,4,6),transfer?lane:protectedArea);
                if(transfer)Guard(new(2*ev.X-1,0,4,64),lane);
            }
            void Remove(Ent e)
            {
                foreach(var member in sets.GetValueOrDefault(e)??[e])
                {
                    bounds.Remove(member);target.Remove(member);rugs.Remove(member);
                }
            }
            var items=Furniture.ItemsSource.Cast<string>().Skip(1).SkipLast(1)
                .Where(n=>!Domestic || HomeKits[n].Group=="Sets").ToArray();
            IEnumerable<FurnishStroke> Expand()
            {
                foreach(var entry in _furniture)
                {
                    if(entry.Plan<0){yield return entry;continue;}
                    if(!LinkedHome)continue;
                    var area=new HashSet<PixelPoint>();
                    for(int j=5;j<=25;j++)for(int i=6;i<=25;i++)area.Add(new(i,j));
                    yield return new("Clear furniture",area,false);
                    int level=Math.Clamp(_w._places.Room(room)?.Floor??0,0,2);
                    int sample=_seed+(room&255);
                    var proposal=new List<FurnishStroke>();
                    // A shop can be linked before a clerk has been assigned.
                    // Keep its sales floor available when trying a new layout.
                    bool retail=level==0 && (_w.DecorModel.Depth.Values.Any(field=>
                        field.Values.Any(m=>m.Design is {Kind:1} shop && shop.Home==room)) ||
                        _w.BookModel.Events.Any(e=>e.Map==EventBook.MapKey(true,room) &&
                            e.Pages.Any(p=>p.Commands.Any(c=>c.Op=="displayware"))));
                    DressHome(null,retail?1:0,0,sample,level,RoomStyle(sample,0,level,entry.Plan),(name,x,y)=>{
                        var item=HomeKits[name];
                        proposal.Add(new(name,[new(x+item.Width/2,y+item.Height/2)],true,entry.Plan));
                    });
                    foreach(var piece in proposal)yield return piece;
                }
            }
            foreach(var stroke in Expand())
            {
                var area=stroke.Area;
                if(stroke.Tool=="Clear furniture")
                {
                    foreach(var e in bounds.Where(k=>area.Any(p=>k.Value.Contains(p))).Select(k=>k.Key).ToArray())
                        Remove(e);
                    continue;
                }
                bool mix=stroke.Tool=="Mix furniture";
                var groupName=HomeKits.GetValueOrDefault(stroke.Tool)?.Group;
                bool mat=groupName=="Rugs",wall=groupName=="Walls";
                int left=area.Min(p=>p.X),top=area.Min(p=>p.Y),right=area.Max(p=>p.X),bottom=area.Max(p=>p.Y);
                for(int y=top;y<=bottom;y++)for(int x=left;x<=right;x++)
                {
                    if(!area.Contains(new(x,y)))continue;
                    int first=(_seed+13*x+7*y)%items.Length;
                    for(int k=0;k<(mix?items.Length:1);k++)
                    {
                        var kit=Layout(mix?items[(first+k)%items.Length]:stroke.Tool);
                        int w=kit.Max(p=>p.X+p.W),h=kit.Max(p=>p.Y+p.H);
                        int a=stroke.Tap?(left+right+1-w)/2:x,b=stroke.Tap?(top+bottom+1-h)/2:y;
                        if(wall)
                        {
                            int row=y<32?5:37;
                            if(stroke.Tap && Math.Abs(y-row)>4 || !stroke.Tap && y!=row)continue;
                            if(row==37 && RoomTemplates.PartAt(RoomTemplates.LayoutOf(work.Shape.LayoutByte),x,30)==
                                          RoomTemplates.PartAt(RoomTemplates.LayoutOf(work.Shape.LayoutByte),x,38))continue;
                            b=row;
                        }
                        Ent change=null;
                        if(mat && stroke.Tap)
                        {
                            var p=new PixelPoint(x,y);
                            change=rugs.FirstOrDefault(e=>bounds[e].Contains(p));
                            if(change!=null)
                            {
                                var old=sets[change].Select(m=>bounds[m]).ToArray();
                                a=old.Min(r=>r.X);b=(old.Min(r=>r.Y)+old.Max(r=>r.Bottom)-h)/2;
                            }
                        }
                        if(a<6 || b<(wall?5:7) || a+w>58 || b+h>58)continue;
                        // Planned shelves and counter tops are meant to meet.
                        int pad=mat || wall || stroke.Plan>=0?0:1;
                        bool fits=true;
                        foreach(var (e,r) in bounds)
                        {
                            if(change!=null && sets[change].Contains(e))continue;
                            int gap=rugs.Contains(e)?0:pad;
                            if(a<r.Right+gap && a+w>r.X-gap && b<r.Bottom+gap && b+h>r.Y-gap){fits=false;break;}
                        }
                        if(!fits)continue;
                        for(int v=b;v<b+h && fits;v++)for(int u=a;u<a+w;u++)
                        {
                            if(protectedArea[u,v] || !mat && lane[u,v] || !stroke.Tap && !area.Contains(new(u,v))){fits=false;break;}
                            int index=(layer==1?4096:0)+64*v+u;
                            if(!wall && _w._openPicture.Attributes is {} attrs && index<attrs.Length &&
                                attrs[index]!=0 && !furniturePixels[u,v]){fits=false;break;}
                        }
                        if(!fits)continue;
                        if(change!=null)Remove(change);
                        var newSet=kit.Select(p=>new Ent{O=p.At(a,b)}).ToArray();
                        for(int i=0;i<kit.Length;i++)
                        {
                            var p=kit[i];var e=newSet[i];
                            target.Add(e);sets[e]=newSet;bounds[e]=new(a+p.X,b+p.Y,p.W,p.H);
                            if(mat)rugs.Add(e);
                        }
                        break;
                    }
                    if(stroke.Tap)break;
                }
            }
            // Removing a chair can move the start index of a completely
            // unrelated stamp. Keep every surviving group sortable.
            if(preserved!=null && _w._decor.Runs.TryGetValue($"{room}/{layer}",out var groups))
                foreach(var group in groups)
                {
                    if(group.Start<0 || group.Start>=initial.Length)continue;
                    int start=target.IndexOf(initial[group.Start]);
                    if(start>=0 && target.Skip(start).Take(group.Bytes.Length).Select(e=>Code(e.O)).SequenceEqual(group.Bytes))
                        preserved.Add(group with {Start=start});
                }
            return target.Select(e=>e.O).SequenceEqual(initial.Select(e=>e.O))?0:
                initial.Except(target).Count()+target.Except(initial).Count();
        }
        internal async Task CommitFurnishing()
        {
            int room=_w._open.Id,layer=Math.Max(0,_w._roomLayer);
            await _w._gate.WaitAsync();
            try
            {
                if(!_w.InRoomObjects || _w._open.Id!=room || _w._layerLocked[layer] || _w._layerHidden[layer])return;
                _w.ClearSelection();
                var preserved=new List<DecorBook.Run>();
                await _w.RoomChangeNow(work=>Furnish(work,layer,preserved) is >0 and <=256,"Furnish room",
                    alsoDo:()=>{
                        string key=$"{room}/{layer}";
                        if(preserved.Count==0)_w._decor.Runs.Remove(key);
                        else _w._decor.Runs[key]=preserved;
                    },includeBrushes:true);
            }
            finally {_w._gate.Release();}
        }
    }
}
