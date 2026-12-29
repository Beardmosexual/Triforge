using System;
using System.Collections.Generic;
using System.Linq;

namespace Triforge.Api;

// Cutscene: more than one at a time, its picture, its time, and skipping it.
public sealed partial class Cutscene
{
    // ---- the player and it

    /// <summary>The player can skip it: he holds <see cref="GameCutscenes.SkipButton"/>. All its actions run nevertheless, and everybody stands where they would (false).</summary>
    public bool CanSkip { get; set; }
    /// <summary>Nothing hurts Link while it runs (false).</summary>
    public bool KeepsLinkSafe { get; set; }
    /// <summary>It is over; true: the player skipped it.</summary>
    public Action<bool> Ended { get; set; }

    /// <summary><see cref="CanSkip"/>, to say among its steps.</summary>
    public Cutscene Skippable(bool can = true)
    {
        CanSkip = can;
        return this;
    }

    /// <summary><see cref="KeepsLinkSafe"/>, to say among its steps.</summary>
    public Cutscene Safe(bool safe = true)
    {
        KeepsLinkSafe = safe;
        return this;
    }

    // ---- side by side

    /// <summary>
    /// Several parts at the same time, each with steps of its own; it goes on once all of them are over.
    /// <code>
    /// var (tobias, mira) = (ctx.AddCompanion("tobias", "Tobias"), ctx.AddCompanion("mira", "Mira"));
    /// new Cutscene().Together(
    ///     a => a.Walk(tobias, 600, 400).Emote(tobias, SceneEmote.Surprise),
    ///     b => b.Wait(20).Walk(mira, 640, 400).Say("There he is!"),
    ///     c => c.CameraTo(620, 380));
    /// </code>
    /// </summary>
    public Cutscene Together(params Action<Cutscene>[] parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        _steps.Add(() =>
        {
            var all = parts.Select(Part).ToList();
            var st = new Step();
            st.Update = _ =>
            {
                (st.Held, st.PassButtons) = (0, false);
                foreach (var part in all.ToArray())
                {
                    if (!part.Advance())
                    {
                        all.Remove(part);
                        continue;
                    }
                    st.Held |= part.Held;
                    st.PassButtons |= part.PassButtons;
                }
                return all.Count == 0;
            };
            st.Skip = () => all.ForEach(p => p.Jump());
            st.Cut = () => all.ForEach(p => p.Cut());
            return st;
        });
        return this;
    }

    /// <summary>A part that begins now and goes on beside the steps after it. The scene ends when it is over too.</summary>
    public Cutscene Meanwhile(Action<Cutscene> part)
    {
        ArgumentNullException.ThrowIfNull(part);
        _steps.Add(() =>
        {
            void Begin() => Host._side.Add(Part(part));
            return new Step { Update = _ => { Begin(); return true; }, Skip = Begin };
        });
        return this;
    }

    private Cutscene Part(Action<Cutscene> make)
    {
        var part = new Cutscene { _root = Root };
        make(part);
        part.Rewind();
        return part;
    }

    /// <summary>
    /// Steps chosen only when it comes there: by what the player did, who is with him, what was answered.
    /// </summary>
    public Cutscene Then(Action<Cutscene> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        _steps.Add(() => new Step { Update = _ => { Insert(steps); return true; }, Skip = () => Insert(steps) });
        return this;
    }

    private readonly List<(int At, int Count)> _put = new();   // (steps a run put in: taken out before the next)

    private void Insert(Action<Cutscene> steps)
    {
        var host = Host;
        var part = new Cutscene { _root = Root, _host = host };
        steps(part);
        host._steps.InsertRange(host._index + 1, part._steps);
        host._put.Add((host._index + 1, part._steps.Count));
    }

    private void TakeOut()
    {
        for (int i = _put.Count - 1; i >= 0; i--)
            _steps.RemoveRange(_put[i].At, _put[i].Count);
        _put.Clear();
    }

    /// <summary>Asks the player, with two or three answers, and goes on with the steps of the one he picked. A scene skipped stops here.</summary>
    public Cutscene Ask(string question, params (string Answer, Action<Cutscene> Then)[] answers)
    {
        ArgumentNullException.ThrowIfNull(answers);
        if (answers.Length is < 2 or > 3)
            throw new ArgumentException("two or three answers", nameof(answers));
        _steps.Add(() =>
        {
            int? picked = null;
            bool asked = false;
            return new Step
            {
                PassButtons = true, Stops = true,
                Update = _ =>
                {
                    asked |= !asked && TextRegistry.Instance.Ask(question, answers.Select(a => a.Answer).ToArray(), n => picked = n);
                    if (picked is not { } n)
                        return false;
                    if (answers[Math.Clamp(n, 0, answers.Length - 1)].Then is { } then)
                        Insert(then);
                    return true;
                },
                Skip = () => { if (answers[0].Then is { } then) Insert(then); },
            };
        });
        return this;
    }

    // ---- who plays in it (one who is gone in the middle of it, an enemy beaten: it goes on without him)

