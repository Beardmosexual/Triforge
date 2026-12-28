using Triforge.Api;
using Level=Triforge.Editor.Views.MainWindow.DungeonWindow.Level;
using Chamber=Triforge.Editor.Engine.DungeonDraft.Chamber;

namespace Triforge.Editor.Engine;

// Fit to the actual wall and floor cells after carving and after trials have
// replaced any chambers. Never infer a walkable surface from a tile colour.
internal static class CaveGrowth
{
    internal static async Task<(Chamber Room,MapPicture Picture)> Fit(Level level,int cell,Chamber room,
        int seed,int detail,Sanctum theme,MapPicture original)
    {
        if(detail<=0 || original?.ByTheGame!=true || room.Relief?.Growth!=null)return (room,original);
        var rng=new Random(unchecked(seed*997+level.Number*12983+cell*2719+level.Draft.Variation*7237));
        string motif=theme?.Motif??room.Relief?.Motif??"stone";
        bool warped=theme?.Warped??false,wet=motif is "roots" or "bog" or "tide",dry=motif is "furnace" or "sun" or "lava";
        var marks=new List<CaveMark>();
        var shape=room.Shape.Clone();
        var map=original.Attributes;
        var reserved=new bool[4096];
        void Keep(int x,int y,int width,int height)
        {
            for(int j=Math.Max(0,y);j<Math.Min(64,y+height);j++)
            for(int i=Math.Max(0,x);i<Math.Min(64,x+width);i++)reserved[i+j*64]=true;
        }
        bool Open(int x,int y,int width,int height,bool floor=true)
        {
            if(x<1 || y<1 || x+width>=64 || y+height>=64)return false;
            for(int j=y;j<y+height;j++)for(int i=x;i<x+width;i++)
                if(reserved[i+j*64] || floor && map[i+j*64]!=0)return false;
            return true;
        }
        // Leave even a currently closed mid-wall open for later extension.
        Keep(27,0,10,13);Keep(26,50,12,14);Keep(0,27,13,10);Keep(51,27,13,10);
        if(level.Ways.ContainsKey(cell))Keep(36,9,16,21);
        bool scripted=room.Trial!=null || room.Vault!=null || room.ToolChest!=null || room.Passage!=null ||
            room.Ward!=null || level.Boss==cell || level.Quest?.Runes.ContainsKey(cell)==true;
        if(scripted)Keep(16,16,32,32);
        foreach(var o in shape.Objects[0])
        {
            if(RoomObjectBytes.IsChest(o))Keep(o.X-4,o.Y-3,10,11);
            if(RoomObjectBytes.IsPot(o))Keep(o.X-1,o.Y-1,4,4);
            if(RoomObjectBytes.Family(o)==2 && RoomObjectBytes.Id(o) is 0x2d or 0x2e)Keep(o.X-7,o.Y-7,16,20);
        }
        foreach(var g in room.Guards)Keep(2*g.X-4,2*g.Y-4,10,10);
        CaveForm Choose(bool wall)
        {
            int roll=rng.Next(100);
            return motif switch
            {
                "crystal" or "frost"=>roll<79?CaveForm.Quartz:roll<92?CaveForm.Spires:CaveForm.Caps,
                "roots" or "bog"=>wall && roll<25?CaveForm.Moss:roll<82?CaveForm.Caps:roll<93?CaveForm.Spires:CaveForm.Quartz,
                "tide"=>roll<49?CaveForm.Quartz:roll<78?CaveForm.Caps:CaveForm.Spires,
                "eye"=>roll<55?CaveForm.Caps:roll<90?CaveForm.Quartz:CaveForm.Spires,
                "furnace" or "lava" or "sun"=>roll<57?CaveForm.Spires:CaveForm.Quartz,
                _=>roll<52?CaveForm.Spires:roll<78?CaveForm.Caps:CaveForm.Quartz
            };
        }

        // Search two-tile grid points for quiet bays. A dry central cross
        // connects the doors. The checked native objects own the entire hitbox.
        var sites=new List<(int X,int Y)>();
        for(int y=10;y<=54;y+=2)for(int x=8;x<=54;x+=2)
            if(map[x+y*64]==0)sites.Add((x,y));
        var order=sites.ToArray();rng.Shuffle(order);
        bool Place(bool pool,int width)
        {
            int height=pool?4:2;
            foreach(var (x,y) in order)
            {
                if(x<35 && x+width>29 || y<35 && y+height>29)continue;
                if(!Open(x-2,y-3,width+4,height+5))continue;
                if(pool && !Open(x-3,y-2,width+6,height+4))continue;
                var form=pool?(width==8?CaveForm.Pool:CaveForm.Spring):Choose(false);
                shape.Objects[0].Add(RoomObjectBytes.Make(1,pool?0xc8:0x5e,x,y,width==8?1:0));
                marks.Add(new(x,y,form,rng.Next(4)));
                Keep(x-2,y-3,width+4,height+5);
                return true;
            }
            return false;
        }
        if(!scripted)
        {
            int pools=wet?(detail+25)/36:dry?0:detail>=40?1:0;
            for(int i=0;i<pools;i++)
            {
                if(wet && i==0 && Place(true,8))continue;
                if(!Place(true,4))break;
            }
            int blocks=Math.Min((detail+10)/12,(sites.Count+54)/70);
            for(int i=0;i<blocks;i++)if(!Place(false,2))break;
        }

        // A cliff edge must have clear ground on one side and actual rock
        // on the other. This also finds the internal faces on rock islands.
        var edges=new List<(int X,int Y,CaveFace Face)>();
        int[] offsets=[1,-1,64,-64];
        for(int y=4;y<60;y++)for(int x=3;x<61;x++)
        {
            int k=x+y*64;
            if(map[k] is not (1 or 2 or 4 or >=0x10 and <=0x13))continue;
            foreach(int delta in offsets)
                if(map[k+delta]==0 && map[k+delta*2]==0 && map[k-delta]!=0)
                {
                    var face=delta switch {1=>CaveFace.West,-1=>CaveFace.East,64=>CaveFace.North,_=>CaveFace.South};
                    edges.Add((x,y,face));break;
                }
        }
        var shuffled=edges.ToArray();rng.Shuffle(shuffled);
        int count=Math.Min((detail+4)/6,Math.Max(2,edges.Count/10));
        foreach(var (x,y,face) in shuffled)
        {
            if(count==0)break;
            if(!Open(x-2,y-2,5,5,false))continue;
            marks.Add(new(x,y,Choose(true),rng.Next(4),face));
            Keep(x-3,y-3,7,7);count--;
        }

        var picture=original;
        if(marks.Any(m=>!m.Wall))
        {
            var fitted=room with {Shape=shape};
            var rendered=await GameEngine.Room(level.Id(cell),room.Header,shape);
            if(rendered?.ByTheGame==true && level.Draft.CheckPaths(cell,fitted,rendered.Attributes,false)==null &&
                marks.All(m=>HasBase(m,rendered.Attributes)))
                (room,picture)=(fitted,rendered);
            else marks.RemoveAll(m=>!m.Wall);
        }
        var art=new RoomRelief(motif,[],warped){Growth=marks.ToArray()};
        return (room with {Relief=marks.Count>0?art:null},picture);
    }

