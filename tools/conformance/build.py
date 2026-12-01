"""Generate the conformance JSON files from the case definitions below.

Usage (from the repository root):
    python3 tools/conformance/build.py            # writes into conformance/
    python3 tools/conformance/build.py OUT_DIR    # writes elsewhere, e.g. to diff

Expected values are computed by ref.py, an independent exact reference of docs/MODEL.md.
Review every diff in conformance/ before committing it.
"""
import json
import math
import os
import random
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from ref import Graph, SplitMix64, angular_order, cube_face, half_space_less_steep, p1, p2, p3, rat  # noqa: E402

OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, "..", "..", "conformance")
SPEC = "0.1"


def fmt(x, ind=0):
    """JSON with lists of scalars (and short lists of short lists) kept on one line."""
    pad = "  " * ind
    if isinstance(x, dict):
        if not x:
            return "{}"
        items = [f'{pad}  {json.dumps(k)}: {fmt(v, ind + 1)}' for k, v in x.items()]
        one = "{" + ", ".join(f"{json.dumps(k)}: {fmt(v, 0)}" for k, v in x.items()) + "}"
        if len(one) <= 100 and "\n" not in one:
            return one
        return "{\n" + ",\n".join(items) + "\n" + pad + "}"
    if isinstance(x, list):
        one = "[" + ", ".join(fmt(v, 0) for v in x) + "]"
        if len(one) <= 100 and "\n" not in one:
            return one
        return "[\n" + ",\n".join(f"{pad}  {fmt(v, ind + 1)}" for v in x) + "\n" + pad + "]"
    return json.dumps(x, ensure_ascii=False)


def write(rel, description, cases):
    path = os.path.join(OUT, rel)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w") as f:
        f.write(fmt({"spec_version": SPEC, "description": description, "cases": cases}) + "\n")
    print("wrote", rel, len(cases), "cases")


def V(*pts):
    return [[str(c) for c in p] for p in pts]


def ints(v):
    return tuple(int(c) for c in v)


# ---------------- predicates ----------------
p1_cases = []
for name, desc, pb, pq in [
    ("ex1-toward-v1", "Explainer example 1: pq = (3,0), pb = (4,3). pq·pb = 12.", (4, 3), (3, 0)),
    ("ex1-toward-v2", "Explainer example 1: pq = (0,2). pq·pb = 6.", (4, 3), (0, 2)),
    ("ex1-toward-v3-away", "Explainer example 1: pq = (-2,1) moves away. pq·pb = -5.", (4, 3), (-2, 1)),
    ("ex1-toward-v4", "Explainer example 1: pq = (2,2). pq·pb = 14.", (4, 3), (2, 2)),
    ("perpendicular", "pq perpendicular to pb: pq·pb = 0, no descent (R3).", (4, 3), (-3, 4)),
    ("straight-at-beacon", "pq points exactly at the beacon.", (4, 3), (8, 6)),
    ("straight-away", "pq points exactly away from the beacon.", (4, 3), (-4, -3)),
    ("3d-descends", "3D: pb = (1,2,2), pq = (-1,0,1). pq·pb = 1.", (1, 2, 2), (-1, 0, 1)),
    ("3d-perpendicular", "3D: pb = (1,2,2), pq = (2,-1,0). pq·pb = 0.", (1, 2, 2), (2, -1, 0)),
]:
    p1_cases.append({"name": name, "description": desc, "pb": V(pb)[0], "pq": V(pq)[0], "expected": p1(pq, pb)})
write("predicates/p1.json", "P1: does moving along pq decrease the distance to the beacon (pq·pb > 0)?", p1_cases)

p2_cases = []
for name, desc, pb, pq, pr in [
    ("ex1-v4-vs-v1", "Explainer example 1: 14²·9 = 1764 > 12²·8 = 1152, so v4 is steeper.", (4, 3), (2, 2), (3, 0)),
    ("ex1-v1-vs-v4", "Same pair in the other order.", (4, 3), (3, 0), (2, 2)),
    ("ex1-v4-vs-v2", "Explainer example 1: v4 against v2.", (4, 3), (2, 2), (0, 2)),
    ("ex1-v1-vs-v2", "Explainer example 1: v1 against v2.", (4, 3), (3, 0), (0, 2)),
    ("mirror-tie", "Explainer example 2: (3,1) and (3,-1) mirrored across pb = (4,0). Exact tie.", (4, 0), (3, 1), (3, -1)),
    ("rotated-tie", "Tie with no axis symmetry (the decimal case 0.3,0.4 / 0.7,0.1 / -0.1,0.7 scaled by 10). Floating point gets this wrong.", (3, 4), (7, 1), (-1, 7)),
    ("same-direction-tie", "Two directions on the same ray tie: (2,0) and (4,0). Why M2 forbids a vertex inside an edge.", (4, 0), (2, 0), (4, 0)),
    ("near-tie", "Almost a tie: (7,1) against (-1,7) with pb = (3,4) nudged to (30,41).", (30, 41), (7, 1), (-1, 7)),
    ("3d-close-angles", "3D: (1,1,0) at 45.0° beats (0,0,3) at 48.2°; scores 9/2 and 4.", (1, 2, 2), (1, 1, 0), (0, 0, 3)),
    ("3d-reverse", "3D: same pair in the other order.", (1, 2, 2), (0, 0, 3), (1, 1, 0)),
    ("3d-tie", "3D: two directions at equal angles to pb = (0,0,1).", (0, 0, 1), (1, 0, 1), (0, 1, 1)),
]:
    p2_cases.append({"name": name, "description": desc, "pb": V(pb)[0], "pq": V(pq)[0], "pr": V(pr)[0],
                     "expected": p2(pq, pr, pb)})
write("predicates/p2.json", "P2: is pq strictly steeper than pr (smaller angle to pb)? Both pass P1.", p2_cases)

p3_cases = []
for name, desc, u, v, b in [
    ("beyond-v", "Explainer example 3, b1: t = 3/2.", (0, 0), (4, 0), (6, 2)),
    ("band", "Explainer example 3, b2: t = 1/4, dead point at (1,0).", (0, 0), (4, 0), (1, 3)),
    ("beyond-u", "Explainer example 3, b3: t = -1/2.", (0, 0), (4, 0), (-2, 1)),
    ("boundary-v", "Explainer example 3, b4: t = 1 exactly; the edge reaches v (R9).", (0, 0), (4, 0), (4, 3)),
    ("boundary-u", "t = 0 exactly: b on the perpendicular through u; P3 gives u.", (0, 0), (4, 0), (0, 5)),
    ("ex1-steepest-edge", "Explainer example 1: u = (0,0) to v4 = (2,2) with b = (4,3): t = 14/8 = 7/4.", (0, 0), (2, 2), (4, 3)),
    ("beacon-on-line", "b on the line through the edge, beyond v (collinear but valid).", (0, 0), (2, 0), (5, 0)),
    ("3d-band", "3D: u = (0,0,0), v = (2,0,0), b = (1,5,7): t = 1/2.", (0, 0, 0), (2, 0, 0), (1, 5, 7)),
]:
    t, region = p3(u, v, b)
    p3_cases.append({"name": name, "description": desc, "u": V(u)[0], "v": V(v)[0], "b": V(b)[0],
                     "expected": {"t": rat(t), "region": region}})
write("predicates/p3.json", "P3: projection parameter t of b on the edge from u to v, and the region it falls in.", p3_cases)

