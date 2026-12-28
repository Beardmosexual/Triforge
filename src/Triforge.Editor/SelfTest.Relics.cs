using Triforge.Api;
using Triforge.Editor.Controls;
using Triforge.Editor.Engine;
using Triforge.Modding;
using static Triforge.ZeldaGame.Ram;
using Native=Triforge.ZeldaGame.Sprite;
using static Triforge.Modding.RelicKind;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    private static void RelicTest(string folder,Action<string> log)
    {
        void Check(bool test,string note)
        {
            log((test?"PASS ":"FAIL ")+note);
            if(!test)throw new InvalidOperationException(note);
        }
        int count=RelicShape.All.Length;
        var seen=new HashSet<RelicRoll>();
        for(int i=0;i<256;i++)
        {
            var kinds=new HashSet<RelicKind>();
            for(int k=0;k<count;k++)
            {
                var r=RelicRoll.Make(12345,k,i);
                if(!kinds.Add(r.Shape.Kind) || r!=RelicRoll.Make(12345,k,i) ||
                    r.Shape.Menu.Length>16 || r.Shape.Menu.Any(c=>c!=' ' && (c<'A' || c>'Z')) ||
                    r.Cost<0 || r.Delay<1 || r.Shape.Effect.Length>24)
                    throw new InvalidOperationException("Invalid draw "+r);
                seen.Add(r);
            }
        }
        Check(seen.Count>7500,$"256 complete runs, no repeated family per deck, {seen.Count} distinct rolls");
        var families=RelicShape.All.Select(s=>s.Icon).ToHashSet();
        Check(Enumerable.Range(-7,28).All(families.Contains),"All 20 tool icons, seven equipment groups and the pendant");
        Check(RelicRoll.Make(1,1,2)!=RelicRoll.Make(2,1,2) && RelicRoll.Make(1,1,2)!=RelicRoll.Make(1,1,3),
            "Both world and game file contribute");
        var t=GameEngine.Run(()=>
        {
            var keep=g_ram.ToArray();
            var icons=new List<uint[]>();
            var store=ModLoader.CoreFileData;
            var original=store.Export();
            int file=store.File;
            var events=ModLoader.EventsFileData;
            var previous=events.Export();int eventFile=events.File;
            var oldSeed=Game.Random.Seed;
            var oldState=Game.Random.State;
            var items=new List<ModItemType>();
            try
            {
                store.Import(1,new());
                events.Import(1,new());
                Game.Random.Seed=6745;
                for(int k=0;k<count;k++)
                {
                    var c=new EventCommand("relic",null,101,k,k+1);
                    string msg=Relics.Give(c);
                    var it=Game.Items.Mods.Owned.Last();
                    var r=RelicRoll.Make(101,k,6745,k+1);
                    Check(it.Name==r.Shape.Menu && (k>=(int)Blade?msg.Contains("Equipped in Gear"):msg==r.Message) && it.MagicCost==r.Cost && it.Cooldown==r.Delay &&
                          it.Icon.Width==16 && it.Icon.Height==16 && it.Icon.GetPixels().Count(p=>p!=0)>16,
                        $"Menu and award {r.Shape.Name} · {r.Trait} · {r.Cost} MP");
                    items.Add(it);icons.Add(it.Icon.GetPixels());
                }
                Relics.Give(new EventCommand("relic",null,101,0,1));
                Check(Game.Items.Mods.Owned.Count==count,"Giving the same draw twice does not duplicate it");
                Game.Items.Mods.Equip(items[4]);
                var state=System.Text.Json.JsonSerializer.Serialize(store.Export());
                store.Import(2,new());
                Game.Random.Seed=84686;
                Relics.Clear();
                Check(Game.Items.Mods.Owned.Count==0 && Game.Items.Mods.Equipped==null,"Separate game file starts empty");
                Relics.Give(new EventCommand("relic",null,101,4,5));
                Check(items[4].Icon.GetPixels().SequenceEqual(Relics.GearIcon(RelicRoll.Make(101,4,84686,5)).GetPixels()),
                    "Another file uses its own roll for a known item");
                store.Import(1,System.Text.Json.JsonSerializer.Deserialize<Dictionary<string,System.Text.Json.JsonElement>>(state));
                Relics.Clear();
                Check(Game.Items.Mods.Owned.SequenceEqual(items) && Game.Items.Mods.Equipped==items[4] &&
                    items.Select((it,k)=>it.Icon.GetPixels().SequenceEqual(icons[k]) &&
                    it.MagicCost==RelicRoll.Make(101,k,6745,k+1).Cost && it.Cooldown==RelicRoll.Make(101,k,6745,k+1).Delay).All(ok=>ok),
                    "Save state restores ownership, equipped item, icons, costs and cooldowns despite a changed seed");
                // A disposable indoor floor in the test engine. Do not tick
                // native AI, so projectile timing and coordinates are exact.
                main_module_index=7;submodule_index=0;player_is_indoors=1;
                Array.Clear(g_ram,0x12000,0x2000);
                Game.Link.X=160;Game.Link.Y=154;Game.Link.Floor=0;
                link_health_capacity=link_health_current=80;
                for(int k=0;k<16;k++)sprite_state[k]=0;
                Sprite Put(int k,SpriteId id,int x)
                {
                    sprite_state[k]=0;_ = ActorTable.At(k);
                    sprite_type[k]=(byte)id;
                    Native.SpritePrep_LoadProperties(k);
                    sprite_state[k]=9;
                    var actor=ActorTable.At(k);
                    actor.X=x;actor.Y=160;actor.Floor=0;actor.Health=60;actor.Invincible=false;
                    return actor;
                }
                var input=new ItemUse{Facing=Facing.Right,X=160,Y=154};
                void Cast(RelicKind kind)
                {
                    input.Item=items[(int)kind];input.Item.Use(input);
                }
                void Step(int frames)
                {
                    for(int i=0;i<frames;i++)Relics.Frame(true);
                }
                Check(Game.Items.Mods.Tools.SequenceEqual(items.Take((int)Blade)),"Only active relics occupy Y slots");
                var kinds=Enumerable.Range((int)Blade,8).Select(i=>(RelicKind)i).ToArray();
                Check(kinds.All(k=>Relics.Wearing(k)==items[(int)k]),"All eight slots equip independently");
                Check(kinds.All(k=>items[(int)k].MagicCost==0),"All eight slots report zero MP");
                store.Set("ModItems.Equipped",items[(int)Blade].FullId);Relics.Clear();
                Check(Game.Items.Mods.Equipped==null && Relics.Wearing(Blade)==items[(int)Blade],"A legacy equipped sword moves off Y");
                Game.Items.Mods.Equip(items[4]);
                Game.Items.Mods.Equip(items[(int)Boots]);
                Check(Game.Items.Mods.Equipped==items[4],"Wearables cannot displace a tool");
                var page=Relics.EquipmentPage;
                Relics.ReopenGear();
                var panel=Relics.GearPicture();Png.Write(Path.Combine(folder,"wardrobe.png"),panel.Pixels,panel.Width,panel.Height);
                page.Update(Buttons.A,Buttons.A);
                Check(Relics.Wearing(Blade)==null && Relics.Wearing(Shield)!=null,"Remove just the sword");
                var choices=events.Export();
                events.Import(2,new());store.Import(2,new());Relics.Clear();
                Check(!page.IsShown && Relics.Wearing(Blade)==null,"No equipment leaks into a second file");
                store.Import(1,System.Text.Json.JsonSerializer.Deserialize<Dictionary<string,System.Text.Json.JsonElement>>(state));
                events.Import(1,choices);Relics.Clear();
                Check(Relics.Wearing(Blade)==null && Relics.Wearing(Shield)!=null,"Empty slots survive save and reload");
                page.Update(Buttons.A,Buttons.A);
                Relics.Give(new EventCommand("relic",null,5678,9200,(int)Blade+1));
                Relics.ReopenGear();
                page.Update(Buttons.X,Buttons.X);page.Update(Buttons.A,Buttons.A);
                var alternate=Relics.Wearing(Blade);
                Check(alternate!=null && alternate!=items[(int)Blade] && Game.Items.Mods.Equipped==items[4],"Swap two sword rolls without changing Y");
                Relics.Clear();
                Check(Relics.Wearing(Blade)==alternate,"Keep the preferred roll on the next map");
                int mp=Game.Link.Magic;
                link_direction_facing=6;button_mask_b_y=0;button_b_frames=0;Step(1);
                button_mask_b_y=0x80;Step(1);button_mask_b_y=0;
                Check(Relics.TriggersAt(Blade)>0,"A sword swing triggers the arc");
                link_health_current-=4;Step(1);Check(Relics.TriggersAt(Mail)>0,"Damage triggers thorns");
                link_state_bits|=0x80;Step(1);link_state_bits=0;
                Check(Relics.TriggersAt(Gloves)>0,"A lift triggers Iron Grip");
                link_is_running=1;link_dash_ctr=1;Step(1);link_is_running=0;
                Check(Relics.TriggersAt(Boots)>0,"Dashing triggers Thunder Boots");
                link_player_handler_state=4;Game.Link.X++;Step(1);link_player_handler_state=0;Game.Link.X--;
                Check(Relics.TriggersAt(Fins)>0,"Swimming launches a wave");
                Relics.Clear();Put(0,SpriteId.Octorok,201);Step(31);
                Check(Relics.TriggersAt(Pearl)>0,"Nearby foe triggers Lunar Pearl");
                Relics.Clear();var missile=Put(1,SpriteId.OctorokRock,178);missile.VelocityX=-30;missile.VelocityY=0;Step(1);
                Check(!missile.Exists && Relics.TriggersAt(Shield)>0,"Gale Shield catches a frontal shot");
                Check(Game.Link.Magic==mp && Game.Items.Mods.Equipped==items[4],"Automatic effects preserve MP and Y");
                foreach(var kind in kinds)if(kind!=Pendant)Relics.ChangeGear(kind,null);
                for(int i=0;i<(int)Blade;i++)
                {
                    Relics.Clear();Put(0,SpriteId.Octorok,183);Put(1,SpriteId.Octorok,218);
                    Cast((RelicKind)i);Step(92);
                }
                Check(true,"All 25 active tools cast through registered item Use and 92 effect frames");
                Relics.Clear();
                var a=Put(0,SpriteId.Octorok,193);var b=Put(1,SpriteId.Octorok,224);
                Cast(LightArrow);Step(14);
                Check(a.Health<60 && b.Health<60,"Light arrows pierce both targets");
                Relics.Clear();a=Put(0,SpriteId.Octorok,194);
                Cast(IceArrow);Step(12);
                Check(a.IsFrozen,"Ice arrows freeze a live enemy");
                Relics.Clear();a=Put(0,SpriteId.Octorok,195);
                Cast(IceBoomerang);Step(16);
                Check(a.IsFrozen,"Ice boomerang freezes a live enemy");
                Relics.Clear();a=Put(0,SpriteId.Octorok,196);
                Cast(WindRod);Step(12);
                Check(a.X>196,"Wind pushes a target away");
                Relics.Clear();a=Put(0,SpriteId.Octorok,196);
                Cast(StoneRod);Step(16);
                Check(a.State==SpriteState.Stunned,"Stone binds the target");
                Relics.Clear();a=Put(0,SpriteId.Octorok,194);b=Put(1,SpriteId.Octorok,228);
                Cast(TameRod);Step(55);
                Check(a.HasLostLink && b.Health<60,"A tamed enemy attacks the second enemy");
                Relics.Clear();a=Put(0,SpriteId.Octorok,206);
                var shot=Put(1,SpriteId.OctorokRock,178);shot.VelocityX=-30;shot.VelocityY=0;
                Step(13);
                Check(!shot.Exists && a.Health<60,"Owned pendant reflects an incoming rock into a foe");
                shot=Put(1,SpriteId.OctorokRock,178);shot.VelocityX=30;shot.VelocityY=0;Step(3);
                Check(shot.Exists,"An outbound shot is left alone");
                Relics.Clear();a=Put(0,SpriteId.Octorok,193);a.Floor=1;
                Cast(LightArrow);Step(14);
                Check(a.Health==60,"No hit on another floor");
                a.Floor=0;Relics.Clear();
                for(int y=0;y<64;y++)g_ram[0x12000+y*64+22]=1;
                Cast(LightArrow);Step(14);
                Check(a.Health==60,"A wall blocks a light arrow");
                return icons;
            }
            finally
            {
                Relics.Clear();
                store.Import(file,original);
                events.Import(eventFile,previous);
                Game.Random.Seed=oldSeed;Game.Random.State=oldState;
                Array.Copy(keep,g_ram,keep.Length);
            }
        });
        Pump(t);
        using var bitmap=Bitmaps.From(Bitmaps.Sheet(t.Result,6));
        bitmap.Save(Path.Combine(folder,"gear.png"));
        log("OK relics");
    }
}
