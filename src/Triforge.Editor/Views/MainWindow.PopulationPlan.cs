using Avalonia;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class ShapeWindow
    {
        private static EventPage EnemyPage(int type)=>new(){Sprite=type,GameBehavior=true,Trigger=EventTrigger.Call};
        private static string SiteTitle(int rank,int type,string title=null)=>
            (rank==4 && !string.IsNullOrWhiteSpace(title)?title:Grades[Math.Clamp(rank,0,4)])+" · "+SpeciesName((SpriteId)type);
        private static bool GeneratedSite(ScriptEvent e)
        {
            if(e.Encounter is not {DefeatSwitch:0,Escort:false} r || e.Pages.Count!=1)return false;
            var page=e.Pages[0];
            return e.Name==SiteTitle(r.Rank,page.Sprite,r.BossName) && PageJson(page)==PageJson(EnemyPage(page.Sprite));
        }
        private int[] _habitats;
        private SettlementSpace _settlement;
        private HashSet<PixelPoint> _floors,_roads;
        private void SurveyField()
        {
            var lower=SourceMap;var upper=SourceTop;
            _settlement=new(_width,_height);
            _habitats=new int[_width*_height];_floors=new();_roads=new();
            var obstacles=new HashSet<PixelPoint>();ReserveCrossings(obstacles);
            foreach(var (p,m) in _known)
            {
                if((m.Design!=null || m.Terrain=="structure") && (uint)p.X<_width && (uint)p.Y<_height && m.Tile==lower[p.Y,p.X])
                    _settlement.Building(p.X,p.Y);
                if(m.Ramp || m.Crossing!=null || m.Cascade!=null)obstacles.UnionWith(Around(p,1));
                if(VillageRoad(m))_roads.Add(p);
            }
            _settlement.Streets(_roads.Select(p=>(p.X,p.Y)));
            if(_w._project.Start is {Room:null} start && start.Map==_w._open.Id)
                obstacles.UnionWith(Around(new(start.X,start.Y),5));
            for(int y=1;y<_height-1;y++)for(int x=1;x<_width-1;x++)
            {
                var p=new PixelPoint(x,y);
                if(obstacles.Contains(p) || _settlement.Quiet(x,y))continue;
                var m=_known.GetValueOrDefault(p);
                if(m?.Surface>0 || m?.Stamp!=null || m?.WaterArt==true || m?.Plant>0 || upper[y,x]>=0 ||
                   m?.Detail>=0 || m?.Crown>=0 || m?.Design!=null || m?.Crossing!=null || m?.Cascade!=null)continue;
                if(m?.Terrain==null?!OpenSoil(lower[y,x]):m.Terrain!="wild:soil" && !_roads.Contains(p) && !Plateau(m))continue;
                _floors.Add(p);
            }
            foreach(var p in _floors)
            {
                var m=_known.GetValueOrDefault(p);
                int grade=m?.Biome??0;
                if(grade<=1)grade=SoilKind(lower[p.Y,p.X]);
                int forest=0,shore=0,road=0,ridge=0,dark=0,fen=0;
                foreach(var q in Around(p,3))
                {
                    if(!_known.TryGetValue(q,out var a))continue;
                    int w=Math.Max(Math.Abs(p.X-q.X),Math.Abs(p.Y-q.Y))<=1?3:1;
                    if(a.Terrain=="wild:tree")forest+=w;
                    if(Wet(a) || a.Cascade!=null)shore+=w;
                    if(VillageRoad(a))road+=w;
                    if(a.Rise>0 || a.Terrain=="auto:cliff")ridge+=w;
                    if(a.Biome is 10 or 11 or 12 or 15 || a.Terrain=="dark:pool")dark+=w;
                    if(a.Biome==14 || a.Plant is 20 or 23 or 24 or 25 or 26)fen+=w;
                }
                _habitats[p.Y*_width+p.X]=grade==14 || fen>=3?6:
                    grade is 10 or 11 or 12 or 15 || dark>=5?5:
                    grade is Marsh or Reeds or 37 || shore>=3?2:
                    grade is Sand or Dunes or 36 || lower[p.Y,p.X] is 1710 or 1767?4:
                    grade is Stone or Upland or 34 || m?.Rise>0 || ridge>=6?3:
                    grade is Woods or Glade || forest>=4?1:road>=3?7:0;
            }
        }

        private void Replan(bool keepClear=false,PixelPoint? pin=null)
        {
            if(_populationStatus==null || _restoreRoll==null)return;
            if(!keepClear)_removeOnly=false;
            _restoreRoll.Content=_removeOnly?"Return to placement":"Clear generated sites";
            if(_floors==null)SurveyField();
            _seed=(int)(WildSeed.Value??0);
            Population.Clear();ReplaceIds.Clear();
            var area=EncounterArea??new PixelRect(0,0,_width,_height);
            bool Inside(PixelPoint p)=>p.X>=area.X && p.Y>=area.Y && p.X<area.Right && p.Y<area.Bottom;
            _areaLabel.Text=(EncounterArea==null?"Whole field":"Selected area")+$"  ·  {area.Width} × {area.Height}";
            int power=PowerMode.SelectedIndex,mode=SpawnMode.SelectedIndex;
            BossCount.IsEnabled=EnhancedRate.IsEnabled=power==0;
            RespawnTime.IsEnabled=mode is 0 or 3;
            VisitChance.IsEnabled=mode!=1;
            int spacing=(int)EnemySpacing.Value,desired=(int)EnemyCount.Value;
            if(_worldSites!=null){
                int bosses=Math.Min(desired,(int)BossCount.Value);
                desired=bosses+_settlement.Budget(desired-bosses);
            }
            if(ReplaceSpawns.IsChecked==true || _removeOnly)
                foreach(var e in _w._book.Events)
                    if(e.Map==_w.OpenMapKey && Inside(new(e.X,e.Y)) && GeneratedSite(e) &&
                        (HabitatChoice.SelectedIndex==0 || e.Encounter.Habitat==Habitats[HabitatChoice.SelectedIndex-1]))
                        ReplaceIds.Add(e.Id);
            var busy=new HashSet<PixelPoint>();
            foreach(var e in _w._events)
            {
                if(e.Source is ScriptRef script && ReplaceIds.Contains(script.Id))continue;
                busy.UnionWith(Around(new(e.X,e.Y),e.Kind==EventKind.Start?5:2));
            }
            foreach(var e in _w._book.Events)
                if(e.Map==_w.OpenMapKey && e.Encounter!=null && !ReplaceIds.Contains(e.Id))
                    busy.UnionWith(Around(new(e.X,e.Y),spacing-1));
            int Region(PixelPoint p)=>_habitats[p.Y*_width+p.X];
            bool Open(PixelPoint p)=>Inside(p) && _floors.Contains(p) && !_veto.Contains(p) && !busy.Contains(p)
                && (_worldSites==null || _worldSites.Contains(p))
                && (AvoidRoads.IsChecked!=true || !_roads.Contains(p));
            bool Eligible(PixelPoint p)=>Open(p) && (HabitatChoice.SelectedIndex==0 || HabitatChoice.SelectedIndex-1==Region(p));
            int Distance(PixelPoint a,PixelPoint b)=>Math.Max(Math.Abs(a.X-b.X),Math.Abs(a.Y-b.Y));
            bool Apart(PixelPoint p)=>Population.All(e=>Distance(p,new(e.X,e.Y))>=spacing);
            int sitesWithBoss=0;
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var e in _w._book.Events)
                if(e.Map==_w.OpenMapKey && e.Encounter?.Rank==4 && !ReplaceIds.Contains(e.Id) && e.Pages.Count>0)
                    names.Add(Minibosses.Title(e.Encounter,e,e.Pages[0].Sprite));
            ScriptEvent Make(PixelPoint p)
            {
                int habitat=Region(p);
                int Roll(int salt)=>Noise(p.X,p.Y,6400+salt);
                var pool=Residents[habitat];
                int species=SpeciesChoice.SelectedIndex>0?(int)FieldRoster[SpeciesChoice.SelectedIndex-1]:(int)pool[Roll(1)%pool.Length];
                int rank=power-1;
                if(rank<0)rank=sitesWithBoss<(int)BossCount.Value?4:
                    Roll(2)%100<EnhancedRate.Value?1+Roll(3)%3:0;
                // A requested miniboss or a run of enhanced rolls must not
                // crowd every ordinary encounter off a small generated map.
                bool ordinary=_worldSites!=null && power==0 && rank!=4 && Population.Count-sitesWithBoss<2;
                if(ordinary)rank=0;
                int kind=mode==0?(rank==4?1:1+Roll(4)%3):mode;
                var rule=new FieldEncounter(rank,kind==1?100:(int)VisitChance.Value,kind==3?(int)RespawnTime.Value:0,
                    kind>=2 && SpeciesChoice.SelectedIndex==0?pool.Select(t=>(int)t).ToArray():null,Habitats[habitat]);
                if(!ordinary && TraitMode.SelectedIndex==1 && Roll(19)%100<TraitRate.Value)
                    rule=rule with {Traits=EncounterTraits.Roll(_seed,p.X,p.Y,habitat,rank,AllowWards.IsChecked==true)};
                else if(TraitMode.SelectedIndex==2)
                    rule=rule with {Traits=new((Hunt)TraitHunt.SelectedIndex,(Arm)TraitArm.SelectedIndex,
                        (Curse)TraitCurse.SelectedIndex,(Ward)TraitWard.SelectedIndex,(Build)TraitBuild.SelectedIndex,(Hue)TraitHue.SelectedIndex)};
                var site=new ScriptEvent{Map=_w.OpenMapKey,X=p.X,Y=p.Y,Encounter=rule,Pages=[EnemyPage(species)]};
                if(rank==4)
                {
                    string name=Minibosses.Generate(site.Map,p.X,p.Y,species,rule.Habitat,_seed,names);
                    site.Encounter=rule with {BossName=name};
                }
                site.Name=SiteTitle(rank,species,site.Encounter.BossName);
                return site;
            }
            void Add(ScriptEvent e){Population.Add(e);if(e.Encounter.Rank==4){sitesWithBoss++;names.Add(e.Encounter.BossName);}}
            string message=null;
            if(!_removeOnly)
            {
                foreach(var (p,e) in EnemyPins)if(Open(p) && Apart(p))Add(e);
                if(pin is {} position)
                {
                    if(!Eligible(position) || !Apart(position))message="Choose open ground in the selected habitat, away from protected sites.";
                    else{var e=Make(position);EnemyPins[position]=e;Add(e);message=SiteInfo(e);}
                }
                bool fight=power==5 || power==0 && sitesWithBoss<BossCount.Value;
                var candidates=_floors.Where(Eligible).Select(p=>(p,score:Noise(p.X,p.Y,6400)+
                    (Region(p)==0?0:1100)+(fight && Around(p,1).All(Open)?2800:0)-(_settlement.Fringe(p.X,p.Y)?6000:0)))
                    .OrderByDescending(k=>k.score).ThenBy(k=>k.p.Y).ThenBy(k=>k.p.X);
                foreach(var (p,_) in candidates)
                {
                    if(Population.Count>=desired)break;
                    if(!Apart(p))continue;
                    Add(Make(p));
                }
            }
            ApplyButton.IsEnabled=_removeOnly?ReplaceIds.Count>0:Population.Count>0;
            int spawners=Population.Count(e=>e.Encounter.Seconds>0);
            _populationStatus.Text=_removeOnly?$"Remove {ReplaceIds.Count} generated sites  ·  scripted events stay in place":
                $"Sites  {Population.Count}   ·   Spawners  {spawners}   ·   Minibosses  {sitesWithBoss}   ·   Replaced  {ReplaceIds.Count}   ·   one undo step";
            _hoverSite.Text=message??(Population.Count==0 && !_removeOnly?"No safe sites here. Try a larger area or a different habitat.":PopulationHint());
            DrawSites(EncounterArea);
        }
    }
}