angular_cases = []
for name, desc, pq, pr in [
    ("ex-first-before-ub", "MODEL.md §7 example, ub = (4,3): (3,0) × ub = 9 > 0, so (3,0) comes before ub.", (3, 0), (4, 3)),
    ("ex-ub-before-second", "MODEL.md §7 example: (2,2) × ub = -2 < 0, so ub comes before (2,2).", (4, 3), (2, 2)),
    ("ex-wraps", "MODEL.md §7 example, ub = (4,-1): ub is in the lower half, after every neighbor.", (-2, 1), (4, -1)),
    ("same-direction", "(2,2) and (3,3) point the same way: pq × pr = 0 in the same half.", (2, 2), (3, 3)),
    ("opposite", "(1,1) and (-1,-1): pq × pr = 0, but different halves, so (1,1) comes first.", (1, 1), (-1, -1)),
    ("opposite-reversed", "Same pair in the other order.", (-1, -1), (1, 1)),
    ("positive-x-axis-first", "(1,0) is at 0°, the first direction of all.", (1, 0), (5, -1)),
    ("negative-x-axis", "(-1,0) is at 180°, the first direction of the lower half: after (-5,1), before (-5,-1).", (-5, 1), (-1, 0)),
    ("negative-x-axis-lower", "(-1,0) comes before (-5,-1), in the lower half.", (-1, 0), (-5, -1)),
    ("lower-half", "Both in the lower half: (0,-1) at 270° before (1,-1) at 315°.", (0, -1), (1, -1)),
    ("lower-half-reversed", "Same pair in the other order.", (1, -1), (0, -1)),
    ("close-angles", "(999,998) comes just before (1000,999): pq × pr = 1.", (999, 998), (1000, 999)),
]:
    angular_cases.append({"name": name, "description": desc, "pq": V(pq)[0], "pr": V(pr)[0],
                          "expected": angular_order(pq, pr)})
write("predicates/angular-order.json",
      "Angular order of two 2D directions, counterclockwise from the positive x axis (MODEL.md §7).", angular_cases)

face_cases = []
for name, desc, pq in [
    ("ex-x-positive", "MODEL.md §7 example: (4,3,2) points through face (x, +).", (4, 3, 2)),
    ("ex-y-negative", "MODEL.md §7 example: (1,-5,2) points through face (y, -).", (1, -5, 2)),
    ("ex-tie-x-z", "MODEL.md §7 example: |-2| = |2|, x and z tie; the lowest axis wins, face (x, -).", (-2, 1, 2)),
    ("tie-y-z", "|3| = |-3|, y and z tie: face (y, +).", (0, 3, -3)),
    ("diagonal", "(1,1,1): all three tie, face (x, +).", (1, 1, 1)),
    ("z-negative", "(0,0,-7): face (z, -).", (0, 0, -7)),
    ("4d-tie", "4D: |-3| = |3| on axes 2 and 3; face (axis 2, -).", (1, 2, -3, 3)),
]:
    axis, sign = cube_face(pq)
    face_cases.append({"name": name, "description": desc, "pq": V(pq)[0], "expected": {"axis": axis, "sign": sign}})
write("predicates/cube-face.json",
      "The face of the cube a direction points through, for the cone k-d tree (MODEL.md §7).", face_cases)

half_space_cases = []
for name, desc, h, pq, pb in [
    ("ex-cut-y", "MODEL.md §7 example: the half-space y <= 0 against (1,1,1), pb = (4,3,2): 9·3 = 27 > 1·6.",
     (0, -1, 0), (1, 1, 1), (4, 3, 2)),
    ("ex-face-x-negative", "MODEL.md §7 example: face (x, -)'s bounding half-space -x >= 0: 16·3 = 48 > 1·6.",
     (-1, 0, 0), (1, 1, 1), (4, 3, 2)),
    ("ex-face-y-positive", "MODEL.md §7 example: y - x >= 0 reaches within 7.5° of pb: 1·3 = 3 < 2·6.",
     (-1, 1, 0), (1, 1, 1), (4, 3, 2)),
    ("ex-boundary-tie", "MODEL.md §7 example: z - x >= 0 holds (1,1,1) on its plane: 4·3 = 12 = 2·6, not strictly less steep.",
     (-1, 0, 1), (1, 1, 1), (4, 3, 2)),
    ("pb-inside", "pb is in the half-space x >= 0, so nothing is ruled out.", (1, 0, 0), (1, 1, 1), (4, 3, 2)),
    ("pb-on-plane", "pb lies on the plane z = 0 (h·pb = 0): pb itself is in the half-space.", (0, 0, 1), (1, 0, 0), (4, 3, 0)),
    ("pq-at-beacon", "pq points straight at the beacon: any half-space without pb is strictly less steep.",
     (0, -1, 0), (8, 6, 4), (4, 3, 2)),
    ("cut-through-neighbor", "A cut through w = (10,3,1) on face (x, +), axis y: h = (-3,10,0). pq points at the beacon.",
     (-3, 10, 0), (4, 1, 2), (4, 1, 2)),
    ("cut-through-neighbor-near", "The same cut, with pq = (5,1,2) at a wider angle: 4·30 = 120 < 109·5 = 545.",
     (-3, 10, 0), (5, 1, 2), (4, 1, 2)),
    ("4d-ruled-out", "4D: pb = (1,2,2,4), pq = (1,1,1,1); the half-space w <= 0: 16·4 = 64 > 1·19.",
     (0, 0, 0, -1), (1, 1, 1, 1), (1, 2, 2, 4)),
    ("4d-searched", "4D: same pb and pq; the half-space x - y >= 0 (h·pb = -1): 1·4 = 4 < 2·19 = 38.",
     (1, -1, 0, 0), (1, 1, 1, 1), (1, 2, 2, 4)),
]:
    half_space_cases.append({"name": name, "description": desc, "h": V(h)[0], "pq": V(pq)[0], "pb": V(pb)[0],
                             "expected": half_space_less_steep(h, pq, pb)})
write("predicates/half-space.json",
      "The half-space test of the cone k-d tree: is every direction pr with h·pr >= 0 strictly less steep than pq? "
      "pq passes P1 (MODEL.md §7).", half_space_cases)

# ---------------- validation ----------------
def gspec(decimals, verts, edges):
    return {"decimals": decimals, "vertices": V(*verts), "edges": [list(e) for e in edges]}


def dspec(decimals, verts, arcs):
    """A directed graph: it lists arcs [u, v], from u to v, instead of edges."""
    return {"decimals": decimals, "vertices": V(*verts), "arcs": [list(a) for a in arcs]}


def two_ways(edges):
    """Both arcs of every edge."""
    return [arc for (u, v) in edges for arc in ((u, v), (v, u))]


