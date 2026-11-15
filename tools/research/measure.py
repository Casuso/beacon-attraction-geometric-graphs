"""Measurements for docs/research/vertex-kernel.md, section 7.

Run from the repository root, for example:
    python3 tools/research/measure.py --sizes 500 1000 2000 --families kings delaunay
    python3 tools/research/measure.py --witnesses 1000
    python3 tools/research/measure.py --reasons 1000
    python3 tools/research/measure.py --trees 16000

For every graph it computes the vertex kernel with
  id      the plain early-exit test, witnesses tried by id (the current algorithm);
  degree  the same, witnesses with few edges first;
  mtf     the same, and a witness that eliminates a candidate moves to the front;
  spatial witness-side elimination with a k-d tree (kernel_lab.kernel_spatial);
and checks that all four return the same kernel. The cost unit is the pair test
(one witness against one candidate). For `spatial`, the tree work is also counted:
tree nodes visited plus point-in-polygon checks in the leaves.
Needs NumPy and SciPy (only to generate the graphs).
"""
import argparse
import math
import os
import sys
import time

import numpy as np
from scipy.spatial import Delaunay, cKDTree

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from kernel_lab import Graph2, fails, fail_reason, kernel_early_exit, kernel_spatial, degree_order  # noqa: E402

SPAN = 1 << 20


# ---------------------------------------------------------------- helpers
def distinct_points(n, rng, span=SPAN):
    pts = set()
    while len(pts) < n:
        xs = rng.integers(0, span, size=2 * (n - len(pts)))
        ys = rng.integers(0, span, size=2 * (n - len(pts)))
        for x, y in zip(xs.tolist(), ys.tolist()):
            pts.add((x, y))
            if len(pts) == n:
                break
    pts = list(pts)
    rng.shuffle(pts)  # ids carry no geometric information
    return [tuple(int(c) for c in p) for p in pts]


