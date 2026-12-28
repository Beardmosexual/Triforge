using System;
using System.Text.Json.Serialization;
using Triforge.Snes;

namespace Triforge.Modding;

internal enum AtmosphereKind { None, Leaves, Blossoms, Embers, Stardust, Spores, Dust, Fog, Magic, Wisps, UpwardRain }

internal sealed record FieldOverlay(AtmosphereKind Kind = AtmosphereKind.None, int Amount = 55, int Wind = 35, int Speed = 100)
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public AtmosphereKind Second {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int SecondAmount {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool FromBiome {get;init;}
    private static bool Valid(AtmosphereKind kind)=>kind is >=AtmosphereKind.Leaves and <=AtmosphereKind.UpwardRain;
    internal bool Enabled => Valid(Kind) && Amount>0;
    internal bool Stacked => Enabled && Valid(Second) && Second!=Kind && SecondAmount>0;
}

/// <summary>Two optional layers share the same buffer and HUD mask. Previews use their own instance.</summary>
internal sealed class FieldAtmosphere
{
    private static FieldAtmosphere s_game;
    private static FieldOverlay s_options;
    private static bool s_particles;

    internal static void Use(FieldOverlay options)
    {
        if (options?.Enabled != true) options = null;
        s_particles=options!=null || FieldEncounters.Glowing || FieldTerrain.ShowPoison;
        bool glow=Sunlight.Active || s_particles;
        if (s_options == options && (Ppu.FieldEffect != null)==glow) return;
        s_options = options;
        if (!glow) { Ppu.FieldEffect = null; return; }
        s_game ??= new FieldAtmosphere();
        Ppu.FieldEffect = s_game.DrawLine;
    }

    private uint[] _pixels = Array.Empty<uint>(); // AARRGGBB
    private int _width, _height;
    private long _tick = -1;
    private FieldOverlay _options;

    private void DrawLine(Ppu ppu, int y)
    {
        bool modern = (ppu.renderFlags & Ppu.kPpuRenderFlags_NewRenderer) != 0;
        int left = modern ? ppu.extraLeftCur : 0, right = modern ? ppu.extraRightCur : 0;
        int w = 256 + left + right, h = 224 + ppu.extraBottomCur;
        int start = y * (int)ppu.renderPitch + (ppu.extraLeftRight - left) * 4;
        if ((uint)y >= h || start < 0 || start + 4 * w > ppu.renderBuffer.Length) return;
        if(Sunlight.Active)
        {
            Sunlight.DrawLine(ppu,w,h,left,y,start);
            if(!s_particles)return;
        }
        if (_tick != ModHooks.Frame || _width != w || _height != h || _options != s_options)
        {
            Render(w, h, s_options, ModHooks.Frame);
            if(FieldEncounters.Glowing)FieldEncounters.Glow(_pixels,w,h,left,ModHooks.Frame);
            if(FieldTerrain.ShowPoison)FieldTerrain.PoisonBubbles(_pixels,w,h,left,ModHooks.Frame);
            FieldEncounters.DrawVariants(_pixels,w,h,left,ModHooks.Frame);
            FieldEncounters.DrawBoss(_pixels,w,h,left);
        }
        Composite(ppu.renderBuffer, start, y, ppu.brightness, ppu.bgBuffers[0], Ppu.kPpuExtraLeftRight - left);
    }

    // Reuse the game clock, without consuming gameplay RNG or changing motion on an extra render pass.
    internal void Render(int width, int height, FieldOverlay options, long frame)
    {
        _tick = frame; _options = options; _width = width; _height = height;
        if (_pixels.Length != width * height) _pixels = new uint[width * height];
        else Array.Clear(_pixels);
        if (options?.Enabled != true) return;
        double time = frame * (Math.Clamp(options.Speed, 25, 200) / 6000.0);
        double wind = Math.Clamp(options.Wind, -100, 100) / 100.0;
        // Mist fills every pixel, so draw it underneath the particles in either order.
        bool fogBehind=options.Stacked && options.Second==AtmosphereKind.Fog;
        if(fogBehind)Layer(options.Second,options.SecondAmount,time*.77+13,wind,true);
        Layer(options.Kind,options.Amount,time,wind,false);
        if(options.Stacked && !fogBehind)Layer(options.Second,options.SecondAmount,time*.83+7,wind,true);
    }

    private void Layer(AtmosphereKind kind,int power,double t,double wind,bool second)
    {
        int width=_width,height=_height;
        double amount=Math.Clamp(power,0,100)/100.0;
        if (kind == AtmosphereKind.Fog) { Mist(t, amount, wind); return; }
        int density = kind switch
        {
            AtmosphereKind.Leaves => 58, AtmosphereKind.Blossoms => 83, AtmosphereKind.Dust => 148,
            AtmosphereKind.Magic => 46, AtmosphereKind.Spores => 94, AtmosphereKind.Wisps => 25,
            AtmosphereKind.UpwardRain => 102, _ => 82
        };
        int count = Math.Max(1, (int)Math.Round(density * amount * (width + 12) * (height + 12) / (268 * 236.0)));
        // Each index keeps its own phase and depth as the amount changes. Further motes move more slowly.
        for (int i = 0; i < count; i++)
        {
            uint rng = (uint)(i + (second ? 1301 : 1)) * 2654435761u;
            double x0 = Random(ref rng), y0 = Random(ref rng), depth = Random(ref rng);
            double phase = Random(ref rng) * Math.Tau, rate = .67 + Random(ref rng) * .68;
            bool near = depth > .48;
            double z = .45 + depth * .8, a = t * rate + phase, flutter = Math.Sin(a * 2.6);
            double vx = wind * z * (kind == AtmosphereKind.Dust ? 68 : 39);
            double vy = kind switch
            {
                AtmosphereKind.Leaves => 21, AtmosphereKind.Blossoms => 16, AtmosphereKind.Embers => -25,
                AtmosphereKind.Dust => 2, AtmosphereKind.Stardust => 4,
                AtmosphereKind.UpwardRain => -89, AtmosphereKind.Wisps => -11, _ => -8
            };
            double sway = kind is AtmosphereKind.Leaves or AtmosphereKind.Blossoms ? 10 :
                kind==AtmosphereKind.Wisps ? 18 : kind==AtmosphereKind.UpwardRain ? 1 : 4;
            double dx = vx * (t + .33 * Math.Sin(t * 1.3)) + sway * Math.Sin(a * 1.7) + 2 * flutter;
            double dy = vy * z * rate * t + 3.6 * Math.Cos(a * 1.3) + 2.1 * Math.Sin(a * 2);
            int x = Wrap(x0 * (width + 12) + dx, width + 12) - 6;
            int y = Wrap(y0 * (height + 12) + dy, height + 12) - 6;
            int opacity = (int)((125 + 130 * depth) * (.82 + .18 * Math.Sin(phase + t * rate * 2)));
            int pulse = (int)(opacity * (.61 + .39 * Math.Cos(a * 3)));
            int side = flutter >= 0 ? 1 : -1;
            switch (kind)
            {
                case AtmosphereKind.Wisps:
                    // Tiny wandering lights with tapering, wavering tails.
                    int glow=i%3==0?0xb395ff:0x32eec9;
                    int powerNow=Math.Clamp(pulse+40,0,255);
                    Halo(x,y,glow,powerNow,near?8:5);
                    for(int j=1;j<=(near?6:4);j++)
                    {
                        int offset=(int)Math.Round(2*Math.Sin(a-.53*j)-2*Math.Sin(a));
                        Dot(x+offset,y+j,glow,powerNow*(7-j)/9);
                    }
                    Dot(x+1,y,glow,powerNow);
                    Dot(x,y-1,0xbffff7,powerNow);
                    Dot(x,y,0xf4fffa,Math.Min(255,powerNow+30));
                    break;
                case AtmosphereKind.UpwardRain:
                    // The brightest end leads the drop up, against gravity.
                    int length=near?6:4;
                    for(int j=1;j<=length;j++)
                        Dot(x-(int)Math.Round(wind*j*.38),y+j,i%3==0?0x9773ff:0x51bdff,
                            opacity*(length+1-j)/(length+2));
                    Dot(x,y,0xdbfaff,opacity);
                    if(near && pulse>148)Dot(x+1,y+1,0xa6dfff,pulse/2);
                    break;
                case AtmosphereKind.Leaves:
                case AtmosphereKind.Blossoms:
                    bool pink = kind == AtmosphereKind.Blossoms;
                    int dark = pink ? 0xcf5b85 : (i % 3 == 0 ? 0x874422 : 0x3a642b);
                    int mid = pink ? 0xffa6c9 : (i % 3 == 0 ? 0xe58a33 : 0x9fbd39);
                    int light = pink ? 0xffebef : (i % 3 == 0 ? 0xffcd57 : 0xd8ef70);
                    Dot(x, y + 1, dark, opacity);
                    Dot(x, y, mid, opacity);
                    Dot(x + side, y - 1, light, opacity);
                    if (Math.Abs(flutter) > .32)
                    {
                        Dot(x + side, y, mid, opacity);
                        Dot(x, y - 1, light, opacity);
                        if (near)
                        {
                            Dot(x - side, y, mid, opacity);
                            Dot(x - side, y + 1, dark, opacity);
                            Dot(x + 2 * side, y - 1, pink ? mid : dark, opacity);
                            if (pink) Dot(x, y - 2, light, opacity);
                            else Dot(x - 2 * side, y + 2, dark, opacity);
                        }
                    }
                    break;
                case AtmosphereKind.Embers:
                    Halo(x, y, 0xff5417, opacity, near ? 4 : 2);
                    Dot(x - Math.Sign(wind), y + 2, 0xf3421d, pulse / 2);
                    Dot(x, y + 1, 0xff721d, opacity);
                    Dot(x, y, 0xffdd64, Math.Min(255, pulse + 90));
                    break;
                case AtmosphereKind.Stardust:
                    Halo(x, y, 0xffcb5d, pulse, 3);
                    if (pulse > 105) Star(x, y, 0xffdf8f, pulse, pulse > 168 ? 2 : 1);
                    Dot(x, y, 0xffffe2, Math.Min(255, pulse + 45));
                    break;
                case AtmosphereKind.Spores:
                    int color = i % 3 == 0 ? 0x8bf5d1 : 0xdafa80;
                    Halo(x, y, color, pulse, near ? 4 : 2);
                    if (near) { Dot(x + 1, y, color, opacity); Dot(x, y + 1, color, opacity); }
                    Dot(x, y, 0xf5ffd0, opacity);
                    if (i % 4 == 0) Dot(x + 3, y + side * 2, color, pulse);
                    break;
                case AtmosphereKind.Dust:
                    Dot(x, y, 0xffdb9d, opacity * 3 / 4);
                    if (near) Dot(x - 1, y, 0xeab377, opacity / 2);
                    if (near && Math.Abs(wind) > .4)
                        Dot(x - 2 * Math.Sign(wind), y, 0xffcd88, opacity / 3);
                    break;
                case AtmosphereKind.Magic:
                    int tint = i % 2 == 0 ? 0x64faff : 0xe7a1ff;
                    Halo(x, y, tint, opacity, near ? 5 : 3);
                    if (near && pulse > 100)
                    {
                        for (int s = -1; s <= 1; s += 2)
                        {
                            Dot(x + s, y - 1, tint, pulse); Dot(x + s, y + 1, tint, pulse);
                            Dot(x, y + 2 * s, 0xffffff, pulse);
                        }
                        Dot(x, y + 3, tint, pulse / 2);
                    }
                    else Star(x, y, tint, pulse, 1);
                    Dot(x, y, 0xfcf8ff, opacity);
                    Dot(x + (int)(3 * Math.Cos(a * 2)), y + (int)(3 * Math.Sin(a * 2)), tint, pulse);
                    break;
            }
        }
    }

    private static double Random(ref uint bits)
    {
        bits ^= bits << 13; bits ^= bits >> 17; bits ^= bits << 5;
        return bits / 4294967296.0;
    }

    private static int Wrap(double x, int size) => (int)(x - size * Math.Floor(x / size));

    private void Dot(int x, int y, int color, int alpha)
    {
        if ((uint)x >= _width || (uint)y >= _height || alpha <= 0) return;
        ref uint dst = ref _pixels[y * _width + x];
        if (alpha >= dst >> 24) dst = (uint)alpha << 24 | (uint)color;
    }

    private void Halo(int x, int y, int color, int alpha, int radius)
    {
        int rr = radius * radius;
        for (int j = 1 - radius; j < radius; j++)
            for (int i = 1 - radius; i < radius; i++)
            {
                int v = rr - i * i - j * j;
                if (v > 0) Dot(x + i, y + j, color, alpha * v * v / (3 * rr * rr));
            }
    }

    private void Star(int x, int y, int color, int alpha, int radius)
    {
        for (int i = 1; i <= radius; i++)
        {
            Dot(x - i, y, color, alpha / i); Dot(x + i, y, color, alpha / i);
            Dot(x, y - i, color, alpha / i); Dot(x, y + i, color, alpha / i);
        }
    }

    // Seamless bands of mist at three scales. Compute the texture only when a map first uses fog.
    private static readonly Lazy<byte[]> Clouds = new(BuildClouds);
    private static byte[] BuildClouds()
    {
        var noise = new double[64 * 64];
        uint seed = 67103;
        for (int i = 0; i < noise.Length; i++) noise[i] = Random(ref seed);
        static double Smooth(double v) => v * v * (3 - 2 * v);
        static double Mix(double a, double b, double f) => a + (b - a) * f;
        double Sample(int x, int y, int scale)
        {
            int u = x / scale, v = y / scale, mask = 512 / scale - 1;
            double f = Smooth(x % scale / (double)scale), g = Smooth(y % scale / (double)scale);
            double At(int i, int j) => noise[(j & mask) * 64 + (i & mask)];
            return Mix(Mix(At(u,v), At(u+1,v), f), Mix(At(u,v+1), At(u+1,v+1), f), g);
        }
        var pixels = new byte[512 * 512];
        for (int y = 0; y < 512; y++)
            for (int x = 0; x < 512; x++)
                pixels[512 * y + x] = (byte)(144 * Sample(x,y,64) + 78 * Sample(x,y,32) + 33 * Sample(x,y,8));
        return pixels;
    }

    private void Mist(double t, double amount, double wind)
    {
        var cloud = Clouds.Value;
        // Subpixel scrolling avoids the visible one-pixel steps of slow-moving banks.
        int u = Wrap(-t * wind * 25 * 256, 512 * 256), v = Wrap(-t * wind * 11 * 256, 512 * 256);
        int h = Wrap(t * 3 * 256, 512 * 256), k = Wrap(-t * 1.8 * 256, 512 * 256);
        static int Read(byte[] img, int x, int y)
        {
            int j = (y >> 8 & 511) * 512, l = (j + 512) & (512 * 512 - 1);
            int a = (x >> 8) & 511, b = (a + 1) & 511, f = x & 255, g = y & 255;
            int first = img[j+a] * (256-f) + img[j+b] * f;
            int second = img[l+a] * (256-f) + img[l+b] * f;
            return (first * (256-g) + second * g) >> 16;
        }
        for (int y = 0; y < _height; y++)
        {
            int r = 512 * y + h, s = 256 * y + k;
            for (int x = 0; x < _width; x++)
            {
                int n = Read(cloud, x * 256 + u, r) + Read(cloud, x * 256 + v, s);
                int alpha = (int)(amount * Math.Clamp((n - 112) * .58, 9, 164));
                _pixels[y * _width + x] = ((uint)alpha << 24) | 0xdbe8ef;
            }
        }
    }

    internal void Composite(byte[] bgra, int offset, int y, int brightness = 15, ushort[] layers = null, int start = 0)
    {
        int row = y * _width;
        for (int x = 0; x < _width; x++, offset += 4)
        {
            uint c = _pixels[row + x];
            if (c == 0 || (layers != null && (layers[start + x] & 0xf00) == 0x200)) continue; // BG3 text and HUD
            int a = (int)(c >> 24);
            for (int channel = 0; channel < 3; channel++, c >>= 8)
            {
                int original = bgra[offset + channel];
                int color = (int)(c & 255) * brightness / 15;
                bgra[offset + channel] = (byte)(original + ((color - original) * a) / 255);
            }
        }
    }
}
