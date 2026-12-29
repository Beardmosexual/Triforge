using Avalonia;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;
using Triforge.Modding;
using MW=Triforge.Editor.Views.MainWindow;
using PlaceKind=Triforge.Modding.PlaceKind;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    private static bool FacadeChanges(MW.DungeonWindow window,int[] before,int[,] after)
    {
        int width=after.GetLength(1);
        var expected=new HashSet<int>();
        foreach(var f in window.Facades.Values)
        foreach(var (x,y,i) in MW.Panels(f.Door,MW.FrontWidth(f.Art)))
            if(f.Art[i]!=null && !expected.Add(y*width+x))return false;
        return expected.SetEquals(after.Cast<int>().Select((v,i)=>before[i]!=v?i:-1).Where(i=>i>=0));
    }

    // Pure rules and the actual panel renderer. Synthetic banks exercise
    // the source rectangles without starting any game or opening a window.
    internal static void FacadeRules(Action<string> log)
    {
        void Check(bool ok,string label)
        {
            if(!ok)throw new InvalidOperationException(label);
            log("PASS "+label);
        }
        MW.DungeonSite Field(int w,int h,HashSet<PixelPoint> noBuild=null,HashSet<PixelPoint> walls=null)
        {
            var walk=new bool[h,w];var clear=new bool[h,w];
            for(int y=0;y<h;y++)for(int x=0;x<w;x++)
            {
                walk[y,x]=walls?.Contains(new(x,y))!=true;
                clear[y,x]=walk[y,x] && noBuild?.Contains(new(x,y))!=true;
            }
            return new(new MapNode{Kind=MapKind.Field,Name="Field"},0,"",false,[],null){
                Walk=walk,Clear=clear,Obstructions=MW.BlockSums(w,h,(x,y)=>!clear[y,x]),
                Obstacles=MW.BlockSums(w,h,(x,y)=>!walk[y,x])};
        }
        var center=new PixelPoint(14,13);
        var field=Field(30,30);
        Check(MW.BestFront(field,center)==12,"Largest safe footprint");
        Check(MW.BestFront(Field(30,30,[new(10,7)]),center)==8,"Keep wall leaves an authored tile alone");
        Check(MW.BestFront(Field(30,30,[new(11,8)]),center)==6,"Six-wide shrine beside a road");
        Check(MW.BestFront(Field(30,30,[new(12,9)]),center)==4,"Compact arch on narrow ground");
        Check(MW.BestFront(Field(30,30,[new(13,11)]),center)==0,"Protected foundation keeps portal");
        Check(MW.BestFront(Field(30,30,[new(15,13)]),center)==0,"Keep both stair lanes clear");
        Check(MW.BestFront(Field(30,30,walls:[new(8,6)]),center)==8,"Bypass around walls");
        Check(MW.BestFront(field,new(1,1))==0 && MW.BestFront(field,new(29,27))==0,"Stay inside the field");
        for(int seed=0;seed<32;seed++)
        {
            var rng=new Random(seed);var closed=new HashSet<PixelPoint>();
            for(int i=0;i<16;i++)closed.Add(new(rng.Next(30),rng.Next(30)));
            var site=Field(30,30,closed);
            for(int y=0;y<30;y++)for(int x=0;x<30;x++)
            {
                var pt=new PixelPoint(x,y);
                var expected=new[]{12,8,6,4}.FirstOrDefault(w=>x>=w/2 && x+w/2+1<30 &&
                    y>=MW.FrontDepth(w)+1 && y+1<30 && MW.Panels(pt,w).All(t=>!closed.Contains(new(t.X,t.Y))));
                if(MW.BestFront(site,pt)!=expected)throw new Exception($"Unsafe front {seed} at {pt}");
            }
        }
        Check(true,"28,800 locations match exhaustive footprint checks");

        var bank=new Dictionary<(int,int),uint[]>();
        foreach(int area in new[]{19,27})
        {
            bank[(area,52)]=new uint[256];
            for(int t=area==19?826:1105;t<=(area==19?868:1550);t++)
                bank[(area,t)]=Enumerable.Repeat(0xff958971u+(uint)t,256).ToArray();
        }
        var picture=new Picture(480,480);
        for(int j=0;j<picture.Bgra.Length;j+=4)picture.Bgra[j]=0xa5;
        foreach(int w in new[]{6,8,12})
        {
            var distinct=new HashSet<uint>();
            foreach(var theme in Sanctum.Halls.Prepend(null))
            {
                var art=MW.ShapeWindow.DungeonFront(bank,w,theme,2);
                var copy=MW.ShapeWindow.DungeonFront(bank,w,theme,2);
                var flat=MW.FitGate(picture,center,art);
                if(MW.FrontWidth(art)!=w || art[^1]==null || art[^2]==null ||
                    art[^1][255]!=0 || flat[^1][255]!=0xffa50000u || flat[^2][255]!=0xffa50000u ||
                    flat.Where(t=>t!=null).Any(t=>t.Length!=256 || t.Any(p=>p>>24!=255)) ||
                    !art.SelectMany(a=>a??[]).SequenceEqual(copy.SelectMany(a=>a??[])))throw new Exception("Invalid panels "+theme?.Name);
                distinct.Add(art[MW.FrontDepth(w)*w-w*3+w/2][12*16+1]);
            }
            Check(distinct.Count>=5,$"{w}-wide native-scale layout, {Sanctum.Halls.Length+1} themes, stable crest and ground cutouts");
        }
        var b=new EventBook();
        var e=new ScriptEvent{Id=b.NewEventId(),Name="Enter · Keep",Map="map:1",X=11,Y=10};
        b.Events.Add(e);
        var page=e.Pages[0];page.Trigger=EventTrigger.Touch;page.Priority=EventPriority.Below;
        page.Sprite=(int)SpriteId.Whirlpool;page.Switch1=13;page.Commands.Add(new("transfer",null,2,411,15,26,1,1));
        Check(MW.GeneratedDoor(e,0,out int first) && first==411 && !MW.GeneratedDoor(e,1,out _),"Recognize a generated dungeon landing");
        page.Commands.Add(new("text","lore"));Check(!MW.GeneratedDoor(e,0,out _),"Keep custom event scripts");page.Commands.RemoveAt(1);
        var rooms=new RoomBook{Rooms=[new(){Id=411,Place=1}],Places=[new(){Id=1,Kind=PlaceKind.Dungeon}]};
        var marks=new Dictionary<int,DecorBook.Mark>();
        var ground=new int[30,30];
        e.Map=EventBook.FieldKey(1);
        for(int k=0;k<2;k++)
        {
            var exit=new ScriptEvent{Id=b.NewEventId(),Name="Leave · Keep",Map=EventBook.MapKey(true,411),X=15+k,Y=28};
            exit.Pages[0].Trigger=EventTrigger.Touch;
            exit.Pages[0].Commands.Add(new("transfer",null,3,1,11,13,2,1));
            b.Events.Add(exit);
        }
        List<MW.OldEntrance> Upgrades(MW.DungeonSite tilemap)=>MW.FindOldEntrances(1,ground,b,rooms,marks,_=>tilemap);
        Check(Upgrades(field) is [{Width:12}],"Old portal with two returns gets a keep");
        rooms.Places[0].Kind=PlaceKind.House;
        Check(Upgrades(field).Count==0,"Reject homes and resident temples");
        rooms.Places[0].Kind=PlaceKind.Cave;
        Check(Upgrades(field).Count==0,"Preserve cave mouths");
        rooms.Places[0].Kind=PlaceKind.Dungeon;
        b.Events[1].Name="Custom";
        Check(Upgrades(field).Count==0,"Require both generated exits");
        b.Events[1].Name="Leave · Keep";
        Check(Upgrades(Field(30,30,[new(11,9)])).Count==0,"Keep obstructed markers intact");
        MW.FinishDoor(b,e,null);
        var saved=EventBook.FromJson(b.ToJson());
        Check(saved.Events.Count==4 && saved.Events.Select(t=>t.Id).Distinct().Count()==4 &&
            saved.Events.Where(t=>t.Map==e.Map).Select((t,i)=>t.X==11+i && t.Pages[^1].Switch1==13 && t.Pages[^1].Sprite<0 &&
                MW.GeneratedDoor(t,i,out int r) && r==411).All(t=>t),"Both stair triggers and the seal survive event serialization");
        foreach(var (x,y,i) in MW.Panels(new(11,10)))
        {
            ground[y,x]=200+i;marks[y<<16|x]=new(200+i,10,"dungeon:gate","dungeon:411",19);
        }
        Check(Upgrades(Field(30,30,[new(11,9)])).Count==0 && marks.All(p=>ground[p.Key>>16,p.Key&65535]==p.Value.Tile),
            "Refused expansion leaves all fourteen old panels");
        Check(Upgrades(field) is [{Width:12}] && marks.All(p=>ground[p.Key>>16,p.Key&65535]==19),
            "Recover the original ground below all compact panels for fitting");
        Check(Upgrades(field).Count==0,"Never replace a partially edited stamp");
    }
}
