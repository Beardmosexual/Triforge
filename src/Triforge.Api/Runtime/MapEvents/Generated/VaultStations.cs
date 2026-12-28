using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Api
{
    // The three places are fixed relative to the gold chest. This keeps all
    // combinations off the door axes, stair landing and purple chest.
    internal static partial class VaultLayout
    {
        internal const int Gate=0,East=1,West=2;
        internal static int Face(int station,ItemId tool)=>station==Gate || tool==ItemId.Hookshot ? 1 :
            station==East?4:3;
        internal static (int x,int y) Cell(RoadTrial t)
        {
            var (x,y)=t.Station switch {East=>(19,10),West=>(10,19),_=>(X,Y)};
            return (x+(t.DX==0?t.Lane:0),y+(t.DY==0?t.Lane:0));
        }
        // Each station needs both halves. Prove that every remaining choice
        // leads to the gate, including either order for a pair of branches.
        internal static bool Solvable(IReadOnlyList<RoadTrial> steps)
        {
            if(steps.Count is <1 or >3)return false;
            int all=0;
            foreach(var t in steps)
            {
                if(t.Station is <0 or >2 || t.Lane!=0 || t.Family!=0 || t.Geographic ||
                    !t.Valid || t.Face!=Face(t.Station,t.Tool) || (all&(1<<t.Station))!=0)return false;
                all|=1<<t.Station;
            }
            if((all&1)==0 || steps.Select(t=>t.Tool).Distinct().Count()!=steps.Count)return false;
            bool Finish(int done)
            {
                if((done&1)!=0)return done==all;
                bool found=false;
                foreach(var t in steps)
                {
                    int bit=1<<t.Station;
                    if((done&bit)!=0 || (done&t.Requires)!=t.Requires)continue;
                    found=true;
                    if(!Finish(done|bit))return false;
                }
                return found;
            }
            return Finish(0);
        }
    }
}

namespace Triforge.Modding
{
    internal sealed partial class MapEventRunner
    {
        private bool ValidVault()
        {
            if(!RoomBook.IsMade(dungeon_room_index) || _trials.Count is <2 or >6 ||
                _trials.Any(l=>l.Other==null || l.T.Family!=0))return false;
            if(_ward)return _trials.Count==2 && _trials.All(l=>l.T.Face==1 && l.T.Station==0 && l.T.Requires==0 &&
                l.E.X==VaultLayout.WardX+l.T.Lane && l.E.Y==VaultLayout.WardY);
            return _trials.All(l=>VaultLayout.Cell(l.T)==(l.E.X,l.E.Y)) &&
                VaultLayout.Solvable(_trials.Where(l=>l.T.Lane==0).Select(l=>l.T).ToList());
        }

        private bool ReadyStation(Lane lane)
        {
            int needed=lane.T.Requires;
            if(needed==0)return true;
            if(_vaultRoom<0)return false;
            foreach(var link in _trials)
                if(link.T.Lane==0 && link.Open && link.Other.Open)
                    needed&=~(1<<link.T.Station);
            return needed==0;
        }

        private void ShowCombination()
        {
            if(_blocking!=null || _trials.Count<4)return;
            int done=0,least=int.MaxValue;
            Lane next=null;
            foreach(var lane in _trials)
            {
                if(lane.T.Lane!=0)continue;
                if(lane.Open && lane.Other.Open){done++;continue;}
                bool active=Unsealed(lane);
                RoadArt.StationMarker(lane.T,lane.X-8,lane.Y-8,active);
                if(!active)continue;
                int distance=Math.Abs(lane.X-link_x_coord-8)+Math.Abs(lane.Y-link_y_coord-16);
                if(distance<least){next=lane;least=distance;}
            }
            if(done==_trials.Count/2)return;
            string text="Find purple chest";
            if(next!=null)
            {
                var t=next.T;
                string name=t.Tool switch
                {
                    ItemId.FireRod=>"Fire rod",ItemId.IceRod=>"Ice rod",ItemId.CaneOfSomaria=>"Somaria",
                    _=>t.Tool.ToString()
                };
                string spot=t.Station switch {VaultLayout.East=>"East",VaultLayout.West=>"West",_=>"Gate"};
                text=$"{done+1}/{_trials.Count/2} {spot} - {name}";
            }
            if(_guardLine!=text)
            {
                _guardLine=text;
                _guardHint=ModImage.Text(text,0xff9de5ffu,true);
            }
            Game.Graphics.DrawHud(_guardHint,0,Math.Max(64,(256-_guardHint.FrameWidth)/2),36);
        }
    }

    internal static partial class RoadArt
    {
        private static class VaultMarks
        {
            internal static readonly ModImage Wait=Carve(
                "......0000......",".....098890.....",".....07..70.....","....00000000....",
                "....08899870....","....07900970....","....07800870....","....06677660....","....00000000....");
            internal static readonly ModImage Aim=Carve(
                "....00000000....","....0EEEEE50....",".....0DEE50.....","......0D50......",".......00.......");
        }
        internal static void StationMarker(RoadTrial t,int x,int y,bool ready,Action<ModImage,int,int,int> draw=null)
        {
            var mark=ready?VaultMarks.Aim:VaultMarks.Wait;
            x+=t.DX==0?8:0;
            y-=mark.Height+6;
            if(draw==null)Game.Graphics.DrawWorldInFront(mark,0,x,y);
            else draw(mark,x,y,y+mark.Height);
        }
    }
}
