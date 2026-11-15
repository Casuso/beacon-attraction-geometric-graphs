"""Figures for docs/research/vertex-kernel.md.

Run from the repository root:  python3 tools/research/figures.py
Writes SVG files into docs/research/figures/. The shaded regions are computed with the
same code the prototype uses (kernel_lab.dead_pieces), not drawn by hand.
"""
import math
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from kernel_lab import Graph2, dead_pieces, fails, _clip  # noqa: E402

OUT = os.path.join(HERE, "..", "..", "docs", "research", "figures")

INK = "#1f2328"
MUTED = "#6e7781"
GRID = "#eaeef2"
AXIS = "#d0d7de"
DEAD = "#f7cfc9"
CONE = "#e9897c"
FAIL = "#b3261e"
OK = "#1a7f37"
FONT = "font-family='Helvetica, Arial, sans-serif'"


def esc(s):
    return (s.replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;")
             .replace("'", "&#39;").replace('"', "&quot;"))


class Svg:
    def __init__(self, xmin, xmax, ymin, ymax, scale, legend_h=0, margin=28):
        self.xmin, self.xmax, self.ymin, self.ymax = xmin, xmax, ymin, ymax
        self.s, self.m = scale, margin
        self.w = int((xmax - xmin) * scale + 2 * margin)
        self.plot_h = int((ymax - ymin) * scale + 2 * margin)
        self.h = self.plot_h + legend_h
        self.items = []

    def X(self, x):
        return round(self.m + (x - self.xmin) * self.s, 2)

    def Y(self, y):
        return round(self.m + (self.ymax - y) * self.s, 2)

    def add(self, s):
        self.items.append(s)

    def grid(self, step=1, label_step=2):
        x = math.ceil(self.xmin / step) * step
        while x <= self.xmax:
            self.add(f"<line x1='{self.X(x)}' y1='{self.Y(self.ymin)}' x2='{self.X(x)}' y2='{self.Y(self.ymax)}' "
                     f"stroke='{AXIS if x == 0 else GRID}' stroke-width='1'/>")
            if x % label_step == 0:
                self.add(f"<text x='{self.X(x)}' y='{self.Y(self.ymin) + 16}' font-size='11' fill='{MUTED}' "
                         f"text-anchor='middle' {FONT}>{x}</text>")
            x += step
        y = math.ceil(self.ymin / step) * step
        while y <= self.ymax:
            self.add(f"<line x1='{self.X(self.xmin)}' y1='{self.Y(y)}' x2='{self.X(self.xmax)}' y2='{self.Y(y)}' "
                     f"stroke='{AXIS if y == 0 else GRID}' stroke-width='1'/>")
            if y % label_step == 0:
                self.add(f"<text x='{self.X(self.xmin) - 8}' y='{self.Y(y) + 4}' font-size='11' fill='{MUTED}' "
                         f"text-anchor='end' {FONT}>{y}</text>")
            y += step

    def poly(self, pts, fill, stroke="none", sw=1, opacity=1.0):
        d = " ".join(f"{self.X(x)},{self.Y(y)}" for x, y in pts)
        self.add(f"<polygon points='{d}' fill='{fill}' fill-opacity='{opacity}' stroke='{stroke}' stroke-width='{sw}'/>")

    def line(self, p, q, stroke=INK, sw=2.0, dash=None):
        extra = f" stroke-dasharray='{dash}'" if dash else ""
        self.add(f"<line x1='{self.X(p[0])}' y1='{self.Y(p[1])}' x2='{self.X(q[0])}' y2='{self.Y(q[1])}' "
                 f"stroke='{stroke}' stroke-width='{sw}' stroke-linecap='round'{extra}/>")

    def dot(self, p, r=5, fill=INK, stroke="none", sw=0):
        self.add(f"<circle cx='{self.X(p[0])}' cy='{self.Y(p[1])}' r='{r}' fill='{fill}' stroke='{stroke}' stroke-width='{sw}'/>")

    def cross(self, p, r=6, stroke=FAIL, sw=2.6):
        x, y = self.X(p[0]), self.Y(p[1])
        self.add(f"<path d='M{x - r},{y - r} L{x + r},{y + r} M{x - r},{y + r} L{x + r},{y - r}' "
                 f"stroke='{stroke}' stroke-width='{sw}' stroke-linecap='round' fill='none'/>")

    def text(self, p, s, dx=0, dy=0, size=13, fill=INK, anchor="start", weight="normal", px=None):
        x, y = (self.X(p[0]) + dx, self.Y(p[1]) + dy) if px is None else px
        # A white halo (drawn first, as its own element) keeps labels readable over shading.
        common = f"x='{x}' y='{y}' font-size='{size}' text-anchor='{anchor}' font-weight='{weight}' {FONT}"
        self.add(f"<text {common} fill='#ffffff' stroke='#ffffff' stroke-width='4' stroke-linejoin='round'>{esc(s)}</text>")
        self.add(f"<text {common} fill='{fill}'>{esc(s)}</text>")

    def legend(self, rows, x0=None, y0=None):
        x0 = self.m if x0 is None else x0
        y = self.plot_h + 6 if y0 is None else y0
        for kind, color, label in rows:
            if kind == "box":
                self.add(f"<rect x='{x0}' y='{y - 11}' width='18' height='14' fill='{color}' stroke='{AXIS}'/>")
            elif kind == "dash":
                self.add(f"<line x1='{x0}' y1='{y - 4}' x2='{x0 + 18}' y2='{y - 4}' stroke='{color}' stroke-width='2' stroke-dasharray='5 4'/>")
            elif kind == "dot":
                self.add(f"<circle cx='{x0 + 9}' cy='{y - 4}' r='5' fill='{color}'/>")
            elif kind == "cross":
                self.add(f"<path d='M{x0 + 4},{y - 9} L{x0 + 14},{y + 1} M{x0 + 4},{y + 1} L{x0 + 14},{y - 9}' stroke='{color}' stroke-width='2.4' stroke-linecap='round'/>")
            elif kind == "ring":
                self.add(f"<circle cx='{x0 + 9}' cy='{y - 4}' r='6.5' fill='none' stroke='{color}' stroke-width='2.4'/>")
            self.add(f"<text x='{x0 + 28}' y='{y}' font-size='13' fill='{INK}' {FONT}>{esc(label)}</text>")
            y += 21

    def save(self, name, title):
        os.makedirs(OUT, exist_ok=True)
        body = "\n".join(self.items)
        svg = (f"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 {self.w} {self.h}' width='{self.w}' height='{self.h}' "
               f"role='img' aria-label='{esc(title)}'>\n<title>{esc(title)}</title>\n"
               f"<rect width='{self.w}' height='{self.h}' fill='#ffffff'/>\n{body}\n</svg>\n")
        with open(os.path.join(OUT, name), "w") as f:
            f.write(svg)
        print("wrote", name, f"{self.w}x{self.h}")


