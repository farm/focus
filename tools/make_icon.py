"""Draws Tabnesia's logo, a browser tab split by a slash: solid above it, a dashed
outline below it (the part that's forgotten).

One set of shapes, written out three ways, so they always match:
  - Resources/drawable/appicon_foreground.xml: white vector, the adaptive icon's
    foreground and monochrome layer (Android 8+), and the lock screen logo (tinted in code)
  - Resources/drawable/splash_logo.xml: the same in the theme's foreground colour,
    for the splash screen
  - Resources/mipmap-*/appicon.png and appicon_round.png: whole icons with the purple
    background, for Android 7 (no adaptive icons)

The vectors use plain filled paths only (no dashes or clip paths, which Android's
vector drawables lack), so the dashes and the cut along the slash are computed here.

Run from the repo root: python tools/make_icon.py   (needs Pillow)
"""
import math
from pathlib import Path

from PIL import Image, ImageDraw

RES = Path(__file__).resolve().parent.parent / "Tabnesia" / "Resources"
BACKGROUND = (0x75, 0x42, 0xE5)  # ic_launcher_background

# Adaptive icon canvas: 108 x 108, of which launchers show about the middle 72
# and promise the middle 66 (21..87) survives any mask.
SIZE = 108.0
CUT = 108.0           # the slash runs along x + y = CUT, through the centre
GAP = 5.4             # how far each half stays clear of that line, measured in x + y: 2 units of space beside the slash
SLASH_WIDTH = 3.6
SLASH_HALF = 18.5     # half the slash's length along its own direction
DASH, SPACE, DASH_WIDTH = 4.2, 3.0, 2.3


def quad(p0, p1, p2, n=6):
    """Points along a quadratic Bezier, without p0."""
    return [((1 - t) ** 2 * p0[0] + 2 * (1 - t) * t * p1[0] + t * t * p2[0],
             (1 - t) ** 2 * p0[1] + 2 * (1 - t) * t * p1[1] + t * t * p2[1])
            for t in (i / n for i in range(1, n + 1))]


def tab_outline():
    """The tab, a rounded box with a raised tab on its top left, as a closed polygon.
    Drawn in a 42 x 38 box, then placed centred on the canvas."""
    pts = [(0, 34), (0, 8)]
    pts += quad((0, 8), (0, 4), (4, 4))
    pts += [(8, 4)]
    pts += quad((8, 4), (10, 4), (11, 1.5), 3)
    pts += quad((11, 1.5), (12, 0), (14, 0), 3)
    pts += [(19, 0)]
    pts += quad((19, 0), (21, 0), (22, 1.5), 3)
    pts += quad((22, 1.5), (23, 4), (25, 4), 3)
    pts += [(38, 4)]
    pts += quad((38, 4), (42, 4), (42, 8))
    pts += [(42, 34)]
    pts += quad((42, 34), (42, 38), (38, 38))
    pts += [(4, 38)]
    pts += quad((4, 38), (0, 38), (0, 34))
    scale = 1.05
    w, h = 42 * scale, 38 * scale
    ox, oy = (SIZE - w) / 2, (SIZE - h) / 2 + 0.5
    pts = [(ox + x * scale, oy + y * scale) for x, y in pts]
    if pts[0] == pts[-1]:
        pts.pop()
    return pts


def clip_half_plane(poly, keep):
    """Sutherland-Hodgman against one half-plane; keep(p) gives a signed distance,
    inside where >= 0."""
    out = []
    for i, cur in enumerate(poly):
        prev = poly[i - 1]
        dc, dp = keep(cur), keep(prev)
        if dc >= 0:
            if dp < 0:
                t = dp / (dp - dc)
                out.append((prev[0] + t * (cur[0] - prev[0]), prev[1] + t * (cur[1] - prev[1])))
            out.append(cur)
        elif dp >= 0:
            t = dp / (dp - dc)
            out.append((prev[0] + t * (cur[0] - prev[0]), prev[1] + t * (cur[1] - prev[1])))
    return out


