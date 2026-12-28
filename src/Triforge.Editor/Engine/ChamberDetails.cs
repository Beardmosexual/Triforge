using Triforge.Api;
using T=Triforge.Api.TrialKind;
using Level=Triforge.Editor.Views.MainWindow.DungeonWindow.Level;
using Chamber=Triforge.Editor.Engine.DungeonDraft.Chamber;
using static Triforge.Editor.Engine.RoomObjectBytes;

namespace Triforge.Editor.Engine;

// Run once after the compact room builder, quest items, stairs and trial layouts.
// Everything placed here is an ordinary editable room object, including the floor borders.
internal static class ChamberDetails
{
    internal static void Furnish(Level floor,DungeonDraft.Settings settings,Sanctum theme,bool preserveStart=false)
    {
        if(settings.Decor<12)return;
        foreach(var (cell,room) in floor.Rooms)
        {
            bool entrance=cell==floor.Draft.Start;
            if(entrance && preserveStart)continue;
            var seed=unchecked(settings.Seed*31337+floor.Draft.Variation*521+floor.Number*1471+floor.Chapter*11+cell*1327);
            var plan=new Plan(room,settings.Decor,seed,theme?.Motif);
            plan.Walls();
            // Item gates, tool stances and authored puzzle pieces own their floors.
            if(room.Passage!=null || room.Vault!=null || room.Ward!=null || room.ToolChest!=null ||
                room.Combination.Length>0 || floor.Quest?.Runes.ContainsKey(cell)==true)continue;
            if(room.Trial is {} trial){plan.Trial(trial.Kind,floor.Draft.Sides(cell));continue;}
            if(floor.Boss==cell)continue;
            plan.Interior(entrance,floor.Draft.Role(cell)==DungeonDraft.Purpose.Rest,floor.Draft.Sides(cell));
        }
    }

    private enum Setting { Altar, Watch, Benches, Votive, Stores, Lamps, Cabinet, Idol }
    private sealed class Plan
    {
        private readonly bool[,] taken=new bool[64,64],wall=new bool[64,64];
        private readonly List<(int x,int y,int w,int h)> approaches=new();
        private readonly Chamber room;
        private readonly List<RoomObject> parts;
        private readonly int detail,pack;
        private readonly Random rng;
        private readonly string motif;
        private int pots,area;
        private int left=58,right=6,top=58,bottom=8;
        private static int Code(RoomObject o)=>Family(o)*256+Id(o);

