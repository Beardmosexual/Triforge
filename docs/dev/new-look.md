# The new look of the launcher and of the game's menus

Notes for whoever reviews or goes on with this change: what it does, how, why it is made this way, what was tried, and what was not.
It is made on 1.13.1 (115f6c7). It replaces, by default, a look that was decided on purpose ([ui-style.md](ui-style.md)), so nothing here is
meant as settled: that look is kept whole as "Classic", and [Choices you may want to change](#choices-you-may-want-to-change) says where the
default is.

## In short

- **The launcher** and **the menus Triforge adds to the game** (pause, options, buttons, players, joining, achievements, questions, the mods' pages,
  the loading screen, the benchmark's screens, the replay's bar...) get metal frames, name plates, a background of their own, and a chosen line
  that is lit, comes forward a little and has Triforge's three triangles beside it: gold, teal and amber, as in the logo.
- **Four styles.** Each of the first three has its own metals, corners, colours and card backgrounds:

  | Style | Frames | Behind the cards | The home page's hour |
  |---|---|---|---|
  | **Night sky** (default) | gold and copper, studs | a night sky | sunset |
  | **Dark World** | pale violet, crystal points | long violet clouds | a violet dusk |
  | **Forest** | aged bronze, a leaf at each corner | leaves in the shade | a green morning |
  | **Classic** | none | flat browns | the look of 1.13.1, unchanged |

- **Moving backgrounds: On or Off.** On: what is behind the cards drifts slowly, and the home page's scene moves. Off: all of it stands still.
- **The player is asked once** which look they want: [The question](#the-question).
- **A moving scene on the home page**, the lake of the title screen with Death Mountain behind it, read from the player's own ROM on their own
  computer: [The home page's scene](#the-home-pages-scene).
- **Letters: Triforge, Plain or The game's.** Triforge: pixel capitals of our own for the titles, the usual font for the texts. Plain: the
  usual fonts only. The game's: the letters of the player's own copy, read from it while the program runs.
- **Nothing is taken from the game.** The frames, the backgrounds and the triangles are small pictures of our own, drawn by
  `tools/launcher_look.py`. No font or picture of the game is in the repository or in the download.

## The question

"Which look would you like?", with the four styles drawn as small menus and the switch for the moving backgrounds.

- **A new player** is asked right after their ROM is added, before anything else is said.
- **Someone who already has Triforge** is asked once, at the first start after this update.
- One answer sets the launcher and the game's menus. Later each is changed in its own settings: the launcher's under Look, the game's in a
  profile's options (Video, The HUD and the menus).
- **Pointing at a look shows it at once** on the whole launcher behind the question, and so does going to it with the arrows or a controller; the
  switch does the same for the moving backgrounds. Nothing is kept until a look is chosen.
- Closed without an answer, the look goes back to what it was (Night sky at first), and it is asked again at the next start.
- It works with the mouse and the arrows, and is laid out for a phone too. A controller goes through it as through any question.

How: `LauncherSettings.LookAnswered` (null until answered), `askLook` in `ui/app.js` (`lookTried` is the look pointed at), `look.answer` in `Shell/Bridge.cs`. The launcher tells the
game with `--menu-style night|dark|forest|classic` and `--moving-menus on|off`. A profile whose options say something else keeps it:
`DisplaySettings.MenuStyle` and `MovingMenus` are null until they are chosen there, and then win. A game started without the launcher has
Night sky.

## In the game

### Where things are

| File | What |
|---|---|
| `Triforge.Engine/Settings/EngineSettings.cs` | `MenuStyle`, `MovingMenus`, `MenuLetters` in the display settings |
| `Triforge.Presentation/Ui/UiStyle.cs` | which style and letters are on (`Apply`), and the pictures, enlarged once for the window's size. They are the launcher's own files (`ui/img`), put into this library too |
| `Triforge.Presentation/Ui/UiTheme.cs` | the four sets of colours (`Colors`) |
| `Triforge.Presentation/Ui/UiPainter.cs` | the shared parts: `Panel`, `Chosen`, `Title`, `Rule`, `Background`, `Ringed`, the key caps |
| `Triforge.Presentation/Ui/PixelLetters.cs` | letters of square pixels as fonts, made at the size they are written at |
| the screens | small changes: which metal a panel has, `Chosen` in place of a gold fill |

Nearly all of it is in the shared parts: a screen that uses `Panel`, `Background` and `Ringed` gets the new look without a change.

### Frames

The metal says what a panel is: the style's main one for the main list, its other one by default, red for a loss or an error, green for what is
on. In Night sky, help and joining are blue.

### Moving backgrounds

`UiPainter.Background` and `Panel` draw a second, see-through picture over the first, moved by whole pixels of the screen: once around in a
minute and a half. Stars and fireflies are only on the page behind the cards, never behind words. On a phone or a TV this is off unless the
player turns it on.

### Classic

Each shared part begins with `if (UiStyle.Classic)` and then draws what it drew before. The six tabs of the options, and 14 pages of the
launcher (seven on a computer, the same seven on a phone), were photographed before (the game 1.13.0, the
launcher 1.13.1) and with this change set to Classic, and compared pixel by pixel: they are the same but for a few pixels of the live preview,
which moves. The pause and players' menus were compared too: the only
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

- `ui/new.css` is put over `app.css` and `phone.css`; every rule of it is under `html.new` (but the question's, which shows every style). Classic is a
  page without that class. The first lines give each style its colours and pictures (`html.night`, `html.dark`, `html.forest`).
- `Assets.Page` puts its small pictures and the font into the page, and gives `<html>` its classes, so no other look shows for a moment.
- **The cards' drift** is one layer in each card (`drifts` in `app.js`), moved by `transform` alone, at most 24 in a page.
- While a game is being played, nothing in the launcher moves, and nothing is drawn.
- Phones and TV sticks have a plain wall behind their pages.

## The home page's scene

1. When a ROM is added, the launcher already runs the game hidden, to take a picture of its title (`Host/TitleClip.cs`). In that same run
   `Host/TitleView.cs` reads the title's picture of the lake without its letters, goes on with the castle to the right for a wide window
   (`Host/TitleCastle.cs`), and writes `title-scene.bin` beside the game data: about 260 KB, on the player's computer only.
2. Those who already have a ROM in the launcher get it at the first start after the update: the hidden run is done again, once.
3. `ui/scene.js` draws the scene from it with WebGL 2, at 384 x 216 and 30 pictures a second, and the web view enlarges it. The far mountain with
   its tower is Triforge's own drawing (`ui/img/ridge.gz`, under 1 KB).
4. The first pictures are timed. When the usual one of them takes over 8 ms, this device is too slow: the picture stays still, and "Moving backgrounds" is turned
   off (in the question too, if it is open), which the player can change back. It is not timed again once the player has chosen.

It is drawn live, and not kept as a film: that needs no wait and no 8 MB on the disk, and is sharper. A game whose title is not the usual one (a hack's)
writes an empty file, and the home page shows its clip as before. The same goes for a web view without WebGL 2.

## What was tried

On Linux, with the European and the USA game:

- The whole solution builds.
- **The launcher's real window.** A new player: the ROM chosen in the file window, the game data made, then the question, Forest clicked, and the home
  page in Forest with its scene. Someone who has Triforge: the scene made at the first start, the question, Dark World and Forest pointed at, and one
  clicked. The answer was kept.
- **The question in Chromium**: the mouse over each look, the arrows, the switch, Escape (the old look comes back), a device found too slow while it is
  open, a phone's width.
- **The game's real menus** in each style, and the style and the moving backgrounds changed in the options while they are open.
- **What the launcher's page costs** at 1280 x 720 on a computer with no graphics card, all of the browser together, as a share of one processor core.
  All of them held 60 pictures a second:

  | Page | Share of a core |
  |---|---|
  | Home, Classic | 7% |
  | Home, new, still | 4% |
  | Home, new, moving | 66% (the scene, drawn by the processor here) |
  | Home, new, while a game is played | 4% |
  | Browse, new, still | 4% |
  | Browse, new, moving | 6% |

- **Classic** against the older look: see [Classic](#classic).
- **The launcher's self-test** (`--TF_SELFTEST`): the checks before "first profile has a mod" pass, the ROM's among them, and it stops there, as unmodified 1.13.0 does on the same
  computer.
- With the first version of this change (one new style, on 1.13.0): the menus at 1280 x 800 with the largest text, and in Russian, Chinese and Spanish.
  The three styles share its sizes and layout.

The download grows by about 165 KB compressed: 95 KB in the launcher, 70 KB in the game. The small pictures (54 KB) are in both.

## What was not tried

- Windows, macOS, Android, a TV or a Fire Stick, a second screen, a real controller. How the scene does on a real weak device is therefore a guess:
  the 8 ms are to be checked there.
- What the game's moving menu backgrounds cost on a weak device was not measured.
- Joining over a network, the lost controller and lost network screens, the replay's bar and the benchmark's screens: changed
  and built, but not looked at in the running game.

## What is not in it

- **The GD Editor and the dev panel** keep their look.
- **Translations** of the new texts: they are in `Triforge.pot`, added by hand, since `tools/texts.py` writes the file in another order on
  Linux than on Windows. The same texts are in it as the tool finds.

## Choices you may want to change

- **Classic by default**: `DisplaySettings.MenuStyleAnswered` (`EngineSettings.cs`) and `LauncherSettings.Style` ("classic"). Two lines.
- **Whom the question is asked**: `LauncherSettings.AsksLook`.
- **When a device is too slow for the scene**: `SLOW` in `ui/scene.js`.
- **The letters by default**: `DisplaySettings.MenuLetters` and `LauncherSettings.Letters`.
- **The metals and colours**: `tools/launcher_look.py`, `UiTheme.Colors`, and the first lines of `ui/new.css`.

## With "Players anywhere"

The branch `players-anywhere` changes some of the same files (`PlayersScreen.cs`, `EngineTexts.cs`, `TriforgeEngine.cs`, `Triforge.pot`). Neither needs
the other. Its new players' map is not in the new look's list of screens, but takes its colours from `UiTheme`.