grid = [(x, y) for y in range(3) for x in range(3)]
grid_edges = [(i, i + 1) for i in range(9) if i % 3 != 2] + [(i, i + 3) for i in range(6)]
val_cases = []
LINE2 = [(0, 0), (2, 0), (4, 0)]
CROSS = [(0, 0), (4, 4), (0, 4), (4, 0)]
TRI = [(0, 0), (4, 0), (2, 3)]
for name, desc, spec, op in [
    # add_vertex
    ("first-vertex", "The first vertex of an empty graph.", gspec(0, [], []), {"add_vertex": ["5", "5"]}),
    ("collinear-outside-edge", "A vertex on the line through an edge, but beyond it: allowed.",
     gspec(0, LINE2[:2], [(0, 1)]), {"add_vertex": ["4", "0"]}),
    ("decimals-ok", "Two decimals with decimals = 2.", gspec(2, [("3", "-0.75")], []), {"add_vertex": ["0.25", "1.5"]}),
    ("trailing-zero-ok", "\"0.10\" has one significant decimal: allowed with decimals = 1.",
     gspec(1, [("2", "1")], []), {"add_vertex": ["0.10", "0"]}),
    ("precision-exceeded", "\"0.25\" has two decimals but the graph allows one.",
     gspec(1, [("0", "0")], []), {"add_vertex": ["0.25", "1"]}),
    ("coincident", "A new vertex at the position of vertex 0.", gspec(0, [(1, 1), (3, 0)], [(0, 1)]), {"add_vertex": ["1", "1"]}),
    ("vertex-inside-edge", "A new vertex inside edge 0–1.", gspec(0, LINE2[:2] + [(1, 3)], [(0, 1)]), {"add_vertex": ["1", "0"]}),
    ("vertex-at-crossing", "A new vertex at the crossing of two edges lies inside both: both are reported.",
     gspec(0, CROSS, [(0, 1), (2, 3)]), {"add_vertex": ["2", "2"]}),
    ("3d-vertex-inside-edge", "3D: (1,1,1) lies inside edge (0,0,0)–(2,2,2).",
     gspec(0, [(0, 0, 0), (2, 2, 2)], [(0, 1)]), {"add_vertex": ["1", "1", "1"]}),
    # add_edge
    ("path-on-line", "Completing a path along a line: allowed.", gspec(0, LINE2, [(0, 1)]), {"add_edge": [1, 2]}),
    ("crossing", "An edge crossing another (crossings are pass-through): allowed.",
     gspec(0, CROSS, [(0, 1)]), {"add_edge": [2, 3]}),
    ("grid-3x3", "The last edge of a 3×3 grid: many collinear triples, allowed.",
     gspec(0, grid, grid_edges[1:]), {"add_edge": list(grid_edges[0])}),
    ("same-direction-edges", "Edge 0–2 would leave vertex 0 in the same direction as 0–1: vertex 1 lies inside it.",
     gspec(0, LINE2, [(0, 1)]), {"add_edge": [0, 2]}),
    ("edge-over-foreign-vertex", "Edge 0–1 would pass through vertex 2, which is not its endpoint.",
     gspec(0, [(0, 0), (4, 0), (2, 0), (2, 3)], [(2, 3)]), {"add_edge": [0, 1]}),
    ("edge-larger-id-first", "Edge 2–0, named larger id first, would pass through vertex 1: its segment is reported smaller id first.",
     gspec(0, LINE2, []), {"add_edge": [2, 0]}),
    ("overlapping-edges", "Edge 0–1 would overlap edge 2–3: vertices 2 and 3 lie inside it.",
     gspec(0, [(0, 0), (4, 0), (1, 0), (3, 0)], [(2, 3)]), {"add_edge": [0, 1]}),
    ("self-loop", "An edge from a vertex to itself.", gspec(0, [(0, 0), (1, 2)], [(0, 1)]), {"add_edge": [1, 1]}),
    ("existing-edge", "Edge 0–1 again, named in the opposite order: accepted, nothing changes.", gspec(0, [(0, 0), (1, 2)], [(0, 1)]), {"add_edge": [1, 0]}),
    # add_edge: lattice points (MODEL.md section 2, "Validation")
    ("edge-lattice-point", "Edge 0–1 is (6,4), gcd 2: its only point with integer coordinates inside it is (3,2), vertex 2.",
     gspec(0, [(0, 0), (6, 4), (3, 2)], []), {"add_edge": [0, 1]}),
    ("edge-lattice-point-free", "The same edge with vertex 2 at (3,3), next to the edge's only integer point (3,2): allowed.",
     gspec(0, [(0, 0), (6, 4), (3, 3)], []), {"add_edge": [0, 1]}),
    ("edge-midpoint-decimals", "With one decimal, (3.5,2) is the midpoint of the edge from (0,0) to (7,4), which is (70,40) scaled.",
     gspec(1, [("0", "0"), ("7", "4"), ("3.5", "2")], []), {"add_edge": [0, 1]}),
    ("edge-round-coordinates", "Six decimals and whole coordinates: vertices 2 and 3 lie inside the edge from (0,0) to (3,0).",
     gspec(6, [(0, 0), (3, 0), (1, 0), (2, 0)], []), {"add_edge": [0, 1]}),
    ("edge-many-lattice-points", "The edge from (0,0) to (1000,0) has 999 integer points inside, more than the graph has "
     "vertices; vertex 3 is at one of them.",
     gspec(0, [(0, 0), (1000, 0), (1, 1), (600, 0)], []), {"add_edge": [0, 1]}),
    ("3d-edge-lattice-point", "3D: (1,2,3) lies inside the edge from (0,0,0) to (2,4,6); (1,2,4), next to it, does not.",
     gspec(0, [(0, 0, 0), (2, 4, 6), (1, 2, 3), (1, 2, 4)], []), {"add_edge": [0, 1]}),
    # move_vertex
    ("move-ok", "Moving a vertex to a free position.", gspec(0, TRI, [(0, 1), (1, 2), (2, 0)]), {"move_vertex": {"vertex": 2, "to": ["2", "5"]}}),
    ("move-same-position", "Moving a vertex to where it already is: allowed.",
     gspec(0, TRI, [(0, 1), (1, 2), (2, 0)]), {"move_vertex": {"vertex": 2, "to": ["2", "3"]}}),
    ("move-precision-exceeded", "Moving to a position with too many decimals.",
     gspec(0, TRI, [(0, 1)]), {"move_vertex": {"vertex": 2, "to": ["2.5", "3"]}}),
    ("move-coincident", "Moving vertex 2 onto vertex 0.", gspec(0, TRI, [(0, 1)]), {"move_vertex": {"vertex": 2, "to": ["0", "0"]}}),
    ("move-into-edge", "Moving vertex 2 inside edge 0–1.", gspec(0, TRI, [(0, 1)]), {"move_vertex": {"vertex": 2, "to": ["2", "0"]}}),
    ("move-edge-over-vertex", "Moving vertex 1 makes its edge 0–1 pass through vertex 2.",
     gspec(0, [(0, 0), (4, 4), (2, 0)], [(0, 1)]), {"move_vertex": {"vertex": 1, "to": ["4", "0"]}}),
    ("move-off-lattice", "Every coordinate is even until vertex 0 moves to (1,3): its edge to (4,0) then passes through vertex 2 at (2,2).",
     gspec(0, [(0, 0), (4, 0), (2, 2)], [(0, 1)]), {"move_vertex": {"vertex": 0, "to": ["1", "3"]}}),
    ("move-off-lattice-free", "Vertex 0 moves to (1,4) instead: its edge to (4,0), (3,-4), has no integer point inside: allowed.",
     gspec(0, [(0, 0), (4, 0), (2, 2)], [(0, 1)]), {"move_vertex": {"vertex": 0, "to": ["1", "4"]}}),
    # remove_edge
    ("remove-edge", "Removing an edge never creates a violation.", gspec(0, TRI, [(0, 1), (1, 2)]), {"remove_edge": [2, 1]}),
    ("remove-missing-edge", "Removing an edge that does not exist: accepted, nothing changes.", gspec(0, TRI, [(0, 1), (1, 2)]), {"remove_edge": [0, 2]}),
    # directed graphs: validity is that of the segments the arcs lie on
    ("directed-add-arc", "Directed: an arc along a free segment.", dspec(0, TRI, [(0, 1)]), {"add_arc": [1, 2]}),
    ("directed-opposite-arc", "Directed: the arc 1→0 lies on the segment of 0→1, which is already valid: accepted.",
     dspec(0, TRI, [(0, 1)]), {"add_arc": [1, 0]}),
    ("directed-existing-arc", "Directed: the arc 0→1 again: accepted, nothing changes.", dspec(0, TRI, [(0, 1)]), {"add_arc": [0, 1]}),
    ("directed-arc-over-foreign-vertex", "Directed: the arc 0→1 would pass through vertex 2.",
     dspec(0, [(0, 0), (4, 0), (2, 0), (2, 3)], [(2, 3)]), {"add_arc": [0, 1]}),
    ("directed-arc-larger-id-first", "Directed: the arc 2→0 would pass through vertex 1: its segment is reported smaller id first.",
     dspec(0, LINE2, []), {"add_arc": [2, 0]}),
    ("directed-self-loop", "Directed: an arc from a vertex to itself.", dspec(0, [(0, 0), (1, 2)], [(0, 1)]), {"add_arc": [1, 1]}),
    ("directed-vertex-inside-two-arcs", "Directed: a new vertex inside the segment of the arcs 0→1 and 1→0: reported once, for the segment.",
     dspec(0, LINE2[:2] + [(1, 3)], [(0, 1), (1, 0)]), {"add_vertex": ["1", "0"]}),
    ("directed-vertex-inside-one-arc", "Directed: a new vertex inside the segment of the single arc 1→0.",
     dspec(0, LINE2[:2] + [(1, 3)], [(1, 0)]), {"add_vertex": ["1", "0"]}),
    ("directed-move-arc-into-it", "Directed: moving vertex 0 to (2,2) makes the arc into it from vertex 2 (0,4) pass through vertex 3 (1,3).",
     dspec(0, [(0, 0), (4, 0), (0, 4), (1, 3)], [(0, 1), (2, 0)]), {"move_vertex": {"vertex": 0, "to": ["2", "2"]}}),
    ("directed-remove-arc", "Directed: removing the arc 0→1 leaves 1→0, and its segment.", dspec(0, TRI, [(0, 1), (1, 0)]), {"remove_arc": [0, 1]}),
    ("directed-remove-missing-arc", "Directed: removing 1→0 when only 0→1 exists: accepted, nothing changes.",
     dspec(0, TRI, [(0, 1)]), {"remove_arc": [1, 0]}),
    # remove_vertex: its links go, and the vertices above it take the id one below their own
    ("remove-vertex", "MODEL.md §2's example: removing vertex 1 of the path 0-1-2-3 leaves the edge {2,3}, now {1,2}.",
     gspec(0, [(0, 0), (2, 0), (4, 1), (6, 0)], [(0, 1), (1, 2), (2, 3)]), {"remove_vertex": 1}),
    ("remove-first-vertex", "Removing vertex 0 renumbers every other vertex and link.",
     gspec(0, [(0, 0), (4, 0), (2, 3), (6, 4)], [(0, 1), (1, 2), (2, 0), (2, 3)]), {"remove_vertex": 0}),
    ("remove-last-vertex", "Removing the last vertex renumbers nothing.",
     gspec(0, [(0, 0), (4, 0), (2, 3), (6, 4)], [(0, 1), (1, 2), (2, 0), (2, 3)]), {"remove_vertex": 3}),
    ("remove-isolated-vertex", "Removing a vertex with no links: the links above it are renumbered.",
     gspec(0, [(0, 0), (9, 9), (4, 0), (2, 3)], [(0, 2), (2, 3), (3, 0)]), {"remove_vertex": 1}),
    ("remove-only-vertex", "Removing the only vertex leaves the empty graph.", gspec(0, [(3, 3)], []), {"remove_vertex": 0}),
    ("remove-hub", "Removing a hub joined to every other vertex leaves them unlinked.",
     gspec(0, [(1, 0), (0, 0), (0, 2), (2, 2), (2, 0)], [(1, 0), (0, 2), (0, 3), (0, 4)]), {"remove_vertex": 0}),
    ("directed-remove-vertex", "Directed: removing vertex 1 removes its arcs both ways, two-way ones included; 3→2 becomes 2→1.",
     dspec(0, [(0, 0), (4, 0), (2, 3), (6, 4)], [(0, 1), (1, 0), (2, 1), (1, 3), (3, 2), (2, 0)]), {"remove_vertex": 1}),
    ("directed-remove-first-vertex", "Directed: removing vertex 0 keeps every other arc's direction.",
     dspec(0, [(0, 0), (4, 0), (2, 3), (6, 4)], [(0, 1), (2, 1), (1, 3), (3, 2)]), {"remove_vertex": 0}),
]:
    G = Graph(spec)
    assert not G.violations(), name
    viol = G.check(op)
    expected = {"accepted": not viol, "violations": viol}
    if not viol and next(iter(op)) in ("add_edge", "remove_edge", "add_arc", "remove_arc"):
        expected["changed"] = G.changes(op)
    if "remove_vertex" in op:
        expected["graph"] = G.without_vertex(op["remove_vertex"])
    val_cases.append({"name": name, "description": desc, "graph": spec, "operation": op, "expected": expected})