        internal Plan(Chamber r,int detail,int seed,string motif)
        {
            room=r;parts=r.Shape.Objects[0];pack=r.Header[2];this.detail=detail;
            this.motif=motif;rng=new(seed);
            // Layout 7 supplies implicit walls in the normal full-sized rooms.
            // A compact box supplies its own wall coordinates instead.
            if(!parts.Any(o=>Code(o)==0x200 && parts.Any(k=>Code(k)==0x202 && k.Y==o.Y && k.X>o.X)))
                for(int x=6;x<58;x++)wall[x,4]=true;
            // The two cold/damp packs use the normal red carpet slots for a
            // cutout texture. Substitute matching walkable flagstones under
            // the original borders without changing the footprint.
            if(pack is 11 or 12)
                for(int i=0;i<parts.Count;i++)
                    if(Code(parts[i])==0x133 && Size(parts[i])==1)
                        parts[i]=Make(1,0xe1,parts[i].X,parts[i].Y,1,0);
            foreach(var o in r.Shape.Objects.SelectMany(layer=>layer))
            {
                int code=Code(o),x=o.X,y=o.Y,n=Size(o);
                if(code==0x101)
                    for(int i=x;i<Math.Min(64,x+2*n);i++)wall[i,y]=true;
                if(IsChest(o)){Reserve(x,y,IsBigChest(o)?4:2,IsBigChest(o)?4:2);approaches.Add((x-2,y-2,8,9));continue;}
                if(IsPot(o))pots++;
                if(code is 0x22d or 0x22e){Reserve(36,9,16,21);continue;}
                (int w,int h)=code switch
                {
                    0x1c0=>((SizeX(o)+1)*4,(SizeY(o)+1)*4),
                    0x101 or 0x102=>(n*2,4),0x161 or 0x162=>(4,n*2),
                    0x1e1=>((SizeX(o)+1)*4,(SizeY(o)+1)*4),
                    0x133=>((n+1)*4,4),0x134=>(n+4,1),0x171=>(1,n+4),
                    0x138 or 0x139 or 0x13d=>(2,4),0x32f=>(2,2),
                    _=>(4,4)
                };
                Reserve(x,y,w,h);
                if(y<8 && (code==0x1c0 || code is >=0x200 and <=0x207))
                    for(int i=x;i<Math.Min(64,x+w);i++)wall[i,4]=false;
            }
            foreach(var g in r.Guards)approaches.Add((g.X*2-3,g.Y*2-3,8,8));
            foreach(var pos in r.Shape.Blocks.Concat(r.Shape.Torches))
                Reserve((pos/2)%64,(pos/128)%64,2,2);
            for(int y=8;y<58;y++)for(int x=6;x<58;x++)
                if(!taken[x,y])
                {
                    area++;left=Math.Min(x,left);right=Math.Max(x+1,right);
                    top=Math.Min(y,top);bottom=Math.Max(y+1,bottom);
                }
        }
        private static int Size(RoomObject o)=>SizeX(o)*4+SizeY(o);
        private void Reserve(int x,int y,int w,int h)
        {
            for(int i=Math.Max(x,0);i<Math.Min(64,x+w);i++)
            for(int j=Math.Max(y,0);j<Math.Min(64,y+h);j++)taken[i,j]=true;
        }
        private bool Free(int x,int y,int w,int h)
        {
            if(x<6 || y<8 || x+w>58 || y+h>58)return false;
            for(int i=x;i<x+w;i++)for(int j=y;j<y+h;j++)if(taken[i,j])return false;
            return true;
        }
        private void Add(int code,int x,int y,int n=0)=>parts.Add(Make(code>>8,code&255,x,y,n>>2,n&3));

