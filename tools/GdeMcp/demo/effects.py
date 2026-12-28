from pen import *
import random

STEAM = {"steam": ["#7E93B8", "#A9BEDC", "#D6E4F2", "#FFFFFF"]}
DUST = {"dust": ["#4A3C52", "#7C6C80", "#B0A0AC", "#E0D6D8"], "wood": ["#22101E", "#7C3A34", "#DB9555", "#F7CB86"]}
VOLT = {"volt": ["#2A2A9C", "#4C7CF0", "#8FD8FF", "#FFFFFF"], "sock": ["#5A1E5C", "#C8447C", "#FF9CB0"], "wool": ["#B8A8C8", "#FFF4E8"], "ink": "#181038"}


def blob(c, r, ramp, seed, spread=1.0, n=6, bias=0):
    rnd = random.Random(seed)
    o = []
    for i in range(n):
        a = 360 * i / n + rnd.uniform(-20, 20)
        x, y = pol(c, c, r * .62 * spread, a)
        o.append(ball(x, y, r * rnd.uniform(.42, .58), r * rnd.uniform(.38, .52), ramp, bias))
    return o + ([ball(c, c, r * .72, r * .66, ramp, bias + .12)] if spread < 1.3 else [])


def bolt(x0, y0, x1, y1, rnd, wild=3.0, steps=4):
    p = [(x0, y0)]
    for i in range(1, steps):
        t = i / steps
        p.append((x0 + (x1 - x0) * t + rnd.uniform(-wild, wild), y0 + (y1 - y0) * t + rnd.uniform(-wild, wild)))
    p.append((x1, y1))
    return [line(*a, *b, "volt.2") for a, b in zip(p, p[1:])] + [line(*a, *b, "volt.3") for a, b in list(zip(p, p[1:]))[1:-1:2]]


SOCK = ["...wwww.", "...wwww.", "...ssss.", "...sttt.", "...wwww.", "...sttt.", "..sstts.", ".ssttts.", "sttttss.", "swwtss..", ".sswss.."]
KEY = {"w": "wool.1", "s": "sock.1", "t": "sock.2"}


