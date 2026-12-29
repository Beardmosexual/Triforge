using System;
using System.Collections.Generic;
using Triforge.Modding;

namespace Triforge.Api;

// Optional room-space details. Positions use the native eight-pixel object
// grid. Painting is purely decorative and never changes the collision grid.
internal sealed record RoomRelief(string Motif,int[] Points,bool Warped=false)
{
    public HomePassages Home {get;init;}
    internal static HomePassages Passages(int room)=>ByRoom.TryGetValue(room,out var mark) && mark.Home?.Valid==true?mark.Home:null;
    public CaveMark[] Growth {get;init;}
    private static readonly Dictionary<int,RoomRelief> ByRoom=new();
    private static readonly Dictionary<(string,int,bool),ModImage> Cache=new();
    internal static bool Any=>ByRoom.Count!=0;
    // The room is in the picture: in play, and behind a text, the item menu or a potion (not the maps).
    internal static bool Shown=>Game.Memory.main_module_index==7 && Game.Memory.submodule_index==0 || Behind;
    internal static bool Behind=>Game.Memory.main_module_index==14 && Game.Memory.saved_module_for_menu==7 &&
        Game.Memory.submodule_index is not (3 or 7 or 10);
    internal static void Load(IEnumerable<BookRoom> rooms)
    {
        ByRoom.Clear();
        foreach(var room in rooms)if(room.Relief is {Points:{Length:<=16},Motif:not null} mark &&
            (mark.Home?.Valid==true || mark.Points.Length>0 || mark.Growth is {Length:>0 and <=40}))
            ByRoom[room.Id]=mark;
    }
    internal static void Frame(int room)
    {
        if(!ByRoom.TryGetValue(room,out var mark))return;
        int left=(room&15)*512,top=Game.World.Rooms.WorldY((RoomId)room,0);
        mark.Draw(Game.Memory.frame_counter,(image,x,y)=>Game.Graphics.DrawGameShadow(image,left+x,top+y,2),
            (image,x,y)=>Game.Graphics.DrawWorldStanding(image,0,left+x,top+y,top+y+40));
    }
    internal void Draw(int tick,Action<ModImage,int,int> put,Action<ModImage,int,int> standing=null)
    {
        if(standing==null && Home?.Valid==true)Home.Draw(tick,put);
        if(Growth!=null)CaveArt.Draw(this,tick,put,standing);
        if(Points==null || Points.Length>16 || !Designs.TryGetValue(Motif??"",out var design))return;
        foreach(int point in Points)
        {
            if((uint)point>=64*63 || (point&63)>62)continue;
            int phase=((tick/16)+(point&3))&3;
            var key=(Motif,phase,Warped);
            if(!Cache.TryGetValue(key,out var art))
            {
                var pix=new uint[256];
                int[] palette=[0x211829,0x453346,design.Shadow,design.Body,design.Edge,0xffefb2];
                if(Warped){palette[0]=0x170e24;palette[1]=0x352448;palette[2]=0x634183;palette[4]=0xff83d9;palette[5]=0x9afbe4;}
                int y=0;
                foreach(string row in design.Pixels.Split('/'))
                {
                    for(int x=0;x<row.Length;x++)
                    {
                        int c=row[x]-'0';
                        if(c<0 || c>=palette.Length)continue;
                        if(c==5 && phase!=((x+y)&3))c=4;
                        uint rgb=(uint)palette[c];
                        pix[(y+1)*16+x+1]=(uint)(0xff000000|(rgb&255)<<16|rgb&0xff00|rgb>>16);
                    }
                    y++;
                }
                art=Cache[key]=new ModImage(16,16,pix);
            }
            put(art,(point&63)*8,(point>>6)*8);
        }
    }

