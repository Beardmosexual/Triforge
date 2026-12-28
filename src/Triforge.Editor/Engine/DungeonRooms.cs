using Triforge.Api;
using Level=Triforge.Editor.Views.MainWindow.DungeonWindow.Level;
using Chamber=Triforge.Editor.Engine.DungeonDraft.Chamber;

namespace Triforge.Editor.Engine;

// Keep the game's door coordinates. Pull walls in from unused sides instead of
// stretching every little cache, ambush or connecting hall across four screens.
internal static class DungeonRooms
{
    internal static void Arrange(Level f,int size,DungeonDraft.Settings settings,List<DungeonDraft.Patrol> patrols)
    {
        foreach(int p in f.Rooms.Keys.ToArray())
        {
            var room=f.Rooms[p];
            var pieces=room.Shape.Objects[0];
            if(room.Gear.HasValue)
                pieces.Add(RoomObjectBytes.Make(3,0x19,room.Loot.Count()>1?30:22,20));
            if(room.Vault.HasValue || room.ToolChest!=null || p==f.Draft.Start || f.Ways.ContainsKey(p) || f.Boss==p || f.Quest?.Runes.ContainsKey(p)==true)continue;
            var rng=new Random(unchecked(settings.Seed*239+f.Number*517+p*8071+f.Draft.Variation*8917));
            var sides=f.Draft.Sides(p);
            bool safe=room.Trial?.Kind is TrialKind.Reward or TrialKind.Hoard or TrialKind.Prisoner or TrialKind.Merchant or TrialKind.Runes ||
                f.Draft.Role(p)==DungeonDraft.Purpose.Rest || room.Trial?.Combat==true;
            bool force=f.Draft.Role(p)==DungeonDraft.Purpose.Guard || room.Guards.Count>0 && settings.Enemies>0;
            bool gate=room.Passage!=null;
            // The maker may be reserving a hand-assigned room as a
            // four-sided anchor for a later floor extension.
            bool automatic=f.Draft.Role(p)==DungeonDraft.Purpose.Auto || f.Quest?.Keys.ContainsKey(p)==true || f.Quest?.BossKey==p;
            bool compact=gate || automatic && size!=2 && settings.Decor>0 && !f.Draft.Styles.ContainsKey(p) && settings.Style==0 &&
                room.Trial==null && sides.Length<4 && (size==1 || sides.Length==1 || rng.Next(100)<70);
            int uMin=9,vMin=9,uMax=22,vMax=22;
            bool small=compact && !gate && sides.Length==1;
            if(compact)
            {
                pieces.Clear();room.Guards.Clear();
                bool narrow=!gate && sides.Length==2 && (sides[0]^1)==sides[1];
                int inset=gate?12:narrow?20:16;
                int left=sides.Contains(2)?2:inset,right=sides.Contains(3)?58:60-inset;
                int top=sides.Contains(0)?4:inset,bottom=sides.Contains(1)?58:60-inset;
                if(small)
                {
                    // A cache fits on one screen, even when its only entrance
                    // is on the south or east edge of the native canvas.
                    switch(sides[0])
                    {
                        case 0:bottom=28;break;
                        case 1:top=36;break;
                        case 2:right=28;break;
                        case 3:left=36;break;
                    }
                }
                uMin=Math.Max(uMin,(left+6)/2);uMax=Math.Min(uMax,right/2-2);
                vMin=Math.Max(vMin,(top+6)/2);vMax=Math.Min(vMax,bottom/2-2);
                if(left>2)RoomTemplates.Ceiling(pieces,0,0,left,64);
                if(right<58)RoomTemplates.Ceiling(pieces,right+4,0,60-right,64);
                if(top>4)RoomTemplates.Ceiling(pieces,0,0,64,top);
                if(bottom<58)RoomTemplates.Ceiling(pieces,0,bottom+4,64,60-bottom);
                RoomTemplates.Box(pieces,left,top,right,bottom);
                if(room.Passage is {} passage)
                {
                    foreach(int start in new[]{18,34})
                        DungeonArchitecture.Wall(pieces,passage.Side switch
                        {
                            0=>new(start,7,12,12),1=>new(start,47,12,12),
                            2=>new(5,start,12,12),_=>new(47,start,12,12)
                        });
                }
                int count=room.Loot.Count();
                int cx=30,cy=24;
                if(sides.Length==1)
                    (cx,cy)=sides[0] switch {0=>(30,18),1=>(30,44),2=>(16,26),_=>(44,26)};
                if(narrow && top==20){cy=26;cx=26;}
                if(gate){cx=30;cy=24;}
                for(int i=0;i<count;i++)
                    pieces.Add(RoomObjectBytes.Make(3,0x19,cx+(count==1?0:i*6-2),cy));
                string name=room.Passage?.Name??(sides.Length==1?"Side chamber":narrow?"Passage":sides.Length==2?"Elbow hall":"Junction");
                room=room with {Architecture=name};
                // A runner is an orientation cue in a long hall. Keep the
                // transit lane clear and put the chests on its shoulder.
                if(narrow && count==0 && top==4)
                    for(int y=12;y<52;y+=4)pieces.Add(RoomObjectBytes.Make(1,0x33,28,y,0,1));
                if(settings.Decor>=35 && !narrow && !gate)
                    foreach(int x in new[]{left+6,right-4})
                    foreach(int y in new[]{top+4,bottom-6})
                        if(!pieces.Any(o=>RoomObjectBytes.IsChest(o) && Math.Abs(o.X-x)<5 && Math.Abs(o.Y-y)<6))
                            pieces.Add(RoomObjectBytes.Make(1,0x39,x,y));
            }
            // Preserve scripted coordinates while drawing the walls closer
            // around shops, prison cells and hazards on unused sides.
            if(automatic && !compact && size!=2 && settings.Decor>0 && settings.Style==0 && room.Trial is {Combat:false} && sides.Length<4)
            {
                var retained=pieces.Where(o=>RoomObjectBytes.IsChest(o) ||
                    o.B2 is 0x33 or 0x34 or 0x71 || o.B2 is 0x38 or 0x39 && o.X>=18 && o.X<=44 && o.Y>=18 && o.Y<=44).ToList();
                pieces.Clear();
                int l=sides.Contains(2)?2:12,r=sides.Contains(3)?58:48;
                int a=sides.Contains(0)?4:12,b=sides.Contains(1)?58:48;
                if(l>2)RoomTemplates.Ceiling(pieces,0,0,l,64);
                if(r<58)RoomTemplates.Ceiling(pieces,r+4,0,60-r,64);
                if(a>4)RoomTemplates.Ceiling(pieces,0,0,64,a);
                if(b<58)RoomTemplates.Ceiling(pieces,0,b+4,64,60-b);
                RoomTemplates.Box(pieces,l,a,r,b);
                pieces.AddRange(retained);
            }
            bool hazard=room.Trial?.Kind is TrialKind.Spikes or TrialKind.SpikePit or TrialKind.Ice or TrialKind.Water or TrialKind.Beam or TrialKind.Fire or TrialKind.Drop or TrialKind.Dark;
            if((compact || hazard) && !safe && patrols.Count>0 && (force || settings.Enemies>0 &&
                (gate || rng.Next(100)<Math.Min(100,settings.Enemies*2))))
            {
                var pool=patrols[rng.Next(patrols.Count)];
                int target=small?2:force && settings.Enemies==0?1:Math.Clamp(1+settings.Enemies/25+rng.Next(2),1,hazard?3:5);
                var points=new List<(int x,int y)>();
                for(int y=vMin;y<=vMax;y++)
                for(int x=uMin;x<=uMax;x++)
                {
                    int u=x*2,v=y*2;
                    if(compact)
                    {
                        int margin=gate?9:sides.Length==2 && (sides[0]^1)==sides[1]?13:11;
                        if(x<margin && !sides.Contains(2) || x>=32-margin && !sides.Contains(3) ||
                           y<margin && !sides.Contains(0) || y>=32-margin && !sides.Contains(1))continue;
                        if(gate && (x<11 || y<11 || x>20 || y>20))continue;
                    }
                    if(hazard && (x<=10 && y<=10 || x>=21 && y<=10 || x<=10 && y>=21 || x>=21 && y>=21 ||
                        DungeonTrial.Pit(x,y) || DungeonTrial.Chute(x,y) || y is 13 or 16 or 18))continue;
                    if(pieces.Any(o=>RoomObjectBytes.IsChest(o) && Math.Abs(o.X-u)<=5 && Math.Abs(o.Y-v)<=6 ||
                        o.B2==0x39 && u>=o.X-3 && u<o.X+4 && v>=o.Y-3 && v<o.Y+6))continue;
                    points.Add((x,y));
                }
                foreach(var (x,y) in points.OrderBy(_=>rng.Next()))
                {
                    if(room.Guards.Count>=target)break;
                    if(room.Guards.Any(s=>Math.Abs(s.X-x)+Math.Abs(s.Y-y)<5))continue;
                    room.Header[3]=pool.Sheet;
                    room.Guards.Add(new RmSprite((byte)y,(byte)x,pool.Types[rng.Next(pool.Types.Length)]));
                }
            }
            f.Rooms[p]=room;
        }
    }
}
