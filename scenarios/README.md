# Benchmark scenarios

Graphs that every implementation's benchmarks run on, so their numbers compare across
languages. The conformance suite (`conformance/`) fixes what the results are; the scenarios
fix what is measured. The C# numbers on them are in [`docs/PERFORMANCE.md`](../docs/PERFORMANCE.md).

## Generating them

```
python3 tools/scenarios/build.py
```

From the repository root, with Python 3.8 or later and no packages. It writes every graph into
`scenarios/graphs/` (about 400 MB, not committed, so this is needed once per checkout) and
checks each file against the checksum in `catalog.json`. It takes about three minutes; the
three graphs of a million vertices take most of it. `--only NAME …` generates or checks the
named scenarios only.

Every graph comes from a fixed seed through SplitMix64, with integer arithmetic only (π enters
the random geometric graphs' radius as a 30-digit fraction). So the same command writes the
same bytes on every machine, and the checksums prove it: a mismatch stops the generator.

## Files

`catalog.json` lists every scenario: its name and description, dimension, whether it is
directed, its numbers of vertices and links, its beacons, its size in bytes, and the SHA-256
of its file. It is committed.

`graphs/NAME.json` holds one scenario:

```json
{"name": "king-grid-90k", "description": "…",
 "graph": {"decimals": 0, "vertices": [["3", "-2"], …], "edges": [[0, 1], …]},
 "beacons": [45150, …]}
```

The graph is in the conformance format (`conformance/README.md`, "Graphs"): coordinates as
decimal strings (whole numbers here), and `edges`, or `arcs` for a directed graph. The
beacons are the central vertex first, then seven random vertices.

## Running a benchmark on a scenario

1. Read the file and check its SHA-256 against the catalog.
2. Build the graph: every vertex first, then every link. In that order no vertex is checked
   against the segments, which costs `O(E)` per vertex (MODEL.md §2, "Validation"). The
   catalog's graphs are valid, so a benchmark that measures queries only may skip
   validation.
3. Make the read-only copy that queries run on, where the implementation has one.
4. Query from the beacons: forests and trees from the central beacon; kernels only on the
   scenarios of about 2,000 vertices, since a kernel costs up to V² steps.

## The scenarios

| Scenario | Kind | Vertices | Links | File | What it is |
|---|---|--:|--:|--:|---|
| `line-2k` | 2D | 2,000 | 1,999 | 0.0 MB | 2,000 points on a line, joined in order: every vertex is in the kernel. |
| `king-grid-2k` | 2D | 2,025 | 7,831 | 0.1 MB | A 45 × 45 jittered king's grid. |
| `random-geometric-2d-2k` | 2D | 2,000 | 9,587 | 0.1 MB | 2,000 random points in 2D, average degree 10. |
| `directed-random-geometric-2d-2k` | 2D, directed | 2,000 | 12,800 | 0.2 MB | The 2,000-point random geometric graph, each edge one-way or two-way. |
| `king-grid-90k` | 2D | 90,000 | 358,102 | 6.3 MB | A 300 × 300 jittered king's grid. |
| `grid-3d-64k` | 3D | 64,000 | 789,516 | 12.0 MB | A 40³ grid, each point joined to its 26 neighbors. |
| `random-geometric-2d-100k` | 2D | 100,000 | 497,421 | 8.8 MB | 100,000 random points in 2D, average degree 10. |
| `random-geometric-2d-sparse-100k` | 2D | 100,000 | 149,489 | 4.0 MB | 100,000 random points in 2D, average degree 3: many small trees. |
| `random-geometric-3d-50k` | 3D | 50,000 | 381,989 | 6.6 MB | 50,000 random points in 3D, average degree 16: the cone k-d tree on irregular directions. |
| `cycle-100k` | 2D | 100,000 | 100,000 | 3.5 MB | 100,000 points on a circle, joined in order: one long, narrow tree. |
| `directed-king-grid-90k` | 2D, directed | 90,000 | 477,672 | 7.9 MB | The 300 × 300 king's grid, each edge one-way or two-way. |
| `directed-random-geometric-2d-100k` | 2D, directed | 100,000 | 663,816 | 11.1 MB | The 100,000-point random geometric graph, each edge one-way or two-way. |
| `king-grid-1m` | 2D | 1,000,000 | 3,992,906 | 78.8 MB | A 1,000 × 1,000 jittered king's grid. |
| `random-geometric-2d-1m` | 2D | 1,000,000 | 4,992,301 | 98.5 MB | 1,000,000 random points in 2D, average degree 10. |
| `grid-3d-216k` | 3D | 216,000 | 2,711,876 | 44.8 MB | A 60³ grid, each point joined to its 26 neighbors. |
| `directed-random-geometric-2d-1m` | 2D, directed | 1,000,000 | 6,655,994 | 124.8 MB | The 1,000,000-point random geometric graph, each edge one-way or two-way. |

They come in three sizes: about 2,000 vertices for kernels, about 100,000 for the query
benchmarks, and up to a million for the numbers published for users.

## The families

Integer coordinates; no two vertices share a position, and no vertex lies inside an edge
(MODEL.md §2, M2): an edge that would hold one is left out.

- **King's grid.** Points spaced 10 apart, each moved by up to 3 per axis, joined to their 8
  neighbors. Many directions and dead points; the beacon at the center attracts most of it.
- **3D grid.** Points spaced 10 apart, joined to their 26 neighbors: more than 12 neighbors
  per vertex, so a frozen copy searches the cone k-d tree.
- **Random geometric.** Random points of [0, 10⁶]^d, each joined to every point within the
  radius that gives the average degree.
- **Cycle.** Points on a circle of radius 10⁶ from its rational parametrization, joined in
  order: one long, narrow attracted tree, which parallel work cannot widen.
- **Line.** Points on the x axis joined in order: every vertex is in the kernel.
- **Directed.** An undirected scenario with each edge as one arc either way or as both arcs,
  with equal chances.

## Adding or changing a scenario

Add it to `SCENARIOS_DEFS` in `tools/scenarios/build.py`, run the generator, and commit the
catalog. Changing an existing scenario changes its checksum, so the generator refuses until it
runs with `--update`; numbers published for the old graph then no longer apply.
