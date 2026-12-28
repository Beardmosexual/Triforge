using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;

namespace Triforge.Modding;

internal static partial class Relics
{
    private const string SeedKey="Relics.Run.1";
    private static long Run=>ModLoader.CoreFileData.Get(SeedKey,Game.Random.Seed);
    private static void Trace(string message)
    {
        if(MapEventRunner.Trace)Game.Log.Write("Relics",message);
    }
    private sealed class Treasure(int seed,int slot,int family,int reserved):ModItemType
    {
        private long _file;
        private RelicRoll _roll;
        private ModImage _icon;
        internal RelicRoll Roll
        {
            get
            {
                long file=Run;
                if(_roll==null || _file!=file)
                {
                    _file=file;_roll=RelicRoll.Make(seed,slot,file,family,reserved);_icon=null;
                }
                return _roll;
            }
        }
        public override string Id=>$"Relic_{seed:X8}_{slot:X}_{family:X}"+(reserved==0?"":$"_{reserved:X}");
        public override string Name=>Roll.Shape.Menu;
        public override int MagicCost=>Roll.Cost;
        public override int Cooldown=>Roll.Delay;
        public override ModImage Icon
        {
            get {var r=Roll;return _icon??=GearIcon(r);}
        }
        public override void Use(ItemUse use)
        {
            if(!Wearable(this))Cast(Roll,use);
        }
    }

    private static readonly Dictionary<(int seed,int slot,int family,int reserved),Treasure> Cache=new();
    private static (int,int,int,int) Key(EventCommand c)=>(c.Arg(0),Math.Clamp(c.Arg(1),0,99999),
        Math.Clamp(c.Arg(2),0,RelicShape.All.Length),c.Arg(3));
    private static Treasure Register(EventCommand c)
    {
        var key=Key(c);
        if(!Cache.TryGetValue(key,out var item))
        {
            item=new(key.Item1,key.Item2,key.Item3,key.Item4);
            Game.Items.Mods.Register(GameDataMod.Instance,item);
            Cache[key]=item;
        }
        return item;
    }

    internal static bool OwnsFamily(int family)=>Game.Items.Mods.Owned
        .OfType<Treasure>().Any(t=>1+(int)t.Roll.Shape.Kind==family);

    internal static bool Focused(ModItemType item)=>item is Treasure t &&
        MapEventRunner.Instance.RoadFocus(1+(int)t.Roll.Shape.Kind,false);

    internal static void Load(EventBook book)
    {
        Clear();
        foreach(var e in book.Events)
        foreach(var p in e.Pages)
        foreach(var c in p.Commands)
            if(c.Op=="relic")Register(c);
        foreach(var e in book.Common)
        foreach(var c in e.Commands)
            if(c.Op=="relic")Register(c);
        if(Cache.Count!=0)RegisterGear();
    }

    internal static string Give(EventCommand c)
    {
        var item=Register(c);
        ModLoader.CoreFileData.Set(SeedKey,Run);
        var previous=Wearable(item)?Wearing(item.Roll.Shape.Kind):null;
        Game.Items.Mods.Give(item);
        _ownedChanged=true;
        Game.Sound.PlayEffect(SoundEffect.ItemGet);
        var r=item.Roll;
        Trace($"Found {item.Id} {r.Shape.Kind} {r.Rune} power {r.Power} cost {r.Cost} range {r.Range} icon {item.Icon.FrameWidth}");
        if(Wearable(item))
        {
            RegisterGear();
            RefreshGear();
            // Registration follows the chest list, not the order chests
            // were opened. A new roll must never replace the one in use.
            var kind=r.Shape.Kind;
            if(!ModLoader.EventsFileData.Has(GearKey(Slot(kind))))
                ChangeGear(kind,previous??item);
            bool worn=Worn[Slot(r.Shape.Kind)]==item;
            return $"{r.Shape.Name}[2]{(worn?"Equipped":"Stored")} in Gear.[3]{r.Trait}  PWR {r.Power}";
        }
        return string.IsNullOrWhiteSpace(c.T)?r.Message:
            $"{r.Shape.Name}[2]{c.T}.[3]Aim at gate. Y is free.";
    }

    // The two lines above the inventory scroll with its page marks. Leave
    // the native grid, page controls and other mods' items unobstructed.
    private static RelicRoll _preview;
    private static ModImage _effect,_stats;
    internal static void DrawDetails(ModItemType equipped,int pageY)
    {
        if(equipped is not Treasure treasure)return;
        var r=treasure.Roll;
        if(!ReferenceEquals(_preview,r))
        {
            _preview=r;
            static string Center(string s)=>s.ToUpperInvariant().PadLeft((26+s.Length)/2).PadRight(26);
            _effect=ModImage.Text(Center(r.Shape.Effect.TrimEnd('.')));
            _stats=ModImage.Text(Center($"{r.Trait}  MP {r.Cost}  PWR {r.Power}"),0xff90e8ff);
        }
        GraphicsRegistry.Instance.DrawHud(_effect,0,24,pageY-132);
        GraphicsRegistry.Instance.DrawHud(_stats,0,24,pageY-124);
    }

    private static readonly uint[] Hues=[0xffae55,0x90ddff,0xe5a1fa,0x9aff8d,0xff707f,0xffe9a0];
    private static uint Color(uint rgb)=>0xff000000u | (rgb&255)<<16 | rgb&0xff00 | rgb>>16;
    internal static ModImage GearIcon(RelicRoll r)
    {
        int basis=r.Shape.Icon;
        var image=basis<0?Game.Items.IconFromData((Equipment)(-basis-1),1):
            basis==0?Game.Items.MenuIcon(MenuPicture.BluePendant):
            Game.Items.IconFromData((ItemId)basis,basis==16?2:1);
        var px=image.GetPixels();
        uint tint=Color(r.Shape.Tint);
        for(int i=0;i<px.Length;i++)
        {
            uint c=px[i];
            int brightness=(int)(((c&255)*3+((c>>8)&255)*6+((c>>16)&255))/10);
            if(c==0 || brightness<41)continue;
            for(int s=0;s<=16;s+=8)
            {
                int channel=(int)(tint>>s&255);
                int v=brightness<162?channel*brightness/162:channel+(255-channel)*(brightness-162)/93;
                c=(c&~(255u<<s))|((uint)v<<s);
            }
            px[i]=c;
        }
        // A tiny jewel distinguishes the roll while leaving the project
        // icon's silhouette, shading and transparent surround intact.
        uint ink=Color(Hues[r.Hue]);
        foreach(int i in new[]{13,28,29,30,43,44,45,46,47,60,61,62,77})px[i]=0xff302035;
        foreach(int i in new[]{29,44,45,46,61})px[i]=ink;
        px[29]=0xfff7feff;
        return new(16,16,px);
    }
}
