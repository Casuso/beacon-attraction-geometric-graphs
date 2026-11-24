# Performance

What the C# library's calls cost on the shared benchmark scenarios
([`scenarios/`](../scenarios/README.md)), from 2,000 to a million vertices. These are
measurements on one machine, not guarantees: times depend on the machine, the graph and the
beacon. Every implementation is measured on the same scenarios, so its numbers can be set next
to these.

## Setup

- Apple M1 Pro (8 performance and 2 efficiency cores), 32 GB of memory, macOS 26.7, .NET
  10.0.6, Release build.
- Each time is the median of several runs after a warm-up, measured with a stopwatch: five
  runs, or three on the graphs of a million vertices, and more for the calls that take
  microseconds. Building a graph is timed once, after one warm-up build.
- "1 / 8 threads": sequential (no `ParallelOptions`), then
  `new ParallelOptions { MaxDegreeOfParallelism = 8 }`.
- Queries run on the frozen copy (`ToFrozen()`, with the index chosen by dimension: the
  circular order in 2D, the cone k-d tree in 3D), from the scenario's central beacon.
- The 3D rows come from a later run, after commit `90a4619` made the cone k-d tree's
  half-space test cheaper: their frozen forests got 4 to 9% faster. The other rows come from
  the first run; the later run reproduced them within a few percent, except
  `king-grid-90k`'s parallel forest and beacon tree, which vary from run to run.

To reproduce, from the repository root:

```
python3 tools/scenarios/build.py
cd dotnet
dotnet run -c Release --project benchmarks/BeaconAttraction.Benchmarks -- report
```

The generator takes about three minutes and the report about two and a half. For
BenchmarkDotNet's finer statistics on the scenarios of about 100,000 vertices, on 1, 2, 4
and 8 threads, run the query benchmarks instead: `-- --filter '*ForestBenchmarks*'`, or
`AttractionTreeBenchmarks`, `ToFrozenBenchmarks` and `KernelBenchmarks`.

## Building and querying

| Scenario | Vertices | Links | Build, validated | ToFrozen 1 / 8 threads | Forest 1 / 8 | Beacon tree 1 / 8 | Tree size | Path | IsInKernel | Forest, mutable |
|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|
| `king-grid-90k` | 90,000 | 358,102 | 120 ms | 22.5 ms / 10.7 ms | 25.3 ms / 2.8 ms | 27.3 ms / 7.5 ms | 90,000 | 52 µs | 16.6 ms | 32.5 ms |
| `random-geometric-2d-100k` | 100,000 | 497,421 | 366 ms | 55.1 ms / 13.4 ms | 23.5 ms / 4.5 ms | 10.9 ms / 10.3 ms | 18,997 | 12 µs | 1.6 µs | 64.7 ms |
| `random-geometric-3d-50k` | 50,000 | 381,989 | 178 ms | 44.2 ms / 12.4 ms | 36.2 ms / 5.4 ms | 44.9 ms / 7.8 ms | 41,858 | 9.9 µs | 1.2 µs | 51.4 ms |
| `grid-3d-64k` | 64,000 | 789,516 | 141 ms | 71.3 ms / 24.1 ms | 38.5 ms / 5.6 ms | 53.1 ms / 7.8 ms | 64,000 | 15 µs | 39.7 ms | 67.9 ms |
| `directed-random-geometric-2d-100k` | 100,000 | 663,816 | 473 ms | 31.4 ms / 10.6 ms | 21.7 ms / 4.3 ms | 422 µs / 491 µs | 479 | 15 µs | 2.5 µs | 44.8 ms |
| `king-grid-1m` | 1,000,000 | 3,992,906 | 1.95 s | 256 ms / 82.1 ms | 186 ms / 31.4 ms | 323 ms / 51.9 ms | 999,161 | 113 µs | 73.7 ms | 356 ms |
| `random-geometric-2d-1m` | 1,000,000 | 4,992,301 | 7.14 s | 769 ms / 170 ms | 499 ms / 70.8 ms | 18.5 ms / 18.3 ms | 22,414 | 26 µs | 1.8 µs | 1.46 s |
| `grid-3d-216k` | 216,000 | 2,711,876 | 509 ms | 237 ms / 79.8 ms | 130 ms / 18.7 ms | 213 ms / 25.4 ms | 216,000 | 26 µs | 134 ms | 231 ms |
| `directed-random-geometric-2d-1m` | 1,000,000 | 6,655,994 | 9.32 s | 495 ms / 170 ms | 439 ms / 68.0 ms | 486 µs / 497 µs | 361 | 33 µs | 2.9 µs | 1.07 s |

