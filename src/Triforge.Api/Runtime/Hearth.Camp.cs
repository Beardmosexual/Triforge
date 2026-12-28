using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Modding;

internal static partial class Hearth
{
    internal sealed record Spot(int X,int Y,int Material,string Key);
    private sealed class Land
    {
        internal readonly Dictionary<int,int> Soil=new();
        internal readonly HashSet<int> Water=new(),Clear=new();
        internal readonly List<Spot> Bundles=new();
        internal bool Dark,Snow;
    }
    private static readonly Dictionary<int,Land> Lands=new();
    private static void ResetLand(){Lands.Clear();_defaultMode=0;}
    private static int Cell(int x,int y)=>(y<<16)|x;
    internal static void IndexLand(BookMap m,Dictionary<int,FieldTerrain.Mark> marks,HashSet<int> reserved,int[] lower,int[] upper)
    {
        var land=Lands[m.Id]=new Land{Dark=m.Campaign?.Dark??(m.Look is >=64 and <128),Snow=m.Weather==2};
        var blocked=new HashSet<int>();
        foreach(int k in reserved)
            for(int i=-1;i<=1;i++)for(int j=-1;j<=1;j++)blocked.Add(k+i+j*65536);
        if(m.FormDens!=null)foreach(var d in m.FormDens)blocked.Add(Cell(d.X,d.Y));
        foreach(var (k,t) in marks)
        {
            int x=k&65535,y=k>>16;
            if(t==null || x<=0 || x>=m.Width-1 || y<=0 || y>=m.Height-1 || lower[y*m.Width+x]!=t.Tile)continue;
            land.Soil[k]=t.Biome;
            if(t.Crossing!=null || t.Stamp!=null || t.Design!=null || t.Cascade!=null)continue;
            if(t.Terrain=="auto:lake" && t.Bank>=0){land.Water.Add(k);continue;}
            if(t.Terrain!="wild:soil" || t.Surface>0 || blocked.Contains(k) || upper[y*m.Width+x]>=0)continue;
            land.Clear.Add(k);
        }
    }
    private static void Scatter(int field,List<Patch> food)
    {
        if(!Lands.TryGetValue(field,out var land))return;
        foreach(int k in land.Clear.OrderBy(i=>Hash(i^17938,field)))
        {
            int x=k&65535,y=k>>16;
            if(food.Any(a=>Math.Abs(x-a.X)+Math.Abs(y-a.Y)<8) ||
                land.Bundles.Any(p=>Math.Abs(x-p.X)+Math.Abs(y-p.Y)<14))continue;
            int seed=(int)(Hash(k^89,field)%10),kind=land.Soil[k];
            int mat=land.Bundles.Count switch {0=>0,1=>1,2=>5,_=>
                seed<2?0:seed<4?1:seed<6?5:kind is 2 or 3 or 11 or 14 or 15?4:kind is 4 or 5 or 7 or 12?5:0};
            land.Bundles.Add(new(x,y,mat,field+"."+k));
            if(land.Bundles.Count>=Math.Clamp(marksPerMap(land),2,6))break;
        }
        static int marksPerMap(Land area)=>area.Soil.Count/850;
    }
    private static int ClimateHere(int id,int x,int y)=>Lands.TryGetValue(id,out var a)?
        Climate(a.Soil.GetValueOrDefault(Cell(x,y)),a.Dark,a.Snow):0;
    private static bool Collect(int material)
    {
        var p=Pack;
        if(p.Materials[material]>=p.Limit)return false;
        p.Materials[material]=Math.Min(p.Limit,p.Materials[material]+
            (material is 1 or 4 && p.Has(4) || Bag.Effect==4?2:1));
        return true;
    }
    private static void DrawSupplies(int id,bool free)
    {
        if(!Lands.TryGetValue(id,out var land))return;
        var p=Pack;
        foreach(var s in land.Bundles)
        {
            int x=s.X*16,y=s.Y*16;
            if(Math.Abs(link_x_coord-x)>265 || Math.Abs(link_y_coord-y)>215 ||
               p.Gathered.GetValueOrDefault(s.Key)>p.Seconds || FieldTerrain.BlocksFeet(x,y))continue;
            Paint(MaterialIcon+s.Material,x,y,y+14);
            if(free && Math.Abs(link_x_coord-x)<11 && Math.Abs(link_y_coord+8-y)<11 && Collect(s.Material))
            {
                p.Gathered[s.Key]=p.Seconds+900;
                Got(MaterialIcon+s.Material);
            }
        }
    }
    private static bool WaterNear()
    {
        if(!_trailField || !Lands.TryGetValue(_fieldId,out var land))return false;
        int x=(link_x_coord+8)>>4,y=(link_y_coord+14)>>4;
        for(int j=-2;j<=2;j++)for(int i=-2;i<=2;i++)
            if(i*i+j*j<=4 && land.Water.Contains(Cell(x+i,y+j)))return true;
        return false;
    }
    private static bool BusySite(int x,int y)=>FieldEncounters.NearFire(x,y,88);
    internal static string Pitch()
    {
        if(!Trek || Pack.Supplies[0]<=0)return "Craft a camp kit first.";
        if(!_trailField || !Lands.TryGetValue(_fieldId,out var land) || FieldTerrain.InPassage(-1,link_x_coord,link_y_coord)
            || link_is_in_deep_water!=0 || link_auxiliary_state!=0 || link_picking_throw_state!=0)
            return "Find a clearing outdoors.";
        if(Pack.Fire>0)return "Pack up your old fire first.";
        if(BusySite(link_x_coord,link_y_coord))return "Too close to an enemy.";
        int x=(link_x_coord+8)>>4,y=(link_y_coord+14)>>4;
        foreach(var (dx,dy) in new[]{(0,-1),(1,0),(-1,0),(0,1)})
        {
            int i=x+dx,j=y+dy,k=Cell(i,j);
            if(!land.Clear.Contains(k) || FieldTerrain.BlocksFeet(i*16,j*16) ||
               land.Bundles.Any(s=>s.X==i && s.Y==j) ||
               Plants.TryGetValue(_fieldId,out var herbs) && herbs.Any(a=>a.X==i && a.Y==j) ||
               !FieldEncounters.RoomAt(i*16,j*16))continue;
            var p=Pack;
            p.X=i;p.Y=j;p.Field=_fieldId;p.Fire=300;p.Trap=0;p.Supplies[0]--;
            return Done("Fire lit. Cook in Hearth or press A.");
        }
        return "Find clear grass away from paths.";
    }
    private static string SetTrap()
    {
        if(!AtCamp)return "Stand near your campfire.";
        if(Pack.Trap!=0)return "A snare is already set.";
        Pack.Trap=1;Pack.Supplies[6]--;return Done("A snare guards your fire.");
    }
    private static string Fish()
    {
        if(!Pack.Has(3))return "Craft a fishing rod first.";
        if(!WaterNear())return "Stand on the edge of a lake.";
        if(Pack.FishWait>0)return "Cast again in "+Pack.FishWait+"s.";
        if(Pack.Energy<25)return "Fishing needs 25 energy.";
        if(!Add(3))return "Fish basket full.";
        Pack.FishWait=40;Pack.Energy-=25;return Done("Caught a fish. Try root stew!");
    }
    private static string CampAction(int i)
    {
        if(!Trek)return "Select an expedition mode.";
        if(i==0)return Pitch();
        if(i==1)return Fish();
        if(i==2)return UseSupply(6);
        if(i==3)
        {
            if(!AtCamp)return "Rest next to your fire.";
            if(BusySite(Pack.X*16,Pack.Y*16))return "Enemies nearby. Too risky to sleep.";
            if(Pack.Supplies[1]<1)return "Rest requires one trail ration.";
            double hr=SceneryAudio.SceneHour;
            if(hr>=6 && hr<18)return "Rest after dusk or before dawn.";
            Pack.Supplies[1]--;Pack.Food=Math.Min(100,Pack.Food+30);Pack.Energy=100;
            Game.Link.Health=Game.Link.MaxHealth;Game.Link.Magic=Game.Link.Limits.MaxMagic;
            Game.Time.SetHour(6);Pack.Fire=0;Pack.Field=-1;Pack.Trap=0;
            return Done("Dawn breaks. Fire out, rested.");
        }
        if(i==4)
        {
            if(Pack.Fire<=0)return "No fire to put out.";
            Pack.Fire=0;Pack.Field=-1;Pack.Trap=0;
            return Done("Fire extinguished.");
        }
        return "Choose an action.";
    }
    private static bool FireMenu()
    {
        Game.Texts.Ask("By the fire",["Cook","Sleep to dawn","Cancel"],i=>{
            if(i==0)Pick("Cook at camp",Recipes.Select(x=>x.Name).ToArray(),n=>
                Confirm(string.Join(" + ",Recipes[n].Need.Select(t=>Foods[t]))+"?","Cook",()=>Cook(n)));
            if(i==1)Confirm("Use a ration and put out the fire?","Sleep",()=>CampAction(3));
        });
        return true;
    }
    private static readonly Sunlight.Lamp Glow=new(0,0,true,17,null);
    internal static void CampLighting()
    {
        if(!_trailField || !Trek || player_is_indoors!=0 || Game.World.ModWorlds.Current is not {} w)return;
        if(Pack.Fire>0 && Pack.Field==WorldBook.MapOf(w))Sunlight.Light(Glow,Pack.X*16+8,Pack.Y*16+6,ModHooks.Frame);
        if(Pack.Wards[3]>0)Sunlight.Light(Glow,link_x_coord+8,link_y_coord+9,ModHooks.Frame);
    }
    private static void DrawCamp(TrailPack p)
    {
        if(p.Field!=_fieldId || p.Fire<=0)return;
        int x=p.X*16,y=p.Y*16;
        if(Math.Abs(x-link_x_coord)>265 || Math.Abs(y-link_y_coord)>215)return;
        int f=(int)(ModHooks.Frame/7%4);
        Game.Graphics.DrawWorldStanding(TrailArt.Fire(f,p.Trap>0),0,x-4,y-9,y+15);
        if(FieldEncounters.CheckFire(x,y,p.Trap>0)){p.Trap=0;Save();}
    }
}
