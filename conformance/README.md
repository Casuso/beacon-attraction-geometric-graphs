# Conformance suite

Language-neutral test cases that every implementation must pass. Each implementation has
a small runner that loads every JSON file in this folder and checks its results against
the expected values. The behavior being tested is specified in
[`docs/MODEL.md`](../docs/MODEL.md).

## Layout

| Folder | What it tests |
|---|---|
| `predicates/` | P1, P2 and P3 on explicit vectors, and the decisions of the neighbor indexes: the 2D angular order, the cube face and the half-space test |
| `validation/` | which operations are accepted, and which violations rejected ones report |
| `attraction/` | paths, attraction forests and attracted sets `A_V(b)` |
| `kernels/` | the vertex kernel and the component kernels |
| `components/` | the components, numbered by their smallest vertex |
| `covers/` | the size of a minimum cover; the greedy cover's size and lower bound, and the generator of its random draws |

These cases fix exact results on chosen graphs, from a handful of vertices to a few hundred,
including hubs of 64 neighbors from 2D to 6D, so that every implementation's neighbor index
searches rather than scans. [`PROPERTIES.md`](PROPERTIES.md) lists what every implementation
also checks on random graphs, and [`scenarios/`](../scenarios/README.md) holds the graphs its
benchmarks run on.

## File structure

Every file has the same top level:

```json
{
  "spec_version": "0.1",
  "description": "What this file covers",
  "cases": [ ... ]
}
```

Every case has a `name` (unique within its file) and a `description`. Runners report
failures by file and case name.

## Number encoding

Exactness is the point of this suite, so **no expected or input number is a JSON
floating-point number**.

| Value | Encoding | Example |
|---|---|---|
| Vertex coordinate | decimal string with at most `decimals` places | `"0.1"`, `"-3"`, `"2.75"` |
| Predicate vector component | integer string | `"4"`, `"-1"` |
| Exact rational result | reduced `"n/d"`, or `"n"` when the denominator is 1 | `"7/4"`, `"-1/2"`, `"3"` |
| Vertex id | JSON integer, the vertex's index in `vertices` | `0` |
| Edge | pair of vertex ids, exactly as listed in `edges` | `[0, 2]` |
| Arc | pair of vertex ids, from the first to the second | `[2, 0]` |
| Segment (in violations and dead points) | pair of vertex ids, smaller first | `[0, 2]` |
| Generator state or output (64 bits) | decimal integer string | `"16294208416658607535"` |

Dead-point coordinates are exact rationals in the original units (not scaled by `10^k`).
An implementation that reports them in a fixed-precision decimal type (such as C#'s
`decimal`) compares them with the expected rational rounded the same way: to the nearest
value at full precision, ties to even.

## Graphs

```json
"graph": {
  "decimals": 1,
  "vertices": [["0", "0"], ["0.1", "0.2"], ["0.3", "0.1"]],
  "edges": [[0, 1], [1, 2]]
}
```

- The dimension is the length of each coordinate list. All vertices have the same length.
- `decimals` is the graph's fixed precision `k` (MODEL.md §8.1).
- A graph lists either `edges`, undirected, or `arcs`, directed (MODEL.md §2, M1): `[u, v]`
  is the arc from `u` to `v`, and a two-way link lists both of its arcs.

```json
"graph": {"decimals": 0, "vertices": [["0", "0"], ["4", "0"], ["8", "0"]], "arcs": [[0, 1], [1, 2], [2, 1]]}
```

## Predicate cases

All vectors are integer strings. A direction is named by its two points, start first
(MODEL.md, Notation): an object at `p` moves along `pq` (or `pr`), and `pb` points to the
beacon. P2 cases always satisfy the P1 precondition (`pq·pb > 0` and `pr·pb > 0`).