write("validation/validity.json", "Per-operation validity checks (MODEL.md §2, M2).", val_cases)

# ---------------- attraction ----------------
att_cases = []


def att(name, desc, spec, beacons, full=True, fields=None):
    """A case with every beacon's expected results: all fields, the attracted set only
    (full=False), or the listed fields."""
    G = Graph(spec)
    assert not G.violations(), name

    def expected(b):
        result = G.attraction(b, full or fields is not None)
        return {k: v for k, v in result.items() if fields is None or k in fields}

    att_cases.append({"name": name, "description": desc, "graph": spec,
                      "queries": [{"beacon": b, "expected": expected(b)} for b in beacons]})


att("tie-at-vertex", "Explainer example 2 as a graph: vertex 0 is stuck by an exact tie.",
    gspec(0, [(0, 0), (4, 0), (3, 1), (3, -1)], [(0, 2), (0, 3), (2, 1), (3, 1)]), [1])
att("rotated-tie-decimals", "The decimal tie: u = (0,0), b = (0.3,0.4), neighbors (0.7,0.1) and (-0.1,0.7). Exact arithmetic finds the tie.",
    gspec(1, [("0", "0"), ("0.3", "0.4"), ("0.7", "0.1"), ("-0.1", "0.7")], [(0, 2), (0, 3), (2, 1), (3, 1)]), [1])
att("right-angle-decimals", "The decimal right angle: vertex 0 moves along 0–1 with ∠(0,1,2) = 90° exactly, so it reaches 1 (R9) and is attracted; floating point says otherwise.",
    gspec(1, [("0", "0"), ("0.1", "0.2"), ("0.3", "0.1")], [(0, 1), (1, 2)]), [2])
att("steepest-edge-ex1", "Explainer example 1 as a graph: vertex 0 commits to v4 (vertex 5), which leads to the beacon.",
    gspec(0, [(0, 0), (4, 3), (3, 0), (0, 2), (-2, 1), (2, 2)], [(0, 2), (0, 3), (0, 4), (0, 5), (5, 1)]), [1])
att("stop-inside-edge", "Explainer example 4 as a graph: vertex 0 leaves along 0–1 and stops at the dead point (1,0).",
    gspec(0, [(0, 0), (4, 0), (-3, -1), (1, 3)], [(0, 1), (0, 2), (1, 3)]), [3])
att("dead-point-both-directions", "Vertices 0 and 1 both slide along edge 0–1 and stop at (16/17, 4/17): each fate reports the edge in its own direction of travel, (0,1) and (1,0).",
    gspec(0, [(0, 0), (4, 1), (1, 0)], [(0, 1)]), [2])