    /// <summary>Somebody walks straight there (his top left, world pixels), at so many 1/16 pixels a frame. Link: his own way of walking.</summary>
    public Cutscene Walk(SceneActor who, int x, int y, int speed = 16)
    {
        ArgumentNullException.ThrowIfNull(who);
        if (who.IsLink)
            return Walk(x, y);
        _steps.Add(() => Walking(who, () => (x, y), speed));
        return this;
    }

    /// <summary>Somebody walks so far from where he is then.</summary>
    public Cutscene WalkBy(SceneActor who, int dx, int dy, int speed = 16)
    {
        ArgumentNullException.ThrowIfNull(who);
        if (who.IsLink)
            return WalkBy(dx, dy);
        _steps.Add(() => Walking(who, () => who.Place is var (x, y) ? (x + dx, y + dy) : default, speed));
        return this;
    }

    private Step Walking(SceneActor who, Func<(int X, int Y)> where, int speed)
    {
        (int X, int Y) from = default, to = default;
        int length = 0, gone = 0;
        bool begun = false;
        void Begin()
        {
            begun = true;
            Has(who);
            (from, to) = (who.Place, where());
            int dx = to.X - from.X, dy = to.Y - from.Y;
            length = (int)Math.Sqrt((double)dx * dx + dy * dy) * 16;
            if (length > 0)
                who.Face(Math.Abs(dx) > Math.Abs(dy) ? dx < 0 ? Facing.Left : Facing.Right : dy < 0 ? Facing.Up : Facing.Down);
        }
        return new Step
        {
            Update = _ =>
            {
                if (!who.IsThere)
                    return true;
                if (!begun)
                    Begin();
                gone = Math.Min(length, gone + Math.Max(1, speed));
                if (length > 0)
                    who.Put(from.X + (int)((long)(to.X - from.X) * gone / length), from.Y + (int)((long)(to.Y - from.Y) * gone / length));
                bool there = gone >= length;
                who.Lead(!there);
                if (there)
                    who.Put(to.X, to.Y);
                return there;
            },
            Skip = () =>
            {
                if (!begun)
                    Begin();
                who.Put(to.X, to.Y);
            },
        };
    }

    /// <summary>The scene has no more for him: a companion goes back to what he was told, beside the steps after it.</summary>
    public Cutscene Release(SceneActor who)
    {
        ArgumentNullException.ThrowIfNull(who);
        return Do(() => Root._cast.RemoveAll(a => a.Is(who)));
    }

    /// <summary>Somebody is there at once.</summary>
    public Cutscene Put(SceneActor who, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(who);
        return Do(() =>
        {
            Has(who);
            who.Put(x, y);
        });
    }

    /// <summary>Somebody turns that way.</summary>
    public Cutscene Face(SceneActor who, Facing facing)
    {
        ArgumentNullException.ThrowIfNull(who);
        return who.IsLink ? Face(facing) : Do(() => who.Face(facing));
    }

    /// <summary>Somebody turns to somebody else.</summary>
    public Cutscene Face(SceneActor who, SceneActor other)
    {
        ArgumentNullException.ThrowIfNull(who);
        ArgumentNullException.ThrowIfNull(other);
        return Do(() =>
        {
            var (x, y) = who.Middle;
            var (ox, oy) = other.Middle;
            who.Face(GamePeople.Instance.Toward(x, y, ox, oy));
        });
    }

    /// <summary>Somebody leaps up where he is (not Link).</summary>
    public Cutscene Jump(SceneActor who, int height = 12, int frames = 20)
    {
        ArgumentNullException.ThrowIfNull(who);
        _steps.Add(() => new Step
        {
            Update = f =>
            {
                if (!who.IsThere)
                    return true;
                double t = Math.Min(1, f / (double)Math.Max(1, frames));
                Has(who);
                who.Lead(false, (int)Math.Round(4 * height * t * (1 - t)));
                return f >= frames;
            },
            Skip = () => who.Lead(false),
            Cut = () => who.Lead(false),
        });
        return this;
    }

    /// <summary>A sign pops up over somebody's head for so many frames.</summary>
    public Cutscene Emote(SceneActor who, SceneEmote emote, int frames = 50)
    {
        ArgumentNullException.ThrowIfNull(who);
        return EmoteOf(who, () => Triforge.Modding.EventBalloon.Picture((int)emote), frames);
    }

    /// <summary>A picture of the mod's own pops up over somebody's head.</summary>
    public Cutscene Emote(SceneActor who, ModImage picture, int frames = 50)
    {
        ArgumentNullException.ThrowIfNull(who);
        ArgumentNullException.ThrowIfNull(picture);
        return EmoteOf(who, () => picture, frames);
    }

    private Cutscene EmoteOf(SceneActor who, Func<ModImage> picture, int frames)
    {
        _steps.Add(() => new Step
        {
            Update = f =>
            {
                if (f >= frames || !who.IsThere)
                    return true;
                var image = picture();
                var (x, y) = who.Top;
                GraphicsRegistry.Instance.DrawWorldInFront(image, f / 8 % image.FrameCount, x - image.FrameWidth / 2, y - image.FrameHeight + Math.Max(0, 6 - f), 3);
                return false;
            },
        });
        return this;
    }

