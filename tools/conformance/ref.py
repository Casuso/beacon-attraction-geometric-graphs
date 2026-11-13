"""Independent exact reference of docs/MODEL.md, used only to generate conformance data.

Not part of any library. It favors obviously correct code over speed: exact fractions,
linear scans, and an assertion that the 2D tangent and cosine forms of P2 always agree.
"""
from fractions import Fraction as Fr
from decimal import Decimal


def dot(a, b):
    return sum(x * y for x, y in zip(a, b))


def sub(a, b):
    return tuple(x - y for x, y in zip(a, b))


def rat(x):
    x = Fr(x)
    return str(x.numerator) if x.denominator == 1 else f"{x.numerator}/{x.denominator}"


# ---------- predicates ----------
def p1(r, g):
    return dot(r, g) > 0


def p2_cos(r1, r2, g):
    lhs, rhs = dot(r1, g) ** 2 * dot(r2, r2), dot(r2, g) ** 2 * dot(r1, r1)
    return (lhs > rhs) - (lhs < rhs)


def p2_tan(r1, r2, g):
    c1 = abs(r1[0] * g[1] - r1[1] * g[0])
    c2 = abs(r2[0] * g[1] - r2[1] * g[0])
    # r1 steeper <=> c1*(r2.g) < c2*(r1.g)
    lhs, rhs = c1 * dot(r2, g), c2 * dot(r1, g)
    return (lhs < rhs) - (lhs > rhs)


def p2(r1, r2, g):
    assert dot(r1, g) > 0 and dot(r2, g) > 0
    c = p2_cos(r1, r2, g)
    if len(g) == 2:
        t = p2_tan(r1, r2, g)
        assert t == c, (r1, r2, g, t, c)
    return c


def p3(u, v, b):
    r = sub(v, u)
    t = Fr(dot(sub(b, u), r), dot(r, r))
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
        for (a, b) in self.edges:
            if a != b:
                self.adj[a].append(b)
                self.adj[b].append(a)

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
        for (a, b) in self.edges:
            if a == b:
                out.append({"kind": "self_loop", "edge": [a, b]})
                continue
            key = frozenset((a, b))
            if key in seen:
                out.append({"kind": "duplicate_edge", "edge": [a, b]})
            seen.add(key)
        for (a, b) in self.edges:
            if a == b:
                continue
            r = sub(self.P[b], self.P[a])
            for w in range(n):
                if w in (a, b):
                    continue
                s = sub(self.P[w], self.P[a])
                collinear = dot(r, r) * dot(s, s) == dot(r, s) ** 2
                if collinear and 0 < dot(s, r) < dot(r, r):
                    out.append({"kind": "vertex_inside_edge", "vertex": w, "edge": [a, b]})
        return out

    def point(self, xs):  # scaled rational point -> original units, as strings
        return [rat(Fr(x) / 10 ** self.k) for x in xs]

    def greedy(self, u, b):
        g = sub(self.P[b], self.P[u])
        best, tie = None, False
        for v in self.adj[u]:
            r = sub(self.P[v], self.P[u])
            if dot(r, g) <= 0:
                continue
            if best is None:
                best, tie = v, False
                continue
            c = p2(r, sub(self.P[best], self.P[u]), g)
            if c > 0:
                best, tie = v, False
            elif c == 0:
                tie = True
        return best, tie

    def vertex_fate(self, u, b):
        path, cur = [u], u
        while True:
            if cur == b:
                return {"kind": "attracted", "path": path}
            v, tie = self.greedy(cur, b)
            if v is None or tie:
                return {"kind": "dead_vertex", "vertex": cur,
                        "reason": "tie" if tie else "no_descent", "path": path}
            t, _ = p3(self.P[cur], self.P[v], self.P[b])
            if t >= 1:
                path.append(v)
                cur = v
                continue
            pt = [Fr(a) + t * (c - a) for a, c in zip(self.P[cur], self.P[v])]
            return {"kind": "dead_point", "edge": [cur, v], "t": rat(t),
                    "point": self.point(pt), "path": path}

    def edge_fate(self, e, b):
        u, v = e
        t, region = p3(self.P[u], self.P[v], self.P[b])
        if region == "reach_u":
            return {"reaches": "u", "t": rat(t), "fate": self.vertex_fate(u, b)}
        if region == "reach_v":
            return {"reaches": "v", "t": rat(t), "fate": self.vertex_fate(v, b)}
        pt = [Fr(a) + t * (c - a) for a, c in zip(self.P[u], self.P[v])]
        return {"reaches": "interior", "t": rat(t),
                "fate": {"kind": "dead_point", "edge": [u, v], "t": rat(t),
                         "point": self.point(pt), "path": []}}

    def attraction(self, b, full=True):
        vf = [self.vertex_fate(u, b) for u in range(len(self.P))]
        ef = [self.edge_fate(e, b) for e in self.edges]
        res = {"attracted_vertices": [i for i, f in enumerate(vf) if f["kind"] == "attracted"],
               "attracted_edges": [list(e) for e, f in zip(self.edges, ef) if f["fate"]["kind"] == "attracted"]}
        if full:
            res["vertex_fates"] = vf
            res["edge_fates"] = ef
        return res

    def kernels(self):
        kv, k = [], []
        for b in range(len(self.P)):
            a = self.attraction(b, full=False)
            if len(a["attracted_vertices"]) == len(self.P):
                kv.append(b)
                if len(a["attracted_edges"]) == len(self.edges):
                    k.append(b)
        return {"vertex_kernel": kv, "kernel": k}
