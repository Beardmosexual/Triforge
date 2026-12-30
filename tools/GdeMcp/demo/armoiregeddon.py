from pen import *
import random

RAMPS = {
    "wood": ["#22101E", "#4A2030", "#7C3A34", "#AE5F3C", "#DB9555", "#F7CB86"],
    "gold": ["#5C3418", "#C88A2C", "#FFE27A"],
    "coat": ["#1C1440", "#3C2A7C", "#6A4CB4", "#A284E0"],
    "glove": ["#6E6A90", "#C9C8E4", "#FFFFFF"],
    "scarf": ["#7A1638", "#D42C48", "#FF7E6A"],
    "fire": ["#E8451E", "#FFB02E", "#FFF6B0"],
    "dust": ["#6C6078", "#A89CAC", "#D8D0D4"],
    "void": "#0C0714",
}
W, H = 128, 116
FLOOR = 113
TAGS = [dict(name="sleep", times=[600, 600]), dict(name="idle", times=[180, 150, 180, 150]), dict(name="walk", times=[150, 110, 150, 110]),
        dict(name="crouch", times=[90, 240], once=True), dict(name="leap", times=[70, 200], once=True), dict(name="land", times=[80, 120, 160], once=True),
        dict(name="fling", times=[200, 220, 60, 90, 160], once=True), dict(name="roar", times=[130, 90, 80, 80, 80]), dict(name="hurt", times=[90, 120], once=True),
        dict(name="death", times=[120, 90, 120, 90, 150, 130, 110, 1200], once=True)]
CX = 64
L, R, TOP, BOT = 35, 93, 30, 103     # the case


def door(side, o, y0=45, y1=97, crack=False):
    """side -1 the left one. o 0 shut, 1 wide open; the hinge is at the outer edge."""
    hinge = L + 3 if side < 0 else R - 3
    c = 1 - 1.62 * o
    free = hinge - side * 26 * c
    out = 5 * math.sin(math.pi * min(1, o) * .72)
    a, b = (hinge, y0), (free, y0 - out)
    c_, d = (free, y1 + out), (hinge, y1)
    behind = c < 0       # we see its inside
    tone = [2, 2, 2, 1] if behind else ([4, 3, 3, 3] if side < 0 else [3, 3, 2, 2])
    ops = [band([a, b, c_, d], "wood", (min(hinge, free), y0), (max(hinge, free) + .1, y1), tone)]
    w = free - hinge
    if abs(w) > 7:
        def at(u, v): return (hinge + w * u, (y0 + (y1 - y0) * v) + (-out + 2 * out * v) * u)
        for v0, v1 in ((.07, .46), (.54, .93)):
            p = [at(.2, v0), at(.8, v0), at(.8, v1), at(.2, v1)]
            ops += [poly(p, "wood.1" if not behind else "wood.0"), band([(x + 1, y + 1) for x, y in p], "wood", p[0], p[2], [2, 2, 3] if not behind else [1, 1, 1], mode="inside")]
            ops += [line(p[3][0], p[3][1], p[2][0], p[2][1], "wood.4" if not behind else "wood.2"), line(p[1][0], p[1][1], p[2][0], p[2][1], "wood.4" if not behind else "wood.2")]
        if not behind:
            k = at(.9, .5)
            ops += [ell(k[0], k[1], 2.2, 2.2, "gold.1"), rect(round(k[0]) - 1, round(k[1]) - 2, 1, 1, "gold.2"), line(k[0] - 1, k[1] + 1.5, k[0] + 1, k[1] + 1.5, "gold.0")]
    return part(ops, color="wood.0")


