using System;
using System.Collections.Generic;
using Triforge.Api;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Modding;

internal sealed partial class FieldTerrain
{
    private enum Chamber { Treasure, Spring, Dealer, Runes }
    private sealed class Visit(Cache site,Chamber kind,int order)
    {
        internal readonly Cache Site=site;
        internal readonly Chamber Kind=kind;
        internal readonly int File=ModLoader.CoreFileData.File;
        internal readonly int Order=order;
        internal int Progress,Last=-1,Flash;
        internal bool Restored,Noted;
        internal bool Solved=kind==Chamber.Runes && ModLoader.CoreFileData.Get(site.Key+".Solved",false);
    }
    private static Visit _visit;
    private const string Rotation="Grotto.Rotation";
    private static readonly int[][] Sequences=[[0,1,2],[0,2,1],[1,0,2],[1,2,0],[2,0,1],[2,1,0]];

    // The words a player has actually heard are a promise about this room.
    // Preparing dialogue alone must never advance the save's rotation.
    private static Chamber PeekChamber(Cache site)
    {
        var file=ModLoader.CoreFileData;
        int n=file.Get(site.Key+".Chamber",-1);
        if(n is >=0 and <=3)return (Chamber)n;
        if(file.Has(site.Key+".Loot"))return Chamber.Treasure;
        return (Chamber)(file.Get(Rotation,1+(int)((ulong)Game.Random.Seed%3))&3);
    }

    private static void KeepChamber(Cache site,Chamber kind)
    {
        var file=ModLoader.CoreFileData;
        string key=site.Key+".Chamber";
        if(file.Get(key,-1) is >=0 and <=3)return;
        if(!file.Has(site.Key+".Loot"))file.Set(Rotation,((int)kind+1)&3);
        file.Set(key,(int)kind);
    }

    private static void BeginVisit(Cache site)
    {
        var kind=PeekChamber(site);
        KeepChamber(site,kind);
        var p=site.Plant;
        int order=(int)(Rank(site.Map,p.Y,p.X,17,31)%6);
        _visit=new Visit(site,kind,order);
        if(_visit.Kind==Chamber.Dealer)MapEventRunner.Instance.EnableGrottoMerchant();
    }

    internal static string MerchantSite => _visit?.Site.Key;
    internal static bool HasMerchant(string map)
    {
        if(_vault<0 || map!=EventBook.MapKey(true,_vault))return false;
        int source=ModLoader.CoreFileData.Get(SourceKey,-1);
        if(WorldBook.WorldOf(source) is not {} w || !Fields.TryGetValue(w,out var f) || f._cache is not {} site)return false;
        if(_visit?.Site!=site || _visit.File!=ModLoader.CoreFileData.File)BeginVisit(site);
        return _visit.Kind==Chamber.Dealer;
    }

    private static readonly RoomRelief SpringWalls=new("tide",[])
    {
        Growth=[new(6,10,CaveForm.Moss,1),new(23,9,CaveForm.Moss,3),
            new(7,19,CaveForm.Quartz,1),new(23,19,CaveForm.Quartz,3)]
    };

