using System;
using Triforge.Api;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Modding;

internal static partial class FieldEncounters
{
    private static MapEventRunner.EncounterVisit _focus;
    private static int _barLife,_hp,_lastHp,_lag,_lastHit,_grace;
    private static string _barTitle,_barValue;
    internal static bool InRange(int dx,int dy,bool selected,bool struck=false)=>
        (long)dx*dx+(long)dy*dy<=(selected?(struck?176*176:132*132):104*104);

    private static void UpdateBar(bool active)
    {
        if(!active || _glowCount==0){_focus=null;_barLife=0;return;}
        int best=int.MaxValue,slot=-1;
        for(int k=0;k<Sites.Length;k++)
        {
            var site=Sites[k];
            if(site==null || site.Rule.Rank!=4 || site.Dead || sprite_state[k]<9 ||
                sprite_type[k]!=site.Type || sprite_health[k]==0 || !FieldTerrain.SameRoute(-1,k))continue;
            int x=(sprite_x_lo[k]|sprite_x_hi[k]<<8),y=(sprite_y_lo[k]|sprite_y_hi[k]<<8);
            int dx=x-link_x_coord,dy=y-link_y_coord-8;
            bool current=site==_focus;
            // A sword beam can knock the target just past the edge of the
            // screen. Keep the damage visible briefly, without acquiring a
            // distant target or retaining an actor that has left the field.
            bool struck=current && (_grace>0 || sprite_health[k]<_lastHp);
            if(!InRange(dx,dy,current,struck))continue;
            int screenX=(short)(x-BG2HOFS_copy2),screenY=(short)(y-BG2VOFS_copy2);
            if(!struck && (screenX< -16-ZeldaGame.ViewReach.Left || screenX>=256+ZeldaGame.ViewReach.Right ||
                screenY< -16-ZeldaGame.ViewReach.Top || screenY>=224+ZeldaGame.ViewReach.Bottom))continue;
            int score=(int)Math.Sqrt(dx*dx+dy*dy)-(current?16:0);
            if(score<best){best=score;slot=k;}
        }
        if(slot<0)
        {
            if(_focus!=null && TraceBoss)Game.Log.Write("Miniboss","Bar closed");
            _focus=null;_barLife=0;
            return;
        }
        var boss=Sites[slot];
        int hp=Math.Min(boss.MaxHealth,(int)sprite_health[slot]);
        if(_focus!=boss)
        {
            _focus=boss;_barLife=0;_lastHp=-1;_lag=hp;_lastHit=_grace=0;
            _barTitle=boss.Title.ToUpperInvariant();
            if(_barTitle.Length>19)_barTitle=_barTitle.Substring(0,19);
        }
        _barLife=Math.Min(10,_barLife+1);
        _hp=hp;
        if(_grace>0)_grace--;
        if(hp!=_lastHp)
        {
            if(hp<_lastHp){_lastHit=17;_grace=42;}
            _lastHp=hp;_barValue=$"{hp}/{boss.MaxHealth}";
            if(TraceBoss)Game.Log.Write("Miniboss",$"Bar {boss.Title} {_barValue} slot {slot}");
        }
        if(_lag<_hp)_lag=_hp;
        if(_lastHit>0)_lastHit--;
        else if(_lag>_hp)_lag-=Math.Max(1,(_lag-_hp+7)/8);
    }

    internal static void DrawBoss(uint[] pixels,int w,int h,int left)
    {
        if(_focus==null || _barLife==0 || !Glowing || _focus.Dead)return;
        int cy=(short)(link_y_coord-BG2VOFS_copy2)+16;
        // Keep the player's feet visible even close to the field's south edge.
        int y=cy>h-48?50:h-33;
        DrawMeter(pixels,w,h,left+128,y,_barTitle,_barValue,_hp,_focus.MaxHealth,_lag,_barLife,_lastHit);
    }