| File | Input | `expected` |
|---|---|---|
| `p1.json` | `pb`, `pq` | `true` if `pq·pb > 0` |
| `p2.json` | `pb`, `pq`, `pr` | `1` if `pq` is strictly steeper, `-1` if `pr` is, `0` on a tie |
| `p3.json` | `u`, `v`, `b` (points) | `{"t": "n/d", "region": "reach_u" \| "interior" \| "reach_v"}` |
| `angular-order.json` | `pq`, `pr` (2D, nonzero) | `-1` if `pq` comes first counterclockwise from the positive x axis, `1` if `pr` does, `0` if they point the same way (MODEL.md §7) |
| `cube-face.json` | `pq` (nonzero) | `{"axis": i, "sign": 1 \| -1}`: the face of the cube `pq` points through, axes numbered from 0 (x) (MODEL.md §7, cone k-d tree) |
| `half-space.json` | `h`, `pq`, `pb` (`pq·pb > 0`) | `true` if every direction `pr` with `h·pr ≥ 0` is strictly less steep than `pq` (MODEL.md §7, the half-space test) |

`t` appears only in P3 predicate cases, where it is the quantity under test. No fate
reports it (MODEL.md §5).

For 2D P2 cases, runners must check **both** the tangent form and the cosine form.

## Validation cases

Each case is a **valid** graph and one operation on it (MODEL.md §2, M2). The runner
builds the graph, applies the operation, and checks whether it is accepted and which
violations it reports. A rejected operation must leave the graph unchanged.

```json
{
  "name": "vertex-at-crossing",
  "graph": {"decimals": 0, "vertices": [["0","0"], ["4","4"], ["0","4"], ["4","0"]], "edges": [[0,1], [2,3]]},
  "operation": {"add_vertex": ["2", "2"]},
  "expected": {
    "accepted": false,
    "violations": [
      {"kind": "vertex_inside_segment", "vertex": 4, "segment": [0, 1]},
      {"kind": "vertex_inside_segment", "vertex": 4, "segment": [2, 3]}
    ]
  }
}
```

| Operation | Form |
|---|---|
| `add_vertex` | coordinates: `["2", "2"]` |
| `add_edge` | `[u, v]` (undirected graphs) |
| `add_arc` | `[u, v]`, the arc from `u` to `v` (directed graphs) |
| `move_vertex` | `{"vertex": v, "to": [coordinates]}` |
| `remove_edge` | `[u, v]` (undirected graphs; always accepted) |
| `remove_arc` | `[u, v]` (directed graphs; always accepted, and the arc `v→u` stays) |
| `remove_vertex` | `v` (always accepted) |

For the four link operations, `expected` also has `changed`: `false` when the edge or arc
already existed (add) or did not exist (remove). Those operations are accepted and leave
the graph unchanged, like adding to or removing from a set. In a directed graph, an arc
whose opposite arc exists lies on a segment that is already valid, so it is accepted
without checks.

For `remove_vertex`, `expected` also has `graph`: the graph after the removal (MODEL.md §2,
"Removing a vertex"), in the format above. Every vertex above the removed one has the id one
below its own, and so do the links. Runners compare its vertices in order and its links as a
set.

`violations` is every violation the operation would cause, compared as a set. A vertex
being added is referred to by the id it would get (the current vertex count). The kinds:

| Kind | Fields |
|---|---|
| `coincident_vertices` | `vertices`: two ids, ascending |
| `vertex_inside_segment` | `vertex`, `segment` (an edge's or an arc's, smaller id first) |
| `precision_exceeded` | `vertex` (reported alone: nothing else is checked) |
| `self_loop` | `edge`: the link as given (reported alone) |

Usage errors (an unknown vertex id, the wrong number of coordinates) and
implementation-specific limits (such as the C# `Int128` coordinate
limit) are tested in each implementation's own tests, not here.

## Attraction cases

```json
{
  "name": "...",
  "graph": { ... },
  "queries": [
    {
      "beacon": 0,
      "expected": {
        "attracted_vertices": [0, 1, 2],
        "paths": [ ... one entry per vertex, in vertex order ... ],
        "trees": [ ... the attraction forest, the tree of the beacon first ... ]
      }
    }
  ]
}
```

