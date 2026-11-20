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
- Edges are undirected.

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
      {"kind": "vertex_inside_edge", "vertex": 4, "edge": [0, 1]},
      {"kind": "vertex_inside_edge", "vertex": 4, "edge": [2, 3]}
    ]
  }
}
```

| Operation | Form |
|---|---|
| `add_vertex` | coordinates: `["2", "2"]` |
| `add_edge` | `[u, v]` |
| `move_vertex` | `{"vertex": v, "to": [coordinates]}` |
| `remove_edge` | `[u, v]` (always accepted) |

For `add_edge` and `remove_edge`, `expected` also has `changed`: `false` when the edge
already existed (add) or did not exist (remove). Those operations are accepted and leave
the graph unchanged, like adding to or removing from a set.

`violations` is every violation the operation would cause, compared as a set. A vertex
being added is referred to by the id it would get (the current vertex count). The kinds:

| Kind | Fields |
|---|---|
| `coincident_vertices` | `vertices`: two ids, ascending |
| `vertex_inside_edge` | `vertex`, `edge` |
| `precision_exceeded` | `vertex` (reported alone: nothing else is checked) |
| `self_loop` | `edge` (reported alone) |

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
| `dead_point` | `edge`, `point` |

**Path.** `{"end": END, "vertices": [...]}`, read from the root like a branch of its tree
(MODEL.md §6): `vertices` goes from the end back to the vertex itself, so the vertex is
last. A `beacon` or `dead_vertex` end is not repeated in `vertices`; after a `dead_point`
comes the vertex the object left. A `dead_point` edge has the smaller vertex id first.

```json
{"end": {"kind": "dead_point", "edge": [3, 4], "point": ["0", "4"]}, "vertices": [3, 5]}
{"end": {"kind": "beacon", "vertex": 0}, "vertices": [1, 2]}
{"end": {"kind": "beacon", "vertex": 0}, "vertices": []}
```

**Tree.** `{"end": END, "children": [NODE, ...]}`, where `children` are the children of
the root and a node is `{"vertex": v, "children": [NODE, ...]}`. Children are in ascending
vertex id. For `beacon` and `dead_vertex` the root is the end's vertex itself; for
`dead_point` the root is the point.

```json
{"end": {"kind": "dead_point", "edge": [3, 4], "point": ["0", "4"]},
 "children": [{"vertex": 3, "children": [{"vertex": 5, "children": []}]},
              {"vertex": 4, "children": []}]}
```

The tree of the beacon is first. The order of the other trees is not specified: runners
compare them without regard to order (the generator happens to list them by smallest vertex
id).

## Kernel cases

```json
{"name": "...", "graph": { ... },
 "expected": {"vertex_kernel": [5, 8],
              "component_kernels": [{"component": [0, 1, 2], "kernel": [0, 2]}, ...]}}
```

`component_kernels` has one entry per connected component (vertices ascending), listed by
smallest vertex id. Runners compare it as a set of components. Both fields are optional.

## Generating the files

The JSON files are generated by [`tools/conformance/build.py`](../tools/conformance/build.py),
which holds the case definitions, from an independent exact reference
(`tools/conformance/ref.py`). To add a case, add it to `build.py`, regenerate, and review
the diff. Each expected value should also be checked by hand or against another
implementation before it is committed.

## Versioning

`spec_version` is the version of `docs/MODEL.md` the expected values follow. When the
spec changes behavior, the affected cases change in the same commit.
