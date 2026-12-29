using System;

namespace Triforge.Modding;

// A shared game-pixel surface. The map screen and inventory page use
// different renderers, but can share the same lettering and palette.
internal sealed class FieldInk(int width,int height)
{
    internal readonly int Width=width,Height=height;
    internal readonly uint[] Pixels=new uint[width*height];
    internal const uint Night=0x151827,Panel=0x24283b,Line=0x414762,Gold=0xf6c76b,
        Paper=0xffedc5,Soft=0xb1b8cf,Mint=0x78ddbd,Deep=0x0e101d;
    internal static uint Pack(uint c)=>0xff000000u|((c&255)<<16)|(c&0xff00)|(c>>16);
    internal void Dot(int x,int y,uint ink)
    {
        if((uint)x<Width && (uint)y<Height)Pixels[y*Width+x]=Pack(ink);
    }
    internal void Rect(int x,int y,int w,int h,uint ink)
    {
        int a=Math.Max(0,x),b=Math.Min(Width,x+w);
        if(a>=b)return;
        uint color=Pack(ink);
        for(int r=Math.Max(0,y);r<Math.Min(Height,y+h);r++)Array.Fill(Pixels,color,r*Width+a,b-a);
    }
    internal void Edge(int x,int y,int w,int h,uint ink)
    {
        Rect(x+1,y,w-2,1,ink);Rect(x+1,y+h-1,w-2,1,ink);
        Rect(x,y+1,1,h-2,ink);Rect(x+w-1,y+1,1,h-2,ink);
    }
    internal void Gem(int x,int y,int size,uint ink)
    {
        for(int j=-size;j<=size;j++)
        {
            int n=size-Math.Abs(j);Rect(x-n,y+j,2*n+1,1,ink);
        }
    }
    // Five columns per glyph, top pixel first.
    private const string Alphabet="ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 .,-/+%<>:!?'";
    private static readonly string[] Font=[
        "7E0909097E","7F49494936","3E41414122","7F4141221C","7F49494941","7F09090901",
        "3E4141497A","7F0808087F","00417F4100","2040413F01","7F08142241","7F40404040",
        "7F020C027F","7F0408107F","3E4141413E","7F09090906","3E4151215E","7F09192946",
        "2649494932","01017F0101","3F4040403F","1F2040201F","7F2018207F","6314081463",
        "0304780403","6151494543","3E5149453E","00427F4000","4261514946","2141454B31",
        "1814127F10","2745454539","3C4A494930","0171090503","3649494936","064949291E",
        "0000000000","0060600000","0040300000","0808080808","2010080402","08083E0808",
        "2313086462","0008142241","4122140800","0036360000","00005F0000","0201510906","0000030100"];
    private static readonly byte[][] Glyphs=Array.ConvertAll(Font,Convert.FromHexString);
    internal void Text(string text,int x,int y,uint ink,int available=1024)
    {
        int count=Math.Min(text.Length,(available+1)/6);
        for(int i=0;i<count;i++)
        {
            char ch=char.ToUpperInvariant(text[i]);
            int index=Alphabet.IndexOf(i==count-1 && count<text.Length?'.':ch=='·'?'.':ch);
            if(index<0)continue;
            var glyph=Glyphs[index];
            for(int col=0;col<5;col++)for(int j=0;j<7;j++)
                if((glyph[col]&(1<<j))!=0)Dot(x+i*6+col,y+j,ink);
        }
    }
    internal void Key(int x,int y,string name,uint fill=Gold)
    {
        int w=6*name.Length+5;
        Rect(x+1,y,w-2,11,fill);Rect(x,y+1,w,9,fill);
        Text(name,x+3,y+2,Deep);
    }
}