def ray_to_window(svg, origin, ang):
    """End point of the ray from `origin` with direction angle `ang` at the window border."""
    dx, dy = math.cos(ang), math.sin(ang)
    t = math.inf
    if dx > 1e-12:
        t = min(t, (svg.xmax - origin[0]) / dx)
    elif dx < -1e-12:
        t = min(t, (svg.xmin - origin[0]) / dx)
    if dy > 1e-12:
        t = min(t, (svg.ymax - origin[1]) / dy)
    elif dy < -1e-12:
        t = min(t, (svg.ymin - origin[1]) / dy)
    return (origin[0] + dx * t, origin[1] + dy * t)


def tie_rays(g, v):
    """Bisector angles of the sectors narrower than 180 degrees."""
    ang = sorted(math.atan2(ry, rx) for rx, ry, _ in g.nb[v])
    out = []
    for i in range(len(ang)):
        gam = ang[(i + 1) % len(ang)] - ang[i]
        if gam <= 0:
            gam += 2 * math.pi
        if gam < math.pi - 1e-9:
            out.append(ang[i] + gam / 2)
    return out


def dead_cone(g, v, box):
    poly = [(box[0], box[1]), (box[2], box[1]), (box[2], box[3]), (box[0], box[3])]
    vx, vy = g.P[v]
    for rx, ry, _ in g.nb[v]:
        poly = _clip(poly, rx, ry, rx * vx + ry * vy)
        if not poly:
            break
    return poly


def figure_dead_zone():
    g = Graph2([(0, 0), (4, 0), (0, 3), (-3, 2)], [(0, 1), (0, 2), (0, 3)])
    svg = Svg(-8, 9, -7, 8, 40, legend_h=128)
    box = (svg.xmin, svg.ymin, svg.xmax, svg.ymax)
    svg.grid(1, 2)
    for poly in dead_pieces(g, 0, box, tol=0.0, merge=False):
        if len(poly) >= 3:
            svg.poly(poly, DEAD)
    cone = dead_cone(g, 0, box)
    if len(cone) >= 3:
        svg.poly(cone, CONE)
    for a in tie_rays(g, 0):
        svg.line((0, 0), ray_to_window(svg, (0, 0), a), stroke=FAIL, sw=2, dash="6 5")
    for w in (1, 2, 3):
        svg.line(g.P[0], g.P[w], sw=3)
    for w, label, dx, dy in ((1, "w₁ (4, 0)", 8, 20), (2, "w₂ (0, 3)", -10, -10), (3, "w₃ (−3, 2)", -10, -10)):
        svg.dot(g.P[w])
        svg.text(g.P[w], label, dx, dy, anchor="start" if dx > 0 else "end")
    svg.dot(g.P[0], r=6)
    svg.text(g.P[0], "v (0, 0)", -10, 20, anchor="end", weight="bold")
    samples = [((3, 2), "(3, 2)", 9, -8), ((6, 3), "(6, 3)", 9, 5), ((5, 5), "(5, 5) tie", 10, 5),
               ((1, 2), "(1, 2)", 9, -8), ((-2, -5), "(−2, −5)", 10, 5), ((5, -2), "(5, −2)", 9, 5),
               ((-5, -1), "(−5, −1)", -9, 18), ((-6, 4), "(−6, 4)", 9, 5), ((-4, -2), "(−4, −2)", -9, 18)]
    for p, label, dx, dy in samples:
        bad = fails(g, 0, *p)
        if bad:
            svg.cross(p)
        else:
            svg.dot(p, r=5.5, fill=OK)
        svg.text(p, label, dx, dy, size=12, fill=FAIL if bad else OK, anchor="start" if dx > 0 else "end")
    svg.text((1.2, -3.6), "dead zone of v", size=14, fill=FAIL, weight="bold")
    svg.text((-3.9, -6.2), "dead cone", size=13, fill="#7a1a12", weight="bold")
    svg.legend([
        ("box", DEAD, "Dead zone of v: a beacon here leaves v stuck (short of a perpendicular, or no descent)"),
        ("box", CONE, "Dead cone: every edge of v is at 90° or more from the beacon"),
        ("dash", FAIL, "Tie ray: two edges are equally steep"),
        ("cross", FAIL, "Beacon position where the first step of v fails"),
        ("dot", OK, "Beacon position where the first step of v succeeds"),
    ])
    svg.save("dead-zone.svg", "The dead zone of a vertex v with three edges")


