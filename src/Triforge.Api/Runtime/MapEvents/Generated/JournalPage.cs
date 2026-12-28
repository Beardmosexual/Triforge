using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Triforge.Api;
using Triforge.Presentation.Ui;
using Game=Triforge.Api.Game;

namespace Triforge.Modding;

internal static partial class TravelJournal
{
    // The engine turns inventory pages with L/R and supplies a clipped
    // 240 x 196 game-pixel area, including during its slide animation.
    private sealed class JournalPage:InventoryPage
    {
        private static readonly Color Paper=new(242,224,177),Ink=new(62,42,31),Rule=new(204,169,112),
            Brass=new(227,179,85),Leather=new(82,41,32),Rust=new(142,50,34),Teal=new(27,80,73),
            Dim=new(111,78,53),Ivory=new(255,244,204),Dark=new(42,26,26);
        private static readonly string[] Tabs=["All","Rumors","Promises","Closed"];
        private static readonly string[] Blank=[
            "I'll write down what people tell me. A name and a place might be enough to find them again.",
            "I haven't heard any new stories. Maybe someone at the shops has a little time to spare.",
            "I haven't given my word to anyone just now.",
            "Nothing here yet. I'll keep old stories here once I've put them to rest."];
        public override string Title=>"Journal";
        public override bool IsShown=>_enabled;
        private Entry _main;
        private List<Entry> _rows;
        private readonly List<Entry> _index=new();
        private readonly HashSet<string> _closed=new();
        private int _tab,_pos,_scroll,_limit,_held;
        private bool _reading;
        private Buttons _last;
        private Entry Current=>_index.Count==0?null:_index[_pos];
        internal void Reset()
        {
            _rows=null;_tab=_pos=_scroll=_limit=_held=0;_reading=false;_last=Buttons.None;
            _index.Clear();_closed.Clear();
        }
        private void Load()
        {
            if(_rows!=null)return;
            _rows=Read();_main=MainQuest();
            foreach(var n in _rows)if(n.Done)_closed.Add(n.Id);
            SelectTab(0);
        }
        private bool Closed(Entry n)=>n.Filed || _closed.Contains(n.Id);
        private void SelectTab(int tab,string keep=null)
        {
            _tab=(tab+4)%4;
            _index.Clear();
            foreach(var n in _rows.OrderBy(n=>Closed(n)).ThenByDescending(n=>n.Saved))
                if(_tab==0 || (_tab==3?Closed(n):!Closed(n) && (_tab==2)==(n.Stage>=2)))_index.Add(n);
            if(_main!=null && _tab==0)
            {
                var flags=RoomBook.Chapters().Select(c=>c.Flag).ToHashSet();
                _index.RemoveAll(n=>n.Stage==0 && !n.Saved && !Closed(n) && flags.Contains(n.Flag));
                _index.Insert(0,_main);
            }
            _pos=Math.Max(0,_index.FindIndex(n=>n.Id==keep));
            _scroll=_limit=0;
            if(_index.Count==0)_reading=false;
        }
        private void Move(int delta)
        {
            if(_index.Count==0)return;
            _pos=(_pos+delta+_index.Count)%_index.Count;
            _scroll=_limit=0;
        }
        private bool MayFile(Entry n)=>n.Stage<2 && !_closed.Contains(n.Id);
        public override void Update(Buttons pressed,Buttons held)
        {
            Load();
            if((pressed&Buttons.B)!=0){_reading=false;_scroll=0;return;}
            if((pressed&Buttons.A)!=0 && !_reading && Current!=null){_reading=true;_scroll=0;return;}
            var motion=held&(Buttons.Up|Buttons.Down|Buttons.Left|Buttons.Right);
            _held=motion==_last?_held+1:0;_last=motion;
            if(_held>=20 && _held%6==0)pressed|=motion;
            int sideways=((pressed&Buttons.Right)!=0?1:0)-((pressed&Buttons.Left)!=0?1:0);
            int step=((pressed&Buttons.Down)!=0?1:0)-((pressed&Buttons.Up)!=0?1:0);
            if(sideways!=0){if(_reading)Move(sideways);else SelectTab(_tab+sideways);return;}
            if(step!=0){if(_reading)_scroll=Math.Clamp(_scroll+step,0,_limit);else Move(step);return;}
            if(Current is not {} entry)return;
            if(entry==_main)
            {
                if((pressed&Buttons.X)==0 || entry.Flag<=0)return;
                var goal=RoomBook.Chapters().FirstOrDefault(c=>c.Flag==entry.Flag);
                if(goal.Map==null || Game.Scripts.Switch(goal.Flag))return;
                Game.Scripts.SavedValues.Set(RouteKey(goal.Map)+".Pinned",!entry.Saved);
                GuardianForks.Reset();
                _main=entry with {Saved=!entry.Saved};
                SelectTab(_tab,entry.Id);
                return;
            }
            bool pin=(pressed&Buttons.X)!=0;
            if(!pin && ((pressed&Buttons.Y)==0 || !MayFile(entry)))return;
            _rows[_rows.IndexOf(entry)]=pin?entry with {Saved=!entry.Saved}:entry with {Filed=!entry.Filed};
            Game.Scripts.SavedValues.Set(Key,_rows);
            SelectTab(_tab,entry.Id);
            if(Current?.Id!=entry.Id)_reading=false;
        }

