using System;
using Triforge.Api;
using Triforge.Presentation.Ui;
using static Triforge.Modding.FieldInk;

namespace Triforge.Modding;

internal static partial class DarkForms
{
    private sealed class CharmPage:InventoryPage
    {
        private int _row;
        private bool _blocked;
        private FieldInk _page;
        private int _seen=-1;
        public override string Title=>"Charms";
        public override bool IsShown=>Owned!=0;
        internal void Reset(){_row=0;_page=null;_blocked=false;}
        private void Ready()
        {
            if(_seen!=Value){_seen=Value;Reset();}
            if(_row==0)_row=Chosen is 1 or 2?Chosen:(Owned&1)!=0?1:2;
        }
        public override void Update(Buttons pressed,Buttons held)
        {
            Ready();
            if((pressed&(Buttons.Up|Buttons.Down|Buttons.Left|Buttons.Right))!=0)
            {
                if(Owned==3)_row=3-_row;
                _page=null;_blocked=false;
            }
            if((pressed&Buttons.A)!=0)
            {
                _blocked=!Choose(Chosen==_row?0:_row);
                _seen=Value;_page=null;
            }
        }
        internal FieldInk Picture()
        {
            Ready();
            if(_page!=null)return _page;
            var g=_page=new FieldInk(240,196);
            g.Rect(0,0,240,196,Night);
            g.Gem(13,12,4,Gold);g.Gem(13,12,1,Paper);
            g.Text("Dark World charms",24,9,Paper);
            g.Text("L/R PAGES",175,9,Soft);
            for(int i=1;i<=2;i++)
            {
                int y=i==1?26:82;
                bool has=(Owned&i)!=0;
                g.Rect(6,y,228,52,Panel);g.Edge(6,y,228,52,_row==i?Gold:Line);
                if(!has){g.Text("Undiscovered",60,y+22,Soft);g.Gem(32,y+25,5,Line);continue;}
                g.Text(i==1?"Wolf Charm":"Crow Charm",60,y+8,Gold);
                if(Chosen==i)g.Text("WORN",197,y+8,Mint);
                g.Text(i==1?"Fast run. No items.":"Fly over water and pits.",60,y+23,Paper);
                g.Text(i==1?"B bite    Y claw sweep":"Passive gear only.",60,y+35,Soft);
                var icon=Art(i==2,3,0).GetPixels();
                for(int a=0;a<icon.Length;a++)if(icon[a]>>24!=0)g.Pixels[(y+2+a/48)*240+9+a%48]=icon[a];
            }
            if(_blocked)g.Text("Fly over clear ground to land.",9,143,Gold);
            else
            {
                g.Text("No charm? A pearl keeps you human.",9,143,Paper);
                g.Text("Otherwise you become a bunny.",9,155,Soft);
            }
            g.Key(9,176,"A",Gold);g.Text(_row==Chosen?"Remove":"Equip",27,178,Paper);
            g.Text("UP/DOWN   Choose",130,178,Soft);
            return g;
        }
        public override void Draw(UiPainter p,Microsoft.Xna.Framework.Rectangle area)
        {
            var g=Picture();p.Pixels(g.Width,g.Height,g.Pixels,area);
        }
    }
    internal static InventoryPage Menu=>Page;
    internal static FieldInk Picture()=>Page.Picture();
}
