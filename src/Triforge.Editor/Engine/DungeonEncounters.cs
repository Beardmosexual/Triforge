using Triforge.Api;

namespace Triforge.Editor.Engine;

// Encounter recipes are authored spaces, not independent random prop scatter.
// All geometry uses the native room object list, with a safe central cross,
// chest approach, and matching entrances. No runtime script or external art.
internal sealed partial class DungeonDraft
{
    internal static readonly string[] EncounterNames=["Themed mix","Fenced chasm","Roller gauntlet","Pillar slalom","Spike court","Split causeway","Guard barricade"];
    private static byte[] ThemeEnemies(string theme)
    {
        string t=(theme??"").ToLowerInvariant();
        SpriteId[] types=t switch
        {
            _ when t.Contains("turtle")||t.Contains("lava")||t.Contains("fire")||t.Contains("furnace")=>[SpriteId.Kodongo,SpriteId.Terrorpin,SpriteId.ChainChomp,SpriteId.Pokey,SpriteId.MiniHelmasaur,SpriteId.Wizzrobe],
            _ when t.Contains("ice")||t.Contains("frost")||t.Contains("moon")=>[SpriteId.Pengator,SpriteId.BlueBari,SpriteId.RedBari,SpriteId.Stalfos,SpriteId.Freezor],
            _ when t.Contains("swamp")||t.Contains("water")||t.Contains("tide")||t.Contains("bog")=>[SpriteId.BlueBari,SpriteId.RedBari,SpriteId.Sluggula,SpriteId.Popo,SpriteId.Wizzrobe],
            _ when t.Contains("skull")||t.Contains("eye")||t.Contains("dark")||t.Contains("grave")=>[SpriteId.Gibdo,SpriteId.Stalfos,SpriteId.GreenStalfos,SpriteId.Poe,SpriteId.Wizzrobe],
            _ when t.Contains("castle")||t.Contains("chain")||t.Contains("banner")||t.Contains("fortress")=>[SpriteId.BlueSwordSoldier,SpriteId.GreenSwordSoldier,SpriteId.GreenSpearSoldier,SpriteId.BlueArcher,SpriteId.BallAndChainTrooper,SpriteId.Rat],
            _ when t.Contains("desert")||t.Contains("sun")=>[SpriteId.Geldman,SpriteId.Leever,SpriteId.Popo,SpriteId.GreenEyegore,SpriteId.Rope,SpriteId.Keese],
            _=>[SpriteId.Stalfos,SpriteId.GreenStalfos,SpriteId.Keese,SpriteId.Rope,SpriteId.HardhatBeetle,SpriteId.GreenEyegore,SpriteId.RedEyegore]
        };
        return types.Select(x=>(byte)x).ToArray();
    }
    private static bool Roller(byte type)=>type is >=0x5d and <=0x60;
    private Chamber PatternRoom(int p,Settings settings,int key,RoomShape shape,byte[] header,List<Patrol> patrols,
        bool treasure,bool patrol,bool far,Random lootRandom)
    {
        var r=new Random(key^0x1f32a);var mobs=new Random(key^0x5cb16);
        var parts=shape.Objects[0];
        var blocked=new List<DungeonArchitecture.Mass>();
        var theme=ThemeEnemies(settings.Theme);
        var themeName=(settings.Theme??"").ToLowerInvariant();
        bool fire=themeName.Contains("turtle")||themeName.Contains("lava")||themeName.Contains("fire");
        bool wet=themeName.Contains("swamp")||themeName.Contains("tide")||themeName.Contains("water")||themeName.Contains("bog");
        bool icy=themeName.Contains("ice")||themeName.Contains("frost");
        int[] mix=fire?[0,1,1,3,3,4,5]:wet?[0,0,2,4,4,5]:icy?[1,2,2,3,4,5]:[0,1,2,3,4,5];
        int kind=settings.Patterns>=3?Math.Clamp(settings.Patterns-3,0,5):mix[r.Next(mix.Length)];
        bool pits=settings.Pits>0 && r.Next(100)<settings.Pits;
        bool spikes=settings.Spikes>0 && r.Next(100)<settings.Spikes;
        bool trap=settings.Traps>0 && r.Next(100)<settings.Traps;
        int pitCount=0,spikeCount=0,trapCount=0;
        void Object(int id,int x,int y,int sx=0,int sy=0)=>parts.Add(RoomObjectBytes.Make(1,id,x,y,sx,sy));
        void Mass(int x,int y,int w,int h)
        {
            // Seeded inset dimensions make each recipe a family of shapes.
            // Only shrink corner shoulders; the reserved door and pit paths never narrow.
            if((x==0||x+w==64)&&(y==0||y+h==64))
            {
                bool east=x+w==64,south=y+h==64;
                if(w>=20 && r.Next(2)==0){w-=4;if(east)x+=4;}
                if(h>=20 && r.Next(2)==0){h-=4;if(south)y+=4;}
            }
            var m=new DungeonArchitecture.Mass(x,y,w,h);
            DungeonArchitecture.Wall(parts,m);blocked.Add(m);
        }
        void Rail(bool vertical,int x,int y,int length)
        {
            // Native thin rails (the same caps and lengths as Paint).
            length=Math.Clamp(length,4,19);int n=length-4;
            Object(vertical?0x69:0x22,x,y,n/4,n%4);
            blocked.Add(vertical?new(x-1,y-1,4,length+2):new(x-1,y-1,length+2,4));
        }
        void Pit(int x,int y,int size)
        {
            if(!pits)return;
            if(size>=12 && r.Next(3)==0)size-=4;
            int n=size-4;Object(0xa4,x,y,n/4,n%4);
            blocked.Add(new(x-1,y-1,size+2,size+2));pitCount++;
        }
        void Spike(int x,int y,int w,int h)
        {
            if(!spikes)return;
            Object(0xdf,x,y,w/4-1,h/4-1);
            blocked.Add(new(x-1,y-1,w+2,h+2));spikeCount++;
        }
        void Pillar(int x,int y,int id=0x39)
        {
            Object(id,x,y);blocked.Add(new(x-1,y-1,4,5));
        }
        // Keep the donor dungeon's native floor palette. Some native
        // decorative floor IDs change collision in different room looks.
        // All recipe rooms are recognizably different: inset corner bays,
        // long rail-defined channels, crenellated combat pockets and paired
        // hazard islands. The chest/second-key slot is reserved at 22,20/30,20.
        switch(kind)
        {
            case 0: // lower two fenced chasms and a bridge-like route between them
                Mass(0,0,16,16);Mass(48,0,16,16);
                Pit(12,38,12);Pit(40,38,12);
                Rail(false,12,36,12);Rail(false,40,36,12);
                Rail(true,25,38,12);Rail(true,37,38,12);
                Spike(42,18,8,4);Pillar(13,20);break;
            case 1: // east-west rolling lanes with rail buffers, stagger entry bays
                Mass(0,0,16,20);Mass(44,44,20,20);
                Rail(false,12,26,14);Rail(false,38,26,14);
                Rail(false,12,38,14);Rail(false,38,38,14);
                Spike(12,42,8,8);Pit(42,12,8);break;
            case 2: // asymmetrical choke points with offset piers and pylons
                Mass(0,48,16,16);Mass(48,0,16,16);
                Mass(12,34,12,12);Mass(40,12,12,12);
                Rail(true,38,38,12);
                Pit(42,40,8);Spike(12,14,8,4);Pillar(22,44,0x38);break;
            case 3: // three spike terraces leave a zigzag of free tiles
                Mass(0,0,16,16);Mass(48,48,16,16);
                Spike(12,36,12,8);Spike(40,12,12,8);Spike(38,40,8,8);
                Rail(false,12,47,12);Rail(true,37,10,12);
                Pit(12,18,8);break;
            case 4: // narrow causeway flanked by two broad pits
                Mass(0,0,16,16);Mass(48,0,16,16);
                Pit(10,38,16);Pit(38,38,16);
                Rail(true,27,38,16);Rail(true,36,38,16);
                Spike(42,18,8,4);break;
            default: // paired barricades provide distinct protected firing pockets
                Mass(0,44,20,20);Mass(44,0,20,16);
                Rail(true,20,36,10);Rail(true,43,16,10);
                Rail(false,38,38,12);Pillar(12,14,0x38);Pillar(48,44,0x38);
                Spike(10,38,8,4);Pit(40,42,8);break;
        }
        ReceiptId? prize=null;
        if(treasure)
        {
            parts.Add(RoomObjectBytes.Make(3,0x19,22,20));
            ReceiptId[] supplies=[ReceiptId.TwentyRupees,ReceiptId.FiftyRupees,ReceiptId.ThreeBombs,ReceiptId.TenArrows];
            prize=settings.Loot switch{1=>ReceiptId.TwentyRupees,2=>ReceiptId.ThreeBombs,3=>ReceiptId.TenArrows,
                _=>far?ReceiptId.FiftyRupees:supplies[lootRandom.Next(supplies.Length)]};
        }
        var guards=new List<RmSprite>();
        var eligible=patrols.Where(g=>!patrol || g.Types.Length>0).ToArray();
        // When the original dungeon supplies a matching crew, select from
        // compatible themed banks rather than abandoning the theme for a trap.
        if(patrol && eligible.Any(g=>g.Types.Any(theme.Contains)))
            eligible=eligible.Where(g=>g.Types.Any(theme.Contains)).ToArray();
        if(trap && eligible.Any(g=>g.Traps is {Length:>0}))eligible=eligible.Where(g=>g.Traps is {Length:>0}).ToArray();
        if((patrol || trap) && eligible.Length>0)
        {
            // Select compatible native sprite banks, with motif/role weighting.
            // Alternate between the best two or three pools, not one stale mob.
            int Score(Patrol g)=>g.Types.Count(theme.Contains)*7+Math.Min(5,g.Types.Length)*2+
                (g.Sheet==header[3]?5:0)+(trap&&kind==1&&(g.Traps?.Any(Roller)==true)?25:0);
            int best=eligible.Max(Score);
            var pool=eligible.Where(g=>Score(g)>=best-10).OrderByDescending(Score).ThenBy(_=>mobs.Next()).Take(3).ToArray();
            var group=pool[mobs.Next(pool.Length)];header[3]=group.Sheet;
            bool Safe(int x,int y)=>x is >=9 and <=23 && y is >=7 and <=24 &&
                !(x>=10 && x<=17 && y>=9 && y<=12) &&
                !blocked.Any(b=>b.Covers(x*2-1,y*2-1,4,4)) &&
                !guards.Any(g=>Math.Abs(g.X-x)+Math.Abs(g.Y-y)<3);
            var laneSites=new (int x,int y)[]{(10,15),(22,17),(15,8),(17,22),(12,15),(20,17),(16,18),(16,13)};
            if(trap && group.Traps is {Length:>0})
            {
                var traps=group.Traps.OrderBy(t=>kind==1&&!Roller(t)?1:0).ThenBy(_=>mobs.Next()).ToArray();
                foreach(var site in laneSites)
                {
                    if(!Safe(site.x,site.y))continue;
                    byte type=traps[trapCount%traps.Length];
                    // Horizontal rollers must actually have a horizontal lane.
                    if(kind==1 && traps.Any(t=>t is 0x5f or 0x60))
                    {
                        var right=traps.Where(t=>t is 0x5f or 0x60).ToArray();
                        type=right.FirstOrDefault(t=>t==(site.x<16?0x5f:0x60),right[0]);
                    }
                    guards.Add(new((byte)site.y,(byte)site.x,type));trapCount++;
                    if(trapCount>=1+(settings.Traps>=55?1:0)+(settings.Traps>=90?1:0))break;
                }
            }
            if(patrol)
            {
                var sites=new (int x,int y)[]{(18,12),(12,18),(18,18),(13,13),(9,16),(22,15),(15,14),(16,17),(14,16),(17,15),(15,19),(16,12),(13,11),(20,17),(16,23),(21,13),(21,20)};
                var themed=group.Types.Where(theme.Contains).OrderBy(_=>mobs.Next()).ToArray();
                var supporting=group.Types.Where(t=>!theme.Contains(t)).OrderBy(_=>mobs.Next()).ToArray();
                var types=themed.Length>0?themed.Concat(supporting.Take(Math.Max(1,themed.Length/2))).ToArray():supporting;
                int count=0,limit=Math.Max(1,1+settings.Enemies/20);
                foreach(var site in sites.OrderBy(_=>mobs.Next()))
                {
                    if(!Safe(site.x,site.y))continue;
                    // Cycle distinct compatible types before repeating.
                    guards.Add(new((byte)site.y,(byte)site.x,types[count%types.Length]));
                    if(++count>=limit)break;
                }
            }
        }
        string title=EncounterNames[kind+1];
        return new(title+(treasure?" treasury":""),shape,header,guards,prize)
        {Architecture=title,PitCount=pitCount,SpikeCount=spikeCount,TrapCount=trapCount,PitsHurt=pitCount>0};
    }
}

