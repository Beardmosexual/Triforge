# Getting started

The mod kit is a project template. It builds your mod, starts the game with it, shows what happens in a dev panel
beside the game (on Windows), and makes the one file you share with players.

## What you need

- **Windows, Linux or macOS.** The setup window, the dev panel and the publish panel are Windows' only: elsewhere the
  same is done in a terminal. A finished mod runs wherever the game runs.
- **The .NET 9 SDK** ([download](https://dotnet.microsoft.com/download)).
- **Visual Studio 2022** (Windows), or any editor and a terminal.
- **Triforge, started once with your ROM added.** A mod is tried on your own game: Triforge holds nothing of it.

## 1. Install the template

Once, from the `ModKit` folder of Triforge:

```text
dotnet new install Triforge.Templates.nupkg
```

On macOS the folder is beside `Triforge.app` in the download. With the Flatpak or the AppImage, take
`Triforge.Templates.<version>.nupkg` from [the release's page](https://github.com/Lejiww/Triforge/releases) and give its name instead.

From a clone of the repository instead: `bash tools/install-template.sh`. Restart Visual Studio afterwards.

## 2. Create a mod

In Visual Studio: **New project** > **Triforge mod**. Or in a terminal:

```text
dotnet new triforge-mod -n MyMod --modAuthor "Me"
```

Several mods may live in one solution.

| File | What it is |
|---|---|
| `MyModMod.cs` | The mod: its name, version, author, and its `Load`. |
| `Data/` | Content written as JSON ([Data files](Data-Files)). |
| `Content/` | Your pictures and sounds (create it when you need it). |
| `Package/` | What players see of the mod: icon, banner, screenshots. |
| `Triforge.Mod.targets`, `Triforge.Setup.ps1` (Windows), `Triforge.Setup.sh` (Linux, macOS) | How the mod is built and played. No need to change them. |
| `.triforge/` | The mod's own copy of the game, and its builds. **Never share it**: it holds your game. The template's `.gitignore` already leaves it out. |

## 3. Build it

The first build (or opening the project in Visual Studio) asks **where Triforge is** on the computer: the folder
with `Triforge.exe`. What the game needs to run is copied into the project's `.triforge\Game`: no save, no setting,
no other mod. The game's data comes with it, the one Triforge made from your ROM (the profile chosen in the
launcher, else the last original game added).

```text
dotnet build
```

On Linux and macOS the build asks in the terminal:

- **Linux**: type or drop the folder with `Triforge` in it, or the `.AppImage`. An installed Flatpak is proposed by itself.
- **macOS**: type or drop `Triforge.app`.
- An editor that builds with no terminal opens a window to choose it (on Linux, with `zenity` or `kdialog`).

Then, on every system:

- `dotnet build -p:TriforgeGame=FOLDER` gives the folder without being asked.
- `dotnet build -t:TriforgeUpdateGame` asks again and makes the copy again. It is also made again by itself when
  the installed game is newer.
- If the build warns that the copy has **no game data**, start Triforge, add your ROM, and build again.

## 4. Play

**F5** in Visual Studio, or `dotnet run`. The game starts in the debug mode with the mods of the solution only,
after building them. In Visual Studio it runs under the debugger: a breakpoint in the mod stops the game.

On Windows, the **dev panel** opens beside the game (elsewhere the same lines are in `.triforge/Mods/mods.log`, and a mod
that fails to load is told on the loading screen):

- while the game starts: its steps (game started, mods built, copied, loaded, running) and the build as it goes. A
  mod that fails to load keeps the game on its loading screen; the panel shows the error and offers *Continue
  anyway*;
- then the log, live: search, filters by level and by source, an error's stack under its line, *Next error* (F8);
- the toolbar drives the game: *Rebuild* (F5), *Restart* (Ctrl+R), *Stop*, *Pause* (F9), *Turbo* (F10), *Reset*,
  *Inspector* (Ctrl+I), *Screenshot* (F12), *Reload data*, save and load a state;
- beside the log: the mods and their errors, and the game now (place, Link, health, rupees, frame).

More in [Debug tools](Debug-Tools).

## 5. Share

**Publish** (right click on the project > *Publish*, profile **Triforge**) builds the mod in Release and opens the
publish panel, where the package is set and the `.tfmod` file compiled. From a terminal, on every system:

```text
dotnet publish -p:PublishProfile=Triforge
```

The file is in the project's `.triforge\Packages`. See [Publishing a mod](Publishing-a-Mod).

## Next

[Your first mod](Your-First-Mod) explains the code the template made and takes it further.
