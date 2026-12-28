using System;
using System.Linq;
using Triforge.Api;
using Triforge.Presentation.Ui;
using static Triforge.Modding.FieldInk;

namespace Triforge.Modding;
internal static partial class Hearth
{
    internal sealed class TrailPage:InventoryPage
    {
        private int tab,row;
        private string status;
        private bool confirm;
        private static readonly string[] Tabs=["Pack","Craft","Camp","Home","Rules"];
        private static readonly string[] Actions=["Light fire","Fish","Set snare","Sleep to dawn","Put out fire"];
        private static readonly string[] Hints=["Light a fire on open grass.","Catch a fish. Costs 25 energy.","Catch one enemy near your fire.","Night only. Recover hearts and magic.","Clear the fire to place another."];
        private static readonly string[] Rules=["No hunger. Keep cooking as usual.","Light appetite. 30 min of walking.","Pack meals. 16 min of walking.","Empty? Lose health to one heart."];
        public override string Title=>"Trail";
        public override bool IsShown=>Enabled;
        private int Count=>tab switch{0=>14,1=>Plans.Length,2=>5,3=>9,_=>4};
        internal void Reset(){tab=0;row=0;confirm=false;status=null;}
        private void Clear(){confirm=false;status=null;_flight=null;}
        public override void Update(Buttons pressed,Buttons held)
        {
            if(Pack.Mode==0 && tab!=4){tab=4;row=0;}
            if((pressed&Buttons.B)!=0){Clear();return;}
            if(Pack.Mode>0 && (pressed&(Buttons.Left|Buttons.Right))!=0)
            {
                tab=(tab+((pressed&Buttons.Right)!=0?1:4))%5;
                row=tab==4?Pack.Mode:0;Clear();return;
            }
            if((pressed&(Buttons.Up|Buttons.Down))!=0)
            {
                row=(row+((pressed&Buttons.Down)!=0?1:Count-1))%Count;Clear();return;
            }
            if((pressed&Buttons.A)==0)return;
            _flight=null;
            if(tab!=4 && DarkForms.Current!=DarkForms.Body.Human){status="Return to human form first.";return;}
            if(tab==0 && row>=9){status="Gear is worn automatically.";return;}
            if((tab==4 && row!=Pack.Mode || tab==3 && row<6 && !Facility(row) || tab==2 && row>=3) && !confirm)
            {confirm=true;status="A confirms. B cancels.";return;}
            confirm=false;
            status=tab switch{0=>UseSupply(row),1=>Make(row),2=>CampAction(row),3=>Furnish(row),_=>ChangeMode(row)};
            if(Pack.Mode>0 && tab==4 && row==Pack.Mode){tab=0;row=0;}
        }
        private static void Stamp(FieldInk g,int icon,int x,int y)
        {
            var src=TrailArt.Icon(icon).GetPixels();
            for(int k=0;k<256;k++)if((src[k]>>24)!=0)g.Pixels[(y+(k>>4))*240+x+(k&15)]=src[k];
        }
        private static string Stock(int id)
        {
            if(id is >=9 and <14)return Pack.Has(id-9)?"Worn":"Make";
            if(id==14)return Game.Link.Arrows+" now";
            int buff=id switch{3=>Pack.Wards[1],4=>Pack.Wards[2],5=>Pack.Wards[3],7=>Pack.Wards[5],8=>Pack.Ember,_=>0};
            return buff>0?buff+"s x"+Pack.Supplies[id]:"x"+Pack.Supplies[id];
        }
        private static int Pic(int kind)=>kind==14?26:kind+6;
        internal FieldInk Picture()
        {
            var p=Pack;
            if(p.Mode==0 && tab!=4){tab=4;row=0;}
            row=Math.Clamp(row,0,Count-1);
            var g=new FieldInk(240,196);g.Rect(0,0,240,196,Night);
            for(int t=0;t<5;t++)
            {
                int x=4+t*47;
                g.Rect(x,3,45,14,t==tab?Gold:Panel);
                g.Text(Tabs[t],x+23-3*Tabs[t].Length,7,t==tab?Deep:p.Mode==0?Line:Paper);
            }
            string stats=p.Mode==0?"Choose a mode to begin exploring.":$"Food {p.Food}   Energy {p.Energy}";
            g.Text(stats,7,22,p.Food<20?0xff8173:Paper,225);
            if(p.Mode>0)g.Text(Local+(p.Exposed(_climate)?" !":""),232-(Local.Length+(p.Exposed(_climate)?2:0))*6,22,p.Exposed(_climate)?0xff9172:Mint);
            int start=Math.Clamp(row-4,0,Math.Max(0,Count-5));
            g.Rect(4,34,232,82,Panel);
            string hint="",note="",action="";
            for(int i=start;i<Math.Min(start+5,Count);i++)
            {
                int y=35+(i-start)*16;
                bool on=i==row;
                if(on){g.Rect(5,y,228,16,Line);g.Rect(5,y,2,16,Gold);}
                int icon;
                string name,label;
                if(tab==0)
                {
                    icon=Pic(i);name=i<9?Goods[i]:Wear[i-9];label=Stock(i);
                    if(on)
                    {
                        hint=i<9?GoodsHint[i]:UsesGear[i-9];action=i>=9?"Gear":i==0?"Set camp":"Use";
                        note=LocalNote();
                    }
                }
                else if(tab==1)
                {
                    var r=Plans[i];icon=Pic(r.Kind);name=r.Name+(r.Count>1?" x"+r.Count:"");
                    label=r.Kind is >=9 and <14 && p.Has(r.Kind-9)?"Worn":r.Bench>=0 && !Facility(r.Bench)?"Home":Missing(r.Need)==null?"Ready":"Gather";
                    if(on)
                    {
                        hint=NeedText(r.Need);action="Craft";
                        note=r.Bench>=0 && !Facility(r.Bench)?"Station - "+Stations[r.Bench]:r.Note;
                    }
                }
                else if(tab==2)
                {
                    name=Actions[i];icon=i switch{0=>6,1=>18,2=>12,3=>7,_=>0};
                    label=i switch{0=>"x"+p.Supplies[0],1=>WaterNear()?"Bank":"Lake",2=>p.Trap!=0?"Armed":"x"+p.Supplies[6],3=>"x"+p.Supplies[1],_=>p.Fire+"s"};
                    if(on)
                    {
                        hint=Hints[i];action="Choose";
                        note=i==3?"Costs a ration. Puts out the fire.":p.Fire==0?"Kit needed. Use Hearth to cook.":AtCamp?"By the fire - cook in Hearth.":"Your fire is on field "+p.Field+".";
                    }
                }
                else if(tab==3)
                {
                    icon=i<6?20+i:i==6?24:23;
                    name=i<6?Stations[i]:i==6?"Harvest garden":i==7?"Store materials":"Pack materials";
                    label=i<6?Facility(i)?"Built":Missing(PricesHome[i])==null?"Ready":"Gather":
                        i==6?Facility(4)?"Pick":"Garden":(Store?.Sum()??0)+" kept";
                    if(on)
                    {
                        action=i<6?"Build":i==6?"Pick":i==7?"Store":"Pack";
                        hint=i<6?UsesStation[i]:i==6?"One mint, carrot and apple per crop.":"Move all that fits. Keep the rest.";
                        note=!Owned(Inside)?"Visit your own cottage.":i<6?Facility(i)?"Built at this cottage.":NeedText(PricesHome[i]):
                            i==6?"New crop after 4 min of travel.":"Use stored stock at this home.";
                    }
                }
                else
                {
                    icon=i switch{0=>7,1=>17,2=>6,_=>14};
                    name=Modes[i];label=p.Mode==i?"Active":"";
                    if(on){hint=Rules[i];note="Saved per file. Gear is kept.";action="Choose";}
                }
                Stamp(g,icon,9,y);g.Text(name,29,y+5,on?Gold:Paper,138);
                g.Text(label,227-6*label.Length,y+5,on?Mint:Soft,61);
            }
            if(Count>5)g.Rect(234,35+65*row/(Count-1),2,15,Gold);
            if(tab==4)
            {
                g.Text("Well fed heals. Hunger slows work.",8,122,Mint);
                g.Text("Pause for dialogue and boss fights.",8,133,Soft);
            }
            else for(int i=0;i<6;i++){
                int x=4+i*39;Stamp(g,i,x,121);
                g.Text(p.Materials[i].ToString(),x+17,126,p.Materials[i]>=p.Limit?Gold:Paper);
            }
            g.Text(hint,7,145,Paper,228);
            g.Text(status??note,7,157,status==null?Mint:Gold,228);
            g.Rect(4,170,232,1,Line);g.Key(6,177,"A",Gold);
            g.Text(confirm?"Confirm":action,23,179,Paper);
            g.Text((row+1)+"/"+Count,89,179,Soft);
            g.Text(p.Mode==0?"Up/down":"< > Tabs",130,179,Soft);g.Text("L/R Page",184,179,Soft);
            return g;
        }
        private static string LocalNote()=>Pack.Exposed(_climate)?_climate switch{
            1=>"Cold - use root stew or a fur cloak.",
            2=>"Heat - use tea or a water flask.",
            3=>"Marsh - use boots or an antidote.",
            _=>"Shadow - use oil or a river feast."}:
            Modes[Pack.Mode]+" - eat from Hearth or your pack.";
        public override void Draw(UiPainter painter,Microsoft.Xna.Framework.Rectangle area)
        {
            var g=Picture();painter.Pixels(g.Width,g.Height,g.Pixels,area);
        }
    }
}
