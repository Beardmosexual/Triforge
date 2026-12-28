"""Shorthand for sprite_draw's operations."""
import math


def ball(cx, cy, rx, ry, ramp, bias=0, **k): return dict(op="ball", cx=cx, cy=cy, rx=rx, ry=ry, ramp=ramp, bias=bias, **k)
def ell(cx, cy, rx, ry, color, **k): return dict(op="ellipse", cx=cx, cy=cy, rx=rx, ry=ry, color=color, **k)
def limb(points, ramp, bias=0, **k): return dict(op="limb", points=[list(p) for p in points], ramp=ramp, bias=bias, **k)
def poly(points, color=None, **k): return dict(op="poly", points=[list(p) for p in points], **({"color": color} if color else {}), **k)
def band(points, ramp, a, b, stops, **k): return dict(op="poly", points=[list(p) for p in points], ramp=ramp, **{"from": list(a)}, to=list(b), stops=stops, **k)
def line(x0, y0, x1, y1, color, **k): return dict(op="line", x0=x0, y0=y0, x1=x1, y1=y1, color=color, **k)
def curve(points, color, size=1, **k): return dict(op="curve", points=[list(p) for p in points], color=color, size=size, **k)
def rect(x, y, w, h, color, **k): return dict(op="rect", x=x, y=y, w=w, h=h, color=color, **k)
def px(x, y, rows, key, **k): return dict(op="pixels", x=x, y=y, rows=rows, key=key, **k)
def outline(color="auto", **k): return dict(op="outline", color=color, **k)
def group(ops, **k): return dict(op="group", ops=ops, **k)
def part(ops, color="auto", **k): return group(ops + [outline(color)], **k)     # a thing with its own dark line round it
def cel(frame, layer, ops): return dict(frame=frame, layer=layer, clear=True, ops=ops)
def pol(x, y, r, deg): a = math.radians(deg); return (x + r * math.cos(a), y + r * math.sin(a))
