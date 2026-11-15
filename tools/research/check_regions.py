"""Checks for docs/research/vertex-kernel.md, sections 2 to 4.

Run from the repository root:  python3 tools/research/check_regions.py

Three independent ways to decide "the first greedy step of v fails under a beacon at x":
  A. the reference implementation of MODEL.md (tools/conformance/ref.py, exact fractions);
  B. kernel_lab.fails: linear scan with integers (P1, P2 cosine form, P3);
  C. fails_region below: 2D geometry. Locate x in the sector between two circularly
     consecutive neighbors, compare with their bisector, then test the half-plane
     beyond the chosen neighbor. This is the "dead zone" description of the note.
The script checks that A, B and C agree, that the kernel equals the set of vertices
that lie in no other vertex's dead zone, and the small examples quoted in the note.
"""
import os
import random
import sys
from functools import cmp_to_key

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, "..", "conformance"))
from ref import Graph as RefGraph, p3  # noqa: E402
from kernel_lab import Graph2, fails, kernel_early_exit, kernel_spatial, degree_order  # noqa: E402


# ---------- C: the region form (2D) ----------
def _half(r):
    return 0 if (r[1] > 0 or (r[1] == 0 and r[0] > 0)) else 1


def _cmp_angle(a, b):
    ha, hb = _half(a), _half(b)
    if ha != hb:
        return ha - hb
    c = a[0] * b[1] - a[1] * b[0]
    return -1 if c > 0 else (1 if c < 0 else 0)


def _cmp_cos(a, A, b, B):
    """Compare a/sqrt(A) with b/sqrt(B) exactly (A, B > 0). Returns -1, 0 or 1."""
    if a >= 0 and b < 0:
        return 1
    if a < 0 and b >= 0:
        return -1
    lhs, rhs = a * a * B, b * b * A
    if a >= 0:
        return (lhs > rhs) - (lhs < rhs)
    return (lhs < rhs) - (lhs > rhs)


def fails_region(g, v, x):
    vx, vy = g.P[v]
    gx, gy = x[0] - vx, x[1] - vy
    rs = sorted(((rx, ry) for rx, ry, _ in g.nb[v]), key=cmp_to_key(_cmp_angle))
    k = len(rs)
    if k == 0:
        return True

    def short_of(r):  # x is short of the perpendicular through the neighbor v + r
        return (gx - r[0]) * r[0] + (gy - r[1]) * r[1] < 0
    if k == 1:
        return short_of(rs[0])
    # The sector [r_i, r_{i+1}) that contains the direction g (counterclockwise).
    for i in range(k):
        r0, r1 = rs[i], rs[(i + 1) % k]
        c0 = r0[0] * gy - r0[1] * gx          # cross(r0, g)
        if c0 == 0 and r0[0] * gx + r0[1] * gy > 0:
            return short_of(r0)               # g points exactly along the edge to v + r0
        c1 = r1[0] * gy - r1[1] * gx          # cross(r1, g)
        c01 = r0[0] * r1[1] - r0[1] * r1[0]   # cross(r0, r1)
        if c01 > 0:                           # sector narrower than 180 degrees
            inside = c0 > 0 and c1 < 0
        elif c01 < 0:                         # wider than 180 degrees
            inside = c0 > 0 or c1 < 0
        else:                                 # exactly 180 degrees (r1 = -t r0)
            inside = c0 > 0
        if inside:
            cmp = _cmp_cos(r0[0] * gx + r0[1] * gy, r0[0] ** 2 + r0[1] ** 2,
                           r1[0] * gx + r1[1] * gy, r1[0] ** 2 + r1[1] ** 2)
            if cmp == 0:
                return True                   # on the bisector: tie, or no descent
            return short_of(r0 if cmp > 0 else r1)
    raise AssertionError("direction not located")


def fails_ref(G, v, b):
    w, tie = G.greedy(v, b)
    return w is None or tie or p3(G.P[v], G.P[w], G.P[b])[0] < 1


def random_graph(rng, nmax=8, R=4):
    n = rng.randint(1, nmax)
    pts = list({(rng.randint(-R, R), rng.randint(-R, R)) for _ in range(n)})
    n = len(pts)
    pairs = [(i, j) for i in range(n) for j in range(i + 1, n)]
    rng.shuffle(pairs)
    edges = pairs[:rng.randint(0, len(pairs))]
    return pts, edges


