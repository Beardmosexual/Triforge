using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;
using Triforge.Editor.Controls;

namespace Triforge.Editor;
internal static partial class SelfTest
{
    private static void HomeCraft(MainWindow w,string folder,Action<bool,string> check)
    {
        // The kit may draw onto its own mat. Separate kits, doorway pots,
        // stair landings and the exit mat must never share a square.
        int plans=0;
        for(int n=0;n<72;n++)
        for(int style=1;style<MainWindow.HomeStyles.Length;style++)
        for(int kind=0;kind<=1;kind++)
        for(int level=0;level<3;level++)
        {
            var occupied=new bool[32,32];
            MainWindow.DressHome(null,kind,n%9,n,level,style,(name,x,y)=>{
                var kit=MainWindow.HomeKits[name];
                for(int j=y;j<y+kit.Height;j++)
                for(int i=x;i<x+kit.Width;i++)
                {
                    bool landing=i is >=13 and <19 && (j<11 || j>=21);
                    bool pots=level==0 && j>=24 && i is (11 or 12 or 19 or 20);
                    if(i<6 || i>=26 || j<5 || j>=26 || landing || pots || occupied[i,j])
                        throw new Exception($"Furniture at {i},{j} in {kind}/{style}/{level}/{n} overlaps {name}.");
                    occupied[i,j]=true;
                }
            });
            plans++;
        }
        check(plans>3000,$"{plans} home and shop arrangements keep separate footprints and both landings clear");
        for(int kind=2;kind<=3;kind++)
        for(int level=0;level<3;level++)
        {
            int look=kind==2?0x51:0x12,height=kind==2?64:32;
            var hall=MainWindow.FurnishHome(kind,1,level+3,level,0xe3);
            if(level<2)hall.Objects[0].Insert(0,RoomObjectBytes.Make(2,0x2d,30,7));
            if(level>0)hall.Objects[0].Insert(0,RoomObjectBytes.Make(2,0x2e,30,height-11));
            var render=GameEngine.Room(look,w.PropsModel.Header(look),hall);Pump(render);
            var data=render.Result;
            check(data.ByTheGame && Enumerable.Range(11,height-(level==0?17:22)).All(y=>
                Enumerable.Range(30,4).All(x=>data.Attributes[y*64+x]==0)),$"Walkable ceremonial aisle {kind}/{level}");
        }
        var gallery=new Picture(4*256,2*256);
        var upstairs=new Picture(4*256,2*256);
        var loft=new Picture(4*256,2*256);
        var shopGallery=new Picture(4*256,2*256);
        void Copy(Picture source,Picture target,int position)
        {
            for(int y=0;y<256;y++)
                Array.Copy(source.Bgra,y*source.Width*4,target.Bgra,((position/4*256+y)*target.Width+position%4*256)*4,256*4);
        }
        for(int kind=0;kind<2;kind++)
        for(int style=0;style<MainWindow.HomeStyles.Length;style++)
        for(int level=0;level<3;level++)
        {
            int look=kind==1 && level==0?0x103:0x104;
            var header=w.PropsModel.Header(look);
            var n=13+style*17;
            var shape=MainWindow.FurnishHome(kind,0,n,level,0xe3,style);
            var repeat=MainWindow.FurnishHome(kind,0,n,level,0xe3,style);
            check(shape.SameAs(repeat),$"Repeatable interior {kind}/{style}/{level}");
            if(level<2)shape.Objects[0].Insert(0,RoomObjectBytes.Make(2,0x2d,14,7));
            if(level>0)shape.Objects[0].Insert(0,RoomObjectBytes.Make(2,0x2e,14,21));
            var draw=GameEngine.Room(look,header,shape);Pump(draw);
            var room=draw.Result;
            bool Clear(int x,int y,int width,int height)
            {
                for(int j=0;j<height;j++)for(int i=0;i<width;i++)
                    if(room.Attributes[(y+j)*64+x+i]!=0)return false;
                return true;
            }
            check(room.ByTheGame && Clear(14,11,4,level==0?15:10),$"Full walking aisle {kind}/{style}/{level}");
            if(kind==0 && level>0)Copy(room.Picture,level==1?upstairs:loft,style);
            if(level==0)
            {
                Copy(room.Picture,kind==0?gallery:shopGallery,style);
                if(kind==1)check(Clear(6,16,20,6),"Shop display and customer lanes "+style);
            }
        }
        using var floor2=Bitmaps.From(upstairs);SavePng(floor2,Path.Combine(folder,"upstairs.png"));
        using var floor3=Bitmaps.From(loft);SavePng(floor3,Path.Combine(folder,"lofts.png"));
        using var image=Bitmaps.From(gallery);SavePng(image,Path.Combine(folder,"homes.png"));
        using var shops=Bitmaps.From(shopGallery);SavePng(shops,Path.Combine(folder,"shops.png"));
        for(int j=1;j<=5;j++)
        {
            var shape=MainWindow.FurnishHome(0,0,1,0,0xe3,1,j);
            var draw=GameEngine.Room(0x104,w.PropsModel.Header(0x104),shape);Pump(draw);
            check(draw.Result.ByTheGame && (shape.FloorByte&240)==0xe0 && draw.Result.Attributes[19*64+15]==0,"Walkable floor override "+j);
        }
    }
}
