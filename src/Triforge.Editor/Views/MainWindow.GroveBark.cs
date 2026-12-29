namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class ShapeWindow
    {
        // Each stroke is laid out on the sprite grid. The guide points mark
        // centre, row and half-width. All branches use one ink and three
        // discrete bark colours, just as on the field tree.
        private static void DrawTimber(uint[] art,int family,int v)
        {
            var tones=family switch {
                1=>(0x585040u,0x989078u,0xd0c8a8u),
                2=>(0x503038u,0x804840u,0xb87860u),
                3=>(0x483820u,0x706038u,0xa88850u),
                4=>(0x484030u,0x706040u,0xa89058u),
                5=>(0x483838u,0x705040u,0xb07850u),
                6=>(0x603828u,0x986038u,0xc09058u),
                7=>(0x584028u,0x886038u,0xb89058u),
                8=>(0x403040u,0x684050u,0x986068u),
                9=>(0x483038u,0x684040u,0xa86048u),
                10=>(0x383040u,0x584858u,0x807068u),
                _=>(0x635231u,0x8c7342u,0xad9463u)};
            uint[] bark=[BarkInk,Gem(tones.Item1),Gem(tones.Item2),Gem(tones.Item3)];
            bool flip=(v&1)!=0;
            int nudge=(v&2)==0?0:2;
            void P(int x,int y,int index)
            {
                if((uint)x<64 && (uint)y<80)art[y*64+(flip?63-x:x)]=bark[index];
            }
            void Line(int x,int y,int length,int index)
            {
                for(int j=0;j<length;j++)P(x+j,y,index);
            }
            void Stroke(params (int x,int y,int r)[] points)
            {
                for(int i=1;i<points.Length;i++)
                {
                    var (ax,ay,ar)=points[i-1];var (bx,by,br)=points[i];
                    for(int y=ay;y<=by;y++)
                    {
                        int q=y-ay,h=by-ay;
                        int centre=ax+((bx-ax)*q+Math.Sign(bx-ax)*h/2)/h;
                        int r=ar+((br-ar)*q+Math.Sign(br-ar)*h/2)/h;
                        int l=centre-r,u=centre+r;
                        int border=r>=6?2:1;
                        Line(l,y,u-l+1,0);
                        int tail=points[^1].y-y;
                        if(tail==0 || r==0)continue;
                        Line(l+border,y,2*(r-border)+1,1);
                        if(tail<2 || r<=1)continue;
                        int lit=flip?centre-r/3:centre-r*2/3;
                        Line(lit,y,Math.Max(1,r),2);
                        if(r>=4 && tail>3 && y>points[0].y+2)
                            Line(flip?centre+r/3:centre-r/2,y,Math.Max(1,r/3),3);
                    }
                }
            }
            // Rounded, bevelled ends and a single dark separation between
            // buttresses keep the feet legible against distant leaves.
            void Heel(int x,int y,int size)
            {
                string[] rows=size switch {
                    0=>["..121..",".12221.","0122210","0121110",".00100."],
                    1=>["...1211...","..122211..",".12333211.","0123322110","0122221110",".01111110.","..000000.."],
                    _=>["....12111....","..112222211..",".12223332211.","0122333322110","0122233222110",".01222221110.",".01122211110.","..011111110..","....00000...."]};
                for(int j=0;j<rows.Length;j++)
                {
                    var row=rows[j];
                    for(int i=0;i<row.Length;i++)
                        if(row[i]!='.')P(x+i-row.Length/2,y+j-rows.Length+1,row[flip?row.Length-1-i:i]-'0');
                }
            }
            // Two irregular, outward-facing toes for the exposed stilt
            // roots and the lower fork on the dry scrub. Keep the gaps clear.
            void Spur(int x,int y,bool right)
            {
                string[] rows=["......1121..",".....12211..","...01222110.","..013221100.",".01221100...","0111000.....","000........."];
                for(int j=0;j<rows.Length;j++)
                    for(int i=0;i<rows[j].Length;i++)
                        if(rows[j][i]!='.')P(x+(right?-1:1)*(i-6),y+j-5,rows[j][i]-'0');
            }
            void Knot(int x,int y)
            {
                string[] tile=["..0000..",".012210.","01233210","02311310","02100120","02100120",".012210.","..1001.."];
                for(int j=0;j<tile.Length;j++)for(int i=0;i<8;i++)
                    if(tile[j][i]!='.')P(x+i,y+j,tile[j][i]-'0');
            }
            void Ring(int x,int y,int size)
            {
                Line(x+1,y-1,size-2,1);Line(x,y,size,0);Line(x+1,y+1,size-2,3);
            }
            void Grain(int x,int y,string steps)
            {
                foreach(char c in steps)
                {
                    x+=c=='/'?-1:c=='\\'?1:0;
                    P(x,y,1);P(x+1,y,0);y++;
                }
            }
            // A stepped pocket of deep bark ties the base together under
            // the spreading roots. No surrounding grass or soil is baked in.
            if(family is not (4 or 10))
            {
                int spread=family switch {1=>18,3=>27,5 or 7=>16,6 or 9=>19,_=>21};
                int low=family switch {1 or 7=>73,3 or 8=>76,_=>74};
                for(int y=59;y<=low;y++)
                {
                    int reach=spread-Math.Max(0,y-66)*2-Math.Max(0,62-y);
                    if(reach<1)continue;
                    Line(32-reach,y,2*reach,0);
                    if(y<low-3 && reach>3)Line(34-reach,y,2*reach-4,1);
                }
            }
            switch(family)
            {
                case 1: // two narrow birch stems and staggered horizontal scars
                    Stroke((29,53,7),(31,59,11),(31,64,15),(32,69,12),(33,72,3));
                    Stroke((21,33,6),(21,48,7),(26,59,7),(24,63,8),(19,67,6),(16,70,3));
                    Stroke((42,34,7),(40,49,7),(36,57,7),(37,63,9),(45,68,6),(47,71,3));
                    Stroke((32,59,6),(32,65,8),(29+nudge,70,6),(28+nudge,75,3));
                    Ring(18,52,6);Ring(24,57,4);Ring(36,51,5);Ring(35,58,6);
                    Ring(39,63,4);Ring(26,63,5);Ring(29,67,4);
                    Heel(17,71,1);Heel(46,71,0);Heel(29+nudge,76,1);
                    break;
                case 2: // spreading cherry with a sideways crook and low knot
                    Stroke((32,53,8),(31,62,14),(32,66,17),(30,70,10),(31,72,3));
                    Stroke((39,37,6),(42,46,8),(34,55,9),(28,60,10),(20,64,8),(14,68,5),(12,70,2));
                    Stroke((19,39,6),(24,51,8),(31,56,8),(32,61,10),(37,65,10),(44,68,7),(49,70,4),(50,72,2));
                    Stroke((32,60,6),(32,65,8),(28,69,7),(24+nudge,74,5),(23+nudge,76,2));
                    Spur(15,70,false);Heel(48,72,1);Heel(24+nudge,77,2);
                    Grain(25,51,@"\\\||///");Knot(30,54);
                    Grain(35,62,@"\\|\\\");break;
                case 3: // fluted, wide oak with a deep knot between buttresses
                    Stroke((30,33,17),(31,52,16),(31,58,19),(31,64,24),(30,67,17),(31,69,5));
                    Stroke((20,49,7),(18,58,7),(11,63,6),(7,67,4),(4,70,1));
                    Stroke((44,47,8),(46,59,8),(51,64,7),(55,70,4),(60,72,1));
                    Stroke((24,52,6),(25,59,7),(21,65,7),(18,72,5),(12,75,1));
                    Stroke((36,51,8),(36,61,8),(41,69,6),(46,74,3),(48,75,1));
                    Stroke((31,57,5),(31,66,7),(29,73,5),(31+nudge,78,1));
                    Spur(10,69,false);Spur(53,71,true);Heel(18,75,1);Heel(44,75,1);Heel(31+nudge,79,2);
                    Grain(17,53,"|/|//");Grain(43,53,@"||\\\\");Knot(27,55);break;
                case 4: // looping stilt roots with daylight under the arches
                case 10:
                    bool mire=family==10;
                    Stroke((29,33,10),(26,49,10),(30,54,12),(33,58,14),(34,62,8),(35,65,2));
                    Stroke((26,46,6),(21,54,6),(12,59,5),(9,66,3),(6,71,2),(3,72,1));
                    Stroke((37,45,6),(39,53,6),(48,57,5),(52,63,4),(52,68,3),(58,72,1));
                    Stroke((30,51,6),(29,58,6),(23,62,5),(21,71,3),(16,76,1));
                    Stroke((36,57,5),(40,62,5),(41,68,4),(mire?34:44,74,2),(mire?32:49,76,1));
                    if(mire)Stroke((30,52,5),(33,61,4),(29,69,2),(32,73,1));
                    Spur(8,71,false);Spur(54,71,true);Heel(18,76,0);Heel(mire?34:46,76,0);
                    Grain(25,50,@"\\||//|//");Knot(32+nudge,51);break;
                case 5: // upright spruce, broken branch and short flared foot
                    Stroke((32,30,6),(32,49,8),(32,60,9),(32,65,14),(32,68,17),(32,70,8),(32,71,2));
                    Stroke((26,55,3),(25,63,5),(20,68,4),(15,71,1));
                    Stroke((38,59,4),(39,64,5),(46,69,3),(49,70,1));
                    Stroke((31,64,5),(30,68,5),(30+nudge,73,3),(30+nudge,75,1));
                    Heel(18,72,0);Heel(46,71,0);Heel(30+nudge,76,1);
                    Grain(30,48,@"|/||||\||");Grain(34,54,@"||\||||\|");Knot(25,56);
                    Line(35,64,2,2);Line(36,65,2,2);break;
                case 6: // windswept fork, split on the lee side
                case 9:
                    bool ash=family==9;
                    Stroke((15,26,4),(19,37,4),(28,44,5),(32,49,6),(29,55,8),(31,62,9),(42,66,6),(50,69,3),(53,70,1));
                    Stroke((47,27,5),(42,38,5),(35,43,6),(29,50,7),(29,56,7),(33,61,8),(29,65,9),(18,68,5),(10,72,1));
                    Stroke((32,58,7),(33,63,10),(30,66,15),(31,69,11),(33,70,6));
                    Stroke((32,57,4),(35,64,7),(33,69,6),(31+nudge,74,2));
                    Spur(16,71,false);Spur(47,69,true);Heel(32+nudge,74,1);
                    Grain(37,39,"/////||////");Grain(24,50,@"||\\|\\\");
                    Grain(37,56,@"||\\|\\");Knot(26,54);
                    if(ash)
                    {
                        Stroke((14,48,1),(15,52,2),(21,57,3),(24,59,1));
                        for(int j=0;j<8;j++)art[(50+j)*64+(flip?30:33)+j/3]=GroveColors[family].Bud;
                    }
                    break;
                case 7: // young meadow tree
                    Stroke((32,48,7),(32,58,9),(32,64,14),(32,69,12),(32,71,3));
                    Stroke((23,37,5),(25,47,7),(32,54,9),(30,62,9),(23,66,6),(17,69,3));
                    Stroke((41,39,6),(38,48,7),(32,55,7),(34,61,8),(40,66,7),(46,70,3));
                    Stroke((31,59,5),(32,65,7),(30,69,6),(28+nudge,73,3));
                    Spur(20,70,false);Heel(45,71,0);Heel(28+nudge,75,1);
                    Grain(32,52,"||//|||");Ring(34,59,4);break;
                case 8: // crooked deadwood, a hollow and two recurved claws
                    Stroke((28,33,12),(33,52,12),(31,57,14),(31,63,16),(30,68,10),(30,70,4));
                    Stroke((20,48,5),(17,56,6),(11,61,5),(12,67,3),(15,72,1));
                    Stroke((42,48,5),(47,55,6),(51,60,5),(49,66,3),(52,71,1));
                    Stroke((23,54,5),(24,61,6),(20,69,4),(22,76,1));
                    Stroke((38,54,6),(37,64,6),(41,70,4),(37,78,1));
                    Spur(12,71,true);Spur(51,70,true);Heel(21,76,0);Heel(39,78,1);
                    Knot(27,55);Grain(35,53,"|//|//");
                    for(int j=0;j<9;j++)Line(27+Math.Abs(j-5)/2,60+j,8-Math.Abs(j-5),0);
                    break;
            }
        }
    }
}