    private static readonly Dictionary<string,(int Shadow,int Body,int Edge,string Pixels)> Designs=new()
    {
        ["crystal"]=(0x485399,0x6d95ee,0x8ffdea,"......0....../.....050...../....04530..../....04320..../.0..04320..0./0520043200530/0433043204320/.04324324320./..032232320../..012223210../.01210121110./..000000000.."),
        ["roots"]=(0x395536,0x73a53d,0xbcdf62,"..02222220.../.0343034220../0433022304320/.002323220330/..0222022.00./.043202320.../..032.02330../...02..0020../..032....20../.0430...032../..00.....020./.........0..."),
        ["petal"]=(0x774053,0xd16c94,0xffbee1,"..02222220.../.0343034220../0433022304320/.002323220330/...044002.00./..04344020.../..04554020.../...04400330../....0..04540./........040.."),
        ["bog"]=(0x3b6345,0x77b855,0xe4dc76,"....0330...../...045430..../..04333430.../..00022000.../.....32...0../..00.32..030./.043032.04530/0433302..030./.002232..02../..023322220../...0000000..."),
        ["lava"]=(0xa53426,0xf0651e,0xffbb33,".....0......./....030..0.../....0430030../..0.0432040../.03003432430./.04223433420./.04234554320./.02345554320./..023444320../...0222220.../.11000000011."),
        ["furnace"]=(0x8a3730,0xdb5741,0xff9931,"..00000000.../.0222222220../021111111120./023030303020./024040403020./025040504020./024040403020./021111111120./.0000000000../..11111111..."),
        ["books"]=(0x69402e,0xb76d39,0xeeba65,"00000000000000/04444444444430/02113122131120/02313244234120/02313222234120/02224233224220/03333333333320/01111111111110/02422341341120/02342341343320/02342341242220/04333333333320/00000000000000"),
        ["banner"]=(0x612135,0xb62e48,0xf4b854,"011111111110./034444444430./.0233333320../.0233533320../.0234443320../.0244544320../.0234443320../.0233433320../.0233333320../..02333320.../...023320..../....0220...../.....00......"),
        ["chain"]=(0x4c5260,0x8c98a0,0xd8daae,".000.....000./.0430...0430./.0220...0220./..0430.0430../..0220.0220../...0330330.../..000000000../..044444430../..032252230../..032212230../..033333320../..000000000.."),
        ["shutter"]=(0x59413a,0x8a6551,0xc09a6a,".0000000000../.0322322330../.0322322300../..022323300../.0000433320../.043332200.../.022200230.../...23322320../.0332032320../.03220.230.../.0000..00...."),
        ["stone"]=(0x53566c,0x7f8497,0xb6c2b3,".....00....../....0430...../...043320..../..04322320.../.0432222320../0432200223200/0222222222220/.03333333330./..000000000.."),
        ["storm"]=(0x383778,0x6568bc,0x88dcff,"......04440../.....04540.../....04440..../...04540...../..044444440../.000034440.../....03440..../...03440...../..03440....../..040......../..0.........."),
        ["moon"]=(0x4e438e,0x8d8dce,0xd5e4fa,"....0000...../...05430...../..04430...5../.04430......./.04320.....4./.04320......./.043320....0./.03433200030./..034443320../...0233320.../....00000...."),
        ["eye"]=(0x863174,0xc053aa,0x98ffd5,".....030...../..0..030..0../..030000030../.00334443300./0344400044430/0444502044440/0344400044430/.00334443300./..030000030../..0..030..0../.....030....."),
        ["sun"]=(0xc36829,0xee9d2d,0xffda64,"......4....../..3...4...3../...3.000.3.../....04440..../...0453440.../.43043334034./...0443440.../....04440..../...3.000.3.../..3...4...3../......4......"),
        ["frost"]=(0x3983a8,0x6eb9d3,0xcaefff,"......4....../...4..4..4.../....4.4.4..../.4...434...4./..444454444../.4...434...4./....4.4.4..../...4..4..4.../......4......"),
        ["tide"]=(0x2d608b,0x489ccd,0x8dfbea,".......000.../......04540../.....043320../....043200.../...04320...../..043320...4./.04332333340./.0322222220../..00000000.../..34434434...")
    };
}
