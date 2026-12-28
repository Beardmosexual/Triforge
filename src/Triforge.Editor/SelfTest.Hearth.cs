using Avalonia.Controls;
using Avalonia.Interactivity;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;
using Triforge.Editor.Controls;
using Triforge.Modding;
using Triforge.ZeldaGame;
using static Triforge.ZeldaGame.Ram;
using Buttons=Triforge.Api.Buttons;

namespace Triforge.Editor;
internal static partial class SelfTest
{
    private static void HearthTest(MainWindow w,string folder,string assets,Action<string> log)
    {
        void Check(bool ok,string label){log((ok?"PASS ":"FAIL ")+label);if(!ok)throw new Exception(label);}
        w.DecorModel.Depth.Clear();
        var operation=w.ShapePaint("Structures");Pump(Task.Delay(150));var d=w.Shapes;Pump(d.Pending);
        d.Housing.SelectedIndex=3;d.MakeHomes.IsChecked=true;d.Storeys.SelectedIndex=0;d.Shape.SelectedIndex=1;
        void Lot(int kind,int x,int y,int a,int b)
        {
            d.HouseTool.SelectedIndex=kind;
            d.CanvasMap.TestPress(new(x,y),false);d.CanvasMap.TestDrag(new(a,b));d.CanvasMap.TestRelease(new(a,b));
            Pump(d.Pending);
        }
        Lot(0,1,5,7,9);Lot(0,17,17,23,21);Lot(1,10,5,16,9);
        Pump(Task.Delay(220));Snap(d,Path.Combine(folder,"housing.png"));
        var before=w.TestRoomsJson;
        d.ApplyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump(operation);Pump(Task.Delay(140));
        var saved=w.TestRoomsJson;
        var book=RoomBook.FromJson(saved);
        var roles=book.Rooms.Where(t=>t.Cottage>0).Select(t=>t.Cottage).Order().ToArray();
        Check(roles.SequenceEqual(new[]{1,2,3}),"Starter, vacant cottage and shop created together "+string.Join(",",roles));
        Pump(w.UndoStep(true));Check(w.TestRoomsJson==before,"Undo starter, shop and sale");
        Pump(w.UndoStep(false));Check(w.TestRoomsJson==saved,"Redo all three roles");
        Check(w.Save(),"Save test copy");
        var reload=new MainWindow(new GameDataChoice("Test","",assets)){Width=1400,Height=860};
        reload.Show();Pump(reload.Ready);Pump(reload.Open(reload.OpenNode));
        Check(reload.TestRoomsJson==saved,"Reopen all roles and doorways");
        reload.Close();
        var home=book.Rooms.Single(t=>t.Cottage==1);
        var room=GameEngine.Room(home.Id,w.PropsModel.Header(home.Id),w.RoomModel.Get(home.Id));Pump(room);
        foreach(int state in new[]{0,1,7})
        {
            var image=CaveGrowth.Preview(room.Result.Picture,home.Relief,front:new HomeExit(128,192));
            MainWindow.PreviewHearth(image,state==0?2:1,state==7?7:0);
            using var png=Bitmaps.Crop(image,16,16,224,224);
            SavePng(png,Path.Combine(folder,"cottage-"+state+".png"));
        }
        var images=new List<(string,FieldInk)>();
        var world=WorldBook.FromJson(w.TestWorldJson());
        var script=w.BookModel;
        var sim=GameEngine.Run(()=>{
            var snapshot=ZeldaRtl.CaptureState();
            var runner=MapEventRunner.Instance;var previous=runner.Book;
            try
            {
                runner.Use(script);Hearth.BindRooms(book);
                var field=world.Maps.First();
                var tiles=field.GetTiles();
                var marks=new Dictionary<int,FieldTerrain.Mark>();
                for(int y=2;y<field.Height-2;y++)for(int x=2;x<field.Width-2;x++)
                    marks[y<<16|x]=new(tiles[y*field.Width+x],0,"wild:soil","");
                var terrain=new FieldTerrain.Book{Depth=new(){[$"{0x100000+field.Id}/0/{field.Width}/{field.Height}"]=marks}};
                Hearth.BindFields(world,script,terrain);
                Check(Hearth.Houses.Count==3,"Recognize all three actual linked buildings "+Hearth.Houses.Count);
                Check(Hearth.Plants.TryGetValue(field.Id,out var crops) && crops.Count>=4,"Plants on open ground, away from event cells");
                Check(crops.All(a=>crops.All(b=>a==b || Math.Abs(a.X-b.X)+Math.Abs(a.Y-b.Y)>=6)),"Separated harvests");
                var first=Hearth.Houses.Single(h=>h.Role==1);var sale=Hearth.Houses.Single(h=>h.Role==2);
                var shop=Hearth.Houses.Single(h=>h.Shop);
                Check(Hearth.Owned(first) && !Hearth.Owned(sale) && !Hearth.Owned(shop),"Only starter is free");
                Game.Link.MaxHealth=80;Game.Link.Health=16;Game.Link.Magic=0;
                string map=null;
                void In(Hearth.Address house,int x=9,int y=10)
                {
                    main_module_index=7;submodule_index=0;player_is_indoors=1;flag_is_link_immobilized=0;
                    dungeon_room_index=(ushort)house.Room;
                    link_x_coord=(ushort)((house.Room&15)*512+x*8-8);
                    link_y_coord=(ushort)(Game.World.Rooms.WorldY((RoomId)house.Room,0)+y*8-16);
                    Game.Graphics.BeginFrame();map=MapEventRunner.MapNow();Hearth.Frame(map,true);
                }
                void Key(Buttons b)=>Hearth.Menu.Update(b,0);
                void Pic(string name)=>images.Add((name,Hearth.Menu.Picture()));
                foreach(var (x,y) in Hearth.Fixtures)
                    for(int v=y-1;v<=y;v++)for(int u=x-1;u<=x;u++)Set_dung_bg2_attr_table(v*64+u,0);
                In(sale);Game.Link.Rupees=0;Hearth.Buy(sale);
                Check(Get_dung_bg2_attr_table(9*64+8)==1 && Get_dung_bg2_attr_table(16*64+9)==0,"Only the sale sign and pot are solid before upgrades");
                Check(!Hearth.Owned(sale),"Reject insufficient funds");
                Game.Link.Rupees=900;Key(Buttons.Right);Key(Buttons.Right);Key(Buttons.A);Pic("sale");
                Check(Game.Link.Rupees==900,"Confirm before spending");
                Key(Buttons.B);Check(!Hearth.Owned(sale),"Cancel purchase");
                Key(Buttons.A);Key(Buttons.A);Hearth.Buy(sale);
                Check(Hearth.Owned(sale) && Game.Link.Rupees==900-sale.Price,"Buy vacant cottage exactly once");
                Key(Buttons.Right);Key(Buttons.A);Key(Buttons.A);Hearth.Install(sale,0);Pic("decor");
                Check(Hearth.Fitted(sale,0) && !Hearth.Fitted(first,0) && Game.Link.Rupees==865-sale.Price,"Install once in one home");
                In(first,16,22);Hearth.Cook(0);Check(Hearth.Bag.Dishes[0]==0,"Cooking requires the pot");
                In(first);Key(Buttons.Right);Pic("cooking");Key(Buttons.A);
                Check(Hearth.Bag.Dishes[0]==1 && Hearth.Bag.Basket[0]==1 && Hearth.Bag.Basket[1]==1,"Cook garden soup with mint and carrot");
                Key(Buttons.Left);Key(Buttons.A);Check(Game.Link.Health==32 && Hearth.Bag.Dishes[0]==0,"Carry and eat soup for two hearts");
                var missing=Hearth.Cook(2);Check(missing.Contains("Fish") && Hearth.Bag.Basket[0]==1,"No lost ingredients on failure");
                int cash=Game.Link.Rupees;Hearth.Shop(0);Hearth.Buy(shop);
                Check(Game.Link.Rupees==cash,"Reject remote shops and sales");
                In(shop);Key(Buttons.Left);Pic("provisions");
                for(int i=0;i<5;i++)for(int j=0;j<5;j++)Hearth.Shop(i);
                Check(Game.Link.Rupees==cash-5*Hearth.Prices.Take(5).Sum(),"Buy the five ingredients at posted prices");
                int old=Hearth.Bag.Basket[0];Hearth.Bag.Basket[0]=99;cash=Game.Link.Rupees;Hearth.Shop(0);
                Check(Game.Link.Rupees==cash,"No charge with a full basket");Hearth.Bag.Basket[0]=old;
                Hearth.Shop(5);Hearth.Shop(5);
                Check(Hearth.Bag.Flute && Game.Link.Rupees==cash-160,"One home ocarina, one payment");
                In(first);Hearth.Install(first,1);Hearth.Install(first,2);
                foreach(int i in Enumerable.Range(0,6))Hearth.Cook(i);
                Check(Hearth.Bag.Dishes.SequenceEqual(new[]{1,1,2,1,1,2}),"Six recipes and a free third portion with spices");
                Hearth.Eat(2);Game.Link.Health-=8;Hearth.Frame(map,true);Check(Game.Link.Health==52,"Armor halves an eight-point hit");
                Hearth.Eat(1);int magic=Game.Link.Magic;
                for(int i=0;i<60;i++){Game.Graphics.BeginFrame();Hearth.Frame(map,true);}
                Check(Game.Link.Magic==magic+2 && Hearth.Bag.Seconds==59,"Magic flow ticks in gameplay");
                Pic("meals");Hearth.Eat(5);var patch=crops.First();int prior=Hearth.Bag.Basket[patch.Food];
                Check(Hearth.Gather(patch) && !Hearth.Gather(patch) && Hearth.Bag.Basket[patch.Food]==prior+2,"Harvest bonus and regrowth guard");
                Check(Hearth.MonsterFood((int)SpriteId.Crab,12,0)==3 && Hearth.MonsterFood((int)SpriteId.Tektite,4,0)==4 &&
                    Hearth.MonsterFood((int)SpriteId.Moblin,45,0)<0 && Hearth.MonsterFood((int)SpriteId.Moblin,45,2)==2,"Monster diet, chance and rank");
                Hearth.Reset();In(sale);
                Check(Hearth.Owned(sale) && Hearth.Fitted(sale,0) && Hearth.Fitted(first,2) && Hearth.Bag.Flute && !Hearth.Ready(patch.Key)
                    && Hearth.Bag.Dishes[2]==1 && Hearth.Bag.Effect==4,"Reload ownership, furniture, ocarina, meals, buff and harvest timer");
                Check(Get_dung_bg2_attr_table(16*64+9)==1,"Installed planter stands on the floor");
                Key(Buttons.Right);Key(Buttons.Right);Pic("homes");
                In(first,22,21);Game.Link.Health=16;Game.Link.Magic=0;
                Check(Hearth.Interact(map) && Game.Link.Health==80 && Game.Link.Magic==Game.Link.Limits.MaxMagic,"Breakfast table restores both meters");
                Check(WorldBook.Apply(assets) && WorldBook.WorldOf(first.Field)!=null && Hearth.Houses.Count==3,"Register saved field and linked addresses in the runtime");
                var target=WorldBook.WorldOf(first.Field);
                Game.World.ModWorlds.Pend(target,0,3,3);
                ModHost.World.ModWorld.TakePendingExit();
                ModHost.World.ModWorld.TakeArrivalFacing();
                main_module_index=9;submodule_index=0;player_is_indoors=0;link_player_handler_state=0;
                link_auxiliary_state=0;flag_is_link_immobilized=0;link_item_flute=0;Hearth.Bag.Flute=false;
                map=MapEventRunner.MapNow();Game.Graphics.BeginFrame();Hearth.Frame(map,true);
                Hearth.BindFields(world,script,terrain);
                var wild=Hearth.Plants[first.Field].First(o=>Hearth.Ready(o.Key));
                link_x_coord=(ushort)(wild.X*16);link_y_coord=(ushort)(wild.Y*16-8);
                int was=Hearth.Bag.Basket[wild.Food];
                Hearth.Frame(map,true);Hearth.Frame(map,true);
                Check(Hearth.Bag.Basket[wild.Food]==was+2 && !Hearth.Ready(wild.Key),"Walking over a field plant collects it just once");
                Check(!Hearth.CanFly(first.Field,first) && !Hearth.CanFly(first.Field,shop),"No free travel without a song or to a shop");
                Hearth.Bag.Flute=true;
                Check(Hearth.CanFly(first.Field,first) && !Hearth.CanFly(first.Field,first with {Dark=true}),"Ocarina respects the world boundary");
                Key(Buttons.Right);Key(Buttons.Right);Key(Buttons.A);Key(Buttons.B);Hearth.Frame(map,true);
                Check(main_module_index==9,"Cancel before takeoff");
                Key(Buttons.A);Hearth.Frame(map,true);
                int expected=target.AddExit(0,first.X,first.Y).Number;
                Check(main_module_index==15 && saved_module_for_menu==8 && ModHost.World.ModWorld.TakePendingExit()==expected &&
                    ModHost.World.ModWorld.TakeArrivalFacing()==(int)Facing.Down*2,"Hearth triggers native travel to the same landing as leaving home");
                return true;
            }
            finally
            {
                Game.Scripts.SavedValues.Remove(Hearth.Storage);Hearth.Reset();Game.Graphics.BeginFrame();
                if(previous!=null)runner.Use(previous);ZeldaRtl.RestoreState(snapshot);
            }
        });Pump(sim);
        foreach(var (name,g) in images)
        {
            var pic=new Picture(g.Width,g.Height);
            for(int i=0;i<g.Pixels.Length;i++)
            {
                var c=g.Pixels[i];pic.Bgra[4*i]=(byte)(c>>16);pic.Bgra[4*i+1]=(byte)(c>>8);
                pic.Bgra[4*i+2]=(byte)c;pic.Bgra[4*i+3]=255;
            }
            using var b=Bitmaps.From(pic);SavePng(b,Path.Combine(folder,name+".png"));
        }
    }
}
