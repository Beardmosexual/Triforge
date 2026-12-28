using System;
using Triforge.Api;

namespace Triforge.Modding;

internal static partial class Sunlight
{
    // Build the lit versions once. Frame zero is always the original
    // standing tile. No draw order, footprint or saved tile ID changes.
    internal sealed record Lamp(int X,int Y,bool Fire,int Seed,ModImage Frames)
    {
        internal int Radius=>Fire?33:23;
        internal int Frame(float evening,long tick,out float power)
        {
            float delay=(Seed&255)/520f;
            float level=Ease((evening-delay)/.49f);
            double t=tick*.114+(Seed&1023);
            float shimmer=(float)(Math.Sin(t)*.48+Math.Sin(t*2.31)*.32+Math.Sin(t*.41)*.20);
            power=level*(Fire?.89f+.105f*shimmer:.8f+.045f*shimmer);
            int step=(int)Math.Round(level*8);
            return Fire && step==8 ? 9+(int)Math.Clamp((shimmer+1)*2,0,3) : step;
        }
    }

    internal static Lamp Fixture(FieldTerrain.Building design,int column,int width,int above,int left,int foot,int map,uint[] pixels)
    {
        if(design==null || design.Kind is <0 or >3 || width<4 || above<1 ||
           design.Floors<1 || design.Depth<1 || column<0 || column>=width || pixels?.Length!=256)return null;
        int door=design.Door switch {1=>2,2=>width-4,_=>(width-2)/2};
        if(door<1 || door+2>=width)return null;
        bool monumental=design.Kind>=2;
        bool fire=above==1 && (monumental ? column==door-1 || column==door+2 : column==door);
        int x,y;
        if(fire)
        {
            x=monumental?8:3;y=monumental?6:7;
        }
        else
        {
            // Timber walls use the left and right originals, each with an
            // off-centre six-pixel lattice. The narrow hut omits both bays.
            if(monumental || width==4 || above%2==0 || (above-1)/2>=design.Floors ||
                above==1 && (column==door || column==door+1))return null;
            bool west=column<door;
            if((west?column:width-1-column)%3!=1)return null;
            x=west?4:12;y=6;
        }
        if((pixels[y*16+x]>>24)<128)return null;
        int seed=unchecked(map*73856093 ^ (left+column)*19349663 ^ (foot-above)*83492791);
        seed=unchecked((seed^(seed>>16))*0x45d9f3b);
        int count=fire?12:8;
        uint[] frames=new uint[256*count];
        for(int k=1;k<=count;k++)
        {
            int start=256*(k-1);
            Array.Copy(pixels,0,frames,start,256);
            void Dot(int dx,int dy,int rgb)
            {
                int i=(y+dy)*16+x+dx;
                uint before=pixels[i];
                if(before>>24<128)return;
                int n=Math.Min(8,k);
                uint Channel(int a,int b)=>(uint)((a*(8-n)+b*n+4)/8);
                frames[start+i]=0xff000000u|Channel((int)(before&255),rgb>>16)|
                    Channel((int)(before>>8&255),rgb>>8&255)<<8|Channel((int)(before>>16&255),rgb&255)<<16;
            }
            if(!fire)
            {
                // Retain the wood dividers and the dark diamonds in the lead.
                for(int j=-2;j<=1;j++)for(int i=-3;i<=2;i++)
                {
                    bool rim=j is -2 or 1;
                    bool diamond=i is -3 or -1 or 0 or 2;
                    Dot(i,j,diamond==rim?(j<0?0xffd472:0xffeb99):0x99512e);
                }
                for(int i=-3;i<=2;i++)Dot(i,3,0xd99249);
            }
            else
            {
                int flick=k<=8?0:k-9;
                int lean=flick==1?-1:flick==3?1:0;
                // A wall bracket, copper lip, ember and a moving yellow core.
                for(int j=2;j<=5;j++){Dot(-1,j,0x3b2424);Dot(0,j,0x8e4f29);Dot(1,j,0x342330);}
                for(int i=-2;i<=2;i++){Dot(i,2,0x392332);Dot(i,1,0xd28338);}
                for(int i=-1;i<=1;i++){Dot(i,0,0xff9139);Dot(i,-1,0xff6e20);}
                Dot(0,0,0xfff6b1);Dot(0,-1,0xffcf42);Dot(lean,-2,0xffab26);
                if(flick!=2)Dot(lean,-3,0xff6b29);
                if(flick==3)Dot(0,-4,0xff8e28);
            }
        }
        return new(x,y,fire,seed,new ModImage(16,16*count,frames,16,16));
    }
}
