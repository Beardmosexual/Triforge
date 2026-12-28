using System;
using System.Collections.Generic;
using Triforge.Api;
using Triforge.Snes;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Modding;

// The ambience clock is read only. The field's original pixels, collision,
// weather, quest clock, grade commands and saved palettes all stay intact.
internal static partial class Sunlight
{
    internal readonly record struct Sky(float Night,float Dusk,float Dawn,float Moon,float Lamps);
    internal static bool Enabled=true;
    internal static bool Active {get;private set;}
    private static Sky _now;
    private static bool _outside,_supplied;
    private static readonly Picture Scene=new();
    private static readonly List<Pool> Lamps=new();

    internal static float Ease(double value)
    {
        float a=(float)Math.Clamp(value,0,1);
        return a*a*(3-2*a);
    }

    internal static Sky At(double hour,double sunrise,double sunset,int phase,SceneryAudio.Conditions sky)
    {
        if(!(sunrise>=0 && sunset<24 && sunset>sunrise+2)){sunrise=6;sunset=18;}
        // Signed distance round midnight also works for a late summer sunset.
        double day=sunset-sunrise;
        double fromRise=((hour-sunrise+24)%24+24)%24;
        double distance=fromRise<=day?Math.Min(fromRise,day-fromRise):-Math.Min(fromRise-day,24-fromRise);
        float night=1-Ease((distance+1.64)/3.05);
        float lamps=1-Ease((distance+1.12)/2.08);
        double morning=(hour-sunrise+36)%24-12,evening=(hour-sunset+36)%24-12;
        float clear=(1-.8f*sky.Rain)*(sky.Snow?.42f:sky.Fog?.58f:1);
        float dawn=Ease(1-Math.Abs(morning-.28)/1.85)*clear;
        float dusk=Ease(1-Math.Abs(evening+.46)/2.18)*clear;
        float moon=(.32f+.68f*(1-Math.Abs(4-(phase&7))/4f))*clear;
        return new(night,dusk,dawn,moon,lamps);
    }

    internal static void Reset()
    {
        Enabled=true;
        Begin(false,default,false);
    }

    // Dialogue, potions and the inventory still show the field behind
    // their text. The map screens and the save menu draw their own scene.
    internal static bool IsField(int module,int previous,int menu,bool indoors)
    {
        if(indoors)return false;
        if(module==14)return previous is 9 or 11 && menu is not (3 or 7 or 10 or 11);
        return module is 9 or 11 or 15 or 16;
    }

    internal static void Begin(bool outside,Sky sky,bool supplied)
    {
        Lamps.Clear();
        _outside=Enabled && outside;
        _now=sky;
        _supplied=supplied;
        // If another mod supplies the night, send it the physical lights.
        // Never apply two night filters to the same picture.
        Active=_outside && !supplied && (sky.Night>0 || sky.Dusk>0 || sky.Dawn>0);
    }

    internal readonly record struct Pool(int X,int Y,int Radius,float Power,LightColor Color);
    internal static int Light(Lamp lamp,int x,int y,long frame)
    {
        if(!_outside || _now.Lamps<=0)return 0;
        int index=lamp.Frame(_now.Lamps,frame,out float power);
        if(index==0)return 0;
        x+=lamp.X;y+=lamp.Y;
        var color=lamp.Fire?LightColor.Fire:LightColor.Candle;
        if(_supplied)
            LightRegistry.Instance.Glow(x,y,lamp.Radius,color,lamp.Fire?.74f:.18f,power);
        else Lamps.Add(new(x,y,lamp.Radius,power,color));
        return index;
    }

    internal static void DrawLine(Ppu ppu,int w,int h,int left,int y,int start)
    {
        // The same view shift as a standing picture, including the extra
        // widescreen columns and the neighbouring side of a region border.
        int x0=BG2HOFS_copy2+ppu.viewShiftX-left,y0=BG2VOFS_copy2-ppu.viewShiftY;
        if(Scene.Needs(w,h,x0,y0,ModHooks.Frame))
        {
            Scene.Prepare(w,h,_now,x0,y0,ModHooks.Frame);
            foreach(var p in Lamps)Scene.Add(p);
            if(_now.Night>.01f)
            {
                foreach(var l in LightRegistry.Instance.InView(x0,y0,w,h))
                {
                    if(!(l.Radius>0 && l.Strength>0))continue;
                    float flame=1-.12f*l.Flicker*(1+(float)Math.Sin(ModHooks.Frame*.28+l.X+l.Y));
                    Scene.Add(new(l.X,l.Y,(int)Math.Clamp(l.Radius,1,192),
                        Math.Clamp(l.Strength*flame*_now.Night,0,1),l.Color));
                }
            }
        }
        Scene.Row(ppu.renderBuffer,start,y,ppu.bgBuffers[0],Ppu.kPpuExtraLeftRight-left);
    }