def eye(side, state, t=0):
    x = CX + side * 14
    s = side
    if state == "shut": return [line(x - 6, 35 - s * 0, x + 6, 35, "void", size=1.5), line(x - 5, 36, x + 5, 36, "wood.4")]
    if state == "x": return [line(x - 4, 32, x + 4, 39, "fire.0", size=2), line(x + 4, 32, x - 4, 39, "fire.0", size=2)]
    if state == "out": return [poly([(x - s * 8, 30), (x + s * 9, 33), (x + s * 7, 41), (x - s * 5, 40)], "void")]
    big = 1.5 if state == "wide" else 0
    p = [(x - s * (9 + big), 36 + big), (x - s * 2, 33.5 - big), (x + s * (9 + big), 30 - big), (x + s * 8, 38 + big), (x, 41 + big)]
    pup = ell(x - s * 1.5 + t, 37, 1.5, 2.4, "void") if state != "wide" else ell(x, 37, 1.1, 1.4, "void")
    return [poly(p, "void"), poly([(x + (a - x) * .8, 36.5 + (b - 36.5) * .74) for a, b in p], "fire.0"), poly([(x + (a - x) * .62, 36.8 + (b - 36.8) * .55) for a, b in p], "fire.1"), ell(x - s * 1.5 + t, 37, 2.8, 2.6, "fire.2"), pup]


def arm(side, elbow, hand, fist="open"):
    """An empty sleeve with a glove in it: nobody else is wearing the coat."""
    sx = L + 2 if side < 0 else R - 2
    ex, ey = sx + side * elbow[0], 56 + elbow[1]
    hx, hy = sx + side * hand[0], 56 + hand[1]
    d = math.degrees(math.atan2(hy - ey, hx - ex))
    ux, uy = math.cos(math.radians(d)), math.sin(math.radians(d))
    sleeve = part([limb([(sx - side * 3, 55, 5.5), (ex, ey, 6), (hx, hy, 6.8)], "coat", .02), limb([(hx - ux, hy - uy, 7), (hx + ux, hy + uy, 7)], "gold", -.05)], color="coat.0")
    gx, gy = hx + ux * 7, hy + uy * 7
    fingers = []
    for i, off in enumerate((-46, -16, 14, 46)):
        long = 6 if fist == "open" else 2.5
        a = math.radians(d + off * (1 if fist == "open" else .8))
        fingers.append(limb([(gx + 2 * math.cos(a), gy + 2 * math.sin(a), 2.3), (gx + (4 + long) * math.cos(a), gy + (4 + long) * math.sin(a), 1.7)], "glove", .02))
    return [part(fingers + [ball(gx, gy, 5, 5, "glove", .05)], color="coat.0"), sleeve]


def foot(side, up=0, out=0):
    x = CX + side * (20 + out)
    y = FLOOR - up
    return part([limb([(CX + side * 20, 101, 6), (x, y - 5, 5)], "wood", -.05), limb([(x - 7, y - 3.2, 3), (x + 7, y - 3.2, 3)], "wood", .12)] +
                [ell(x + i * 5, y - 1.5, 1.6, 1.8, "gold.2") for i in (-1, 0, 1)], color="wood.0")


def coat_rail(o, tongue, t):
    ops = [rect(L + 3, 44, R - L - 6, 54, "void")]
    # what hangs in there
    for i, x in enumerate((46, 54, 75, 83)):
        ops.append(limb([(x, 50, 3), (x + math.sin(t + i) * 1.5, 84 - i % 2 * 5, 4.4)], "coat", -.42))
    # teeth: the ends of the shelves, long gone to splinters
    for i in range(7):
        x = L + 4 + i * 7.6
        ops.append(poly([(x, 43), (x + 7, 43), (x + 3.5, 53 + (i % 2) * 3)], "wood.5")); ops.append(line(x + 5, 44, x + 3.5, 52, "wood.4"))
        ops.append(poly([(x, 99), (x + 7, 99), (x + 3.5, 89 - (i % 2) * 3)], "wood.5")); ops.append(line(x + 5, 98, x + 3.5, 91, "wood.4"))
    return ops


def lick(tongue, t):
    if tongue:
        n = 7
        pts = [(CX + math.sin(t * 1.3 + i * .9) * (1.2 + i * .9), 70 + i * tongue * 1.3 / n, 5.4 - i * .12) for i in range(n + 1)]
        s = [limb(pts, "scarf", 0)]
        for i in range(1, n + 1, 2): s.append(line(pts[i][0] - 5, pts[i][1], pts[i][0] + 5, pts[i][1] + 1, "scarf.2", mode="inside", size=2))
        ex, ey, _ = pts[-1]
        s += [line(ex - 4 + k * 2.5, ey + 4, ex - 4.5 + k * 2.5, ey + 8, "scarf.1") for k in range(4)]
        return [part(s, color="scarf.0")]
    return []