    // ---- its picture

    /// <summary>
    /// Black bars at the top and the bottom, each that part of the picture's height (0.12), as in a film; the HUD goes away with them.
    /// 0: gone again. They go by themselves when the scene is over. It does not wait for them.
    /// </summary>
    public Cutscene Bars(double height = 0.12, int frames = 30) => Do(() =>
    {
        SceneStage.Show();
        SceneStage.Bars.To(Math.Clamp(height, 0, 0.45), frames);
    });

    /// <summary>The world goes into a color, 1 all of it, 0 as it was, and it waits until it has. Texts stay to be read.</summary>
    /// <param name="to">How much of the color: 0 to 1.</param>
    /// <param name="frames">How long it takes.</param>
    /// <param name="color">0xAABBGGRR; black when left out.</param>
    public Cutscene Fade(double to = 1, int frames = 40, uint color = 0xff000000)
    {
        void Set(int over)
        {
            SceneStage.Show();
            SceneStage.Color = color;
            SceneStage.Fade.To(Math.Clamp(to, 0, 1), over);
        }
        _steps.Add(() => new Step
        {
            Update = f =>
            {
                if (f == 0)
                    Set(frames);
                return f >= frames;
            },
            Skip = () => Set(1),
        });
        return this;
    }

    /// <summary>
    /// Words at the bottom of the picture for so many frames, without a box and without a button: what is told, or sung. It waits until
    /// they are gone; beside other steps: in <see cref="Meanwhile"/>.
    /// </summary>
    public Cutscene Caption(string text, int frames = 120)
    {
        _steps.Add(() => new Step
        {
            Update = f =>
            {
                if (f >= frames)
                {
                    SceneStage.Say(null, 0);
                    return true;
                }
                SceneStage.Say(text, Math.Clamp(Math.Min(f / 10.0, (frames - f) / 10.0), 0, 1));
                return false;
            },
            Skip = () => SceneStage.Say(null, 0),
            Cut = () => SceneStage.Say(null, 0),
        });
        return this;
    }

    /// <summary>The ground shakes for so many frames. It does not wait.</summary>
    public Cutscene Shake(int frames = 40)
    {
        _steps.Add(() => new Step { Update = _ => { SceneStage.Shaking = Math.Max(SceneStage.Shaking, frames); return true; } });
        return this;
    }

    /// <summary>The camera stays on somebody who moves, until the next step that moves it (<see cref="CameraBack"/>: to Link).</summary>
    public Cutscene CameraOn(SceneActor who, int speed = 2)
    {
        ArgumentNullException.ThrowIfNull(who);
        return Do(() => (SceneStage.Watched, SceneStage.WatchSpeed) = (who, speed));
    }

    // ---- its time

    /// <summary>Frames since it began (a part of a scene: since the scene did).</summary>
    public int Clock => Root._clock;

    /// <summary>Waits until so many frames after it began. A moment that is over already does not wait.</summary>
    public Cutscene At(int frame)
    {
        _steps.Add(() => new Step { Update = _ => Clock >= frame });
        return this;
    }

    private double _tempo = 120;
    private int _first;

    /// <summary>Starts a piece of the game's music, and counts its beats from here (<see cref="AtBeat"/>).</summary>
    /// <param name="track">What is played.</param>
    /// <param name="beatsPerMinute">How fast it goes.</param>
    /// <param name="firstBeat">Frames until its first beat.</param>
    public Cutscene Music(MusicTrack track, double beatsPerMinute = 120, int firstBeat = 0) =>
        Do(() => GameSound.Instance.PlayMusic(track)).Beats(beatsPerMinute, firstBeat);

    /// <summary>Counts beats from here, for music the mod started by itself: beat 0 is in <paramref name="firstBeat"/> frames.</summary>
    public Cutscene Beats(double beatsPerMinute, int firstBeat = 0)
    {
        if (!(beatsPerMinute > 0))
            throw new ArgumentOutOfRangeException(nameof(beatsPerMinute));
        return Do(() => (Root._tempo, Root._first) = (beatsPerMinute, Clock + firstBeat));
    }

    /// <summary>Waits for a beat of the music, counted from 0; parts of a beat too (3.5). <see cref="Music"/> or <see cref="Beats"/> comes first.</summary>
    public Cutscene AtBeat(double beat)
    {
        _steps.Add(() => new Step { Update = _ => Clock >= Root._first + (int)Math.Round(beat * 3600 / Root._tempo) });
        return this;
    }

    /// <summary>Runs an action each frame, for so many frames: how much of it is over, 0 to 1. Skipped, it runs once more with 1.</summary>
    public Cutscene Over(int frames, Action<double> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        _steps.Add(() => new Step
        {
            Update = f =>
            {
                action(Math.Min(1, f / (double)Math.Max(1, frames)));
                return f >= frames;
            },
            Skip = () => action(1),
        });
        return this;
    }
}