def drop_blocked_edges(pts, edges):
    """Remove every edge that has another vertex strictly inside it (MODEL.md M2)."""
    n = len(pts)
    if n == 0:
        return edges
    xs = [p[0] for p in pts]
    ys = [p[1] for p in pts]
    cell = max(1, int(math.sqrt(max(1, (max(xs) - min(xs) + 1) * (max(ys) - min(ys) + 1)) / n)))
    grid = {}
    for i, (x, y) in enumerate(pts):
        grid.setdefault((x // cell, y // cell), []).append(i)
    keep = []
    for a, b in edges:
        ax, ay = pts[a]
        bx, by = pts[b]
        rx, ry = bx - ax, by - ay
        rr = rx * rx + ry * ry
        blocked = False
        for cx in range(min(ax, bx) // cell, max(ax, bx) // cell + 1):
            for cy in range(min(ay, by) // cell, max(ay, by) // cell + 1):
                for w in grid.get((cx, cy), ()):
                    if w == a or w == b:
                        continue
                    sx, sy = pts[w][0] - ax, pts[w][1] - ay
                    if rx * sy - ry * sx == 0 and 0 < sx * rx + sy * ry < rr:
                        blocked = True
                        break
                if blocked:
                    break
            if blocked:
                break
        if not blocked:
            keep.append((a, b))
    return keep


def largest_component(pts, edges):
    n = len(pts)
    adj = [[] for _ in range(n)]
    for a, b in edges:
        adj[a].append(b)
        adj[b].append(a)
    comp = [-1] * n
    best = []
    for s in range(n):
        if comp[s] >= 0:
            continue
        comp[s] = s
        stack = [s]
        members = [s]
        while stack:
            u = stack.pop()
            for w in adj[u]:
                if comp[w] < 0:
                    comp[w] = s
                    stack.append(w)
                    members.append(w)
        if len(members) > len(best):
            best = members
    best.sort()
    new = {old: i for i, old in enumerate(best)}
    return [pts[i] for i in best], [(new[a], new[b]) for a, b in edges if a in new and b in new]


def delaunay_edges(pts):
    tri = Delaunay(np.array(pts, dtype=float))
    edges = set()
    for a, b, c in tri.simplices.tolist():
        for u, w in ((a, b), (b, c), (a, c)):
            edges.add((u, w) if u < w else (w, u))
    return sorted(edges)


# ---------------------------------------------------------------- graph families
def fam_kings(n, rng):
    k = max(2, round(math.sqrt(n)))
    pts = [(i, j) for j in range(k) for i in range(k)]
    idx = {p: i for i, p in enumerate(pts)}
    edges = [(idx[(i, j)], idx[(i + dx, j + dy)]) for (i, j) in pts
             for dx, dy in ((1, 0), (0, 1), (1, 1), (1, -1)) if (i + dx, j + dy) in idx]
    return pts, edges


def fam_kings_jitter(n, rng, step=1024, jitter=128):
    k = max(2, round(math.sqrt(n)))
    pts = []
    for j in range(k):
        for i in range(k):
            pts.append((i * step + int(rng.integers(-jitter, jitter + 1)),
                        j * step + int(rng.integers(-jitter, jitter + 1))))
    idx = {(i, j): j * k + i for j in range(k) for i in range(k)}
    edges = [(idx[(i, j)], idx[(i + dx, j + dy)]) for (i, j) in idx
             for dx, dy in ((1, 0), (0, 1), (1, 1), (1, -1)) if (i + dx, j + dy) in idx]
    return pts, edges


def fam_delaunay(n, rng):
    pts = distinct_points(n, rng)
    return pts, delaunay_edges(pts)


def fam_gabriel(n, rng):
    pts = distinct_points(n, rng)
    tree = cKDTree(np.array(pts, dtype=float))
    edges = []
    for a, b in delaunay_edges(pts):
        ax, ay = pts[a]
        bx, by = pts[b]
        d2 = (ax - bx) ** 2 + (ay - by) ** 2
        near = tree.query_ball_point([(ax + bx) / 2, (ay + by) / 2], math.sqrt(d2) / 2 * (1 + 1e-9) + 1)
        if not any(c != a and c != b and (2 * pts[c][0] - ax - bx) ** 2 + (2 * pts[c][1] - ay - by) ** 2 < d2
                   for c in near):
            edges.append((a, b))
    return pts, edges


def fam_emst(n, rng):
    pts = distinct_points(n, rng)
    cand = sorted(delaunay_edges(pts),
                  key=lambda e: (pts[e[0]][0] - pts[e[1]][0]) ** 2 + (pts[e[0]][1] - pts[e[1]][1]) ** 2)
    parent = list(range(len(pts)))

    def find(x):
        while parent[x] != x:
            parent[x] = parent[parent[x]]
            x = parent[x]
        return x
    edges = []
    for a, b in cand:
        ra, rb = find(a), find(b)
        if ra != rb:
            parent[ra] = rb
            edges.append((a, b))
    return pts, edges


def fam_rgg(deg):
    def gen(n, rng):
        pts = distinct_points(int(n * 1.02) + 4, rng)
        r = SPAN * math.sqrt(deg / (math.pi * len(pts)))
        pairs = cKDTree(np.array(pts, dtype=float)).query_pairs(r)
        return pts, sorted(pairs)
    return gen


def fam_circle(n, rng):
    """Lattice points on a circle, one from each antipodal pair, joined as a cycle."""
    primes = [(1, 2), (2, 3), (1, 4), (2, 5), (1, 6), (4, 5)]  # 5, 13, 17, 29, 37, 41
    k = 4 if n <= 200 else 5 if n <= 700 else 6

    def mul(z, w):
        return (z[0] * w[0] - z[1] * w[1], z[0] * w[1] + z[1] * w[0])
    zs = [(1, 0)]
    for a, b in primes[:k]:
        nxt = []
        for z in zs:
            for e in range(3):  # pi^e * conj(pi)^(2-e)
                w = z
                for _ in range(e):
                    w = mul(w, (a, b))
                for _ in range(2 - e):
                    w = mul(w, (a, -b))
                nxt.append(w)
        zs = nxt
    allpts = set()
    for z in zs:
        for u in ((1, 0), (0, 1), (-1, 0), (0, -1)):
            allpts.add(mul(z, u))
    half = [p for p in allpts if p[1] > 0 or (p[1] == 0 and p[0] > 0)]
    pts = [p if rng.integers(0, 2) else (-p[0], -p[1]) for p in sorted(half)]
    pts.sort(key=lambda p: math.atan2(p[1], p[0]))
    m = len(pts)
    return pts, [(i, (i + 1) % m) for i in range(m)]


FAMILIES = {
    "kings": fam_kings,
    "kings-jitter": fam_kings_jitter,
    "delaunay": fam_delaunay,
    "gabriel": fam_gabriel,
    "emst": fam_emst,
    "rgg-6": fam_rgg(6),
    "rgg-14": fam_rgg(14),
    "circle": fam_circle,
}


def build(name, n, seed):
    rng = np.random.default_rng(seed)
    pts, edges = FAMILIES[name](n, rng)
    edges = drop_blocked_edges(pts, edges)
    pts, edges = largest_component(pts, edges)
    return Graph2(pts, edges)


# ---------------------------------------------------------------- measurements
def measure(name, n, seed, slow_limit):
    g = build(name, n, seed)
    V, E = g.n, len(g.edges)
    row = {"family": name, "V": V, "E": E}
    t = time.perf_counter()
    k_sp, tests, visits = kernel_spatial(g)
    row["spatial_s"] = time.perf_counter() - t
    row["spatial_tests"], row["spatial_visits"] = tests, visits
    row["K"] = len(k_sp)
    row["oracle"] = (V - len(k_sp)) + len(k_sp) * (V - 1)
    if row["oracle"] <= slow_limit:
        t = time.perf_counter()
        k_id, row["id"] = kernel_early_exit(g)
        row["id_s"] = time.perf_counter() - t
        k_deg, row["degree"] = kernel_early_exit(g, degree_order(g))
        k_mtf, row["mtf"] = kernel_early_exit(g, degree_order(g), mtf=True)
        assert k_id == k_deg == k_mtf == k_sp, (name, V, len(k_id), len(k_sp))
    return row


def fmt(x):
    return "–" if x is None else f"{x:,}" if isinstance(x, int) else f"{x:.2f}"


def witness_statistics(name, n, seed):
    """All (witness, candidate) pairs: how many witnesses fail each candidate, and how
    few witnesses are enough to eliminate the candidates outside the kernel."""
    g = build(name, n, seed)
    V = g.n
    killed_by = [[] for _ in range(V)]   # witness -> candidates it eliminates
    f = [0] * V                          # candidate -> number of failing witnesses
    for v in range(V):
        for b in range(V):
            if b != v and fails(g, v, *g.P[b]):
                killed_by[v].append(b)
                f[b] += 1
    outside = [b for b in range(V) if f[b] > 0]
    fs = sorted(f[b] for b in outside)
    # Greedy cover: repeatedly take the witness that eliminates most remaining candidates.
    remaining = set(outside)
    sets = [set(k) for k in killed_by]
    need = {0.5: None, 0.9: None, 0.99: None, 1.0: None}
    used = 0
    total = len(outside)
    while remaining:
        v = max(range(V), key=lambda i: len(sets[i] & remaining))
        remaining -= sets[v]
        used += 1
        done = 1 - len(remaining) / total
        for q in need:
            if need[q] is None and done >= q:
                need[q] = used
    return {"family": name, "V": V, "E": len(g.edges), "K": V - total,
            "median_f": fs[len(fs) // 2] if fs else 0, "min_f": fs[0] if fs else 0,
            "f_eq_1": sum(1 for x in fs if x == 1),
            "cover50": need[0.5], "cover90": need[0.9], "cover99": need[0.99], "cover100": need[1.0]}


def reason_statistics(name, n, seed):
    """All (witness, candidate) pairs, by the reason the witness fails."""
    g = build(name, n, seed)
    V = g.n
    counts = {"none": 0, "short": 0, "tie": 0}
    outside = [False] * V
    in_cone = [False] * V
    for v in range(V):
        for b in range(V):
            if b == v:
                continue
            r = fail_reason(g, v, *g.P[b])
            if r:
                counts[r] += 1
                outside[b] = True
                if r == "none":
                    in_cone[b] = True
    return {"family": name, "V": V, "pairs": sum(counts.values()), **counts,
            "outside": sum(outside), "by_cone": sum(in_cone)}


def greedy_next(g, v, bx, by):
    """The neighbor that v reaches with its first step under a beacon at (bx, by), or -1."""
    vx, vy = g.P[v]
    gx = bx - vx
    gy = by - vy
    bd = 0
    brr = 1
    bw = -1
    tie = False
    adj = g.adj[v]
    for j, (rx, ry, rr) in enumerate(g.nb[v]):
        d = rx * gx + ry * gy
        if d <= 0:
            continue
        if bd == 0:
            bd, brr, bw = d, rr, adj[j]
            continue
        lhs = d * d * brr
        rhs = bd * bd * rr
        if lhs > rhs:
            bd, brr, bw, tie = d, rr, adj[j], False
        elif lhs == rhs:
            tie = True
    if bd == 0 or tie or bd < brr:
        return -1
    return bw


def tree_profile(g, b):
    """Reverse search for the attracted tree of b, level by level.
    Returns (tree size, greedy steps computed, [(level width, greedy steps computed in it)])."""
    bx, by = g.P[b]
    nxt = {}
    in_tree = {b}
    frontier = [b]
    levels = []
    while frontier:
        steps = 0
        nf = []
        for w in frontier:
            for u in g.adj[w]:
                if u in in_tree:
                    continue
                if u not in nxt:
                    nxt[u] = greedy_next(g, u, bx, by)
                    steps += 1
                if nxt[u] == w:
                    in_tree.add(u)
                    nf.append(u)
        levels.append((len(frontier), steps))
        frontier = nf
    return len(in_tree), len(nxt), levels


def tree_statistics(name, n, seed, cores=8, wide=256, overhead=100, sample=200, queue=64):
    """Cost model for a parallel AttractedTree. The unit is one greedy step.
    seq:    the sequential reverse search;
    all:    every greedy step of the graph in parallel, then collect the tree;
    levels: reverse search, a level of at least `wide` vertices runs in parallel
            (cost steps / cores + overhead), a narrower one sequentially;
    net:    `levels`, but once V / cores units are spent, compute every remaining greedy
            step in parallel;
    split:  sequential until a level holds at least `queue` vertices, then the queued
            subtrees are explored in parallel (cost rest / cores, plus the overhead for
            every `cores * 2000` steps);
    split_net: `split`, and when the queue never gets that long, the `net` rule;
    split_flag: `split` with a second trigger: the parallel exploration also starts once
            V / cores units are spent and the queue holds at least two vertices. A level
            of width w then costs steps / min(cores, w)."""
    g = build(name, n, seed)
    V = g.n
    rng = np.random.default_rng(seed + 1)
    beacons = rng.choice(V, size=min(sample, V), replace=False).tolist()
    sizes, t_seq, t_all, t_lvl, t_net = [], 0.0, 0.0, 0.0, 0.0
    t_split = t_split_net = t_split_flag = 0.0
    medium = 0
    depth, width, all_slower = [], [], 0
    for b in beacons:
        T, N, levels = tree_profile(g, b)
        sizes.append(T / V)
        depth.append(len(levels))
        width.append(max(w for w, _ in levels))
        seq = sum(s for _, s in levels)
        t_seq += seq
        t_all += V / cores
        all_slower += V / cores > seq
        lvl = 0.0
        net = None
        done = 0
        for w, s in levels:
            if net is None and lvl >= V / cores:
                net = lvl + (V - done) / cores
            lvl += s / cores + overhead if w >= wide else s
            done += s
        t_lvl += lvl
        t_net += lvl if net is None else min(net, 10 ** 18)
        medium += V / 64 <= T < V / 2
        first = next((i for i, (w, _) in enumerate(levels) if w >= queue), None)
        if first is None:
            t_split += seq
            t_split_net += seq if seq <= V / cores else V / cores + (V - V / cores) / cores
            spent = 0.0
            started = False
            for w, st in levels:
                if not started and spent >= V / cores and w >= 2:
                    started = True
                    spent += overhead
                spent += st / min(cores, w) if started else st
            t_split_flag += spent
        else:
            prefix = sum(s for _, s in levels[:first])
            rest = seq - prefix
            cost = prefix + rest / cores + overhead * (1 + rest / (cores * 2000))
            t_split += cost
            t_split_net += cost
            t_split_flag += cost
    sizes.sort()
    med = lambda xs: sorted(xs)[len(xs) // 2]
    return {"family": name, "V": V, "median_size": med(sizes), "small": sum(x < 1 / cores for x in sizes) / len(sizes),
            "full": sum(x == 1 for x in sizes) / len(sizes), "depth": med(depth), "width": med(width),
            "all": t_seq / t_all, "levels": t_seq / t_lvl, "net": t_seq / t_net, "all_slower": all_slower / len(beacons),
            "split": t_seq / t_split, "split_net": t_seq / t_split_net, "split_flag": t_seq / t_split_flag,
            "medium": medium / len(beacons)}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--sizes", type=int, nargs="*", default=[500, 1000, 2000])
    ap.add_argument("--families", nargs="*", default=list(FAMILIES))
    ap.add_argument("--seed", type=int, default=7)
    ap.add_argument("--slow-limit", type=int, default=20_000_000,
                    help="skip the candidate-side algorithms when they need more pair tests than this")
    ap.add_argument("--witnesses", type=int, default=0, help="print witness statistics at this size instead")
    ap.add_argument("--reasons", type=int, default=0, help="print failure reasons at this size instead")
    ap.add_argument("--trees", type=int, default=0, help="print the parallel attracted-tree cost model at this size instead")
    args = ap.parse_args()
    if args.trees:
        print("| Family | V | Median tree size | Trees under V/8 | Trees V/64 to V/2 | Trees = V | Median depth | "
              "Median widest level | All steps | Wide levels | Net | Split | Split + net | Split + second trigger |")
        print("|---|---|---|---|---|---|---|---|---|---|---|---|---|---|")
        for name in args.families:
            r = tree_statistics(name, args.trees, args.seed)
            print(f"| {r['family']} | {r['V']:,} | {100 * r['median_size']:.1f}% | {100 * r['small']:.0f}% | {100 * r['medium']:.0f}% | "
                  f"{100 * r['full']:.0f}% | {r['depth']:,} | {r['width']:,} | {r['all']:.2f}x | {r['levels']:.1f}x | {r['net']:.1f}x | "
                  f"{r['split']:.1f}x | {r['split_net']:.1f}x | {r['split_flag']:.1f}x |", flush=True)
        return
    if args.reasons:
        print("| Family | V | Failing pairs | No descent | Short of the perpendicular | Tie | Outside the kernel | In some dead cone |")
        print("|---|---|---|---|---|---|---|---|")
        for name in args.families:
            r = reason_statistics(name, args.reasons, args.seed)
            p = max(1, r["pairs"])
            print(f"| {r['family']} | {r['V']:,} | {r['pairs']:,} | {100 * r['none'] / p:.0f}% | {100 * r['short'] / p:.0f}% | "
                  f"{100 * r['tie'] / p:.1f}% | {r['outside']:,} | {r['by_cone']:,} |", flush=True)
        return
    if args.witnesses:
        print("| Family | V | E | Kernel | Median f | Min f | f = 1 | 50% | 90% | 99% | 100% |")
        print("|---|---|---|---|---|---|---|---|---|---|---|")
        for name in args.families:
            r = witness_statistics(name, args.witnesses, args.seed)
            print(f"| {r['family']} | {r['V']:,} | {r['E']:,} | {r['K']:,} | {r['median_f']:,} | {r['min_f']} | "
                  f"{r['f_eq_1']:,} | {r['cover50']} | {r['cover90']} | {r['cover99']} | {r['cover100']} |", flush=True)
        return
    print("| Family | V | E | Kernel | id | degree | mtf | best possible | spatial: tests | spatial: tree work | id (s) | spatial (s) |")
    print("|---|---|---|---|---|---|---|---|---|---|---|---|")
    for name in args.families:
        for n in args.sizes:
            if name == "circle" and n > 1500:
                continue
            r = measure(name, n, args.seed, args.slow_limit)
            print(f"| {r['family']} | {r['V']:,} | {r['E']:,} | {r['K']:,} | {fmt(r.get('id'))} | {fmt(r.get('degree'))} | "
                  f"{fmt(r.get('mtf'))} | {r['oracle']:,} | {r['spatial_tests']:,} | {r['spatial_visits']:,} | "
                  f"{fmt(r.get('id_s'))} | {r['spatial_s']:.2f} |", flush=True)


if __name__ == "__main__":
    main()
