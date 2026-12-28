using Triforge.Api;
using Triforge.Editor.Controls;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    private static void AtlasTest(string folder,Action<string> log)
    {
        void Check(bool ok,string label)
        {
            log((ok?"PASS ":"FAIL ")+label);
            if(!ok)throw new Exception(label);
        }
        void Save(AtlasScreen view,string file,int width=256)
        {
            var c=new Triforge.Api.Canvas(width,224);
            view.Draw(c);
            uint[] px=c.Pixels.Select(p=>p.PackedValue).ToArray();
            Check(px.All(p=>p>>24==255),"Opaque map "+file);
            Png.Write(Path.Combine(folder,file+".png"),px,width,224);
        }
        void Press(AtlasScreen view,Buttons b)=>view.Update(new ScreenInput{Pressed=b,Held=b});
        var t=GameEngine.Run(()=>
        {
            GrottoMapRules(log);
            var store=ModLoader.EventsFileData;int file=store.File;
            var original=store.Export();
            try
            {
                store.Import(1,new());
                var book=new WorldBook();var events=new EventBook();
                foreach(int i in Enumerable.Range(0,8))
                {
                    var m=book.AddMap("Field "+i,0,i%2==0?72:88,i%4<2?40:56,44,52);
                    m.Region=new RegionAddress(i<4?1:5,i%2,i%4/2,true);
                }
                var first=book.Maps[0];
                var door=new ScriptEvent{Map=EventBook.FieldKey(first.Id),Id=1,X=37,Y=24,Name="Enter · Forest shop"};
                door.Pages[0].Trigger=EventTrigger.Touch;door.Pages[0].Commands.Add(new("transfer",null,2,512,8,10));
                events.Events.Add(door);
                WorldAtlas.Load(book,events,null,new());
                var r=WorldAtlas.Find(first.Id);var opposite=WorldAtlas.Find(book.Maps[4].Id);
                var corner=WorldAtlas.Find(book.Maps[3].Id);
                Check(corner.X==72 && corner.Y==40 && opposite.X==0 && opposite.Y==0,"Real column and row sizes, separate planes");
                var view=WorldAtlas.Screen(r,10,10);
                Check(r.Seen(10,10) && !r.Seen(22,10) && !opposite.Seen(10,10) && view.SiteCount==0,"Only nearby land revealed, shop hidden");
                Check(!r.Explore(10,10),"Standing still does not rewrite discovery");
                var colors=view.Picture(256,224).Pixels.ToArray();
                r.Ground[24*r.Width+37]=0xff0000;
                Check(colors.SequenceEqual(WorldAtlas.Screen(r,10,10).Picture(256,224).Pixels),"Undiscovered tiles cannot bleed through clouds");
                Check(r.Explore(37,24) && r.Known().Single().Kind==WorldAtlas.Sign.Shop,"Walking to shop discovers it");
                var saved=System.Text.Json.JsonSerializer.Serialize(store.Export());
                store.Import(2,new());WorldAtlas.Reset();
                Check(!r.Seen(10,10) && !r.Known().Any(),"A second file has fresh cloud cover");
                store.Import(1,System.Text.Json.JsonSerializer.Deserialize<Dictionary<string,System.Text.Json.JsonElement>>(saved));WorldAtlas.Reset();
                Check(r.Seen(10,10) && r.Seen(37,24) && !opposite.Seen(37,24),"Exploration survives save and load");
                view=WorldAtlas.Screen(r,10,10);Press(view,Buttons.R);
                Check(view.SiteCount==1 && !view.IsClosed,"Cycle discovered landmarks");
                Press(view,Buttons.A);Press(view,Buttons.Y);Press(view,Buttons.Right);Press(view,Buttons.B);
                Check(view.IsClosed,"Zoom, recenter, pan and close");
                // Optional disposable generated fixture. Nothing is loaded from a live project.
                string dir=Path.Combine(folder,"charts");
                if(!File.Exists(Path.Combine(dir,WorldBook.FileName)))return true;
                store.Import(3,new());
                string path=Path.Combine(dir,"zelda3_assets.dat");
                book=WorldBook.Beside(path);events=EventBook.Beside(path);
                var terrain=FieldTerrain.Read(dir);
                var sets=book.Tilesets.ToDictionary(ts=>ts.Id,ts=>(ModImage.Load(Path.Combine(dir,ts.Picture),16,16),ts.Types));
                WorldAtlas.Load(book,events,terrain,sets);
                var home=WorldAtlas.Find(book.Start.Map);
                Check(home!=null && home.Sites.Count>0,"Loaded real terrain and landmarks");
                var start=WorldAtlas.Screen(home,book.Start.X,book.Start.Y);Save(start,"start");
                var areas=book.Maps.Select(m=>WorldAtlas.Find(m.Id)).Where(m=>m.Address.Group==home.Address.Group).ToArray();
                foreach(var area in areas.Where(a=>Math.Abs(a.Address.Column-home.Address.Column)<=1))
                {
                    var m=area.Field;
                    var marks=terrain.Depth[$"{0x100000+m.Id}/0/{m.Width}/{m.Height}"];
                    foreach(var mark in marks.Where(kv=>kv.Value.Terrain=="auto:path"))
                        area.Explore(mark.Key&65535,mark.Key>>16);
                }
                view=WorldAtlas.Screen(home,book.Start.X,book.Start.Y);
                Check(view.SiteCount>=2 && view.SiteCount<areas.Sum(a=>a.Sites.Count),"Revealed only sites along the sample journey");
                Save(view,"map");Press(view,Buttons.A);Save(view,"overview",398);
                Press(view,Buttons.R);Save(view,"site");
                return true;
            }
            finally{store.Import(file,original);WorldAtlas.Reset();}
        });
        Pump(t);_ = t.GetAwaiter().GetResult();
    }
}
