using Avalonia.Controls;
using Avalonia.Interactivity;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;
using Triforge.Modding;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    private static void ChamberTest(MainWindow w,string folder,string assets,Action<string> log)
    {
        void Check(bool ok,string test){log((ok?"PASS ":"FAIL ")+test);if(!ok)throw new Exception(test);}
        Pump(w.Open(w.Find(MapKind.Field,1)));
        var before=w.TestRoomsJson;
        w.StartDungeonSketch();var d=w.DungeonTool;
        void Ready(){Pump(d.Pending);Pump(Task.Delay(60));}
        Ready();d.PlaceName.Text="Hall of Offerings";d.Seed.Value=231;d.Sliders["Rooms"].Value=12;Ready();
        int rooms=0,posts=0,inlays=0,altars=0,pews=0,stores=0;
        static int Code(RoomObject o)=>RoomObjectBytes.Family(o)*256+RoomObjectBytes.Id(o);
        void Inspect(string name,bool shots)
        {
            foreach(var floor in d.Levels)
            foreach(var (cell,r) in floor.Rooms)
            {
                var shape=r.Shape;
                var bytes=shape.Encode(out _);
                if(!RoomShape.Decode(bytes,0,out var used).SameAs(shape) || used!=bytes.Length)throw new Exception("Object encoding "+cell);
                var load=GameEngine.RoomTablesFull(floor.Id(cell),r.Header,shape);Pump(load);
                if(load.Result!=null)throw new Exception(load.Result);
                var render=GameEngine.Room(floor.Id(cell),r.Header,shape);Pump(render);var pic=render.Result;
                var issue=floor.Draft.CheckPaths(cell,r,pic.Attributes,false);
                if(shots || issue!=null || !pic.ByTheGame)
                {
                    if(r.Trial!=null)MainWindow.DungeonWindow.TrialPreview(pic.Picture,r.Trial);
                    using var bitmap=Controls.Bitmaps.From(pic.Picture);
                    SavePng(bitmap,Path.Combine(folder,$"{name}-{floor.Number}-{cell}.png"));
                }
                if(!pic.ByTheGame || issue!=null)throw new Exception($"{name} {cell} {r.Architecture} {r.Name} {issue}");
                if(r.Header[2]==13 && shape.Objects[0].Any(o=>Code(o)==0x14d))
                    throw new Exception("Incompatible cabinet in a fire chamber.");
                foreach(var o in shape.Objects[0])
                {
                    switch(Code(o))
                    {
                        case 0x155:case 0x136:posts++;break;
                        case 0x224:altars++;break;
                        case 0x23e:pews++;break;
                        case 0x14d:stores++;break;
                        case 0x34f:inlays++;break;
                    }
                }
                rooms++;
            }
            Check(d.ApplyButton.IsEnabled,name+" — engine load, routes, chests, markers, guards and object bytes. "+d.Notice);
        }
        var looks=w.TestLooks(0);
        for(int i=0;i<looks.Count;i++)
        {
            d.Appearance.SelectedIndex=i;Ready();
            Inspect("look"+i,i is 0 or 2 or 8 or 10 or 12);
        }
        Check(posts>0 && altars>0 && pews>0 && stores>0 && inlays>0,
            $"{posts} sconces or drapes, {altars} altars, {pews} pews, {stores} cabinets, {inlays} inlays in {rooms} rooms");
        d.Appearance.SelectedIndex=2;Ready();
        var expected=d.Chambers.ToDictionary(t=>t.Key,t=>t.Value.Shape.Clone());
        d.Sliders["Details"].Value=0;Ready();
        Check(d.Chambers.Values.SelectMany(r=>r.Shape.Objects[0]).All(o=>Code(o) is not
            (0x155 or 0x136 or 0x224 or 0x23e or 0x14d or 0x34f)),"Zero details opts out");
        d.Sliders["Details"].Value=64;Ready();
        Check(d.Chambers.All(t=>t.Value.Shape.SameAs(expected[t.Key])),"Returning to the same seed and details restores every room");
        d.Sliders["Details"].Value=100;
        for(int style=1;style<=9;style++)
        {
            d.Style.SelectedIndex=style;Ready();Inspect("style"+style,style==1);
        }
        d.Style.SelectedIndex=0;d.Sliders["Details"].Value=64;Ready();
        for(int i=1;i<=Sanctum.Halls.Length;i++)
        {
            d.ThemeChoice.SelectedIndex=i;Ready();
            Inspect("theme"+i,i is 6 or 8 or 18);
        }
        d.ThemeChoice.SelectedIndex=0;d.Sliders["Details"].Value=100;
        d.Adventure.SelectedIndex=1;d.FloorCount.Value=2;Ready();
        Inspect("two-floors",true);
        Check(w.TestRoomsJson==before,"No edits while previewing");
        d.ApplyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Ready();
        Check(d.Accepted,"Applied a furnished two-floor dungeon. "+d.Notice);Pump(w.DungeonFinished);
        var saved=w.TestRoomsJson;
        Pump(w.UndoStep(true));Check(w.TestRoomsJson==before,"Undo all furnishing and room changes together");
        Pump(w.UndoStep(false));Check(saved!=before && w.TestRoomsJson==saved,"Redo all furnishings");
        Check(w.Save(),"Save test copy");
        var reload=new MainWindow(new GameDataChoice("Test","",assets)){Width=1400,Height=860};
        reload.Show();Pump(reload.Ready);Pump(reload.Open(reload.OpenNode));
        Check(reload.TestRoomsJson==saved,$"Saved furnished rooms reopen intact. Checked {rooms} renders");
        reload.Close();
    }
}
