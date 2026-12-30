using Avalonia;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class ShapeWindow
    {
        private readonly HashSet<PixelPoint> _sparseWorld=new();

        // Preserve the climate for subsequent brush matching. Surface variants
        // use the same earth, gravel and wetland tiles as the field generator.
        private int[,] WorldFloors(Continent a)
        {
            var s=a.Geography;
            var floors=(int[,])a.Soil.Clone();
            double scale=4+s.Patches*.17;
            _sparseWorld.Clear();
            for(int n=0;n<a.Hubs.Length;n++)
            {
                if(s.Coverage<100)
                {
                    var open=a.Cells(n).Where(p=>!a.Water.Contains(p) && !a.Reserve.Contains(p) && !a.Forest.Contains(p)).ToList();
                    _sparseWorld.UnionWith(open.OrderBy(p=>PatchNoise(p,805,scale*1.6)).Skip(open.Count*s.Coverage/100));
                }
                foreach(var p in a.Cells(n))
                {
                    if(a.Water.Contains(p) || a.Reserve.Contains(p) || a.Rise[p.Y,p.X]>0)continue;
                    int k=a.Soil[p.Y,p.X];
                    if(_sparseWorld.Contains(p)){floors[p.Y,p.X]=a.Dark?14:Glade;continue;}
                    if(s.BareGround==0)continue;
                    double threshold=s.BareGround*.0085+.08;
                    if(PatchNoise(p,110,scale)>=threshold)continue;
                    if(s.Cleanup>0 && Around(p,1).Count(q=>PatchNoise(q,110,scale)<threshold)<1+s.Cleanup/16)continue;
                    double alt=PatchNoise(p,240,scale*.76);
                    floors[p.Y,p.X]=k switch
                    {
                        10=>12,11=>14,12=>10,13=>15,14=>11,15=>alt<.5?11:15,
                        Reeds or Marsh=>alt>.4?37:32,Stone or Upland=>alt>.5?34:35,
                        Dunes or Sand=>alt>.47?36:33,_=>alt<.27?35:alt>.72?33:32
                    };
                }
            }
            if(s.Spacing>=55)
                foreach(var p in a.Road)
                    foreach(var q in Around(p,s.Spacing>=88?3:2))
                        if(!a.Forest.Contains(q))_sparseWorld.Add(q);
            return floors;
        }

        // Use the field renderer for merged crowns, including its per-pixel
        // depth offsets. The open set never extends beyond one editable map.
        private bool WorldStand(Continent a,PixelPoint p,int family,bool young,HashSet<PixelPoint> free,
            HashSet<PixelPoint> buffer,Func<PixelPoint,bool> nearby=null,Action<PixelPoint> claim=null)
        {
            if(a.Geography.TreeGap>0 || Noise(p.X,p.Y,3160)>=a.Geography.Stands*100)return false;
            int before=free.Count;
            PlantStand(p,family,Noise(p.X,p.Y,3161)%4,young,false,true,free,buffer,null,
                q=>Output[q],null,null,null,(q,g)=>
                {
                    var m=Output[q];
                    Output[q]=m with{Terrain="wild:tree",Under=m.Tile,Stamp=g.Stamp,Foot=g.Foot,TreeDepth=g.TreeDepth,
                        Plant=g.Plant,Tile=g.Solid?Variant(GroundPixels(m.Tile),1):m.Tile,Crown=Variant(g.Pixels)};
                    free.Remove(q);
                    if(g.Solid)claim?.Invoke(q);
                },atlas:a.Geography,blocked:q=>nearby?.Invoke(q)==true);
            return free.Count<before;
        }

        private void WorldCrystals(Continent a,int density)
        {
            for(int n=0;n<a.Hubs.Length;n++)
            {
                var o=a.Origin(n);
                foreach(var p in a.Cells(n))
                {
                    if(Noise(p.X,p.Y,303)>=a.Geography.Crystals*13*density/58d)continue;
                    int size=Noise(p.X,p.Y,721)<3800?1:2;
                    if(p.X+size>o.X+a.Wide(n) || p.Y+size>o.Y+a.Tall(n))continue;
                    bool fits=true;
                    for(int j=0;j<size;j++)for(int i=0;i<size;i++)
                    {
                        var q=new PixelPoint(p.X+i,p.Y+j);
                        if(Output[q].Terrain!="wild:soil" || _sparseWorld.Contains(q) || _poolMargin.Contains(q) ||
                           a.Reserve.Contains(q) || a.Forest.Contains(q))fits=false;
                    }
                    if(!fits)continue;
                    var art=Formation(size,Noise(p.X,p.Y,347)%4,true);
                    string stamp=Guid.NewGuid().ToString("N");
                    for(int j=0;j<size;j++)for(int i=0;i<size;i++)
                    {
                        var q=new PixelPoint(p.X+i,p.Y+j);
                        var piece=new uint[256];
                        for(int y=0;y<16;y++)Array.Copy(art,((j*16+y)*size+i)*16,piece,y*16,16);
                        if(!piece.Any(c=>c!=0))continue;
                        var m=Output[q];
                        Output[q]=m with{Terrain="wild:tree",Plant=19,Stamp=stamp,Foot=p.Y+size,Under=m.Tile,
                            Tile=j==size-1?Variant(GroundPixels(m.Tile),1):m.Tile,Crown=Variant(piece)};
                    }
                }
            }
        }

        // Choose basins after the road network is reserved, before river routing
        // and the continent flood fill. Keep a dry rim on every side.
        private void InlandLakes(Continent a,double[,] damp,double[,] uplift)
        {
            var s=a.Geography;
            int w=a.Width,h=a.Height;
            var z=a.HeightMap;
            var room=new int[h,w];
            for(int y=1;y<h-1;y++)for(int x=1;x<w-1;x++)
                if(z[y,x]>0 && !a.Reserve.Contains(new(x,y)))
                    room[y,x]=1+Math.Min(room[y-1,x],room[y,x-1]);
            for(int y=h-2;y>0;y--)for(int x=w-2;x>0;x--)
                room[y,x]=Math.Min(room[y,x],1+Math.Min(room[y+1,x],room[y,x+1]));
            var centers=new List<PixelPoint>();
            for(int n=0;n<a.Hubs.Length;n++)
            {
                if(Noise(n,0,3090)>=s.Lakes*100)continue;
                var center=a.Cells(n).Where(p=>room[p.Y,p.X]>=5 &&
                    centers.All(c=>Math.Abs(c.X-p.X)+Math.Abs(c.Y-p.Y)>20))
                    .OrderByDescending(p=>Math.Min(room[p.Y,p.X],12)+damp[p.Y,p.X]*2+Region(p.X/5d,p.Y/5d,3091))
                    .FirstOrDefault();
                if(center==default)continue;
                centers.Add(center);
                int cx=center.X,cy=center.Y;
                double radius=Math.Min((room[cy,cx]-1)*.70,1.8+s.LakeSize*.075);
                double angle=Noise(cx,cy,3092)*Math.PI/10000,cs=Math.Cos(angle),sn=Math.Sin(angle);
                int reach=(int)Math.Ceiling(radius*2);
                for(int j=-reach;j<=reach;j++)for(int i=-reach;i<=reach;i++)
                {
                    int x=cx+i,y=cy+j;
                    if((uint)x>=w || (uint)y>=h || room[y,x]<2 || z[y,x]<=0)continue;
                    double u=(cs*i-sn*j)/radius,v=(sn*i+cs*j)/radius;
                    double shore=(Region(x/3d,y/3d,3093)-.5)*s.Shore*.008;
                    double d=a.Dark?Math.Max(Math.Abs(u),Math.Abs(v))+.28*Math.Min(Math.Abs(u),Math.Abs(v))+shore:
                        Math.Sqrt(.86*u*u+1.75*v*v)+shore;
                    if(d<1)z[y,x]=-.04-.12*(1-d);
                    else if(d<1.8)
                    {
                        double rim=(1.8-d)*1.25;
                        damp[y,x]+=rim*(a.Dark?.12:.37);
                        if(a.Dark && u>-.38)uplift[y,x]+=rim*.94;
                    }
                }
            }
        }

        // Use fixed terrain and canopy data only. Earlier flowers must never
        // influence later rolls or cause stripes along the direction of drawing.
        private double HabitatRate(Continent a,PixelPoint p,int plant)
        {
            var s=a.Geography;
            if(s.Coverage==0 && !a.Forest.Contains(p))return 0;
            if(s.BareGround>0)
            {
                double gap=Region(p.X/5.6,p.Y/5.6,3094);
                if(s.BareGround==100 || gap<s.BareGround*.01)return 0;
            }
            bool flower=plant is 5 or 21,stone=plant is 9 or Flint;
            double rate=stone?1:(flower?s.Flowers:s.Underbrush)/100d;
            if(s.Detail==0 || rate==0)return rate;
            bool shade=false,ledge=false,bank=false,verge=false;
            foreach(var step in Steps)
            {
                var q=Move(p,step);
                if(!Output.TryGetValue(q,out var m))continue;
                bank|=Wet(m);
                shade|=m.Terrain=="wild:tree" && m.Plant!=19;
                ledge|=m.Terrain=="auto:cliff" || OnHill(m) && m.Surface!=0;
                verge|=a.Road.Contains(q) || m.Ramp;
            }
            double factor=stone?(ledge?2.7:bank?1.6:verge?.3:1):
                flower?(shade?.32:verge?1.8:bank?.8:1.2):(shade || bank?1.9:ledge?1.45:1);
            return rate*(1+(factor-1)*s.Detail/100d);
        }
    }
}