        internal void Walls()
        {
            // Use continuous north-facing stretches, never a corner, blocked
            // wall, door jamb or the relief applied on the themed upper wall.
            int remaining=detail>=80?6:detail>=38?4:2;
            for(int y=4;y<=52 && remaining>0;y++)
            for(int x=6;x<=54 && remaining>0;x++)
            {
                if(!wall[x,y])continue;
                int a=x;
                while(x<58 && wall[x,y])x++;
                int b=x;
                if(b-a<6)continue;
                bool CanHang(int u)
                {
                    if(y==4 && u<37 && u+4>27)return false;
                    if(room.Relief?.Points.Any(p=>p/64>=y && p/64<y+4 && p%64<u+4 && p%64+2>u)==true)return false;
                    for(int i=u;i<u+4;i++)if(taken[i,y+4])return false;
                    return true;
                }
                int pad=Math.Clamp((b-a)/6,1,7);
                int[] anchors=b-a<16?[(a+b-4)/2]:[a+pad,b-pad-4];
                foreach(int u in anchors)
                    if(remaining>0 && CanHang(u))
                    {
                        bool curtain=pack==0 && detail>=50 && (motif=="banner" || room.Loot.Any());
                        if(curtain)Add(0x136,u,y);
                        else Add(0x155,u,y+1);
                        remaining--;
                    }
                if(detail>=55 && remaining>0 && b-a>=22 && pack is 0 or 5 or 9 or 11 &&
                    CanHang((a+b-4)/2))
                {
                    Add(0x13a,(a+b-4)/2,y);remaining--;
                }
            }
        }
        internal void Trial(T kind,int[] sides)
        {
            if(detail<30)return;
            // Keep puzzle surfaces, enemy waves, doors and the central encounter
            // untouched. Flat corner patterns mark the edge of the combat area.
            if(kind is T.Merchant or T.Prisoner or T.Hoard or T.Reward)
            {
                approaches.Add((24,18,16,22));
                foreach(int dx in new[]{-1,1})
                {
                    int x=dx<0?20:44;
                    var furnishing=kind switch
                    {
                        T.Merchant=>Setting.Cabinet,T.Prisoner=>Setting.Watch,_=>Setting.Votive
                    };
                    if(!Place(furnishing,x,19,dx,-1))Place(Setting.Lamps,x,19,dx,-1);
                    if(detail>=50)Place(kind==T.Merchant?Setting.Stores:Setting.Cabinet,x,43,dx,1);
                }
                if(kind==T.Prisoner)Panel(32,36,4);
                if(detail>=50 && sides.Contains(1))Threshold(1);
                return;
            }
            bool arena=kind is T.Boss or T.Champion or T.Waves;
            // Interrupt each side halfway for the doorway. Shorter segments
            // still fit even when a new corner pier interrupts the frame.
            // A raised stone dance floor below the rotating flame, stepping
            // stones at the cardinal approaches to a pit, and a long inset
            // lip along each bank give the hazards different silhouettes.
            bool banks=kind is T.Ice or T.Water or T.Spikes or T.SpikePit;
            if(kind==T.Fire && Free(24,24,16,16))Add(0x1e1,24,24,15);
            if(kind is T.Drop or T.Beam)
                foreach(var (x,y) in new[]{(30,22),(30,38),(22,30),(38,30)})
                    if(Free(x,y,4,4))Add(0x1e0,x,y);
            if(banks)
                foreach(int y in new[]{22,40})
                    if(Free(20,y,24,2))Add(0x149,20,y,5);
            int a=arena?18:kind==T.Drop?22:20,b=64-a;
            foreach(int x in new[]{a,b-2})foreach(int y in new[]{a,b-2})
            {
                if(!Free(x,y,2,2))continue;
                Add(0x34f,x,y);
                int h=x==a?x+2:x-6,v=y==a?y+2:y-6;
                if(kind is not (T.Drop or T.Beam) && Free(h,y,6,2))Add(0x134,h,y==a?y:y+1,2);
                if(!banks && kind!=T.Runes && Free(x,v,2,6))Add(0x171,x==a?x:x+1,v,2);
            }
            if(detail<50)return;
            foreach(int dx in new[]{-1,1})foreach(int dy in new[]{-1,1})
            {
                int u=dx<0?14:50,v=dy<0?16:48;
                if(arena)
                {
                    // Four ranks of paving between the existing sentries. These
                    // native inlays carry no combat, obstruction or trigger flags.
                    int x=dx<0?8:52,y=dy<0?14:42;
                    if(Free(x-1,y-1,6,10))
                    {
                        Add(0x1e1,x,y,1);
                        Add(0x134,x,y-1);Add(0x134,x,y+8);
                        Add(0x34f,x+1,y+3);
                    }
                    if(kind==T.Boss)Panel(dx<0?24:39,dy<0?12:52,4);
                }
                else if(kind!=T.Dark)
                {
                    // Stay wholly outside the rotating flame, pit and rune extents.
                    int x=dx<0?17:44,y=dy<0?14:46;
                    if(Free(x-2,y-2,6,8) && !approaches.Any(t=>x<t.x+t.w && x+2>t.x && y<t.y+t.h && y+4>t.y))
                    {
                        Add(kind is T.Fire or T.Beam?0x13d:0x138,x,y);
                        Reserve(x,y,2,4);
                    }
                    else if(kind!=T.Runes)Panel(u,v,4);
                }
            }
        }
        internal void Interior(bool entrance,bool quiet,int[] sides)
        {
            if(detail<25 || area<100)return;
            bool treasure=room.Loot.Any(),guards=room.Guards.Count>0;
            bool pews=pack is 0 or 5 or 8 or 9;
            Setting head=treasure?Setting.Votive:guards?Setting.Watch:entrance?Setting.Altar:
                quiet && pews?Setting.Benches:motif switch
                {
                    "chain" or "banner" or "storm"=>Setting.Watch,
                    "books" or "shutter"=>Setting.Cabinet,
                    "petal" or "roots" when pews=>Setting.Benches,
                    "tide" or "bog"=>Setting.Stores,
                    "sun" or "eye" or "moon"=>Setting.Altar,
                    "frost" or "lava"=>Setting.Lamps,
                    _=>rng.Next(3) switch {0=>Setting.Altar,1=>Setting.Watch,_=>Setting.Lamps}
                };
            Setting foot=pews && (entrance || quiet || head==Setting.Altar)?Setting.Benches:
                guards?Setting.Stores:treasure?Setting.Watch:head==Setting.Cabinet?Setting.Lamps:Setting.Cabinet;
            // Leave a player-width walk around each group, with a straight,
            // four-tile-wide processional aisle between opposing entrances.
            int cx=(left+right)/2,cy=(top+bottom)/2;
            int spanX=(right-left)/4,spanY=(bottom-top)/4;
            int capacity=Math.Clamp((area*detail+21000)/32000,1,4);
            int sign=rng.Next(2)==0?-1:1;
            foreach(var (dx,dy) in new[]{(sign,-1),(-sign,-1),(-sign,1),(sign,1)})
            {
                if(capacity==0)break;
                var type=dy<0?head:foot;
                int x=cx+dx*spanX,y=cy+dy*spanY;
                var smaller=type is Setting.Votive or Setting.Altar?Setting.Idol:Setting.Cabinet;
                if(Place(type,x,y,dx,dy) || type!=smaller && Place(smaller,x,y,dx,dy) ||
                    Place(Setting.Lamps,x,y,dx,dy))capacity--;
            }
            // Flat stonework can safely define the crossing in a room with
            // little space for furniture. Never overwrite the existing runner.
            if(detail>=40)
            {
                int size=detail>=55 && area>=650?8:4;
                bool center=Panel(32,32,size) || Panel(cx,cy,size) || Panel(32,32,4);
                if(!center && detail>=55)
                    foreach(int y in new[]{cy-spanY,cy+spanY})Panel(cx,y,4);
                // A threshold is a short, inset length of paving. Stop before
                // the next furnishing instead of painting through a pier.
                if(detail>=48)foreach(int side in sides)Threshold(side);
            }
        }
        private void Threshold(int side)
        {
            int count=0,limit=detail>=80?4:rng.Next(2,4);
            for(int step=0;step<limit;step++)
            {
                int x=side switch {2=>8+4*step,3=>52-4*step,_=>30};
                int y=side switch {0=>10+4*step,1=>52-4*step,_=>30};
                if(!Free(x-1,y-1,6,6))break;
                count++;
            }
            if(count==0)return;
            int w=side<2?4:count*4,h=side<2?count*4:4;
            int u=side switch {2=>8,3=>56-w,_=>30},v=side switch {0=>10,1=>56-h,_=>30};
            Add(0x1e0,u,v,(w/4-1)*4+h/4-1);
            if(side<2){Add(0x171,u-1,v,h-4);Add(0x171,u+4,v,h-4);}
            else {Add(0x134,u,v-1,w-4);Add(0x134,u,v+4,w-4);}
            Add(0x34f,side==2?u+w-3:u+1,side==0?v+h-3:v+1);
            Reserve(u-1,v-1,w+2,h+2);
        }
        private bool Place(Setting kind,int targetX,int targetY,int dx,int dy)
        {
            if(kind==Setting.Stores && pots>6)kind=Setting.Watch;
            // Several packs map the hanging shelf to open pipe or void art.
            if(kind==Setting.Cabinet && pack is not (0 or 2 or 5 or 9 or 10 or 11 or 14))kind=Setting.Idol;
            (int w,int h)=kind switch
            {
                Setting.Altar or Setting.Votive=>(10,6),
                Setting.Benches=>(6,detail>=55?8:4),
                Setting.Watch=>(8,4),Setting.Stores or Setting.Cabinet=>(6,4),_=>(4,4)
            };
            int x=-1,y=-1,best=int.MaxValue;
            for(int j=top+2;j<=bottom-h-2;j+=2)
            for(int i=left+2;i<=right-w-2;i+=2)
            {
                if(dx<0?i+w>28:i<36)continue;
                if(dy<0?j+h>28:j<36)continue;
                int distance=Math.Abs(i+w/2-targetX)+Math.Abs(j+h/2-targetY);
                if(distance>=best || !Free(i-2,j-2,w+4,h+4))continue;
                if(approaches.Any(a=>i<a.x+a.w && j<a.y+a.h && i+w>a.x && j+h>a.y))continue;
                (x,y,best)=(i,j,distance);
            }
            if(x<0)return false;
            Reserve(x,y,w,h);
            if(detail>=45 && kind is not (Setting.Lamps or Setting.Idol))
            {
                // An inset stone plinth ties the group to its surroundings.
                // The actual native pieces go down last, so they own collision.
                int width=w>=8?8:4,height=h>=6?8:4,u=x+(w-width)/2,v=y+(h-height)/2;
                Add(kind==Setting.Benches?0x1e1:0x1e0,u,v,(width/4-1)*4+height/4-1);
                Add(0x134,u,v+height,width-4);Reserve(u,v,width,height+1);
            }
            switch(kind)
            {
                case Setting.Altar:
                case Setting.Votive:
                    Add(0x224,x+3,y);
                    int side=kind==Setting.Altar?0x138:0x13d;
                    Add(side,x,y+1);Add(side,x+8,y+1);
                    if(detail>=55)Add(0x122,x+3,y+5);
                    break;
                case Setting.Watch:
                    Add(0x138,x,y+1);Add(0x138,x+6,y+1);
                    Add(0x122,x+2,y+2);
                    break;
                case Setting.Benches:
                    Add(0x23e,x,y);
                    if(h==8)Add(0x23e,x,y+5);
                    break;
                case Setting.Idol:
                    Add(0x224,x,y);
                    if(detail>=45)
                    {
                        Add(0x134,x-1,y+4,2);
                        Reserve(x-1,y+4,6,1);
                    }
                    break;
                case Setting.Cabinet:
                    Add(0x14d,x,y,1);
                    break;
                case Setting.Stores:
                    Add(0x13d,x+2,y);Add(0x32f,x,y+2);Add(0x32f,x+4,y+2);pots+=2;
                    break;
                default:
                    Add(0x13d,x+1,y);
                    break;
            }
            return true;
        }
        private bool Panel(int cx,int cy,int size)
        {
            int x=cx-size/2,y=cy-size/2;
            if(!Free(x-1,y-1,size+2,size+2))return false;
            int tile=motif is "tide" or "moon" or "frost" or "bog"?0x1e2:0x1e1;
            Add(tile,x,y,size==8?5:0);
            Add(0x134,x-1,y-1,size-2);Add(0x134,x-1,y+size,size-2);
            Add(0x171,x-1,y,size-4);Add(0x171,x+size,y,size-4);
            if(size==8 && detail>=55)
                Add(motif is "sun" or "lava" or "eye"?0x1e2:0x1e0,cx-2,cy-2);
            Add(0x34f,cx-1,cy-1);
            if(size==8 && detail>=55 && rng.Next(3)!=0)
                foreach(int i in new[]{x,x+6})foreach(int j in new[]{y,y+6})Add(0x34f,i,j);
            Reserve(x-1,y-1,size+2,size+2);
            return true;
        }
    }
}
