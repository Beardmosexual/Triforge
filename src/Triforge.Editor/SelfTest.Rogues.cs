using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;
using Triforge.Modding;

namespace Triforge.Editor;
internal static partial class SelfTest
{
    private static void RogueTest(MainWindow w,string folder,string assets,Action<string> log)
    {
        int passed=0;
        void Check(bool ok,string what){if(!ok)throw new Exception("FAIL "+what);passed++;log("PASS "+what);}
        void Pause()=>Pump(Task.Delay(125));
        var rolls=new HashSet<EncounterTraits>();
        foreach(int habitat in Enumerable.Range(0,8))
            for(int i=0;i<750;i++)
            {
                var a=EncounterTraits.Roll(i,7,19,habitat,i%5,false);
                if(a!=EncounterTraits.Roll(i,7,19,habitat,i%5,false) || a.Ward!=Ward.None)
                    throw new Exception("Unstable or gated default roll");
                rolls.Add(a);
            }
        Check(rolls.Count>200,$"6000 repeatable rolls, {rolls.Count} distinct loadouts, no default weapon gates");
        Check(rolls.Select(t=>t.Arm).Distinct().Count()==9 && rolls.Select(t=>t.Hunt).Distinct().Count()==6 &&
            rolls.Select(t=>t.Build).Distinct().Count()==6 && rolls.Select(t=>t.Curse).Distinct().Count()==6,"All attacks, builds, effects and tactics reachable");
        Check(Enumerable.Range(0,1000).Select(i=>EncounterTraits.Roll(i,6,7,1,3,true).Ward).Distinct().Count()==4,"Opt-in restrictions include every counter");
        foreach(var ward in Enum.GetValues<Ward>())
        {
            for(int c=0;c<16;c++)foreach(int amount in new[]{0,1,8,100,249,250,251,252,253,254,255})
            {
                int dmg=EncounterTraits.Filter(ward,c,amount);
                bool allowed=ward switch {Ward.Fire=>c==11 || c==13,Ward.Ice=>c==12 || c==14,Ward.Arrows=>c==6 || c==9,_=>true};
                if(ward==Ward.None?dmg!=amount:allowed?dmg is <1 or >=249:dmg!=-1)throw new Exception($"{ward}/{c}/{amount}");
            }
            Check(true,$"{ward} checks 16 damage classes including freeze, burn, stun and transformation");
        }
        Check(new EncounterTraits(Build:Build.Tough).Stats(211,0)==(250,0) && new EncounterTraits(Build:Build.Slow).Stats(4,155)==(4,60),"Stat caps and speed priority");
        Check(FieldEncounters.Drain(3,12)==0 && FieldEncounters.Drain(0,16)==0 && FieldEncounters.Drain(128,16)==112,"No wallet or magic underflow");
        string before=w.BookModel.ToJson();
        var tool=new MainWindow.ShapeWindow(w,encounters:true);
        var world=new MainWindow.WorldRequest(9,4522,false,false,false,10,true,false){Rogue=true};
        var sites=(from x in Enumerable.Range(1,28) from y in Enumerable.Range(1,28) select new PixelPoint(x,y)).ToHashSet();
        tool.PlanWorldEnemies(world,sites);
        Check(tool.Population.Count==11 && tool.Population.Any(e=>e.Encounter.Traits!=null) &&
            tool.Population.All(e=>e.Encounter.Traits==null || e.Encounter.Traits.Ward==Ward.None),"Whole-world roll creates variants without weapon gates");
        tool.PlanWorldEnemies(world with {Rogue=false},sites);
        Check(tool.Population.All(e=>e.Encounter.Traits==null),"Whole-world classic toggle");
        tool.Close();
        var work=w.ShapePaint("Populate enemies");Pause();var d=w.Shapes;
        string Layout()=>string.Join(",",d.Population.Select(e=>$"{e.X}/{e.Y}/{e.Pages[0].Sprite}/{e.Encounter.Rank}"));
        string Powers()=>string.Join(",",d.Population.Select(e=>e.Encounter.Traits?.Describe()));
        d.EnemyCount.Value=18;d.EnemySpacing.Value=3;d.WildSeed.Value=4642;Pause();
        string classic=Layout();
        Check(d.Population.Count==18 && d.Population.All(e=>e.Encounter.Traits==null),"Old encounter settings remain classic");
        d.TraitMode.SelectedIndex=1;d.TraitRate.Value=100;Pause();
        Check(d.Population.All(e=>e.Encounter.Traits is {Ward:Ward.None}) && Layout()==classic,"Same positions, species and ranks after enabling variants");
        string plan=Powers();d.WildSeed.Value=71;Check(Powers()!=plan,"Shuffle produces new traits");
        d.WildSeed.Value=4642;Check(Powers()==plan,"Seed restores exact preview");
        d.TraitRate.Value=0;Check(d.Population.All(e=>e.Encounter.Traits==null),"Zero rate disables variants");
        d.TraitRate.Value=100;Pause();Snap(d,Path.Combine(folder,"seeded.png"));
        d.TraitMode.SelectedIndex=2;d.TraitHunt.SelectedIndex=5;d.TraitArm.SelectedIndex=7;d.TraitCurse.SelectedIndex=3;
        d.TraitWard.SelectedIndex=3;d.TraitBuild.SelectedIndex=1;d.TraitHue.SelectedIndex=5;
        d.SpeciesChoice.SelectedIndex=Array.IndexOf(MainWindow.ShapeWindow.FieldRoster,SpriteId.GreenSwordSoldier)+1;
        d.SpawnMode.SelectedIndex=1;d.PowerMode.SelectedIndex=1;d.EnemyCount.Value=1;
        void Pin(int x,int y){d.CanvasMap.TestPress(new(x,y),false);d.CanvasMap.TestRelease(new(x,y));Pause();}
        Pin(21,15);
        var ninja=new EncounterTraits(Hunt.Ambush,Arm.Dash,Curse.StealCoins,Ward.Arrows,Build.Speedy,Hue.Dusk);
        Check(d.EnemyPins[new(21,15)].Encounter.Traits==ninja,"Pin a speedy coin-stealing ninja with arrow weakness");
        Snap(d,Path.Combine(folder,"custom.png"));
        d.TraitHunt.SelectedIndex=1;d.TraitArm.SelectedIndex=3;d.TraitCurse.SelectedIndex=1;d.TraitWard.SelectedIndex=2;
        d.TraitBuild.SelectedIndex=4;d.TraitHue.SelectedIndex=0;Pin(9,15);
        d.TraitArm.SelectedIndex=4;d.TraitCurse.SelectedIndex=2;d.TraitWard.SelectedIndex=1;Pin(15,8);
        Check(d.EnemyPins.Count==3 && d.Population.Count==3 && d.Population.Select(e=>e.Encounter.Traits.Tint).Distinct().Count()==3,
            "Three independent color and power combinations of one species");
        d.ApplyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump(work);Pause();
        string saved=w.BookModel.ToJson();
        Check(saved!=before && EventBook.FromJson(saved).ToJson()==saved,"Trait data round-trips");
        Pump(w.UndoStep(true));Pause();Check(w.BookModel.ToJson()==before,"One undo restores original event book");
        Pump(w.UndoStep(false));Pause();Check(w.BookModel.ToJson()==saved,"Redo restores exact combinations");
        Check(w.Save(),"Save editable arena");
        var reload=new MainWindow(new GameDataChoice("Test","",assets)){Width=1400,Height=860};
        reload.Show();Pump(reload.Ready);Pump(reload.Open(reload.OpenNode));Pause();
        Check(reload.BookModel.ToJson()==saved && reload.BookModel.Events.Any(e=>e.Encounter?.Traits==ninja),"Reopen with traits intact");
        reload.Close();
        log($"Rogues: {passed} checks");
    }
}
