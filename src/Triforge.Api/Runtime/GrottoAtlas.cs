using System;
using System.Collections.Generic;
using static Triforge.Modding.FieldInk;
using static Triforge.Modding.WorldAtlas;

namespace Triforge.Modding;

internal static partial class TravelJournal
{
    // Read the active file once per atlas open. A hint stays useful when
    // filed, and repeated accounts of the same place share one map pin.
    internal static Dictionary<string,string> GrottoLeads()
    {
        var ids=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(var entry in Read())
            if(entry.Id.StartsWith("Grotto.",StringComparison.Ordinal))ids.TryAdd(entry.Id,entry.Title);
        return ids;
    }
}

internal sealed partial class FieldTerrain
{
    // Do not roll a chamber, register a visit, or use the last field's
    // in-memory Open flag. All three would make a map peek change the game.
    internal static Site GrottoMarker(BookMap field,Dictionary<string,string> leads)
    {
        if(_vault<0 || WorldBook.WorldOf(field.Id) is not {} world ||
            !Fields.TryGetValue(world,out var terrain) || terrain._cache is not {} site)return null;
        return GrottoPin(site.Key,field.Width,field.Height,site.Plant.X,site.Plant.Y,leads);
    }

    internal static Site GrottoPin(string key,int width,int height,int x,int y,Dictionary<string,string> leads)
    {
        var file=ModLoader.CoreFileData;
        if(!file.Get(key,false))
            return leads.TryGetValue(key,out var title)?SearchArea(width,height,x,y,title):null;
        int kind=file.Get(key+".Chamber",-1);
        if(kind<0 && file.Has(key+".Loot"))kind=(int)Chamber.Treasure;
        return (Chamber)kind switch
        {
            Chamber.Spring=>new(x,y,Sign.Spring,"Fairy spring"),
            Chamber.Dealer=>new(x,y,Sign.Tea,"Wick's Tea Room"),
            Chamber.Runes=>new(x,y,Sign.Runes,file.Get(key+".Solved",false)
                ?"Rune grotto - solved":"Rune grotto"),
            Chamber.Treasure=>new(x,y,Sign.Treasure,"Treasure grotto"),
            _=>new(x,y,Sign.Stairs,"Grotto entrance")
        };
    }

    // Every possible hiding place in a sector gives the same circle.
    // Its radius includes even the farthest corner of that sector.
    internal static Site SearchArea(int width,int height,int x,int y,string title)
    {
        static (int center,int extent) Cell(int n,int t)
        {
            int count=Math.Max(1,(n+6)/13);
            int cell=t*count/n;
            int a=(cell*n+count-1)/count,b=((cell+1)*n+count-1)/count-1;
            return ((a+b)/2,(b-a+1)/2);
        }
        var (cx,rx)=Cell(width,x);
        var (cy,ry)=Cell(height,y);
        int radius=(int)Math.Ceiling(Math.Sqrt(rx*rx+ry*ry));
        return new(cx,cy,Sign.Rumor,title+" - search area",Radius:radius);
    }
}

internal sealed partial class AtlasScreen
{
    private static bool IsGrotto(Sign kind)=>kind is Sign.Rumor or Sign.Stairs or Sign.Treasure
        or Sign.Spring or Sign.Tea or Sign.Runes;

    private static void SearchRing(FieldInk g,int x,int y,float radius,int l,int t,int w,int h,bool focus)
    {
        if(radius<6 || x+radius<l || y+radius<t || x-radius>=l+w || y-radius>=t+h)return;
        // Short, outlined dashes stay visible over both cloud palettes.
        int count=Math.Clamp((int)(radius*.75f),12,96);
        for(int i=0;i<count;i++)for(int k=0;k<(focus?5:3);k++)
        {
            float angle=MathF.Tau*(i+k/9f)/count;
            int u=x+(int)MathF.Round(radius*MathF.Cos(angle));
            int v=y+(int)MathF.Round(radius*MathF.Sin(angle));
            if(u<l || v<t || u>=l+w || v+1>=t+h)continue;
            g.Dot(u,v+1,Deep);g.Dot(u,v,focus?Paper:Gold);
        }
    }

    // Move the badge, never the site, to clear the player and map frame.
    private void PlaceBadge(FieldInk g,ref int x,ref int y,int l,int t,int w,int h)
    {
        int ox=x,oy=y;
        int margin=Math.Min(7,(Math.Min(w,h)-1)/2);
        x=Math.Clamp(x,l+margin,l+w-1-margin);
        y=Math.Clamp(y,t+margin,t+h-1-margin);
        if(Math.Abs(x-_px)<11 && Math.Abs(y-_py)<12 && h>=45)
            y=_py-15>=t+margin?_py-15:_py+15;
        int n=Math.Max(Math.Abs(x-ox),Math.Abs(y-oy));
        for(int j=0;j<n;j++)
        {
            int u=ox+(x-ox)*j/n,v=oy+(y-oy)*j/n;
            g.Dot(u+1,v,Deep);g.Dot(u,v,Paper);
        }
    }

    private static readonly string[][] Badges=[
        ["..***..",".*..+*.","....**.","...**..","...*...",".......","...+..."],
        ["..+++..",".*...*.","*+++++*","*.....*","*.+++.*","*.....*","..***.."],
        [".*****.","*+++++*","*******","..*+*..","**.+.**","*+++++*",".*****."],
        ["...+...","**...**","*+*+*+*",".*****.","..*+*..",".+...+.","..***.."],
        ["..+.+..",".+.+...",".......","*****+.","*+++*.*",".***.+.","++++++."],
        ["...+...","..*.*..",".*.+.*.","*.+*+.*",".*.+.*.","..*.*..","...+..."]
    ];
    private static void GrottoIcon(FieldInk g,Sign kind,int x,int y)
    {
        uint ink=kind switch {Sign.Spring=>0x60e7deu,Sign.Tea=>0xff9675u,Sign.Runes=>0xc7a1ffu,
            Sign.Stairs=>0x9fc9ddu,Sign.Treasure=>0xf3a13du,_=>Gold};
        var rows=Badges[(int)kind-(int)Sign.Rumor];
        g.Rect(x-4,y-4,9,9,Deep);g.Rect(x-3,y-5,7,11,Deep);g.Rect(x-5,y-3,11,7,Deep);
        for(int j=0;j<7;j++)for(int i=0;i<7;i++)
        {
            char c=rows[j][i];
            if(c!='.')g.Dot(x+i-3,y+j-3,c=='+'?Paper:ink);
        }
    }
}