    // One small light map per picture, reused for additional scanlines.
    // All channels are multiplicative so black stays black and the PPU's
    // existing fades and windows continue to work even with HD off.
    internal sealed class Picture
    {
        private struct Light { internal float R,G,B; }
        private Light[] _pools=Array.Empty<Light>();
        private int _w,_h,_left,_top;
        private long _frame=-1;
        private bool _hasPools;
        private int rr,rg,rb,gr,gg,gb,br,bg,bb;
        internal bool Needs(int w,int h,int left,int top,long frame)=>
            _frame!=frame || w!=_w || h!=_h || left!=_left || top!=_top;

        internal void Prepare(int width,int height,Sky sky,int left=0,int top=0,long frame=0)
        {
            _frame=frame;_w=width;_h=height;_left=left;_top=top;
            _hasPools=false;
            float n=sky.Night,m=sky.Moon*n,s=sky.Dusk,d=sky.Dawn;
            static int Fix(float x)=>(int)MathF.Round(256*x);
            rr=Fix(1-.64f*n+.095f*m+.20f*s+.14f*d);
            rg=Fix(.235f*s+.105f*d);rb=Fix(.045f*n+.055f*d);
            gr=Fix(.054f*s+.046f*d);gg=Fix(1-.56f*n+.115f*m-.068f*s-.03f*d);gb=Fix(.055f*n);
            br=Fix(.043f*n+.028f*s+.058f*d);bg=Fix(.20f*n+.042f*m+.06f*d);
            bb=Fix(1-.34f*n+.135f*m-.17f*s+.025f*d);
        }

        internal void Add(Pool source)
        {
            int x=source.X-_left,y=source.Y-_top,r=source.Radius;
            if(r<1 || x<=-r || x>=_w+r || y<=-r || y>=_h+r || source.Power<=0)return;
            if(_pools.Length<_w*_h)_pools=new Light[_w*_h];
            else if(!_hasPools)Array.Clear(_pools,0,_w*_h);
            _hasPools=true;
            float inv=1f/(r*r);
            var c=source.Color;
            int x1=Math.Max(0,x-r),x2=Math.Min(_w,x+r+1);
            for(int j=Math.Max(0,y-r);j<Math.Min(_h,y+r+1);j++)
            {
                float a=1-(j-y)*(j-y)*inv;
                for(int i=x1;i<x2;i++)
                {
                    float t=a-(i-x)*(i-x)*inv;
                    if(t<=0)continue;
                    float f=t*t*t*source.Power;
                    ref var q=ref _pools[j*_w+i];
                    // Two nearby windows merge without blowing out the wall.
                    q.R=Math.Max(q.R,f*c.Red);
                    q.G=Math.Max(q.G,f*c.Green);
                    q.B=Math.Max(q.B,f*c.Blue);
                }
            }
        }

        internal void Row(byte[] bytes,int start,int y,ushort[] layers=null,int off=0)
        {
            for(int i=0;i<_w;i++,start+=4)
            {
                if(layers!=null && (layers[off+i]&0xf00)==0x200)continue; // BG3 text and HUD
                int b=bytes[start],g=bytes[start+1],r=bytes[start+2];
                int red=(r*rr+g*rg+b*rb+128)>>8;
                int green=(r*gr+g*gg+b*gb+128)>>8;
                int blue=(r*br+g*bg+b*bb+128)>>8;
                if(_hasPools)
                {
                    ref var light=ref _pools[y*_w+i];
                    float value=(r+g+b)*.067f;
                    float warmth=Math.Clamp(light.R-light.B,0,1);
                    // Warm light displaces the blue sky contribution even on
                    // pale walls, where blue can already exceed the day value.
                    red+=(int)((Math.Max(0,r-red)+value)*light.R+Math.Max(0,g-r)*warmth*1.16f);
                    green+=(int)((Math.Max(0,g-green)+value*.76f)*light.G);
                    blue+=(int)((Math.Max(0,b-blue)+value*.36f)*light.B-blue*warmth*.56f);
                }
                bytes[start]=(byte)Math.Min(255,blue);
                bytes[start+1]=(byte)Math.Min(255,green);
                bytes[start+2]=(byte)Math.Min(255,red);
            }
        }
    }
}