    // The original return stairs and treasure ledger are common to the
    // whole vault. A variant never owns the exit or the native room flags.
    private static bool VisitRoom(Visit v,int left,int top,int tx,int ty,bool playing)
    {
        if(playing && !v.Noted){v.Noted=true;SawGrotto(v);}
        int tick=frame_counter;
        void Floor(ModImage pic,int x,int y)=>Game.Graphics.DrawGameShadow(pic,left+x,top+y,2);
        void Standing(ModImage pic,int x,int y)=>Game.Graphics.DrawWorldStanding(pic,0,left+x,top+y,top+y+40);
        if(v.Kind==Chamber.Treasure)
        {
            Crystals.Draw(tick,Floor,Standing);
            return true;
        }
        if(v.Kind==Chamber.Spring)
        {
            SpringWalls.Draw(tick,Floor,Standing);
            Floor(GrottoArt.Pool(tick),88,76);
            int bob=(tick>>3)&7;
            var fairy=GrottoArt.Fairy(tick);
            Game.Graphics.DrawWorldStanding(fairy,0,left+124,top+69+Math.Abs(4-bob),top+124);
            if(playing && !v.Restored && FreeToWalk() && tx is >=7 and <=9 && ty is >=5 and <=7)
            {
                v.Restored=true;
                var link=Game.Link;
                link.Heal(Math.Max(0,link.MaxHealth-link.Health));
                link.Magic=link.Limits.MaxMagic;
                Game.Sound.PlayEffect(SoundEffect.Chime);
                CollectFavor(v.Site.Key,Chamber.Spring);
            }
            return false;
        }
        if(v.Kind==Chamber.Dealer)
        {
            Floor(GrottoArt.Rug(),88,78);
            Floor(GrottoArt.Wares(tick),90,94);
            return false;
        }
        var order=Sequences[v.Order];
        if(playing && !v.Solved)
        {
            if(v.Flash>0)v.Flash--;
            int pad=ty==8?tx switch {5=>0,8=>1,11=>2,_=>-1}:-1;
            if(pad<0)v.Last=-1;
            else if(pad!=v.Last && FreeToWalk())
            {
                v.Last=pad;
                if(pad==order[v.Progress])
                {
                    v.Flash=0;
                    if(++v.Progress==3)
                    {
                        v.Solved=true;
                        ModLoader.CoreFileData.Set(v.Site.Key+".Solved",true);
                        CollectFavor(v.Site.Key,Chamber.Runes);
                    }
                    Game.Sound.PlayEffect(v.Solved?SoundEffect.Secret:SoundEffect.Switch);
                }
                else
                {
                    v.Progress=0;v.Flash=18;
                    Game.Sound.PlayEffect(SoundEffect.Error);
                }
            }
        }
        int lit=v.Solved?3:v.Progress;
        Floor(GrottoArt.Tablet(v.Order,lit,v.Flash>0),96,61);
        for(int i=0;i<3;i++)
        {
            bool on=Array.IndexOf(order,i)<lit;
            Floor(GrottoArt.Rune(i,on,v.Flash>0),77+48*i,125);
        }
        return v.Solved;
    }

    internal static int[] RuneOrder(int n)=>Sequences[n];
}

internal sealed partial class MapEventRunner
{
    private Live _grottoMerchant;

    // A standalone field can have no authored events at all. Use the
    // normal dialogue and input handling without touching its event book.
    internal void EnableGrottoMerchant()
    {
        if(Active)return;
        Active=true;
        ListenInput();
    }
    private void AttachGrottoMerchant(string map)
    {
        _grottoMerchant=null;
        if(!FieldTerrain.HasMerchant(map))return;
        var e=new ScriptEvent{Map=map,Id=int.MaxValue,Name="Wick",X=8,Y=6,
            Pages=[new EventPage{Sprite=(int)SpriteId.FortuneTeller,FixedFacing=true,
                Trigger=EventTrigger.Action,Priority=EventPriority.Same,Stepping=true}]};
        _grottoMerchant=new Live{Event=e};
        _live.Add(_grottoMerchant);
        Refresh(_grottoMerchant);
    }

    // Rebuild the offer for every conversation, including the full-meter
    // checks. The event interpreter holds the player while the menu is up.
    private static List<EventCommand> GrottoSale()
    {
        var link=Game.Link;
        var commands=new List<EventCommand>();
        FieldTerrain.WickRecipe(commands);
        commands.Add(EventCommand.Say("Wick's Tea Room![2]Mind the ceiling.[3]It likes your hat."));
        commands.Add(new("choices","\nHeart tea  12 R\nMagic tea   8 R\nNo thanks"));
        void Brew(int choice,int price,bool full,EventCommand pour,string line)
        {
            commands.Add(new("when",null,choice));
            if(full)
            {
                commands.Add(EventCommand.Say("Full to the brim![2]I sell tea, dear.[3]Not puddles."));
                return;
            }
            commands.Add(new("if",null,4,price,0,0,0));
            commands.Add(EventCommand.ChangeRupees(-price));
            commands.Add(pour);
            commands.Add(new("sound",null,(int)SoundEffect.Chime));
            commands.Add(EventCommand.Say(line));
            commands.Add(new("else"));
            commands.Add(EventCommand.Say("A little short.[2]I tried taking IOUs.[3]The ink ran off."));
            commands.Add(new("end"));
        }
        Brew(0,12,link.Health>=link.MaxHealth,new("hearts",null,link.MaxHealth-link.Health),
            "All hearts filled.[2]That thumping?[3]Good. Still yours.");
        Brew(1,8,link.Magic>=link.Limits.MaxMagic,new("magic",null,link.Limits.MaxMagic-link.Magic),
            "Pure moon tea.[2]If you start to glow,[3]do come back.");
        commands.Add(new("when",null,2));
        commands.Add(new("end"));
        return commands;
    }
}