        private string State(Entry n)=>n==_main?"Main quest":Closed(n)?n.Filed?"Put aside":"Finished":
            n.Stage switch{1=>"Offer",2=>"Promised",3=>"In hand",_=>"Rumor"};

        public override void Draw(UiPainter p,Rectangle area)
        {
            Load();
            float u=Math.Min(area.Width/240f,area.Height/196f);
            if(u<=0)return;
            const UiTextSize font=UiTextSize.Normal;
            float line=Math.Max(1,p.LineHeight(font));
            int X(float x)=>area.X+(int)Math.Round(x*u);
            int Y(float y)=>area.Y+(int)Math.Round(y*u);
            void Bar(int x,int y,int w,int h,Color color)=>p.Fill(new Rectangle(X(x),Y(y),
                Math.Max(1,X(x+w)-X(x)),Math.Max(1,Y(y+h)-Y(y))),color);
            void Label(string s,int x,int y,int width,Color color,float h=9)
            {
                float scale=h*u/line;
                p.Text(p.Ellipsis(s,width*u/scale,font),X(x),Y(y),color,font,scale);
            }
            void Ribbon(int x,int y,Color color)
            {
                Bar(x,y,6,7,color);Bar(x,y+7,2,1,color);Bar(x+4,y+7,2,1,color);
            }
            void Lines(string body,int y,int count)
            {
                var rows=p.Wrap(body,201*line/11,font);
                _limit=Math.Max(0,rows.Count-count);_scroll=Math.Min(_scroll,_limit);
                for(int i=0;i<count;i++)
                {
                    int top=y+i*13;
                    Bar(21,top+11,207,1,new Color(221,194,143));
                    if(i+_scroll<rows.Count)Label(rows[_scroll+i],24,top,203,Ink,11);
                }
                if(_limit>0)
                {
                    Bar(231,y,1,count*13,Rule);
                    Bar(230,y+(count*13-9)*_scroll/_limit,3,9,Teal);
                }
            }
            Bar(0,0,240,196,Dark);Bar(1,1,238,194,Leather);
            Bar(6,4,231,188,Rule);Bar(6,3,230,187,Paper);
            Bar(7,3,4,187,new Color(192,144,88));Bar(12,3,1,186,Rule);
            for(int i=13;i<183;i+=21){Bar(2,i,9,3,Dark);Bar(2,i,8,1,Brass);}
            Bar(14,3,222,20,Teal);
            Bar(14,23,222,1,Brass);
            if(_reading && Current is {} note)
            {
                Label(State(note),21,7,123,Ivory,11);
                Label($"{_pos+1} / {_index.Count}",174,8,50,Ivory,9);
                if(note.Saved)Ribbon(160,3,Brass);
                Label(note.Title,22,28,206,Rust,14);
                Label(note.Who+"  ·  "+note.Place,23,45,205,Dim,10);
                Bar(21,58,207,1,Rule);
                string body=note.Body;
                if(note.Update.Length>0)body+="\n\n"+note.Update;
                Lines(body,62,8);
                Label(_limit>0?"Up/down scroll  ·  B index":"Left/right notes  ·  B index",21,169,207,Dim,8);
                Label(note==_main?(note.Flag>0?(note.Saved?"X unpin map route":"X pin map route"):"Start close"):"X "+(note.Saved?"unpin":"pin")+(MayFile(note)?note.Filed?"    Y restore":"    Y put aside":"")+"    Start close",21,179,208,Teal,8);
                return;
            }
            for(int i=0;i<4;i++)
            {
                int left=15+i*55;
                if(i==_tab){Bar(left,4,54,18,Paper);Bar(left,4,54,2,Brass);}
                Label(Tabs[i],left+6,8,47,i==_tab?Teal:Ivory,10);
            }
            if(Current==null)
            {
                Label("A fresh page",23,38,204,Rust,14);
                Lines(Blank[_tab],60,7);
            }
            else
            {
                int first=Math.Clamp(_pos-2,0,Math.Max(0,_index.Count-5));
                for(int i=0;i<5 && first+i<_index.Count;i++)
                {
                    var n=_index[first+i];int y=27+28*i;bool here=_pos==first+i;
                    if(here){Bar(16,y,217,27,new Color(226,192,130));Bar(16,y,3,27,Rust);}
                    if(n.Saved)Ribbon(21,y+1,Rust);
                    Label(n.Title,30,y+1,143,here?Rust:Ink,11);
                    Label(State(n),177,y+2,54,Closed(n)?Dim:Teal,8);
                    Label(n.Who+"  ·  "+n.Place,30,y+14,197,Dim,9);
                    Bar(20,y+26,209,1,Rule);
                }
            }
            Label("Left/right tabs    Up/down notes",21,169,161,Dim,8);
            Label(Current==null?"":$"{_pos+1} / {_index.Count}",183,169,49,Teal,8);
            Label(_main!=null && Current==_main?(Current.Flag>0?(Current.Saved?"A read     X unpin map route":"A read     X pin map route"):"A read route"):"A read     X pin     Start close",21,179,209,Teal,8);
        }
    }
}
