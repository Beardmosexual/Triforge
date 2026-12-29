from pen import *

RAMPS = {
    "skin": ["#2A2038", "#5E6A4C", "#93AC5E", "#CFE08A"],
    "red": ["#3A1024", "#8E1F34", "#D23B3E", "#F58A5E"],
    "blue": ["#141A3C", "#2A4282", "#4C78C8"],
    "brass": ["#5A3420", "#D89A3C", "#FFE59A"],
    "paper": ["#A8937C", "#F3E6C8"],
    "white": "#FFFFFF", "ink": "#140E20", "slime": "#BFE8C8",
}
W, H = 62, 44
TAGS = [dict(name="idle", times=[260, 200, 260, 200]), dict(name="walk", times=[130] * 6), dict(name="talk", times=[110, 90, 120, 90]),
        dict(name="fidget", times=[140, 160, 180, 180, 420, 160, 140], once=True)]


def pose(stretch=0, neck=0, dy=0, eye=(0, 0), brow=0, mouth=0, blink=False, flag=0, door=0, letter=None, trail=True, cap=0):
    """The snail looks right. stretch: how far the foot reaches; neck: up; flag: the mailbox flag, degrees."""
    foot, shell, head, hand = [], [], [], []
    gx = 40 + stretch
    foot.append(part([limb([(6 - stretch * .6, 41.2, 1.2), (14, 40, 2.6), (30, 39.6, 3), (gx, 38.5, 3.4)], "skin", 0),
                      line(8, 42, gx, 42, "skin.1", mode="inside")]))
    # neck and head, the muzzle to the right
    nx, ny = gx + 2, 27 - neck
    head.append(part([limb([(gx - 1, 38, 3.8), (gx + 1.5, 33 - neck * .5, 3.2), (nx, ny, 4.8), (nx + 3, ny + 1, 4.2)], "skin", 0.04)]))
    # moustache of an old civil servant, and what he says under it
    mx, my = round(nx + 2), round(ny + 2)
    if mouth: head.append(ell(mx + 1.5, my + 3, 2.2, mouth, "ink"))
    if mouth > 1.5: head.append(rect(mx + 1, my + 4, 2, 1, "red.2"))
    head.append(px(mx - 4, my - 1, ["..ww..ww..", ".wwwwwwww.", "wwp.ww.pww", "wp......pw"], {"w": "white", "p": "paper.0"}))
    # the cap: blue, a brass badge, a shining peak
    cx, cy = nx + .5, ny - 4 + cap
    head.append(part([poly([(cx - 5.5, cy + 1), (cx - 6.5, cy - 3.5), (cx - 1, cy - 5.5), (cx + 5, cy - 4), (cx + 5, cy + 1)], "blue.1"),
                      line(cx - 5, cy - 3, cx + 1, cy - 5, "blue.2", mode="inside"), rect(round(cx - 6), round(cy), 11, 1, "ink"),
                      poly([(cx + 2, cy), (cx + 10, cy + 1), (cx + 9, cy + 3), (cx + 2, cy + 2)], "ink"), line(cx + 4, cy + 1, cx + 8, cy + 1, "blue.2"),
                      px(round(cx + 1), round(cy - 3), ["by", "bb"], {"b": "brass.1", "y": "brass.2"})]))
    # eyes on stalks, straight through the cap: regulations say nothing about holes
    for i, ox in enumerate((-2.5, 5)):
        ex, ey = nx + ox + eye[0] * .4, ny - 15.5 + (1 if i else 0) + eye[1] * .3
        head.append(part([limb([(nx + ox * .6, ny - 7, 1.5), (ex, ey, 1.4)], "skin", 0.05)]))
        ex, ey = round(ex), round(ey)
        if blink: head.append(part([ball(ex, ey, 3.2, 3.2, "skin", .1), line(ex - 2, ey, ex + 2, ey, "ink")]))
        else: head.append(part([ell(ex, ey, 3.2, 3.4, "white"), rect(ex - 1 + eye[0], ey - 1 + eye[1], 2, 3, "ink")] + ([line(ex - 3, ey - 3, ex + 2, ey - 3, "skin.2", mode="inside"), line(ex - 3, ey - 2, ex + 2, ey - 2, "skin.1", mode="inside")] if brow > 0 else [])))
    # the shell is a mailbox: a round-topped tin, its door on the side we see, a slot, a flag
    X, Y = 9, 12 + dy
    box = [band([(X, Y + 24), (X, Y + 9), (X + 3, Y + 3), (X + 9, Y), (X + 17, Y), (X + 23, Y + 3), (X + 26, Y + 9), (X + 26, Y + 24)], "red", (X + 4, Y), (X + 22, Y + 25), [3, 2, 2, 2, 1, 1]),
           rect(X, Y + 21, 27, 2, "red.1", mode="inside"), line(X + 5, Y + 3, X + 12, Y + 1, "red.3", mode="inside")]
    # a snail after all: a coil pressed in the tin
    face = [ell(X + 11, Y + 12.5, 8, 8, "red.1"), ell(X + 11.3, Y + 12.9, 7, 7, "red.2"),
            curve([(X + 18, Y + 13), (X + 11, Y + 19), (X + 5, Y + 13), (X + 10, Y + 7), (X + 15, Y + 11), (X + 12, Y + 15), (X + 9, Y + 13), (X + 11, Y + 11)], "red.0", 1),
            curve([(X + 6, Y + 9), (X + 10, Y + 6), (X + 14, Y + 7)], "red.3", 1)]
    shell.append(part(box))
    shell += face
    shell.append(part([rect(X + 5, Y + 2, 11, 1, "ink")], color="brass.1"))
    fl = part([rect(X + 20, Y - 6, 1, 12, "brass.1"), poly([(X + 20, Y - 7), (X + 13, Y - 7), (X + 13, Y - 3), (X + 20, Y - 3)], "brass.1"), line(X + 14, Y - 7, X + 19, Y - 7, "brass.2")], rot=flag, pivot=[X + 20, Y + 5])
    shell.append(fl)
    if letter:
        lx, ly, rot = letter
        hand.append(part([rect(lx - 6, ly - 4, 12, 8, "paper.1"), line(lx - 6, ly - 4, lx, ly, "paper.0"), line(lx + 5, ly - 4, lx, ly, "paper.0"), rect(lx - 1, ly - 1, 2, 2, "red.2"), line(lx - 6, ly - 4, lx + 5, ly - 4, "white")], color="ink", rot=rot, pivot=[lx, ly]))
    glow = [line(1, 43, 14, 43, "slime"), line(3, 42, 6, 42, "slime")] if trail else []
    return foot, shell, head, hand, glow


