from pen import *

RAMPS = {
    "copper": ["#2B1424", "#6E2B2E", "#B4532F", "#E68C44", "#FFD28C"],
    "crab": ["#10203A", "#1C4A70", "#2C86A4", "#6FCFC6"],
    "iron": ["#1B1828", "#464560", "#8C8AA8"],
    "steam": ["#7E93B8", "#BFD0E4", "#F4F8FF"],
    "eye": "#FFFFFF", "pupil": "#120C1C", "glow": "#FF5A3C",
}
W, H = 76, 52
TAGS = [dict(name="idle", times=[220, 180, 220, 180]), dict(name="walk", times=[90] * 6), dict(name="boil", times=[110, 90, 90, 70, 70, 70]),
        dict(name="spit", times=[70, 80, 80, 90, 110], once=True), dict(name="snip", times=[260, 60, 90, 140], once=True), dict(name="hurt", times=[90, 160], once=True),
        dict(name="death", times=[120, 100, 100, 110, 130, 160, 900], once=True)]


OPEN = ["..bb......", ".bcb...bb.", "bcc.....bb", "bcc....abb", "bccb...abb", "bcccb.abbb", "bccccbbbba", ".bccbbbba.", ".abbbbbaa.", "..aabbaa..", "....aa...."]
HALF = ["...bb.....", "..bcb..b..", ".bcc...bb.", ".bcc...abb", "bccb..abbb", "bcccb.abba", "bccccbbbba", ".bccbbbba.", ".abbbbbaa.", "..aabbaa..", "....aa...."]
SHUT = ["...bbb....", "..bccbb...", ".bccb.ab..", ".bccb.abb.", "bcccb.abb.", "bccccbabba", "bccccbbbba", ".bccbbbba.", ".abbbbbaa.", "..aabbaa..", "....aa...."]


def claw(x, y, open_, turn, flip=False, scale=1.0):
    """A pincer whose wrist is at (x, y): drawn pointing up, then turned."""
    x, y = round(x), round(y)
    rows = OPEN if open_ > 1.8 else HALF if open_ > .7 else SHUT
    return part([px(x - 5, y - 10, rows, {"a": "crab.1", "b": "crab.2", "c": "crab.3"})], rot=turn, pivot=[x, y], flipX=flip, scale=scale)


