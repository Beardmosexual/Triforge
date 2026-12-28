using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;
using Cell=(int X,int Y);

namespace Triforge.Modding;

// Save-state-friendly, relative stops. Leave the actor's stock walks in
// charge at work. At closing time walk the checked path in reverse order.
internal sealed class VillageTrip
{
    public int[] Path;
    public int Wake,Leave,Return,Bed,At,Next;
    public bool Outside,Travelling,Sleeping;
    public int Failures,Person;
    // A restored walk rebinds to the current runtime's two-address state.
    internal VillageShelter Cover;
    private VillageShelter Response=>Cover??=Person>0?MapEventRunner.Instance.CoverFor(Person):null;
    internal bool Hurrying=>Outside && Response?.Hurry==true;

    internal static VillageTrip For(ScriptEvent site,VillageDay.Assignment job,Func<int,int,bool> floor,HashSet<Cell> reserved)
    {
        var hours=job.Hours;
        bool outside=site==job.Street;
        var path=job.Commute;
        if(!outside)
        {
            Cell start=(site.X,site.Y);
            bool Safe(int x,int y)=>x is >=3 and <=12 && y is >=4 and <=11 &&
                !reserved.Contains((x,y)) && floor(x,y);
            var reach=VillageDay.Reach(start,Safe,14);
            // Keep the centre aisle, stair landings, counters and exits free.
            var spot=RestSite(reach.Keys,Safe,job.Beds,start);
            path=VillageDay.Route(reach,start,spot);
        }
        return new(){Outside=outside,Person=job.Source.Id,Cover=job.Shelter,Wake=hours.Wake,Leave=hours.Leave,Return=hours.Return,
            Bed=hours.Sleep,Path=path.Length>0?path:[0,0]};
    }

    internal static Cell RestSite(IEnumerable<Cell> options,Func<int,int,bool> safe,Cell[] beds,Cell fallback)
    {
        int Score(Cell q)=>beds.Length==0?q.Y*4+Math.Min(q.X,15-q.X):
            beds.Min(b=>VillageDay.Distance(q,b))*8+q.Y;
        return options.Where(q=>q.X is not (7 or 8) && q.Y<=10 && safe(q.X,q.Y) &&
            (safe(q.X-1,q.Y) && safe(q.X+1,q.Y) || safe(q.X,q.Y-1) && safe(q.X,q.Y+1)))
            .OrderBy(Score).ThenBy(q=>q.X).ThenBy(q=>q.Y).DefaultIfEmpty(fallback).First();
    }

    private bool Night(int minute)=>!Outside && (minute<Wake || minute>=Bed);
    private bool GoingHome(int minute)=>Outside?Hurrying || minute>=Return-10 && minute<Return:
        Night(minute) || minute>=Bed-8;

    // A map entered during the night shows the resident already settled.
    // A new work shift begins at the doorstep and follows the route out.
    internal void Place(EventActorType.State st,ref int x,ref int y,int minute,Func<int,int,bool> safe)
    {
        int end=Path.Length-2;
        bool leaving=Outside && Response?.Leaving==true;
        if(GoingHome(minute) || leaving || Outside && minute>=Leave && minute<Leave+4)
        {
            int u=st.HomeX+Path[end],v=st.HomeY+Path[end+1];
            if(safe(u,v)){At=end;x=u;y=v;}
            if(leaving)Response.Depart();
            Sleeping=Night(minute) && At==end;
            st.Timer=0;
        }
    }

    internal bool Choose(EventActorType.State st,int x,int y,int minute)
    {
        bool home=GoingHome(minute);
        int goal=home?Path.Length-2:0;
        if(Outside && Response?.Leaving==true)Response.Depart();
        if(!home && At==0 && !Travelling)
        {
            Sleeping=false;Failures=0;
            return false;
        }
        if(Travelling && st.Timer>0){st.Timer--;return true;}
        bool atStop=x==st.HomeX+Path[At] && y==st.HomeY+Path[At+1];
        if(atStop && goal==At)
        {
            Travelling=false;Sleeping=Night(minute);
            if(Hurrying)Response.Arrive();
            st.Facing=(int)(Sleeping?Facing.Left:Facing.Down);
            return true;
        }
        // A blocked aisle never authorizes walking through a player or
        // through furniture. Take a nap here and try again after waking.
        if(Night(minute) && Failures>=5){Sleeping=true;return true;}
        Sleeping=false;
        Next=atStop?At+2*Math.Sign(goal-At):At;
        st.ToX=st.HomeX+Path[Next];st.ToY=st.HomeY+Path[Next+1];
        st.Fx=st.Fy=0;
        st.Walking=Travelling=true;
        return true;
    }

    internal void Stop(EventActorType.State st,bool blocked)
    {
        if(!blocked){At=Next;Failures=0;}else Failures++;
        st.Timer=blocked?14:0;
    }

    private static readonly ModImage Dream=SleepMark();
    private static ModImage SleepMark()
    {
        var pixels=new uint[11*12];
        void Dot(int x,int y,uint c)=>pixels[x+y*11]=c;
        for(int i=0;i<2;i++)
        {
            int ox=i*5,oy=6-i*6;
            for(int j=0;j<5;j++)for(int k=0;k<5;k++)
            {
                if(j!=0 && j!=4 && j+k!=4)continue;
                Dot(ox+k+1,oy+j+1,0xff48251b);Dot(ox+k,oy+j,0xffffe0c9);
            }
        }
        return new(11,12,pixels);
    }
    internal static void Draw(int x,int y,long tick)
    {
        int bob=(int)((tick/19)%4);
        Game.Graphics.DrawWorldStanding(Dream,0,x+10,y-12-(bob==3?1:bob),y+17);
    }
}