- **Build, validated:** `AddVertex` for every vertex, then `AddEdge` or `AddArc` for every
  link, with validation on (MODEL.md §2). The vertices go first: a vertex added before any
  link has no segment to be checked against.
- **ToFrozen:** the immutable copy and its index.
- **Forest:** `AttractionForest(b)`, the end of every vertex.
- **Beacon tree:** `AttractionBeaconTree(b)`, the attracted set, whose size is in **Tree size**.
- **Path:** `AttractionPath(b, v)` for one vertex.
- **IsInKernel:** `IsInKernel(b)`, which stops at the first vertex that fails.
- **Forest, mutable:** the forest on the mutable graph, which scans every neighbor of every
  vertex instead of searching an index.

## Kernels

A kernel costs up to V² steps (MODEL.md §9), so these scenarios have about 2,000 vertices.

| Scenario | Vertices | Links | Kernel 1 / 8 threads | Kernel size | IsInKernel | Precomputed: ToFrozen 8 threads | Precomputed: Kernel 1 / 8 |
|---|--:|--:|--:|--:|--:|--:|--:|
| `line-2k` | 2,000 | 1,999 | 285 ms / 38.7 ms | 2,000 | 151 µs | 55.4 ms | 16.9 ms / 2.4 ms |
| `king-grid-2k` | 2,025 | 7,831 | 634 ms / 88.3 ms | 1,610 | 377 µs | 116 ms | 7.9 ms / 1.2 ms |
| `random-geometric-2d-2k` | 2,000 | 9,587 | 242 µs / 219 µs | 0 | 0.4 µs | 116 ms | 150 µs / 165 µs |
| `directed-random-geometric-2d-2k` | 2,000 | 12,800 | 380 µs / 356 µs | 0 | 0.2 µs | 105 ms | 363 µs / 339 µs |

- **Kernel:** `Kernel()`, and the number of vertices in it.
- **IsInKernel:** for the central beacon.
- **Precomputed:** `ToFrozen(NeighborIndexKind.Precomputed)` computes every vertex's step
  toward every beacon once (4·V² bytes), and the kernel then looks them up.

## What the numbers say

- **A million vertices is routine.** Building and validating a graph of a million vertices
  takes 2 to 9 seconds, with 4 to 6.7 million links. Freezing it takes a quarter to three
  quarters of a second on one thread, under 0.2 s on eight. Its forest then takes 0.2 to
  0.5 s on one thread, and under 0.1 s on eight.
- **Freeze a graph before querying it often.** The frozen copy's forest is 1.3 to 2.9 times
  faster than the mutable graph's, and freezing on one thread costs what one to three
  forests save.
- **Forests parallelize well:** 5 to 9 times faster on eight threads.
- **A beacon tree gains from threads when it holds most of the graph.** The grids' trees and
  the 3D random graph's, 84% of their graph or more, run 3.5 to 8.5 times faster on eight
  threads. The other trees, a fifth of their graph or less, gain nothing, and take under
  20 ms anyway.
- **A path costs 10 to 113 µs.** `IsInKernel(b)` stops at the first vertex that `b` does not
  attract: a few microseconds in the random graphs. When `b` attracts most of the graph, as
  at a grid's center, it walks from nearly every vertex: 17 to 134 ms on the grids.
- **Kernels grow with V².** At 2,000 vertices, a kernel that holds most of the graph takes
  0.3 to 0.6 s on one thread, or 40 to 90 ms on eight. An empty kernel, as in the random
  graphs, comes back in under half a millisecond.
- **Precomputed steps make such a kernel 17 to 80 times faster.** Building them takes 55 to
  116 ms on eight threads, more than one kernel costs there, so they pay off when a graph
  with a costly kernel answers several kernel queries.