def make(s):
    def new(name, w, h, ramps, tags, cels):
        try: s("sprite_delete", name=name)
        except Exception: pass
        s("sprite_create", name=name, width=w, height=h, ramps=ramps, layers=["line", "body"], tags=tags)
        s("sprite_draw", name=name, cels=cels)

    # a cloud of steam that rolls, grows and comes apart
    new("fx_steam", 28, 28, STEAM, [dict(name="fly", times=[60, 60, 70, 70, 80]), dict(name="end", times=[60, 70, 80, 90], once=True)],
        [cel(i, "body", blob(14, 5 + i * 1.1, "steam", i + 1)) for i in range(5)] +
        [cel(5, "body", blob(14, 10, "steam", 9))] +
        [cel(5 + i, "body", [ball(*pol(14, 14, 4.5 + i * 2 + k % 2, k * 60 + i * 12), (4.4, 2.9, 1.5)[i - 1] - k % 2 * .6, (3.8, 2.4, 1.2)[i - 1] - k % 2 * .5, "steam", -.02) for k in range(6)]) for i in (1, 2, 3)])
    # the slam's wave: splinters riding a low roll of dust, drawn going right
    c = []
    for i in range(4):
        w = [ball(8, 15, 5, 3.4, "dust", -.15), ball(14 + i % 2, 13, 6, 5.2, "dust", 0), ball(20, 14 - i % 2, 4.6, 4.8, "dust", .1), ball(16, 16.4, 9, 2.4, "dust", -.2)]
        w += [part([poly([(12, 9), (15, 7), (20, 10), (17, 12)], "wood.2"), line(13, 9, 17, 11, "wood.3")], color="wood.0", rot=i * 90, pivot=[16, 9.5], dy=-(i % 2) * 2)]
        for k, (px_, py_) in enumerate(((7, 11), (22, 8))): w.append(part([rect(px_ - 3, py_ - 1, 7, 2, "wood.2"), rect(px_ - 3, py_ - 1, 6, 1, "wood.3")], color="wood.0", rot=k * 60 + i * 90 + 20, pivot=[px_, py_], dy=-((i + k) % 3)))
        c += [cel(i, "body", w), cel(i, "line", [outline("dust.0", around="all")])]
    new("fx_wave", 28, 20, DUST, [dict(name="roll", times=[60] * 4)], c)
    # dust that stays where something stamped
    new("fx_puff", 24, 20, DUST, [dict(name="puff", times=[50, 60, 70, 80, 90], once=True)],
        [cel(i, "body", [ball(12 + sd * (2 + i * 1.9), 14 - i * .8 - (k % 2) * i, max(.8, 3.6 - i * .55 - k * .5), max(.7, 3 - i * .5 - k * .4), "dust", -.05 + i * .05) for sd in (-1, 1) for k in range(2)] + ([ball(12, 13, 4 - i, 3.4 - i, "dust", .1)] if i < 3 else [])) for i in range(5)])
    # a coat hanger, spinning; it was a gift
    H_ = {"iron": ["#201C38", "#5E5C84", "#A8AAD0", "#F0F4FF"]}
    c = []
    for i in range(8):
        shape = part([curve([(14, 11), (14, 8), (17, 7), (17, 4), (14, 3.5), (12.5, 5)], "iron.2", 1), line(14, 11, 4, 17, "iron.2", size=2), line(14, 11, 24, 17, "iron.1", size=2), line(4, 18, 24, 18, "iron.2", size=2),
                      line(5, 16, 13, 11, "iron.3"), line(7, 17, 18, 17, "iron.3")], color="iron.0", rot=i * 45, pivot=[14, 13.5])
        c.append(cel(i, "body", [shape] + ([curve([pol(14, 13.5, 12.4, i * 45 + 200 + a) for a in (0, 25, 50)], "iron.1")] if i % 2 else [])))
    new("fx_hanger", 28, 28, H_, [dict(name="spin", times=[35] * 8)], c)
    new("fx_splinters", 24, 24, DUST, [dict(name="break", times=[40, 50, 60, 70], once=True)],
        [cel(i, "body", [line(*pol(12, 12, 2 + i * 2.6, a), *pol(12, 12, 5 + i * 2 - (i > 2) * 2, a + 8), "wood.2" if a % 2 else "wood.3", size=1) for a in range(11, 371, 45)] + ([ell(12, 12, 3 - i, 3 - i, "wood.3")] if i < 2 else [])) for i in range(4)])
    # a moth: it has eaten better coats than yours
    M = {"wing": ["#33203C", "#7A5A6C", "#B89A94", "#EAD8B8"], "eye": "#FF5A3C", "ink": "#180E22"}
    c = []
    for i, up in enumerate((1, .45, -.35, .3)):
        o = []
        for sd in (-1, 1):
            tip = (13 + sd * 11, 11 - up * 8)
            o.append(part([poly([(13, 10), (13 + sd * 5, 10 - up * 8), tip, (13 + sd * 10, 13 - up * 3), (13 + sd * 4, 14)], "wing.2"), poly([(13, 12), (13 + sd * 8, 13 - up * 2), (13 + sd * 6, 18 - up), (13 + sd * 2, 16)], "wing.1"),
                           ell(13 + sd * 7, 10.5 - up * 5, 1.6, 1.6, "eye"), line(13 + sd * 3, 10 - up * 5, *tip, "wing.3", mode="inside")], color="wing.0"))
        o += [part([ball(13, 13, 2, 4, "wing", .15)], color="wing.0"), rect(12, 9, 1, 1, "eye"), rect(14, 9, 1, 1, "eye"), line(12, 8, 10, 5, "wing.3"), line(14, 8, 16, 5, "wing.3")]
        c.append(cel(i, "body", o))
    new("fx_moth", 27, 24, M, [dict(name="flap", times=[60, 50, 60, 50])], c)
    # Static Cling: one lonely sock, charged for a hundred years
    c = []
    for i in range(6):
        rnd = random.Random(40 + i)
        o = [ell(16, 16, 10.5, 10.5, "volt.0"), ell(16, 16, 9.2, 9.2, "volt.1", dx=0)]
        for k in range(3):
            a = i * 47 + k * 120
            o += bolt(*pol(16, 16, 9.5, a), *pol(16, 16, 9.5, a + 100), rnd, 2.6)
            o += bolt(*pol(16, 16, 9, a + 40), *pol(16, 16, 14.6, a + 55), rnd, 1.6, 3)
        o += [part([px(12, 11 - (i % 3 == 1), SOCK, KEY)], color="ink", rot=[-12, -4, 6, 12, 5, -5][i], pivot=[16, 16])]
        c.append(cel(i, "body", o))
    new("fx_static", 32, 32, VOLT, [dict(name="crackle", times=[50] * 6)], c)
    c = []
    for i in range(6):
        rnd = random.Random(70 + i)
        o = [ell(24, 24, 7 - i * 1.6, 7 - i * 1.6, "volt.3")] if i < 4 else []
        if i in (1, 2): o.insert(0, ell(24, 24, 9 + i * 3, 9 + i * 3, "volt.1")); o.insert(1, ell(24, 24, 7 + i * 3.4, 7 + i * 3.4, "volt.0"))
        for k in range(7 - i // 2):
            a = k * 360 / (7 - i // 2) + i * 13
            r0, r1 = i * 3.2, min(22.5, 9 + i * 5)
            if r1 > r0 + 2: o += bolt(*pol(24, 24, r0, a), *pol(24, 24, r1, a + rnd.uniform(-9, 9)), rnd, 2.4)
        c.append(cel(i, "body", o))
    new("fx_zap", 48, 48, VOLT, [dict(name="zap", times=[40, 50, 50, 60, 60, 70], once=True)], c)
    new("fx_spark", 12, 12, VOLT, [dict(name="spark", times=[50, 60, 70], once=True)],
        [cel(0, "body", [line(6, 1, 6, 10, "volt.2"), line(1, 6, 10, 6, "volt.2"), rect(5, 5, 3, 3, "volt.3")]), cel(1, "body", [line(3, 3, 9, 9, "volt.2"), line(9, 3, 3, 9, "volt.2"), rect(6, 6, 1, 1, "volt.3")]), cel(2, "body", [rect(2, 3, 1, 1, "volt.1"), rect(9, 4, 1, 1, "volt.2"), rect(4, 9, 1, 1, "volt.1"), rect(8, 8, 1, 1, "volt.2")])])
    new("icon_static", 16, 16, VOLT, [dict(name="icon", frames=1)],
        [cel(0, "body", [part([px(3, 3, SOCK, KEY)], color="ink"), px(10, 1, ["..yy.", ".yy..", "yyyy.", "..yy.", ".yy..", ".y..."], {"y": "volt.2"}), px(11, 2, [".w", "w.", ".."], {"w": "volt.3"})]), cel(0, "line", [outline("ink", around="all")])])


NAMES = ["fx_steam", "fx_wave", "fx_puff", "fx_hanger", "fx_splinters", "fx_moth", "fx_static", "fx_zap", "fx_spark", "icon_static"]
