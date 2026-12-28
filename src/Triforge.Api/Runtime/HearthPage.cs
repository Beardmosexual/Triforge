using System;
using System.Linq;
using Triforge.Api;
using Triforge.Presentation.Ui;
using static Triforge.Modding.FieldInk;

namespace Triforge.Modding;

internal static partial class Hearth
{
    internal static HearthPage Menu=>Page;
    internal sealed class HearthPage:InventoryPage
    {
        private int _tab,_row;
        private bool _confirm;
        private string _status;
        public override string Title=>"Hearth";
        public override bool IsShown=>Enabled;
        internal void Reset(){_row=_tab=0;Clear();Trails.Reset();}
        private void Clear(){_confirm=false;_status=null;}
        private bool Shopping=>Inside?.Shop==true;
        private Address[] ListHomes()=>Houses.Where(a=>!a.Shop && (Owned(a)||a==Inside))
            .OrderByDescending(a=>a==Inside).ThenByDescending(a=>a==_starter).ThenBy(a=>a.Room).ToArray();
        private int Count=>_tab switch {2=>ListHomes().Length,3 when !Shopping=>3,_=>6};
        public override void Update(Buttons pressed,Buttons held)
        {
            if((pressed&Buttons.B)!=0){Clear();_flight=null;return;}
            if((pressed&(Buttons.Left|Buttons.Right))!=0)
            {
                _tab=(_tab+((pressed&Buttons.Right)!=0?1:3))%4;
                _row=0;Clear();_flight=null;
            }
            if((pressed&(Buttons.Up|Buttons.Down))!=0)
            {
                int count=Math.Max(1,Count);
                _row=(_row+((pressed&Buttons.Down)!=0?1:count-1))%count;
                Clear();_flight=null;
            }
            if((pressed&Buttons.A)==0 || _row>=Count)return;
            _flight=null;
            if(DarkForms.Current!=DarkForms.Body.Human){_status="Return to human form first.";return;}
            if(_tab==0){_status=Eat(_row);return;}
            if(_tab==1){_status=Cook(_row);return;}
            if(_tab==2 && ListHomes()[_row] is {} home && Owned(home))
            {
                if(!Song){_status="Find a flute or buy a Home Ocarina.";return;}
                if(Inside!=null || Game.World.ModWorlds.Current is not {} from ||
                    !CanFly(WorldBook.MapOf(from),home)){_status="Fly outside in the same world.";return;}
                _flight=home;_status="Close menu to fly. B cancels.";return;
            }
            if(_tab==3 && !Shopping && !Owned(Inside)){_status="Visit your cottage to furnish it.";return;}
            if(!_confirm){_confirm=true;_status="A to confirm purchase. B to cancel.";return;}
            _confirm=false;
            _status=_tab==2?Buy(Inside):Shopping?Shop(_row):Install(Inside,_row);
        }
        internal FieldInk Picture()
        {
            var g=new FieldInk(240,196);
            g.Rect(0,0,240,196,Night);
            void Stamp(int icon,int x,int y)
            {
                var pix=HearthArt.Icon(icon).GetPixels();
                for(int i=0;i<256;i++)if((pix[i]>>24)!=0)g.Pixels[(y+(i>>4))*240+x+(i&15)]=pix[i];
            }
            string[] tabs=["Meals","Cook","Homes",Shopping?"Shop":"Decor"];
            for(int t=0;t<4;t++)
            {
                g.Rect(4+t*58,4,57,15,t==_tab?Gold:Panel);
                g.Text(tabs[t],16+t*58,8,t==_tab?Deep:Paper);
            }
            for(int i=0;i<5;i++){Stamp(i,5+i*36,21);g.Text(""+Bag.Basket[i],23+i*36,26,Paper);}
            g.Text(Game.Link.Rupees+" R",192,26,Gold);
            g.Rect(4,39,232,98,Panel);
            var homes=ListHomes();
            int count=Count;
            _row=Math.Clamp(_row,0,Math.Max(0,count-1));
            string hint="",note="",action="";
            if(count==0){g.Text("Visit a cottage for sale.",12,49,Soft);hint="Look for a sign by the doorway.";}
            int start=Math.Max(0,_row-5);
            for(int i=start;i<Math.Min(start+6,count);i++)
            {
                int y=40+(i-start)*16;
                bool on=i==_row;
                if(on){g.Rect(5,y,230,16,Line);g.Rect(5,y,2,16,Gold);}
                string name,label;
                int icon;
                if(_tab<2)
                {
                    var meal=Recipes[i];
                    icon=15+i;name=meal.Name;
                    label=_tab==0?"x"+Bag.Dishes[i]:meal.Need.All(n=>Bag.Basket[n]>0)?"Ready":"Missing";
                    if(on)
                    {
                        hint=meal.Benefit;
                        if(Trek)hint="+"+Nourish[i]+" food  "+(i==1?"Magic flow + cooling":i==2?"Armor + warmth":i==4?"Heal + shadow ward":meal.Benefit);
                        note=_tab==1?string.Join(" + ",meal.Need.Select(n=>Foods[n])):
                            Bag.Seconds>0?Effects[Bag.Effect]+"  "+Bag.Seconds+"s":Trek?"Food "+Pack.Food+"/100   R to Trail":"Cook at home. Eat anywhere.";
                        action=_tab==0?"Eat":Stove(Inside)||AtCamp?"Cook":Trek?"Pot or campfire":"Go to your pot";
                    }
                }
                else if(_tab==2)
                {
                    var a=homes[i];
                    name=a.Name;icon=Owned(a)?7:6;
                    label=!Owned(a)?a.Price+" R":a==Inside?"Here":a.Dark?"Dark":"Owned";
                    if(on)
                    {
                        hint=!Owned(a)?"Vacant cottage with a cooking pot.":a==_starter?"Your first home.":"Your cottage.";
                        note="Field "+a.Field+"   "+(a.Dark?"Dark world":"Light world")+"   "+(i+1)+"/"+count;
                        action=!Owned(a)?"Buy":Song?"Fly home":"Need ocarina";
                    }
                }
                else
                {
                    icon=Shopping?(i==5?8:i):i==0?10:11+i;
                    name=Shopping?(i==5?"Home Ocarina":Foods[i]):Additions[i];
                    label=(Shopping?i==5 && Song:Fitted(Inside,i))?"Owned":(Shopping?Prices[i]:Costs[i])+" R";
                    if(on)
                    {
                        hint=Shopping?(i==5?"Fly to your homes from the field.":"Add one to your basket."):Uses[i];
                        note=Shopping?"Provisions":Owned(Inside)?"Installed in this house only.":"Visit a home to add furniture.";
                        action=Shopping?"Buy":"Install";
                    }
                }
                Stamp(icon,10,y);g.Text(name,31,y+5,on?Gold:Paper,146);
                g.Text(label,184,y+5,on?Mint:Soft,48);
            }
            g.Text(hint,7,142,Paper,228);
            g.Text(_status??note,7,155,_status==null?Mint:Gold,228);
            g.Rect(4,169,232,1,Line);
            g.Key(7,177,"A",Gold);g.Text(_confirm?"Confirm":action,25,179,Paper);
            g.Text("< > Tabs",130,179,Soft);g.Text("L/R Page",185,179,Soft);
            return g;
        }
        public override void Draw(UiPainter p,Microsoft.Xna.Framework.Rectangle area)
        {
            var g=Picture();p.Pixels(g.Width,g.Height,g.Pixels,area);
        }
    }
}