def figure_kings():
    nbrs = [(1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1), (0, -1), (1, -1)]
    g = Graph2([(0, 0)] + nbrs, [(0, i) for i in range(1, 9)])
    svg = Svg(-2.6, 2.6, -2.6, 2.6, 96, legend_h=92)
    box = (svg.xmin, svg.ymin, svg.xmax, svg.ymax)
    svg.grid(1, 1)
    for poly in dead_pieces(g, 0, box, tol=0.0, merge=False):
        if len(poly) >= 3:
            svg.poly(poly, DEAD)
    for a in tie_rays(g, 0):
        svg.line((0, 0), ray_to_window(svg, (0, 0), a), stroke=FAIL, sw=1.6, dash="6 5")
    for w in range(1, 9):
        svg.line(g.P[0], g.P[w], sw=3)
    for x in range(-2, 3):
        for y in range(-2, 3):
            if max(abs(x), abs(y)) == 2:
                svg.dot((x, y), r=5.5, fill=OK)
    for w in range(1, 9):
        svg.dot(g.P[w], r=5.5, fill=OK, stroke=INK, sw=2)
    svg.dot((0, 0), r=6.5)
    svg.text((0, 0), "v", 10, 20, weight="bold", size=15)
    svg.legend([
        ("box", DEAD, "Dead zone of v. Its eight neighbors sit on the boundary, which is safe."),
        ("dash", FAIL, "Tie rays at 22.5° + k·45°: irrational slopes, so no grid vertex lies on them"),
        ("dot", OK, "Grid vertices: none is inside the dead zone, so none is eliminated by v"),
    ])
    svg.save("kings-grid.svg", "The dead zone of an interior vertex of a king's grid")


def figure_neighbors():
    pts = [(0, 0), (0, 10), (10, 1), (30, -10)]   # a, d, m, c
    svg = Svg(-6, 36, -14, 14, 15, legend_h=72)
    svg.grid(2, 10)
    svg.poly([(svg.xmin, 0), (svg.xmax, 0), (svg.xmax, svg.ymax), (svg.xmin, svg.ymax)], DEAD)
    svg.line((svg.xmin, 0), (svg.xmax, 0), stroke=FAIL, sw=1.4)
    for a, b in ((1, 0), (0, 2), (2, 3)):
        svg.line(pts[a], pts[b], sw=3)
    names = ["a (0, 0)", "d (0, 10)", "m (10, 1)", "c (30, −10)"]
    place = [(-12, 22, "end"), (12, 5, "start"), (4, -14, "start"), (12, 5, "start")]
    in_kernel = [True, False, False, True]
    for p, name, (dx, dy, anchor), k in zip(pts, names, place, in_kernel):
        svg.dot(p, r=5.5)
        if k:
            svg.add(f"<circle cx='{svg.X(p[0])}' cy='{svg.Y(p[1])}' r='11' fill='none' stroke='{OK}' stroke-width='2.6'/>")
        svg.text(p, name, dx, dy, weight="bold" if k else "normal")
    svg.text((14, 9), "dead zone of the leaf d", size=14, fill=FAIL, weight="bold")
    svg.text((14, 6.6), "(beacons short of the perpendicular through a)", size=12, fill=FAIL)
    svg.legend([
        ("ring", OK, "In the kernel: a and c"),
        ("box", DEAD, "Dead zone of d: it contains m, so m is not in the kernel although both its neighbors are"),
    ])
    svg.save("neighbors-independent.svg", "Two kernel vertices separated by a vertex outside the kernel")


if __name__ == "__main__":
    figure_dead_zone()
    figure_kings()
    figure_neighbors()
