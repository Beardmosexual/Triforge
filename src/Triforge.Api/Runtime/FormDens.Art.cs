using Triforge.Api;

namespace Triforge.Modding;

internal static partial class FormDens
{
    private static readonly ModImage[] Images=new ModImage[8];
    private static ModImage Sign(bool crow,bool done)
    {
        int index=(crow?1:0)+(done?2:0);
        if(Images[index]!=null)return Images[index];
        var g=new FieldInk(16,16);
        uint light=done?0xb3c0aau:crow?0xbbe9ffu:0xffdf92u;
        uint middle=done?0x66836eu:crow?0x7490e0u:0xcd8149u;
        const uint ink=0x25182fu;
        if(crow)
        {
            for(int j=10;j>=0;j--)
            {
                int x=3+j,y=13-j;
                g.Gem(x,y,j is 0 or 10?1:3,ink);
                if(j is >1 and <10)g.Gem(x,y,2,middle);
            }
            for(int i=0;i<=10;i++)g.Dot(2+i,14-i,light);
            for(int i=3;i<=9;i+=3){g.Dot(i+1,11-i,ink);g.Dot(i+4,12-i,ink);}
        }
        else
        {
            foreach(var (x,y) in new[]{(2,7),(6,4),(10,4),(13,7)})
            {
                g.Gem(x,y,2,ink);g.Gem(x,y,1,middle);g.Dot(x,y-1,light);
            }
            g.Gem(8,10,4,ink);g.Rect(4,11,9,3,ink);
            g.Gem(8,10,3,middle);g.Rect(5,11,7,2,middle);g.Rect(7,9,3,1,light);
        }
        return Images[index]=new ModImage(16,16,g.Pixels);
    }
    private static ModImage Gap()
    {
        if(Images[4]!=null)return Images[4];
        var g=new FieldInk(16,16);
        g.Rect(0,0,16,16,0x140e27);
        for(int x=0;x<16;x++)
        {
            int h=(x*3+x/4)%4;
            g.Rect(x,0,1,h+3,0x332341);g.Rect(x,0,1,h+1,0x624c69);
            g.Dot(x,h,0xa28792);g.Rect(x,14+h/2,1,2,0x4d395e);
        }
        g.Rect(5,9,4,1,0x595388);g.Rect(8,8,4,1,0x393062);
        return Images[4]=new ModImage(16,16,g.Pixels);
    }
    private static ModImage Stairs()
    {
        if(Images[5]!=null)return Images[5];
        var g=new FieldInk(16,16);
        g.Rect(0,0,16,16,0x20182b);
        for(int j=0;j<4;j++){g.Rect(0,4*j,16,3,0x594c5d);g.Rect(0,4*j,16,1,0xb39e94);}
        for(int i=0;i<4;i++)g.Rect(4+i,5+i,8-2*i,1,0xffdf8b);
        return Images[5]=new ModImage(16,16,g.Pixels);
    }
    private static ModImage Chest(bool open)
    {
        int index=open?7:6;
        if(Images[index]!=null)return Images[index];
        var g=new FieldInk(16,16);
        g.Rect(1,1,14,14,0x231726);g.Rect(0,3,16,10,0x231726);
        g.Rect(2,2,12,11,0xa5482f);g.Rect(2,2,12,2,0xf79946);
        foreach(int i in new[]{2,12}){g.Rect(i,3,2,10,0xf3c255);g.Rect(i,3,2,1,0xffefad);}
        g.Rect(1,6,14,open?5:2,0x231726);
        g.Rect(6,open?10:6,4,4,0xffd568);g.Dot(7,open?11:7,0x382439);
        return Images[index]=new ModImage(16,16,g.Pixels);
    }
}
