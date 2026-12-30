using Avalonia;
using Triforge.Editor.Views;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    private static void SpeedTest(MainWindow w,string folder,Action<string> log)
    {
        void Check(bool ok,string label){log((ok?"PASS ":"FAIL ")+label);if(!ok)throw new Exception(label);}
        w.DecorModel.Depth.Clear();
        foreach(int size in Environment.GetCommandLineArgs().Contains("--big")?new[]{96}:new[]{30,64})
        {
            if(size!=30)
            {
                var map=w.World.Map(w.OpenNode.Id);
                w.ChangeField(map.Id,map.Name,map.Folder,size,size,map.Look,map.Music,map.Weather);
                Pump(Task.Delay(280));Pump(w.Open(w.OpenNode));Pump(Task.Delay(140));
                for(int y=0;y<size;y++)for(int x=0;x<size;x++)w.OpenTiles[y,x]=52;
            }
            var tiles=(int[,])w.OpenTiles.Clone();
            var clock=System.Diagnostics.Stopwatch.StartNew();
            w.OpenGenerator();var d=w.Shapes;
            void Time(string mode,Action change=null)
            {
                long begin=GC.GetAllocatedBytesForCurrentThread();
                if(change!=null){clock.Restart();change();}
                Pump(d.Pending);
                log($"MEASURE {size} {mode} {clock.ElapsedMilliseconds} ms  {(GC.GetAllocatedBytesForCurrentThread()-begin)/1024} KiB  {d.GeneratorStatus.Text}");
                if(d.Compare.IsChecked!=true && !d.ApplyButton.IsEnabled)throw new Exception(d.GeneratorStatus.Text);
            }
            Time("open");
            foreach(int value in new[]{54,87,36,14,78})Time("flowers",()=>d.Sliders["Flowers"].Value=value);
            foreach(int value in new[]{23,95,47})Time("trees",()=>d.Sliders["Tree density"].Value=value);
            Time("ledges",()=>d.ShowSlopes.IsChecked=true);
            Time("normal",()=>d.ShowSlopes.IsChecked=false);
            Time("original",()=>d.Compare.IsChecked=true);
            Time("preview",()=>d.Compare.IsChecked=false);
            Check(d.ReusedLand==8 && d.ReusedPreview==3,"Growth edits and display toggles reuse the correct layers");
            foreach(int value in new[]{552,730,812})Time("seed",()=>d.WildSeed.Value=value);
            Time("water",()=>d.Sliders["Lake size"].Value=55);
            Time("shrub",()=>d.Sliders["Underbrush"].Value=70);
            SavePng(d.CanvasMap.Bitmap,Path.Combine(folder,"world-"+size+".png"));
            string Layout()
            {
                var ids=new Dictionary<string,int>();
                string Key(string id)
                {
                    if(id==null)return null;
                    if(!ids.ContainsKey(id))ids[id]=ids.Count;
                    return ids[id].ToString();
                }
                return System.Text.Json.JsonSerializer.Serialize(d.Output.OrderBy(k=>k.Key.Y).ThenBy(k=>k.Key.X)
                    .Select(k=>new{k.Key.X,k.Key.Y,Mark=k.Value with{Stamp=Key(k.Value.Stamp)},Top=d.Canopy.GetValueOrDefault(k.Key,-1)}));
            }
            var marks=Layout();
            var art=new Dictionary<int,uint[]>(d.TerrainPictures);
            var types=new Dictionary<int,int>(d._extraTypes);
            var count=d.ReusedLand;
            Time("rebuild",()=>d.Sliders["Lake size"].Value=36);
            Time("rebuild",()=>d.Sliders["Lake size"].Value=55);
            Check(d.ReusedLand==count && marks==Layout(),"Cold render matches cached placements, stamps, overlays and depth");
            Check(art.Count==d.TerrainPictures.Count && art.All(k=>d.TerrainPictures.TryGetValue(k.Key,out var next)
                && k.Value.AsSpan().SequenceEqual(next)),"Cold render matches every tile pixel");
            Check(types.Count==d._extraTypes.Count && types.All(k=>d._extraTypes.GetValueOrDefault(k.Key)==k.Value),
                "Cold render matches cached collision types");
            d.Locks["Vegetation"].IsChecked=true;
            Time("lock",()=>d.Sliders["Rocks"].Value=64);
            Check(d.ReusedLand==count,"Lock change invalidates placement pass");
            Time("locked",()=>d.Sliders["Rocks"].Value=12);
            Check(d.ReusedLand==count+1,"Locked preview reuses stable ground");
            w.FinishGenerator(false);
            Check(tiles.Cast<int>().SequenceEqual(w.OpenTiles.Cast<int>()),"Preview leaves field untouched "+size);
        }
    }
}
