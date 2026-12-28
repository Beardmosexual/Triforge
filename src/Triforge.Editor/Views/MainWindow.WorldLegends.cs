using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class Continent
    {
        internal int Legend;
    }
    internal sealed partial class ContinentWindow
    {
        internal readonly ComboBox Legends=new(){HorizontalAlignment=HorizontalAlignment.Stretch,
            ItemsSource=new[]{"Off","From world seed","Keeper of Names","The Drowned Crown","The Ash Bell","The Wild Hunt"},
            SelectedIndex=2};
    }

    private sealed record RealmTale(string Title,string Origin,string Token,string Verse,string Ending,string Omen);
    private sealed record Expedition(Address Site,string Name,int Found,bool Shield);
    private sealed record Quarry(Address Site,string Name,string Prize,int Slain,int Collected,string Band);
    private sealed partial class TownBoard
    {
        internal List<WorldBatch> Atlas;
        internal WorldTally Tally;
        private RealmTale Myth;
        private readonly Dictionary<District,string> Places=new(),Histories=new();
        private readonly Dictionary<District,ScriptEvent> Stones=new();
        private readonly Dictionary<District,List<PixelPoint>> Fallbacks=new();
        private readonly List<Quarry> Hunts=new();
        private readonly List<Expedition> Ruins=new();
        private Local Caller,Archivist;
        private District Hearth;
        private int FirstWord,Answer,Blessing;
        private int WorldSeed=>Atlas[0].Plan.Seed;
        private static RealmTale LegendOf(int theme,int seed,bool night)
        {
            string river=new[]{"Orra","Vey","Iven","Talla","Ester","Briar"}[(seed/5)%6];
            string founder=new[]{"Iria","Venn","Maud","Tarn","Edda","Orin"}[(seed/31)%6];
            return theme switch {
                2=>new("The Drowned Crown",$"Queen {founder} dammed the {river} to keep her crown dry. By dawn the fish were swimming through her windows.",
                    "Pearl","Join the drowned pearls. The river will remember its first course.",
                    "Water pours from the mouths of the stone fish. A crown of reeds drifts by.","water in a dry well"),
                3=>new("The Ash Bell",$"At the last siege {founder} rang the bronze bell until it melted. Each drop landed in a different valley.",
                    "Chime","Gather the lost chimes. Even the dead will hear the all clear.",
                    "The bell sounds once. Doors barred for a hundred years swing wide.","warm ash on a cold hearth"),
                4=>new("The Wild Hunt",$"The hunter {founder} caught the last star in a snare. The hounds have chased its light ever since.",
                    "Star","Find the scattered stars and the hunt will end at sunrise.",
                    "One by one the hounds lie down. Above the hills a new star opens its eye.","tracks that stop in midair"),
                _=>new("The Veil",night?$"When the rift opened, the Keeper of Names hid the name of {founder}. Each world remembers half.":
                    $"The Keeper of Names stole the name of {founder}. Even the ink vanished from the registers.",
                    "Seal","Bring the lost seals together. The stones will speak the hidden name.",
                    $"The stones whisper {founder}. In every house an empty chair is pulled up to the fire.","two shadows cast by one candle")};
        }
        private void WriteLegends(Local[] cast,int home)
        {
            var plan=Atlas[0].Plan;
            var rng=new Random(plan.Seed^0x13bac7);
            int theme=plan.Legend==1?1+rng.Next(4):plan.Legend-1;
            Myth=LegendOf(theme,plan.Seed,Atlas.Count>1);
            Hearth=fields.First(a=>a.Map.Id==home);
            var flags=new QuestFlags(book);
            int Flag(string name)=>flags.New(Myth.Title+" / "+name);
            FirstWord=Flag("Heard the call");Answer=Flag("Witness found");Blessing=Flag("Blessing restored");
            foreach(var area in fields)
            {
                int n=fields.IndexOf(area)%plan.Hubs.Length;
                string code=area.Map.Name.Split(" · ")[0];
                string name=plan.Sites?.Settlements.GetValueOrDefault(n);
                Places[area]=(area.Night?"Dark ":"")+(name==null?code:name+" ("+code+")");
                Histories[area]=History(area,n,theme);
            }
            var people=cast.Where(p=>p.Actor.RescuedFrom==0).ToArray();
            Caller=people.OrderBy(p=>p.At.Region!=Hearth).ThenBy(p=>p.At.Region.Night)
                .ThenBy(p=>p.Actor.Map!=p.At.Region.Key).ThenBy(p=>p.Actor.Id).FirstOrDefault();
            if(Caller!=null)
                Archivist=people.Where(p=>p.At.Region!=Caller.At.Region && p.Person.Home>0 && p.Actor.Map!=p.At.Region.Key)
                    .OrderBy(p=>p.At.Region.Night).ThenByDescending(p=>p.Shop)
                    .ThenByDescending(p=>Places[p.At.Region].Contains('(')).ThenBy(p=>rng.Next()).FirstOrDefault();
            // Store explicit facts, never an English description of an unplaced site.
            ChartRuins(flags,theme);
            PlanHunts(flags,rng,theme);
            foreach(var area in fields)
            {
                var floor=OpenGround(area);
                bool Clear(PixelPoint p)=>!book.Events.Any(e=>e.Map==area.Key &&
                    Math.Max(Math.Abs(e.X-p.X),Math.Abs(e.Y-p.Y))<=(e.Encounter!=null?3:e.RoadGate!=null?4:e.Discovery>0?3:1)) &&
                    !book.Events.Any(e=>e.Pages.Any(pg=>pg.Commands.Any(c=>c.Op=="transfer" && c.Arg(0)==3 &&
                        c.Arg(1)==area.Map.Id && c.Arg(2)==p.X && c.Arg(3)==p.Y)));
                var spot=floor.FirstOrDefault(Clear);
                if(spot==default)spot=Fallbacks[area].FirstOrDefault(Clear);
                if(spot==default)continue;
                floor.Remove(spot);
                var stone=new ScriptEvent{Id=book.NewEventId(),Map=area.Key,Name="Story stone · "+Places[area],
                    StoryStone=Blessing,X=spot.X,Y=spot.Y};
                var page=stone.Pages[0];
                page.Priority=EventPriority.Below;page.Through=true;page.Trigger=EventTrigger.Action;
                page.Sprite=-1;book.Events.Add(stone);Stones.Add(area,stone);
            }
            if(Caller==null && !Stones.ContainsKey(Hearth) && Stones.Count>0)Hearth=Stones.Keys.First();
            PlanReturns(cast,OpenGround);
            foreach(var (area,stone) in Stones)
            {
                var at=new Address(area,new(stone.X,stone.Y));
                var c=stone.Pages[0].Commands;
                c.Add(EventCommand.Comment(Myth.Title+" / "+Places[area]));
                If(c,Blessing);c.Add(new("fullheal"));Close(c);
                c.Add(new("choices","\nLocal tale\nRealm quest\nLeave"));
                c.Add(new("when",null,0));LocalTale(c,at,null);
                c.Add(new("when",null,1));QuestTale(c,at,null);
                c.Add(new("when",null,2));Close(c);
            }
        }

        private string History(District a,int n,int theme)
        {
            var map=Atlas[a.Night?1:0].Plan;
            int kind=map.ClimateOf(n);
            var rng=new Random(unchecked(WorldSeed*7919+n*1051+(a.Night?473:0)));
            string founder=new[]{"Ada","Pell","Yarrow","Fen","Enid","Jory","Moss","Ida","Sol","Dara","Nell","Corin"}[rng.Next(12)];
            string trade=kind switch {6 or 7=>"sand sifter",8 or 10=>"forester",11 or 15=>"stone carver",12 or 5=>"reed cutter",
                _ when map.Cells(n).Any(p=>map.Water.Contains(p))=>"boat builder",_=>"shepherd"};
            // A visitor hears about somebody who lived here. The witness gives
            // directions separately, so an anecdote never implies a quest marker.
            if(a.Night)return rng.Next(4) switch {
                0=>$"{founder} kept two ledgers. The one in the mirror showed tomorrow's sales. Easy money, until a child's coat turned up in the lost column.",
                1=>$"Our ferryman charged shadows half fare. {founder} laughed until one crossed alone and waited on the far bank for three days.",
                2=>$"My gran said you could hear the other town through a copper pot. {founder} tried six pots. On the seventh someone asked for the soup recipe.",
                _=>$"We used to nail the shutters closed at dusk. Then {founder} got locked out. You can still hear the third verse of what they sang to wake us."};
            return trade switch {
                "sand sifter"=>$"{founder} found a glass button in the sand every Tuesday. Took a year to catch the tailor burying them. He wanted the children to keep looking after the gold ran out.",
                "reed cutter"=>$"The first bridge was reeds tied with apron strings. {founder} got the goats across. The mayor went through up to his hat. Guess whose name went on the plaque.",
                "stone carver"=>$"{founder} cut a step too low for the courthouse. People sat there to argue their cases. By harvest nobody bothered going inside.",
                "forester"=>$"They paid {founder} by the tree. One winter the tally stopped at nine. I asked why. 'You try telling a child you felled the tree with their swing.'",
                "boat builder" when n%2==0=>$"When the river took the school, {founder} hauled the door out and built a punt around it. My mother learned her sums on the seat. The multiplication table is upside down.",
                "boat builder"=>$"At {Places[a]} we tap a hull before we launch. {founder} skipped it once. Halfway across, a very cross hen pecked her way out from under the bow.",
                _ when n%2==0=>$"{founder} sewed bells on the flock after losing three sheep. The wolves learned the tune. These days the bells hang on the dogs.",
                _=>$"A lamb came home wearing a wedding veil. {founder} called at every house twice before the bride admitted she'd climbed the fence to see the groom."};

        }
    }
}
