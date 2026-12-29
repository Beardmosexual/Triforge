using Avalonia;
using Triforge.Editor.Engine;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class ShapeWindow
    {
        // Keep the same pixel pitch and colours as the large trees. Young
        // crowns sample their parent's light bands, with full-pixel outlines,
        // sprigs and newly drawn stems. Only the centre bottom tile is solid.
        internal uint[] Sapling(int family,int variant)
        {
            if(ClassicDark && family>=8)return ClassicTree(48,48);
            var key=(family,2,variant);
            if(_groveImages.TryGetValue(key,out var cached))return cached;
            var parent=RegionalTree(family,variant,crownOnly:true);
            var ink=GroveColors[family];
            var art=new uint[48*48];
            var bark=family switch {
                1=>(0x585040u,0x989078u,0xd0c8a8u),2=>(0x503038u,0x804840u,0xb87860u),
                4=>(0x484030u,0x706040u,0xa89058u),5=>(0x483838u,0x705040u,0xb07850u),
                6=>(0x603828u,0x986038u,0xc09058u),8=>(0x403040u,0x684050u,0x986068u),
                9=>(0x483038u,0x684040u,0xa86048u),10=>(0x383040u,0x584858u,0x807068u),
                _=>(0x605030u,0x887040u,0xb09060u)};
            uint[] wood=[BarkInk,Gem(bark.Item1),Gem(bark.Item2),Gem(bark.Item3)];
            bool mirror=(variant&1)!=0;
            void Put(int x,int y,int tone)
            {
                if((uint)x<48 && (uint)y<48)art[y*48+(mirror?47-x:x)]=wood[tone];
            }
            void Stem(int x,int y,params string[] rows)
            {
                foreach(var row in rows)
                {
                    for(int i=0;i<row.Length;i++)
                        if(row[i]!='.')Put(x+i,y,row[i]-'0');
                    y++;
                }
            }
            bool twisted=family is 2 or 6 or 9;
            bool wet=family is 4 or 10;
            if(twisted)
                Stem(14,22,
                    "001100.........0110","0122100.......01210",".012210......013210",
                    "..012210....013210.","...012210..013210..","....012210013210...",
                    ".....0122133210....","......01123210.....",".......013210......",
                    "......0132210......","......032110.......",".....0132110.......",
                    ".....01232110......","......01232110.....",".......0123210.....",
                    ".......01322210....","......0121212210...",".....012210121210..",
                    "...013221001232110.","..01221100123122110",".011100..0121001110",
                    "000......0110..0000",".........000.......");
            else if(family==1)
                Stem(16,24,
                    ".0110.....00110.",".01310....01310.","..0310...013210.",
                    "..01310..01320..","...02310013210..","...0132023210...",
                    "....011023210...","....013232110...","....01332010....",
                    ".....0133210....",".....0002110....",".....0133210....",
                    ".....0133210....",".....0130100....",".....0133210....",
                    "....013212210...","...01321012110..","..012210.012210.",
                    ".01110...010.010","000......00...00");
            else if(wet)
                Stem(10,26,
                    "........0123211100.........","........0122221110.........",
                    "........0132221110.........","........0132122210.........",
                    ".......013211321110........",".......013212321210........",
                    "......01321013211210.......",".....0132101321112110......",
                    "....013210012221012110.....","...013210.0132210012210....",
                    "..013210..0132110.012210...","..01210..013201210.012210..",
                    ".01210..01320.01210.01210..",".01210..01210..0120..01210.",
                    ".0210..01210...01210..01210","01210..01210....01210..0110",
                    "0110..01210.....01110...000","000..01210.......0110......",
                    ".....0000.........000......");
            else if(family==7)
                Stem(15,25,
                    "..0110....0110..","..01210..01210..","...0121001210...",
                    "....013113210...",".....0123210....",".....0132110....",
                    ".....0132110....",".....0121010....",".....0121210....",
                    ".....0132210....",".....0123210....","....013211210...",
                    "...01321012110..","..013210012210..",".012210.0121210.",
                    "011100..02100110","000.....010..000","........00......");
            else
            {
                Stem(13,26,
                    "......011111110.......","......012222110.......",
                    "......013212110.......","......013212110.......",
                    "......013202110.......","......013212110.......",
                    "......013211210.......","......013211210.......",
                    "......012221210.......",".....01212112110......",
                    "....013212112110......","...01321012212110.....",
                    "..01321001332122110...","..012110012210122210..",
                    ".012210.013210.011210.","011100..012210...01110",
                    "000......01210.....000",".........0110.........",
                    "..........00..........");
                if(family is 3 or 5 or 8)
                    Stem(21,32,".0000.","012210","021010","021010","012110",".0000.");
                if(family==8)Stem(16,37,"..010",".0120","01210","0120.",".0110","..010");
            }
            // A budding root with a lit ridge, still on the native pixel grid.
            if(!wet)
            {
                if(family==1)Stem(21,39,".1211.","012210","013210","012110",".0110.","..00..");
                else if(twisted)Stem(21,39,"..1211.","0122210","0133210","0122110",".01110.","..000..");
                else Stem(20,39,"..12211.","01233210","01222110",".011110.","..0000..");
            }
            int w=family switch {1=>36,3=>42,4 or 10=>38,5=>36,6 or 9=>41,7=>36,_=>39};
            int top=family switch {5=>1,1=>2,6 or 9=>6,7=>6,_=>2};
            int low=family switch {1=>32,2=>32,3=>34,4 or 10=>35,5=>31,6 or 9=>28,7=>32,_=>34};
            int last=family switch {1=>51,2=>52,7=>50,3=>55,4 or 10=>55,5=>54,6=>45,9=>41,8=>54,_=>56};
            int first=family is 6 or 9?7:family==7?7:family==2?4:0;
            if((variant&2)!=0){top+=4;w-=3;}
            if(family==3)low=31;
            var crown=new uint[48*48];
            for(int y=top;y<low;y++)for(int x=0;x<w;x++)
            {
                int sx=(x*64+32)/w,sy=first+((y-top)*(last-first)+(low-top)/2)/(low-top);
                uint c=parent[sy*64+sx];
                if(c==0)continue;
                // Light touches from the full-size crown become tiny flecks
                // after sampling. Redraw those details below at native scale.
                if(c==ink.Bud || c==ink.Light)c=ink.Leaf;
                crown[y*48+(48-w)/2+x]=c;
            }
            // The border is one unbroken pixel, even around the thin forks.
            for(int y=1;y<39;y++)for(int x=1;x<47;x++)
            {
                int k=y*48+x;
                if(crown[k]!=0)art[k]=crown[k];
                else if(crown[k-1]!=0 || crown[k+1]!=0 || crown[k-48]!=0 || crown[k+48]!=0)
                    art[k]=BarkInk;
            }
            int count=family switch {2=>2,1 or 7 or 9=>1,_=>0};
            for(int n=0;n<count;n++)
            {
                int x=(n==0?16:n==1?30:22)+variant-1;
                int y=top+(n==0?11:n==1?14:7)+(variant%2)*2;
                if(family==5){x=n==0?23:33;y=n==0?12:24;}
                Sprig(family,variant+n,(i,j,c)=>{
                    int k=(y+j)*48+x+i;
                    if(crown[k]!=0 && crown[k]!=BarkInk)art[k]=family==1?Tint(ink.Leaf,c,40):c;
                });
            }
            if(family==3 && variant==2)Sprig(3,variant,(i,j,c)=>art[(36+j)*48+19+i]=c);
            if(family==9)Stem(20,34,".01210","012310","012110",".0000.");
            if(family==6)Stem(19,32,"010...","0210..",".02110","..0000");
            return _groveImages[key]=art;
        }
    }
}