def case(eyes, look=0):
    ops = [band([(L, TOP), (R, TOP), (R, BOT), (L, BOT)], "wood", (L, TOP), (R, BOT), [4, 3, 3, 2, 2, 1]),
           rect(L, TOP, 2, BOT - TOP, "wood.5", mode="inside"), rect(R - 2, TOP, 2, BOT - TOP, "wood.1", mode="inside")]
    front = part(ops, color="wood.0")
    # the frieze his eyes burn through
    frieze = [rect(L + 3, 42, R - L - 6, 2, "wood.1"), line(L + 3, 44, R - 4, 44, "wood.5")]
    # the top: a carved crest with two scrolls for horns
    crown = part([band([(L - 5, 29), (L - 4, 23), (R + 4, 23), (R + 5, 29)], "wood", (0, 23), (0, 29), [5, 4, 3, 2]),
                  band([(L + 2, 23), (L + 8, 18), (CX - 10, 14), (CX, 7), (CX + 10, 14), (R - 8, 18), (R - 2, 23)], "wood", (0, 7), (0, 24), [5, 4, 3, 3, 2]),
                  ], color="wood.0")
    horns = []
    for s in (-1, 1):
        horns.append(part([limb([(CX + s * 24, 22, 4.6), (CX + s * 32, 17, 3.8), (CX + s * 36, 9, 2.7), (CX + s * 31, 4, 1.8), (CX + s * 28, 7, 1.2)], "wood", .06 if s < 0 else -.06)], color="wood.0"))
    gem = part([ball(CX, 16, 4.5, 4, "scarf", .1), rect(CX - 2, 14, 1, 1, "fire.2")], color="gold.0")
    base = part([band([(L - 3, 98), (R + 3, 98), (R + 5, 105), (L - 5, 105)], "wood", (0, 98), (0, 105), [5, 3, 2, 1])], color="wood.0")
    return [front] + frieze, horns + [crown, gem, base] + eye(-1, eyes, look) + eye(1, eyes, look)


def pose(o=0.0, eyes="open", look=0, tongue=0, t=0.0, la=((9, 12), (12, 26)), ra=None, fist="open", fl=(0, 0), fr=(0, 0), doors=(True, True), sy=1.0, sx=1.0, rot=0, dx=0, dy=0, ajar=None):
    ra = ra or la
    back, front = case(eyes, look)
    mouth = coat_rail(o, tongue, t)
    dl, dr = (o, o) if ajar is None else ajar
    d = ([door(-1, dl)] if doors[0] else []) + ([door(1, dr)] if doors[1] else [])
    arms = arm(-1, *la, fist) + arm(1, *ra, fist)
    g = dict(scaleX=sx, scaleY=sy, rot=rot, dx=dx, dy=dy, pivot=[CX, FLOOR])
    plain = sy == 1 and sx == 1 and rot == 0
    def put(ops): return ops if plain and not dx and not dy else [group(ops, **({"dx": dx, "dy": dy} if plain else g))]
    tongue_out = tongue > 26
    return dict(feet=[foot(-1, *fl), foot(1, *fr)] if not dy else put([foot(-1, *fl), foot(1, *fr)]), case=put(back + mouth), doors=put(d + front + lick(tongue, t)), arms=put(arms), tongue=[])


def cloud(x, y, r, b=0): return [ball(x - r * .9, y, r * .8, r * .6, "dust", -.1 + b), ball(x + r * .9, y + .5, r * .9, r * .65, "dust", -.12 + b), ball(x, y - r * .4, r, r * .8, "dust", b)]


