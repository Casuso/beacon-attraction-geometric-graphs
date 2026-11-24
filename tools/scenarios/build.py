"""Generates the benchmark scenario graphs (scenarios/README.md) and checks them against the
catalog.

    python3 tools/scenarios/build.py                  # generate missing graphs, check every one
    python3 tools/scenarios/build.py --only king-grid-90k cycle-100k
    python3 tools/scenarios/build.py --update         # after a deliberate change: rewrite the catalog

Every graph comes from a fixed seed through SplitMix64, so the same command writes the same
bytes on every machine; the catalog's checksums prove it. Plain Python, no packages: the
generator is the only code that has to agree across machines, and it never needs porting,
since every language reads the files it writes.
"""

import argparse
import hashlib
import json
import math
import os
import sys
import time
from fractions import Fraction

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, "..", ".."))
SCENARIOS = os.path.join(ROOT, "scenarios")
GRAPHS = os.path.join(SCENARIOS, "graphs")
CATALOG = os.path.join(SCENARIOS, "catalog.json")
MASK = (1 << 64) - 1


class SplitMix64:
    """A small, portable random number generator (Steele, Lea and Flood, 2014)."""

    def __init__(self, seed):
        self.state = seed & MASK

    def next(self):
        self.state = (self.state + 0x9E3779B97F4A7C15) & MASK
        z = self.state
        z = ((z ^ (z >> 30)) * 0xBF58476D1CE4E5B9) & MASK
        z = ((z ^ (z >> 27)) * 0x94D049BB133111EB) & MASK
        return z ^ (z >> 31)

    def below(self, n):
        """A number in [0, n). The modulo bias is below 2^-40 for the sizes used here."""
        return self.next() % n

    def between(self, lo, hi):
        """A number in [lo, hi]."""
        return lo + self.below(hi - lo + 1)