def dashes(poly):
    """Dash segments along the closed outline, only where they're clear of the slash."""
    ring = poly + [poly[0]]
    lengths = [math.dist(a, b) for a, b in zip(ring, ring[1:])]
    total = sum(lengths)
    period = DASH + SPACE
    count = round(total / period)
    period = total / count  # whole number of dashes around the outline, evenly spaced
    dash = period * DASH / (DASH + SPACE)

    def at(s):
        s %= total
        for (a, b), l in zip(zip(ring, ring[1:]), lengths):
            if s <= l:
                t = s / l if l else 0
                return (a[0] + t * (b[0] - a[0]), a[1] + t * (b[1] - a[1]))
            s -= l
        return ring[-1]

    out = []
    for i in range(count):
        start = i * period
        pts = [at(start + dash * k / 4) for k in range(5)]  # follows corners
        if all(x + y >= CUT + GAP + DASH_WIDTH / 2 for x, y in pts):
            out.append(pts)
    return out


def stroke_polygon(pts, width):
    """A dash or the slash as a filled outline: offset sides, round caps."""
    hw = width / 2
    left, right = [], []
    for i, p in enumerate(pts):
        a = pts[max(i - 1, 0)]
        b = pts[min(i + 1, len(pts) - 1)]
        dx, dy = b[0] - a[0], b[1] - a[1]
        l = math.hypot(dx, dy) or 1
        nx, ny = -dy / l * hw, dx / l * hw
        left.append((p[0] + nx, p[1] + ny))
        right.append((p[0] - nx, p[1] - ny))

    def cap(p, q, n=6):  # half circle around p, facing away from q
        ang = math.atan2(p[1] - q[1], p[0] - q[0])
        return [(p[0] + hw * math.cos(ang + math.pi / 2 - math.pi * k / n),
                 p[1] + hw * math.sin(ang + math.pi / 2 - math.pi * k / n)) for k in range(1, n)]

    return left + cap(pts[-1], pts[-2]) + right[::-1] + cap(pts[0], pts[1])


def shapes():
    tab = tab_outline()
    solid = clip_half_plane(tab, lambda p: (CUT - GAP) - (p[0] + p[1]))
    c, d = SIZE / 2, SLASH_HALF / math.sqrt(2)
    slash = stroke_polygon([(c - d, c + d), (c, c), (c + d, c - d)], SLASH_WIDTH)
    return [solid, slash] + [stroke_polygon(p, DASH_WIDTH) for p in dashes(tab)]


def path_data(poly):
    return "M" + " L".join(f"{x:.2f},{y:.2f}" for x, y in poly) + " Z"


def write_vector(name, fill, comment):
    paths = "\n".join(f'    <path android:fillColor="{fill}" android:pathData="{path_data(p)}" />'
                      for p in shapes())
    (RES / "drawable" / name).write_text(
        '<?xml version="1.0" encoding="utf-8"?>\n'
        f"<!-- {comment} Generated by tools/make_icon.py: edit that, not this. -->\n"
        '<vector xmlns:android="http://schemas.android.com/apk/res/android"\n'
        '    android:width="108dp" android:height="108dp"\n'
        f'    android:viewportWidth="{SIZE:g}" android:viewportHeight="{SIZE:g}">\n'
        f"{paths}\n</vector>\n", encoding="utf-8", newline="\n")


def write_pngs():
    # Legacy icons are 48dp and show the adaptive canvas's middle 72 units, full bleed.
    for folder, px in (("mdpi", 48), ("hdpi", 72), ("xhdpi", 96), ("xxhdpi", 144), ("xxxhdpi", 192)):
        ss = 8
        big = px * ss
        k = big / 72.0

        def place(p):
            return [((x - 18) * k, (y - 18) * k) for x, y in p]

        for name, round_ in (("appicon.png", False), ("appicon_round.png", True)):
            img = Image.new("RGBA", (big, big), (0, 0, 0, 0))
            draw = ImageDraw.Draw(img)
            m = big * 0.04  # a little margin, as launcher icons have
            if round_:
                draw.ellipse([m, m, big - m, big - m], fill=BACKGROUND)
            else:
                draw.rounded_rectangle([m, m, big - m, big - m], radius=big * 0.2, fill=BACKGROUND)
            for poly in shapes():
                draw.polygon(place(poly), fill=(255, 255, 255))
            img.resize((px, px), Image.LANCZOS).save(RES / f"mipmap-{folder}" / name)


if __name__ == "__main__":
    write_vector("appicon_foreground.xml", "#FFFFFFFF",
                 "Tabnesia's logo in white: the adaptive icon's foreground and monochrome layer, and the lock screen logo (tinted in code).")
    write_vector("splash_logo.xml", "@color/chrome_foreground",
                 "Tabnesia's logo in the theme's foreground colour, for the splash screen.")
    write_pngs()
    print("Wrote", len(shapes()), "shapes")
