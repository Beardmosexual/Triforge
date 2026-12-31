# The new look of the launcher and of the game's menus

Notes for whoever reviews or goes on with this change: what it does, how, why it is made this way, what was tried, and what was not.
It is made on 1.13.0 (d658c6a). It replaces, by default, a look that was decided on purpose ([ui-style.md](ui-style.md)), so nothing here is
meant as settled: that look is kept whole as "Classic", and [Choices you may want to change](#choices-you-may-want-to-change) says where the
default is.

## In short

- **The launcher** and **the menus Triforge adds to the game** (pause, options, buttons, players, joining, achievements, questions, the mods' pages,
  the loading screen, the benchmark's screens, the replay's bar...) get metal frames with studs, name plates, a night sky behind the pages, and a
  chosen line that is lit, comes forward a little and has a Triforce beside it.
- **Menu style: New or Classic.** Classic is the look of 1.13.0.
- **Menu letters: Triforge, Plain or The game's.** Triforge: pixel capitals of our own for the titles, the usual font for the texts. Plain: the
  usual fonts only. The game's: the letters of the player's own copy, read from it while the program runs.
- The game and the launcher each have their own two settings: the game's are a profile's, in its options (Video, The HUD and the menus); the
  launcher's are in its Settings, under Look.
- **Nothing is taken from the game.** The frames, the sky and the Triforce are drawn by code or are small pictures of our own. No font of the game
  is in the repository: see [The letters](#the-letters).
- **It is light**: about 36 KB more to download, no blur, no filter, no video.

## In the game

### Where things are

| File | What |
|---|---|
| `Triforge.Engine/Settings/EngineSettings.cs` | `MenuStyle`, `MenuLetters` in the display settings |
| `Triforge.Presentation/Ui/UiStyle.cs` | which style and letters are on (`Apply`), and the pictures, drawn by code once for the window's size |
| `Triforge.Presentation/Ui/UiTheme.cs` | the two sets of colours (`Colors`) |
| `Triforge.Presentation/Ui/UiPainter.cs` | the shared parts: `Panel`, `Chosen`, `Title`, `Rule`, `Background`, `Ringed`, the key caps |
| `Triforge.Presentation/Ui/PixelLetters.cs` | letters of square pixels as fonts, made at the size they are written at |
| the screens | small changes: which metal a panel has, `Chosen` in place of a gold fill |

Nearly all of it is in the shared parts: a screen that uses `Panel`, `Background` and `Ringed` gets the new look without a change.

### Frames

The metal says what a panel is: gold for the main list, copper by default, blue for help and joining, red for a loss or an error, green for
what is on. In the options, green also says "On", and "Off" is a quiet blue.

### Classic

Each shared part begins with `if (UiStyle.Classic)` and then draws what it drew before. The six tabs of the options, and 14 pages of the
launcher (seven on a computer, the same seven on a phone), were photographed with 1.13.0 and with this change set to Classic and compared pixel by
pixel: they are the same but for a few pixels of the live preview, which moves. The pause and players' menus were compared too: the only
difference there is the title screen's animation behind them.

### Mods

- **No public name changes, so mods need not be built again.** The colours of `UiTheme` were `static readonly` and are now `static`: they change with
  the style. `ChosenText` stays dark in both, as mods write it on plain gold.
- A mod's screen that uses `UiPainter` and reads `UiTheme` as it draws follows the style by itself. Open Dungeons 2.0.69, built before this
  change, was tried: its page and its settings follow.
- A mod that copied a colour into a field of its own when it started keeps that one. The API's page now says to read them as you draw.

## The letters

- **Triforge**: the capitals `GameFont` already had for the HUD, with the signs it lacked. The launcher has them as `ui/fonts/TriforgePixel.ttf`
  (10 KB), made from the same drawings.
- **The game's, in the game**: `PixelLetters.OfGameTexts` reads the messages' letters from the game data that is loaded, `OfGameTitles` the HUD's.
- **The game's, in the launcher**: `RomData/PlayerLetters.cs` reads them from a ROM the player added and makes two fonts in memory, which the page
  gets through the bridge (`letters`). They are written nowhere. With no ROM yet, the page has Triforge's letters and asks again later.
- A text with a letter the chosen font lacks (Cyrillic, Chinese) is written whole in the usual font, never half and half. In the launcher, the
  browser does this letter by letter.
- The game's letters are thin and small. They are an option, not the default, because they are harder to read on a small screen.

## In the launcher

- `ui/new.css` is put over `app.css` and `phone.css`; every rule of it is under `html.new`. Classic is a page without that class.
- `Assets.Page` puts its small pictures (28 KB) and the font into the page, and gives `<html>` its classes, so no other look shows for a moment.
- **The home page** has its words in the middle, and the clip of the player's own game behind the whole page (the clip `Triforge` already films: nothing
  new is recorded). The black around a game filmed narrower than its window is cut away.
- That clip is a still picture with "Reduce motion", and while a game is being played; then nothing else in the launcher moves either.
- Phones and TV sticks have a plain wall behind their pages.

## Weak machines

- Only position and opacity are animated.
- The clip is drawn at its own small size and enlarged by the browser.
- In the game, the frames and the sky are textures made once per window size and drawn as repeated pieces, never stretched.
- An earlier version of the launcher's pages held 60 frames a second in Chromium with the processor slowed to a sixth, with 3 to 5 % more processor time than
  today's look. **This was not tried on a real Fire Stick or phone**, and the cost of the game's menus was not measured.

## What was tried

- `dotnet build Triforge.sln`: no error (on Linux, without the shaders' build).
- The real game under Linux: pause, questions, options, buttons, achievements, players, the loading screen with a mod, a mod's page and
  settings, the HUD's and the touch buttons' layouts; 1280x720, and the options at 1280x800 with the text at 130 %; the three kinds of letters;
  the options in Russian and Chinese, a question in Spanish.
- The launcher's real window (WebKit), with the USA ROM and the game's letters. The other pages in Chromium with made-up data.
- `--TF_SELFTEST`: 65 checks pass, one of them new (the letters read from the ROM). It then stops at "first profile has a mod", at the same place
  as 1.13.0 does on the same computer, so the checks after it were not run.
- The letters were read from the USA and one European ROM.

## What was not tried

- Windows, macOS, Android, a TV, a second screen, a real controller.
- Joining over a network, the lost controller and lost network screens, the replay's bar and the benchmark's screens: changed
  and built, but not looked at in the running game.

## What is not in it

- **The GD Editor and the dev panel** keep their look.
- **A moving title scene of our own on the launcher's home page**, with the mountain and the tower. It was only drawn as a mock-up. The idea: build a
  short loop on the player's device once the ROM is added; time the first second and do not build it on a slow machine; count dropped pictures and
  fall back to a still; a "Moving background" setting; off on phones and TV sticks; stopped while a game runs.
- **Translations** of the new texts: they are in `Triforge.pot`, added by hand, since `tools/texts.py` writes the file in another order on
  Linux than on Windows. The same texts are in it as the tool finds.

## Choices you may want to change

- **Classic by default**: `DisplaySettings.MenuStyle` (`EngineSettings.cs`) and `LauncherSettings.Style` ("classic"). Two lines, and
  the new look becomes something players turn on.
- **The letters by default**: `DisplaySettings.MenuLetters` and `LauncherSettings.Letters`.
- **One setting for both** in place of two: the launcher would have to write its choice into each profile's settings.
- **The metals and colours**: `UiStyle.Frame`, `UiTheme.Colors`, and the first lines of `ui/new.css`.

## With "Players anywhere"

The branch `players-anywhere` changes some of the same files (`PlayersScreen.cs`, `EngineTexts.cs`, `TriforgeEngine.cs`, `Triforge.pot`). Neither needs
the other. Its new players' map is not in the new look's list of screens, but takes its colours from `UiTheme`.
