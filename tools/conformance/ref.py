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


# ---------- graph ----------
class Graph:
    def __init__(self, spec):
        self.spec = spec
        self.k = spec["decimals"]
        self.raw = [tuple(Decimal(c) for c in p) for p in spec["vertices"]]
        self.edges = [tuple(e) for e in spec["edges"]]
        self.P = [tuple(int(c.scaleb(self.k)) for c in p) for p in self.raw]  # valid only if precision ok
        self.adj = [[] for _ in self.P]
        for (u, v) in self.edges:
            if u != v:
                self.adj[u].append(v)
                self.adj[v].append(u)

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
        for (u, v) in self.edges:
            if u == v:
                out.append({"kind": "self_loop", "edge": [u, v]})
                continue
            key = frozenset((u, v))
            if key in seen:
                out.append({"kind": "duplicate_edge", "edge": [u, v]})
            seen.add(key)
        for (u, v) in self.edges:
            if u == v:
                continue
            for w in range(n):
                if w not in (u, v) and self._inside(self.P[w], self.P[u], self.P[v]):
                    out.append({"kind": "vertex_inside_edge", "vertex": w, "edge": [u, v]})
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
            for (u, v) in self.edges:
                if w not in (u, v) and self._inside(p, self.P[u], self.P[v]):
                    out.append({"kind": "vertex_inside_edge", "vertex": w, "edge": [u, v]})
            if kind == "move_vertex":
                pos = list(self.P)
                pos[w] = p
                for (u, v) in self.edges:
                    if w in (u, v):
                        for other in range(n):
                            if other not in (u, v) and self._inside(pos[other], pos[u], pos[v]):
                                out.append({"kind": "vertex_inside_edge", "vertex": other, "edge": [u, v]})
            return out
        if kind == "add_edge":
            u, v = arg
            if u == v:
                return [{"kind": "self_loop", "edge": [u, v]}]
            if any(set(edge) == {u, v} for edge in self.edges):
                return []  # already there: accepted, nothing changes
            return [{"kind": "vertex_inside_edge", "vertex": w, "edge": [u, v]}
                    for w in range(n) if w not in (u, v) and self._inside(self.P[w], self.P[u], self.P[v])]
        if kind == "remove_edge":
            return []
        raise ValueError(kind)

    def changes(self, op):
        """For add_edge and remove_edge: whether an accepted operation changes the graph."""
        (kind, (u, v)), = op.items()
        exists = any(set(edge) == {u, v} for edge in self.edges)
        return not exists if kind == "add_edge" else exists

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
        A dead point's edge is given with the smaller id first."""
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
            return verts, {"kind": "dead_point", "edge": sorted([cur, v]), "point": self.point(pt)}

    def path(self, u, b):
        """The path of u under b, root first (MODEL.md section 6): its end, then the vertices
        from the end back to u. A vertex end (beacon, dead vertex) is not repeated in `vertices`."""
        verts, end = self._motion(u, b)
        plain = verts if end["kind"] == "dead_point" else verts[:-1]
        return {"end": end, "vertices": list(reversed(plain))}

    def forest(self, b):
        """Attraction trees of b, the tree of b first, then by smallest vertex id."""
        motion = [self._motion(u, b) for u in range(len(self.P))]
        groups = {}
        for u, (verts, end) in enumerate(motion):
            key = (end["kind"], tuple(end.get("edge", [end.get("vertex")])))
            groups.setdefault(key, (end, []))[1].append(u)

        def parent(u):  # the next vertex in the motion, or None when u leaves into its end
            verts = motion[u][0]
            return verts[1] if len(verts) > 1 else None

        trees = []
        for end, members in groups.values():
            def node(v):
                return {"vertex": v, "children": [node(c) for c in sorted(members) if c != v and parent(c) == v]}
            if end["kind"] == "dead_point":
                tops = [u for u in sorted(members) if parent(u) is None]
            else:  # the root is the end vertex itself; list its children
                tops = [u for u in sorted(members) if u != end["vertex"] and parent(u) == end["vertex"]]
            trees.append({"end": end, "children": [node(u) for u in tops], "_min": min(members)})
        trees.sort(key=lambda t: (t["end"]["kind"] != "beacon", t["_min"]))
        for t in trees:
            del t["_min"]

        # Self-checks: every vertex is in exactly one tree, and each path is the branch of
        # its tree from the root down to the vertex.
        branch = {}

        def walk(n, above):
            branch[n["vertex"]] = above + [n["vertex"]]
            for c in n["children"]:
                walk(c, branch[n["vertex"]])
        for t in trees:
            above = [] if t["end"]["kind"] == "dead_point" else [t["end"]["vertex"]]
            if above:
                branch[above[0]] = []
            for c in t["children"]:
                walk(c, [])
        assert sorted(branch) == list(range(len(self.P))), "trees must cover every vertex once"
        for u in range(len(self.P)):
            assert self.path(u, b)["vertices"] == branch[u], (u, self.path(u, b), branch[u])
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
        """Connected components, each ascending, listed by smallest vertex id."""
        seen, out = set(), []
        for start in range(len(self.P)):
            if start in seen:
                continue
            comp, stack = [], [start]
            seen.add(start)
            while stack:
                u = stack.pop()
                comp.append(u)
                for w in self.adj[u]:
                    if w not in seen:
                        seen.add(w)
                        stack.append(w)
            out.append(sorted(comp))
        return out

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
        return {"vertex_kernel": by_definition, "component_kernels": component_kernels}
