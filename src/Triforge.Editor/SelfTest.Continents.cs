using Avalonia;
using Avalonia.VisualTree;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Triforge.Api;
using Triforge.Editor.Controls;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;
using Triforge.Modding;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    private static void ContinentTest(MainWindow w,string folder,string assets,Action<string> log)
    {
        if(Environment.GetCommandLineArgs().Contains("--worldcampaign")){WorldCampaignTest(w,folder,assets,log);return;}
        if(Environment.GetCommandLineArgs().Contains("--adventure")){AdventureTest(w,folder,assets,log);return;}
        void Check(bool ok,string message){log((ok?"PASS ":"FAIL ")+message);if(!ok)throw new Exception(message);}
        void Pause()=>Pump(Task.Delay(90));
        void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var prior=w.TestWorldJson();var priorEvents=w.BookModel.ToJson();var priorMarks=w.DecorModel.ToJson();
        var launch=w.OpenContinent();Pause();
        var d=w.WorldDialog;d.Extent.SelectedIndex=0;
        d.Seed.Value=42173;Pause();
        var a=d.Plan;
        var png=a.Overview();
        d.Seed.Value=52301;
        Check(!png.Bgra.SequenceEqual(d.Plan.Overview().Bgra),"Seed changes the land");
        d.Seed.Value=42173;
        Check(png.Bgra.SequenceEqual(d.Plan.Overview().Bgra),"Same seed recreates the map");
        Check(d.Move.IsChecked==false,"Keep the current starting map by default");
        d.Close();Pump(launch);Pause();
        Check(prior==w.TestWorldJson() && priorEvents==w.BookModel.ToJson() && priorMarks==w.DecorModel.ToJson(),"Cancel leaves existing work alone");

        void VerifyRoutes(MainWindow.Continent plan)
        {
            var seen=new HashSet<PixelPoint>{plan.Hubs[plan.Home]};
            var queue=new Queue<PixelPoint>(seen);
            while(queue.TryDequeue(out var p))
            foreach(var q in new PixelPoint[]{new(p.X-1,p.Y),new(p.X+1,p.Y),new(p.X,p.Y-1),new(p.X,p.Y+1)})
                if(plan.Road.Contains(q) && seen.Add(q))queue.Enqueue(q);
            var sea=new HashSet<PixelPoint>{new(0,0)};
            var mouth=new Queue<PixelPoint>(sea);
            while(mouth.TryDequeue(out var p))
            foreach(var q in new PixelPoint[]{new(p.X-1,p.Y),new(p.X+1,p.Y),new(p.X,p.Y-1),new(p.X,p.Y+1)})
                if(plan.Water.Contains(q) && sea.Add(q))mouth.Enqueue(q);
            Check(plan.River.Count>0 && plan.River.IsSubsetOf(sea) && seen.SetEquals(plan.Road) && plan.Hubs.All(seen.Contains) && !seen.Overlaps(plan.Water) &&
                seen.All(p=>plan.Rise[p.Y,p.X]==0) && plan.Soil.Cast<int>().Distinct().Count()>=4,
                $"{plan.Columns} × {plan.Rows}  ·  seed {plan.Seed}  ·  connected roads, varied terrain and dry clearings");
        }
        var trial=new MainWindow.ShapeWindow(w,studio:true);
        for(int c=2;c<=5;c++)for(int r=2;r<=5;r++)foreach(int level in new[]{0,50,100})
            VerifyRoutes(trial.PlanContinent(c,r,c*1187+r*799+level,level,100-level));
        trial.Close();
        launch=w.OpenContinent();Pause();d=w.WorldDialog;d.Extent.SelectedIndex=0;
        d.Pair.IsChecked=false;
        bool large=Environment.GetCommandLineArgs().Contains("--large-world");
        if(large){d.Across.SelectedIndex=3;d.Down.SelectedIndex=3;}
        d.Seed.Value=large?118002:42173;d.TitleBox.Text="Foxglove Coast";d.Move.IsChecked=true;
        a=d.Plan;VerifyRoutes(a);Pause();
        Snap(d,Path.Combine(folder,"world-dialog.png"));
        SavePng(Bitmaps.From(a.Overview()),Path.Combine(folder,"atlas.png"));
        Click(d.Generate);
        for(int i=0;i<700 && d.Busy;i++)Pause();
        if(d.Failure!=null)throw d.Failure;
        Check(!d.Busy,"Finished drawing");Pump(launch);Pause();
        var maps=w.World.Maps.Skip(1).ToArray();
        Check(maps.Length==a.Hubs.Length && maps.All(m=>m.Folder==maps[0].Folder) && maps.Select(m=>m.Tileset).Distinct().Count()==maps.Length,"One new folder with editable fields and independent sheets");
        Check(w.World.Start.Map==maps[a.Home].Id && w.OpenNode.Id==maps[a.Home].Id,"Start and editor open in central clearing");
        var newEvents=w.BookModel.Events.Where(e=>e.Name.StartsWith("Road · ")).ToList();
        Check(newEvents.Count==4*a.Links.Count,"Two lanes, both ways on every road");
        foreach(var link in a.Links)foreach(bool from in new[]{true,false})for(int k=0;k<=1;k++)
        {
            int n=from?link.A:link.B,b=from?link.B:link.A;
            var p=a.Local(n,a.Gate(link,from,1,k));
            var q=a.Local(b,a.Gate(link,!from,3,k));
            var page=newEvents.Single(e=>e.Map==EventBook.FieldKey(maps[n].Id) && e.X==p.X && e.Y==p.Y).Pages.Single();
            var c=page.Commands.Single();
            Check(c.Op=="transfer" && c.Arg(0)==3 && c.Arg(1)==maps[b].Id && c.Arg(2)==q.X && c.Arg(3)==q.Y &&
                page.Trigger==EventTrigger.Touch && page.Priority==EventPriority.Below &&
                !newEvents.Any(e=>e.Map==EventBook.FieldKey(maps[b].Id) && e.X==q.X && e.Y==q.Y),
                $"ROAD {maps[n].Id} {p.X},{p.Y} -> {maps[b].Id} {q.X},{q.Y} face {c.Arg(4)}");
        }
        Check(w.Save(),"Save the connected world");
        string after=w.TestWorldJson(),events=w.BookModel.ToJson(),depth=w.DecorModel.ToJson();
        Pump(w.UndoStep(true));Pause();
        Check(prior==w.TestWorldJson() && priorEvents==w.BookModel.ToJson() && priorMarks==w.DecorModel.ToJson(),"Undo restores the project, events and start");
        Pump(w.UndoStep(false));Pause();
        Check(after==w.TestWorldJson() && events==w.BookModel.ToJson() && depth==w.DecorModel.ToJson(),"Redo restores world and events");
        var reload=new MainWindow(new GameDataChoice("Test","",assets)){Width=1400,Height=860};
        reload.Show();Pump(reload.Ready);Pump(reload.Open(reload.OpenNode));Pause();
        Check(reload.TestWorldJson()==after && reload.BookModel.ToJson()==events && reload.DecorModel.ToJson()==depth,"Reload the saved world, terrain and roads");
        var image=new Picture(a.Width*16,a.Height*16);
        int hills=0,ramps=0,foam=0,forest=0;
        for(int n=0;n<maps.Length;n++)
        {
            var m=reload.World.Map(maps[n].Id);
            Pump(reload.Open(Find(reload.Maps,MapKind.Field,m.Id)));Pause();
            if(n==a.Home)Snap(reload,Path.Combine(folder,"central.png"));
            var sheet=reload.World.Tilesets.Single(t=>t.Id==m.Tileset);
            var native=reload.OpenPicture.TilePictures;
            var art=MainWindow.CutTiles(reload.TilesetFile(sheet));
            var marks=reload.DecorModel.Depth[$"{MainWindow.FieldBase+m.Id}/0/32/32"];
            bool safe=true,aligned=true,match=true;
            foreach(var p in a.Cells(n))
            {
                var q=a.Local(n,p);var mark=marks[q.Y<<16|q.X];
                int id=reload.OpenTiles[q.Y,q.X],upper=reload.OpenUpper[q.Y,q.X];
                match&=id==mark.Tile && upper==(mark.Detail>=0?mark.Detail:mark.Crown);
                aligned&=(mark.Terrain=="auto:lake")==a.Water.Contains(p) && mark.Biome==a.Soil[p.Y,p.X];
                if(a.Road.Contains(p))safe&=mark.Terrain=="auto:path" && mark.Surface<=0 && upper<0 && sheet.Types[id-BookMap.OwnBase]==0;
                if(mark.Rise>0)hills++;
                if(mark.Ramp)ramps++;
                if(mark.WaterArt && mark.Detail>=0)foam++;
                if(mark.Terrain=="wild:tree")forest++;
                var ground=id>=BookMap.OwnBase?art[id-BookMap.OwnBase]:native[id];
                var over=upper>=BookMap.OwnBase?art[upper-BookMap.OwnBase]:null;
                for(int j=0;j<16;j++)for(int i=0;i<16;i++)
                {
                    int pixel=j*16+i;
                    uint ink=over!=null && over[pixel]>>24!=0?over[pixel]:ground[pixel];
                    int at=((p.Y*16+j)*image.Width+p.X*16+i)*4;
                    image.Bgra[at]=(byte)(ink>>16);image.Bgra[at+1]=(byte)(ink>>8);image.Bgra[at+2]=(byte)ink;image.Bgra[at+3]=255;
                }
            }
            Check(safe && aligned && match,$"{m.Name}  ·  saved tiles, coast, biome, upper layer and walkable road match");
        }
        SavePng(Bitmaps.From(image),Path.Combine(folder,"world.png"));
        Check(hills>0 && ramps>0 && foam>0 && forest>0,$"Hills {hills}, ramps {ramps}, animated shore {foam}, tree tiles {forest}");
        Pump(reload.Open(Find(reload.Maps,MapKind.Field,maps[a.Home].Id)));Pause();
        var village=reload.ShapePaint("Generate village");Pause();
        var builder=reload.Shapes;
        builder.VillageCount.Value=3;builder.ClearSite.IsChecked=true;
        Pump(builder.Pending);Pause();
        log(builder.VillageStatus);
        Snap(builder,Path.Combine(folder,"village-preview.png"));
        Check(builder.ApplyButton.IsEnabled && builder.VillageDoors.Count>0,"The village generator finds lots on a saved world road");
        var border=newEvents.Where(e=>e.Map==EventBook.FieldKey(maps[a.Home].Id)).ToList();
        Check(border.All(e=>!builder.Output.ContainsKey(new(e.X,e.Y))),"Village preview respects the road exits");
        Click(builder.ApplyButton);Pump(village);Pause();
        Check(border.All(e=>reload.BookModel.Events.Any(v=>v.Id==e.Id && v.Map==e.Map && v.X==e.X && v.Y==e.Y)),"Planting a village preserves road transfers");
        Pump(reload.UndoStep(true));Pause();
        Check(reload.BookModel.ToJson()==events && reload.DecorModel.ToJson()==depth && reload.TestWorldJson()==after,"Undo village independently of world");
        var population=reload.ShapePaint("Populate enemies");Pause();
        var field=reload.Shapes;
        field.PowerMode.SelectedIndex=5;field.EnemyCount.Value=4;Pause();
        var placements=field.Population.ToArray();
        Check(placements.Length>0 && placements.All(e=>e.Encounter.Rank==4 &&
            !string.IsNullOrWhiteSpace(e.Encounter.BossName) && !string.IsNullOrWhiteSpace(e.Encounter.Habitat)) &&
            placements.Select(e=>e.Encounter.BossName).Distinct().Count()==placements.Length,
            "Named minibosses read the saved continent's local habitats");
        Check(placements.All(e=>border.All(b=>Math.Max(Math.Abs(e.X-b.X),Math.Abs(e.Y-b.Y))>2) &&
            !a.Road.Contains(new(e.X+a.Origin(a.Home).X,e.Y+a.Origin(a.Home).Y))),
            "Default population avoids roads and border triggers");
        Click(field.ApplyButton);Pump(population);Pause();
        Check(border.All(e=>reload.BookModel.Events.Any(s=>s.Id==e.Id && s.Map==e.Map && s.X==e.X && s.Y==e.Y)) &&
            reload.BookModel.Events.Count(e=>e.Encounter?.Rank==4)==placements.Length,
            "Applying minibosses leaves every route in place");
        Pump(reload.UndoStep(true));Pause();
        Check(reload.BookModel.ToJson()==events && reload.DecorModel.ToJson()==depth && reload.TestWorldJson()==after,
            "Undo population independently of the generated world");
        var older=reload.MakeDarkFields(maps.Select(m=>m.Id).ToArray());
        Pump(older);Pause();
        Check(older.Result==maps.Length,"Retrofit every field in a generated legacy folder");
        var nightMaps=maps.Select(m=>reload.OppositeField(m.Id)).ToArray();
        var retroRoads=reload.BookModel.Events.Where(e=>e.Name.StartsWith("Road · ") && nightMaps.Any(id=>EventBook.FieldKey(id)==e.Map)).ToList();
        Check(retroRoads.Count==4*a.Links.Count,"All retrofitted roads are present");
        foreach(var road in retroRoads)
        {
            var command=road.Pages[0].Commands[0];
            int other=command.Arg(1);var dest=reload.DecorModel.Depth[$"{MainWindow.FieldBase+other}/0/32/32"];
            Check(nightMaps.Contains(other) && dest[command.Arg(3)<<16|command.Arg(2)].Terrain=="auto:path","Dark road arrives on a dark path");
        }
        int firstId=reload.World.NextMapId;
        Pump(reload.NewMapWindow(0));Pause();
        var nw=reload.MapWindowShown;
        Snap(nw,Path.Combine(folder,"new-map.png"));
        Click(nw.GetVisualDescendants().OfType<Button>().Single(t=>t.Content?.ToString()=="Create"));
        for(int i=0;i<90 && reload.OppositeField(firstId)==0;i++)Pause();
        Pause();
        Check(reload.World.Map(firstId)!=null && reload.World.Map(reload.OppositeField(firstId))!=null,"New map dialog automatically creates an editable twin");
        Check(reload.OpenNode.Id==firstId,"New map dialog keeps the original in view");
        reload.Close();
        log("OK continents");
    }
}
