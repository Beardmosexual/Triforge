using Avalonia;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class ShapeWindow
    {
        // Fit the main landform to usable space between routes. Work in world
        // coordinates so a basin or ridge can spill across a sheet boundary.
        private void ShapeDistricts(Continent a,double[,] rain,double[,] rise,double contrast,double detail,byte[,] night)
        {
            int w=a.Width,h=a.Height;
            var z=a.HeightMap;
            var s=a.Geography;
            var room=new int[h,w];
            for(int y=0;y<h;y++)for(int x=0;x<w;x++)
                if(x>0 && y>0 && x<w-1 && y<h-1 && z[y,x]>0 && !a.Reserve.Contains(new(x,y)))
                    room[y,x]=1+Math.Min(room[y-1,x],room[y,x-1]);
            for(int y=h-2;y>0;y--)for(int x=w-2;x>0;x--)
                room[y,x]=Math.Min(room[y,x],1+Math.Min(room[y+1,x],room[y,x+1]));

            var shapes=new int[a.Hubs.Length];
            var rng=new Random(a.LayoutSeed^0x5185);
            var uses=new int[7];
            for(int n=0;n<a.Hubs.Length;n++)
            {
                int west=n%a.Columns==0?-1:shapes[n-1],north=n<a.Columns?-1:shapes[n-a.Columns];
                int kind=shapes[n]=Enumerable.Range(0,7).Where(i=>i!=west && i!=north)
                    .MinBy(i=>uses[i]+rng.NextDouble());
                if(a.Dark)
                {
                    int col=n%a.Columns,row=n/a.Columns;
                    // Recognizable landmarks at compass points. Let the other districts vary by seed.
                    if(row==0 && col==0)kind=0;
                    else if(row==0 && col==a.Columns/2)kind=1;
                    else if(row==a.Rows-1 && col==0)kind=2;
                    else if(row==a.Rows-1 && col==a.Columns-1)kind=3;
                    else if(n==a.Home)kind=4;
                    else if(col==0 && row==a.Rows/2)kind=5;
                    shapes[n]=kind;
                }
                uses[kind]++;
                var o=a.Origin(n);
                int wide=a.Wide(n),tall=a.Tall(n);
                // More than one outcrop on very large fields.
                int nx=Math.Max(1,wide/40),ny=Math.Max(1,tall/40);
                for(int gy=0;gy<ny;gy++)for(int gx=0;gx<nx;gx++)
                {
                    int l=o.X+gx*wide/nx,r=o.X+(gx+1)*wide/nx;
                    int t=o.Y+gy*tall/ny,b=o.Y+(gy+1)*tall/ny;
                    double best=-1;
                    PixelPoint center=default;
                    for(int y=t+3;y<b-3;y++)for(int x=l+3;x<r-3;x++)
                    {
                        if(room[y,x]<(a.Dark?2:3))continue;
                        double score=Math.Min(12,room[y,x])+(a.Dark?1:3)*Region(x/6d,y/6d,1712)
                            -.10*(Math.Abs(x-(l+r)/2)+Math.Abs(y-(t+b)/2));
                        if(score>best){center=new(x,y);best=score;}
                    }
                    if(best<0)continue;
                    int cx=center.X,cy=center.Y;
                    double angle=rng.NextDouble()*Math.PI+s.Angle*Math.PI/180;
                    double cos=Math.Cos(angle),sin=Math.Sin(angle);
                    double size=Math.Clamp(Math.Min(r-l,b-t)*.33,9,20);
                    double hill=Math.Sqrt(s.HillSize/100d);
                    int reach=(int)Math.Ceiling(2.3*size);
                    for(int y=Math.Max(2,cy-reach);y<=Math.Min(h-3,cy+reach);y++)
                    for(int x=Math.Max(2,cx-reach);x<=Math.Min(w-3,cx+reach);x++)
                    {
                        double dx=(x-cx)/size,dy=(y-cy)/size;
                        double d=Math.Sqrt(dx*dx+dy*dy);
                        if(d>=2.2)continue;
                        double fade=Math.Clamp((1.85-d)/1.08,0,1)*contrast;
                        double warp=(Region(x/6.7,y/6.7,1713)-.5)*(.26+.35*detail);
                        double u=dx*cos+dy*sin,v=dy*cos-dx*sin+warp;
                        double radius=Math.Sqrt(u*u+v*v);
                        if(a.Dark)
                        {
                            ShapeNight(a,night,rain,rise,x,y,kind,dx,dy,u,v,radius,warp,hill,fade);
                            continue;
                        }
                        double basin=Math.Sqrt(u*u*.67+v*v*1.24)+.17*warp+
                            .19*detail*(Region(x/3.4,y/3.4,1715)-.5);
                        double height=0,moisture=0,cut=0;
                        switch(kind)
                        {
                            case 0: // long broken ridge
                                height=1.48-1.6*Math.Abs(v+.19*Math.Sin(4*u))/hill-.43*Math.Abs(u);
                                moisture=-.18;break;
                            case 1: // spring pool with a high, crescent-shaped bank
                                cut=.63-basin;moisture=.32;
                                height=1.08-1.8*Math.Abs(radius-.92)-.69*Math.Max(0,u+.25);break;
                            case 2: // wetland channels
                                moisture=.52;
                                cut=.39-Math.Abs(v+.31*Math.Sin(4*u))-.17*Math.Abs(u);
                                height=.24+.29*warp;break;
                            case 3: // dry stepped mesa
                                height=1.42-1.08*Math.Max(Math.Abs(u)*.7,Math.Abs(v))/hill;
                                moisture=-.87;break;
                            case 4: // forest bowl
                                moisture=.38-.34*Math.Max(0,.67-radius);
                                height=.96-1.35*Math.Abs(radius/hill-1.04)-.35*u;break;
                            case 5: // valley between two spurs
                                height=1.24-1.8*Math.Abs(Math.Abs(v)-.62*hill)-.6*Math.Abs(u);
                                moisture=-.23+.42*Math.Max(0,1-2*Math.Abs(v));break;
                            default: // rolling meadow
                                height=.56+.34*Math.Cos(4*u)+.19*Math.Sin(5*v);
                                moisture=.49-rain[y,x];break;
                        }
                        // Local climate and the continental gradient both affect the outcome.
                        // Dry plateaus keep sandy skirts, wet basins gather reeds.
                        rain[y,x]+=fade*moisture;
                        rise[y,x]+=fade*(Math.Max(-.25,height)-rise[y,x])*.86;
                        if(kind==2 && z[y,x]>.12)z[y,x]=Math.Max(.12,z[y,x]-fade*.55);
                        if(kind==3 && d<1.45)rain[y,x]=Math.Min(rain[y,x],1.06-fade*1.28+.25*warp);
                        if(a.Reserve.Contains(new(x,y)))continue;
                        if(cut>0 && z[y,x]>0 && s.Rain>0)
                            z[y,x]=Math.Min(z[y,x],.15-cut*fade*(.45+s.Rain*.011));
                        else if(height>.72 && z[y,x]>-.07)
                            z[y,x]=Math.Max(z[y,x],(height-.72)*fade*.54);
                    }
                }
            }
        }

        private static void ShapeNight(Continent world,byte[,] climate,double[,] rain,double[,] rise,
            int x,int y,int kind,double dx,double dy,double u,double v,double radius,double warp,double hill,double fade)
        {
            if(fade<=0)return;
            var z=world.HeightMap;
            double height,cut=0;
            byte soil;
            switch(kind)
            {
                case 0: // Skull Woods: low, wooded fingers separated by a forked clearing.
                    double fork=Math.Abs(Math.Abs(v)-Math.Max(0,.52*u+.27));
                    height=.89-1.45*Math.Abs(fork-.56)/hill-.35*radius;
                    soil=fork<.19?(byte)14:(byte)10;break;
                case 1: // Broken mountain spine with deeply incised gullies.
                    height=1.78-1.24*Math.Abs(v)/hill-.36*Math.Abs(u)-.86*Math.Pow(Math.Cos(5*u+warp),6);
                    soil=height>.63?(byte)11:(byte)15;break;
                case 2: // Misery Mire: two winding channels around a chain of hummocks.
                    double bend=v+.26*Math.Sin(3*u);
                    // Include a central pool even when the coast and a road crowd the site.
                    cut=Math.Max(.72-radius,.54-Math.Abs(Math.Abs(bend)-.58-.19*Math.Sin(5*u))-.13*Math.Abs(u));
                    height=1.16-2.4*Math.Abs(radius-1.05)-.36*Math.Abs(u);soil=12;break;
                case 3: // Lake with a hooked peninsula and an open mouth.
                    cut=.73-Math.Abs(radius-.69)-.96*Math.Max(0,u+.23);
                    height=.97-1.32*radius+.26*u;soil=radius<.55?(byte)14:(byte)12;break;
                case 4: // Stepped pyramid, aligned to the map with a southern approach.
                    double step=Math.Max(Math.Abs(dx),Math.Abs(dy))/hill;
                    height=step<.43?1.6:step<.88?.94:.13;
                    if(dy>.17 && Math.Abs(dx)<.17)height=.12;
                    soil=step<.91?(byte)13:(byte)14;break;
                case 5: // Ruined village: fragments of a raised courtyard.
                    double wall=Math.Max(Math.Abs(dx+.11*warp),Math.Abs(dy)*1.23);
                    height=dy>0 && Math.Abs(dx)<.32 || dx<-.42 && dy<-.3?.15:1.22-2.45*Math.Abs(wall-.83*hill);
                    soil=wall<.51?(byte)13:(byte)14;break;
                default: // Offset thorn rings, open on opposite sides.
                    height=1.09-2.28*Math.Abs(Math.Abs(v)-.86*hill+.42*u*u)-.66*Math.Max(0,u*v);
                    soil=height>.48?(byte)10:(byte)14;break;
            }
            if(fade>.31+.30*warp)climate[y,x]=soil;
            rain[y,x]+=fade*(soil is 10 or 12?.35:-.32);
            rise[y,x]+=fade*(Math.Max(-.25,height)-rise[y,x]);
            if(world.Reserve.Contains(new(x,y)))return;
            if(cut>0 && z[y,x]>0 && world.Geography.Rain>0)
                z[y,x]=Math.Min(z[y,x],.15-cut*fade*(.45+world.Geography.Rain*.011));
            else if(height>.72 && z[y,x]>-.07)
                z[y,x]=Math.Max(z[y,x],(height-.72)*fade*.54);
        }
    }
}
