using Triforge.Api;
using Triforge.Editor.Engine;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    // Keep every floor in a single native room. The original front bay and
    // its stair/door coordinates stay put, even if a later edit adds floors.
    internal static HomePassages PartitionHome(RoomShape shape,int kind,int finish,int sample,int floor,int layout,int access)
    {
        int seed=sample*17+finish*7+floor*11+kind*3;
        if(layout<=0)layout=2+Math.Abs((sample*3+finish+floor*2+kind+sample/5)%(kind<2?5:4));
        if(layout==1)return null;
        bool bent=layout is 3 or 5,deep=layout>=4;
        bool locked=access==3 || access<=0 && (seed/5+finish+floor)%3==0;
        var a=shape.Objects[0];
        var doors=new List<HomeThreshold>();
        int keyX,keyY;
        void Kit(string kit,int x,int y)
        {
            foreach(var p in HomeKits[kit].Parts)a.Add(p.At(x,y));
        }
        void Wall(bool across,int at,int start,int end,int gap)
        {
            void Span(int u,int n)
            {
                while(n>=2)
                {
                    int length=Math.Min(n,30)/2;
                    a.Add(RoomObjectBytes.Make(1,across?1:0x61,across?u:at,across?at:u,length/4,length%4));
                    u+=length*2;n-=length*2;
                }
            }
            if(gap<0){Span(start,end-start);return;}
            Span(start,gap-start);Span(gap+4,end-gap-4);
            doors.Add(new(across?gap:at,across?at:gap,across));
        }
        if(kind<2)
        {
            shape.LayoutByte=deep?(byte)28:(byte)16;
            a.RemoveAll(o=>RoomObjectBytes.Family(o)==1 && o.B2==0xc0);
            if(!deep)RoomTemplates.Ceiling(a,0,32,64,32);
            else DungeonArchitecture.Wall(a,new(0,28,32,36));
            // The sales floor opens into a shop's stockroom. In a house the
            // same opening leads to a study or to the sleeping quarters.
            bool retail=kind==1 && floor==0;
            Wall(false,28,8,deep?28:26,16);
            keyX=24;keyY=18;
            if(layout==6)
            {
                // A boarding house has three independent rooms along a
                // carpeted gallery. Search the study to enter the last.
                Wall(false,38,8,20,12);
                Wall(true,20,38,58,-1);
                Wall(false,38,24,40,30);
                Wall(true,40,38,58,-1);
                Wall(false,38,44,58,48);
                foreach(int y in new[]{10,20,30,40})Kit(retail?"Indigo runner":"Jade runner",32,y);
                Kit("Lamp",34,8);Kit("Barrel",33,54);Kit("Lamp",36,54);
                Kit(retail?"Stockroom":"Writing alcove",51,8);Kit("Bookshelf",43,8);
                Kit("Rose rug",44,13);Kit("Lamp",54,17);
                Kit("Hearth",43,24);Kit("Supper for two",51,31);
                Kit("Dresser",52,24);Kit("Indigo rug",44,32);
                Kit("Bedside lamp",51,44);Kit("Washstand",51,52);
                Kit("Jade rug",44,49);Kit("Lamp",44,44);
                keyX=46;keyY=14;
            }
            else
            {
                if(bent)
                {
                    Wall(false,38,8,26,seed%2==0?10:20);
                    Kit("Lamp",34,8);Kit("Barrel",34,23);
                    keyX=34;keyY=14;
                }
                else
                {
                    Kit(retail?"Stockroom":seed%2==0?"Bookshelf":"Iron stove",34,8);
                    Kit(retail?"Dresser":"Writing alcove",34,deep?18:19);
                }
                Kit(retail?"Bottle rack":deep?"Bookshelf":"Bedside lamp",51,8);
                Kit(seed%2==0?"Jade rug":"Indigo rug",44,14);
                if(!deep)
                {
                    Kit(retail?"Stockroom":seed%2==0?"Scullery":"Breakfast booth",51,19);
                    Kit("Lamp",44,8);
                }
                else
                {
                    // Enter on the far side and double back towards the inner
                    // wall. The last threshold guards only a private room.
                    Wall(true,26,32,58,seed%2==0?48:52);
                    Kit("Dresser",44,21);Kit("Lamp",55,31);
                    Kit("Supper for two",34,31);
                    Kit("Indigo rug",43,32);
                    Kit("Bookshelf",51,36);
                    keyX=44;keyY=16;
                    if(bent)
                    {
                        Wall(true,40,32,58,seed%2==0?34:38);
                        Kit("Bedside lamp",50,44);Kit("Writing alcove",34,50);
                        Kit("Rose rug",43,48);Kit("Washstand",51,52);
                        keyX=52;keyY=32;
                    }
                    else
                    {
                        Wall(true,40,32,58,44);
                        Kit("Bedside lamp",34,44);Kit("Dresser",52,45);
                        Kit("Jade rug",43,48);Kit("Reading alcove",51,50);
                    }
                }
            }
        }
        else
        {
            // Leave the processional carpet, lamps, altar and stairs intact.
            // Wall off the outer bays, with a dogleg through the gallery.
            bool court=kind==2;
            if(layout==6)bent=true;
            int end=court?58:26;
            a.RemoveAll(o=>RoomObjectBytes.Id(o)!=0xc0 && (o.X<24 || o.X>=40 || !court && o.X>=37 && o.Y!=8 ||
                RoomObjectBytes.Family(o)==2 && RoomObjectBytes.Id(o)==0x3e));
            void Post(int x,int y)=>a.Add(RoomObjectBytes.Make(1,court?0x39:0x3d,x,y));
            void Bay(int x,int y)
            {
                Kit(court?"Rose rug":"Indigo rug",x,y+4);
                a.Add(RoomObjectBytes.Make(2,court?0x24:0x3e,x+(court?1:0),y));
                Post(x-2,y+6);Post(x+6,y+6);
            }
            int gap=16+seed%2*4;
            if(deep)
            {
                Wall(false,20,8,end,gap);
                Bay(10,9);
                if(court){Wall(true,30,6,20,10);Bay(10,40);}
            }
            else
            {
                Bay(10,10);if(court)Bay(10,41);
            }
            Wall(false,40,8,end,bent?20:gap);
            if(court)
            {
                Bay(49,9);Bay(49,44);
                if(bent || deep)Wall(true,30,44,58,layout==6?48:bent?52:46);
                keyX=bent || deep?46:26;keyY=22;
            }
            else
            {
                if(bent){Wall(false,48,8,26,layout==6?14:10);Post(54,layout==6?9:17);Post(54,21);}
                else Bay(48,9);
                keyX=26;keyY=16;
            }
        }
        return new(doors.ToArray(),access==1,locked?doors.Count-1:-1,keyX,keyY);
    }
}
