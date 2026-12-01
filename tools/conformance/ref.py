"""Independent exact reference of docs/MODEL.md, used only to generate conformance data.

Not part of any library. It favors obviously correct code over speed: exact fractions,
linear scans, and an assertion that the 2D tangent and cosine forms of P2 always agree.
"""
from fractions import Fraction as Fr
from decimal import Decimal


def dot(left, right):
    return sum(x * y for x, y in zip(left, right))


def sub(left, right):
    return tuple(x - y for x, y in zip(left, right))


def rat(x):
    x = Fr(x)
    return str(x.numerator) if x.denominator == 1 else f"{x.numerator}/{x.denominator}"


# ---------- predicates ----------
# Directions are named by their two points, start first (MODEL.md, Notation): pq = q - p.
# An object at p moves toward q (or r); pb points to the beacon.
def p1(pq, pb):
    return dot(pq, pb) > 0


def p2_cos(pq, pr, pb):
    lhs, rhs = dot(pq, pb) ** 2 * dot(pr, pr), dot(pr, pb) ** 2 * dot(pq, pq)
    return (lhs > rhs) - (lhs < rhs)


def p2_tan(pq, pr, pb):
    cross_q = abs(pq[0] * pb[1] - pq[1] * pb[0])
    cross_r = abs(pr[0] * pb[1] - pr[1] * pb[0])
    # pq steeper <=> |pq x pb|*(pr.pb) < |pr x pb|*(pq.pb)
    lhs, rhs = cross_q * dot(pr, pb), cross_r * dot(pq, pb)
    return (lhs < rhs) - (lhs > rhs)


def p2(pq, pr, pb):
    assert dot(pq, pb) > 0 and dot(pr, pb) > 0
    c = p2_cos(pq, pr, pb)
    if len(pb) == 2:
        t = p2_tan(pq, pr, pb)
        assert t == c, (pq, pr, pb, t, c)
    return c


def angular_order(pq, pr):
    """-1 if pq comes first counterclockwise from the positive x axis, 1 if pr does, 0 if same direction.

    Independent of the half-plane test of MODEL.md §7: each direction is turned by 90°
    steps into the quadrant x > 0, y >= 0, and the key is (quarter turns, slope y/x).
    """
    def key(direction):
        x, y = direction
        assert (x, y) != (0, 0)
        turns = 0
        while not (x > 0 and y >= 0):
            x, y = y, -x  # clockwise by 90°
            turns += 1
        return (turns, Fr(y, x))

    key_q, key_r = key(pq), key(pr)
    return (key_q > key_r) - (key_q < key_r)


def cube_face(pq):
    """The face of the cube that pq points through (MODEL.md §7): (axis, sign) of the largest
    component in absolute value, the lowest axis on ties."""
    assert any(pq)
    largest = max(abs(c) for c in pq)
    axis = next(i for i, c in enumerate(pq) if abs(c) == largest)
    return axis, 1 if pq[axis] > 0 else -1


def half_space_less_steep(h, pq, pb):
    """Whether every direction pr with h·pr >= 0 is strictly less steep than pq (MODEL.md §7).

    Independent of the spec's multiplied-out test: the direction of the half-space closest to
    pb is the projection of pb on the plane h·p = 0 (or pb itself when h·pb >= 0), and its
    angle to pb is compared with pq's through exact squared cosines.
    """
    assert dot(pq, pb) > 0
    if dot(h, pb) >= 0:
        return False  # pb itself is in the half-space
    proj = [Fr(c) - Fr(dot(h, pb), dot(h, h)) * x for c, x in zip(pb, h)]
    cos2_half_space = dot(proj, proj) / Fr(dot(pb, pb))  # cos² of the angle from pb to proj
    cos2_pq = Fr(dot(pq, pb) ** 2, dot(pq, pq) * dot(pb, pb))
    return cos2_half_space < cos2_pq


def p3(u, v, b):
    uv = sub(v, u)
    t = Fr(dot(sub(b, u), uv), dot(uv, uv))
    region = "reach_u" if t <= 0 else "reach_v" if t >= 1 else "interior"
    return t, region


# ---------- random draws ----------
MASK64 = (1 << 64) - 1


