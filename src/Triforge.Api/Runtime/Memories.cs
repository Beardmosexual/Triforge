using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;
using static Triforge.Modding.WorldAtlas;

namespace Triforge.Modding;

internal sealed record MemoryView(int Map,string Place,string Line,uint[] Image,int Width,int X,int Y,bool Shop,bool People);
internal static class Memories
{
    private sealed record Visit(Region Region,int X,int Y,string Place,string Line,bool Lit,bool Friends,int Score,string Theme);
    private static string Short(string text,int max=38)
    {
        string s=(text??"").Replace(" · "," - ").Replace('’','\'').Replace('\n',' ').Trim();
        return s.Length<=max?s:s[..(max-3)].TrimEnd()+"...";
    }
    internal static List<MemoryView> Collect(EventCommand home)
    {
        var events=Game.Scripts.Book.Events;
        var byField=events.ToLookup(e=>e.Map);
        var people=events.Where(e=>e.Villager!=null).ToLookup(e=>e.Villager.Home);
        var completed=TravelJournal.Read().Where(x=>x.Stage==4 && x.Id.StartsWith("job/",StringComparison.Ordinal))
            .Select(x=>x.Id).ToHashSet(StringComparer.Ordinal);
        var visits=new List<Visit>();
        foreach(var r in ForEnding()){
            if(r.Width<16 || r.Height<14 || WorldBook.HasCampaignStart && !WorldBook.OnStartingRoute(r.Field.Id))continue;
            bool origin=home.Arg(0)==3 && home.Arg(1)==r.Field.Id && r.Seen(home.Arg(2),home.Arg(3));
            string field=EventBook.FieldKey(r.Field.Id);
            var doors=byField[field].ToLookup(e=>(e.X,e.Y));
            foreach(var s in r.Sites){
                if(!r.Seen(s.X,s.Y)||s.Hidden!=0)continue;
                var door=doors[(s.X,s.Y)].FirstOrDefault(e=>e.Pages.Any(p=>p.Trigger==EventTrigger.Touch));
                var go=door?.Pages.SelectMany(p=>p.Commands).FirstOrDefault(c=>c.Op=="transfer"&&c.Arg(0)==2);
                var hosts=go==null?Array.Empty<ScriptEvent>():people[go.Arg(1)].Where(e=>
                    e.RescuedFrom==0 || Game.Scripts.SavedValues.Get($"Freed:{e.RescuedFrom}",false)).ToArray();
                var person=hosts.FirstOrDefault(e=>completed.Contains("job/"+e.Id))??hosts.FirstOrDefault(e=>e.RescuedFrom>0);
                bool fixedShop=door?.ShopRecovery>0 && Game.Scripts.Switch(door.ShopRecovery);
                bool homeSite=home.Arg(0)==2 && go!=null && go.Arg(1)==home.Arg(1);
                if(s.Kind is not (Sign.House or Sign.Shop or Sign.Cave or Sign.Keep or Sign.Stone) && person==null)continue;
                string line=person!=null?person.Villager.Name+(person.RescuedFrom>0?" is home again.":s.Kind switch{
                        Sign.Shop=>" has opened up for the day.",
                        Sign.House=>" saved you a seat.",
                        Sign.Keep=>" still tells your story.",
                        _=>" remembers what you did."}):
                    fixedShop?"The doors are open again.":s.Kind switch{
                        Sign.Cave=>"The morning light reaches the stone.",
                        Sign.Keep=>"Even these halls are quiet now.",
                        Sign.Shop=>"Another morning in town.",
                        Sign.Stone=>"The stories will outlive us.",
                        _=>"A light in the window."};
                int score=homeSite?125:person?.RescuedFrom>0?105:fixedShop?101:person!=null?100:s.Kind==Sign.House?60:50;
                if(homeSite)line="Where you first heard her voice.";
                visits.Add(new Visit(r,s.X,s.Y,s.Name,line,fixedShop,person!=null,score,homeSite?"Start":s.Kind.ToString()));
            }
            int best=0,bx=0,by=0;
            for(int y=0;y<r.Height;y++)for(int x=0;x<r.Width;x++){
                if(!r.Seen(x,y))continue;
                int n=r.Features[y*r.Width+x];
                int score=n==6?35:n==1?26:n==2?21:n==3?15:2;
                score+=Math.Min(7,Math.Min(Math.Min(x,r.Width-1-x),Math.Min(y,r.Height-1-y)));
                if(score>best){best=score;bx=x;by=y;}
            }
            if(best>0){
                bool start=origin;
                string title=r.Field.Name??r.Title??"The road home";
                int sep=title.IndexOf(" · ",StringComparison.Ordinal);
                if(sep>0 && sep<6)title=title[(sep+3)..];
                string line=start?"Where you first heard her voice.":r.Features[by*r.Width+bx] switch{
                    6=>"The crossing you found.",1=>"The water remembers the sky.",
                    2=>"A breeze in the leaves.",3=>"A road you walked.",_=>"Morning comes here, too."};
                visits.Add(new Visit(r,start?home.Arg(2):bx,start?home.Arg(3):by,title,line,false,false,start?115:best,start?"Start":"Land"));
            }
        }
        var selected=new List<Visit>();
        // Let the road, a neighbor, and a landmark each have a moment before
        // repeating a type of scene, even in a world full of completed jobs.
        foreach(bool distinct in new[]{true,false}){
            foreach(var v in visits.OrderByDescending(v=>v.Score)){
                if(selected.Count==5)break;
                if(selected.Any(t=>t.Region==v.Region || t.Place==v.Place || distinct && t.Theme==v.Theme))continue;
                selected.Add(v);
            }
        }
        foreach(var v in visits.OrderByDescending(v=>v.Score)){
            if(selected.Count>=3)break;
            if(!selected.Any(t=>t.Place==v.Place || (t.Region==v.Region && Math.Abs(t.X-v.X)+Math.Abs(t.Y-v.Y)<9)))selected.Add(v);
        }
        var cards=new List<MemoryView>();
        foreach(var v in selected.OrderBy(v=>v.Score)){
            try{
                var r=v.Region;
                var world=WorldBook.WorldOf(r.Field.Id);if(world==null)continue;
                var card=Portrait(r,v.X,v.Y,Short(v.Place),Short(v.Line),v.Lit,v.Friends,world);
                cards.Add(card);
            }catch(Exception ex){Game.Log.Error("Last Wish","Skipping an unreadable field. "+ex.Message);}
        }
        return cards;
    }
    internal static MemoryView Portrait(Region r,int x,int y,string name,string line,bool lit,bool friends,ModWorld world)
    {
        int w=Math.Min(304,16*r.Width);
        int sx=8*Math.Clamp(x*2+1-w/16,0,(r.Width*16-w)/8);
        int sy=8*Math.Clamp(y*2-16,0,r.Height*2-28);
        uint[] image=Game.World.Tiles.EndingPicture(world,r.Field.Look,sx,sy,w,224);
        // Never reveal an unvisited tile at the edge of a moving postcard.
        // Feather into starlight only on the explored side of the boundary.
        for(int j=0;j<224;j++)for(int i=0;i<w;i++){
            int a=sx+i,b=sy+j,u=a>>4,v=b>>4,edge=8;
            if(!r.Seen(u,v))edge=0;
            else{
                if(!r.Seen(u-1,v))edge=Math.Min(edge,a&15);
                if(!r.Seen(u+1,v))edge=Math.Min(edge,15-(a&15));
                if(!r.Seen(u,v-1))edge=Math.Min(edge,b&15);
                if(!r.Seen(u,v+1))edge=Math.Min(edge,15-(b&15));
            }
            int k=j*w+i;
            if(edge==8 && image[k]!=0)continue;
            uint c=image[k],night=(a*173+b*211+(a^b)*71)%563==0?0xffc9c4f5u:0xff240d10u;
            if(edge==0 || c==0)image[k]=night;
            else{
                uint t=(uint)edge,s=8-t;
                image[k]=0xff000000u|(((c&0xff00ffu)*t+(night&0xff00ffu)*s)>>3&0xff00ffu)|
                        (((c&0xff00u)*t+(night&0xff00u)*s)>>3&0xff00u);
            }
        }
        return new(r.Field.Id,name,line,image,w,16*x+8-sx,16*y+8-sy,lit,friends);
    }
}
