using Triforge.Api;
using Triforge.Editor.Engine;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    // Room graphics are native objects. The width and height include the entire
    // object, not just its solid foot. Dimensions here are in 8-pixel tiles.
    internal readonly record struct KitProp(int Family,int Id,int X,int Y,int W,int H,int SizeY=0,int SizeX=0)
    {
        internal RoomObject At(int x,int y)=>RoomObjectBytes.Make(Family,Id,x+X,y+Y,SizeX,SizeY);
    }
    internal sealed record HomeKit(string Name,string Group,KitProp[] Parts)
    {
        internal int Width { get; }=Parts.Max(p=>p.X+p.W);
        internal int Height { get; }=Parts.Max(p=>p.Y+p.H);
    }
    internal static readonly string[] HomeStyles=["Local mix","Country cottage","Family lodge","Bookbinder","Tea house","Apothecary","Smithy","Merchant"];
    internal static readonly Dictionary<string,HomeKit> HomeKits=BuildHomeKits();
    private static Dictionary<string,HomeKit> BuildHomeKits()
    {
        var items=new Dictionary<string,HomeKit>();
        void Kit(string group,string name,params KitProp[] pieces)=>items.Add(name,new(name,group,pieces));
        void Piece(string name,int f,int id,int width,int height,int sy=0)=>Kit("Pieces",name,new KitProp(f,id,0,0,width,height,sy));
        Kit("Sets","Sleeping nook",new(2,0x28,0,0,4,5),new(2,0x27,4,3,2,2));
        Kit("Sets","Dining table",new(2,0x23,1,0,4,3),new(2,0x27,0,4,2,2),new(2,0x27,4,4,2,2));
        Kit("Sets","Reading corner",new(3,0x5c,0,0,6,4),new(2,0x27,2,5,2,2));
        Kit("Sets","Shop counter",new(1,0x4f,0,0,6,4,1),new(1,0x4c,0,6,6,3,1),new(3,0x5f,1,5,2,2));
        Kit("Sets","Writing desk",new(2,0x23,0,1,4,3),new(3,0x5e,1,0,2,2),new(2,0x27,1,5,2,2));
        Kit("Sets","Supper for two",new(2,0x23,1,0,4,3),new(3,0x5a,1,0,4,2),new(2,0x27,0,4,2,2),new(2,0x27,4,4,2,2));
        Kit("Sets","Potion bench",new(1,0x4c,0,1,6,3,1),new(3,0x5f,1,0,2,2),new(3,0x5f,3,0,2,2));
        Kit("Sets","Display counter",new(1,0x4c,0,1,6,3,1),new(3,0x5e,2,0,2,2));
        Kit("Sets","Tea counter",new(1,0x4c,0,1,6,3,1),new(3,0x5a,1,1,4,2));
        Kit("Sets","Bedside lamp",new(2,0x28,2,0,4,5),new(2,0x20,0,1,2,2));
        Kit("Sets","Washstand",new(3,0x5b,0,0,3,5),new(2,0x27,4,3,2,2));
        Kit("Sets","Hearth",new(1,0xc5,1,2,4,4),new(3,0x5d,0,0,6,3));
        Kit("Sets","Baker’s bench",new(1,0x4c,0,0,6,3,1),new(3,0x5a,1,0,4,2),new(2,0x27,2,4,2,2));
        // Each arrangement is one editable stamp, including the floor beneath it.
        Kit("Sets","Reading alcove",new(1,0xe2,1,4,4,4),new(3,0x5c,0,0,6,4),
            new(2,0x27,2,5,2,2),new(2,0x20,0,4,2,2));
        Kit("Sets","Four-poster nook",new(1,0xe1,1,3,4,4),new(2,0x28,1,0,4,5),
            new(2,0x20,5,1,2,2),new(2,0x27,5,4,2,2));
        Kit("Sets","Breakfast booth",new(1,0xc7,1,0,4,4),new(2,0x23,1,0,4,3),
            new(3,0x5a,1,0,4,2),new(2,0x27,0,3,2,2),new(2,0x27,4,3,2,2));
        Kit("Sets","Writing alcove",new(1,0x33,1,3,4,4),new(1,0x4c,0,1,6,3,1),
            new(3,0x5e,1,0,2,2),new(2,0x20,4,1,2,2),new(2,0x27,2,5,2,2));
        Kit("Sets","Stockroom",new(2,0x29,0,0,4,4),new(2,0x21,4,1,2,3));
        Kit("Sets","Herbalist shelf",new(1,0x4f,0,0,6,4,1),new(1,0x4c,0,5,6,3,1),
            new(3,0x5f,1,4,2,2),new(3,0x5f,3,4,2,2));
        Kit("Sets","Scullery",new(1,0xc7,1,1,4,4),new(3,0x5b,0,0,3,5),new(2,0x21,4,1,2,3));
        Kit("Sets","Fireside",new(1,0xc5,1,2,4,4),new(3,0x5d,0,0,6,3),
            new(2,0x27,0,5,2,2),new(2,0x27,4,5,2,2));
        Kit("Sets","Tea service",new(1,0x4c,0,1,6,3,1),new(3,0x5a,1,1,4,2),
            new(3,0x5f,4,0,2,2));
        Piece("Bed",2,0x28,4,5);Piece("Table",2,0x23,4,3);Piece("Stool",2,0x27,2,2);
        Piece("Dresser",2,0x29,4,4);Piece("Bookshelf",3,0x5c,6,4);Piece("Lamp",2,0x20,2,2);
        Piece("Counter",1,0x4c,6,3,1);Piece("Bottle rack",1,0x4f,6,4,1);Piece("Water trough",3,0x5b,3,5);
        Piece("Iron stove",3,0x5d,6,3);Piece("Brick stove",3,0x4e,4,3);Piece("Barrel",2,0x21,2,3);
        Piece("Bird cage",3,0x5e,2,2);Piece("Bottles",3,0x5f,2,2);
        Kit("Walls","Portrait",new KitProp(2,0x2a,0,0,4,2));
        Kit("Walls","Twin sconces",new KitProp(1,0x55,0,0,4,2));
        Kit("Walls","Gallery wall",new(1,0x55,0,0,4,2),new(2,0x2a,6,0,4,2));
        // End the patterned field against wooden trim on all four sides.
        // These particular tiles have walking type 0 in the house graphics.
        void Rug(string name,int cloth,bool longRug,bool centre)
        {
            int n=longRug?8:4;
            var pieces=new List<KitProp>{new(1,cloth,1,1,4,4)};
            if(longRug)pieces.Add(new(1,cloth,1,5,4,4));
            pieces.Add(new(1,0x34,0,0,6,1,2));pieces.Add(new(1,0x34,0,n+1,6,1,2));
            pieces.Add(new(1,0x71,0,1,1,n,0,longRug?1:0));pieces.Add(new(1,0x71,5,1,1,n,0,longRug?1:0));
            if(centre)pieces.Add(new(3,0x4f,2,n/2,2,2));
            Kit("Rugs",name,pieces.ToArray());
        }
        Rug("Rose rug",0xe1,false,false);Rug("Indigo rug",0xe2,false,true);Rug("Jade rug",0x33,false,true);
        Rug("Stone inlay",0xc5,false,false);Rug("Kitchen tile",0xc7,false,false);
        Rug("Rose runner",0xe1,true,false);Rug("Indigo runner",0xe2,true,true);Rug("Jade runner",0x33,true,true);
        return items;
    }
}