# ---------------------------------------------------------------- validity (MODEL.md §2, M2)
def blocked(points, at, u, v):
    """Whether a vertex lies strictly inside the segment u-v: the integer points inside it are
    u + t·(v − u)/g for t = 1 … g − 1, where g is the gcd of the coordinate differences."""
    pu, pv = points[u], points[v]
    diff = [b - a for a, b in zip(pu, pv)]
    g = 0
    for c in diff:
        g = math.gcd(g, abs(c))
    for t in range(1, g):
        if tuple(a + t * c // g for a, c in zip(pu, diff)) in at:
            return True
    return False


def keep_valid(points, edges):
    at = set(points)
    return [(u, v) for (u, v) in edges if not blocked(points, at, u, v)]


# ---------------------------------------------------------------- exact radius
PI = Fraction(314159265358979323846264338328, 10 ** 29)   # π to 30 digits


def radius_squared(n, dimension, degree, extent):
    """The squared radius r² that gives n random points of [0, extent]^d about the average
    degree: n·V·r^d / extent^d = degree, with V the volume of the unit ball. Computed exactly,
    with π as a fraction, and rounded down: the largest integer m with m^(d/2) ≤ r^d. No
    floating point decides which points are joined, so every machine builds the same edges."""
    k = dimension // 2
    if dimension % 2 == 0:
        volume = PI ** k / math.factorial(k)
    else:
        volume = 2 * math.factorial(k) * (4 * PI) ** k / math.factorial(dimension)
    rd = Fraction(degree * extent ** dimension) / (n * volume)      # r^d
    lo, hi = 0, dimension * extent ** 2 + 1                          # m^d · den² ≤ num² holds at lo, not at hi
    while hi - lo > 1:
        mid = (lo + hi) // 2
        if mid ** dimension * rd.denominator ** 2 <= rd.numerator ** 2:
            lo = mid
        else:
            hi = mid
    return lo


# ---------------------------------------------------------------- families
def king_grid(side, seed):
    """A side × side king's grid (each point joined to its 8 neighbors), spaced 10 apart,
    each point moved by up to 3 per axis. Beacon: the center."""
    rng = SplitMix64(seed)
    points = [((i % side) * 10 + rng.between(-3, 3), (i // side) * 10 + rng.between(-3, 3)) for i in range(side * side)]
    edges = []
    for i in range(side * side):
        x, y = i % side, i // side
        for dx, dy in ((1, 0), (-1, 1), (0, 1), (1, 1)):
            nx, ny = x + dx, y + dy
            if 0 <= nx < side and ny < side:
                edges.append((i, ny * side + nx))
    return points, keep_valid(points, edges), (side // 2) * side + side // 2


def grid_3d(side):
    """A side³ grid spaced 10 apart, each point joined to its 26 neighbors (no point lies inside
    an edge). Its vertices have more than 12 neighbors, so a frozen copy uses the cone k-d
    tree. Beacon: the center."""
    points = [(i % side * 10, i // side % side * 10, i // (side * side) * 10) for i in range(side ** 3)]
    edges = []
    for i in range(side ** 3):
        x, y, z = i % side, i // side % side, i // (side * side)
        for dz in (-1, 0, 1):
            for dy in (-1, 0, 1):
                for dx in (-1, 0, 1):
                    nx, ny, nz = x + dx, y + dy, z + dz
                    j = nz * side * side + ny * side + nx
                    if 0 <= nx < side and 0 <= ny < side and 0 <= nz < side and j > i:
                        edges.append((i, j))
    m = side // 2
    return points, edges, m * side * side + m * side + m


def random_geometric(n, dimension, degree, seed, extent=1_000_000):
    """n distinct random points of [0, extent]^d, each joined to every point within the radius
    that gives the average degree. Beacon: the point nearest the center."""
    rng = SplitMix64(seed)
    points, seen = [], set()
    while len(points) < n:
        p = tuple(rng.between(0, extent) for _ in range(dimension))
        if p not in seen:
            seen.add(p)
            points.append(p)
    r2 = radius_squared(n, dimension, degree, extent)
    side = math.isqrt(r2) + 1
    buckets = {}
    for i, p in enumerate(points):
        buckets.setdefault(tuple(c // side for c in p), []).append(i)
    offsets = [()]
    for _ in range(dimension):
        offsets = [o + (k,) for o in offsets for k in (-1, 0, 1)]
    edges = []
    for i, p in enumerate(points):
        cell = tuple(c // side for c in p)
        for o in offsets:
            for j in buckets.get(tuple(c + k for c, k in zip(cell, o)), ()):
                if j > i and sum((a - b) ** 2 for a, b in zip(p, points[j])) <= r2:
                    edges.append((i, j))
    edges.sort()
    half = extent // 2
    beacon = min(range(n), key=lambda i: (sum(abs(c - half) for c in points[i]), i))
    return points, keep_valid(points, edges), beacon


def cycle(n, radius=1_000_000):
    """n points on a circle of the given radius, joined in order: one long, narrow attracted
    tree. The points come from the circle's rational parametrization, t = k/q, rounded with
    integer arithmetic (no floating point, so every machine gets the same points); they cover
    about 300° of the circle, and the cycle closes across the rest. Beacon: vertex 0."""
    q = n // 8
    points = []
    for k in range(-(n // 2), n - n // 2):
        den = q * q + k * k
        points.append((round_div(radius * (q * q - k * k), den), round_div(radius * 2 * k * q, den)))
    edges = [(i, (i + 1) % n) for i in range(n)]
    return points, keep_valid(points, edges), n // 2


def round_div(a, b):
    """a / b rounded to the nearest integer, halves away from zero (b > 0)."""
    return (2 * a + b) // (2 * b) if a >= 0 else -((-2 * a + b) // (2 * b))


def line(n):
    """n points on the x axis, joined in order: every vertex is in the kernel, the kernel's
    worst case. Beacon: the middle vertex."""
    return [(i * 10, 0) for i in range(n)], [(i - 1, i) for i in range(1, n)], n // 2


def one_way(edges, seed):
    """Each edge as one arc either way or as both arcs, with equal chances."""
    rng = SplitMix64(seed)
    arcs = []
    for (u, v) in edges:
        side = rng.below(3)
        arcs += [(u, v), (v, u)] if side == 0 else [(u, v)] if side == 1 else [(v, u)]
    return arcs


# ---------------------------------------------------------------- the catalog
# name: (description, generator, directed seed or None). The directed scenarios are their
# undirected graph with each edge one arc either way or both arcs.
SCENARIOS_DEFS = [
    # about 2,000 vertices: for kernels, whose cost grows with V²
    ("line-2k", "2,000 points on a line, joined in order: every vertex is in the kernel.", lambda: line(2_000), None),
    ("king-grid-2k", "A 45 × 45 jittered king's grid.", lambda: king_grid(45, seed=11), None),
    ("random-geometric-2d-2k", "2,000 random points in 2D, average degree 10.", lambda: random_geometric(2_000, 2, 10, seed=12), None),
    ("directed-random-geometric-2d-2k", "The 2,000-point random geometric graph, each edge one-way or two-way.",
     lambda: random_geometric(2_000, 2, 10, seed=12), 13),
    # about 100,000 vertices: the query benchmarks
    ("king-grid-90k", "A 300 × 300 jittered king's grid.", lambda: king_grid(300, seed=21), None),
    ("grid-3d-64k", "A 40³ grid, each point joined to its 26 neighbors.", lambda: grid_3d(40), None),
    ("random-geometric-2d-100k", "100,000 random points in 2D, average degree 10.", lambda: random_geometric(100_000, 2, 10, seed=22), None),
    ("random-geometric-2d-sparse-100k", "100,000 random points in 2D, average degree 3: many small trees.",
     lambda: random_geometric(100_000, 2, 3, seed=23), None),
    ("random-geometric-3d-50k", "50,000 random points in 3D, average degree 16: the cone k-d tree on irregular directions.",
     lambda: random_geometric(50_000, 3, 16, seed=24), None),
    ("cycle-100k", "100,000 points on a circle, joined in order: one long, narrow tree.", lambda: cycle(100_000), None),
    ("directed-king-grid-90k", "The 300 × 300 king's grid, each edge one-way or two-way.", lambda: king_grid(300, seed=21), 25),
    ("directed-random-geometric-2d-100k", "The 100,000-point random geometric graph, each edge one-way or two-way.",
     lambda: random_geometric(100_000, 2, 10, seed=22), 26),
    # about a million vertices: the numbers for users
    ("king-grid-1m", "A 1,000 × 1,000 jittered king's grid.", lambda: king_grid(1_000, seed=31), None),
    ("random-geometric-2d-1m", "1,000,000 random points in 2D, average degree 10.", lambda: random_geometric(1_000_000, 2, 10, seed=32), None),
    ("grid-3d-216k", "A 60³ grid, each point joined to its 26 neighbors.", lambda: grid_3d(60), None),
    ("directed-random-geometric-2d-1m", "The 1,000,000-point random geometric graph, each edge one-way or two-way.",
     lambda: random_geometric(1_000_000, 2, 10, seed=32), 33),
]


def scenario_json(name, description, points, links, directed, beacon):
    """The scenario file: the graph in the conformance format (conformance/README.md,
    "Graphs") and its beacons: the central one first, then 7 random vertices."""
    rng = SplitMix64(sum(map(ord, name)))
    beacons = [beacon]
    while len(beacons) < 8:
        b = rng.below(len(points))
        if b not in beacons:
            beacons.append(b)
    key = "arcs" if directed else "edges"
    graph = {"decimals": 0, "vertices": [[str(c) for c in p] for p in points], key: [list(l) for l in links]}
    return json.dumps({"name": name, "description": description, "graph": graph, "beacons": beacons},
                      separators=(",", ":"), ensure_ascii=False)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--only", nargs="*", help="scenario names (default: all)")
    parser.add_argument("--update", action="store_true", help="rewrite the catalog's checksums")
    args = parser.parse_args()

    catalog = {}
    if os.path.exists(CATALOG):
        catalog = {s["name"]: s for s in json.load(open(CATALOG, encoding="utf-8"))["scenarios"]}
    os.makedirs(GRAPHS, exist_ok=True)
    entries, failures = [], []
    for name, description, generate, directed_seed in SCENARIOS_DEFS:
        path = os.path.join(GRAPHS, name + ".json")
        if args.only and name not in args.only:
            if name in catalog:
                entries.append(catalog[name])
            continue
        start = time.time()
        if os.path.exists(path) and name in catalog and not args.update:
            data = open(path, "rb").read()
            made = "kept"
        else:
            points, edges, beacon = generate()
            links = edges if directed_seed is None else one_way(edges, directed_seed)
            data = scenario_json(name, description, points, links, directed_seed is not None, beacon).encode("utf-8")
            with open(path, "wb") as f:
                f.write(data)
            made = "generated"
        doc = json.loads(data)
        graph = doc["graph"]
        entry = {
            "name": name,
            "description": description,
            "dimension": len(graph["vertices"][0]),
            "directed": "arcs" in graph,
            "vertices": len(graph["vertices"]),
            "links": len(graph.get("arcs", graph.get("edges"))),
            "beacons": doc["beacons"],
            "bytes": len(data),
            "sha256": hashlib.sha256(data).hexdigest(),
        }
        if name in catalog and not args.update and catalog[name]["sha256"] != entry["sha256"]:
            failures.append(name)
        entries.append(entry)
        print(f"{name}: {made}, {entry['vertices']:,} vertices, {entry['links']:,} links, "
              f"{entry['bytes'] / 1e6:.1f} MB, {time.time() - start:.1f} s", flush=True)

    if failures:
        sys.exit(f"Checksum mismatch, the generated graphs differ from the catalog: {', '.join(failures)}. "
                 "If the change is deliberate, run with --update.")
    if args.update or not os.path.exists(CATALOG) or len(entries) != len(catalog):
        with open(CATALOG, "w", encoding="utf-8") as f:
            json.dump({"description": "Benchmark scenario graphs (scenarios/README.md). "
                                      "Generated by tools/scenarios/build.py into scenarios/graphs/.",
                       "scenarios": entries}, f, indent=2, ensure_ascii=False)
            f.write("\n")


if __name__ == "__main__":
    main()
