using Triforge.Api;
using Triforge.Modding;
using Sign=Triforge.Modding.WorldAtlas.Sign;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    // Run without a client, real profile or asset bundle.
    internal static void GrottoMapRules(Action<string> log)
    {
        void Check(bool ok,string label)
        {
            if(!ok)throw new InvalidOperationException(label);
            log("PASS "+label);
        }
        var core=ModLoader.CoreFileData;var notes=ModLoader.EventsFileData;
        var a=core.Export();var b=notes.Export();int i=core.File,j=notes.File;
        try
        {
            core.Import(1,new());notes.Import(1,new());
            const string k="Grotto.1.25.18.54.820";
            var leads=new Dictionary<string,string>();
            WorldAtlas.Site Pin()=>FieldTerrain.GrottoPin(k,72,40,25,18,leads);
            Check(Pin()==null,"Hidden without a clue or discovery");
            core.Set(k+".Chamber",1);
            Check(Pin()==null,"A reserved type alone does not reveal a grotto");
            var n=new TravelJournal.Entry(k,"A song below","Fen","Lake","I heard singing.",0,0,0);
            notes.Set("VillageJournal.1",new List<TravelJournal.Entry>{n,n with{Filed=true},n with{Id="job/2"}});
            leads=TravelJournal.GrottoLeads();
            var hint=Pin();
            Check(hint.Kind==Sign.Rumor && hint.Name.StartsWith(n.Title) && leads.Count==1,
                "Heard clues use the matching journal title and deduplicate witnesses");
            Check(hint.Radius>0 && (hint.X!=25 || hint.Y!=18),"Approximate clue hides the real tile");
            Check(FieldTerrain.GrottoPin(k+"1",72,40,25,18,leads)==null,"Edited or moved site ignores stale clue");
            int count=0;
            foreach(int w in new[]{8,17,30,32,40,48,56,64,72,80,88,128,256})
            foreach(int h in new[]{13,32,56,72,88,256})
            for(int y=2;y<h-2;y++)for(int x=2;x<w-2;x++)
            {
                var s=FieldTerrain.SearchArea(w,h,x,y,"Test");
                if(s.X<0 || s.X>=w || s.Y<0 || s.Y>=h || s.Radius<3 ||
                    (s.X-x)*(s.X-x)+(s.Y-y)*(s.Y-y)>s.Radius*s.Radius)
                    throw new Exception("Search circle misses the site");
                count++;
            }
            Check(count>100000,"Search circles contain every tested entrance across "+count+" tiles");
            Check(hint==FieldTerrain.SearchArea(72,40,26,19,n.Title),"Equivalent tiles give the same lead");
            core.Set(k,true);
            foreach(var (kind,sign) in new[]{(0,Sign.Treasure),(1,Sign.Spring),(2,Sign.Tea),(3,Sign.Runes)})
            {
                core.Set(k+".Chamber",kind);
                var p=Pin();
                Check(p.Kind==sign && p.X==25 && p.Y==18 && p.Radius==0,sign+" replaces the clue at the stairs");
            }
            core.Set(k+".Solved",true);
            Check(Pin().Name.Contains("solved"),"Solved rune label");
            core.Import(2,new());notes.Import(2,new());leads=TravelJournal.GrottoLeads();
            Check(Pin()==null,"Another file does not inherit discoveries");
            core.Set(k,true);
            Check(Pin().Kind==Sign.Stairs,"Unvisited stairs do not roll a chamber");
            core.Set(k+".Loot",31);
            Check(Pin().Kind==Sign.Treasure,"A legacy treasure discovery keeps its marker");
        }
        finally {core.Import(i,a);notes.Import(j,b);}
    }
}
