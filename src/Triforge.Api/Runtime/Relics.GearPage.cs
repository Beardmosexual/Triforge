using System;
using System.Linq;
using Triforge.Api;
using Triforge.Presentation.Ui;
using static Triforge.Modding.FieldInk;

namespace Triforge.Modding;

internal static partial class Relics
{
    private sealed class GearPage:InventoryPage
    {
        private int _cursor=-1,_variant;
        private FieldInk _page;
        public override string Title=>"Gear";
        public override bool IsShown
        {
            get{RefreshGear();return _hasGear;}
        }
        internal void Reset(){_cursor=-1;_page=null;}
        private void Focus(int slot)
        {
            _cursor=slot;
            _variant=Math.Max(0,Closet[slot].IndexOf(Worn[slot]));
            _page=null;
        }
        private void Ready()
        {
            if(_ownedChanged){RefreshGear();Reset();}
            if(_cursor<0)Focus(Math.Max(0,Array.FindIndex(Closet,c=>c.Count!=0)));
        }
        public override void Update(Buttons pressed,Buttons held)
        {
            Ready();
            if((pressed&(Buttons.Left|Buttons.Right))!=0){Focus(_cursor^1);return;}
            if((pressed&(Buttons.Up|Buttons.Down))!=0){Focus((_cursor+((pressed&Buttons.Down)!=0?2:6))%8);return;}
            var list=Closet[_cursor];
            if(list.Count==0)return;
            if((pressed&Buttons.X)!=0)_variant=(_variant+1)%list.Count;
            else if((pressed&Buttons.A)!=0)
            {
                var chosen=list[_variant];
                ChangeGear(Slots[_cursor],chosen==Worn[_cursor]?null:chosen);
            }
            else return;
            _page=null;
        }
        internal FieldInk Picture()
        {
            Ready();
            if(_page!=null)return _page;
            var g=_page=new FieldInk(240,196);
            g.Rect(0,0,240,196,Night);
            g.Gem(10,10,4,Gold);g.Gem(10,10,1,Paper);
            g.Text("Enchanted gear",20,7,Paper);
            g.Text(Worn.Count(t=>t!=null)+" / 8 WORN",171,7,Mint);
            for(int i=0;i<8;i++)
            {
                bool chosen=i==_cursor;
                int x=5+i%2*116,y=21+i/2*27;
                g.Rect(x,y,113,25,chosen?0x463644u:Panel);
                g.Edge(x,y,113,25,chosen?Gold:Line);
                var t=chosen && Closet[i].Count!=0?Closet[i][_variant]:Worn[i]??Closet[i].FirstOrDefault();
                if(t!=null)
                {
                    var image=t.Icon;
                    for(int j=0;j<16;j++)for(int k=0;k<16;k++)
                    {
                        uint c=image.GetPixel(k,j);
                        if(c>>24>=128)g.Pixels[(y+4+j)*240+x+5+k]=c;
                    }
                }
                else {g.Gem(x+13,y+12,5,Line);g.Gem(x+13,y+12,3,Panel);}
                g.Text(Labels[i],x+26,y+4,chosen?Gold:Soft);
                if(t!=null && t==Worn[i])g.Gem(x+104,y+7,3,Mint);
                g.Text(t?.Roll.Shape.Name??"Empty",x+26,y+14,t!=null?Paper:0x7d8198u,85);
            }
            var list=Closet[_cursor];
            g.Rect(5,132,229,39,Deep);g.Edge(5,132,229,39,Line);
            if(list.Count>0)
            {
                var t=list[_variant];var r=t.Roll;
                bool on=t==Worn[_cursor];
                g.Text(r.Shape.Name,11,137,Gold);
                g.Text(on?"Worn":"In bag",190,137,on?Mint:Soft);
                g.Text(Triggers[_cursor],11,148,Paper,219);
                g.Text(r.Trait+"   Power "+r.Power+"   No MP",11,159,Mint);
                g.Key(7,178,"A");g.Text(on?"Remove":"Wear",23,180,Paper);
                if(list.Count>1)
                {
                    g.Key(72,178,"X");g.Text($"Roll {_variant+1}/{list.Count}",88,180,Soft,70);
                }
            }
            else
            {
                g.Text("No "+Labels[_cursor]+" found",11,139,Gold);
                g.Text("Find enchanted gear in chests.",11,153,Soft);
            }
            g.Key(163,178,"L/R",Soft);g.Text("Pages",191,180,Paper);
            return g;
        }
        public override void Draw(UiPainter p,Microsoft.Xna.Framework.Rectangle area)
        {
            var g=Picture();p.Pixels(g.Width,g.Height,g.Pixels,area);
        }
    }
}
