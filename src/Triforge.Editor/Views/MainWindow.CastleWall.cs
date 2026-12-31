namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class ShapeWindow
    {
        // A compact wall is a continuous contour over the cell grid. Sample
        // the original castle's cream stone and face tiles to retain its palette.
        // Connectivity is in project metadata, not baked into a fixed picture.
        private uint[] SmartCastleWall(int kind,Func<int,int,PartCell> at)
        {
            bool Has(int x,int y)=>x==0 && y==0 || at(x,y).Kind==kind;
            bool Inside(int x,int y)
            {
                int tx=x<0?-1:x>=16?1:0,ty=y<0?-1:y>=16?1:0;
                if(!Has(tx,ty))return false;
                x-=tx*16;y-=ty*16;
                int side=x<2?-1:x>=14?1:0,vertical=y<2?-1:y>=14?1:0;
                if(side==0 && vertical==0)return true;
                if(vertical==0)return Has(tx+side,ty);
                if(side==0)return Has(tx,ty+vertical);
                return Has(tx+side,ty)&&Has(tx,ty+vertical)&&Has(tx+side,ty+vertical);
            }
            int Edge(int x,int y,int dx,int dy,int limit)
            {
                for(int i=1;i<=limit;i++)if(!Inside(x+dx*i,y+dy*i))return i;
                return limit+1;
            }
            uint[] cap=_masonry[(27,1111)],face=_masonry[(27,1116)],roof=_masonry[(27,1135)];
            uint Frequent(uint[] pixels,int from,int to)=>pixels.Skip(from).Take(to-from)
                .Where(c=>c>>24>=128).GroupBy(c=>c).OrderByDescending(g=>g.Count()).FirstOrDefault()?.Key??Gem(0xa09878);
            uint cream=Frequent(cap,0,128),stone=Frequent(face,32,240),slate=Frequent(roof,0,256);
            uint outline=Shade(stone,54),rim=Shade(cream,118),trim=Shade(cream,79),shadow=Shade(stone,82);
            var result=new uint[256];
            for(int y=0;y<16;y++)for(int x=0;x<16;x++)
            {
                if(!Inside(x,y))continue;
                int down=Edge(x,y,0,1,5),up=Edge(x,y,0,-1,4),left=Edge(x,y,-1,0,4),right=Edge(x,y,1,0,4);
                uint color;
                if(down==1||up==1||left==1||right==1)color=outline;
                else if(down<=5)
                {
                    color=down==5?rim:down==4?trim:down==2?shadow:stone;
                    // A repeating original masonry face. Keep the bottom
                    // edge unbroken when a vertical stroke continues south.
                    if(down==3 && x%8==0)color=shadow;
                }
                else if(up==2||left==2)color=stone;
                else if(right==2)color=shadow;
                else if(up==3||left==3||right==3)color=rim;
                else
                {
                    color=slate;
                    if((x+y)%8==0)color=Shade(color,95);
                }
                result[y*16+x]=color;
            }
            return result;
        }
    }
}