    internal static bool HasBase(CaveMark m,byte[] attributes)
    {
        if(m.Wall)return true;
        bool pool=m.Form is CaveForm.Pool or CaveForm.Spring;
        int width=m.Form==CaveForm.Pool?8:pool?4:2,height=pool?4:2;
        if(m.X<0 || m.Y<0 || m.X>64-width || m.Y>64-height)return false;
        for(int y=0;y<height;y++)for(int x=0;x<width;x++)
            if(attributes[m.X+x+(m.Y+y)*64]!=(pool?9:0x27))return false;
        return true;
    }

    internal static RoomRelief Retain(RoomRelief relief,RoomShape shape)
    {
        if(relief?.Growth is not {} prior)return relief;
        var kept=prior.Where(m=>m.Wall || shape.Objects[0].Any(o=>o.X==m.X && o.Y==m.Y &&
            RoomObjectBytes.Family(o)==1 && o.B2==(m.Form is CaveForm.Pool or CaveForm.Spring?0xc8:0x5e) &&
            RoomObjectBytes.SizeX(o)==(m.Form==CaveForm.Pool?1:0) && RoomObjectBytes.SizeY(o)==0)).ToArray();
        return kept.Length==prior.Length?relief:kept.Length==0?null:relief with {Growth=kept};
    }
    internal static Picture Preview(Picture picture,RoomRelief relief,int tick=110,HomeExit front=null,int phase=0,int[] motion=null)
    {
        var sample=new Picture(picture.Width,picture.Height);
        picture.Bgra.CopyTo(sample.Bgra,0);
        void Place(Triforge.Api.ModImage stamp,int x,int y)
        {
            var pixels=stamp.GetPixels();
            for(int i=0;i<pixels.Length;i++)
            {
                uint c=pixels[i];if(c==0)continue;
                int u=x+i%stamp.Width,v=y+i/stamp.Width;
                if((uint)u>=sample.Width || (uint)v>=sample.Height)continue;
                int j=(v*sample.Width+u)*4;
                sample.Bgra[j]=(byte)(c>>16);sample.Bgra[j+1]=(byte)(c>>8);sample.Bgra[j+2]=(byte)c;
            }
        }
        if(motion!=null && relief?.Home?.Valid==true)relief.Home.Draw(tick,Place,motion:motion);
        else relief?.Draw(tick,Place);
        front?.Draw(Place,phase);
        return sample;
    }
}