def make(s):
    s("sprite_create", name="slimothy", width=W, height=H, ramps=RAMPS, layers=["line", "slime", "foot", "head", "shell", "letter"], tags=TAGS)
    cels = []

    def frame(n, p):
        for layer, ops in zip(("foot", "shell", "head", "letter", "slime"), p): cels.append(cel(n, layer, ops))
        cels.append(cel(n, "line", [outline("ink", around="all", skip=["slime"])]))

    frame(0, pose()); frame(1, pose(neck=1, dy=0, eye=(0, 0), cap=-1)); frame(2, pose(neck=1, blink=True)); frame(3, pose(neck=0, cap=0, eye=(1, 0)))
    for i in range(6):
        frame(4 + i, pose(stretch=[0, 1, 2, 3, 2, 1][i], neck=[0, 0, -1, -1, 0, 1][i], dy=[0, 0, -1, -1, 0, 0][i], flag=[0, 4, 8, 4, -4, -6][i], eye=(1, 0), cap=[0, 0, 0, 0, -1, -1][i]))
    frame(10, pose(neck=1, mouth=2.4, brow=-1)); frame(11, pose(mouth=1.2)); frame(12, pose(neck=2, mouth=2.8, brow=-1, cap=-1, flag=-6, eye=(0, -1))); frame(13, pose(neck=1, mouth=1, blink=True))
    # fidget: the flag goes up by itself, he finds a letter, reads who it is for, is appalled at the date, and eats the evidence
    frame(14, pose(flag=-20, eye=(-1, 0)))
    frame(15, pose(neck=1, flag=12, eye=(-1, 0), letter=(29, 9, -18)))
    frame(16, pose(neck=0, letter=(42, 24, 8), eye=(0, 1)))
    frame(17, pose(neck=0, letter=(47, 35, -6), eye=(0, 1), brow=1))
    frame(18, pose(neck=3, letter=(47, 35, -6), eye=(0, 1), brow=-1, mouth=2.6, cap=-3))
    frame(19, pose(neck=0, letter=(20, 9, 0), eye=(-1, 0)))
    frame(20, pose(neck=0, eye=(1, 0), flag=6))
    return cels
