using Triforge.Api;
using Triforge.Modding;

namespace Triforge.Editor.Engine;

internal sealed partial class DungeonDraft
{
    // World generation only. Trials replace the draft's original rooms,
    // so choose roaming enemies after fitting and probing the final floor.
    internal sealed class AmbientPatrol
    {
        private readonly int _seed;
        private readonly bool _cave;
        private readonly Patrol[] _critters,_sentries;

        internal AmbientPatrol(int seed,bool cave,List<Patrol> native)
        {
            _seed=seed;_cave=cave;
            Patrol[] Family(params SpriteId[] group)=>native.Select(sheet=>new Patrol(sheet.Sheet,
                sheet.Types.Where(t=>group.Contains((SpriteId)t)).ToArray())).Where(g=>g.Types.Length>0).ToArray();
            _critters=Family(SpriteId.Rat,SpriteId.Rope,SpriteId.Keese);
            _sentries=Family(SpriteId.GreenSpearSoldier,SpriteId.GreenSwordSoldier,SpriteId.BlueSwordSoldier,SpriteId.Stalfos);
        }

        internal void Place(int cell,bool entrance,Purpose role,Chamber room,HashSet<(int,int)> reached,
            IEnumerable<(int x,int y)> landings)
        {
            // Do not change a sprite bank in use, an authored rest room,
            // a sealed challenge, a rescue, or a required tool/key station.
            if(room.Guards.Count>0 || room.Regent!=null || room.Vault!=null || room.ToolChest!=null ||
                room.Ward!=null || room.Key!=null || room.Gear!=null || room.Combination.Length>0 ||
                room.Passage!=null || room.Header.Length<4 || role is Purpose.Rest or Purpose.Boss ||
                room.Trial is {Kind:not (TrialKind.Hoard or TrialKind.Water or TrialKind.Dark or TrialKind.Ice)})return;
            var rng=new Random(unchecked(_seed*17011+cell*7949+317));
            var pools=(_cave || entrance || rng.Next(3)==0 || _sentries.Length==0)?_critters:_sentries;
            if(pools.Length==0)return;
            // Roll a species first, then a compatible native sheet. Otherwise
            // species present in many sheets crowd out rats and snakes.
            var species=pools.SelectMany(p=>p.Types).Distinct().Order().ToArray();
            byte first=species[rng.Next(species.Length)];
            var choices=pools.Where(g=>g.Types.Contains(first)).ToArray();
            var bank=choices[rng.Next(choices.Length)];
            var reserve=landings?.ToArray()??[];
            var boxes=room.Shape.Objects[0].Where(RoomObjectBytes.IsChest).Select(o=>(x:o.X/2,y:o.Y/2)).ToList();
            var sites=new List<(int x,int y)>();
            for(int y=7;y<=24;y++)for(int x=7;x<=24;x++)
            {
                // A quiet arrival half, a clear central through route and
                // two walkable shoulders on every possible spawn tile.
                if(entrance && y>=14 || x is >=14 and <=17 || y is >=14 and <=17)continue;
                if(reserve.Any(t=>Math.Max(Math.Abs(t.x-x),Math.Abs(t.y-y))<6) ||
                    boxes.Any(t=>Math.Abs(t.x-x)<4 && Math.Abs(t.y+1-y)<4))continue;
                if(room.Trial is {Kind:TrialKind.Hoard} && y<16 && x is >=12 and <=25)continue;
                if(room.Trial is {Kind:TrialKind.Water or TrialKind.Ice} &&
                    (DungeonTrial.Pit(x,y) || DungeonTrial.Chute(x,y) || y is 13 or 18))continue;
                if(reached.Contains((x*2,y*2)) && reached.Contains((x*2-2,y*2)) && reached.Contains((x*2+2,y*2))
                    && reached.Contains((x*2,y*2-2)) && reached.Contains((x*2,y*2+2)))sites.Add((x,y));
            }
            int target=entrance?1:room.Trial!=null?1+rng.Next(2):2+rng.Next(2);
            foreach(var (x,y) in sites.OrderBy(_=>rng.Next()))
            {
                if(room.Guards.Count>=target)break;
                if(room.Guards.Any(s=>Math.Abs(s.X-x)+Math.Abs(s.Y-y)<6))continue;
                room.Header[3]=bank.Sheet;
                var type=room.Guards.Count==0?first:bank.Types[rng.Next(bank.Types.Length)];
                room.Guards.Add(new RmSprite((byte)y,(byte)x,type));
            }
        }
    }
}