def heap(n, fall):
    """What is left: planks, a crest, a coat, and one glove that waves goodbye."""
    rnd = random.Random(5)
    ops = []
    planks = [(40, 104, -8, 46), (78, 105, 11, 44), (56, 99, 14, 40), (84, 97, -20, 34), (44, 94, -26, 30), (66, 92, 4, 38), (62, 108, 0, 60)]
    for i, (x, y, r, l) in enumerate(planks):
        y -= fall * (2 + i)
        ops.append(part([rect(x - l // 2, y - 3, l, 7, "wood.3" if i % 2 else "wood.2"), rect(x - l // 2, y - 3, l, 1, "wood.5" if i % 2 else "wood.4"), line(x - l // 2 + 4, y + 1, x + l // 2 - 7, y + 1, "wood.1"), rect(x + l // 2 - 4, y - 1, 1, 1, "gold.1")], color="wood.0", rot=r + fall * (i % 3 - 1) * 6, pivot=[x, y]))
    ops.insert(5, part([limb([(38, 100 - fall * 4, 6), (52, 92 - fall * 5, 7), (66, 98 - fall * 4, 6)], "coat")], color="coat.0"))
    crest = part([band([(44, 90), (50, 84), (58, 81), (64, 75), (70, 81), (78, 84), (84, 90)], "wood", (0, 75), (0, 91), [5, 4, 3, 2]), ball(64, 84, 4, 3.6, "scarf", .1)], color="wood.0", rot=-14, pivot=[64, 86], dy=-fall * 5)
    return ops, [crest]


def make(s):
    s("sprite_create", name="armoiregeddon", width=W, height=H, ramps=RAMPS, layers=["line", "feet", "case", "armsback", "doors", "arms", "air"], tags=TAGS)
    s("sprite_frames", name="armoiregeddon", foot=[CX, FLOOR + 1])
    cels = []

    def frame(n, p, air=()):
        for l in ("feet", "case", "doors", "arms"): cels.append(cel(n, l, p.get(l, [])))
        cels.append(cel(n, "air", list(air)))
        cels.append(cel(n, "line", [outline("void", around="all", skip=["air"])]))

    down = ((6, 14), (7, 30)); low = ((8, 14), (9, 29))
    # asleep: a piece of furniture that snores
    frame(0, pose(eyes="shut", la=((2, 16), (1, 30)), fist="shut", ajar=(.0, .0)))
    frame(1, pose(eyes="shut", la=((2, 16), (1, 31)), fist="shut", ajar=(.12, .16), sy=1.0))
    # idle: heavy breath, the doors work like jaws
    frame(2, pose(la=down)); frame(3, pose(la=low, o=.10, sy=.985, look=1)); frame(4, pose(la=((7, 14), (9, 30)), o=.16, look=1)); frame(5, pose(la=low, o=.06, sy=.985))
    # walk: tips from one corner to the other, as one moves a wardrobe
    frame(6, pose(rot=-5, sy=.98, fl=(0, 0), fr=(7, 1), la=((7, 10), (12, 24)), ra=((7, 16), (5, 31)), o=.08, dx=-2)); frame(7, pose(la=down, o=.02, sy=.98))
    frame(8, pose(rot=5, sy=.98, fl=(7, 1), fr=(0, 0), la=((7, 16), (5, 31)), ra=((7, 10), (12, 24)), o=.08, dx=2)); frame(9, pose(la=down, o=.02, sy=.98))
    # the slam: down, held; up, stretched; down, flat
    frame(10, pose(sy=.92, sx=1.03, la=((8, 14), (6, 28)), eyes="open")); frame(11, pose(sy=.84, sx=1.06, la=((10, 10), (4, 24)), eyes="wide", fist="shut", o=.05))
    frame(12, pose(sy=1.0, sx=.97, la=((8, -6), (10, -22)), fl=(-0, -3), fr=(0, -3), o=.2)); frame(13, pose(la=((9, -8), (6, -24)), o=.35, tongue=24, t=1, eyes="wide", fist="shut"))
    frame(14, pose(sy=.82, sx=1.08, la=((12, 6), (17, 22)), o=.5, tongue=14, t=2, eyes="wide", fl=(0, 3), fr=(0, 3)), cloud(18, 108, 7) + cloud(110, 108, 7))
    frame(15, pose(sy=.92, sx=1.03, la=((10, 8), (15, 22)), o=.25, fl=(0, 2), fr=(0, 2)), cloud(11, 106, 6, .1) + cloud(117, 106, 6, .1)); frame(16, pose(sy=.98, la=low, o=.08), cloud(8, 104, 3, .2) + cloud(120, 104, 3, .2))
    # hangers: both arms crossed deep, then flung wide
    frame(17, pose(o=.30, la=((3, 6), (-8, 14)), fist="shut", sy=.98)); frame(18, pose(o=.42, la=((2, 4), (-13, 10)), fist="shut", sy=.95, sx=1.02, eyes="wide"))
    frame(19, pose(o=1, la=((10, -6), (16, -14)), tongue=18, t=1, eyes="wide")); frame(20, pose(o=.95, la=((11, -2), (17, -6)), tongue=22, t=2, eyes="wide")); frame(21, pose(o=.4, la=((8, 8), (12, 22)), tongue=0))
    # the roar: wide open, the scarf out, everything in there wants out
    frame(22, pose(o=.35, la=((8, 6), (10, 22)), sy=.93, sx=1.03))
    for i in range(4):
        frame(23 + i, pose(o=[.96, 1, .92, 1][i], la=((10, -4 + i % 2 * 2), (15 + i % 2, -16 + i % 2 * 3)), tongue=[26, 29, 27, 30][i], t=i * 1.6, eyes="wide", dx=[-1, 1, -1, 1][i]))
    # hurt
    frame(27, pose(rot=-6, o=.5, ajar=(.6, .3), eyes="x", la=((10, -8), (13, -20)), tongue=12, t=1, dx=-2)); frame(28, pose(rot=2, o=.2, eyes="x", la=((8, 10), (11, 25)), sy=.96))
    # death: a shudder, a door goes, the other goes, it leans, thinks about it, and is firewood
    frame(29, pose(rot=-7, ajar=(.7, .3), eyes="x", la=((10, -8), (12, -22)), tongue=16, dx=-2))
    frame(30, pose(rot=6, ajar=(.9, .5), eyes="x", la=((10, -6), (13, -18)), tongue=18, t=2, dx=2))
    fallen = part([band([(6, 104), (34, 100), (38, 108), (8, 113)], "wood", (6, 100), (38, 113), [4, 3, 3, 2]), line(12, 107, 32, 104, "wood.1")], color="wood.0")
    fallen2 = part([band([(92, 101), (121, 105), (119, 113), (90, 109)], "wood", (92, 100), (120, 113), [4, 3, 2, 2]), line(97, 105, 115, 108, "wood.1")], color="wood.0")
    p = pose(rot=-4, doors=(False, True), ajar=(0, .8), eyes="x", la=((9, 8), (9, 24)), tongue=22, t=3); p["feet"].insert(0, fallen); frame(31, p, cloud(14, 100, 5))
    p = pose(rot=5, doors=(False, False), eyes="out", la=((8, 12), (6, 28)), tongue=25, t=4, sy=.97); p["feet"][:0] = [fallen, fallen2]; frame(32, p, cloud(112, 99, 5))
    p = pose(rot=11, doors=(False, False), eyes="out", la=((6, 14), (3, 30)), tongue=26, t=5, sy=.94, dx=3); p["feet"][:0] = [fallen, fallen2]; frame(33, p)
    a, b = heap(34, 5); frame(34, dict(case=a, doors=b), cloud(26, 100, 10) + cloud(100, 98, 11) + cloud(64, 104, 13))
    a, b = heap(35, 1); frame(35, dict(case=a, doors=b), cloud(14, 103, 8, .1) + cloud(114, 102, 8, .1) + cloud(46, 78, 6, .15) + cloud(84, 80, 5, .15))
    a, b = heap(36, 0); frame(36, dict(case=a, doors=b + arm(1, (-8, 32), (-7, 16))[:0] + [part([limb([(90, 104, 6), (93, 92, 6), (92, 84, 6.4)], "coat"), limb([(92, 83, 6.8), (92, 81.5, 6.8)], "gold")], color="coat.0"),
          part([limb([(91 + k * 2.4, 74, 2), (89 + k * 4.2, 67 + abs(k) * 1.5, 1.6)], "glove") for k in (-1.4, -.4, .6, 1.6)] + [ball(92, 75, 5, 4.6, "glove", .05)], color="coat.0")]))
    return cels