    // Five-by-seven bitmap letters keep the name legible at the game's
    // native resolution. Each entry is one glyph, read from top to bottom.
    private static readonly byte[][] Glyphs=Array.ConvertAll(new[]{
        "0E11111F111111","1E11111E11111E","0F10101010100F","1E11111111111E","1F10101E10101F",
        "1F10101E101010","0F10101711110F","1111111F111111","0E04040404040E","0702020212120C",
        "11121418141211","1010101010101F","111B1515111111","11191513111111","0E11111111110E",
        "1E11111E101010","0E11111115120D","1E11111E141211","0F10100E01011E","1F040404040404",
        "1111111111110E","11111111110A04","1111111515150A","11110A040A1111","11110A04040404",
        "1F01020408101F","0E11131519110E","040C040404040E","0E11010204081F","1E01010E01011E",
        "02060A121F0202","1F10101E01011E","0E10101E11110E","1F010204080808","0E11110E11110E",
        "0E11110F01010E","01010204081010","0000001F000000"},Convert.FromHexString);

    internal static void DrawMeter(uint[] pixels,int w,int h,int cx,int y,string title,string value,
        int hp,int max,int trail,int age,int hit)
    {
        if(max<=0 || age<=0 || w<200 || h<32)return;
        const int width=192,height=25;
        int left=Math.Clamp(cx-width/2,0,w-width);
        y=Math.Clamp(y+(10-age)/2,0,h-height);
        int alpha=Math.Clamp(age,1,10)*255/10;
        void Dot(int x,int row,uint rgb,int opacity=255)
        {
            int i=(y+row)*w+left+x;
            pixels[i]=(uint)((alpha*opacity/255)<<24)|rgb;
        }
        void Span(int x0,int x1,int row,uint color,int opacity=255)
        {for(int x=x0;x<=x1;x++)Dot(x,row,color,opacity);}
        const uint ink=0x190f21,brass=0xbc7947,gold=0xffce78,lit=0xffecba;
        for(int j=0;j<height;j++)
        {
            int cut=Math.Max(0,4-Math.Min(j,height-1-j));
            Span(cut,width-1-cut,j,ink,245);
            if(j==1 || j==height-2)Span(4,width-5,j,j==1?gold:brass);
            else if(j>1 && j<height-2)
            {
                Dot(cut+1,j,brass);Dot(width-cut-2,j,brass);
                Span(cut+2,width-cut-3,j,j<=13?0x352033u:0x281624u,236);
            }
        }
        void Type(string text,int x,uint color)
        {
            foreach(char c in text)
            {
                int n=c is >= 'A' and <= 'Z'?c-'A':c is >= '0' and <= '9'?26+c-'0':c=='/'?36:c=='-'?37:-1;
                if(x+5>=width-3)break;
                if(n>=0)
                    for(int j=0;j<7;j++)for(int i=0;i<5;i++)
                        if((Glyphs[n][j]&(16>>i))!=0){Dot(x+i,6+j,ink);Dot(x+i,5+j,color);}
                x+=6;
            }
        }
        // Crown, jewel and a separate numeric readout.
        for(int x=0;x<11;x++)
        {
            int tip=Math.Min(Math.Min(x,10-x),Math.Abs(x-5));
            for(int j=5+tip*2;j<=10;j++)Dot(8+x,j,j==5+tip*2?lit:gold);
            Dot(8+x,11,brass);
        }
        Dot(13,8,0xf75159);Dot(13,9,0xb6264a);
        Type(title,24,lit);Type(value,width-7-value.Length*6,gold);
        const int len=174;
        int fill=(Math.Clamp(hp,0,max)*len+max-1)/max;
        int wake=(Math.Clamp(trail,0,max)*len+max-1)/max;
        for(int j=0;j<8;j++)
        {
            int edge=j is 0 or 7?2:j is 1 or 6?1:0;
            Span(7+edge,184-edge,14+j,j==7?0x805038u:ink);
        }
        for(int i=0;i<len;i++)for(int row=0;row<5;row++)
        {
            uint c=i>=wake?0x523246u:i>=fill?0xffc879u:hit>=14?0xffe2b1u:
                row==0?0xff9482u:row==1?0xf8585eu:row==4?0xab2348u:0xe73753u;
            if((i+1)%29==0 && i<len-1 && row<3)c=0x63223c;
            Dot(9+i,15+row,c);
        }
    }
}
