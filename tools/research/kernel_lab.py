"""Research prototype for the vertex kernel. See docs/research/vertex-kernel.md.

Not part of the library. 2D only. Every decision uses exact integer arithmetic.
Floating point is used only to prune a search, never to decide, and every result of
the pruned search is compared with the plain early-exit test (MODEL.md section 6,
result 3) by the scripts that use this module.
"""
import math
from math import isqrt


class Graph2:
    """A 2D geometric graph with integer coordinates."""

    def __init__(self, pts, edges):
        self.P = [tuple(p) for p in pts]
        self.n = len(self.P)
        self.adj = [[] for _ in self.P]
        self.edges = []
        seen = set()
        for a, b in edges:
            if a == b:
                continue
            key = (a, b) if a < b else (b, a)
            if key in seen:
                continue
            seen.add(key)
            self.edges.append(key)
            self.adj[a].append(b)
            self.adj[b].append(a)
        # Neighbor vectors of every vertex: (rx, ry, |r|^2).
        self.nb = []
        for v, (x, y) in enumerate(self.P):
            self.nb.append([(self.P[w][0] - x, self.P[w][1] - y,
                             (self.P[w][0] - x) ** 2 + (self.P[w][1] - y) ** 2) for w in self.adj[v]])

    def is_connected(self):
        if self.n == 0:
            return True
        seen = [False] * self.n
        seen[0] = True
        stack = [0]
        count = 1
        while stack:
            u = stack.pop()
            for w in self.adj[u]:
                if not seen[w]:
                    seen[w] = True
                    count += 1
                    stack.append(w)
        return count == self.n


# ---------------------------------------------------------------- exact pair test
def fails(g, v, bx, by):
    """True if the first greedy step of v fails under a beacon at (bx, by) != P[v].

    MODEL.md rules: P1 filter, P2 (cosine form) with ties, then P3. This is the pair
    test: one witness v against one candidate beacon position.
    """
    vx, vy = g.P[v]
    gx = bx - vx
    gy = by - vy
    bd = 0  # best r.g so far (0 = no candidate yet)
    brr = 1
    tie = False
    for rx, ry, rr in g.nb[v]:
        d = rx * gx + ry * gy
        if d <= 0:
            continue
        if bd == 0:
            bd = d
            brr = rr
            continue
        lhs = d * d * brr
        rhs = bd * bd * rr
        if lhs > rhs:
            bd = d
            brr = rr
            tie = False
        elif lhs == rhs:
            tie = True
    return bd == 0 or tie or bd < brr


def fail_reason(g, v, bx, by):
    """Why the first step of v fails under a beacon at (bx, by): "none" (no descending
    edge: the beacon is in the dead cone of v), "tie", "short" (the steepest edge stops
    at a dead point), or None when the step succeeds."""
    vx, vy = g.P[v]
    gx = bx - vx
    gy = by - vy
    bd = 0
    brr = 1
    tie = False
    for rx, ry, rr in g.nb[v]:
        d = rx * gx + ry * gy
        if d <= 0:
            continue
        if bd == 0:
            bd = d
            brr = rr
            continue
        lhs = d * d * brr
        rhs = bd * bd * rr
        if lhs > rhs:
            bd = d
            brr = rr
            tie = False
        elif lhs == rhs:
            tie = True
    if bd == 0:
        return "none"
    if tie:
        return "tie"
    return "short" if bd < brr else None


# ---------------------------------------------------------------- candidate-side algorithms
def kernel_early_exit(g, order=None, mtf=False):
    """The plain early-exit test for every candidate.

    order: the order in which witnesses are tried (default: by id).
    mtf:   move a witness that just eliminated a candidate to the front of the order.
    Returns (kernel, number of pair tests).
    """
    n = g.n
    P = g.P
    order = list(range(n)) if order is None else list(order)
    tests = 0
    kernel = []
    for b in range(n):
        bx, by = P[b]
        killer = -1
        for idx, v in enumerate(order):
            if v == b:
                continue
            tests += 1
            if fails(g, v, bx, by):
                killer = idx
                break
        if killer < 0:
            kernel.append(b)
        elif mtf and killer > 0:
            order.insert(0, order.pop(killer))
    return kernel, tests


def degree_order(g):
    """Witnesses with few edges first: their dead zones are the largest."""
    return sorted(range(g.n), key=lambda v: (len(g.adj[v]), v))


# ---------------------------------------------------------------- dead zones as polygons (pruning only)
def _clip(poly, a, b, c):
    """Sutherland-Hodgman: keep the part of a convex polygon with a*x + b*y <= c."""
    out = []
    m = len(poly)
    for i in range(m):
        x0, y0 = poly[i]
        x1, y1 = poly[(i + 1) % m]
        s0 = a * x0 + b * y0 - c
        s1 = a * x1 + b * y1 - c
        if s0 <= 0:
            out.append((x0, y0))
            if s1 > 0:
                t = s0 / (s0 - s1)
                out.append((x0 + t * (x1 - x0), y0 + t * (y1 - y0)))
        elif s1 <= 0:
            t = s0 / (s0 - s1)
            out.append((x0 + t * (x1 - x0), y0 + t * (y1 - y0)))
    return out


