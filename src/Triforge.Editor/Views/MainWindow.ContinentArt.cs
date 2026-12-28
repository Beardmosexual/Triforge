using Avalonia;
using Avalonia.Threading;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class ShapeWindow
    {
        internal async Task DrawContinent(Continent plan,int trees,Action<string> progress)
        {
            async Task Stage(string message)
            {
                progress?.Invoke(message);
                await Dispatcher.UIThread.InvokeAsync(()=>{},DispatcherPriority.Background);
            }
            // A virtual, unoccupied field. Scenery and event locks on the
            // reference field never leak into the new continent.
            _seed=plan.Seed;
            _atlas=await GameEngine.Squares(plan.Dark?NightLook:_w.LookArea);
            _regionTiles=await LoadRegionTiles();
            _known=new();_propsOnMap=new();Existing=new();
            _workingGround=new int[_height,_width];_workingTop=new int[_height,_width];
            _workingMarks=new();
            var levels=new Dictionary<PixelPoint,Hill>();
            int Kind(int x,int y)=>plan.Soil[Math.Clamp(y,0,_height-1),Math.Clamp(x,0,_width-1)];
            var inks=new uint[9][];
            var ids=new int[9];var fixedEdges=new bool[9];
            var rim=new HashSet<PixelPoint>();
            for(int y=0;y<_height;y++)
            {
                if(y%16==0)await Stage($"Blending biomes  ·  {100*y/_height}%");
                for(int x=0;x<_width;x++)
                {
                    var p=new PixelPoint(x,y);
                    int kind=Kind(x,y);
                    bool water=plan.Water.Contains(p);
                    bool edge=false,coast=false;
                    for(int j=-1;j<=1;j++)for(int i=-1;i<=1;i++)
                    {
                        ids[3*(j+1)+i+1]=Kind(x+i,y+j);
                        edge|=ids[3*(j+1)+i+1]!=kind;
                        if(water && (uint)(x+i)<_width && (uint)(y+j)<_height && !plan.Water.Contains(new(x+i,y+j)))coast=true;
                    }
                    // There is no need for unique blended seabed tiles under
                    // deep ocean. Only the waterline exposes their pixels.
                    uint[] pixels=RegionalFloor(kind,p,52);
                    if(edge && (!water || coast))
                    {
                        for(int i=0;i<9;i++)inks[i]=ids[i]==kind?pixels:RegionalFloor(ids[i],p,52);
                        pixels=RegionEdge(p,ids,inks,fixedEdges);
                    }
                    int floor=Variant(pixels);
                    _workingGround[y,x]=floor;_workingTop[y,x]=-1;
                    var m=new DecorBook.Mark(floor,0,"wild:soil",Biome:kind,GroundSource:52);
                    if(water)
                    {
                        int roll=Noise(x,y,804);
                        int pool=roll<180?726:roll<970?740:717;
                        m=m with {Tile=pool,Terrain="auto:lake",Foot=-1,Under=floor,Surface=0x8888,
                            Bank=kind is Dunes or Sand?1:kind is Stone or 11 or 14 or 15?2:0};
                        if(coast)rim.Add(p);
                    }
                    else if(plan.Rise[y,x]>0)
                    {
                        _known[p]=m;
                        levels[p]=new(plan.Rise[y,x],plan.Ramps.Contains(p),Noise(x,y,809)<3000?1:-1);
                    }
                    Output[p]=m;
                }
            }
            await Stage("Tracing shores and shallows…");
            var near=new HashSet<PixelPoint>();
            foreach(var p in rim)for(int j=-2;j<=2;j++)for(int i=-2;i<=2;i++)
            {
                var q=new PixelPoint(p.X+i,p.Y+j);
                if(plan.Water.Contains(q))near.Add(q);
            }
            var surf=new Dictionary<PixelPoint,uint[]>();
            string Tag(PixelPoint p)=>(uint)p.X>=_width || (uint)p.Y>=_height || plan.Water.Contains(p)?"auto:lake":null;
            uint[] Canvas(PixelPoint p)
            {
                if(!surf.TryGetValue(p,out var pixels))surf[p]=pixels=new uint[256];
                return pixels;
            }
            Shore(near,Tag,p=>Output.GetValueOrDefault(p)?.Bank??0,_=>true,Canvas,68);
            foreach(var (p,px) in surf)
            {
                int id=Variant(px);
                Output[p]=Output[p] with{Detail=id,WaterArt=true,Surface=_surface.GetValueOrDefault(p,0x8888)};
            }
            await Stage("Cutting passes and mountain trails…");
            PaintHills(levels,detached:true);
            if(plan.Dark)BiomePools(plan);
            var road=new Contour((x,y)=>plan.Road.Contains(new(x,y)),true);
            // Sample the arid region at world pixel positions on either side
            // of each tile edge. A road can cross sand without a hard seam.
            double SandAt(int x,int y)=>Kind(x,y) is Sand or Dunes?1:0;
            double SandMix(int x,int y)
            {
                int ix=(x-8)>>4,iy=(y-8)>>4;
                double u=((x-8&15)+.5)/16,v=((y-8&15)+.5)/16;
                double Row(int row)=>(1-u)*SandAt(ix,row)+u*SandAt(ix+1,row);
                return (1-v)*Row(iy)+v*Row(iy+1);
            }
            foreach(var p in plan.Road)
            {
                var m=Output[p];
                if(m.Rise>0 || m.Terrain=="auto:lake")throw new InvalidOperationException("A pass is blocked.");
                int path=PathBlend(p,plan.Road,m.Tile,road,m.Biome==15?12:0);
                if(SandAt(p.X,p.Y)>0 || SandMix(p.X*16,p.Y*16)>0 || SandMix(p.X*16+15,p.Y*16)>0 ||
                    SandMix(p.X*16,p.Y*16+15)>0 || SandMix(p.X*16+15,p.Y*16+15)>0)
                {
                    // On pale earth the usual track has almost the same ink
                    // as the beach. Compress the sand beneath the tread.
                    var grain=(uint[])GroundPixels(path).Clone();
                    for(int i=0;i<grain.Length;i++)
                    {
                        int x=p.X*16+i%16,y=p.Y*16+i/16;
                        double d=road.Sample(x,y).d;
                        int value=(int)Math.Round(SandMix(x,y)*Math.Clamp((d-1.5)*.43,0,1)*4);
                        if(value>0)grain[i]=Shade(grain[i],100-4*value);
                    }
                    path=Variant(grain);
                }
                Output[p]=m with {Terrain="auto:path",Foot=-1,Under=m.Tile,Tile=path};
            }
            await Stage("Growing woodlands and shoreline plants…");
            for(int n=0;n<plan.Hubs.Length;n++)
                if(plan.Dark)PopulateTwilight(plan,n,trees);else PopulateRegion(plan,n,trees);
            DressVerge(plan,trees);
        }

        private void PopulateRegion(Continent a,int n,int density)
        {
            if(density<=0)return;
            var origin=a.Origin(n);
            var free=a.Cells(n).Where(p=>Output[p].Terrain=="wild:soil" && !a.Reserve.Contains(p)).ToHashSet();
            // Respect the entire footprint, including the crown and shadow.
            // A stamp is never split between two independently editable maps.
            foreach(var p in free.OrderBy(p=>Noise(p.X,p.Y,817)).ToArray())
            {
                if(!free.Contains(p))continue;
                int kind=Output[p].Biome;
                int chance=kind switch{Woods=>98,Glade=>14,Marsh or Reeds=>20,Upland=>9,_=>0};
                if(Noise(p.X,p.Y,819)>=chance*density*(.33+Region(p.X/6.5,p.Y/6.5,820)))continue;
                int type=kind==Woods && Noise(p.X,p.Y,821)<2200?2:3;
                var (width,height)=TreeSize(type);
                if(p.X+width>origin.X+a.Wide(n) || p.Y+height>origin.Y+a.Tall(n))continue;
                bool fits=true;
                for(int j=0;j<height && fits;j++)for(int i=0;i<width;i++)
                    if(!free.Contains(new(p.X+i,p.Y+j))){fits=false;break;}
                if(!fits)continue;
                int variant=Noise(p.X,p.Y,823)%4;
                double local=Region(p.X/14.0,p.Y/14.0,834);
                int family=kind switch{Marsh or Reeds=>4,Upland=>5,Woods when local<.32=>3,
                    _ when local>.68=>2,_ when local<.47=>1,_=>0};
                var tree=type==2 || family==0?WildTree(type,variant):RegionalTree(family,variant);
                string stamp=Guid.NewGuid().ToString("N");
                for(int j=0;j<height;j++)for(int i=0;i<width;i++)
                {
                    PixelPoint q=new(p.X+i,p.Y+j);
                    free.Remove(q);
                    var piece=new uint[256];
                    for(int k=0;k<16;k++)Array.Copy(tree,((j*16+k)*width+i)*16,piece,k*16,16);
                    if(!piece.Any(c=>c!=0))continue;
                    var m=Output[q];
                    bool trunk=(j==height-2 || type==2 && j==height-1) && (i==width/2-1 || i==width/2);
                    Output[q]=m with {Terrain="wild:tree",Stamp=stamp,Foot=p.Y+height,Under=m.Tile,
                        Tile=trunk?Variant(GroundPixels(m.Tile),1):m.Tile,Crown=Variant(piece)};
                }
            }
            var rocks=new HashSet<PixelPoint>();
            foreach(var p in free)
            {
                var m=Output[p];int kind=m.Biome;
                int chance=kind switch{Stone or Dunes or Sand=>10,Marsh or Woods or Reeds=>43,_=>26};
                if(Noise(p.X,p.Y,826)>=chance*density*(.22+Region(p.X/5.5,p.Y/5.5,825)))continue;
                int roll=Noise(p.X,p.Y,827)%100;
                int plant=kind switch {Stone or Dunes or Sand=>roll<29?9:8,Marsh or Reeds=>roll<35?7:6,
                    Woods=>roll<25?4:6,_=>roll<30?5:roll<93?6:8};
                if(plant is 4 or 9)
                {
                    if(rocks.Any(q=>Math.Abs(q.X-p.X)<=2 && Math.Abs(q.Y-p.Y)<=2))continue;
                    rocks.Add(p);
                }
                Output[p]=m with {Terrain="wild:plant",Plant=plant,Under=m.Tile,
                    Tile=plant is 4 or 9?Variant(GroundPixels(m.Tile),1):m.Tile,
                    Detail=Variant(Flora(plant,Noise(p.X,p.Y,828)%6))};
            }
        }
    }
}
