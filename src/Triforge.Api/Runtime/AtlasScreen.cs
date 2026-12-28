using System;
using System.Linq;
using Triforge.Api;
using static Triforge.Modding.FieldInk;
using static Triforge.Modding.WorldAtlas;

namespace Triforge.Modding;

internal sealed partial class AtlasScreen:ModScreen
{
    private readonly Region[] _land;
    private readonly Region _home;
    private readonly (Region area,Site site)[] _sites;
    private readonly int _width,_height,_hereX,_hereY,_percent;
    private int _selected=-1,_frame,_px,_py;
    private float _x,_y;
    private bool _overview;
    private readonly (Region Region,int Cell)[] _trail;
    private readonly string _objective;
    private readonly bool _knownGoal;
    private FieldInk _image;
    internal AtlasScreen(Region[] land,Region home,int x,int y)
    {
        _land=land;_home=home;
        _hereX=home.X+x;_hereY=home.Y+y;
        _width=land.Max(r=>r.X+r.Width);_height=land.Max(r=>r.Y+r.Height);
        _x=_hereX+.5f;_y=_hereY+.5f;
        var leads=TravelJournal.GrottoLeads();
        var goal=RoomBook.Chapters().OrderBy(c=>c.Map.Campaign.Gate).FirstOrDefault(c=>!Game.Scripts.Switch(c.Flag));
        if(goal.Map?.Campaign is {} sign)
            _objective="Main · "+(sign.Dark?"Dark ":"Light ")+sign.Region+" · "+goal.Dungeon.Name;
        _trail=goal.Map==null?[]:TravelJournal.PinnedTrail(goal.Map,goal.Flag)
            .Where(p=>land.Contains(p.Region)).ToArray();
        bool Target(Region r,Site s)=>goal.Map?.Id==r.Field.Id && s.Y==goal.Map.Campaign.Y &&
            Math.Abs(s.X-goal.Map.Campaign.X)<=1 && s.Name==goal.Dungeon.Name;
        var visible=land.SelectMany(r=>r.Known(leads).Select(s=>(area:r,site:s))).ToList();
        if(goal.Map!=null && land.FirstOrDefault(r=>r.Field.Id==goal.Map.Id) is {} target &&
            !visible.Any(k=>Target(k.area,k.site)) && (TravelJournal.HeardGuardian(goal.Map,goal.Flag) || TravelJournal.RoadPinned(goal.Map)) &&
            target.Sites.FirstOrDefault(s=>s.Hidden==0 && Target(target,s)) is {} door)
            visible.Add((target,door));
        _sites=visible
            .OrderByDescending(k=>Target(k.area,k.site))
            .ThenByDescending(k=>k.site.Kind==Sign.Rumor)
            .ThenBy(k=>k.area.Y+k.site.Y).ThenBy(k=>k.area.X+k.site.X).ToArray();
        _knownGoal=_sites.Length>0 && Target(_sites[0].area,_sites[0].site);
        if(_knownGoal)
        {
            var (place,marker)=_sites[0];
            _sites[0]=(place,marker with { Kind=Sign.Keep,Name="Main · "+marker.Name });
        }
        int total=land.Sum(r=>r.Width*r.Height);
        _percent=(int)(100L*land.Sum(r=>r.Fog.Sum(b=>System.Numerics.BitOperations.PopCount((uint)b)))/total);
    }
    internal int SiteCount=>_sites.Length;
    public override void Update(ScreenInput input)
    {
        _frame=input.Frame;
        if(input.IsPressed(Buttons.B|Buttons.X|Buttons.Start)){Close();return;}
        int next=(input.IsPressed(Buttons.R)?1:0)-(input.IsPressed(Buttons.L)?1:0);
        int dx=(input.IsRepeated(Buttons.Right)?1:0)-(input.IsRepeated(Buttons.Left)?1:0);
        int dy=(input.IsRepeated(Buttons.Down)?1:0)-(input.IsRepeated(Buttons.Up)?1:0);
        if(input.IsPressed(Buttons.Y))
        {
            _selected=-1;_overview=false;_x=_hereX+.5f;_y=_hereY+.5f;
        }
        else if(input.IsPressed(Buttons.A))_overview=!_overview;
        else if(next!=0 && _sites.Length!=0)
        {
            _selected=(_selected<0?(next>0?0:_sites.Length-1):(_selected+next+_sites.Length)%_sites.Length);
            var (area,site)=_sites[_selected];
            _x=area.X+site.X+.5f;_y=area.Y+site.Y+.5f;
            _overview=false;
        }
        else if(dx!=0 || dy!=0)
        {
            _overview=false;_selected=-1;
            _x=Math.Clamp(_x+dx*5,.5f,_width-.5f);_y=Math.Clamp(_y+dy*5,.5f,_height-.5f);
        }
        else return;
        _image=null;
    }