def _hull(points):
    pts = sorted(set(points))
    if len(pts) <= 2:
        return pts

    def cross(o, a, b):
        return (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])
    lower = []
    for p in pts:
        while len(lower) >= 2 and cross(lower[-2], lower[-1], p) <= 0:
            lower.pop()
        lower.append(p)
    upper = []
    for p in reversed(pts):
        while len(upper) >= 2 and cross(upper[-2], upper[-1], p) <= 0:
            upper.pop()
        upper.append(p)
    return lower[:-1] + upper[:-1]


def _piece(poly, tol):
    """Polygon -> (xmin, ymin, xmax, ymax, half-planes, is_segment) for box tests."""
    xs = [p[0] for p in poly]
    ys = [p[1] for p in poly]
    cx = sum(xs) / len(xs)
    cy = sum(ys) / len(ys)
    hps = []
    m = len(poly)
    seg = m == 2
    for i in range(m if not seg else 1):
        x0, y0 = poly[i]
        x1, y1 = poly[(i + 1) % m]
        a, b = y1 - y0, x0 - x1
        norm = math.hypot(a, b)
        if norm == 0:
            continue
        a /= norm
        b /= norm
        c = a * x0 + b * y0
        if not seg and a * cx + b * cy > c:
            a, b, c = -a, -b, -c
        hps.append((a, b, c))
    return (min(xs) - tol, min(ys) - tol, max(xs) + tol, max(ys) + tol, hps, seg)


def dead_pieces(g, v, box, tol=1e-3, merge=True):
    """Convex polygons whose union contains every position x != P[v] inside `box` for
    which fails(g, v, x) is true. Float geometry with an outward margin `tol`: the
    union may be larger than the dead zone, never smaller. Used to prune only.

    Returns a list of polygons (lists of (x, y)); a 2-point polygon is a tie ray.
    """
    bx0, by0, bx1, by1 = box
    boxpoly = [(bx0, by0), (bx1, by0), (bx1, by1), (bx0, by1)]
    vx, vy = g.P[v]
    nb = g.nb[v]
    k = len(nb)
    if k == 0:
        return [boxpoly]
    ang = sorted((math.atan2(ry, rx), rx, ry, rr) for rx, ry, rr in nb)
    out = []
    for i in range(k):
        a0, rx0, ry0, rr0 = ang[i]
        a1, rx1, ry1, rr1 = ang[(i + 1) % k]
        gam = a1 - a0
        if gam <= 0:
            gam += 2 * math.pi  # k == 1 gives a full turn
        phi = a0 + gam / 2
        ux, uy = math.cos(phi), math.sin(phi)  # bisector of the sector
        l0 = math.sqrt(rr0)
        l1 = math.sqrt(rr1)
        # Near r0: left of ray r0, right of the bisector, short of the perpendicular at w0.
        n0x, n0y = ry0 / l0, -rx0 / l0          # left of r0:  n0.(p - v) <= 0
        p_plus = _clip(boxpoly, n0x, n0y, n0x * vx + n0y * vy + tol)
        if p_plus:
            p_plus = _clip(p_plus, -uy, ux, -uy * vx + ux * vy + tol)   # right of bisector
        if p_plus:
            d0x, d0y = rx0 / l0, ry0 / l0
            p_plus = _clip(p_plus, d0x, d0y, d0x * (vx + rx0) + d0y * (vy + ry0) + tol)
        # Near r1: right of ray r1, left of the bisector, short of the perpendicular at w1.
        n1x, n1y = -ry1 / l1, rx1 / l1          # right of r1: n1.(p - v) <= 0
        p_minus = _clip(boxpoly, n1x, n1y, n1x * vx + n1y * vy + tol)
        if p_minus:
            p_minus = _clip(p_minus, uy, -ux, uy * vx - ux * vy + tol)  # left of bisector
        if p_minus:
            d1x, d1y = rx1 / l1, ry1 / l1
            p_minus = _clip(p_minus, d1x, d1y, d1x * (vx + rx1) + d1y * (vy + ry1) + tol)
        closed = gam < math.pi - 1e-9
        if merge and closed and len(p_plus) >= 3 and len(p_minus) >= 3:
            out.append(_hull(p_plus + p_minus))
        else:
            if len(p_plus) >= 3:
                out.append(p_plus)
            if len(p_minus) >= 3:
                out.append(p_minus)
        # Tie ray of a closed sector: only a rational bisector can contain an integer point.
        if closed:
            s = isqrt(rr0 * rr1)
            if s * s == rr0 * rr1:
                dx = s * rx0 + rr0 * rx1
                dy = s * ry0 + rr0 * ry1
                t = math.inf
                if dx > 0:
                    t = min(t, (bx1 - vx) / dx)
                elif dx < 0:
                    t = min(t, (bx0 - vx) / dx)
                if dy > 0:
                    t = min(t, (by1 - vy) / dy)
                elif dy < 0:
                    t = min(t, (by0 - vy) / dy)
                if t > 0 and t != math.inf:
                    out.append([(float(vx), float(vy)), (vx + dx * t, vy + dy * t)])
    return out