def pose(dy=0, lid=5.0, tilt=0, step=None, lc=(0, 0), rc=(0, 0), lt=-28, rt=38, lo=1.5, ro=1.5, look=(0, 0), eyes="open", hot=0, squash=0, legs=True, sag=0, lx=0):
    cx, cy = 36, 35 + dy
    rx, ry = 13.5 + squash, 9.5 - squash
    back, body, top, front = [], [], [], []
    # legs: three a side, the knee up and the toe down
    for i, (kx, tx) in enumerate([(-13, -17), (-9, -11), (-4, -5)]) if legs else []:
        for side in (-1, 1):
            up = 0 if step is None else max(0, math.sin((step + i * 2 + (3 if side > 0 else 0)) * math.pi / 3)) * 3
            sw = 0 if step is None else math.cos((step + i * 2 + (3 if side > 0 else 0)) * math.pi / 3) * 1.6
            x0, xk, xt = cx - side * -1 * abs(kx) * .55, cx + side * abs(kx), cx + side * abs(tx) + sw
            back.append(part([limb([(x0, cy + 4, 2), (xk, cy + 3 + i - up * .6, 1.9), (xt, 49 - up, 1.0)], "crab", -0.06 * i)]))
    # the pot
    pot = [ball(cx, cy, rx, ry, "copper", 0.02),
           curve([(cx - rx + 1, cy - 1), (cx - 5, cy + 2.6), (cx + 5, cy + 2.6), (cx + rx - 1, cy - 1)], "copper.1", mode="inside"),
           curve([(cx - rx + 2, cy - 2), (cx - 5, cy + 1.6), (cx + 1, cy + 1.8)], "copper.4", mode="inside"),
           px(cx - 9, cy - 5, ["hh.", "h..", "h.."], {"h": "copper.4"}, mode="inside")]
    if hot:
        pot.append(curve([(cx - 10, cy + 5), (cx - 5, cy + ry - 1.5), (cx + 5, cy + ry - 1.5), (cx + 10, cy + 5)], "glow", .8 + hot * .6, mode="inside"))
        if hot > 1: pot.append(curve([(cx - 5, cy + ry - 1), (cx, cy + ry - .5), (cx + 5, cy + ry - 1)], "copper.4", 1, mode="inside"))
    spout = part([limb([(cx + rx - 4, cy + 2, 4.2), (cx + rx + 4, cy - 2, 2.8), (cx + rx + 8, cy - 10, 2.2)], "copper", 0.04),
                  ell(cx + rx + 8.5, cy - 12, 3.2, 1.5, "copper.3"), ell(cx + rx + 8.5, cy - 12, 1.9, .8, "copper.0")])
    handle = part([curve([(cx - rx + 2, cy - 4), (cx - rx - 3, cy - 13), (cx - 2, cy - 21), (cx + rx - 1, cy - 14), (cx + rx - 3, cy - 5)], "iron.1", 2),
                   curve([(cx - rx - 2, cy - 12), (cx - 3, cy - 21), (cx + 5, cy - 20)], "iron.2", 1)])
    body = [handle, spout, part(pot)]
    # the slit under the lid, and who lives there
    ly = cy - ry + 1.5
    gap = lid
    body.append(ell(cx, ly, rx * .72, 2.6 + gap * .55, "pupil"))
    if eyes != "none":
        for side in (-1, 1):
            ex, ey = cx + side * 4 - 1.5 + look[0], ly + (0 if gap >= 5 else 1)
            ex, ey = round(ex), round(ey)
            if eyes == "open":
                body.append(px(ex, ey, ["ww.", "www", "www", ".w."], {"w": "eye"}))
                body.append(px(ex + 1, ey + 1, ["p", "p"], {"p": "pupil"}))
            elif eyes == "angry":
                body.append(px(ex, ey, ["w..", "ww.", "www", ".ww"] if side < 0 else ["..w", ".ww", "www", "ww."], {"w": "eye"}))
                body.append(px(ex + 1 + (1 if side < 0 else 0), ey + 2, ["p"], {"p": "glow"}))
            elif eyes == "shut":
                body.append(px(ex, ey + 1, ["w.w", ".w.", "w.w"], {"w": "eye"}))
    lidy = ly - gap - 1
    top = [part([ball(lx + cx, lidy, rx * .78, 3.8, "copper", 0.06), poly([(lx + cx - rx, lidy + .8), (lx + cx + rx, lidy + .8), (lx + cx + rx, lidy + 6), (lx + cx - rx, lidy + 6)], "none") if False else ell(lx + cx, lidy + 2.4, rx * .74, 1.4, "copper.2"),
                 line(lx + cx - 7, lidy - 1, lx + cx - 3, lidy - 3, "copper.4", mode="inside"),
                 ball(lx + cx, lidy - 4.6, 2.3, 2.2, "iron", 0.1)], rot=tilt, pivot=[lx + cx - rx * .7, lidy + 2])]
    front = [part([limb([(cx - 9, cy + 5, 2.2), (cx - 15 + lc[0] * .5, cy + 5 + lc[1] * .4, 2.0), (cx - 19 + lc[0], cy + 3 + lc[1], 2.0)], "crab")]), claw(cx - 19 + lc[0], cy + 3 + lc[1], lo, lt),
             part([limb([(cx + 9, cy + 6, 2.2), (cx + 15 + rc[0] * .5, cy + 8 + rc[1] * .4, 2.0), (cx + 20 + rc[0], cy + 7 + rc[1], 2.0)], "crab")]), claw(cx + 20 + rc[0], cy + 7 + rc[1], ro, rt, scale=.92)]
    return back, body, top, front


def puff(x, y, r):
    return [ball(x - r * .9, y + r * .5, r * .8, r * .7, "steam", -.05), ball(x + r * .9, y + r * .3, r * .9, r * .8, "steam", -.05), ball(x, y - r * .3, r * 1.1, r, "steam", 0.12)]


