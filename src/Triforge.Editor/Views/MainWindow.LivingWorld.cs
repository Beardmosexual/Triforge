using Avalonia;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    // The trail is kept clear of foundations, hostile spawns and trunks on
    // both sides. It can still carry grass, gravel and other low plants.
    private static IEnumerable<PixelPoint> DiscoveryTrail(PixelPoint at,PixelPoint hub)
    {
        int x=at.X,y=at.Y+3;
        while(x!=hub.X || y!=hub.Y)
        {
            if(Math.Abs(x-hub.X)>Math.Abs(y-hub.Y))x+=Math.Sign(hub.X-x);
            else y+=Math.Sign(hub.Y-y);
            yield return new(x,y);
        }
    }

    internal sealed partial class ShapeWindow
    {
        // Let the quiet areas break into patches. Reuse the brush art and
        // never change the ground collision, the painted road or a stamp.
        private void DressVerge(Continent land,int density)
        {
            if(density<=0)return;
            var gardens=new HashSet<PixelPoint>();
            for(int n=0;n<land.Hubs.Length;n++)
            foreach(var p in land.Cells(n))
            {
                var m=Output[p];
                if(_sparseWorld.Contains(p) || m.Terrain!="wild:soil" || m.Detail>=0 || m.Crown>=0 || m.Rise>0 || _poolMargin.Contains(p) ||
                    land.Reserve.Contains(p))continue;
                bool garden=gardens.Contains(p);
                double patch=Region(p.X/4.3,p.Y/4.3,913);
                if(!garden && patch<.39)continue;
                bool near=false,water=false;
                for(int j=-1;j<=1;j++)for(int i=-1;i<=1;i++)
                {
                    PixelPoint q=new(p.X+i,p.Y+j);
                    water|=land.Water.Contains(q);
                    near|=land.Road.Contains(q) || Output.TryGetValue(q,out var other) && other.Rise>0;
                }
                int roll=Noise(p.X,p.Y,917);
                double chance=density*(garden?117:(near||water?45:18)*Math.Max(0,(patch-.28)*2.1));
                int v=Noise(p.X,p.Y,915)%6;
                int plant=land.Dark?21+v%2:m.Biome is Sand or Stone or Dunes?8:garden?5:
                    water && v<4?7:patch>.64 && v<3?5:6;
                double weight=HabitatRate(land,p,plant)*land.Geography.Plants/100d;
                if(roll>=chance*weight)continue;
                var art=land.Dark?SpectralFlower(plant,v):Flora(plant,v);
                if(land.Dark && ClassicDark)plant=plant==21?5:6;
                Output[p]=m with {Under=m.Tile,Terrain="wild:plant",Plant=plant,Detail=Variant(art)};
            }
        }

        internal async Task SetWarpTiles(PixelPoint[] points)
        {
            // The game's Warp secret (0x82) uncovers map16 0x212. Keep its
            // actual graphic, with the destination supplied by the event.
            var tile=await GameEngine.Run(()=>Game.Graphics.TilePixels((AreaId)0x2c,0x212,false));
            int id=Variant(tile);
            foreach(var p in points)
            {
                var ground=Output[p];
                Output[p]=new(id,0,"world:warp",Under:ground.Tile,Biome:ground.Biome,
                    GroundSource:ground.GroundSource);
            }
        }
    }
}
