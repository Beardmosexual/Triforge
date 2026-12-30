DRAWING (sprite_draw: cels, each with ops, done in order)
x to the right, y down, 0,0 the top left pixel. Points may be halves. Colours: "copper.2", "copper" (the ramp's middle), "#RRGGBB", "none".
Every op may have "mode": over, inside (only on what is drawn before: markings, light), behind, erase.
- pixels {x, y, rows: ["..ab.."], key: {"a": "copper.0"}, flipX}: pixel by pixel, for eyes, hands, icons. The best tool for whatever is under 12 pixels.
- line {x0, y0, x1, y1, color, size}; curve {points, color, size, closed}: through the points
- rect {x, y, w, h, color, fill}; ellipse {cx, cy, rx, ry, rot, color}
- ball {cx, cy, rx, ry, rot, ramp, bias, flat, dither}: an ellipsoid lit from the top left in the ramp's colours. bias -0.3..0.3 darker or lighter, flat 0..1 less shading
- limb {points: [[x, y, radius], ...], ramp, bias, flat}: a rounded tube through the points: legs, tails, arms, horns
- poly {points, color | ramp + from + to + stops, curved, dither}: from/to the line the bands go along, stops the ramp's numbers in order [4, 3, 2, 1]
- outline {color: "auto" (each part's darkest), around: "all" (of every layer together, drawn on this one), skip: ["steam"] (layers left without), corners}: last, on a layer of its own at the back
- fill, replace {from, to}, ramp {from, to}, speckle {color, amount, seed}, clear
- shift {dx, dy}, flip {axis}, copy {frame, layer, dx, dy, rot, scaleX, scaleY, pivot, flipX}: another frame's cel, moved
- group {ops, dx, dy, rot, scale, scaleX, scaleY, flipX, pivot}: its ops drawn apart, then put down so: a part made once, posed in each frame

WHAT MAKES IT GOOD
- Shape first: sprite_preview with "shape": true. If the black shape does not say what it is, colour will not save it. One big form, one or two that stick out.
- 15 to 24 colours; ramps of 4-5 with the hue turning (shadows to purple or blue, lights to yellow). One light, top left. A dark outline that is a dark colour of the part, not black everywhere.
- No bands along the edge (pillow shading), no single stray pixels, no staircase curves (1,1,2,3 is good, 1,3,1,2 is not).
- Eyes are what is looked at first: the brightest and the darkest pixel side by side.
- Animation: wind-up (away from the blow, held 150-300 ms), blow (one frame, stretched), follow-through (over the mark), back. Parts that hang come one frame late. Feet stay on their pixels. Uneven times read better than even ones.
- Idle breathes by one pixel. Hurt: one frame, thrown back. Death: a reaction, then the fall, then what is left.

The game shows 15-bit colours (each of red, green and blue in steps of 8): ramp colours closer together than that look the same in it.
