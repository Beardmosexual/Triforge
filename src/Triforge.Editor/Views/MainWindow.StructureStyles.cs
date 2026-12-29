using System;
using System.Collections.Generic;
using System.Linq;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class ShapeWindow
    {
        // Keep the stored values stable when adding new finishes.
        internal static IReadOnlyList<string> StructureStyleNames { get; } = Array.AsReadOnly(new[]
        {
            "Original", "Harvest thatch", "Woodland lodge", "Limewash & timber",
            "Market cloth", "Weathered limestone", "Ivy ruin", "Carved sanctuary", "Slate keep"
        });

        /// <summary>
        /// Dresses an already rendered panel in place. Style 0 (and unknown values)
        /// is a byte-for-byte no-op. Colours and texture come from the runtime tile
        /// bank and nearby ground. No new graphics bank, map tile, or collision is made.
        /// </summary>
        private void DressStructure(uint[] pixels, House h, int style)
        {
            if (style <= 0 || style >= StructureStyleNames.Count) return;
            if (h == null || h.Kind is < 0 or > 3 || h.Floors is < 1 or > 3 ||
                h.Width < (h.Kind == 2 ? 12 : h.Kind == 3 ? 8 : 6) ||
                h.Depth < (h.Kind == 2 ? 7 : h.Kind == 3 ? 6 : 4)) return;
            long wide = (long)h.Width * 16, tall = ((long)h.Depth + 2 * (h.Floors - 1)) * 16;
            if (pixels == null || wide * (tall + 16) != pixels.LongLength) return;
            int W = (int)wide, H = (int)tall, entry = h.Entry * 16, mid = entry + 16;
            if (entry < 0 || entry + 32 > W || _masonry == null) return;

            // Every style must retain the native doorway and its lintel. Temple
            // portals have a wider surround; keep that too. The ENTIRE extra row
            // remains untouched, including invisible pixels beside the doorstep.
            int protectX = h.Kind == 3 ? entry - 16 : h.Kind == 2 ? entry - 8 : entry;
            int protectW = h.Kind == 3 ? 64 : h.Kind == 2 ? 48 : 32;
            int protectY = H - (h.Kind == 3 ? 48 : h.Kind == 2 ? 36 : 32);
            bool Protected(int x, int y) => y >= protectY && x >= protectX && x < protectX + protectW;
            void Dot(int x, int y, uint c)
            {
                if ((uint)x < W && (uint)y < H && !Protected(x, y)) pixels[y * W + x] = c;
            }
            void Box(int x, int y, int width, int height, uint c)
            {
                int right = Math.Min(W, x + width), bottom = Math.Min(H, y + height);
                for (int j = Math.Max(0, y); j < bottom; j++)
                    for (int i = Math.Max(0, x); i < right; i++) Dot(i, j, c);
            }
            void Line(int x, int y, int xx, int yy, uint c, int weight = 1)
            {
                int n = Math.Max(Math.Abs(xx - x), Math.Abs(yy - y));
                for (int i = 0; i <= n; i++)
                    Box(x + (xx - x) * i / Math.Max(1, n), y + (yy - y) * i / Math.Max(1, n), weight, weight, c);
            }
            int Noise(int x, int y, int salt = 0) => StyleGrain(x + h.X * 16, y - H + h.Front * 16, salt + style * 31);

            // Use the project's roof and wall relief as the light map. Keep the
            // native outline, eave boards, windows, trim and gate in every finish.
            uint ink=Gem(0x302830), straw=Gem(0xd8a858), light=Gem(0xffe0a0);
            uint soil=StyleGround(h,out int green,out bool frosty);
            uint leaf=StyleMix(soil,StyleTone(24,52,55),35);
            uint shadow=StyleMix(ink,soil,20);
            int eave=16*(h.Depth-(h.Kind>=2?3:1));
            uint[] swatches=style switch
            {
                1=>[0x503020,0x805028,0xa86830,0xc89040,0xe0a858,0xffd888],
                2=>[0x283020,0x384828,0x506838,0x708840,0x90a850,0xc8d878],
                3=>[0x482020,0x783030,0x984038,0xb85840,0xd87050,0xf8b078],
                4=>[0x402038,0x702840,0x903048,0xb05050,0xd07058,0xf8b878],
                5=>[0x283040,0x404858,0x586878,0x788890,0xa0a8b0,0xc8d0d8],
                6=>[0x183030,0x304838,0x485840,0x687848,0x889058,0xb8c090],
                7=>[0x302040,0x483058,0x604080,0x805898,0xb880b8,0xf0b8d0],
                _=>[0x182040,0x283860,0x385080,0x486898,0x6888b0,0xa0c0d8]
            };
            uint[] ramp=swatches.Select(Gem).ToArray();
            uint Tone(int i)=>ramp[Math.Clamp(i,0,5)];
            int course=h.Kind<2?eave-16:eave;
            for(int y=0;y<H;y++)for(int x=0;x<W;x++)
            {
                uint c=pixels[y*W+x]; if(c>>24<128)continue;
                int l=StyleLuma(c); if(l<45)continue;
                int r=(int)(c&255),g=(int)(c>>8&255),b=(int)(c>>16&255);
                bool material=y<(h.Kind<2 && h.Roof!=3?eave:course) && (h.Kind switch
                {
                    2=>b>r+14 && g>r,
                    3=>b>r+8 && b>g,
                    _=>h.Roof==3 || h.Roof==1 && r>g+22 && b>=g-14 || h.Roof==2 && b>r+10
                });
                if(material)
                {
                    int index=(l-36)/29;
                    if(h.Kind==2 || h.Roof==2 && h.Kind<2)index++;
                    Dot(x,y,StyleMix(c,Tone(index),style is 1 or 2?75:64));
                }
                else if(y>=eave && l>=74)
                {
                    // Preserve the original mortar joints and bevels.
                    if(style is 5 or 6 or 8)Dot(x,y,StyleMix(c,style==6?StyleMix(soil,Tone(3),50):Tone(4),style==6?28:18));
                    else if(style==3 && r>g && g>b && l>145)Dot(x,y,StyleMix(c,Gem(0xffe8c0),55));
                    else if(style==7 && l>155)Dot(x,y,StyleMix(c,light,32));
                }
            }
            if(h.Kind<2 && style is 1 or 2)CottageRoof();
            if(h.Kind==2 && style is 3 or 7 or 8)TowerCaps();
            if(h.Kind==0 && style==4)Market();
            if(style==7)Gilding();
            if(style is 5 or 6)Weather(4,eave+1,W-8,H-eave-2);
            GroundContact();
            if(style is 2 or 6)Vines(style==6?5:3);

            void CottageRoof()
            {
                // Hips narrow towards the ridge. Keep the final native eave
                // course so the doorway connects to its own lintel.
                int span=Math.Min(course-3,style==1?15:23);
                int inset=style==1?W/4:W/2-9;
                for(int x=0;x<W;x++)
                {
                    int dx=Math.Min(x,W-1-x);
                    int top=Math.Max(0,inset-dx)*span/inset;
                    for(int y=0;y<top;y++)Dot(x,y,0);
                    for(int y=top;y<course;y++)
                    {
                        int band=(y-top)/8;
                        int fiber=(x+band*3)%7;
                        int lit=(x<W/2?1:0)+(fiber is 1 or 5?1:0);
                        int p=(y-top)%8;
                        int v=p==0?1:p==1?4:p>=6?1+lit:2+lit;
                        if(style==2)
                        {
                            if(y>=top+4 && dx>3)continue;
                            v=dx<2?0:p==1?4:2;
                        }
                        if(y==top || dx==0)Dot(x,y,ink);
                        else if(y==top+1)Dot(x,y,Tone(5));
                        else if(y<top+4 || dx<4)Dot(x,y,Tone(dx==1?4:1));
                        else
                        {
                            uint c=pixels[y*W+x];
                            if(c>>24>=128)Dot(x,y,StyleMix(c,Tone(v),62));
                        }
                    }
                }
                int start=inset-3,length=W-2*start;
                Box(start,0,length,5,ink);Box(start+1,1,length-2,3,Tone(2));
                Box(start+2,1,length-4,1,Tone(5));
                for(int x=start+3;x<start+length-1;x+=8)
                {Box(x,0,2,5,Tone(1));Box(x,1,1,2,Tone(4));}
                if(W>=128 && course>=64)
                {
                    // Read just the chimney relief above its original timber
                    // courses so none of the old roof becomes a square patch.
                    for(int y=0;y<32;y++)for(int x=0;x<32;x++)
                    {
                        uint c=_masonry[(34,1517+(x>>4)+2*(y>>4))][(y&15)*16+(x&15)];
                        int r=(int)(c&255),g=(int)(c>>8&255),b=(int)(c>>16&255);
                        if(c>>24>=128 && (b>=g-12 || r<70) && g<=r)
                            Dot(W/4+x,6+y,c);
                    }
                }
            }
            void TowerCaps()
            {
                foreach(int left in new[]{0,W-48})
                {
                    int height=Math.Min(31,eave-23);
                    for(int i=0;i<48;i++)
                    {
                        int edge=Math.Min(i,47-i),x=left+i;
                        int y0=Math.Max(0,19-edge)*height/24;
                        for(int y=0;y<y0;y++)Dot(x,y,0);
                        for(int y=y0;y<height;y++)
                        {
                            int line=(y-y0)%5;
                            int v=line==0?1:line==1?4:3;
                            if(i>23)v--;
                            Dot(x,y,y==y0 || edge==0 || y==height-1?ink:
                                y==y0+1 || edge==1?Tone(5):Tone(v));
                        }
                    }
                    Box(left+1,height-4,46,3,ink);Box(left+2,height-3,44,1,light);
                    Box(left+21,0,6,4,ink);Box(left+22,1,4,2,straw);
                }
            }
            void Market()
            {
                // A striped shop hood ends above the wooden frame.
                int y=H-43;
                for(int i=0;i<62;i++)
                {
                    int x=mid-31+i,n=9+(i%8 is 2 or 3 or 4 or 5?2:0);
                    uint cloth=i/8%2==0?Gem(0xb03038):Gem(0xffe8b8);
                    for(int j=0;j<n;j++)Dot(x,y+j,j==0 || j==n-1 || i==0 || i==61?ink:
                        j==1?StyleValue(cloth,115):j>=6?StyleValue(cloth,72):cloth);
                }
                foreach(int x in new[]{mid-30,mid+27})
                {Box(x,H-35,3,11,ink);Box(x+1,H-35,1,9,straw);}
            }
            void Gilding()
            {
                int y=Math.Max(7,eave-6);
                foreach(int x in new[]{7,W-8})
                {
                    for(int i=-4;i<=4;i++)
                    {
                        int dy=5-Math.Abs(i);
                        Box(x+i,y-dy,1,2*dy+1,ink);
                        Box(x+i,y-dy+1,1,2*dy,i<=0?light:straw);
                    }
                    Box(x-1,y-2,3,5,Tone(1));Dot(x,y-1,Tone(5));
                }
            }
            void Weather(int left, int top, int width, int height)
            {
                // Hairline fractures and missing mortar: no transparent wall holes.
                for (int x = left + 10; x < left + width - 5; x += 29)
                {
                    int y = top + Noise(x, top, 7) % Math.Max(1, height - 13);
                    Line(x, y, x - 3, y + 5, shadow);
                    Line(x - 3, y + 5, x, y + 9, shadow);
                    Line(x, y + 9, x - 2, y + 13, shadow);
                    Dot(x + 1, y + 9, light);
                }
                for (int y = top; y < top + height; y += 4)
                for (int x = left; x < left + width; x += 3)
                    if (Noise(x, y, 9) < 18 && (uint)x < W && (uint)y < H && pixels[y * W + x] >> 24 >= 128)
                        Dot(x, y, StyleMix(pixels[y * W + x], soil, 30));
            }
            void GroundContact()
            {
                // Sampled earth dust / damp tint stays on the structure, never on
                // surrounding terrain. Dry and pale ground reduce green growth.
                int strength = frosty ? 12 : green > 45 ? 18 : 30;
                for (int y = H - 7; y < H - 2; y++) for (int x = 3; x < W - 3; x++)
                {
                    uint c = pixels[y * W + x];
                    if (c >> 24 < 128 || Noise(x / 2, y, 23) % 9 > y - H + 8) continue;
                    Dot(x, y, StyleMix(c, soil, strength));
                }
                if (style == 5) Weather(4, H - 20, W - 8, 17);
            }
            void Vines(int count)
            {
                int length = style == 6 ? Math.Min(H - 12, 65 + green / 3) : 24 + green / 3;
                uint dark = StyleMix(leaf, ink, 42), bright = StyleMix(leaf, straw, frosty ? 55 : 27);
                if (green < 30) { leaf = StyleMix(soil, straw, 40); length = length * 2 / 3; }
                for (int vine = 0; vine < count; vine++)
                {
                    int anchor = vine % 2 == 0 ? 8 + vine * 6 : W - 9 - vine * 5;
                    int start = Math.Max(12, (h.Depth - (h.Kind >= 2 ? 3 : 1)) * 16 - 9);
                    int stop = Math.Min(H - 5, start + length);
                    for (int y = start; y < stop; y++)
                    {
                        int x = anchor + ((y - start) / 6 % 4 - 2);
                        if ((uint)x >= W || pixels[y * W + x] >> 24 < 128) continue;
                        Dot(x, y, dark);
                        if ((y - start) % 5 == 0)
                        {
                            int side = ((y - start) / 5) % 2 == 0 ? -1 : 1;
                            Box(x + side * 3, y, 3, 2, leaf);
                            Box(x + side * 3, y - 1, 2, 1, bright);
                        }
                    }
                }
            }
        }

        // Helpers use the editor's packed ABGR uint format; channel-wise mixing
        // also preserves compatibility with its native 5-bit palette values.
        private uint[] StyleTile(int area, int id) =>
            _masonry != null && _masonry.TryGetValue((area, id), out var p) && p?.Length == 256 ? p : null;

        private uint StyleTone(int area, int id, int percentile)
        {
            var art = StyleTile(area, id);
            if (art == null) return 0xff808080u;
            uint matte = StyleTile(area, 52)?[0] ?? 0;
            var colors = art.Where(c => c >> 24 >= 128 && c != matte).Distinct().OrderBy(StyleLuma).ToArray();
            if (colors.Length == 0) colors = art.Where(c => c >> 24 >= 128).Distinct().OrderBy(StyleLuma).ToArray();
            return colors.Length == 0 ? 0xff808080u : colors[(colors.Length - 1) * Math.Clamp(percentile, 0, 100) / 100];
        }

        private uint StyleGround(House h, out int green, out bool frosty)
        {
            uint fallback = StyleTone(24, 52, 55);
            uint sum = fallback;
            int samples = 0, plants = 0;
            var map = _w?.Painted;
            if (map != null)
            {
                foreach (var (dx, dy) in new[] { (1, -1), (h.Width / 2, -1), (h.Width - 2, -1), (h.Entry, 1), (h.Entry + 1, 1) })
                {
                    int x = h.X + dx, y = h.Front + dy;
                    if ((uint)x >= map.GetLength(1) || (uint)y >= map.GetLength(0)) continue;
                    int id = map[y, x];
                    if (_known != null && _known.TryGetValue(new(x, y), out var m))
                        id = m.Design != null && m.Under >= 0 ? m.Under : m.Tile;
                    var ground = GroundPixels(id);
                    if (ground == null || ground.Length < 256) continue;
                    for (int i = 0; i < 256; i += 17)
                    {
                        uint c = ground[i];
                        if (c >> 24 < 128) continue;
                        int r = (int)(c & 255), g = (int)((c >> 8) & 255), b = (int)((c >> 16) & 255);
                        if (g > r + 5 && g > b) plants++;
                        sum = samples == 0 ? c : StyleMix(sum, c, Math.Max(1, 100 / (samples + 1)));
                        samples++;
                    }
                }
            }
            green = samples == 0 ? 50 : plants * 100 / samples;
            frosty = StyleLuma(sum) > 178 && Math.Abs((int)(sum & 255) - (int)((sum >> 16) & 255)) < 26;
            return sum;
        }

        private static int StyleLuma(uint c) => (int)(((c & 255) * 3 + ((c >> 8) & 255) * 6 + ((c >> 16) & 255)) / 10);
        private static uint StyleMix(uint a, uint b, int percent)
        {
            uint Channel(int shift) => (uint)((((a >> shift) & 255) * (100 - percent) + ((b >> shift) & 255) * percent) / 100) << shift;
            return 0xff000000u | Channel(0) | Channel(8) | Channel(16);
        }
        private static uint StyleValue(uint c, int percent)
        {
            uint Channel(int shift) => (uint)Math.Clamp((int)((c >> shift) & 255) * percent / 100, 0, 255) << shift;
            return 0xff000000u | Channel(0) | Channel(8) | Channel(16);
        }
        private static int StyleGrain(int x, int y, int salt)
        {
            uint n = unchecked((uint)(x * 374761393 + y * 668265263 + salt * 1442695041));
            n = unchecked((n ^ (n >> 13)) * 1274126177u);
            return (int)((n ^ (n >> 16)) & 255);
        }
    }
}