def make(s):
    s("sprite_create", name="kettlecrab", width=W, height=H, ramps=RAMPS, layers=["line", "legs", "pot", "lid", "claws", "air"], tags=TAGS)
    cels = []

    def frame(n, p, air=(), **g):
        for layer, ops in zip(("legs", "pot", "lid", "claws"), p):
            cels.append(cel(n, layer, [group(ops, **g)] if g else ops))
        cels.append(cel(n, "air", list(air)))
        cels.append(cel(n, "line", [outline("pupil", around="all", skip=["air"])]))

    # idle: breathes, the lid peeps, a glance, one lazy snip
    frame(0, pose(lid=5, look=(0, 0)))
    frame(1, pose(dy=1, lid=4, look=(0, 0), lc=(0, 1), rc=(0, 1), squash=.5))
    frame(2, pose(lid=5.6, look=(1, 0), lo=2.6))
    frame(3, pose(dy=1, lid=4, look=(1, 0), lc=(0, 1), rc=(0, 1), squash=.5, lo=.5))
    # walk: sideways business, the pot rolls, the lid clatters a frame late
    for i in range(6):
        b = [0, 1, 0, 0, 1, 0][i]
        frame(4 + i, pose(dy=b - 1, lid=[5, 4, 6, 5, 4, 6][i], tilt=[0, 4, 6, 0, -4, -6][i], step=i, look=(1, 0), lc=([0, 1, 2, 1, 0, -1][i], [0, 1, 0, -1, 0, 1][i]), rc=([0, -1, 0, 1, 2, 1][i], [0, -1, 0, 1, 0, -1][i]), lo=[2, 1, .5, 1, 2, 2.5][i], ro=[.5, 1, 2, 2.5, 2, 1][i]))
    # boil: sinks, glows, shakes, the lid rattles and whistles
    for i in range(6):
        sh = [0, 0, -1, 1, -1, 1][i]
        a = []
        if i >= 1: a += puff(59 + sh, 17 - i, 1.6 + i * .35)
        if i >= 3: a += puff(56 + sh * 2, 11 - i * .8, 1.4 + i * .3)
        frame(10 + i, pose(dy=[1, 2, 2, 2, 2, 2][i], squash=[.5, 1, 1.2, 1.2, 1.4, 1.4][i], lid=[4, 3.4, 5, 3.4, 5.6, 3.6][i], tilt=[0, 0, 7, -7, 9, -8][i], look=(1, 0), eyes="angry", hot=[0, .4, .8, 1.2, 1.6, 2][i],
                           lc=(2, 2), rc=(-2, 2), lt=-6, rt=8, lo=.2, ro=.2), a, dx=sh)
    # spit: the whole pot tips forward behind the jet, then falls back
    frame(16, pose(dy=-3, squash=-1, lid=5, tilt=-14, eyes="angry", look=(1, 0), hot=1.4, lc=(-2, -3), rc=(2, -2), lo=3, ro=3), puff(59, 13, 2.4))
    frame(17, pose(dy=-1, squash=-.5, lid=7, tilt=-24, eyes="angry", look=(1, 0), hot=1, lc=(-3, -4), rc=(2, -3), lo=3.4, ro=3.4), puff(61, 12, 3.4) + puff(56, 9, 2.4), dx=-2)
    frame(18, pose(dy=0, lid=6, tilt=-18, eyes="angry", look=(1, 0), hot=.6, lc=(-2, -3), rc=(1, -2), lo=3, ro=3), puff(60, 11, 2.8) + puff(54, 6, 2), dx=-2)
    frame(19, pose(dy=1, squash=.6, lid=5, tilt=6, eyes="shut", lc=(0, 1), rc=(0, 1)), puff(58, 9, 1.8), dx=-1)
    frame(20, pose(dy=1, squash=.4, lid=4, look=(0, 0), lc=(0, 1), rc=(0, 1)))
    # snip: the right claw drawn far back, then out in one frame
    frame(21, pose(dy=1, lid=4, eyes="angry", look=(1, 0), rc=(-3, -9), rt=-8, ro=4.5, lc=(3, 1), lt=-10), dx=-1)
    frame(22, pose(dy=0, lid=6, tilt=8, eyes="angry", look=(1, 0), rc=(3, 2), rt=78, ro=4.5, lc=(-2, 0), lt=-40), dx=2)
    frame(23, pose(dy=0, lid=5, tilt=10, eyes="angry", look=(1, 0), rc=(4, 3), rt=88, ro=0, lc=(-2, 1), lt=-44), dx=2)
    frame(24, pose(dy=1, lid=4.4, look=(1, 0), rc=(1, 2), rt=48, ro=.8))
    # hurt
    frame(25, pose(dy=-2, squash=-.8, lid=6, tilt=-20, eyes="shut", lc=(-2, -6), rc=(2, -6), lt=-50, rt=50, lo=4, ro=4), dx=-1)
    frame(26, pose(dy=1, squash=1, lid=5, tilt=6, eyes="shut", lc=(-1, 1), rc=(1, 1), lt=-44, rt=44, lo=3, ro=3))
    # death: up, over, the lid rolls off, two eyes in the dark, and out
    frame(27, pose(dy=-4, squash=-1, lid=7, tilt=-26, eyes="shut", lc=(-2, -7), rc=(2, -7), lt=-60, rt=60, lo=4, ro=4))
    frame(28, pose(dy=-3, lid=6, tilt=-30, eyes="shut", lc=(-1, -7), rc=(2, -6), lt=-60, rt=66, lo=4, ro=4), rot=-17, pivot=[36, 45])
    frame(29, pose(dy=0, lid=5, tilt=-34, eyes="shut", lc=(-1, -4), rc=(1, -4), lt=-50, rt=60, lo=3, ro=3, legs=False), rot=-58, pivot=[34, 43], dx=1, dy=-1)
    # on its side: the pot rocks, the lid rolls away, a last bubble
    def fallen(n, rock, roll, eyes, air):
        cx, cy = 36, 41
        pot = part([ball(cx, cy, 10.5, 9, "copper", 0.0), curve([(cx - 3, cy - 8), (cx - 5, cy), (cx - 3, cy + 7)], "copper.1", mode="inside"), curve([(cx - 4, cy - 7), (cx - 6, cy)], "copper.4", mode="inside")])
        hole = [ell(cx + 9, cy, 3.6, 7.4, "pupil"), px(cx + 8, cy - 4, ["www"[:2], "ww"], {"w": "eye"}) if eyes == "open" else px(cx + 8, cy - 4, ["w.w", ".w.", "w.w"], {"w": "eye"}) if eyes == "shut" else ell(0, 0, .1, .1, "pupil"),
                px(cx + 8, cy + 2, ["ww", "ww"], {"w": "eye"}) if eyes == "open" else px(cx + 8, cy + 2, ["w.w", ".w.", "w.w"], {"w": "eye"}) if eyes == "shut" else ell(0, 0, .1, .1, "pupil")]
        handle = part([curve([(cx + 6, cy - 7), (cx - 6, cy - 14), (cx - 17, cy - 2), (cx - 12, cy + 6)], "iron.1", 2)])
        legs = [part([limb([(cx - 8, cy + 3 + i * 2, 1.6), (cx - 14 - i, cy - 2 + i * 4, 1.4), (cx - 17 - i, cy + 3 + i * 2, .9)], "crab")]) for i in range(2)] if eyes != "none" else []
        lid = part([ball(roll, 44.5, 2.6, 5, "copper", 0.05), ball(roll + 3, 44.5, 1.6, 1.6, "iron")] if n < 32 else [ball(roll, 47, 6, 2.6, "copper", 0.08), ball(roll, 44, 1.8, 1.6, "iron", .1)], rot=10 if n == 31 else 0, pivot=[roll, 45])
        cels.append(cel(n, "legs", [handle] + legs)); cels.append(cel(n, "pot", [group([pot] + hole, rot=rock, pivot=[cx, 49])])); cels.append(cel(n, "lid", [lid])); cels.append(cel(n, "claws", []))
        cels.append(cel(n, "air", air)); cels.append(cel(n, "line", [outline("pupil", around="all", skip=["air"])]))
    fallen(30, -8, 52, "shut", [])
    fallen(31, 5, 57, "open", [])
    fallen(32, -2, 62, "shut", puff(50, 34, 2))
    fallen(33, 0, 65, "none", puff(51, 27, 3) + puff(48, 20, 1.6))
    return cels
