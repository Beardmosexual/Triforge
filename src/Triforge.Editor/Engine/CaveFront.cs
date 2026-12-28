namespace Triforge.Editor.Engine;

// One continuous pixel surface, cut into map tiles only after the opening,
// strata, roots and threshold meet. All colors are authored in RGB.
internal static class CaveFront
{
    private sealed record Stone(int Ink,int Deep,int Shade,int Bed,int Rim,int Light,int Moss,int Leaf,int Tip,int Accent);
    private static Stone Palette(Sanctum theme)=>theme.Motif switch
    {
        "furnace"=>new(0x231d2a,0x392536,0x5a3740,0x884c41,0xaf6647,0xd9945b,0x543639,0x995339,0xe98d42,0xffc154),
        "lava" when theme.Warped=>new(0x190f28,0x2f1a42,0x45245b,0x683674,0x93507c,0xc88fa3,0x66275b,0xb13286,0xff70c0,0x93ffe9),
        "lava"=>new(0x201825,0x322634,0x4b3642,0x67444a,0x985958,0xcc8161,0x912c28,0xe34a22,0xff9c27,0xffdf68),
        "crystal" when theme.Warped=>new(0x1d1736,0x35204b,0x4c3276,0x655190,0x8674b7,0xbc9be1,0x7137ae,0xb667ee,0xf89afb,0xcaffff),
        "crystal"=>new(0x201f38,0x333352,0x44496d,0x576780,0x73879b,0xabc8ce,0x224a93,0x268bc5,0x70e8f5,0xeeffff),
        "roots"=>new(0x192a26,0x303c28,0x485035,0x786848,0x9a8755,0xc8ae70,0x235537,0x429044,0x94ce56,0xffc068),
        "tide"=>new(0x1c2839,0x263a49,0x365664,0x497880,0x679798,0x99c8b6,0x1f675d,0x479878,0x8ad99a,0xaffbff),
        "bog"=>new(0x24222c,0x383239,0x484435,0x676146,0x89805a,0xaaa56b,0x3e572e,0x688832,0xa4b94b,0xf2b566),
        "sun"=>new(0x492a30,0x703b32,0x9a5339,0xc67444,0xe79e58,0xffd587,0x54603b,0x849540,0xd4b642,0xff782f),
        "eye"=>new(0x1b162e,0x30233d,0x4c3257,0x60435b,0x835676,0xac7c94,0x3a285a,0x824488,0xcb7baf,0xffbe64),
        _=>new(0x302428,0x493639,0x634939,0x886543,0xb58a57,0xe0bd7a,0x345538,0x568142,0x90b952,0xf3c276)
    };
    internal static uint[][] Render(int width,int rows,Sanctum theme,int seed)
    {
        theme??=Sanctum.Caves[0];
        var s=Palette(theme);
        bool hot=theme.Motif is "lava" or "furnace",green=theme.Motif is "roots" or "bog" or "eye";
        int span=16*width,height=16*rows,mid=span/2;
        var rng=new Random(unchecked(seed*1051+width*73+rows*97));
        var ink=new uint[(height+16)*span];
        void Put(int x,int y,int rgb)
        {
            if((uint)x>=span || (uint)y>=height+16 || y>=height && (x<mid-16 || x>=mid+16))return;
            ink[y*span+x]=0xff000000u|(uint)(rgb>>16|rgb&0xff00|(rgb&255)<<16);
        }
        // Irregular stepped shoulder, steeper at the foot of the cut.
        int[] top=new int[span];
        double slope=theme.Motif switch{"furnace" or "lava"=>1.7,"crystal"=>2.1,"sun"=>5,"roots"=>3.8,_=>2.65};
        double phase=rng.NextDouble()*5,crestShift=(rng.NextDouble()-.5)*.27;
        for(int x=0;x<span;x++)
        {
            double u=(x-mid+.5)/mid,a=Math.Abs(u-crestShift*(1-u*u));
            double ledge=.10+.73*Math.Pow(a,slope)+.064*Math.Sin(x*.14+phase)+.042*Math.Sin(x*.31+phase);
            if(theme.Motif=="sun")ledge=Math.Round(ledge*7)/7;
            if(hot)ledge+=.1*Math.Max(0,1-5*a);
            int y0=Math.Clamp((int)(height*ledge),3,height-6);
            top[x]=y0;
            for(int y=y0;y<height;y++)
            {
                int layer=(y+(int)(Math.Sin(x*.13)*2)+x/19)%11;
                int c=y==y0 || y==height-1?s.Ink:y<y0+3?s.Light:y<y0+6?s.Rim:
                    layer==0?s.Deep:layer<3?s.Bed:layer<8?s.Shade:s.Deep;
                Put(x,y,c);
            }
        }
        void Rock(int cx,int cy,int w,int h,int tilt,bool moss)
        {
            for(int j=-h;j<=h;j++)for(int i=-w-3;i<=w+3;i++)
            {
                int u=i+j*tilt/h,x=cx+i,y=cy+j+(i*(cx%5-2))/w;
                if((uint)x>=span || y>=height || y<top[x]-4)continue;
                int rim=Math.Min(Math.Min(w-Math.Abs(u),h-Math.Abs(j)),w+h-Math.Min(w,h)/2-Math.Abs(u)-Math.Abs(j));
                if(rim<0)continue;
                int lit=2*j+u*h/w+(i/4+cy)%3;
                int c=rim==0?s.Ink:lit>h?s.Deep:lit>0?s.Shade:lit>-h?s.Bed:rim==1?s.Light:s.Rim;
                if(rim>2 && j>=0 && u==w/3-j/3)c=s.Deep;
                if(rim>2 && j<-2 && (i*13+j*47+cx*7)%37==0)c=s.Bed;
                if(moss && rim>0 && j<-h/3+((i+cx*3)&3))c=rim==1?s.Tip:j<-h+4?s.Leaf:s.Moss;
                Put(x,y,c);
            }
        }
        // Weathered shelves break into coarse blocks of different sizes.
        // Broad slabs at the crest, splintered talus along both shoulders.
        for(int pass=0;pass<2;pass++)
        for(int x=1+rng.Next(6);x<span;)
        {
            int w=theme.Motif=="sun"?rng.Next(11,20):rng.Next(8,16);
            int cx=Math.Min(span-1,x+w-3);
            for(int y=top[cx]+rng.Next(1,6);y<height+4;)
            {
                int h=theme.Motif=="sun"?rng.Next(5,8):rng.Next(6,13);
                if(pass==0 || rng.Next(4)==0)
                    Rock(cx+rng.Next(-4,4),y,w+rng.Next(-3,4),h,rng.Next(-5,6),
                        !hot && theme.Motif!="sun" && (y<=top[cx]+7 || green && rng.Next(3)==0));
                y+=h+rng.Next(6,11);
            }
            x+=w*2-rng.Next(3,8);
        }
        for(int k=0;k<span/5;k++)
        {
            int x=rng.Next(span);
            int y=top[x]+rng.Next(2,Math.Max(4,height-top[x]));
            if(Math.Abs(x-mid)<22 || rng.Next(4)==0)continue;
            Rock(x,y,rng.Next(4,10),rng.Next(4,9),rng.Next(-3,4),green && rng.Next(2)==0);
        }
        // A recessed dark throat, an inner bevel and staggered keystones.
        int arch=Math.Min(32,height-7);
        for(int x=-20;x<20;x++)
        {
            int a=Math.Abs(2*x+1)/2;
            int crest=height-arch+Math.Max(0,a-6)/2+Math.Max(0,a-10);
            for(int y=crest;y<height;y++)
            {
                int rim=Math.Min(y-crest,19-a);
                int c=rim<2?s.Ink:rim<4?s.Deep:rim<6?s.Shade:rim<8?s.Deep:
                    y<height-8?0x120f1c:y<height-5?0x211929:s.Deep;
                Put(mid+x,y,c);
            }
        }
        for(int side=-1;side<=1;side+=2)
        {
            int x=mid+side*20;
            Rock(x,height-11,7,10,-side,false);
            Rock(x-side*2,height-arch+8,8,8,-2*side,green);
            Rock(mid+side*10,height-arch+1,7,6,-side,green);
            Rock(mid+side*24,height-5,8,4,side,!hot && theme.Motif!="sun");
        }
        Rock(mid,height-arch,6,5,1,green || theme.Motif=="stone");
        for(int y=-5;y<=9;y++)for(int x=-16;x<16;x++)
        {
            int a=Math.Abs(x);
            if(a>11+(y+5)/2 || y>8-a/5+((x+16)/3%2))continue;
            int c=y<-3?s.Deep:y<0?s.Shade:y<3?s.Bed:y<6?s.Rim:s.Bed;
            if(rng.Next(13)==0)c=y<1?s.Deep:s.Shade;
            if(y>=5 && (x+16+y*31)%7==0)continue;
            Put(mid+x,height+y,c);
        }
        void Frond(int x,int y,int side,int length)
        {
            for(int i=0;i<length;i++)
            {
                int u=x+i*side/3;
                Put(u,y-i,s.Ink);Put(u+side,y-i,i<length/2?s.Moss:s.Leaf);
                if(i%3==0)Put(u+side*2,y-i,s.Tip);
            }
        }
        void Vine(int x,int y,int length)
        {
            for(int j=0;j<length && y+j<height-3;j++)
            {
                int u=x+(int)(Math.Sin(j*.35+x)*1.7);
                Put(u,y+j,s.Ink);Put(u+1,y+j,s.Moss);
                if(j%5==0)for(int d=1;d<=3;d++)
                {
                    int v=u+(j%2==0?d:-d);
                    Put(v,y+j+1,s.Ink);Put(v,y+j,d==3?s.Tip:s.Leaf);Put(v,y+j-1,s.Moss);
                }
            }
        }
        void Leaves(int x,int y,int radius)
        {
            for(int j=-radius;j<=radius;j++)
            for(int i=-radius;i<=radius;i++)
            {
                int d=Math.Abs(i)+Math.Abs(j)*2;
                if(d>radius+2 || Math.Abs(i)>=radius || j>radius/2)continue;
                int c=d>radius?s.Ink:j>0?s.Moss:j<0 && i<2?s.Tip:s.Leaf;
                Put(x+i,y+j,c);
            }
        }
        void Shard(int x,int y,int h,int slant)
        {
            for(int j=0;j<h;j++)
            {
                int r=Math.Min(Math.Min(6,2+h/7),Math.Min(h-1-j,j+2));
                for(int i=-r;i<=r;i++)
                    Put(x+i+j*slant/h,y-j,Math.Abs(i)==r?s.Ink:i<0?s.Tip:i==0?s.Accent:i==1?s.Leaf:s.Moss);
            }
        }
        void Crack(int x,int y,int length)
        {
            int d=1;
            for(int j=0;j<length && y+j<height-2;j++)
            {
                if(j%4==0)d=rng.Next(2)*2-1;
                x+=d;Put(x-1,y+j,s.Ink);Put(x,y+j,s.Leaf);Put(x+1,y+j,j%6<3?s.Accent:s.Tip);
            }
        }
        for(int side=-1;side<=1;side+=2)
        {
            int x=mid+side*(mid-9),y=height-3;
            int high=mid+side*(mid/2),ridge=top[high]+6;
            switch(theme.Motif)
            {
                case "crystal":
                    Shard(x,y,18,4*side);Shard(x-side*6,y,12,-side*3);
                    Shard(high,ridge+9,Math.Min(25,ridge+10),side*5);
                    Shard(high+side*6,ridge+11,Math.Min(15,ridge+10),side*8);
                    if(height>48)Shard(mid-side*8,21,side==1?19:14,-side*3);break;
                case "lava":case "furnace":
                    Crack(high,ridge,Math.Min(height-ridge-2,theme.Motif=="lava"?40:15));
                    if(height>48)
                    {
                        Crack(high-side*11,ridge+8,theme.Motif=="lava"?22:9);
                        for(int k=0;k<8;k++)Put(high+side*rng.Next(10),ridge+rng.Next(20),s.Tip);
                    }
                    Crack(x,y-12,11);
                    if(theme.Motif=="lava")for(int j=0;j<3;j++)for(int i=0;i<8-j*2;i++)
                        Put(mid+side*(3+i),height-8+j,j==0?s.Moss:j==1?s.Leaf:s.Tip);
                    break;
                case "eye":case "roots":case "bog":
                    for(int i=0;i<4;i++)
                    {
                        int u=mid+side*(10+rng.Next(mid-13));
                        int n=rng.Next(11,theme.Motif=="roots"?55:28);
                        Vine(u,top[u]+1,n);
                        Leaves(u,top[u]+2,rng.Next(4,8));
                        for(int j=7;j<n && top[u]+j<height-5;j+=7)Leaves(u+4*((j/7)%2*2-1),top[u]+j,4);
                    }
                    if(theme.Motif=="eye")
                    {
                        for(int i=-5;i<=5;i++)for(int j=-3;j<=3;j++)
                            if(Math.Abs(i)+2*Math.Abs(j)<=6)Put(high+i,ridge+6+j,Math.Abs(i)<2 || Math.Abs(i)+2*Math.Abs(j)>4?s.Ink:s.Accent);
                    }
                    else if(theme.Motif=="bog")for(int i=0;i<3;i++)
                    {
                        int u=x-5*i*side,h=rng.Next(5,14);
                        for(int j=0;j<h;j++)Put(u,y-j,s.Light);
                        for(int d=-4;d<=4;d++)
                        {
                            Put(u+d,y-h,s.Ink);Put(u+d,y-h-1,s.Accent);
                            if(Math.Abs(d)<4)Put(u+d,y-h-2,0xc85a40);
                            if(Math.Abs(d)<3)Put(u+d,y-h-3,d==-1?s.Light:0xf48a51);
                        }
                    }
                    else
                    {
                        for(int i=0;i<5;i++)Frond(x+side*(i-2),y,i%2==0?side:-side,7+rng.Next(7));
                        for(int k=0;k<4;k++)Leaves(mid+side*(5+k*5),height-arch-2+k*2,5);
                        Vine(mid+side*16,height-arch,12);
                    }
                    break;
                case "tide":
                    for(int i=0;i<4;i++)Frond(x-i*side,y,side,8+rng.Next(9));
                    for(int j=ridge+3;j<height-3;j++)
                    {
                        int u=high+side*6+(int)(1.5*Math.Sin(j*.18));
                        Put(u-2,j,0x224354);Put(u-1,j,j%13<6?0x4685ad:0x64c4d4);
                        Put(u,j,j%7<=2?s.Accent:0x68d5df);Put(u+1,j,0x4685ad);Put(u+2,j,s.Deep);
                        if(j>=height-6)for(int d=-4;d<=4;d++)Put(u+d,j,(j+d)%3==0?s.Accent:0x4e9caf);
                    }
                    Leaves(high,ridge+2,6);
                    for(int i=0;i<10;i++)Put(mid+side*(4+i),height+3+i%2,i%4==0?s.Accent:0x63afbe);
                    break;
                case "sun":
                    for(int i=-3;i<=3;i++)Frond(x+i,y,i<0?-1:1,12-Math.Abs(i)*2);
                    if(height>48)
                    {
                        for(int i=0;i<4;i++)Frond(high+i,ridge,i>1?1:-1,8);
                        for(int i=0;i<9;i++)Put(high-i*side,ridge+7,s.Light);
                    }
                    for(int j=-2;j<=2;j++)Put(x+j,y-9,j==0?s.Light:s.Accent);
                    break;
                default:
                    for(int i=-2;i<=2;i++)Frond(x+i,y,i<0?-1:1,rng.Next(4,10));
                    Leaves(high,ridge,6);Vine(high,ridge,9);break;
            }
        }
        // Finish broken edges against the surrounding turf with a thin
        // contour and sunlit chips rather than a hard rectangular cut.
        for(int x=0;x<span;x++)
        {
            int trim=Math.Max(0,5-Math.Min(x,span-1-x));
            int drop=Math.Abs(x-mid)<17?0:(trim+1)/2+(int)(1.4+Math.Sin(x*.41));
            for(int y=height-drop;y<height;y++)ink[y*span+x]=0;
        }
        for(int y=0;y<height;y++)for(int x=0;x<span;x++)
        {
            int k=y*span+x;
            if(ink[k]==0)continue;
            if(x==0 || x==span-1 || y==0 || ink[k-1]==0 || ink[k+1]==0 || ink[k-span]==0 || ink[k+span]==0)
                Put(x,y,s.Ink);
        }
        int depth=width switch{8=>6,6=>5,4=>3,_=>throw new ArgumentOutOfRangeException(nameof(width))};
        var tiles=new uint[width*depth+2][];
        for(int row=0;row<=rows;row++)for(int col=0;col<width;col++)
        {
            int stair=col-width/2+1;
            if(row==rows && stair is not (0 or 1))continue;
            var tile=new uint[256];
            for(int j=0;j<16;j++)Array.Copy(ink,((row*16+j)*width+col)*16,tile,j*16,16);
            if(tile.Any(c=>c!=0))tiles[row==rows?width*depth+stair:(depth-rows+row)*width+col]=tile;
        }
        return tiles;
    }
}
