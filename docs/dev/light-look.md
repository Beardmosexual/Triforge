# The launcher's light look

A fifth look for the launcher, **Light**, for the devices on which the others are slow: flat colors and plain borders, after the
item screen's boxes, and nothing that moves. It is beside Night sky, Dark World, Forest and Classic in the question on the look and
in the launcher's settings (Look > Style).

## Why the launcher is slow on a weak device

Most likely the clip on the home page. Classic and the three new looks play the profile's clip behind it: 200 pictures, 20 a
second. Each is decoded and kept whole in memory (480 x 270, about 0.5 MB, so about 100 MB for a clip), and each is drawn
again, enlarged and smoothed, over the whole picture. This was seen by measuring, not on a real tablet.

Settings > Reduce motion stops the movement, but the pictures are still read and kept.

Measured in Chromium in the cloud, with no graphics card, on a page at 1280 x 800 (150 %), a clip of 200 pictures on the home page:

| Home page | One processor core | Memory of the page |
|---|---|---|
| Classic, a computer's | 40% | 373 MB |
| Classic with Reduce motion, a computer's | 13% | 298 MB |
| Light, a computer's | 6% | 112 MB |
| Classic, a tablet's | 23% | 384 MB |
| Light, a tablet's | 6% | 115 MB |

## Who gets it by itself

`GameSystem.IsWeak`, in `Model/GameSystem.cs`. One of these is enough:

- a phone, a tablet or a TV (Android);
- a Steam Deck, or another handheld computer known by its maker's name for it (ROG Ally, Legion Go, Claw, AYANEO, ONEXPLAYER, GPD...);
- 4 processors (threads) or fewer;
- 4 GB of memory or less.

The two limits are a guess, to be moved as players report: `TooSmall`. The list of names is `IsHandheld`.

**A look that was chosen stays.** `LauncherSettings.StyleChosen` says that the player chose one, in the settings or at the question.
It was not written down before, so for older settings it is true when the question was answered or the look is not Classic. What is
left is Classic that nobody is known to have chosen: on a weak device that becomes Light. So someone who closed the question and
then picked Classic by hand in the settings of 1.14.0 is moved once, and can move back.

`Style` keeps what was chosen, `StyleNow` is the one shown.

`--TF_WEAK=1` or `--TF_WEAK=0` makes any computer a weak one or not, for the tests.

## What is different in it

- `ui/light.css`, all of it under `html.light`, put over `app.css` and `phone.css`. `new.css` does nothing there (it is under `html.new`).
  **Keep it light: no picture behind anything, no blur, no filter, no blurred shadow, no animation.**
- The home page is another one, `lightHome` in `app.js`, for computers and phones alike: the profile and Play, the profiles as lines,
  the news as lines that open when clicked. The whole page scrolls, so a long list of profiles is never cut off.
- No clip is asked for (`clipCanvas` gives nothing), on the home page and on a profile's.
- The start screen is the logo alone.
- "Moving backgrounds" and "Letters" are not shown in the settings, as they change nothing there.

The game's own menus have no light look. Who answers Light at the question gets Classic in the game, and so does the GD Editor.

## A change for every look

The loop that draws the clips ran at every frame, even on pages with no clip. It now stops when there is none left to play and starts
again with the next one.

## Tried

- Every page on a computer, and the main ones on a phone and a tablet, as pictures.
- The profile menu, the news, a profile's page, going from Light to Night sky and back, the question with the mouse, with the keys, and
  closed with no answer.
- 18 profiles at 1280 x 720, on a phone and on a tablet: the last line can be reached in each.
- The real launcher on Linux: a weak and a strong computer with no settings yet, a weak one with Classic never chosen, and a weak one where
  Forest was chosen.
- Classic, Night sky, Dark World and Forest against 1.14.0: the same pictures, to the pixel, on the pages compared.

## Not tried

- A real tablet, phone, TV stick, Steam Deck or other handheld.
- Windows and macOS. The maker's name is read from the registry on Windows, and that has not been run.
- The Android app itself: only its pages were seen, in a browser.

## To turn it off

Without the rule for weak devices: make `StyleNow` give `Style`. Light is then only a choice like the others.
