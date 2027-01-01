# The GD Editor in the launcher's looks

Notes for whoever reviews or goes on with this change. It goes on from [new-look.md](new-look.md), which gives the launcher and the game's
menus their four looks, and needs that change first.

## In short

- **The GD Editor has the same four looks:** Night sky, Dark World, Forest and Classic. It opens in the one the launcher has.
- **View > Look** chooses another for the editor alone. Going over a name shows that look at once on every open window, the menu itself too.
  Nothing is kept until one is clicked, and leaving the menu puts the look back.
- **View > Look > Moving backgrounds** makes what is behind the panels drift slowly, or stand still. It starts as in the launcher.
- **Classic is the editor as it was.** Pictures of it before and after are the same, see [What was tried](#what-was-tried).
- **Nothing it does has changed:** no command, key, menu place or file is different, apart from the new Look menu.
- **Nothing is taken from the game.** The frames and backgrounds are the launcher's own files (`Triforge.Launcher/ui/img`), and the pixel capitals
  are the font that change made. The project links them, so no picture or font is in the repository twice.

## Where things are

| File | What |
|---|---|
| `Views/EditorLook.cs` | which look is on, its colours, and everything that is put over the controls and taken off again |
| `Views/FrameBox.cs` | a panel with a metal frame and a background, and the metal line under the bars |
| `ThemeNew.axaml` | what the three new looks add to `Theme.axaml`. It isn't loaded in Classic |
| `Views/Ui.cs` | four brushes more: `Deep`, `Soft`, `Chosen`, `Ink` |
| `Views/MainWindow.Shell.cs`, `MainWindow.Tour.cs` | the Look menu, and the two settings it keeps (`Look`, `Moving`) |
| `Program.cs`, `Triforge.Launcher/Model/GameInstall.cs` | `--look`, `--moving` and `--letters`, given by the launcher |
| the other views | colours that were written in place now come from `Ui`; the chosen line of a list is `Ui.Chosen` |

## How a look changes while windows are open

- **The colours:** every brush of `Ui` and `Theme.axaml` stays the same object and is given another colour, so nothing is built again.
- **Square corners, the pixel headings and the ring round a chosen line** are set over the control's own value (Avalonia's animation priority) and
  taken off for Classic. A control's own value is never touched, so new code can go on setting corners and sizes as before.
- **The headings** (`title`, `head` and `cap` classes) use the pixel capitals only at sizes where a letter's pixel is a whole number of the screen's.
  With the launcher's letters on Plain they keep the usual font.

A new window needs nothing for this: use `Ui`'s brushes and the classes. For a metal frame, put its content in a `FrameBox`.

## What was tried

On Linux, with a USA ROM, in the editor's own tests and in its real window:

- **The editor's self tests** `--ui`, `--db7`, `--story`, `--overview`, `--campaignstudio`, `--editorguide`, `--generator` and `--enemystudio`, each in one of the
  new looks: all pass. `--dbui` was stopped by a time limit before its end, with no error until then.
- **`--drawdungeon` and `--storystudio` stop with an error** here, and do so in the same way without this change. The first asks for a map this
  test did not have.
- **Classic against the editor before the change** (`--ui`): the only pixels that differ beyond a rounding shade are the map's own moving water and flowers.
- **View > Look with a real mouse:** Dark World, Forest and Classic shown in turn with the menu open, then the look put back on leaving.
- **Processor use,** drawn without a graphics card, the window at 1400 x 860: Classic 11% of one core, a new look standing still 11%, moving 17%.

**Not tried:** Windows and macOS, a screen with another scale than 100% or 133%, and opening the editor from the launcher itself (its options were given by hand).
