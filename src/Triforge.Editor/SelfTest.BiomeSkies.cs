using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;
using Triforge.Modding;
using A=Triforge.Modding.AtmosphereKind;
using Sky=Triforge.Editor.Views.MainWindow.BiomeSkies;

namespace Triforge.Editor;
internal static partial class SelfTest
{
    private static void BiomeSkyTest(MainWindow w,string folder,string assets,Action<string> log)
    {
        void Check(bool ok,string what){log((ok?"PASS ":"FAIL ")+what);if(!ok)throw new Exception(what);}
        void Pause()=>Pump(Task.Delay(130));
        void Press(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var seeds=Enumerable.Range(1,2048).ToArray();
        bool Odd(A k)=>k is A.Wisps or A.UpwardRain;
        void Validate(IEnumerable<FieldOverlay> choices,bool dark,string tag)
        {
            var all=choices.ToArray();
            Check(all.All(x=>x is {Enabled:true,FromBiome:true} && (!x.Stacked || dark && x.Kind!=x.Second)),
                tag+" valid layer combinations");
            int rare=all.Count(x=>Odd(x.Kind)||Odd(x.Second)),two=all.Count(x=>x.Stacked);
            Check(dark?two is >880 and <1170 && rare is >300 and <530:two==0 && rare is >125 and <300,
                $"{tag} · {rare} surprises, {two} pairs per 2,048 seeds");
        }
        for(int k=0;k<13;k++)Validate(seeds.Select(i=>Sky.Climate(k,i)),k is >=8 and <=11,"Terrain "+k);
        for(int k=2;k<=15;k++)Validate(seeds.Select(i=>Sky.Region(k,i,2,k>=10)),k>=10,"Region "+k);
        Check(Sky.Climate(12,1842)==Sky.Climate(12,1842) && Sky.Climate(2,10)!=Sky.Climate(11,10),"Stable choice per seed and biome");
        Check(Sky.Climate(11,3,true)==Sky.Climate(11,3),"Dark preset can use either world");
        var fx=new FieldAtmosphere();
        byte[] Render(FieldOverlay sky,long frame)
        {
            const int w=256,h=224;
            byte[] b=new byte[w*h*4];fx.Render(w,h,sky,frame);
            for(int y=0;y<h;y++)fx.Composite(b,y*w*4,y);
            return b;
        }
        var kinds=Enum.GetValues<A>().Skip(1).ToArray();
        int tested=0;
        foreach(var a in kinds)foreach(var b in kinds)
        {
            if(a==b)continue;
            var both=new FieldOverlay(a,49,-30,90){Second=b,SecondAmount=45};
            byte[] pair=Render(both,87);
            Check(!pair.SequenceEqual(Render(both with{Second=A.None},87)) &&
                !pair.SequenceEqual(Render(both with{SecondAmount=12},87)) &&
                !pair.SequenceEqual(Render(both,103)) && pair.SequenceEqual(Render(both,87)),
                $"{a} and {b} both contribute and repeat");
            tested++;
        }
        Check(tested==90,"Every ordered pair including fog in either position");
        var old=new FieldOverlay(A.Embers);
        Check(Render(old,82).SequenceEqual(Render(old with {Second=A.Embers,SecondAmount=99},82)) &&
            Render(old,82).SequenceEqual(Render(old with{Second=(A)92,SecondAmount=55},82)),"Duplicate and unknown secondary layers ignored");
        var trial=new MainWindow.ShapeWindow(w,studio:true);
        int volcanic=0;int chosen=0;
        for(int i=1;i<=36;i++)
        {
            var light=trial.PlanContinent(3,3,1031*i,50,50);
            var night=trial.PlanNight(light);
            int count=Enumerable.Range(0,9).Count(n=>night.ClimateOf(n)==15);
            volcanic+=count;if(count>0 && chosen==0)chosen=light.Seed;
        }
        log($"Volcanic maps {volcanic} / 324, example seed {chosen}");
        Check(volcanic>0 && volcanic<100,"Volcanic maps coexist with other regions");
        trial.Close();
        int id=w.OpenNode.Id;
        var original=w.World.Map(id).Overlay;
        w.DecorModel.Depth.Clear();
        w.OpenGenerator();var d=w.Shapes;d.DarkCollection.SelectedIndex=1;
        int seed=seeds.First(i=>Sky.Climate(10,i) is {Kind:A.Fog,Second:A.Wisps});
        d.Climate.SelectedIndex=10;d.WildSeed.Value=seed;Pump(d.Pending);Pause();
        var saved=Sky.Climate(10,seed);
        Check(d.MatchSky.IsChecked==true && d.PlannedSky==saved && w.World.Map(id).Overlay==original,"Generate previews a pair without changing the field");
        d.Sliders["Coverage"].Value=50;Pump(d.Pending);
        Check(!d.MatchSky.IsEnabled && d.PlannedSky==null,"Partial coverage keeps the old sky");
        d.Sliders["Coverage"].Value=100;Pump(d.Pending);Pause();
        Snap(w,Path.Combine(folder,"generator.png"));
        Press(d.ApplyButton);Pump(w.GeneratorCommit);Pause();
        Check(w.World.Map(id).Overlay==saved,"Apply field with both effects");
        Pump(w.UndoStep(true));Pause();Check(w.World.Map(id).Overlay==original,"Undo restores the original sky");
        Pump(w.UndoStep(false));Pause();Check(w.World.Map(id).Overlay==saved,"Redo restores both effects");
        MainWindow.OverlayEditor Edit()
        {
            Pump(w.FieldProperties(id));Pause();
            return w.MapWindowShown.GetVisualDescendants().OfType<MainWindow.OverlayEditor>().Single();
        }
        void Done(string s)
        {
            Press(w.MapWindowShown.GetVisualDescendants().OfType<Button>().First(b=>b.Content as string==s));Pause();
        }
        var box=Edit();
        log($"Expected {saved} actual {box.Value}");
        Check(box.Value==saved,"Properties open without changing the generated settings");
        box.SecondAmount.BringIntoView();Pause();box.Speed.BringIntoView();Pause();
        Snap(w.MapWindowShown,Path.Combine(folder,"paired.png"));
        box.Second.SelectedIndex=(int)A.UpwardRain;box.SecondAmount.Value=55;
        Done("Cancel");Check(w.World.Map(id).Overlay==saved,"Cancel leaves generated effects intact");
        box=Edit();box.Second.SelectedIndex=(int)A.UpwardRain;box.SecondAmount.Value=50;
        Done("OK");var manual=w.World.Map(id).Overlay;
        Check(manual is {FromBiome:false,Second:A.UpwardRain,SecondAmount:50},"Editing a pair protects it from future generation");
        w.OpenGenerator();d=w.Shapes;d.Climate.SelectedIndex=12;d.OverwriteTerrain.IsChecked=true;Pump(d.Pending);
        Check(!d.MatchSky.IsChecked.Value && d.PlannedSky==null && d.ApplyButton.IsEnabled,"Regeneration preserves authored effects by default");
        w.FinishGenerator(false);Pause();
        var action=w.ShapePaint("Wilderness");Pause();d=w.Shapes;
        d.MatchSky.IsChecked=true;d.Climate.SelectedIndex=0;
        Press(d.Improve);Pump(d.Pending);Check(d.PlannedSky==null,"Refine leaves atmosphere intact");
        Press(d.GenerateLand);d._drawnArea.IsChecked=true;Pump(d.Pending);
        Check(d.PlannedSky==null && !d.MatchSky.IsEnabled,"Drawn area leaves the whole-map sky alone");
        d._drawnArea.IsChecked=false;
        d.Close();Pump(action);Pause();
        Check(w.Save(),"Save edited layer pair");
        var reload=new MainWindow(new GameDataChoice("Test","",assets)){Width=1400,Height=860};
        reload.Show();Pump(reload.Ready);Pump(reload.Open(reload.OpenNode));Pause();
        Check(reload.World.Map(id).Overlay==manual,"Both effects and amounts survive reopen");
        reload.Close();
        var maker=new MainWindow.ShapeWindow(w,studio:true);
        var plan=maker.PlanContinent(3,3,chosen,50,50,landscape:new(ClassicDark:false));var dark=maker.PlanNight(plan);maker.Close();
        var make=w.MakeContinent(plan,"Fire and mist",false,52,night:dark);
        Pump(make);Pause();
        var twins=w.DecorModel.WorldPairs.TakeLast(9).ToArray();
        int lava=0,pink=0;
        for(int n=0;n<twins.Length;n++)
        {
            int key=twins[n].Dark;
            var node=w.World.Map(key);
            Check(node.Overlay==Sky.Region(dark.ClimateOf(n),dark.Seed,n,true),"World match for "+node.Name);
            var map=w.DecorModel.Depth[$"{MainWindow.FieldBase+key}/0/32/32"];
            foreach(var p in dark.Cells(n))
            {
                var q=dark.Local(n,p);
                if(!map.TryGetValue(q.Y<<16|q.X,out var m) || m.Terrain!="dark:pool")continue;
                if(dark.Road.Contains(p) || dark.Reserve.Contains(p) || dark.Water.Contains(p) || m.Rise>0 ||
                    m.Biome==15 && m.Plant!=32 || m.Biome==14 && m.Plant!=20)throw new Exception("Pool placed on reserved ground or wrong climate");
                if(m.Plant==32)lava++;if(m.Plant==20)pink++;
            }
            log($"Field {key} {node.Name} {node.Overlay}");
        }
        Check(lava>0,$"Lava cells {lava}, magenta cells {pink}, all off routes");
        Check(w.Save(),"Save atmospheric world");
    }
}