    // Continuous banks of shaded cloud. The pattern depends only on the
    // screen position in the atlas, never on what is hidden beneath it.
    private static int Noise(int x,int y)
    {
        uint n=unchecked((uint)(x*317987+y*1780001+4091));
        n=unchecked((n^(n>>13))*0x9e3779b9u);
        return (int)((n^(n>>15))&0x7fffffff);
    }
    private static readonly uint[] Sky=[0x7085a0,0x8ca2bb,0xa6b9cb,0xbdcdd9,0xcedbe2,0xe4e9e6,0xfff5dc];
    private static readonly uint[] Haze=[0x393857,0x464567,0x514d78,0x635a88,0x72699d,0x857eb0,0xaba0c8];
    private static uint Cloud(int x,int y,bool night)
    {
        // Three overlapping tiers of puffs, each with its own profile.
        int shade=1;
        for(int j=y/16-1;j<=y/16+1;j++)
        {
            int layer=-1,best=999;
            for(int i=x/22-1;i<=x/22+1;i++)
            {
                int n=Noise(i,j),u=x-i*22-4-(n&15),v=y-j*16-6-(n>>4&7);
                int radius=12+(n>>7&7);
                int d=(u*u+v*v*2)*100/(radius*radius);
                if(d>=best || d>105)continue;
                best=d;
                layer=v<0 && d>83?6:v<-4?5:v<0?4:v<5?3:d<83?2:0;
                if(v<0 && layer<6 && (n&0x1000)!=0)layer--;
            }
            if(layer>=0)shade=layer;
        }
        return (night?Haze:Sky)[shade];
    }
    private static uint Terrain(Region r,int x,int y,int u,int v,float scale)
    {
        int index=y*r.Width+x,n=Noise(x,y);
        uint ink=r.Ground[index];
        if(scale<2)return ink;
        bool Near(int i,int j,byte kind)=>r.Seen(i,j) && r.Features[j*r.Width+i]==kind;
        switch(r.Features[index])
        {
            case 1:
                if(v==0 && r.Seen(x,y-1) && !Near(x,y-1,1))return 0x98d7dd;
                if(v==2 && u is 1 or 2 && n%5==0)return 0x69aac7;
                break;
            case 2:
                if(v==0 && u is 1 or 2)return r.Dark?0x937590u:0x72a760u;
                if(v==1 && u<3)return r.Dark?0x624c73u:0x42844eu;
                if(v==3 && u==1)return 0x433831;
                break;
            case 3:
                if(v==3 && !Near(x,y+1,3) || u==0 && !Near(x-1,y,3))return r.Dark?0xab7259u:0xb88b50u;
                if(v==1 && u==2 && n%4==0)return 0xffdf9c;
                break;
            case 4:
                if(v==3 && !Near(x,y+1,4))return 0x5b4536;
                if(v==0 && !Near(x,y-1,4))return 0xc49765;
                break;
            case 5:
                if(v==0 && !Near(x,y-1,5))return 0xf1a366;
                if(v==3 && !Near(x,y+1,5))return 0x6a3b32;
                if(u==0 && !Near(x-1,y,5))return 0x984631;
                break;
            case 6:return v==3?0x71492au:0xd8ac65u;
            default:
                if((n&3)==0 && ((u==1 && v==2)||(u==2 && v==1)))
                    return (ink&0xfefefe)/2+(ink&0xfcfcfc)/4;
                break;
        }
        return ink;
    }
    private static void Icon(FieldInk g,Sign kind,int x,int y)
    {
        if(IsGrotto(kind)){GrottoIcon(g,kind,x,y);return;}
        string[] pattern=kind switch{
            Sign.Shop=>[".#####.","#*****#","#*+*+*#",".#####.",".#+.+#.",".#+.+#.","#######"],
            Sign.House=>["...#...","..#*#..",".#***#.","#*****#",".#+++#.",".#+.+#.",".#####."],
            Sign.Keep=>["#.#.#.#","#######","#*###*#","#*+++*#","#*###*#","#*#.#*#","#######"],
            Sign.Cave=>["..###..",".#***#.","#*+++*#","#*###*#","#*###*#","##...##","......."],
            Sign.Gate=>["..###..",".#*+*#.","#*###*#","#+#*#+#","#*###*#",".#*+*#.","..###.."],
            _=>["...#...","..#+#..",".#***#.",".#*+*#.",".#***#.",".#***#.","#######"]};
        uint color=kind switch{Sign.Shop=>0x65debau,Sign.House=>0xfa8253u,Sign.Gate=>0xe6a0ffu,
            Sign.Keep=>0xffca59u,Sign.Stone=>0x91cbeau,_=>0xbaa48cu};
        for(int j=0;j<7;j++)for(int i=0;i<7;i++)
        {
            char ch=pattern[j][i];
            if(ch!='.')g.Dot(x+i-3,y+j-3,ch=='#'?Deep:ch=='+'?Paper:color);
        }
    }

