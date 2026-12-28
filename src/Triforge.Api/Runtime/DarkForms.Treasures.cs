using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;

namespace Triforge.Modding;

internal static partial class DarkForms
{
    // A campaign generated before charms has no pearl on its required route.
    // Give its optional Light World supply chests a second compartment in the
    // runtime book. Never rewrite the project, a story item or a key chest.
    internal static void AddLegacyTreasures(WorldBook world,EventBook script)
    {
        if(world.Start is not {Room:null} start)return;
        var home=world.Maps.FirstOrDefault(m=>m.Id==start.Map)?.Campaign;
        if(home==null || !world.Maps.Any(m=>m.Campaign?.Home==home.Home && m.Campaign.Dark))return;
        var fields=world.Maps.Where(m=>m.Campaign?.Home==home.Home && !m.Campaign.Dark)
            .Select(m=>EventBook.FieldKey(m.Id)).ToHashSet();
        var local=script.Events.Where(e=>fields.Contains(e.Map)).ToList();
        var rewards=local.SelectMany(e=>e.Pages).SelectMany(p=>p.Commands).ToList();
        if(rewards.Any(c=>c.Op=="charm"))return;
        var optional=local.Where(e=>e.Name?.StartsWith("Chest · ",StringComparison.Ordinal)==true &&
            e.Pages.Count==2 && e.Pages[0].Sprite==(int)SpriteId.PurpleChest &&
            e.Pages[0].Trigger==EventTrigger.Action && e.Pages[1].SelfSwitch=="A" &&
            e.Pages[0].Commands is [var prize,var done] && done.Op=="selfswitch" &&
            done.Arg(0)==0 && done.Arg(1)==1 && (prize.Op=="item" || prize.Op=="relic" && prize.Arg(2)==0))
            .OrderByDescending(e=>e.Map==EventBook.FieldKey(home.Home)).ThenBy(e=>e.Id).ToList();
        if(optional.Count==0)return;
        bool pearl=rewards.Any(c=>c.Op=="item" && c.Arg(0)==(int)ReceiptId.MoonPearl ||
            c.Op=="equip" && c.Arg(0)==(int)Equipment.MoonPearl && c.Arg(1)>0);
        var extras=new List<EventCommand>();
        if(!pearl)extras.Add(EventCommand.Give(ReceiptId.MoonPearl));
        extras.Add(new("charm",null,1));extras.Add(new("charm",null,2));
        for(int n=0;n<Math.Min(optional.Count,extras.Count);n++)
        {
            var e=optional[n];
            // The old A switch records the original prize. B records only the
            // bonus so that an already opened chest cannot give that prize twice.
            var bonus=new EventPage{SelfSwitch="A",Trigger=EventTrigger.Action,Sprite=(int)SpriteId.PurpleChest,
                FixedFacing=true,Stepping=false};
            for(int i=n;i<extras.Count;i+=optional.Count)bonus.Commands.Add(extras[i]);
            bonus.Commands.Add(new("selfswitch",null,1,1));
            e.Pages[0].Commands.AddRange(bonus.Commands);
            e.Pages[1].SelfSwitch="B";e.Pages.Insert(1,bonus);
        }
    }
}