att("three-ends", "One tree per end (MODEL.md section 6): beacon 0 attracts 1 and 2; vertices 3 and 4 slide into the same dead point (0,4) and form one tree, with 5 behind 3; vertex 7 ends at dead vertex 6.",
    gspec(0, [(0, 0), (2, 0), (4, 1), (-2, 4), (2, 4), (-4, 6), (6, -4), (8, -2)], [(0, 1), (1, 2), (3, 4), (5, 3), (6, 7)]), [0])
att("path-on-line", "Collinear path: everything is attracted from either end.",
    gspec(0, [(0, 0), (2, 0), (4, 0)], [(0, 1), (1, 2)]), [0, 2])
att("crossing-pass-through", "Vertex 2 slides along 2–3 and stops exactly at the crossing (2,2): crossings are not junctions (M3).",
    gspec(0, [(0, 0), (4, 4), (0, 4), (4, 0)], [(0, 1), (2, 3), (3, 1)]), [1])
att("disconnected", "Two components: nothing crosses from one to the other.",
    gspec(0, [(0, 0), (2, 1), (10, 0), (12, 1)], [(0, 1), (2, 3)]), [0])
att("single-vertex", "A single vertex attracts itself.", gspec(0, [(3, 3)], []), [0])
att("acute-triangle", "Acute triangle: each vertex attracts all vertices.",
    gspec(0, [(0, 0), (4, 0), (2, 3)], [(0, 1), (1, 2), (2, 0)]), [0, 1, 2])
att("3d-path", "3D: a small graph in space.",
    gspec(0, [(0, 0, 0), (2, 0, 0), (2, 2, 0), (2, 2, 2), (0, 2, 1)], [(0, 1), (1, 2), (2, 3), (0, 4), (4, 3)]), [3, 0])

PG = [(0, 0), (5, 1), (10, 0), (2, 5), (7, 4), (12, 5), (4, 9), (10, 9), (0, 10)]
PGE = [(1, 2), (0, 3), (1, 4), (2, 5), (4, 5), (3, 4), (6, 7), (5, 7), (3, 8), (8, 6), (2, 4), (6, 5)]
att("playground-full", "The explainer playground graph with beacon 4: full fates.", gspec(0, PG, PGE), [4])
att("playground-sets", "The explainer playground graph: attracted sets for every beacon.", gspec(0, PG, PGE), list(range(9)), full=False)

# A 3D hub: vertex 0 joined to the 26 points of {-1,0,1}³ (all directions differ, so no vertex
# lies inside an edge), and isolated beacons in other directions. With 26 neighbors, a frozen
# copy steps from the hub through its cone k-d tree (MODEL.md §7). The hub's path shows its
# steepest neighbor toward each beacon.
CUBE = [(x, y, z) for x in (-1, 0, 1) for y in (-1, 0, 1) for z in (-1, 0, 1) if (x, y, z) != (0, 0, 0)]
HUB_BEACONS = [(4, 3, 2), (2, 2, -1), (-2, 5, 1), (0, 0, -7), (5, -2, 3), (-3, -3, 4)]
HUB = gspec(0, [(0, 0, 0)] + CUBE + HUB_BEACONS, [(0, k) for k in range(1, len(CUBE) + 1)])
hub_beacons = list(range(len(CUBE) + 1, len(CUBE) + 1 + len(HUB_BEACONS)))
att("3d-hub", "3D hub with 26 neighbors and beacons in six directions: full fates.", HUB, hub_beacons)

# Directed graphs: an object at a vertex moves only along the arcs that leave it.
STREET = [(0, 0), (4, 0), (8, 0)]
att("directed-one-way-street", "Directed: the arcs 0→1, 1→2 and 2→1 on a line. Beacons 1 and 2 attract everything. Under beacon 0, "
    "vertex 1's only arc points away from it, so vertex 1 stays: an arc into a vertex does not move it.",
    dspec(0, STREET, [(0, 1), (1, 2), (2, 1)]), [0, 1, 2])
att("directed-dead-point-two-arcs", "Directed: both arcs between 0 (0,0) and 1 (4,1). Under beacon 2 (1,0) both endpoints stop at the "
    "dead point (16/17, 4/17), one end named by the segment.",
    dspec(0, [(0, 0), (4, 1), (1, 0)], [(0, 1), (1, 0)]), [2])
att("directed-dead-point-one-arc", "Directed: only the arc 0→1. Vertex 0 stops at the dead point; vertex 1 has no arc, so it stays.",
    dspec(0, [(0, 0), (4, 1), (1, 0)], [(0, 1)]), [2])
att("directed-playground-two-ways", "Directed: the playground graph with both arcs of every edge gives the undirected results.",
    dspec(0, PG, two_ways(PGE)), [4])
att("directed-playground-one-way", "Directed: the playground graph with each edge as one arc, as listed: full fates for beacon 5.",
    dspec(0, PG, PGE), [5])
att("directed-playground-one-way-sets", "Directed: the playground graph with each edge as one arc, as listed: attracted sets for every beacon.",
    dspec(0, PG, PGE), list(range(9)), full=False)
HUB_OUT = dspec(0, [(0, 0, 0)] + CUBE + HUB_BEACONS, [(0, k) for k in range(1, len(CUBE) + 1)])
att("directed-3d-hub-out", "Directed 3D: the hub's 26 arcs leave it, so a frozen copy steps from the hub through its cone k-d tree; "
    "the cube points have no arcs and stay.", HUB_OUT, hub_beacons)
# ---------------- structure cases ----------------
# Graphs big enough that every implementation's neighbor index searches rather than scans
# (MODEL.md §7), and random graphs of a few hundred vertices. They come from fixed seeds, and
# the JSON keeps every coordinate, so no implementation needs this generator.
def hub_spec(dimension, seed, leaves=64, beacons=3, directed=False):
    """A hub at the origin joined to 64 vertices at random points of [-1000, 1000]^d, and 3
    isolated beacons at random points of [-3000, 3000]^d. Directed: the hub's arcs leave it,
    and every other leaf has an arc back."""
    rng = random.Random(seed)
    pts = [tuple([0] * dimension)]
    while len(pts) < 1 + leaves + beacons:
        reach = 1000 if len(pts) <= leaves else 3000
        q = tuple(rng.randint(-reach, reach) for _ in range(dimension))
        if q not in pts:
            pts.append(q)
    edges = [(0, k) for k in range(1, leaves + 1)]
    if not directed:
        return gspec(0, pts, edges)
    return dspec(0, pts, edges + [(k, 0) for k in range(1, leaves + 1, 2)])


def random_geometric_spec(n, dimension, degree, seed, directed=False, extent=10_000):
    """n distinct random points of [0, extent]^d, each joined to every point within the
    radius that gives about the expected degree; an edge with a vertex inside it is left out
    (M2). Directed: each edge becomes one arc either way, or both arcs, with equal chances."""
    rng = random.Random(seed)
    pts, seen = [], set()
    while len(pts) < n:
        q = tuple(rng.randint(0, extent) for _ in range(dimension))
        if q not in seen:
            seen.add(q)
            pts.append(q)
    ball = math.pi ** (dimension / 2) / math.gamma(dimension / 2 + 1)
    r2 = (extent * (degree / (n * ball)) ** (1 / dimension)) ** 2
    close = [(i, j) for i in range(n) for j in range(i + 1, n)
             if sum((a - b) ** 2 for a, b in zip(pts[i], pts[j])) <= r2]
    edges = [(i, j) for (i, j) in close
             if not any(w not in (i, j) and Graph._inside(pts[w], pts[i], pts[j]) for w in range(n))]
    if not directed:
        return gspec(0, pts, edges)
    links = []
    for (i, j) in edges:
        side = rng.randrange(3)
        links += [(i, j), (j, i)] if side == 0 else [(i, j)] if side == 1 else [(j, i)]
    return dspec(0, pts, links)


