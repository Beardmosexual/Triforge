using Triforge.Api;
using Color = Microsoft.Xna.Framework.Color;
using Rectangle = Microsoft.Xna.Framework.Rectangle;
using Vector2 = Microsoft.Xna.Framework.Vector2;

namespace Probe;

/// <summary>
/// PUNDER=what: drawings into the game's picture, under its HUD (Game.Ui.Hud.AddUnder), and where the picture shows things
/// (Actor.ShownAt, Game.World.PointOn, ShownView).
///   dark    a darkness with a hole at Link and a warm light at each sprite
///   light   light only, that darkens nothing
///   marks   a green cross at the corner of each body as the picture has it, a red one where the game's frame has it
///   blink   the darkness, one second out of two
///   throw   a drawing that fails at its 100th picture, beside the darkness
///   none    a drawing that draws nothing
/// PUNDERLOG=1: Link's and the view's places at each picture.
/// </summary>
internal static class ProbeUnder
{
    public static void Start(ModContext ctx)
    {
        string what = Game.Launch.Get("PUNDER");
        if (what == null)
            return;
        int pictures = 0;
        bool log = Game.Launch.Get("PUNDERLOG") == "1";
        ctx.Log($"under: {what}");
        Game.Ui.Hud.AddUnder(p =>
        {
            pictures++;
            if (log)
                ctx.Log($"under: picture {pictures} link {Game.Link.X},{Game.Link.Y - Game.Link.Z} shown {Game.Link.ShownAt} view {Game.World.View} shown {Game.World.ShownView} window {p.Width} x {p.Height} view {p.GameView}");
            switch (what)
            {
                case "none":
                    return;
                case "marks":
                    Marks(p);
                    return;
                case "blink" when pictures / 60 % 2 == 0:
                    return;
                default:
                    Veil(p, light: what == "light");
                    return;
            }
        });
        if (what == "throw")
            Game.Ui.Hud.AddUnder(p =>
            {
                p.Fill(new Rectangle(0, 0, 40, 40), Color.Red);
                if (pictures == 100)
                    throw new InvalidOperationException("the trial's own");
            });
    }

    private static void Marks(Triforge.Presentation.Ui.UiPainter p)
    {
        void Cross(float x, float y, Color c)
        {
            var at = Game.World.PointOn(p, x, y);
            int px = (int)MathF.Round(at.X), py = (int)MathF.Round(at.Y), one = Math.Max(1, (int)p.GameScale);
            p.Fill(new Rectangle(px - 3 * one, py, 7 * one, one), c);
            p.Fill(new Rectangle(px, py - 3 * one, one, 7 * one), c);
        }
        void Body(Actor a)
        {
            Cross(a.X, a.Y - a.Z, Color.Red);
            var (x, y) = a.ShownAt;
            Cross(x, y, new Color(0, 255, 0));
        }
        Body(Game.Link);
        foreach (var a in Game.Actors.Sprites)
            Body(a);
        foreach (var a in Game.Actors.Ancillas)
            Body(a);
    }

    private static Color[] s_veil = [];

    private static void Veil(Triforge.Presentation.Ui.UiPainter p, bool light)
    {
        if (!Game.World.IsPlaying && !Game.World.IsOutdoorsOnScreen && !Game.World.IsIndoors)
            return;
        const int cell = 8;
        int w = Math.Max(1, p.GameView.Width / cell), h = Math.Max(1, p.GameView.Height / cell);
        if (s_veil.Length < w * h)
            s_veil = new Color[w * h];
        var (lx, ly) = Game.Link.ShownAt;
        var link = Game.World.PointOn(p, lx + 8, ly + 12);
        var others = new System.Collections.Generic.List<Vector2>();
        foreach (var s in Game.Actors.Sprites)
        {
            var (x, y) = s.ShownAt;
            others.Add(Game.World.PointOn(p, x + 8, y + 8));
        }
        float reach = 56 * p.GameScale, small = 28 * p.GameScale;
        for (int i = 0; i < w * h; i++)
        {
            var at = new Vector2((i % w + 0.5f) * p.GameView.Width / w, (i / w + 0.5f) * p.GameView.Height / h);
            float lit = Math.Clamp(1.4f - Vector2.Distance(at, link) / reach, 0, 1), warm = 0;
            foreach (var o in others)
                warm = Math.Max(warm, Math.Clamp(1.2f - Vector2.Distance(at, o) / small, 0, 1));
            float dark = light ? 0 : 0.85f * (1 - Math.Max(lit, warm * 0.8f));
            s_veil[i] = new Color((int)(warm * 60), (int)(warm * 34), 0, (int)(dark * 255));
        }
        p.Veil(w, h, s_veil, p.GameView);
    }
}
