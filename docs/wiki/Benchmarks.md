# Benchmarks

A benchmark plays a recorded playthrough by itself, always the same one, and measures how fast the device draws it. Given with your mod, it tells your
players which settings suit their device. It tells you what your mod costs, and if your last change made it faster or slower.

This page is for a mod's maker: making one, giving it with the mod, and updating it with each version. **None of it needs code.** How players run one and read the results is in
[Running a benchmark](Running-a-Benchmark).

## In short

1. Go where your mod works the most.
2. Options, **SYSTEM**, **Benchmark**, **Record one from here**: the game makes a new game in that place, and you play the section. Do the same for the other places, then save.
3. **For mod makers**, your mod: **Add one of yours**, then **Settings to weigh**.
4. Publish the mod. The benchmark is part of its `.tfmod`.
5. At each new version: **For mod makers**, your mod, its benchmark, **Update the replay**, save, publish.

## Two kinds of benchmark

| | Made with | What the file holds | Can be in a mod |
|---|---|---|---|
| **From a new game** | **Record one from here** | The place, Link's items and the buttons pressed. | Yes |
| **From a replay** | **From what you just played**, **From a replay file** | Moments of the game as they were, encrypted, so some of its graphics and sounds. | No: for yourself only |

Nothing of the original game may be in a mod. The second kind is refused by **Add one of yours**, and a mod that has one is not compiled.

## 1. Record it

Run your mod from its build (**Play** in Visual Studio), with the other mods off. Save your own game first if you want to keep it.

1. **Go where the first section should begin**, with the items Link should have.
2. Options, **SYSTEM**, **Benchmark**, **Record one from here**. The game makes a new game, gives Link the items and hearts he has now, and puts him on the same spot.
3. **Play the section.** All that you do is recorded. `Tab` (or L3) when you are done: the editor opens, and what you played is its first section.
4. **For another place**, choose **Play from here** and walk to it, then `Tab` and **New game here**. Play it, and `Tab`.

- Go where your mod costs the most, and to one quiet place to compare with. Three or four sections of 10 to 30 seconds make a good benchmark.
- Walk as a player would. To have the water, the lights or the rain weighed, there must be some in the picture.
- **The place begins as if Link had just arrived.** The enemies are back at their places, the doors and chests are closed again, and the mods begin afresh, with no time passed and no weather
  of before. How far the story is comes along; what was done in each room does not.
- Link must be standing free. A few places cannot begin one, such as the Master Sword's glade and Zora's Domain: the game says so. Begin beside them and walk in.

## 2. Mark the sections

The editor can be used with the mouse, the keyboard or a controller.

| Button | Key | What it does |
|---|---|---|
| **New section** | | Adds one from the moment shown. |
| **New game here** | | Makes a new game in the place shown, to play another section from. |
| **Play from here** | | Gives you Link from the moment shown, until `Tab`. |
| **Start here**, **End here** | `I`, `O` | The section chosen begins, or ends, at the moment shown. Its ends can be dragged on the bar too. |
| **Split here** | `K` | Cuts the section in two. |
| **Remove** | `Delete` | Takes the section chosen out. Only its mark goes: the recording is not changed. |
| **Name** | | What the results call it: "Village", "Storm". |
| **Try it** | | Plays it at once, then comes back here. |
| **Save benchmark** | | Asks for its name and what it is for, then writes it in the profile's `benchmarks` folder. |

**To cut a chunk out of the middle**, split at its start, split again at its end, and remove the part between.

A section can begin anywhere in what you played after a new game. Before the benchmark starts, the game plays from there to each section unseen, behind a progress bar: a section that begins late makes the player wait
longer. When it is far from the new game, make another one closer.

When it is saved, the bar says **Saved, it can be part of a mod**. If it says **Saved, for yourself only**, a section is in the part of a replay with no new game before it: go to where that section begins, choose
**New game here**, and play it again.

Saving plays the sections once with the mods that are on: make it with your mod on, and no other it does not need.

## 3. Put it in the mod

**SYSTEM**, **Benchmark**, **For mod makers** has a page for each mod you are making:

| | |
|---|---|
| **Settings to weigh** | Every switch, choice and slider of the mod's menus. Those you choose are turned off and on by a benchmark, and the player is told what each one costs and which to change. |
| **Its benchmarks** | Those in the mod, with the version of the mod they were made with. |
| **Add one of yours** | Puts a copy of a benchmark you made from a new game in the mod. It is named after the mod; a second one gets a number. |

