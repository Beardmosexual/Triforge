using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;

namespace Triforge.Modding;

// Built once from the surviving cells of a building, including its doorway.
// No town radius attached to an entire map, a biome or a road to another town.
internal sealed class SettlementSpace
{
    private readonly int width,height;
    private byte[] zones;
    private int reserved;
    internal SettlementSpace(int w,int h){width=w;height=h;}
    internal bool Empty=>zones==null;
    private int At(int x,int y)=>zones!=null && (uint)x<width && (uint)y<height?zones[y*width+x]:0;
    internal bool Quiet(int x,int y)=>At(x,y)>=2;
    internal bool Street(int x,int y)=>At(x,y)==3;
    internal bool Fringe(int x,int y)=>At(x,y)==1;
    private void Paint(int x,int y,byte value)
    {
        if((uint)x>=width || (uint)y>=height)return;
        int i=y*width+x;
        if(zones[i]>=value)return;
        if(value>=2 && zones[i]<2)reserved++;
        zones[i]=value;
    }
    internal void Building(int x,int y)
    {
        if((uint)x>=width || (uint)y>=height)return;
        zones??=new byte[checked(width*height)];
        for(int j=-8;j<=8;j++)for(int i=-8;i<=8;i++){
            int d=Math.Max(Math.Abs(i),Math.Abs(j));
            Paint(x+i,y+j,(byte)(d<=3?3:d<=5?2:1));
        }
    }
    internal void Streets(IEnumerable<(int x,int y)> paths)
    {
        if(Empty)return;
        // Clip the shoulders at the outer band. A long trail cannot grow
        // a chain of protected cells along the road into open country.
        foreach(var (x,y) in paths)
        {
            if(At(x,y)==0)continue;
            for(int j=-2;j<=2;j++)for(int i=-2;i<=2;i++)
                if(At(x+i,y+j)>0)Paint(x+i,y+j,(byte)(Math.Abs(i)<=1 && Math.Abs(j)<=1?3:2));
        }
    }
    // Occupied ground no longer earns a quota of patrols to squeeze onto
    // the remaining strips of grass. Preserve the user's zero setting.
    internal int Budget(int count)=>Empty || count<=0?count:
        (int)Math.Round(count*(1.0-(double)reserved/(width*height)),MidpointRounding.AwayFromZero);

    internal static bool Routine(ScriptEvent site)
    {
        if(site?.Encounter is not {DefeatSwitch:0,Escort:false,Habitat:{Length:>0}} rule ||
            site.Pages is not [{GameBehavior:true,Trigger:EventTrigger.Call,Sprite:>=0,Commands.Count:0} p] ||
            site.Villager!=null || site.Trial!=null || site.RoadGate!=null || site.Name==null ||
            p.Switch1!=0 || p.Switch2!=0 || p.Variable!=0 || p.GearFamily!=0 || p.Item!=-1 ||
            !string.IsNullOrEmpty(p.SelfSwitch) || p.Move!=EventMove.Fixed)return false;
        string grade=rule.Rank switch{0=>"Normal",1=>"Hardy",2=>"Swift",3=>"Hypercharged",4=>rule.BossName,_=>null};
        if(string.IsNullOrEmpty(grade) || !site.Name.StartsWith(grade+" · ",StringComparison.Ordinal))return false;
        return site.Name.Substring(grade.Length+3).Replace(" ","")==((SpriteId)p.Sprite).ToString();
    }
}

internal sealed partial class FieldTerrain
{
    private SettlementSpace _settlement;
    internal static SettlementSpace Town(ModWorld world)=>
        world!=null && Fields.TryGetValue(world,out var field)?field._settlement:null;
    internal static SettlementSpace Survey(int width,int height,int[] lower,Dictionary<int,Mark> marks)
    {
        var zone=new SettlementSpace(width,height);
        bool Valid(int x,int y,Mark m)=>(uint)x<width && (uint)y<height && m!=null && m.Tile==lower[y*width+x];
        foreach(var (key,m) in marks)
        {
            int x=key&65535,y=key>>16;
            if((m?.Design!=null || m?.Terrain=="structure") && Valid(x,y,m))zone.Building(x,y);
        }
        if(!zone.Empty)
            zone.Streets(marks.Where(k=>k.Value?.Terrain is "auto:path" or "158,159,380,169,198,377,173,165,172" ||
                k.Value?.Trail==true).Where(k=>Valid(k.Key&65535,k.Key>>16,k.Value))
                .Select(k=>(k.Key&65535,k.Key>>16)));
        return zone;
    }
}
