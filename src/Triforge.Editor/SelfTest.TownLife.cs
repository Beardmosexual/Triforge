using Triforge.Api;
using Triforge.Editor.Views;
using Triforge.Modding;

namespace Triforge.Editor
{
    internal static partial class SelfTest
    {
        // --town-stories with --continents --worldcampaign [--plus-rates]
        // or --darkworld --populated-pairs. The second run uses a throwaway
        // old-style conversation to check upgrades, custom text and undo.
        private static void TownStories(MainWindow w,RoomBook rooms,bool campaign,Action<string> log)
        {
            void Check(bool ok,string message){log((ok?"PASS ":"FAIL ")+message);if(!ok)throw new Exception(message);}
            var people=w.BookModel.Events.Where(e=>e.Villager!=null).ToList();
            var talk=people.Select(e=>e.Pages[0].Commands).ToList();
            bool Topic(List<EventCommand> c,string name)=>c.Any(x=>x.Op=="choices" && x.T.Contains(name));
            Check(people.Count>0 && talk.All(c=>Topic(c,"Goodbye") && !Topic(c,"A secret")),"Personal conversations replace stock topics");
            Check(talk.SelectMany(c=>c).Where(x=>x.Op=="text").All(x=>x.T.Split(["[2]","[3]"],StringSplitOptions.None)
                .All(row=>row.Length<=18) || x.T.StartsWith("You got me out")),"Dialogue stays in the three-line message box");
            foreach(var sale in talk.Where(c=>Topic(c,"Special stock")))
            {
                int grant=sale.FindIndex(c=>c.Op=="item");
                Check(grant>0 && sale[grant-1].Op=="if" && sale[grant-1].Arg(0)==4 && sale[grant-1].Arg(1)==200 &&
                    sale[grant+1].Op=="if" && sale[grant+1].Arg(0)==3 && sale[grant+2].Op=="rupees" && sale[grant+2].Arg(0)==-200,
                    "Offer checks money, then successful delivery before charging");
                if(campaign)Check((ReceiptId)sale[grant].Arg(0) is ReceiptId.Cape or ReceiptId.BugNet or ReceiptId.CaneOfByrna,
                    "Merchants cannot sell a guardian's tool");
            }
            if(campaign)
            {
                var guides=talk.Where(c=>Topic(c,"The guardians")).ToArray();
                var flags=rooms.Places.Where(p=>p.GuardianSwitch>0).Select(p=>p.GuardianSwitch).ToArray();
                Check(guides.Length>0 && guides.All(c=>flags.All(s=>c.Any(t=>t.Op=="if" && t.Arg(0)==0 && t.Arg(1)==s && t.Arg(2)==0))),
                    "Every guide follows the next surviving guardian");
                Check(w.BookModel.Events.SelectMany(v=>v.Pages).SelectMany(p=>p.Commands).Where(c=>c.Op=="text")
                    .All(c=>!c.T.Contains("Beat dungeon ") && !c.T.Contains("Entrance at ") && !c.T.Contains("Chest on light map")),
                    "No editor exit instructions in play");
                return;
            }
            var mushrooms=w.BookModel.Events.Where(e=>e.Pages.Any(p=>p.Sprite==(int)SpriteId.Mushroom)).ToArray();
            Check(mushrooms.Length>0 && mushrooms.All(e=>e.Pages.Count==4 && e.Pages[1].Switch1>0 &&
                e.Pages[1].Commands.Any(c=>c.Op=="switch" && c.Arg(0)==e.Pages[2].Switch1) &&
                talk.Any(c=>Topic(c,"About work") && c.Any(t=>t.Op=="rupees" && t.Arg(0)==200) &&
                    c.Any(t=>t.Op=="switch" && t.Arg(0)==e.Pages[3].Switch1))),"The named mushroom and its employer share the saved job flags");
            if(talk.Any(c=>c.Any(v=>v.Op=="if" && v.Arg(0)==3 && v.Arg(1)==(int)ItemId.IceRod)))
                Check(rooms.Rooms.Any(r=>rooms.Place(r.Place).Kind==Triforge.Modding.PlaceKind.Cave && r.Chests.Any(t=>t[0]==(int)ReceiptId.IceRod)),
                    "Every ice story has real cave loot");
            string current=w.BookModel.ToJson();
            var actor=people.First(p=>p.Villager.Home>0 && p.RescuedFrom==0 && p.Villager.Role!="Shopkeeper" && p.Map.StartsWith("room:"));
            var door=w.BookModel.Events.First(e=>e.Name.StartsWith("Enter · ") && e.Pages.Any(p=>p.Commands.Any(
                c=>c.Op=="transfer" && c.Arg(0)==2 && c.Arg(1)==actor.Villager.Home)));
            int id=w.World.Maps.Single(m=>EventBook.FieldKey(m.Id)==door.Map).Id;
            w.TestBook(b=>w.TestOlderResident(actor));
            string older=w.BookModel.ToJson();
            w.TestBook(b=>actor.Pages[0].Commands.Add(EventCommand.Say("My own words.")));
            string custom=w.BookModel.ToJson();
            Check(w.UpgradeStories(id)==0 && w.BookModel.ToJson()==custom,"One authored line protects the whole conversation");
            Pump(w.UndoStep(true));
            Check(w.BookModel.ToJson()==older && w.UpgradeStories(id)==1,"Update just the original conversation");
            string after=w.BookModel.ToJson();
            Check(w.UpgradeStories(id)==0 && w.BookModel.ToJson()==after,"Rerunning keeps jobs and actors intact");
            Pump(w.UndoStep(true));Check(w.BookModel.ToJson()==older,"One undo for the whole retrofit");
            Pump(w.UndoStep(false));Check(w.BookModel.ToJson()==after,"Redo restores the same jobs");
            Pump(w.UndoStep(true));Pump(w.UndoStep(true));
            Check(w.BookModel.ToJson()==current,"Restore the fresh town after the legacy fixture");
        }
    }
}

namespace Triforge.Editor.Views
{
    public sealed partial class MainWindow
    {
        internal void TestOlderResident(ScriptEvent e)
        {
            var who=e.Villager;
            var group=who.Traits.All(t=>Voices.Any(v=>v.Name==t))?Voices:NightVoices;
            var vs=who.Traits.Select(t=>group.Single(v=>v.Name==t)).ToArray();
            var other=PairedRoom(who.Home);
            string sibling=_book.Events.FirstOrDefault(p=>p.Map==EventBook.MapKey(true,other) &&
                p.Villager?.Home==other && p.RescuedFrom==0)?.Villager.Name;
            e.Pages[0].Commands=HouseholdScript(who,vs[0],vs[1],vs[2],[],null,group==NightVoices,sibling,()=>1);
        }
    }
}
