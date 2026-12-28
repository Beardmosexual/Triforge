using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;
using Triforge.Modding;
using P = Triforge.ZeldaGame.Player;
using R = Triforge.ZeldaGame.Ram;

namespace Triforge.Editor;
internal static partial class SelfTest
{
    private static void HazardTest(MainWindow w,string folder,string assets,Action<string> log)
    {
        void Check(bool ok,string what){log((ok?"PASS ":"FAIL ")+what);if(!ok)throw new Exception(what);}
        const int pink=SpectralMotion.Pool,lava=SpectralMotion.Lava;
        Check(SpectralMotion.Kind("dark:pool",0)==pink && SpectralMotion.Kind("auto:lake",lava)==0,"Legacy springs and ordinary water");
        Check(Enumerable.Range(0,256).All(k=>FieldTerrain.WetAt(0x9009,k%16,k/16)==((k%16<8)==(k/16<8))),"Exact eight-pixel shoreline masks");
        Check(!FieldTerrain.WetAt(-1,0,0) && !FieldTerrain.WetAt(0x8888,9,5),"No hazard on unknown or deep water");
        Check(P.StickySpeed(20)==12 && P.StickySpeed(1)==1 && P.StickySpeed(0)==0,"Slow walking without changing zero or stalling");
        var e=new FieldTerrain.Exposure();
        (int drain,int damage) Advance(int frames,int type,int magic=0,bool vulnerable=true)
        {
            int spent=0,harm=0;
            for(int f=0;f<frames;f++){var tick=e.Step(type,magic-spent,vulnerable);spent+=tick.drain;harm+=tick.damage;}
            return (spent,harm);
        }
        Check(Advance(59,pink,3)==(0,0) && Advance(1,pink,3)==(3,0),"Last magic absorbs whole poison pulse");
        Check(Advance(60,pink)==(0,2) && e.Remaining==240,"Health follows empty magic");
        Check(Advance(239,0,8)==(8,4) && e.Remaining==1 && Advance(1,0)==(0,2) && e.Remaining==0,"Four seconds of active play after leaving");
        Check(Advance(180,0)==(0,0),"Poison expires");
        Advance(35,pink);e.Heal(false);
        Check(Advance(260,0)==(0,0) && e.Remaining==0,"Healing clears poison");
        Advance(35,pink);e.Heal(true);
        Check(Advance(150,pink)==(0,0) && e.Remaining==0,"Healing while wading grants protection until exit");
        Advance(1,0);Check(Advance(60,pink,24)==(8,0),"Re-entry poisons again");
        e.Clear();
        Check(Advance(1,lava,128)==(0,4) && Advance(59,lava,128)==(0,0) && Advance(1,lava,128)==(0,4),"Lava burns at most once per second and bypasses magic");
        Check(Advance(120,0)==(0,0) && Advance(180,lava,0,false)==(0,0),"No residual burn or damage during invulnerability");
        e.Clear();
        void Wait()=>Pump(Task.Delay(140));
        void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        w.DecorModel.Depth.Clear();
        var original=(int[,])w.OpenTiles.Clone();
        w.OpenGenerator();var d=w.Shapes;
        void Ready(){Pump(d.Pending);Wait();}
        d.Climate.SelectedIndex=12;Ready();
        log("Studio: "+d.GeneratorStatus.Text);
        Snap(w,Path.Combine(folder,"badlands.png"));
        Check(d.ApplyButton.IsEnabled && d.Output.Values.Any(m=>m.Biome==15) && d.Output.Values.Any(m=>m.Plant==lava),"Volcanic generator, basalt and lava");
        Check(d.Output.Values.All(m=>m.Plant!=pink),"No unintended poisonous pools");
        Check(d.Output.Values.Any(m=>m.Cascade is {Lava:true,Magenta:false}),"Auto falls follow volcanic terrain");
        d.Locks["Water"].IsChecked=true;d.Climate.SelectedIndex=1;Ready();
        Check(d.Output.Values.Any(m=>m.Plant==lava) && d.Output.Values.All(m=>m.Plant!=pink),"Locked lava survives changing forest biome");
        w.FinishGenerator(false);Wait();
        var action=w.ShapePaint();Wait();d=w.Shapes;d.Material.SelectedItem="Wilderness";d.Climate.SelectedIndex=12;Ready();
        Snap(d,Path.Combine(folder,"wilderness.png"));
        Check(d.ApplyButton.IsEnabled && d.Output.Values.Any(m=>m.Biome==15) && d.Output.Values.Any(m=>m.Plant==lava),"Volcanic Wilderness");
        var locked=d.Output.Where(k=>k.Value.Plant==lava).Select(k=>k.Key).ToHashSet();
        d.Scope.SelectedIndex=1;Click(d.Improve);Ready();
        Check(locked.SetEquals(d.Output.Where(k=>k.Value.Plant==lava).Select(k=>k.Key)),"Refine preserves molten pools");
        d.Close();Pump(action);Wait();
        Check(original.Cast<int>().SequenceEqual(w.OpenTiles.Cast<int>()),"Previews leave original tiles alone");
        void Open(string name)
        {
            action=w.ShapePaint();Wait();d=w.Shapes;d.Material.SelectedItem=name;d.Shape.SelectedIndex=1;
        }
        void Stroke(int x,int y,int u,int v)
        {
            d.CanvasMap.TestPress(new(x,y),false);d.CanvasMap.TestDrag(new(u,v));d.CanvasMap.TestRelease(new(u,v));Ready();
        }
        void Commit()
        {
            Check(d.ApplyButton.IsEnabled,"Apply "+d.Style);Click(d.ApplyButton);Pump(action);Wait();
        }
        Open("Blend biomes");d.RegionPicker.SelectedIndex=15;Stroke(15,0,29,29);
        Check(d.Output.Values.Any(m=>m.Biome==15),"Blend volcanic ground");Commit();
        Open("Biome brush");d.Species.SelectedIndex=pink;Stroke(6,8,10,20);
        Check(d.Output.Values.Any(m=>m.Plant==pink && m.Surface==0x9999),"Paint magenta");Commit();
        Open("Biome brush");d.Species.SelectedIndex=lava;Stroke(18,8,23,20);
        Check(d.Output.Values.Any(m=>m.Plant==lava && m.Surface==0x9999) && d.Output.Values.Any(m=>m.Plant==lava && m.Surface!=0x9999),"Brush and curved lava edge masks");
        Check(Enumerable.Range(0,8).Select(d.WaveSample).Distinct().Count()==8,"Eight animation frames");
        Snap(d,Path.Combine(folder,"both.png"));Commit();
        Open("Biome brush");d.Species.SelectedIndex=lava;Stroke(11,10,14,17);
        Check(d.Output[new(10,13)].Plant==pink && d.Output[new(11,13)].Plant==lava,"Neighboring materials retain their own banks");
        d.Close();Pump(action);Wait();
        int[,] applied=(int[,])w.OpenUpper.Clone();
        Pump(w.UndoStep(true));Wait();Check(w.OpenUpper[14,20]<0 && w.OpenUpper[14,8]>=0,"Undo lava only");
        Pump(w.UndoStep(false));Wait();Check(applied.Cast<int>().SequenceEqual(w.OpenUpper.Cast<int>()),"Redo lava");
        Open("Blend biomes");d.RegionPicker.SelectedIndex=1;Stroke(3,7,24,21);
        Check(d.Output.Values.Any(m=>m.Plant==pink) && d.Output.Values.Any(m=>m.Plant==lava),"Reblending retains separate materials");
        d.Close();Pump(action);Wait();
        Check(w.Save(),"Save two hazards");
        var reload=new MainWindow(new GameDataChoice("Test","",assets)){Width=1400,Height=860};
        reload.Show();Pump(reload.Ready);Pump(reload.Open(reload.OpenNode));Wait();
        Check(applied.Cast<int>().SequenceEqual(reload.OpenUpper.Cast<int>()) && w.DecorModel.ToJson()==reload.DecorModel.ToJson(),"Reopen art, hazard types and masks");
        reload.Close();
        int field=w.MakeField("Lava crossing",0,30,30,44);
        Pump(w.Open(Find(w.Maps,MapKind.Field,field)));Wait();
        Open("Hills & ramps");Stroke(2,3,10,15);Stroke(19,3,27,15);Commit();
        Open("Biome brush");d.Species.SelectedIndex=lava;Stroke(12,2,17,16);Commit();
        Open("Dirt path");d._size.Value=3;d.Shape.SelectedIndex=0;Stroke(6,9,23,9);
        Check(d.Output[new(14,9)] is {Plant:lava,Crossing:{Tunnel:false}},"Bridge retains hazardous underpass");
        Snap(d,Path.Combine(folder,"bridge.png"));Commit();
        Check(w.Save(),"Save crossing map "+field);
        var snapshot=(byte[])R.g_ram.Clone();
        bool wasPoisoned=P.FieldPoisoned;
        try
        {
            foreach(byte kind in new byte[]{3,4,5})
            {
                R.main_module_index=9;R.submodule_index=R.link_incapacitated_timer=R.button_mask_b_y=0;
                R.link_health_current=R.link_health_capacity=24;R.link_magic_power=kind==4?(byte)8:(byte)128;
                P.FieldPoisoned=true;R.filtered_joypad_H=P.kJoypadH_Y;
                R.link_item_bottle_index=1;R.Set_link_bottle_info(0,kind);
                P.LinkItem_Bottle();
                Check(R.Get_link_bottle_info(0)==2 && P.FieldPoisoned==(kind==4) && R.main_module_index==14,
                    "Native potion at full health "+kind);
            }
        }
        finally{snapshot.CopyTo(R.g_ram,0);P.FieldPoisoned=wasPoisoned;}
    }
}
