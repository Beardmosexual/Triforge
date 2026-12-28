using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Modding;

internal sealed partial class FieldTerrain
{
    private static EventBook ShopBook;
    private static readonly Dictionary<int,(string Key,int Wares,int Gate)> ShopRooms=new();
    private const int NormalStock=200;
    private static int FriendPrice(int price)=>price-Math.Max(0,price/5);

    private static void RegisterShop(LocalPerson person,EventBook book)
    {
        var e=person.Actor;
        int room=e.Villager.Home;
        if(e.Map!=EventBook.MapKey(true,room) || !e.Pages.Any(p=>StockMenu(p.Commands)>=0))return;
        int mask=0;
        foreach(var item in book.Events.Where(a=>a.Map==e.Map).SelectMany(a=>a.Pages)
            .SelectMany(p=>p.Commands).Where(c=>c.Op=="displayware" && c.Arg(0) is >=7 and <=13))
            mask|=1<<item.Arg(0);
        var door=book.Events.FirstOrDefault(a=>a.ShopRecovery>0 && a.Map==EventBook.FieldKey(person.Home.Id) &&
            a.Pages.Any(p=>p.Commands.Any(c=>c.Op=="transfer" && c.Arg(0)==2 && c.Arg(1)==room)));
        ShopRooms[room]=(person.ShopKey,mask,door?.ShopRecovery??0);
    }

    private static bool ShopOpen(LocalPerson person)=>
        ShopRooms.TryGetValue(person.Actor.Villager.Home,out var shop) &&
        (shop.Gate==0 || MapEventRunner.Instance.Switch(shop.Gate));

    // A generated shop's own shelves only. This is also the cost the
    // engine tests and deducts, including when a project changes base prices.
    internal static int CounterPrice(int ware,int cost)=>
        cost>0 && player_is_indoors!=0 && ware is >=7 and <=13 && ShopBook==MapEventRunner.Instance.Book &&
        ShopRooms.TryGetValue(dungeon_room_index,out var shop) && (shop.Wares&(1<<ware))!=0 &&
        Game.Scripts.SavedValues.Has(shop.Key)?FriendPrice(cost):cost;

    // Recognize the generator's complete transaction, including its
    // ownership check. Never rewrite arbitrary player-authored costs.
    private static int StockMenu(List<EventCommand> cmds)
    {
        int i=cmds.FindIndex(c=>c.Op=="choices" && c.T=="Buy for 200?\nBuy\nPass");
        if(i<1 || i+11>=cmds.Count || cmds[i+1].Op!="when" ||
            cmds[i+2].Op!="if" || cmds[i+2].Arg(0)!=4 || cmds[i+2].Arg(1)!=NormalStock ||
            cmds[i+3].Op!="item" || cmds[i+4].Op!="if" || cmds[i+4].Arg(0)!=3 ||
            cmds[i+5].Op!="rupees" || cmds[i+5].Arg(0)!=-NormalStock ||
            cmds[i+6].Op!="text" || cmds[i+10].Op!="else" || cmds[i+11].Op!="text")return -1;
        return i;
    }

    private static void FriendStock(List<EventCommand> cmds)
    {
        int i=StockMenu(cmds);
        if(i<0)return;
        int deal=FriendPrice(NormalStock);
        // Only the ephemeral list for the current conversation may change.
        // The original script, stock, gate and successful-gift check stay put.
        int intro=i-1;
        if(cmds[intro].Op=="journal")intro--;
        if(intro<0 || cmds[intro].Op!="text" || !cmds[intro].T.Contains("200"))return;
        foreach(int j in new[]{intro,i-1,i,i+6,i+11}.Distinct())
        {
            var c=cmds[j].Copy();
            c.T=c.T.Replace("200",deal.ToString()).Replace("Two hundred even.","Friends' price.");
            cmds[j]=c;
        }
        cmds[i+2]=cmds[i+2].Copy();cmds[i+2].N[1]=deal;
        cmds[i+5]=EventCommand.ChangeRupees(-deal);
    }
}

internal static partial class TravelJournal
{
    internal static void ShopThanks(int seller,string name,string place,string helped)
    {
        var rows=Read();
        string prefix=$"tale/{seller}/{seller}/";
        for(int i=0;i<rows.Count;i++)
        {
            var n=rows[i];
            if(n.Id.StartsWith(prefix,StringComparison.Ordinal) && n.Title.EndsWith(" for sale",StringComparison.Ordinal))
                rows[i]=n with { Body=n.Body.Replace("for 200 rupees","for 160 rupees") };
        }
        Record(rows,new("shopfriend/"+seller,"A friend's price",name,place,
            $"{name} heard I helped {helped}. I get a fifth off at this shop. Even the special stock is 160 rupees now.",0,0,0));
        Game.Scripts.SavedValues.Set(Key,rows);
        Page.Reset();
    }
}