Choose only settings that change the picture: see [Having your mod's settings weighed](#having-your-mods-settings-weighed).

**Your mod is not in the list?** The page is only for a mod that runs from its maker's build: **Play** in Visual Studio, or a folder you built into `Mods`. A mod installed from a
`.tfmod` cannot be changed there, and a benchmark put in its folder afterwards is not shown as the mod's: what comes under a mod's name is what its maker published. Players
can still make benchmarks of their own; those are listed under **Your own**.

What you choose is kept in the project's `Package/Benchmarks` folder, beside the mod's icon: keep it with your source. With no project of the mod template, it is in the
`Benchmarks` folder of the build.

## 4. Publish

Nothing more to do: **Publish**, then **Compile**, puts the folder in the mod's `.tfmod`, and you send that file as always (see [Publishing a mod](Publishing-a-Mod)). The build reminds you
when one was made with another version of the mod. Players find it in their Benchmark list, under the mod's name.
A benchmark plays with the version of Triforge it was made with and the newer ones; an older one says that it is of a newer version.

## 5. Update it with the mod

A new version of your mod, or of Triforge, can make a guard turn another way, and Link then walks into a wall. The results say so ("Link left the recorded path"),
`BenchmarkResult.IsComparable` is false, and the next section begins right again. So, for each version:

1. Give the mod its new version number and run it from its build.
2. **For mod makers**, your mod, its benchmark. **Made with version** says which one it has.
3. **Update the replay**: the editor opens with its sections. **Try it**, and look at each one.
4. If Link goes where he should, **Save benchmark**: it is played again with this version, and takes the old one's place in the mod.
5. If he does not, change the section, or remove it and play the place again with **New game here**. You can also record a new one, add it, and take the old one out with **Take it out of the mod**.
6. Publish. Players get the new one with the mod's update.

With nobody there, the same is done by `Triforge --benchmark-editor FILE --TF_BENCHMAKE=`.

## What is in the file

One made **from a new game** holds, for each new game, the place, Link's items and hearts, how far the story is, and the buttons pressed. With them are the names of the sections, where Link was once a second (to tell when he
leaves the path), and which mods and versions were on. It is a few KB. There is nothing of the original game in it, and no name of yours.

One made **from a replay** holds moments of the game, with the state of its mods. It holds no ROM, and the moments open only for someone who has the game, but they have graphics and sounds in them: keep it for yourself. The names of the
save's files are replaced with "Link"; a text already drawn on the screen when a section begins stays as it was.

A mod's code can give one (of the first kind) from elsewhere in its folder, or say more of it:

```csharp
public override void Load(ModContext context) =>
    context.AddBenchmark("Files/storm.tfbench", "A storm in Kakariko: the most rain there can be.");
```

## Measuring a part of your mod

```csharp
using Microsoft.Xna.Framework;

var drops = new List<Point>();
Game.Ui.Hud.AddFixed(p =>
{
    using (Game.Benchmarks.Measure("Rain drops"))
        foreach (var drop in drops)
            p.Fill(new Rectangle(drop.X, drop.Y, 2, 8), Color.LightBlue);
    Game.Benchmarks.Count("Drops", drops.Count);
});
```

Both show on the **Mods** page, with their average and their most. They do nothing while no benchmark measures, so they can stay in the mod you publish.

## Having your mod's settings weighed

Choose them in the game: **For mod makers**, your mod, **Settings to weigh**. Every switch, choice and slider of the menus made with [ModMenu](ModMenu) is there,
submenus too, and so are the mod's lines in the game's own options. A setting with several choices is weighed against the one you pick: the
one that costs the least. If you rename a setting later, choose it again.

A setting that is on a screen the mod draws itself needs a line of code:

```csharp
context.AddBenchmarkSetting("Standing grass", () => context.Settings.Get("Grass", true), v => context.Settings.Set("Grass", v));
context.AddBenchmarkSetting("Rain", new[] { "Light", "Heavy" }, () => context.Settings.Get("Rain", 1), v => context.Settings.Set("Rain", v),
    lightest: 0, enabled: () => context.Settings.Get("Weather", true));
```

The benchmark turns each one off and on again, tells under your mod's name what it costs, and advises to turn it off on a device that needs it. A setting
with several choices is weighed against its `lightest`. Your menu stays as it is: this only tells the benchmark how to read and change them.

Chosen in the game or given in code, the same holds:

- **Only what changes the picture**: grass, rain, shadows, particles. A setting that changes how the game plays would make Link leave the recorded path.
- **It must act at once**: it is set several times a second. If turning it on loads a file or draws a big picture, keep that ready.
- **Nothing is written meanwhile** in your mod's `Settings`, and the player's choices come back at the end, stopped or finished. If you keep
  your settings elsewhere, do not write them while `Game.Benchmarks.IsRunning`.

## Knowing that one runs, and running one

```csharp
bool hints = true;
Game.Benchmarks.Started.Subscribe(b => hints = false);          // nobody is there to read them
Game.Benchmarks.SectionStarted.Subscribe(s => Log($"{s.Name}, pass {s.Pass + 1}"));
Game.Benchmarks.Finished.Subscribe(r => Log($"{r.Overall.AverageFps:0} FPS, 1% low {r.Overall.Low1Fps:0}"));
Game.Benchmarks.Ended.Subscribe(() => hints = true);           // finished or stopped

// from a button of the mod's own menu
var storm = context.AddBenchmark("Files/storm.tfbench");
string why = Game.Benchmarks.Run(storm, new BenchmarkOptions { Picture = BenchmarkPicture.Balanced, Passes = 2, WeighsSettings = true, ShowsResults = false });
```

`Run` gives the reason when it cannot, null when it plays. Ask the player first: it takes the game from them. With `ShowsResults = false`
the results are yours to show, from `Finished`. See [GameBenchmarks](GameBenchmarks) and [BenchmarkResult](BenchmarkResult).

**Keep the playthrough the same.** A mod that takes a number at random or reads the clock in what changes play makes Link leave the path.
What only changes the picture is free.

## Without anyone there

```
Triforge --benchmark storm.tfbench --TF_BENCHMARK=beautiful,3
```

plays it three times in Beautiful, writes the results and closes the game. The words: `own`, `fast`, `balanced` or `beautiful`, how many
passes, `capped` to keep the FPS limit, and `weigh` to weigh each setting. Run it before and after a change, and compare the two `.json` files.