**Every field under `expected` is optional.** Runners check exactly the fields present,
so large graphs can list only the attracted set. `attracted_vertices` is compared as a
set; `paths` and `trees` are compared exactly, in order.

**End** (MODEL.md §6):

| `kind` | Other fields |
|---|---|
| `beacon` | `vertex` |
| `dead_vertex` | `vertex` (where it stops), `reason` (`"tie"` or `"no_descent"`) |
| `dead_point` | `segment`, `point` |

**Path.** `{"vertices": [...], "end": END}`, in travel order (MODEL.md §6): `vertices`
starts with the vertex itself and ends with the last vertex the object reaches; then comes
its end. A `beacon` or `dead_vertex` end is that last vertex itself; a `dead_point` end
comes after the vertex that slid into it. A `dead_point` segment has the smaller vertex id
first; in a directed graph, the two arcs of a segment share its dead point.

```json
{"vertices": [5, 3], "end": {"kind": "dead_point", "segment": [3, 4], "point": ["0", "4"]}}
{"vertices": [2, 1, 0], "end": {"kind": "beacon", "vertex": 0}}
{"vertices": [0], "end": {"kind": "beacon", "vertex": 0}}
```

**Tree.** `{"end": END, "vertices": [[v, next], ...]}`: every vertex of the tree, ascending,
with its next vertex, or `-1` where its path ends (the end's vertex itself for `beacon` and
`dead_vertex`, the endpoints that slide into it for `dead_point`).

```json
{"end": {"kind": "dead_point", "segment": [3, 4], "point": ["0", "4"]},
 "vertices": [[3, -1], [4, -1], [5, 3]]}
```

The tree of the beacon is first; the others follow in the order of their smallest vertex
(MODEL.md §6). Runners compare `trees` exactly, in order.

## Kernel cases

```json
{"name": "...", "graph": { ... },
 "expected": {"vertex_kernel": [5, 8],
              "component_kernels": [{"component": [0, 1, 2], "kernel": [0, 2]}, ...]}}
```

`component_kernels` has one entry per connected component (vertices ascending; weakly
connected, in a directed graph), listed by smallest vertex id. Runners compare it as a set of components. Both fields are optional.

## Component cases

```json
{"name": "...", "graph": { ... },
 "expected": {"components": [[0, 2, 4], [1, 3]]}}
```

The components (MODEL.md §6; weakly connected, in a directed graph), in the order of their
numbers: by their smallest vertex, each with its vertices ascending. Runners compare it
exactly, in order, and check that each vertex's component number is its position here.

## Cover cases

```json
{"name": "...", "graph": { ... }, "expected": {"cover_size": 4}}
```

`cover_size` is the size of a minimum cover (MODEL.md §6, "Cover"). A graph can have several
minimum covers, so runners check the size of the one they find, and that its beacons
attract every vertex.

`greedy-covers.json` fixes the greedy cover without a time limit (MODEL.md §9, "Greedy cover
algorithm"): its size and its lower bound. Components of at most 256 vertices get a minimum
cover, which can be any of them; larger ones follow specified steps, random draws included.
Runners also check that the beacons attract every vertex:

```json
{"name": "...", "graph": { ... }, "expected": {"cover_size": 27, "lower_bound": 21}}
```

`random-draws.json` fixes the generator of those draws, SplitMix64 (MODEL.md §9, "Random
draws"): its first outputs from a given state.

```json
{"name": "state-0", "state": "0", "expected": {"outputs": ["16294208416658607535", "7960286522194355700", ...]}}
```

## Generating the files

The JSON files are generated by [`tools/conformance/build.py`](../tools/conformance/build.py),
which holds the case definitions, from an independent exact reference
(`tools/conformance/ref.py`). To add a case, add it to `build.py`, regenerate, and review
the diff. Each expected value should also be checked by hand or against another
implementation before it is committed.

## Versioning

`spec_version` is the version of `docs/MODEL.md` the expected values follow. When the
spec changes behavior, the affected cases change in the same commit.