HUB_BEACON_IDS = list(range(65, 68))
for d in range(2, 7):
    att(f"hub-{d}d", f"{d}D: a hub with 64 neighbors in random directions and 3 isolated beacons farther out: the "
        "attraction forests, which give the hub's next vertex and end. Every index searches the hub (64 is above any "
        "scan threshold), so this checks its steepest neighbor in each direction.",
        hub_spec(d, seed=7000 + d), HUB_BEACON_IDS, fields=("attracted_vertices", "trees"))
    att(f"directed-hub-{d}d", f"Directed {d}D: the same hub, its 64 arcs leaving it, and every other leaf with an arc back.",
        hub_spec(d, seed=7000 + d, directed=True), HUB_BEACON_IDS, fields=("attracted_vertices", "trees"))
for d, n in [(2, 300), (3, 200)]:
    att(f"random-geometric-{d}d", f"{d}D: {n} random points, each joined to those within the radius of average degree 6: "
        "attracted sets for 10 beacons.", random_geometric_spec(n, d, 6, seed=8000 + d), list(range(0, n, n // 10)), full=False)
    att(f"directed-random-geometric-{d}d", f"Directed {d}D: the same graph, each edge one arc either way or both arcs: "
        "attracted sets for 10 beacons.", random_geometric_spec(n, d, 6, seed=8000 + d, directed=True),
        list(range(0, n, n // 10)), full=False)

write("attraction/attraction.json", "Paths, attraction forests and attracted sets A_V(b) (MODEL.md §4–§6).", att_cases)

# ---------------- kernels ----------------
ker_cases = []
for name, desc, spec in [
    ("playground", "The explainer playground graph: the vertex kernel is {5, 8}.", gspec(0, PG, PGE)),
    ("acute-triangle", "Acute triangle: every vertex is in the vertex kernel.", gspec(0, [(0, 0), (4, 0), (2, 3)], [(0, 1), (1, 2), (2, 0)])),
    ("path-on-line", "Collinear path: every vertex attracts everything.", gspec(0, [(0, 0), (2, 0), (4, 0)], [(0, 1), (1, 2)])),
    ("tie-at-vertex", "The tie graph: vertex 0 is stuck under beacon 1.", gspec(0, [(0, 0), (4, 0), (3, 1), (3, -1)], [(0, 2), (0, 3), (2, 1), (3, 1)])),
    ("empty", "The empty graph has an empty kernel.", gspec(0, [], [])),
    ("single-vertex", "A single vertex is its own kernel.", gspec(0, [(3, 3)], [])),
    ("disconnected", "A disconnected graph has an empty kernel.", gspec(0, [(0, 0), (2, 1), (10, 0), (12, 1)], [(0, 1), (2, 3)])),
    ("grid-3x3", "A 3×3 grid.", gspec(0, grid, grid_edges)),
    ("two-triangles", "Two separate acute triangles: the vertex kernel is empty, each triangle is its own component kernel.",
     gspec(0, [(0, 0), (4, 0), (2, 3), (10, 0), (14, 0), (12, 3)], [(0, 1), (1, 2), (2, 0), (3, 4), (4, 5), (5, 3)])),
    ("components-mixed", "Three components: the playground graph (kernel {5, 8}), an isolated vertex, and a three-vertex path whose kernel is only its middle vertex.",
     gspec(0, PG + [(30, 30), (40, 0), (42, 3), (44, 0)], PGE + [(10, 11), (11, 12)])),
    # directed graphs: a kernel vertex is reached from every vertex; components are weakly connected
    ("directed-one-way-street", "Directed: the arcs 0→1, 1→2 and 2→1 on a line: the kernel is {1, 2}, the part that no arc leaves.",
     dspec(0, STREET, [(0, 1), (1, 2), (2, 1)])),
    ("directed-single-arc", "Directed: a single arc: its head is the kernel.", dspec(0, [(0, 0), (3, 1)], [(0, 1)])),
    ("directed-two-sinks", "Directed: vertex 1 sends arcs to 0 and 2, which send none: no vertex is reached from every vertex, "
     "so the kernel is empty although the graph is weakly connected.", dspec(0, [(0, 0), (2, 1), (4, 0)], [(1, 0), (1, 2)])),
    ("directed-components", "Directed: two weakly connected components, the arc 0→1 and an acute triangle with both arcs on each side: "
     "the vertex kernel is empty; the component kernels are {1} and the whole triangle.",
     dspec(0, [(0, 0), (3, 1), (10, 0), (14, 0), (12, 3)], [(0, 1)] + two_ways([(2, 3), (3, 4), (4, 2)]))),
    ("directed-one-way-triangle", "Directed: an acute triangle with one arc per side, one way around. It is strongly connected, "
     "but each vertex stops the others at dead points.", dspec(0, [(0, 0), (4, 0), (2, 3)], [(0, 1), (1, 2), (2, 0)])),
    ("directed-playground-two-ways", "Directed: the playground graph with both arcs of every edge keeps its kernel {5, 8}.",
     dspec(0, PG, two_ways(PGE))),
    ("directed-playground-one-way", "Directed: the playground graph with each edge as one arc, as listed.", dspec(0, PG, PGE)),
    ("directed-empty", "Directed: the empty graph has an empty kernel.", dspec(0, [], [])),
    ("directed-single-vertex", "Directed: a single vertex is its own kernel.", dspec(0, [(3, 3)], [])),
]:
    G = Graph(spec)
    assert not G.violations(), name
    ker_cases.append({"name": name, "description": desc, "graph": spec, "expected": G.kernel()})
for name, desc, spec in [
    ("random-geometric-2d", "120 random points in 2D, each joined to those within the radius of average degree 6.",
     random_geometric_spec(120, 2, 6, seed=9000)),
    ("directed-random-geometric-2d", "The same graph, each edge one arc either way or both arcs.",
     random_geometric_spec(120, 2, 6, seed=9000, directed=True)),
    ("random-geometric-3d", "80 random points in 3D, each joined to those within the radius of average degree 8.",
     random_geometric_spec(80, 3, 8, seed=9001)),
]:
    G = Graph(spec)
    assert not G.violations(), name
    ker_cases.append({"name": name, "description": desc, "graph": spec, "expected": G.kernel()})
write("kernels/kernels.json", "The vertex kernel and the component kernels (MODEL.md §6).", ker_cases)

# ---------------- components ----------------
CROSS = [(0, 0), (4, 0), (2, -2), (2, 2)]  # the segments 0-1 and 2-3 cross at (2, 0)
comp_cases = []
for name, desc, spec in [
    ("empty", "The empty graph has no components.", gspec(0, [], [])),
    ("single-vertex", "A single vertex is one component.", gspec(0, [(3, 3)], [])),
    ("isolated-vertices", "Three vertices and no links: three components, numbered by their vertex.",
     gspec(0, [(5, 0), (0, 0), (2, 4)], [])),
    ("playground", "The explainer playground graph is connected.", gspec(0, PG, PGE)),
    ("two-triangles", "Two separate acute triangles: two components.",
     gspec(0, [(0, 0), (4, 0), (2, 3), (10, 0), (14, 0), (12, 3)], [(0, 1), (1, 2), (2, 0), (3, 4), (4, 5), (5, 3)])),
    ("components-mixed", "Three components: the playground graph, an isolated vertex and a three-vertex path.",
     gspec(0, PG + [(30, 30), (40, 0), (42, 3), (44, 0)], PGE + [(10, 11), (11, 12)])),
    ("interleaved", "Two components whose vertex ids interleave, numbered by their smallest vertex: 0, 2, 4 and 1, 3.",
     gspec(0, [(0, 0), (0, 10), (2, 1), (3, 10), (4, 0)], [(0, 2), (2, 4), (1, 3)])),
    ("crossing-edges", "Two edges that cross at (2, 0) do not join their components (M3): two components.",
     gspec(0, CROSS, [(0, 1), (2, 3)])),
    ("directed-crossing-joined", "Directed: the crossing segments as the arcs 0→1 and 2→3, joined by the arc 2→1: "
     "one weakly connected component, although no vertex reaches every other.", dspec(0, CROSS, [(0, 1), (2, 3), (2, 1)])),
    ("directed-two-sinks", "Directed: vertex 1 sends arcs to 0 and 2: one weakly connected component.",
     dspec(0, [(0, 0), (2, 1), (4, 0)], [(1, 0), (1, 2)])),
    ("directed-components", "Directed: the arc 0→1 and an acute triangle with both arcs on each side: two components.",
     dspec(0, [(0, 0), (3, 1), (10, 0), (14, 0), (12, 3)], [(0, 1)] + two_ways([(2, 3), (3, 4), (4, 2)]))),
    ("directed-backward-arc", "Directed: the single arc 1→0 joins its vertices, taken either way: one component.",
     dspec(0, [(0, 0), (3, 1)], [(1, 0)])),
    ("directed-empty", "Directed: the empty graph has no components.", dspec(0, [], [])),
    ("random-geometric-2d-sparse", "60 random points in 2D at average degree 3: many small components.",
     random_geometric_spec(60, 2, 3, seed=9002)),
    ("directed-random-geometric-2d-sparse", "The same graph, each edge one arc either way or both arcs.",
     random_geometric_spec(60, 2, 3, seed=9002, directed=True)),
]:
    G = Graph(spec)
    assert not G.violations(), name
    comp_cases.append({"name": name, "description": desc, "graph": spec, "expected": {"components": G.components()}})
write("components/components.json", "The components, numbered by their smallest vertex (MODEL.md §6).", comp_cases)

# ---------------- covers ----------------
def cut_wheel(k, outer=1000, inner=60):
    """The thesis's cut wheel (MODEL.md §6, result 9): k vertices on a circle joined in a cycle,
    each with a spoke to a vertex near the center (k + i, on the same ray), and no center."""
    rim = [(round(outer * math.cos(2 * math.pi * i / k)), round(outer * math.sin(2 * math.pi * i / k))) for i in range(k)]
    hub = [(round(inner * math.cos(2 * math.pi * i / k)), round(inner * math.sin(2 * math.pi * i / k))) for i in range(k)]
    return gspec(0, rim + hub, [(i, (i + 1) % k) for i in range(k)] + [(i, k + i) for i in range(k)])


def greedy_cover_size(G):
    """The size of the greedy cover: each time the beacon that attracts the most vertices not yet
    covered, the smallest id on ties. Only to state in a description that it is not minimum."""
    n = len(G.P)
    attracted = [set(G.attraction(b, full=False)["attracted_vertices"]) for b in range(n)]
    uncovered, size = set(range(n)), 0
    while uncovered:
        b = max(range(n), key=lambda b: (len(attracted[b] & uncovered), -b))
        uncovered -= attracted[b]
        size += 1
    return size


GREEDY_TRAP = gspec(0, [(1, -4), (-3, -1), (0, 2), (4, 0), (-3, -3), (-2, 0), (2, -3), (-1, -1), (-3, 0)],
                    [(7, 0), (1, 8), (2, 0), (7, 5), (5, 6), (2, 8), (0, 8), (6, 2), (4, 7)])
DIRECTED_GREEDY_TRAP = dspec(0, [(-1, -1), (-4, -1), (-3, -3), (-3, -4), (0, 2), (-2, 1), (2, -1), (-2, 4)],
                             [(7, 2), (5, 6), (2, 5), (1, 0), (0, 4), (1, 7), (7, 6), (1, 3), (4, 2), (0, 5), (6, 2)])
STAR = [(0, 0), (4, 0), (0, 4), (-4, 0), (0, -4)]
SEARCH_TRAP = gspec(0, [(4, 0), (5, 1), (3, 0), (5, 2), (-1, 0), (-3, -1), (0, 2), (4, 3), (2, -2), (-2, -4), (2, 1), (-2, -3),
                        (5, -1), (5, -4)],
                    [(6, 9), (6, 12), (1, 5), (10, 4), (11, 12), (13, 6), (8, 11), (0, 9), (2, 3), (1, 4), (2, 10), (9, 5),
                     (6, 4), (0, 7), (13, 8), (12, 0), (9, 4), (8, 0), (9, 3), (10, 1), (1, 6)])
DIRECTED_SEARCH_TRAP = dspec(0, [(0, -5), (5, -1), (5, -3), (-5, 3), (2, -3), (-2, 1), (1, -5), (-4, -1), (-5, 2), (-3, 1),
                                 (-4, -4), (-5, 1), (-5, -3)],
                             [(1, 4), (8, 10), (3, 10), (1, 7), (1, 6), (7, 9), (8, 4), (3, 9), (10, 12), (12, 10), (4, 5), (2, 10),
                              (2, 6), (0, 8), (6, 3), (1, 2), (6, 8), (8, 7), (10, 2), (0, 7), (4, 0), (9, 11), (6, 11), (5, 4),
                              (11, 6), (6, 9), (4, 1), (7, 2), (8, 6)])
GRID5 = [(x, y) for y in range(5) for x in range(5)]
GRID5_EDGES = [(i, i + 1) for i in range(25) if i % 5 != 4] + [(i, i + 5) for i in range(20)]
cov_cases, COVER_GRAPHS = [], {}
for name, desc, spec in [
    ("empty", "The empty graph: its minimum cover is empty.", gspec(0, [], [])),
    ("single-vertex", "A single vertex covers itself.", gspec(0, [(3, 3)], [])),
    ("acute-triangle", "Acute triangle: every vertex is in the kernel, so one beacon covers it.",
     gspec(0, [(0, 0), (4, 0), (2, 3)], [(0, 1), (1, 2), (2, 0)])),
    ("playground", "The explainer playground graph: its kernel {5, 8} is not empty, so one beacon covers it.", gspec(0, PG, PGE)),
    ("two-triangles", "Two separate acute triangles: one beacon each.",
     gspec(0, [(0, 0), (4, 0), (2, 3), (10, 0), (14, 0), (12, 3)], [(0, 1), (1, 2), (2, 0), (3, 4), (4, 5), (5, 3)])),
    ("components-mixed", "Three components, each with a kernel vertex: the playground graph, an isolated vertex and a "
     "three-vertex path.", gspec(0, PG + [(30, 30), (40, 0), (42, 3), (44, 0)], PGE + [(10, 11), (11, 12)])),
    ("tie-at-vertex", "The tie graph: vertex 0 is stuck under beacon 1.",
     gspec(0, [(0, 0), (4, 0), (3, 1), (3, -1)], [(0, 2), (0, 3), (2, 1), (3, 1)])),
    ("grid-3x3", "A 3×3 grid.", gspec(0, grid, grid_edges)),
    ("cut-wheel-8", "The thesis's cut wheel with 4 spokes: each inner vertex is attracted only by itself and its rim vertex, "
     "so it needs 4 beacons, half its 8 vertices.", cut_wheel(4)),
    ("cut-wheel-12", "The cut wheel with 6 spokes: 6 beacons, half its 12 vertices.", cut_wheel(6)),
    ("grid-5x5", "A 5×5 grid: no reduction decides it, and the search of MODEL.md §9 must prove that 5 beacons are needed.",
     gspec(0, GRID5, GRID5_EDGES)),
    ("search-beats-greedy", "The reductions of MODEL.md §9 do not decide this graph, and a greedy cover of what they leave "
     "takes one beacon more than the minimum: the search has to find it.", SEARCH_TRAP),
    ("greedy-not-minimum", f"A graph whose greedy cover (each time the beacon that attracts the most vertices not yet "
     f"covered, the smallest id on ties) takes {greedy_cover_size(Graph(GREEDY_TRAP))} beacons, one more than the minimum.",
     GREEDY_TRAP),
    # directed graphs
    ("directed-one-way-street", "Directed: the arcs 0→1, 1→2 and 2→1 on a line: its kernel {1, 2} is not empty.",
     dspec(0, STREET, [(0, 1), (1, 2), (2, 1)])),
    ("directed-two-sinks", "Directed: vertex 1 sends arcs to 0 and 2, which send none: each sink is attracted only by itself, "
     "and either one attracts 1.", dspec(0, [(0, 0), (2, 1), (4, 0)], [(1, 0), (1, 2)])),
    ("directed-out-star", "Directed: four arcs leave a center: no arc leaves a leaf, so only itself attracts it, and the cover "
     "needs all four leaves, more than half the vertices (MODEL.md §6, result 9).", dspec(0, STAR, [(0, k) for k in range(1, 5)])),
    ("directed-in-star", "Directed: the same star with the arcs reversed: the center attracts every leaf.",
     dspec(0, STAR, [(k, 0) for k in range(1, 5)])),
    ("directed-one-way-triangle", "Directed: an acute triangle with one arc per side, one way around: each vertex stops the "
     "others at dead points.", dspec(0, [(0, 0), (4, 0), (2, 3)], [(0, 1), (1, 2), (2, 0)])),
    ("directed-greedy-not-minimum", f"Directed: a graph whose greedy cover takes "
     f"{greedy_cover_size(Graph(DIRECTED_GREEDY_TRAP))} beacons, one more than the minimum.", DIRECTED_GREEDY_TRAP),
    ("directed-search-beats-greedy", "Directed: the reductions do not decide this graph, and a greedy cover of what they "
     "leave takes one beacon more than the minimum.", DIRECTED_SEARCH_TRAP),
    ("directed-playground-one-way", "Directed: the playground graph with each edge as one arc, as listed.", dspec(0, PG, PGE)),
    ("random-geometric-2d", "120 random points in 2D, each joined to those within the radius of average degree 6.",
     random_geometric_spec(120, 2, 6, seed=9000)),
    ("directed-random-geometric-2d", "The same graph, each edge one arc either way or both arcs.",
     random_geometric_spec(120, 2, 6, seed=9000, directed=True)),
    ("random-geometric-3d", "80 random points in 3D, each joined to those within the radius of average degree 8.",
     random_geometric_spec(80, 3, 8, seed=9001)),
    ("random-geometric-2d-sparse", "60 random points in 2D at average degree 3: many small components.",
     random_geometric_spec(60, 2, 3, seed=9002)),
]:
    G = Graph(spec)
    assert not G.violations(), name
    COVER_GRAPHS[name] = (spec, G.cover_size())
    cov_cases.append({"name": name, "description": desc, "graph": spec, "expected": {"cover_size": COVER_GRAPHS[name][1]}})
assert greedy_cover_size(Graph(GREEDY_TRAP)) == Graph(GREEDY_TRAP).cover_size() + 1
assert greedy_cover_size(Graph(DIRECTED_GREEDY_TRAP)) == Graph(DIRECTED_GREEDY_TRAP).cover_size() + 1
write("covers/covers.json", "The size of a minimum cover (MODEL.md §6, \"Cover\"). Any minimum cover passes.", cov_cases)


# ---------------- greedy covers ----------------
def greedy(name, desc, spec, check=lambda cover, stats: True):
    """A greedy cover case. check(cover, stats) states what the description claims, with the
    counts of what the steps did (ref.py, greedy_cover), so a change that breaks it fails here."""
    G = Graph(spec)
    assert not G.violations(), name
    stats = {}
    cover = G.greedy_cover(stats=stats)
    assert check(cover, stats), (name, cover, stats)
    if name in COVER_GRAPHS:  # components of at most 256 vertices: the minimum cover
        assert cover == {"cover_size": COVER_GRAPHS[name][1], "lower_bound": COVER_GRAPHS[name][1]}, name
    return {"name": name, "description": desc, "graph": spec, "expected": cover}


def exercises(*keys):
    return lambda cover, stats: all(stats[key] >= 1 for key in keys)


greedy_cases = [greedy(name, f"Every component has at most 256 vertices, so the cover is minimum: the case of "
                             f"covers.json of the same name.", COVER_GRAPHS[name][0])
                for name in ["empty", "single-vertex", "playground", "components-mixed", "cut-wheel-12", "grid-5x5",
                             "search-beats-greedy", "directed-out-star", "random-geometric-2d", "random-geometric-2d-sparse"]]
greedy_cases += [
    greedy("random-geometric-2d-500", "500 random points in 2D at average degree 5: a component of 364 vertices takes the "
           "greedy, where seeds are tried again and the prune removes beacons; 17 smaller ones get their minimum cover.",
           random_geometric_spec(500, 2, 5, seed=9200), exercises("large", "exact", "seed_again", "drawn_known", "pruned")),
    greedy("directed-random-geometric-2d-500", "The same graph, each edge one arc either way or both arcs: swaps replace "
           "two or more beacons by one.", random_geometric_spec(500, 2, 5, seed=9200, directed=True),
           exercises("large", "pruned", "swaps", "swaps_undone")),
    greedy("random-geometric-2d-600", "600 random points in 2D at average degree 6: one component of 586 vertices, where "
           "the prune removes a beacon and a swap replaces two.", random_geometric_spec(600, 2, 6, seed=9201),
           exercises("large", "pruned", "swaps")),
    greedy("random-geometric-3d-400", "400 random points in 3D at average degree 7: one component of 388 vertices, with "
           "swaps.", random_geometric_spec(400, 3, 7, seed=9202), exercises("large", "swaps")),
]
write("covers/greedy-covers.json", "The greedy cover without a time limit (MODEL.md §9, \"Greedy cover algorithm\"): its "
      "size and its lower bound. Components of at most 256 vertices get a minimum cover, which can be any of them.",
      greedy_cases)


# ---------------- random draws ----------------
def draws(name, desc, state, count=8):
    generator = SplitMix64(state)
    return {"name": name, "description": desc, "state": str(state),
            "expected": {"outputs": [str(generator.next()) for _ in range(count)]}}


write("covers/random-draws.json", "The outputs of SplitMix64, the generator of the greedy cover's random draws (MODEL.md "
      "§9, \"Random draws\"), as decimal strings.", [
          draws("state-0", "From state 0, where the generator of each component starts.", 0),
          draws("largest-state", "From the largest state, 2^64 − 1: the first addition wraps around.", (1 << 64) - 1),
      ])
