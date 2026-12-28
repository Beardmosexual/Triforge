using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class ContinentWindow
    {
        private sealed record LandSettings(int Sea=50,int Roads=40,int Scenery=58,WorldGeography Shape=null);
        private sealed record WorldPreset(int Version,string Name,int Seed,int Columns,int Rows,int Size,
            LandSettings Land,Dictionary<string,bool> Options,int[][] Rates)
        {
            internal bool Valid=>Version==1 && !string.IsNullOrWhiteSpace(Name) && Name.Length<=42 &&
                Seed is >=1 and <=999999 && Columns is >=2 and <=5 && Rows is >=2 and <=5 && Size is >=0 and <=3 &&
                Land is {Sea:>=0 and <=100,Roads:>=0 and <=100,Scenery:>=0 and <=100,Shape.Valid:true} &&
                Options!=null &&
                Rates?.Length==Kinds.Length && Rates.All(row=>row?.Length is 4 or 5 && row.All(v=>v is >=0 and <=100));
        }

        private static IReadOnlyDictionary<string,LandSettings> StartingLand()
        {
            static int[] Weights(params (int kind,int weight)[] edits)
            {
                var result=Enumerable.Repeat(100,16).ToArray();
                foreach(var (kind,weight) in edits)result[kind]=weight;
                return result;
            }
            return new Dictionary<string,LandSettings>
            {
                ["Original landscape"]=new(),
                ["River country"]=new(40,55,60,new(40,35,60,65,6,125,55,
                    Weights((4,135),(5,200),(9,140),(12,175),(14,145)))),
                ["High mountain passes"]=new(30,20,38,new(56,88,40,68,3,85,90,
                    Weights((2,190),(3,200),(7,45),(11,195),(15,165)))),
                ["Sunlit coast"]=new(73,48,28,new(82,24,23,70,1,85,34,
                    Weights((4,20),(5,25),(6,200),(7,180),(13,185),(15,175)))),
                ["Flooded forest"]=new(62,24,88,new(68,44,82,62,4,165,78,
                    Weights((4,185),(5,135),(8,235),(10,165),(12,175),(14,200)))),
                ["Open plains"]=new(20,90,26,new(22,10,48,85,2,90,12,
                    Weights((2,25),(3,60),(8,60),(9,260),(13,150))))
            };
        }

        private void ApplyLand(LandSettings land,bool mix=true)
        {
            var shape=land.Shape??WorldGeography.Standard;
            _sea.Value=land.Sea;_extra.Value=land.Roads;_scenery.Value=land.Scenery;
            _coasts.Value=shape.Coast;_hills.Value=shape.Hills;_rain.Value=shape.Rain;
            _rivers.Value=shape.Rivers;_breadth.Value=shape.Breadth;_bends.Value=shape.Bends;
            if(!mix)return;
            _patches.Value=shape.Patches;
            foreach(int kind in Kinds)_weights[kind].Value=shape.Weights?[kind]??100;
        }

        // Names are stable identifiers in the saved file. A preset never
        // moves the project's start or replaces the user's new world title.
        private Dictionary<string,CheckBox> SavedSwitches()=>new(){
            [nameof(Pair)]=Pair,[nameof(WalkEdges)]=WalkEdges,[nameof(Populate)]=Populate,[nameof(Residents)]=Residents};
        private WorldPreset Snapshot(string name)=>new(1,name,(int)(Seed.Value??0),Across.SelectedIndex+2,Down.SelectedIndex+2,
            Extent.SelectedIndex,new((int)_sea.Value,(int)_extra.Value,(int)_scenery.Value,ReadLandscape()),
            SavedSwitches().ToDictionary(p=>p.Key,p=>p.Value.IsChecked==true),_chances.Select(row=>(int[])row.Clone()).ToArray());

        private void Restore(WorldPreset p,bool seed)
        {
            Across.SelectedIndex=p.Columns-2;Down.SelectedIndex=p.Rows-2;Extent.SelectedIndex=p.Size;
            if(seed)Seed.Value=p.Seed;

            ApplyLand(p.Land);
            foreach(var (key,box) in SavedSwitches())
                if(p.Options.TryGetValue(key,out bool value))box.IsChecked=value;
            if(Pair.IsChecked!=true)ShowNight.IsChecked=false;
            _chances=p.Rates.Select(row=>row.Take(4).ToArray()).ToArray();
            _loadBiome();
        }

        private void PresetPage(StackPanel page,Action preview)
        {
            var built=StartingLand();
            page.Children.Add(Section("Starting landscapes"));
            page.Children.Add(FinePrint("Try a different landscape on the same seed. These change only Terrain and Biomes."));
            var styles=new ComboBox{ItemsSource=built.Keys.ToArray(),SelectedIndex=1,HorizontalAlignment=HorizontalAlignment.Stretch};
            page.Children.Add(styles);
            var tryStyle=SmallButton("Apply landscape");
            page.Children.Add(tryStyle);
            tryStyle.Click+=(_,_)=>{
                if(styles.SelectedItem is string name)ChangeTogether(()=>ApplyLand(built[name]),preview);
            };

            page.Children.Add(Section("My world presets"));
            page.Children.Add(FinePrint("Save world size, terrain, biome weights, and population across projects. The name and player start stay yours."));
            var list=new ComboBox{HorizontalAlignment=HorizontalAlignment.Stretch,PlaceholderText="Choose a saved preset"};
            var useSeed=new CheckBox{Content="Restore saved seed",IsChecked=true};
            var load=SmallButton("Load");var remove=SmallButton("Delete");
            var title=new TextBox{PlaceholderText="Preset name",MaxLength=42};
            var save=SmallButton("Save new preset");
            var notice=FinePrint("");
            var row=new StackPanel{Orientation=Orientation.Horizontal,Spacing=6,Children={load,remove}};
            page.Children.Add(list);page.Children.Add(useSeed);page.Children.Add(row);
            page.Children.Add(title);page.Children.Add(save);page.Children.Add(notice);
            var folder=Path.Combine(PlayerFiles,"LauncherData","WorldPresets");
            ToolTip.SetTip(list,folder);
            var files=new List<(WorldPreset Entry,string File)>();
            string deleting=null;
            void CancelDelete(){deleting=null;remove.Content="Delete";}
            void Reload(string select=null)
            {
                CancelDelete();files.Clear();
                int skipped=0;
                try
                {
                    if(Directory.Exists(folder))
                    foreach(string path in Directory.EnumerateFiles(folder,"*.json"))
                    {
                        if(!Guid.TryParseExact(Path.GetFileNameWithoutExtension(path),"N",out _))continue;
                        try
                        {
                            if(new FileInfo(path).Length>65536){skipped++;continue;}
                            var entry=JsonSerializer.Deserialize<WorldPreset>(File.ReadAllText(path));
                            if(entry?.Valid==true)files.Add((entry,path));else skipped++;
                        }
                        catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException){skipped++;}
                    }
                }
                catch(Exception e) when(e is IOException or UnauthorizedAccessException){notice.Text=e.Message;}
                files.Sort((a,b)=>StringComparer.OrdinalIgnoreCase.Compare(a.Entry.Name,b.Entry.Name));
                list.ItemsSource=files.Select(f=>f.Entry.Name).ToArray();
                list.SelectedIndex=files.Count==0?-1:Math.Max(0,files.FindIndex(f=>f.File==select));
                list.IsEnabled=useSeed.IsEnabled=load.IsEnabled=remove.IsEnabled=files.Count>0;
                if(skipped>0)notice.Text=$"Skipped {skipped} unreadable presets.";
            }
            list.SelectionChanged+=(_,_)=>CancelDelete();
            save.Click+=(_,_)=>{
                CancelDelete();
                string name=title.Text?.Trim();
                if(string.IsNullOrEmpty(name)){notice.Text="Give your preset a name.";return;}
                if(files.Any(f=>string.Equals(name,f.Entry.Name,StringComparison.OrdinalIgnoreCase)))
                {notice.Text="Choose a different name to keep both presets.";return;}
                var entry=Snapshot(name);
                if(!entry.Valid){notice.Text="Check the seed and map dimensions first.";return;}
                string path=Path.Combine(folder,Guid.NewGuid().ToString("N")+".json");
                try
                {
                    Directory.CreateDirectory(folder);
                    File.WriteAllText(path+".tmp",JsonSerializer.Serialize(entry,new JsonSerializerOptions{WriteIndented=true}));
                    File.Move(path+".tmp",path);
                    notice.Text=$"Saved {name} with seed {entry.Seed}.";title.Text="";Reload(path);
                }
                catch(Exception e) when(e is IOException or UnauthorizedAccessException){notice.Text=e.Message;}
            };
            load.Click+=(_,_)=>{
                CancelDelete();
                if((uint)list.SelectedIndex>=files.Count)return;
                var p=files[list.SelectedIndex].Entry;
                ChangeTogether(()=>Restore(p,useSeed.IsChecked==true),preview);
                notice.Text=$"Loaded {p.Name}  ·  seed {Seed.Value}.";
            };
            remove.Click+=(_,_)=>{
                if((uint)list.SelectedIndex>=files.Count)return;
                var item=files[list.SelectedIndex];
                if(deleting!=item.File)
                {
                    deleting=item.File;remove.Content="Confirm delete";
                    notice.Text=$"Delete {item.Entry.Name}? Your maps stay intact.";return;
                }
                try{File.Delete(item.File);notice.Text="Removed "+item.Entry.Name+".";Reload();}
                catch(Exception e) when(e is IOException or UnauthorizedAccessException){notice.Text=e.Message;}
            };
            Reload();
        }
    }
}