def main():
    rng = random.Random(2026)
    graphs = pairs = kernels = kernel_vertices = 0
    for _ in range(6000):
        pts, edges = random_graph(rng, R=rng.choice([2, 3, 5, 9]))
        G = RefGraph({"decimals": 0, "vertices": [[str(a), str(b)] for a, b in pts],
                      "edges": [list(e) for e in edges]})
        if G.violations():
            continue
        g = Graph2(pts, edges)
        n = g.n
        dead = [[False] * n for _ in range(n)]
        for v in range(n):
            for b in range(n):
                if v == b:
                    continue
                a = fails_ref(G, v, b)
                assert a == fails(g, v, *g.P[b]) == fails_region(g, v, g.P[b]), (pts, edges, v, b)
                dead[v][b] = a
                pairs += 1
        k_ref = G.kernel()["vertex_kernel"]            # by definition and by early exit
        k_zones = [b for b in range(n) if not any(dead[v][b] for v in range(n) if v != b)]
        k_spatial = kernel_spatial(g)[0]
        k_mtf = kernel_early_exit(g, degree_order(g), mtf=True)[0]
        assert k_ref == k_zones == k_spatial == k_mtf, (pts, edges, k_ref, k_zones, k_spatial)
        graphs += 1
        kernels += bool(k_ref)
        kernel_vertices += len(k_ref)
    print(f"valid random graphs: {graphs}; (witness, beacon) pairs: {pairs}")
    print(f"  reference == integer scan == region form on every pair")
    print(f"  kernel == vertices in no dead zone == spatial algorithm on every graph "
          f"({kernels} non-empty kernels, {kernel_vertices} kernel vertices)")

    # Dead zones are star-shaped: along a ray from v, the failing positions form an
    # initial segment, or the whole ray.
    rays = 0
    for _ in range(1500):
        pts, edges = random_graph(rng, R=5)
        G = RefGraph({"decimals": 0, "vertices": [[str(a), str(b)] for a, b in pts],
                      "edges": [list(e) for e in edges]})
        if G.violations():
            continue
        g = Graph2(pts, edges)
        for v in range(g.n):
            if not g.adj[v]:
                continue
            for _ in range(4):
                d = (rng.randint(-6, 6), rng.randint(-6, 6))
                if d == (0, 0):
                    continue
                seq = [fails_region(g, v, (g.P[v][0] + t * d[0], g.P[v][1] + t * d[1])) for t in range(1, 40)]
                assert seq == sorted(seq, reverse=True), (pts, edges, v, d)
                rays += 1
    print(f"star-shaped dead zones: {rays} rays checked")

    # ---------- the examples quoted in the note ----------
    def kernel_of(pts, edges):
        G = RefGraph({"decimals": 0, "vertices": [[str(a), str(b)] for a, b in pts],
                      "edges": [list(e) for e in edges]})
        assert not G.violations()
        return G, G.kernel()["vertex_kernel"]

    # Idea 3, corrected: a beacon in a half-plane with no edges can still attract v.
    G, _ = kernel_of([(0, 0), (10, -1), (50, 10)], [(0, 1), (1, 2)])
    assert G.path(0, 2)["end"]["kind"] == "beacon"
    print("example (idea 3): beacon (50,10) attracts v=(0,0) through w=(10,-1):", G.path(0, 2))

    # Idea 1: kernel membership of neighbors is independent.
    examples = {
        "in, out, in  (a, m, c)": ([(0, 0), (0, 10), (10, 1), (30, -10)], [(1, 0), (0, 2), (2, 3)]),
        "out, in, out (a, m, c)": ([(0, 0), (2, 3), (4, 0)], [(0, 1), (1, 2)]),
        "in, in, in": ([(0, 0), (3, 1), (6, 0)], [(0, 1), (1, 2)]),
    }
    for name, (pts, edges) in examples.items():
        _, k = kernel_of(pts, edges)
        print(f"example (idea 1) {name}: vertices {pts}, edges {edges}, kernel {k}")

    # The dead zone used in the figure: v = (0,0) with neighbors (4,0), (0,3), (-3,2).
    star = Graph2([(0, 0), (4, 0), (0, 3), (-3, 2)], [(0, 1), (0, 2), (0, 3)])
    for x, expect in [((5, 5), True), ((3, 2), True), ((4, 2), False), ((2, 3), False), ((1, 2), True),
                      ((-1, -3), True), ((5, -2), False), ((2, -5), True), ((-4, -2), True), ((-5, -1), False),
                      ((-6, 4), False)]:
        got = fails_region(star, 0, x)
        assert got == expect, (x, got)
    print("example (figure): dead-zone membership of the sample points confirmed")

    # King's grid: every vertex is in the kernel.
    for k in range(2, 8):
        pts = [(i, j) for j in range(k) for i in range(k)]
        idx = {p: i for i, p in enumerate(pts)}
        edges = [(idx[(i, j)], idx[(i + dx, j + dy)]) for (i, j) in pts
                 for dx, dy in ((1, 0), (0, 1), (1, 1), (1, -1)) if (i + dx, j + dy) in idx]
        _, kern = kernel_of(pts, edges)
        assert kern == list(range(k * k)), (k, kern)
    print("king's grid k x k, k = 2..7: the kernel is every vertex")


if __name__ == "__main__":
    main()