class SplitMix64:
    """The generator of the greedy cover's random draws (MODEL.md section 9, "Random
    draws"), with every operation taken modulo 2^64."""

    def __init__(self, state=0):
        self.state = state

    def next(self):
        self.state = (self.state + 0x9E3779B97F4A7C15) & MASK64
        z = self.state
        z = ((z ^ (z >> 30)) * 0xBF58476D1CE4E5B9) & MASK64
        z = ((z ^ (z >> 27)) * 0x94D049BB133111EB) & MASK64
        return z ^ (z >> 31)


# ---------- graph ----------
class Graph:
    """A graph from its spec: undirected when it lists "edges", directed when it lists "arcs".

    An arc u->v lets an object at u move toward v, not back. Validity is that of the
    segments the links lie on (two opposite arcs lie on one), and attraction never leaves a
    weakly connected component (the links taken either way).
    """

    def __init__(self, spec):
        self.spec = spec
        self.k = spec["decimals"]
        self.raw = [tuple(Decimal(c) for c in p) for p in spec["vertices"]]
        self.directed = "arcs" in spec
        self.links = [tuple(e) for e in spec["arcs" if self.directed else "edges"]]
        self.P = [tuple(int(c.scaleb(self.k)) for c in p) for p in self.raw]  # valid only if precision ok
        self.adj = [[] for _ in self.P]  # where an object at each vertex can move
        self.joined = [set() for _ in self.P]  # the links taken either way
        for (u, v) in self.links:
            if u != v:
                self.adj[u].append(v)
                if not self.directed:
                    self.adj[v].append(u)
                self.joined[u].add(v)
                self.joined[v].add(u)

    def segments(self):
        """The segments the links lie on, each once, smaller id first, in the order of their
        first link: an edge's, or that of one arc or two opposite arcs."""
        seen = []
        for (u, v) in self.links:
            key = (min(u, v), max(u, v))
            if u != v and key not in seen:
                seen.append(key)
        return seen

    def has_link(self, u, v):
        """Whether u-v is an edge (either order), or u->v an arc."""
        if self.directed:
            return (u, v) in self.links
        return any(set(link) == {u, v} for link in self.links)

    def violations(self):
        out = []
        for i, p in enumerate(self.raw):
            if any(-c.normalize().as_tuple().exponent > self.k for c in p):
                out.append({"kind": "precision_exceeded", "vertex": i})
        n = len(self.P)
        for i in range(n):
            for j in range(i + 1, n):
                if self.raw[i] == self.raw[j]:
                    out.append({"kind": "coincident_vertices", "vertices": [i, j]})
        seen = set()
        for (u, v) in self.links:
            if u == v:
                out.append({"kind": "self_loop", "edge": [u, v]})
                continue
            key = (u, v) if self.directed else frozenset((u, v))
            if key in seen:
                out.append({"kind": "duplicate_arc" if self.directed else "duplicate_edge", "edge": [u, v]})
            seen.add(key)
        for (u, v) in self.segments():
            if u == v:
                continue
            for w in range(n):
                if w not in (u, v) and self._inside(self.P[w], self.P[u], self.P[v]):
                    out.append({"kind": "vertex_inside_segment", "vertex": w, "segment": [u, v]})
        return out

    # ---------- per-operation checks (MODEL.md section 2, M2) ----------
    def _scale(self, coords):
        """Scaled integer position, or None if the precision is exceeded."""
        ds = [Decimal(c) for c in coords]
        if any(-d.normalize().as_tuple().exponent > self.k for d in ds):
            return None
        return tuple(int(d.scaleb(self.k)) for d in ds)

    @staticmethod
    def _inside(w, u, v):
        """Whether position w lies inside the edge between positions u and v (MODEL.md M2)."""
        uv, uw = sub(v, u), sub(w, u)
        return dot(uv, uv) * dot(uw, uw) == dot(uv, uw) ** 2 and 0 < dot(uw, uv) < dot(uv, uv)

    def check(self, op):
        """Violations an operation would cause on this (valid) graph; [] if accepted."""
        assert not self.violations(), "checks run against a valid graph"
        (kind, arg), = op.items()
        n, out = len(self.P), []
        if kind in ("add_vertex", "move_vertex"):
            w, coords = (n, arg) if kind == "add_vertex" else (arg["vertex"], arg["to"])
            p = self._scale(coords)
            if p is None:
                return [{"kind": "precision_exceeded", "vertex": w}]
            for i, q in enumerate(self.P):
                if i != w and q == p:
                    out.append({"kind": "coincident_vertices", "vertices": sorted([i, w])})
            for (u, v) in self.segments():
                if w not in (u, v) and self._inside(p, self.P[u], self.P[v]):
                    out.append({"kind": "vertex_inside_segment", "vertex": w, "segment": [u, v]})
            if kind == "move_vertex":
                pos = list(self.P)
                pos[w] = p
                for (u, v) in self.segments():
                    if w in (u, v):
                        for other in range(n):
                            if other not in (u, v) and self._inside(pos[other], pos[u], pos[v]):
                                out.append({"kind": "vertex_inside_segment", "vertex": other, "segment": [u, v]})
            return out
        if kind == ("add_arc" if self.directed else "add_edge"):
            u, v = arg
            if u == v:
                return [{"kind": "self_loop", "edge": [u, v]}]
            if self.has_link(u, v):
                return []  # already there: accepted, nothing changes
            if self.directed and self.has_link(v, u):
                return []  # the opposite arc's segment: already valid
            return [{"kind": "vertex_inside_segment", "vertex": w, "segment": sorted([u, v])}
                    for w in range(n) if w not in (u, v) and self._inside(self.P[w], self.P[u], self.P[v])]
        if kind == ("remove_arc" if self.directed else "remove_edge"):
            return []
        if kind == "remove_vertex":
            return []  # removing a vertex and its links cannot create a violation
        raise ValueError(kind)

    def without_vertex(self, w):
        """The graph after removing vertex w (MODEL.md §2): its links go, and every vertex above w
        takes the id one below its own. Links are listed in order, edges smaller id first."""
        def shifted(v):
            return v - 1 if v > w else v
        vertices = [p for i, p in enumerate(self.spec["vertices"]) if i != w]
        links = sorted((shifted(u), shifted(v)) for (u, v) in self.links if w not in (u, v))
        if not self.directed:
            links = sorted(tuple(sorted(e)) for e in links)
        return {"decimals": self.k, "vertices": vertices, ("arcs" if self.directed else "edges"): [list(e) for e in links]}

    def changes(self, op):
        """For adding and removing an edge or arc: whether an accepted operation changes the graph."""
        (kind, (u, v)), = op.items()
        exists = self.has_link(u, v)
        return not exists if kind.startswith("add_") else exists

    def point(self, xs):  # scaled rational point -> original units, as strings
        return [rat(Fr(x) / 10 ** self.k) for x in xs]

    def steepest(self, u, b):
        ub = sub(self.P[b], self.P[u])
        best, tie = None, False
        for v in self.adj[u]:
            uv = sub(self.P[v], self.P[u])
            if dot(uv, ub) <= 0:
                continue
            if best is None:
                best, tie = v, False
                continue
            c = p2(uv, sub(self.P[best], self.P[u]), ub)
            if c > 0:
                best, tie = v, False
            elif c == 0:
                tie = True
        return best, tie

    def _motion(self, u, b):
        """The vertices an object visits from u, in the order it moves, and its end.
        A dead point's segment is given with the smaller id first."""
        verts, cur = [u], u
        while True:
            if cur == b:
                return verts, {"kind": "beacon", "vertex": b}
            v, tie = self.steepest(cur, b)
            if v is None or tie:
                return verts, {"kind": "dead_vertex", "vertex": cur,
                               "reason": "tie" if tie else "no_descent"}
            t, _ = p3(self.P[cur], self.P[v], self.P[b])
            if t >= 1:
                verts.append(v)
                cur = v
                continue
            pt = [Fr(start) + t * (end - start) for start, end in zip(self.P[cur], self.P[v])]
            return verts, {"kind": "dead_point", "segment": sorted([cur, v]), "point": self.point(pt)}

    def path(self, u, b):
        """The path of u under b, in travel order (MODEL.md section 6): the vertices the object
        visits, u first and the last vertex reached last, then its end."""
        verts, end = self._motion(u, b)
        return {"vertices": verts, "end": end}

    def forest(self, b):
        """Attraction trees of b (MODEL.md section 6): the tree of b first, then by smallest
        vertex. A tree is its end and the next vertex of each of its vertices, ascending; -1
        where the vertex's path ends."""
        motion = [self._motion(u, b) for u in range(len(self.P))]
        groups = {}
        for u, (verts, end) in enumerate(motion):
            key = (end["kind"], tuple(end.get("segment", [end.get("vertex")])))
            groups.setdefault(key, (end, []))[1].append(u)

        def nxt(u):  # the next vertex in u's motion, or -1 where its path ends
            verts = motion[u][0]
            return verts[1] if len(verts) > 1 else -1

        trees = [{"end": end, "vertices": [[u, nxt(u)] for u in sorted(members)]} for end, members in groups.values()]
        trees.sort(key=lambda t: (t["end"]["kind"] != "beacon", t["vertices"][0][0]))

        # Self-checks: every vertex is in exactly one tree, and each path is the branch of its
        # tree from the vertex up to the root: following next from u gives its path, and the
        # path's end is the tree's end.
        tree_of = {}
        for t in trees:
            for u, v in t["vertices"]:
                assert u not in tree_of, "trees must cover every vertex once"
                tree_of[u] = (t, v)
        assert sorted(tree_of) == list(range(len(self.P))), "trees must cover every vertex once"
        for u in range(len(self.P)):
            walk, cur = [u], u
            while tree_of[cur][1] != -1:
                cur = tree_of[cur][1]
                walk.append(cur)
            assert self.path(u, b) == {"vertices": walk, "end": tree_of[u][0]["end"]}, (u, self.path(u, b), walk)
        return trees

    def attraction(self, b, full=True):
        paths = [self.path(u, b) for u in range(len(self.P))]
        res = {"attracted_vertices": [i for i, p in enumerate(paths) if p["end"]["kind"] == "beacon"]}
        if full:
            res["paths"] = paths
            res["trees"] = self.forest(b)
        return res

    def in_vertex_kernel(self, b):
        """Early-exit test (MODEL.md section 6, result 3): every v != b steps to a neighbor."""
        for v in range(len(self.P)):
            if v == b:
                continue
            w, tie = self.steepest(v, b)
            if w is None or tie or p3(self.P[v], self.P[w], self.P[b])[0] < 1:
                return False
        return True

    def components(self):
        """Connected components (weakly connected, when directed), each ascending, listed by
        smallest vertex id."""
        seen, out = set(), []
        for start in range(len(self.P)):
            if start in seen:
                continue
            seen.add(start)
            comp = self._reach(start, self.joined, seen)
            out.append(sorted(comp))
        return out

    @staticmethod
    def _reach(start, adjacency, seen=None):
        """Every vertex reachable from start through the adjacency, start included; with seen,
        only through vertices not in it, which it then holds."""
        seen = {start} if seen is None else seen
        found, stack = [start], [start]
        while stack:
            u = stack.pop()
            for w in adjacency[u]:
                if w not in seen:
                    seen.add(w)
                    found.append(w)
                    stack.append(w)
        return found

    def reached_by_all(self):
        """The vertices that every vertex can reach by moving along links: only they can be in
        the vertex kernel. Brute force, one search per vertex."""
        n = len(self.P)
        reach = [set(self._reach(v, self.adj)) for v in range(n)]
        return [b for b in range(n) if all(b in reach[v] for v in range(n))]

    def in_component_kernel(self, b, comp):
        """Early-exit test restricted to b's component."""
        for v in comp:
            if v == b:
                continue
            w, tie = self.steepest(v, b)
            if w is None or tie or p3(self.P[v], self.P[w], self.P[b])[0] < 1:
                return False
        return True

    def kernel(self):
        n = len(self.P)
        by_definition = [b for b in range(n)
                         if len(self.attraction(b, full=False)["attracted_vertices"]) == n]
        early_exit = [b for b in range(n) if self.in_vertex_kernel(b)]
        assert by_definition == early_exit, (by_definition, early_exit)
        component_kernels = []
        for comp in self.components():
            members = set(comp)
            defn = [b for b in comp
                    if set(self.attraction(b, full=False)["attracted_vertices"]) == members]
            assert defn == [b for b in comp if self.in_component_kernel(b, comp)], (comp, defn)
            component_kernels.append({"component": comp, "kernel": defn})
        if len(component_kernels) == 1:
            assert component_kernels[0]["kernel"] == by_definition
        assert set(by_definition) <= set(self.reached_by_all())
        return {"vertex_kernel": by_definition, "component_kernels": component_kernels}

    def cover_size(self):
        """The size of a minimum cover (MODEL.md section 6, "Cover"): the fewest beacons whose
        attracted sets together hold every vertex. Brute force, one component at a time (their
        sizes add up): for k = 1, 2, ..., is there a cover of k beacons? Every cover holds an
        attractor of the smallest uncovered vertex, so the search tries each of them."""
        return sum(self.component_cover_size(comp) for comp in self.components())

    def component_cover_size(self, comp):
        """The size of a minimum cover of one component, by the brute force of cover_size."""
        attracted = {b: set(self.attraction(b, full=False)["attracted_vertices"]) for b in comp}
        attractors = {v: [b for b in comp if v in attracted[b]] for v in comp}

        def covers_with(uncovered, k):
            if not uncovered:
                return True
            if k == 0:
                return False
            v = min(uncovered)
            return any(covers_with(uncovered - attracted[b], k - 1) for b in attractors[v])

        k = 1
        while not covers_with(frozenset(comp), k):
            k += 1
        # Self-check (result 7): one beacon covers a component exactly when it has a kernel vertex.
        assert (k == 1) == any(self.in_component_kernel(b, comp) for b in comp), comp
        return k

    def greedy_cover(self, k=16, exact_up_to=256, stats=None):
        """The greedy cover (MODEL.md section 9, "Greedy cover algorithm"), without a time
        limit, step by step as the spec states it, with plain sets: its size and its lower
        bound. A small component's minimum cover is not fixed, so only its size is computed, by
        brute force. With a dict as stats, it also counts what the steps did, to show which
        cases exercise them."""
        stats = {} if stats is None else stats
        for key in ("exact", "large", "rounds", "seed_again", "drawn_known", "pruned", "swaps", "swaps_undone"):
            stats.setdefault(key, 0)
        size, lower_bound = 0, 0
        for comp in self.components():
            if len(comp) <= exact_up_to:  # the exact algorithm's cover: minimum, so proven
                stats["exact"] += 1
                minimum = self.component_cover_size(comp)
                size += minimum
                lower_bound += minimum
                continue
            stats["large"] += 1
            kernel_vertex = next((b for b in comp if self.in_component_kernel(b, comp)), None)
            if kernel_vertex is not None:  # one beacon covers the component
                size += 1
                lower_bound += 1
                continue
            n = len(comp)
            random = SplitMix64(0)
            pool = {}  # each beacon whose tree is computed, with the vertices it attracts
            order = sorted(comp, key=lambda v: (len(self.adj[v]), v))
            uncovered, chosen, last_seed = set(comp), [], None
            while uncovered:
                seed = next(v for v in order if v in uncovered)
                stats["rounds"] += 1
                stats["seed_again"] += seed == last_seed
                last_seed = seed
                drawn = [comp[random.next() % n] for _ in range(k)]
                for b in [seed] + self.adj[seed] + drawn:
                    if b in pool:
                        stats["drawn_known"] += b in drawn
                        continue
                    pool[b] = set(self.attraction(b, full=False)["attracted_vertices"])
                best = max(pool, key=lambda b: (len(pool[b] & uncovered), -b))
                assert seed in pool and pool[best] & uncovered
                chosen.append(best)
                uncovered -= pool[best]

            def attracted_by(beacons):
                return set().union(*(pool[b] for b in beacons))

            cover = list(chosen)
            for b in reversed(chosen):  # prune, the last chosen first
                if pool[b] <= attracted_by(c for c in cover if c != b):
                    cover.remove(b)
                    stats["pruned"] += 1
            changed = True
            while changed:  # swaps
                changed = False
                for p in sorted(pool):
                    if p in cover:
                        continue
                    trial = cover + [p]
                    removed = []
                    for c in sorted(c for c in cover if pool[c] & pool[p]):
                        if pool[c] <= attracted_by(x for x in trial if x != c):
                            trial.remove(c)
                            removed.append(c)
                    if len(removed) >= 2:
                        cover, changed = trial, True
                        stats["swaps"] += 1
                    elif removed:
                        stats["swaps_undone"] += 1
            assert attracted_by(cover) == set(comp), comp
            size += len(cover)
            lower_bound += max(2, sum(1 for v in comp if not self.adj[v]))
        return {"cover_size": size, "lower_bound": lower_bound}
