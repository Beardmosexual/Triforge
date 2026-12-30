# Import an enemy from a sprite sheet

Open **Database → Enemies → select an enemy → Look → Import sprite sheet…**. The same button works for a duplicated enemy variant or an effect. You do not need to create an empty custom look first.

**Your original image colors are kept.** Imported frames use their own RGB artwork, including more than 15 colors. This import does not replace the game's shared palettes or recolor other sprites through those palettes. Editing a shared enemy definition still affects the placements that use that definition; duplicate it when you want a separate variant. Indexed palette controls affect native indexed art, while an imported custom look uses the colors in its image.

1. Choose the complete PNG sheet. The importer keeps the original file intact.
2. Set the **frame width and height**. For sheets with borders or gutters, set the **left/top offsets** and **column/row gaps**. You can zoom and scroll the sheet.
3. **Click frames in playback order**, or drag over a group to add them in row order. Right-click to remove frames. Use **Move earlier/later** to reorder the selected sequence.
4. For irregular layouts, switch to **Draw frame rectangles** and drag around each frame. Different rectangle sizes are padded with transparency; existing pictures stay aligned at their original coordinates.
5. Name the animation and set its speed. The preview can play, pause and step through frames. The game uses 60 ticks per second, so the preview reports the nearest supported playback rate.
6. Choose when the enemy shows it: **every pose**, **selected native poses**, or **animation only** for later assignment in Look. Selected poses are shown with their original thumbnails. You can select several poses for one animation.
7. Click **Add animation** to prepare another animation from the same sheet. Click a prepared animation under **Ready to apply** to replay it.
8. Click **Apply animations**. It also adds the currently selected sequence, if there is one, so a single animation needs no extra Add click.

All imported frames, timing and assignments are applied as **one Undo step**. Cancel leaves the enemy unchanged. Save the project normally afterward. The imported pixels are stored with the project's own look; it does not depend on the source sheet remaining at its original path.

For existing custom looks, the importer appends pictures and animations. Give new animations unique names. **Use for every pose** deliberately replaces all pose assignments with the new animation; choose selected poses or animation only to preserve other assignments.

Current limits: PNG input, up to 8192 pixels on either side and 16 million pixels total; frames up to 128 × 128; 256 selected frames per animation. Pixel transparency is clear or opaque, so partially transparent pixels are converted to one of those two states. The importer does not infer walking directions or attack states from the artwork. Assign those using the native-pose thumbnails. Individual frame durations and the sprite anchor can be refined in the existing Look editor after import. Enemy movement and attacks keep their existing settings.
