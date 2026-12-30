using Avalonia;
using Triforge.Editor.Engine;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class ShapeWindow
    {
        private void FenCaps(HashSet<PixelPoint> open,HashSet<PixelPoint> taken,Spacing spacing,
            Func<PixelPoint,DecorBook.Mark> mark,int power,HashSet<PixelPoint> roots)
        {
            if(power<=0)return;
            int salt=905+_treePass*29;
            foreach(var p in open.OrderBy(p=>Noise(p.X,p.Y,salt)))
            {
                int x=p.X,y=p.Y;
                if(taken.Contains(p))continue;
                if((Generating || taken.Count>0) && Noise(x,y,salt+1)>=power*(Generating?3:13))continue;
                bool Fit(int w,int h)
                {
                    for(int j=0;j<h;j++)for(int i=0;i<w;i++)
                    {
                        var q=new PixelPoint(x+i,y+j);
                        if(!open.Contains(q) || taken.Contains(q) || mark(q).Rise!=mark(p).Rise)return false;
                    }
                    return true;
                }
                int width=Generating || Species.SelectedIndex==31?
                    (IsYoung(p,salt)?2:Noise(x,y,59)%3==0?3:4):(Noise(x,y,59)%5) switch {0=>2,1=>3,_=>4};
                while(width>1 && !Fit(width,width==4?4:3))width--;
                if(width<2 || width==2 && Generating && YoungAmount==0)continue;
                int h=width==4?4:3;
                int v=Noise(x,y,86)%4;
                int stem=width==2?v%2:1;
                bool FitsFoot(int i)=>spacing.CanPlant(new(x+i,y+h-1),TreeGap);
                if(!FitsFoot(stem) || width==4 && !FitsFoot(2))continue;
                if(roots!=null && !ReserveRoots(open,roots,new(x+stem,y+h-1),width==4?2:1,1))continue;
                var art=Mushroom(width,v);
                string stamp=Guid.NewGuid().ToString("N");
                for(int j=0;j<h;j++)for(int i=0;i<width;i++)
                {
                    var q=new PixelPoint(x+i,y+j);
                    taken.Add(q);
                    var piece=new uint[256];
                    for(int k=0;k<256;k++)piece[k]=art[(j*16+k/16)*width*16+i*16+k%16];
                    if(!piece.Any(c=>c!=0))continue;
                    var m=mark(q);
                    bool trunk=j==h-1 && (i==stem || width==4 && i==2);
                    int tile=trunk?Variant(GroundPixels(m.Tile)??FieldTile(m.Tile),1):m.Tile;
                    int crown=Canopy[q]=Variant(piece);
                    Output[q]=m with {Tile=tile,Foot=y+h,Terrain="wild:tree",Stamp=stamp,Under=m.Tile,Crown=crown,Plant=Cap};
                    if(trunk){spacing.Accept(q,true);spacing.TreeBase(q);}
                }
            }
        }

        private void FenVeins(HashSet<PixelPoint> open,HashSet<PixelPoint> taken,Spacing spacing,
            Func<PixelPoint,DecorBook.Mark> mark,HashSet<PixelPoint> reserved,bool all,int brush,int power,HashSet<PixelPoint> roots)
        {
            if(power<=0)return;
            int salt=816+_seamPass*57;
            bool IsSingle(PixelPoint p)=>!Generating && !_mask.Contains(new(p.X-1,p.Y)) && !_mask.Contains(new(p.X+1,p.Y))
                && !_mask.Contains(new(p.X,p.Y-1)) && !_mask.Contains(new(p.X,p.Y+1));
            if(brush is -1 or 19 or 23)
            {
                var upper=SourceTop;
                foreach(var (p,old) in _known)
                {
                    if(!all && !_mask.Contains(p) || reserved.Contains(p) || old.Ramp || old.Stamp!=null || old.Crossing!=null ||
                        old.Terrain is not ("auto:hill" or "auto:cliff") || old.Surface<=0 ||
                        old.Crown>=0 || old.Plant!=0 || upper[p.Y,p.X]!=old.Detail)continue;
                    if(old.Terrain=="auto:hill" && old.Detail>=0 || roots!=null && Habitat(p)==13)continue;
                    double cluster=Region(p.X/3.8,p.Y/3.8,salt+29);
                    if(!IsSingle(p) && Noise(p.X,p.Y,salt)>=power*(Generating?20+47*cluster:23+57*cluster))continue;
                    var m=mark(p);
                    var floor=GroundPixels(m.Tile)??FieldTile(m.Tile);
                    var chip=Outcrop(p,m,floor,m.Detail<0?null:GroundPixels(m.Detail));
                    int detail=Canopy[p]=Variant(chip);
                    Output[p]=m with {Detail=detail,Plant=Seam};
                }
            }
            foreach(var p in open.OrderBy(p=>IsSingle(p)?-1:Noise(p.X,p.Y,salt+8)))
            {
                if(taken.Contains(p))continue;
                int x=p.X,y=p.Y;
                double patch=Region(x/4.4,y/4.4,salt+12);
                int kind=brush switch {
                    25=>Flint,26=>Bramble,23 or 19=>Seam,
                    _=>Noise(x,y,salt+5)<4800?Seam:Noise(x,y,salt+6)<4000+patch*3000?Flint:Bramble};
                double rate=Generating?(kind==Seam?13+26*patch:22+10*patch):brush==19?12:100;
                if(brush==23)rate=4+64*patch*patch;
                if(!IsSingle(p) && Noise(x,y,salt+2)>=power*rate)continue;
                if(kind!=Seam && (!spacing.CanPlace(p,kind==Flint) ||
                    roots!=null && !ReserveRoots(open,roots,p,1,1)))continue;
                var m=mark(p);
                uint[] art=kind==Seam?Outcrop(p,m,GroundPixels(m.Tile)??FieldTile(m.Tile)):FenProp(kind,Noise(x,y,211)%8);
                int id=Canopy[p]=Variant(art);
                Output[p]=m with {Terrain="wild:plant",Under=m.Tile,Detail=id,Plant=kind};
                taken.Add(p);
                if(kind!=Seam)spacing.Accept(p,kind==Flint);
            }
        }
    }
}
