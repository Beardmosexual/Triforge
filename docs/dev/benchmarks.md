# Benchmarks: Triforge's own, and how they work

For whoever makes Triforge. The players' page is `docs/wiki/Running-a-Benchmark.md`, the mod makers' is `docs/wiki/Benchmarks.md`.

## Triforge's default benchmark

The benchmarks in `src/Triforge/Benchmarks` are built into the program: every player has them, first in the list, under "Triforge", phones included. There is one, `Triforge.tfbench`, of 39 seconds and 4 KB:

| Section | What it is for |
|---|---|
| **Kakariko** | Outdoors with people and many houses: from the south path, past the market, up the stairs. |
| **Lake Hylia** | The water: Link jumps in and swims between the islands. |
| **Dark room** | The Eastern Palace: Link lights its three torches one by one, with ten enemies around him. |
| **Fight** | Two soldiers beside Link's house, under the clouds' shadows. |

It was recorded with no mods. It holds the four places, Link's items and the buttons pressed, nothing of the original game: `ReplayFile.HasStates` is false. Its buttons were written by hand, so Link does the same without a pause.
It can be changed, or replaced by another, in the game with no code and no file to move.

### Making another

1. **Record.** Run Triforge from its source (`dotnet run --project src/Triforge.Launcher`, or your IDE), with a profile that has **no mods**. Go where the first section should begin, with the items Link should have, then
   Options, **SYSTEM**, **Benchmark**, **Record one from here**. The game makes a new game there, and all you play from it is recorded: 10 to 30 seconds are enough. `Tab` (or L3) opens the editor.
2. **The other sections.** **Play from here** gives you Link: go to the next place (Kakariko and its crowd, the lake with the HD water in view, a dark room with torches, a fight), `Tab`, **New game here**, play it, `Tab`. **Name** them,
   move their ends, and **Try it**. **Save benchmark** writes the file in the profile's `benchmarks` folder.
3. **Make it Triforge's.** Back in **Benchmark**: **For mod makers**, **Triforge**, **Add one of yours**, and choose it. A copy named "Triforge" is written in `src/Triforge/Benchmarks`. One made from a replay is refused.
4. **Commit** that file. The next build has it.

The **Triforge** line is there only when a folder above the running program has `Triforge.csproj`: a player's download never shows it, and nothing in it can change the default benchmarks.

### At each release

A change to how the game plays (a guard, a door, a speed) can make Link leave the recorded path. Before `tools/package-release.sh`:

1. Run Triforge from its source. **For mod makers**, **Triforge**, the benchmark: **Made with version** tells which one it has.
2. **Update the replay**, **Try it**. If Link goes where he should, **Save benchmark**: it takes the old one's place. If not, move the section, or play it again with **New game here**.
3. Commit the file.

To know if it is needed, with nobody there:

```
Triforge --benchmark src/Triforge/Benchmarks/Triforge.tfbench --TF_BENCHMARK=own
```

`exact` in the `.json` it writes (the profile's `benchmarks/results`) is true when every second was the recorded one, and `onPathPercent` is how long Link was where he should be.

### Things to know

- **Changing it changes what is compared.** A result is compared only with one of the same benchmark; a new recording begins again from nothing.
- **What the file holds.** For each new game: the place, Link's items (`0x7EF340` to `0x7EF38B`), the story (`0x7EF3C5` to `0x7EF3C9`) and the buttons pressed. Nothing of the original game, so it can be in the repository, in mods and in
  the catalogue. `ReplayFile.HasStates` tells a file that has saved moments of the game; `ModPackage` refuses to compile a mod with one.
- **Its size** is a few KB.
- 1.0.7 and 1.0.8 cannot play them ("a replay of a newer version of the game"). A player's own, made from a replay, are as before and play in both.

## How they work

The code is in `src/Triforge/Host/Benchmark`.

| | |
|---|---|
| `BenchmarkFile` (Triforge.Engine) | A `.tfbench` is a `.tfreplay` with one piece more, `B`: its sections, each with its own state or its place in what follows a new game, up to a second of lead before what is measured, and where Link was once a second. |
| `GameStart` (Triforge.Engine), `GameStarts` (Triforge.Api) | Where a new game begins and with what, and the making of it: a new file, the items, then Link is put in the place. The mods are told of a new game, and theirs begins blank. |
| `BenchmarkStretches` | Plays what follows a new game, unseen, to give each section its state in memory. From there both kinds are played the same way. |
| `BenchmarkRun`, `BenchmarkScreen` | Plays one, as a game that is not the player's (`ZeldaRtl.ForeignGame`). |
| `BenchmarkMeter` | Keeps the times. The steps are `Profiler`'s (told to a listener) and `GpuTimes`'; a mod's own time is `ModTimes`', around each call into it. |
| `BenchmarkWeigher` | What each setting costs by itself: moments drawn with it and without it in turn. |
| `BenchmarkAdvisor` | The settings to change for each frame rate. |
| `BenchmarkMaker` | The editor, under `ReplayControls`. |
| `BenchmarkForMods`, `WeighedSettings` (Triforge.Api) | The mod makers' pages, and Triforge's own benchmarks. |
| `BenchmarkResults`, `BenchmarkResultsScreen` | The files and the five pages. |

Nothing of it runs while no benchmark does.

## Tests

- `--benchmark <file>` plays one and shows the results. With `--TF_BENCHMARK=<own|fast|balanced|beautiful>[,passes][,capped][,weigh]` they are written and the game quits.
- `--benchmark-editor <file>` opens the editor. With `--TF_BENCHMAKE=<name>=<from>-<to>;...` (seconds; empty: its own sections) the benchmark is made, then the game quits; `--TF_BENCHSHOW` only marks them. `--TF_BENCHNEW=<name>=<from>-<to>;...` makes one that can be given out of a replay: a new game in each of these places, with the replay's buttons. Look at it before you use it: the enemies are not where they were.
- `--TF_BENCHPAGE=<main|weight|advice|mods|more>` is the results' first page.
- `zelda_debug.log` says whether every second was the recorded one.
