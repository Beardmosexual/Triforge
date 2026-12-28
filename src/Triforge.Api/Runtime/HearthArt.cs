using System;
using Triforge.Api;

namespace Triforge.Modding;

internal static class HearthArt
{
    private static readonly ModImage[] Sprites=new ModImage[21];
    internal static ModImage Icon(int n)=>Sprites[n]??=Draw(n);
    private static ModImage Draw(int n)
    {
        var g=new FieldInk(16,16);
        const uint dark=0x291c27,oak=0x864730,wood=0xc28046,light=0xffc868,leaf=0x338747,green=0x9ad45c,
            white=0xffedb3,orange=0xf38532,red=0xd53c38,blue=0x5c86ac,iron=0x545272,shade=0x412634;
        void R(int x,int y,int w,int h,uint c)=>g.Rect(x,y,w,h,c);
        void Oval(int x,int y,int w,int h,uint c)
        { R(x+2,y,w-4,h,c);R(x+1,y+1,w-2,h-2,c);R(x,y+2,w,h-4,c); }
        void Sprig(int x,int y)
        {
            R(x,y+1,1,6,dark);
            for(int d=-1;d<=1;d+=2)
            {
                int a=x+(d<0?-5:1),b=y+(d<0?0:-2);
                R(a,b,5,4,dark);R(a+1,b+1,3,2,leaf);R(a+1,b+1,2,1,green);
                R(x+d,b+3,1,2,leaf);
            }
        }
        void Jar()
        {
            R(2,7,12,4,dark);R(3,9,10,6,dark);R(4,10,8,4,oak);R(3,8,10,2,wood);R(4,8,5,1,light);
        }
        if(n!=14)R(4,14,9,1,shade);
        switch(n)
        {
            case 0:
                Sprig(7,8);Sprig(8,4);R(7,1,2,4,green);R(8,1,1,2,white);break;
            case 1:
                Sprig(8,3);
                for(int j=0;j<5;j++){int x=4+j/2,w=10-2*j;R(x,5+j*2,w,3,dark);R(x+1,6+j*2,w-2,2,orange);R(x+1,6+j*2,Math.Min(2,w-2),1,light);}
                break;
            case 2:
                Sprig(8,3);Oval(2,5,12,10,dark);Oval(3,6,10,8,0x932b35);Oval(3,6,9,7,red);
                R(5,7,3,1,white);R(4,8,2,2,0xff9456);R(7,5,2,2,oak);break;
            case 3:
                R(1,5,3,8,dark);R(2,7,4,4,blue);Oval(4,4,11,10,dark);Oval(5,5,9,8,blue);
                R(6,10,7,2,white);R(7,6,5,1,0x85e3d6);R(11,7,2,2,dark);R(6,3,4,2,iron);break;
            case 4:
                Oval(3,5,10,10,dark);Oval(4,6,8,8,orange);R(3,3,10,4,dark);R(4,4,8,2,wood);
                R(5,7,6,3,light);R(6,7,2,5,white);break;
            case 5:
                R(2,11,12,4,dark);R(3,12,9,2,red);R(6,12,4,2,light);
                Oval(1,3,14,10,dark);Oval(3,6,10,6,iron);R(2,4,12,3,0x92849a);R(3,4,10,2,shade);
                R(4,5,8,1,orange);R(5,4,2,1,green);R(4,8,2,2,0xceac93);R(0,6,2,3,dark);R(14,6,2,3,dark);break;
            case 6: case 7: case 9:
                R(6,7,4,8,dark);R(7,10,1,5,wood);R(1,0,14,12,dark);R(2,1,12,10,oak);R(3,2,10,8,wood);
                R(3,2,10,1,light);
                if(n==7){g.Gem(8,6,4,leaf);R(6,6,5,3,white);R(8,7,1,2,oak);}
                if(n==6){R(7,3,3,4,dark);R(7,8,3,2,dark);R(7,3,2,3,white);}
                if(n==9){R(4,6,8,3,shade);R(5,7,6,1,white);R(6,4,4,2,red);}
                break;
            case 10:case 11:if(n==10)Sprig(8,3);Jar();break;
            case 12:
                R(0,2,16,12,dark);R(1,3,14,10,oak);
                for(int j=0;j<2;j++){R(1,7+j*5,14,1,wood);for(int i=0;i<3;i++){R(2+i*5,4+j*5,2,3,i==1?red:green);R(2+i*5,4+j*5,2,1,white);}}
                break;
            case 13:
                R(2,6,3,9,dark);R(11,6,3,9,dark);R(0,2,16,10,dark);R(1,3,14,8,wood);
                R(1,9,14,2,oak);R(6,3,4,6,red);R(3,4,4,4,white);R(10,4,3,3,green);break;
            case 14:
                for(int i=0;i<3;i++)for(int j=0;j<4;j++)R(4+4*i+(j%2),5+j*2,1,2,white);
                break;
            case 8:
                Oval(1,4,13,9,dark);Oval(2,5,11,7,blue);R(11,4,4,3,0x95d2de);R(4,7,2,2,dark);R(7,6,2,2,dark);break;
            default:
                uint fill=n switch{15=>leaf,16=>red,17=>oak,18=>orange,19=>blue,_=>light};
                Oval(1,6,14,9,dark);Oval(2,7,12,7,wood);R(2,7,12,4,white);R(3,7,10,3,fill);
                R(5,6,3,2,green);R(9,7,2,1,light);R(7,2,1,3,white);R(10,3,1,2,white);break;
        }
        return new(16,16,g.Pixels);
    }
}
