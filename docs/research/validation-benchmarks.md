# Validation benchmarks

Research note, November 2026. It is not part of the specification. It measures the cost of
validating each graph edit (MODEL.md §2, "Validation") before and after the faster
validation: a hash set of the positions, the lattice points of an edge, and a list of the
edges of the validator's own.

**Status: applied (2026-11-21).**

## 1. Setup

- **Machine:** Apple M1 Pro, 8 performance and 2 efficiency cores, .NET 10, Arm64, Release.
- **Tool:** BenchmarkDotNet, default job (its own process per benchmark), with the memory
  diagnoser. Timings are means; every error (half the 99.9% confidence interval) is under
  2% of its mean.
- **Code:** `ValidationBenchmarks` in `dotnet/benchmarks/BeaconAttraction.Benchmarks`. It
  uses only the public API, so the same file runs on any version of the library.
- **Graph:** a side × side king's grid (each point joined to its 8 neighbors) at whole
  coordinates, one decimal, validated. No point lies inside an edge, so every edit is
  accepted. Every edge's direction is `(1,0)`, `(0,1)` or `(1,±1)`, so `m = 1`: no edge has
  a lattice point inside it, the best case for the lattice.
- **Benchmarks:**
  - *Vertices first:* every vertex, then every edge.
  - *Grown:* vertex by vertex in row order, each joined to its earlier neighbors as it is
    added (left and the three above).
  - *Two moves:* the center vertex moved off the grid, to `(c + 0.3, c + 0.1)`, and back.
- **Versions:**
  - `main`: every check scans (`LinearScanValidator`).
  - *Hash + lattice:* coincident vertices found by a hash set of the positions, and the
    vertices inside a new edge by its lattice points. The vertex against every edge
    still went through the graph's `Edges`, which walks every vertex's neighbors.
  - *Edge list:* as above, with the edges kept in a list of the validator's own.

The 30 × 30 grid has 900 vertices and 3,422 edges; the 100 × 100 grid, 10,000 vertices
and 39,402 edges.

## 2. Results

| King's grid | `main` | Hash + lattice | Edge list | Edge list vs `main` |
|---|---:|---:|---:|---:|
| Vertices first, 30 × 30 | 18.9 ms | 1.39 ms | 0.51 ms | 37× |
| Vertices first, 100 × 100 | 2,253 ms | 142 ms | 9.0 ms | 250× |
| Grown, 30 × 30 | 30.4 ms | 21.1 ms | 9.7 ms | 3.1× |
| Grown, 100 × 100 | 3,785 ms | 2,638 ms | 1,169 ms | 3.2× |
| Two moves, 30 × 30 | 177 µs | 96 µs | 44 µs | 4.0× |
| Two moves, 100 × 100 | 2,129 µs | 1,145 µs | 470 µs | 4.5× |

Memory allocated by a build of the 100 × 100 grid: 7.3 MB on `main`, 9.1 MB with the hash
and the lattice, 13.0 MB with the edge list (the list and the hash table of the 39,402
edges, with their growth).

## 3. Findings

1. **On `main`, every vertex–edge pair is tested once,** when the later of the two is
   added: `V·E` tests in either order (about 394 million for the 100 × 100 grid, plus 50
   million position comparisons). Both orders take seconds.
2. **The hash set and the lattice remove the tests made when an edge is added.** Vertices
   first, those are all of them, but the build stayed quadratic: 11× the vertices cost
   102× the time. Each new vertex went through `Edges`, which walks the neighbors of every
   vertex, so adding a vertex cost `O(V + E)`, not `O(E)`. With no edges yet, that is still
   one visit per earlier vertex: about 50 million for 10,000 vertices.
3. **The edge list makes adding a vertex `O(E)`.** Vertices first, the build is now close
   to linear: 11× the vertices cost 18× the time. The scan reads a plain array, so each
   edge costs about 6 ns (a move on the 100 × 100 grid: 235 µs for 39,402 edges), against
   about 15 ns through `Edges`, which visits each edge from both ends, through an iterator
   and an interface call.
4. **Grown graphs stay quadratic,** about 3× faster than `main`. Each new vertex is still
   tested against every edge so far (about 196 million tests for the 100 × 100 grid). A
   spatial index over the edges would remove them; TODO.md keeps the power-of-two grid for
   when a real need appears.

## 4. Reproducing

From `dotnet/`:

```sh
dotnet run -c Release --project benchmarks/BeaconAttraction.Benchmarks -- --filter '*ValidationBenchmarks*'
```

To measure an older version, check it out in a separate worktree (`git worktree add
--detach <folder> <commit>`), copy `ValidationBenchmarks.cs` into its benchmarks project,
and run the same command there.
