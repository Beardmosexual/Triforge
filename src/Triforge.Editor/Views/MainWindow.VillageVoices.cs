using Triforge.Api;
using Avalonia;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    // All three roles draw without replacement from the same pool. The first
    // gives the voice, the second a passion, the third a personal habit.
    private sealed record Trait(string Name,string Hello,string Again,string Interest,string Story,string Quirk);
    private static readonly Trait[] Voices=[
        new("Warm","Come in out of the wind.","I kept a seat for you.","Baking","I tuck a plum in the last loaf. Nobody knows which one.","I bake an extra roll for whoever smells it first."),
        new("Curious","What lies past that bend?","Where did you go next?","Exploring","I draw a new map each spring. The creek keeps moving.","I name every bend in the road. Even the dull ones."),
        new("Shy","Oh! Hello there.","I'm glad you came back.","Birds","A wren nests in the eaves. She likes a quiet audience.","I rehearse my hellos on the hens each morning."),
        new("Proud","See that fine roof?","Still straight as an arrow!","Woodwork","I can cut a joint so snug it needs no nails.","I sign the underside of every stool I make."),
        new("Playful","Quick! Think of a fruit!","Still thinking of fruit?","Games","We race walnut shells in the gutter after a storm.","I keep a spare die in my sock for emergencies."),
        new("Patient","There's time. Come closer.","Take all the time you need.","Fishing","I lost a fine trout last week. We meet again tomorrow.","I throw my first catch back with a bit of advice."),
        new("Dreamy","Did the sky just wink?","The clouds missed you.","Stars","My favorite star appears just above the old chimney.","I draw tomorrow's dreams before bed."),
        new("Frugal","Mind the good floorboards.","Ah, a familiar face!","Mending","A torn coat tells you where a person has been.","I save bits of thread in a tiny blue jar."),
        new("Bold","You look ready for a dare!","Ready for another round?","Climbing","The best part of a hill is seeing the next one.","I always take the last two steps in a leap."),
        new("Superstitious","Good luck found you!","A second visit means luck.","Charms","A copper ring on a blue cord keeps bad dreams away.","I knock twice before opening a cupboard."),
        new("Studious","A visitor! Just a moment.","I found that passage!","Old books","I found a pressed fern inside a book about the sea.","I alphabetize my spices every rainy day."),
        new("Cheerful","Well met, bright eyes!","There you are!","Dancing","I teach the children a reel that ends in a great heap.","I dance while the kettle boils."),
        new("Careful","Steady on, friend.","Back safe and sound!","Herbs","Mint by the door keeps the whole house smelling sweet.","I count my spoons before I go to sleep."),
        new("Wry","Lost? I've been here years.","Lost again, I see.","Riddles","A riddle is a door with a trick for a handle.","I tell my worst jokes to the cabbages first."),
        new("Gentle","Walk softly, little boots.","Nice to see you again.","Bees","Bees know the hour a flower opens. I trust their clocks.","I whisper good night to the bees."),
        new("Restless","Going somewhere? Me too!","You beat me back!","Travel","I trade a story for a ride on any passing cart.","I pack a lunch even for a trip next door."),
        new("Diligent","One more stitch. There!","Just in time for a break.","Weaving","Our winter blankets have a river woven down the middle.","I finish every seam with one red stitch."),
        new("Gourmand","Have you eaten yet?","Hungry already?","Cooking","Toast the seeds before you grind them. Trust me.","I carry my own little spoon to every meal."),
        new("Nostalgic","You remind me of someone.","Ah, just like old times.","History","The first houses here had doors painted like the sky.","I save a stone from each place I've lived."),
        new("Observant","New tracks on the road!","I knew that footstep.","Wildlife","Foxes use our paths at dawn. Look for tiny paw prints.","I can tell my neighbors apart by their coughs."),
        new("Artistic","Hold still! Lovely colors.","My favorite model returns!","Painting","I get my green from nettles and my purple from berries.","I sketch faces on the bottoms of my pots."),
        new("Generous","Come share what I have.","I hoped you'd stop by.","Gardening","I grow twice the beans I need. The rest travel well.","I leave bundles of herbs on doorsteps."),
        new("Practical","Morning or night, we work.","What needs fixing today?","Tools","Oil your hinges before the first frost. You'll thank me.","I keep a spare hammer under my bed."),
        new("Whimsical","The wind told me your name.","The wind was right again!","Folklore","They say a moonlit puddle leads to a second sky.","I bow to mushrooms. You can never be sure.")
    ];
    private static readonly string[] GivenNames=("Ada Aldo Arin Aster Bea Bram Bryn Cora Corin Dew Della Edie Elio Fern Fenn Fia Gale Glen Hana Hugo Ivo Iris Jeb Jora Kit Lark Lina Lio Liv Mara Mina Moss Ned Nell Nora Nori Oren Opal Pippa Pip Quin Reed Rina Rook Rue Sable Sol Tansy Teo Tilda Una Vale Vera Wren Yara Zed").Split(' ');
    private static readonly SpriteId[] TownLooks=[SpriteId.KakarikoAdult,SpriteId.YoungSnitchLady,SpriteId.OldSnitchLady,
        SpriteId.SweepingLady,SpriteId.Innkeeper,SpriteId.MazeGameLady,SpriteId.ElderWife,SpriteId.RunningMan,SpriteId.MazeGameGuy];

    private static readonly string[] NightNames=("Vesper Thistle Moth Thorn Nix Silt Brume Echo Shade Morrow Flint Vell Veil Clove Rime Ember Dusk Cirrus Noct Ferris Flintlock Grisel Reedling Thornet Sylph Fen Cinder Soot Briar Umber Lumen Rueben Tarn Bell Beryl Nettle Mosskin Orra Vetch Zephyr Owl Cricket Yew Sedge Clink Mica Gloam").Split(' ');
    // These actors have complete standalone frames. Several other dark
    // residents depend on additional sprites or a room-specific backdrop.
    private static readonly SpriteId[] NightLooks=[SpriteId.PotionShop,SpriteId.BombShopGuy,
        SpriteId.DiggingGameGuy,SpriteId.BottleVendor,SpriteId.LostOldMan,SpriteId.Drunkard];
    private static readonly Trait[] NightVoices=[
        new("Watchful","Mind the loose shadow.","It followed you home.","Shadows","At noon the shadows here go out looking for feet.","My shadow sleeps in the spare bed."),
        new("Hushed","Shh. The jars can hear.","The jars missed you.","Bottling","I bottle the last light in a room. It keeps for years.","One of my jars still holds a summer morning."),
        new("Wistful","Did it rain over there?","You smell of rain.","Weather","When it rains over there, the wells here sing.","I keep a dry cup by the well for luck."),
        new("Patient","Close the door gently.","The moths know you.","Moths","My moths spin silver thread. I mend the moon with it.","I leave a thread tied to my door in the fog."),
        new("Wry","Still in one piece?","All your pieces, too!","Repairs","I patch cracked mirrors. Sometimes the faces get mixed.","I keep my good eye in a drawer."),
        new("Tender","Warm your hands here.","Your chair is warm.","Gardening","My roses grow down into the cellar. Watch for thorns.","I sing to the roots before I cut a bloom."),
        new("Dreamy","I dreamed of this visit.","Just as I dreamed.","Dreams","A dream climbs out of the chimney every night.","I sleep with my boots on in case I wake up elsewhere."),
        new("Solemn","Leave your echo outside.","I knew that echo.","Bells","Under the road is a bell for every empty house.","I have never heard my own bell ring.")
    ];

    private static VillagePerson NewVillager(EventBook book,int home,string map,PixelPoint p,string role,
        Random random,List<int> offers,string neighbor=null,bool night=false,string counterpart=null)
    {
        var people=book.Events.Where(e=>e.Villager!=null).Select(e=>e.Villager).ToList();
        var names=night?NightNames:GivenNames;
        int start=random.Next(names.Length);
        string name;
        int n=0;
        do
        {
            name=names[(start+n)%names.Length];
            int family=n++/names.Length;
            if(family>0)name+=" "+(family<=26?((char)('A'+family-1)).ToString():family.ToString());
        }while(people.Any(a=>a.Name==name));
        var pool=(night?NightVoices:Voices).ToArray();
        for(int tries=0;tries<32;tries++)
        {
            random.Shuffle(pool);
            if(!people.Any(a=>a.Traits is {Length:3} t &&
                t[0]==pool[0].Name && t[1]==pool[1].Name && t[2]==pool[2].Name))break;
        }
        var (voice,hobby,habit)=(pool[0],pool[1],pool[2]);
        var who=new VillagePerson(home,name,role,[voice.Name,hobby.Name,habit.Name],hobby.Interest,habit.Quirk);
        var ev=new ScriptEvent{Id=book.NewEventId(),Name=name+" · "+role,Map=map,X=p.X,Y=p.Y,Villager=who};
        var page=ev.Pages[0];
        page.Sprite=(int)(night?NightLooks[random.Next(NightLooks.Length)]:role=="Shopkeeper"?SpriteId.Shopkeeper:TownLooks[random.Next(TownLooks.Length)]);
        page.GameBehavior=false;page.Move=EventMove.Fixed;page.Stepping=false;
        if(neighbor!=null)
        {
            // A bounded idle routine keeps people beside the lane, even
            // when the player stands in their way for a long time.
            page.Move=EventMove.Route;
            page.Route=["Wait "+(60+home%60),p.X%2==0?"Face right":"Face left",
                "Wait 75","Face Link","Wait 100","Face down","Wait 120"];
        }
        page.Commands=HouseholdScript(who,voice,hobby,habit,offers,neighbor,night,counterpart,()=>random.Next(3));
        book.Events.Add(ev);
        return who;
    }

    // Also the exact template used to recognize untouched dialogue from
    // earlier projects. Reproduce it before offering to update a resident.
    private static List<EventCommand> HouseholdScript(VillagePerson who,Trait voice,Trait hobby,Trait habit,
        List<int> offers,string neighbor,bool night,string counterpart,Func<int> dayJob)
    {
        var c=new List<EventCommand>();
        string name=who.Name,role=who.Role;
        c.Add(EventCommand.Comment($"{role} · {string.Join(", ",who.Traits)} · {who.Interest}"));
        // Keep the prose in normal editable event commands. A and B belong
        // to this person, so two residents never share a conversation flag.
        void Say(string line)=>Tell(c,line);
        c.Add(new("if",null,2,0,1));
        Say(name+" - "+voice.Again);
        c.Add(new("else"));Say(name+" - "+voice.Hello);
        if(night && counterpart!=null)Say((who.Home%3) switch {
            0=>$"{counterpart} writes to me through the mirror. Is the ink still wet?",
            1=>$"Tell {counterpart} I found our missing key.",
            _=>$"{counterpart} dreams of this room. I dream of theirs."});
        c.Add(new("selfswitch",null,0,1));c.Add(new("end"));
        bool shop=offers.Count>0;
        string topic=shop?"How to buy":role=="Neighbor"?"Who lives here?":"Your work";
        string work=role switch {
            "Neighbor"=>$"{neighbor} lives right here. Try the front step.",
            "Shopkeeper"=>"Stand by an item and press A to buy it.",
            "Steward"=>"I keep the keys. The heavy ones are for the gate.",
            "Woodworker"=>"I fit the beams before the first snow.",
            "Caretaker"=>"I tend the lamps before each evening service.",
            _=>dayJob() switch {0=>"I keep our paths clear after storms.",1=>"I trade eggs for flour at the next house.",_=>"I mind the ovens on market days."}};
        if(night && !shop && neighbor==null)work=voice.Story;
        void Topics(string subject,string story)
        {
            c.Add(new("choices",$"\n{topic}\n{subject}\nGoodbye"));
            c.Add(new("when",null,0));Say(work);
            if(offers.Any(i=>i is 7 or 13))Say("Bring an empty bottle for bottled goods.");
            c.Add(new("when",null,1));Say(story);
            c.Add(new("selfswitch",null,1,2));c.Add(new("when",null,2));c.Add(new("end"));
        }
        c.Add(new("if",null,2,1,1));Topics("A secret",habit.Quirk);
        c.Add(new("else"));Topics(hobby.Interest,hobby.Story);c.Add(new("end"));
        return c;
    }
}