# ---------------------------------------------------------------- k-d tree over the candidates
class KDTree:
    def __init__(self, P, leaf_size=8):
        self.P = P
        self.x0, self.y0, self.x1, self.y1 = [], [], [], []
        self.left, self.right, self.parent, self.pts, self.alive = [], [], [], [], []
        self.leaf_of = [0] * len(P)
        self.alive_pt = [True] * len(P)
        self.leaf_size = leaf_size
        self.root = self._build(list(range(len(P))), -1, 0) if P else -1

    def _build(self, idx, parent, depth):
        node = len(self.x0)
        xs = [self.P[i][0] for i in idx]
        ys = [self.P[i][1] for i in idx]
        self.x0.append(min(xs))
        self.y0.append(min(ys))
        self.x1.append(max(xs))
        self.y1.append(max(ys))
        self.left.append(-1)
        self.right.append(-1)
        self.parent.append(parent)
        self.pts.append(None)
        self.alive.append(len(idx))
        if len(idx) <= self.leaf_size:
            self.pts[node] = idx
            for i in idx:
                self.leaf_of[i] = node
            return node
        axis = 0 if (self.x1[node] - self.x0[node]) >= (self.y1[node] - self.y0[node]) else 1
        idx.sort(key=lambda i: self.P[i][axis])
        mid = len(idx) // 2
        self.left[node] = self._build(idx[:mid], node, depth + 1)
        self.right[node] = self._build(idx[mid:], node, depth + 1)
        return node

    def kill(self, i):
        self.alive_pt[i] = False
        node = self.leaf_of[i]
        while node >= 0:
            self.alive[node] -= 1
            node = self.parent[node]


def kernel_spatial(g, order=None, leaf_size=8, tol=1e-3, stats=None):
    """Witness-side elimination with a k-d tree over the candidates.

    Every witness v reports the alive candidates inside its dead zone and they are
    eliminated. Pruning uses float polygons that contain the dead zone; every
    elimination is decided by the exact pair test `fails`.
    Returns (kernel, pair tests, tree work), where tree work counts the tree nodes
    visited plus the cheap point-in-polygon checks made in the leaves.
    """
    n = g.n
    if n == 0:
        return [], 0, 0
    if n == 1:
        return [0], 0, 0
    if not g.is_connected():
        return [], 0, 0
    stamp = [-1] * n  # stamp[i] == v: candidate i already had its pair test against v
    P = g.P
    tree = KDTree(P, leaf_size)
    xs = [p[0] for p in P]
    ys = [p[1] for p in P]
    box = (min(xs) - 1.0, min(ys) - 1.0, max(xs) + 1.0, max(ys) + 1.0)
    order = degree_order(g) if order is None else order
    tests = 0
    visits = 0
    X0, Y0, X1, Y1 = tree.x0, tree.y0, tree.x1, tree.y1
    L, R, PTS, ALIVE, ALIVE_PT = tree.left, tree.right, tree.pts, tree.alive, tree.alive_pt
    root = tree.root
    for v in order:
        if ALIVE[root] == 0:
            break  # nobody left to eliminate
        if ALIVE[root] == 1 and ALIVE_PT[v]:
            continue  # the only candidate left is v itself, which v cannot eliminate
        for poly in dead_pieces(g, v, box, tol):
            pxmin, pymin, pxmax, pymax, hps, seg = _piece(poly, tol)
            stack = [root]
            while stack:
                node = stack.pop()
                if ALIVE[node] == 0:
                    continue
                visits += 1
                bx0, by0, bx1, by1 = X0[node], Y0[node], X1[node], Y1[node]
                if bx1 < pxmin or bx0 > pxmax or by1 < pymin or by0 > pymax:
                    continue
                apart = False
                for a, b, c in hps:
                    lo = a * (bx0 if a > 0 else bx1) + b * (by0 if b > 0 else by1)
                    if lo > c + tol:
                        apart = True
                        break
                    if seg:
                        hi = a * (bx1 if a > 0 else bx0) + b * (by1 if b > 0 else by0)
                        if hi < c - tol:
                            apart = True
                            break
                if apart:
                    continue
                pts = PTS[node]
                if pts is None:
                    stack.append(L[node])
                    stack.append(R[node])
                    continue
                for i in pts:
                    if ALIVE_PT[i] and i != v and stamp[i] != v:
                        x, y = P[i]
                        visits += 1
                        if x < pxmin or x > pxmax or y < pymin or y > pymax:
                            continue
                        inside = True
                        for a, b, c in hps:
                            d = a * x + b * y - c
                            if d > 2 * tol or (seg and d < -2 * tol):
                                inside = False
                                break
                        if inside:
                            stamp[i] = v
                            tests += 1
                            if fails(g, v, x, y):
                                tree.kill(i)
    kernel = [i for i in range(n) if ALIVE_PT[i]]
    if stats is not None:
        stats["tree_nodes"] = len(tree.x0)
    return kernel, tests, visits