    internal FieldInk Picture(int width,int height)
    {
        if(_image is {} old && old.Width==width && old.Height==height)return old;
        var g=_image=new FieldInk(width,height);
        int w=width-16,h=height-70,left=8,top=25;
        float fit=Math.Min(w/(float)_width,h/(float)_height);
        float scale=_overview?fit:Math.Max(3.75f,fit*1.65f);
        int dx=Math.Min(w,(int)Math.Round(_width*scale)),dy=Math.Min(h,(int)Math.Round(_height*scale));
        left+=(w-dx)/2;top+=(h-dy)/2;
        float startX=Math.Clamp(_x-dx/scale/2,0,Math.Max(0,_width-dx/scale));
        float startY=Math.Clamp(_y-dy/scale/2,0,Math.Max(0,_height-dy/scale));
        int Px(int x)=>left+(int)Math.Floor((x+.5f-startX)*scale);
        int Py(int y)=>top+(int)Math.Floor((y+.5f-startY)*scale);
        g.Rect(0,0,width,height,Night);
        g.Rect(6,23,w+4,h+4,Deep);
        for(int j=25;j<25+h;j+=8)for(int i=8+(j/8%2)*4;i<width-8;i+=8)g.Dot(i,j,0x363348);
        // Render only each region's visible rectangle. Overlapping rounded
        // view coordinates are avoided by testing tile centers at both ends.
        foreach(var r in _land)
        {
            int x0=Math.Max(0,(int)Math.Ceiling((r.X-startX)*scale-.5));
            int x1=Math.Min(dx,(int)Math.Ceiling((r.X+r.Width-startX)*scale-.5));
            int y0=Math.Max(0,(int)Math.Ceiling((r.Y-startY)*scale-.5));
            int y1=Math.Min(dy,(int)Math.Ceiling((r.Y+r.Height-startY)*scale-.5));
            for(int j=y0;j<y1;j++)for(int i=x0;i<x1;i++)
            {
                int x=(int)(startX+(i+.5f)/scale)-r.X,y=(int)(startY+(j+.5f)/scale)-r.Y;
                if((uint)x>=r.Width || (uint)y>=r.Height)continue;
                int u=(int)((startX+(i+.5f)/scale)*4)&3,v=(int)((startY+(j+.5f)/scale)*4)&3;
                uint c=r.Seen(x,y)?Terrain(r,x,y,u,v,scale):
                    Cloud(i+(int)(startX*scale),j+(int)(startY*scale),_home.Dark);
                g.Dot(left+i,top+j,c);
            }
        }
        // Only ink the road. The fog and the discovery bits beneath it remain intact.
        foreach(var (region,cell) in _trail)
        {
            int x=Px(region.X+cell%region.Width),y=Py(region.Y+cell/region.Width);
            if(x<=left || y<=top || x>=left+dx-1 || y>=top+dy-1)continue;
            g.Dot(x,y+1,Deep);g.Dot(x,y,Gold);
        }
        _px=Px(_hereX);_py=Py(_hereY);
        if(_px<left || _px>=left+dx || _py<top || _py>=top+dy)_px=-100;
        // Keep clue badges legible even when the overview reduces other sites
        // to dots. Draw the selected site last so it can always be inspected.
        for(int pass=0;pass<3;pass++)
        for(int i=0;i<_sites.Length;i++)
        {
            var (area,s)=_sites[i];
            bool grotto=IsGrotto(s.Kind);bool main=_knownGoal && i==0;
            if((i==_selected?2:grotto || main?1:0)!=pass)continue;
            int x=Px(area.X+s.X),y=Py(area.Y+s.Y);
            if(s.Radius>0 && (i==_selected || !_overview))
                SearchRing(g,x,y,s.Radius*scale,left,top,dx,dy,i==_selected);
            if(x<left || x>=left+dx || y<top || y>=top+dy)continue;
            if(main)
            {
                g.Gem(x,y,8,Deep);g.Gem(x,y,7,i==_selected?Gold:Mint);
                Icon(g,s.Kind,x,y);
                continue;
            }
            if(grotto)
            {
                PlaceBadge(g,ref x,ref y,left,top,dx,dy);
                if(i==_selected){g.Gem(x,y,9,Deep);g.Gem(x,y,8,Gold);}
                Icon(g,s.Kind,x,y);
                continue;
            }
            if(i==_selected){g.Gem(x,y,8,Deep);g.Gem(x,y,7,Gold);}
            if(_overview && scale<1.35f && i!=_selected)
            {
                g.Gem(x,y,2,Deep);g.Gem(x,y,1,s.Kind is Sign.Gate?0xe79cffu:s.Kind is Sign.Shop?Mint:Gold);
            }
            else Icon(g,s.Kind,x,y);
        }
        if(_px>=0){g.Gem(_px,_py,5,Deep);g.Gem(_px,_py,4,Paper);g.Gem(_px,_py,3,0xd53d3d);}
        g.Edge(6,23,w+4,h+4,0xb98d55);
        g.Gem(12,12,5,_home.Dark?0xb598fdu:Gold);g.Gem(12,12,2,Paper);
        g.Text(_home.Title,23,9,Paper,width-97);
        string pct=(_percent==0?"<1":_percent.ToString())+"% SEEN";
        g.Text(pct,width-9-pct.Length*6,9,Mint);
        int row=height-37;
        if(_selected>=0)
        {
            var s=_sites[_selected].site;Icon(g,s.Kind,13,row+3);
            g.Text(s.Name,23,row,Gold,width-32);
        }
        else
        {
            var r=_land.FirstOrDefault(r=>_x>=r.X && _x<r.X+r.Width && _y>=r.Y && _y<r.Y+r.Height);
            bool here=r!=null && r.Seen((int)_x-r.X,(int)_y-r.Y);
            g.Gem(13,row+3,4,here?0xee6859u:Soft);
            if(_x==_hereX+.5f && _y==_hereY+.5f)
                g.Text("You · "+_home.Field.Name+(_knownGoal?"   R: guardian":""),23,row,Paper,width-32);
            else if(_overview && _objective!=null)
                g.Text(_objective,23,row,Mint,width-32);
            else g.Text(_overview?"World overview":here?r.Field.Name??"Field":"Unexplored",23,row,Paper,width-32);
        }
        int yb=height-19;
        g.Key(8,yb,"A");g.Text(_overview?"Zoom":"World",23,yb+2,Soft);
        g.Key(60,yb,"Y");g.Text("Me",75,yb+2,Soft);
        g.Key(95,yb,"L/R");g.Text("Sites",122,yb+2,Soft);
        g.Text("<> Pan",159,yb+2,Mint);
        g.Key(width-53,yb,"B");g.Text("Back",width-38,yb+2,Soft);
        return g;
    }

    public override void Draw(Canvas canvas)
    {
        var image=Picture(canvas.Width,canvas.Height);
        for(int i=0;i<image.Pixels.Length;i++)canvas.Pixels[i]=new Microsoft.Xna.Framework.Color(image.Pixels[i]);
        if(_px>=0 && _frame%48<28)canvas.SetPixel(_px,_py,Canvas.White);
    }
}
