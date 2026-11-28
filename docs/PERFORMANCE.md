# Performance

What the library's calls cost on the shared benchmark scenarios
([`scenarios/`](../scenarios/README.md)), from 2,000 to a million vertices, in each
implementation: C#, then Python. These are measurements on one machine, not guarantees: times
depend on the machine, the graph and the beacon. Every implementation runs the same calls on the
same scenarios, on the same machine, so their numbers can be set side by side.

## Setup

- Apple M1 Pro (8 performance and 2 efficiency cores), 32 GB of memory, macOS 26.7.
- Queries run on the frozen copy, with the index chosen by dimension (the circular order in 2D,
  the cone k-d tree from 3D), from the scenario's central beacon.
- Each time is the median of several runs after a warm-up, measured with a stopwatch: five runs,
  or three on the graphs of a million vertices, and more for the calls that take microseconds.
  Building a graph is timed once. The covers run three times, or once on the graphs of a
  million vertices.
- **C#:** .NET 10.0.6, Release build. "1 / 8 threads": sequential (no `ParallelOptions`), then
  `new ParallelOptions { MaxDegreeOfParallelism = 8 }`.
  - The 3D rows come from a later run, after commit `90a4619` made the cone k-d tree's
    half-space test cheaper: their frozen forests got 4 to 9% faster. The other rows come from
    the first run; the later run reproduced them within a few percent, except
    `king-grid-90k`'s parallel forest and beacon tree, which vary from run to run.
  - The covers table comes from a run of 2026-11-27, after `GreedyCover` gained its kernel test
    and its exact route for small components. That run reproduced the other tables within a
    few percent, except `king-grid-90k`'s parallel forest.
- **Python:** CPython 3.14.7, one thread: the pure-Python package is sequential
  ([`PYTHON-API.md`](PYTHON-API.md), "Parallelism"; why:
  [`research/python-free-threading.md`](research/python-free-threading.md)). The runs of one measurement stop once they
  add up to ten seconds, and a call of a second or more is its own warm-up, so the slowest calls
  ran once or twice. Run of 2026-11-27; the kernel table comes from a run of 2026-11-28,
  after the precomputed steps, which reproduced the earlier kernel times within 5%.

To reproduce, from the repository root:

```
python3 tools/scenarios/build.py
cd dotnet
dotnet run -c Release --project benchmarks/BeaconAttraction.Benchmarks -- report
cd ../python
uv run python benchmarks/report.py
```

The generator takes about three minutes. The C# report takes about fifteen minutes, twelve of
them for the greedy covers of the largest graphs; the Python report takes about an hour, more
than half of it for those same two covers. Either report takes scenario names to run only
those. For BenchmarkDotNet's finer statistics on the scenarios of about 100,000 vertices, on 1,
2, 4 and 8 threads, run the C# query benchmarks instead: `-- --filter '*ForestBenchmarks*'`, or `AttractionTreeBenchmarks`,
`ToFrozenBenchmarks`, `KernelBenchmarks` and `GreedyCoverBenchmarks`.

## C# and Python side by side

On one thread: C# / Python, and how many times longer Python takes.

| Scenario | Build, validated | Freeze | Forest | Beacon tree | Greedy cover |
|---|--:|--:|--:|--:|--:|
| `king-grid-90k` | 120 ms / 1.29 s (11×) | 22.5 ms / 623 ms (28×) | 25.3 ms / 411 ms (16×) | 27.3 ms / 518 ms (19×) | 37.6 ms / 584 ms (16×) |
| `random-geometric-2d-100k` | 366 ms / 3.19 s (9×) | 55.1 ms / 1.19 s (22×) | 23.5 ms / 594 ms (25×) | 10.9 ms / 159 ms (15×) | 5.68 s / 95.18 s (17×) |
| `random-geometric-3d-50k` | 178 ms / 1.46 s (8×) | 44.2 ms / 886 ms (20×) | 36.2 ms / 757 ms (21×) | 44.9 ms / 847 ms (19×) | 2.44 s / 42.57 s (17×) |
| `grid-3d-64k` | 141 ms / 2.06 s (15×) | 71.3 ms / 1.98 s (28×) | 38.5 ms / 946 ms (25×) | 53.1 ms / 1.17 s (22×) | 47.3 ms / 1.03 s (22×) |
| `directed-random-geometric-2d-100k` | 473 ms / 3.58 s (8×) | 31.4 ms / 882 ms (28×) | 21.7 ms / 574 ms (26×) | 422 µs / 3.4 ms (8×) | 5.91 s / 73.75 s (12×) |
| `king-grid-1m` | 1.95 s / 15.94 s (8×) | 256 ms / 7.12 s (28×) | 186 ms / 5.03 s (27×) | 323 ms / 6.12 s (19×) | 445 ms / 6.61 s (15×) |
| `random-geometric-2d-1m` | 7.14 s / 32.04 s (4×) | 769 ms / 13.75 s (18×) | 499 ms / 7.11 s (14×) | 18.5 ms / 195 ms (11×) | 77.52 s / 1,164.83 s (15×) |
| `grid-3d-216k` | 509 ms / 6.86 s (13×) | 237 ms / 6.79 s (29×) | 130 ms / 3.21 s (25×) | 213 ms / 3.96 s (19×) | 165 ms / 3.51 s (21×) |
| `directed-random-geometric-2d-1m` | 9.32 s / 33.83 s (4×) | 495 ms / 9.56 s (19×) | 439 ms / 6.97 s (16×) | 486 µs / 2.5 ms (5×) | 105.30 s / 877.09 s (8×) |

- **Same answers.** Every beacon tree, kernel and greedy cover has the same size in both, from
  the same algorithms and the same random draws (MODEL.md §9). Only a minimum cover stopped by
  its time limit can differ: the limit stops each search wherever it is.
- **Python takes 14 to 31 times longer to query** a frozen graph: forests, the beacon trees
  that hold most of the graph, and kernels. A beacon tree that holds a small part of the graph,
  as in the random graphs, takes 5 to 15 times longer, and a greedy cover 8 to 22 times.
- **Building and validating** takes only 4 to 15 times longer, and **freezing** 18 to 29 times:
  the exact angular sort and the tree arrangement are pure Python.
- **C# also runs on eight threads**, which makes its forests 5 to 9 times faster again (the
  C# tables below). Against those, Python's forests take 100 to 170 times longer.

## C#

### Building and querying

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

### Kernels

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

### Covers

`MinimumCover` computes a beacon tree for every vertex of a component without a kernel vertex,
then searches (MODEL.md §9). So it runs only on the scenarios of about 2,000 vertices, with its
search stopped at 10 s. `GreedyCover` runs on all of them. Like `MinimumCover`, it first
tests each component's kernel, and it covers components of at most 256 vertices exactly; the
scenarios' largest components are all larger, so they take its greedy.

| Scenario | Vertices | Links | MinimumCover 1 / 8 threads | Minimum | GreedyCover 1 / 8 threads | Greedy |
|---|--:|--:|--:|--:|--:|--:|
| `line-2k` | 2,000 | 1,999 | 239 µs / 223 µs | 1 | 242 µs / 187 µs | 1 |
| `king-grid-2k` | 2,025 | 7,831 | 519 µs / 326 µs | 1 | 498 µs / 329 µs | 1 |
| `random-geometric-2d-2k` | 2,000 | 9,587 | 1.22 s / 422 ms | 4 | 54.0 ms / 10.8 ms | 5 |
| `directed-random-geometric-2d-2k` | 2,000 | 12,800 | 10.00 s / 10.00 s | 15 (≥ 12) | 53.4 ms / 17.0 ms | 19 |
| `king-grid-90k` | 90,000 | 358,102 | — | — | 37.6 ms / 10.1 ms | 1 |
| `random-geometric-2d-100k` | 100,000 | 497,421 | — | — | 5.68 s / 1.14 s | 59 |
| `random-geometric-3d-50k` | 50,000 | 381,989 | — | — | 2.44 s / 487 ms | 3 |
| `grid-3d-64k` | 64,000 | 789,516 | — | — | 47.3 ms / 14.3 ms | 1 |
| `directed-random-geometric-2d-100k` | 100,000 | 663,816 | — | — | 5.91 s / 1.42 s | 494 |
| `king-grid-1m` | 1,000,000 | 3,992,906 | — | — | 445 ms / 133 ms | 1 |
| `random-geometric-2d-1m` | 1,000,000 | 4,992,301 | — | — | 77.52 s / 18.49 s | 417 |
| `grid-3d-216k` | 216,000 | 2,711,876 | — | — | 165 ms / 53.6 ms | 1 |
| `directed-random-geometric-2d-1m` | 1,000,000 | 6,655,994 | — | — | 105.30 s / 25.84 s | 4,569 |

- **MinimumCover:** `MinimumCover(TimeSpan.FromSeconds(10))`. "15 (≥ 12)": the search stopped
  at the limit with a cover of 15 beacons, and a minimum cover has at least 12.
- **Runs:** the median of three, or a single run on the graphs of a million vertices.
- **Minimum, Greedy:** the number of beacons.

### What the numbers say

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
- **A kernel vertex makes either cover quick.** Both covers start with the early-exit test, so
  the line and the grid of 2,000 vertices take under a millisecond, and the grids of up to a
  million vertices take 10 to 133 ms on eight threads with `GreedyCover`, for their single
  beacon.
- **Without a kernel vertex, the minimum cover is costly.** On the 2D random graph of 2,000
  vertices, `MinimumCover` computes 2,000 trees and then searches: 1.2 s for 4 beacons, where
  `GreedyCover` takes 51 ms for 5. On its directed copy the search had not finished after
  10 s (15 beacons found, at least 12 needed); the greedy cover has 19, in 55 ms.
- **The greedy cover reaches a million vertices.** The random graphs, which have no kernel
  vertex, need from 3 to 4,569 beacons: 0.5 to 1.4 s at 50,000 to 100,000 vertices on eight
  threads, and 18 to 26 s at a million. Eight threads make it 4 to 5 times faster than one
  there, and 3 to 4 times on the grids.

## Python

The calls are those of the C# tables, under their Python names.

### Building and querying

| Scenario | Vertices | Links | Build, validated | to_frozen | Forest | Beacon tree | Tree size | Path | is_in_kernel | Forest, mutable |
|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|
| `king-grid-90k` | 90,000 | 358,102 | 1.29 s | 623 ms | 411 ms | 518 ms | 90,000 | 569 µs | 387 ms | 676 ms |
| `random-geometric-2d-100k` | 100,000 | 497,421 | 3.19 s | 1.19 s | 594 ms | 159 ms | 18,997 | 70 µs | 1 µs | 1.18 s |
| `random-geometric-3d-50k` | 50,000 | 381,989 | 1.46 s | 886 ms | 757 ms | 847 ms | 41,858 | 183 µs | 7 µs | 965 ms |
| `grid-3d-64k` | 64,000 | 789,516 | 2.06 s | 1.98 s | 946 ms | 1.17 s | 64,000 | 249 µs | 947 ms | 1.62 s |
| `directed-random-geometric-2d-100k` | 100,000 | 663,816 | 3.58 s | 882 ms | 574 ms | 3.4 ms | 479 | 58 µs | 1 µs | 845 ms |
| `king-grid-1m` | 1,000,000 | 3,992,906 | 15.94 s | 7.12 s | 5.03 s | 6.12 s | 999,161 | 1.6 ms | 1.41 s | 7.88 s |
| `random-geometric-2d-1m` | 1,000,000 | 4,992,301 | 32.04 s | 13.75 s | 7.11 s | 195 ms | 22,414 | 72 µs | 1 µs | 13.07 s |
| `grid-3d-216k` | 216,000 | 2,711,876 | 6.86 s | 6.79 s | 3.21 s | 3.96 s | 216,000 | 188 µs | 3.15 s | 5.38 s |
| `directed-random-geometric-2d-1m` | 1,000,000 | 6,655,994 | 33.83 s | 9.56 s | 6.97 s | 2.5 ms | 361 | 87 µs | 1 µs | 10.18 s |

### Kernels

| Scenario | Vertices | Links | kernel | Kernel size | is_in_kernel | Precomputed: to_frozen | Precomputed: kernel |
|---|--:|--:|--:|--:|--:|--:|--:|
| `line-2k` | 2,000 | 1,999 | 9.00 s | 2,000 | 4.5 ms | 9.46 s | 466 ms |
| `king-grid-2k` | 2,025 | 7,831 | 15.90 s | 1,610 | 8.8 ms | 18.52 s | 403 ms |
| `random-geometric-2d-2k` | 2,000 | 9,587 | 4.6 ms | 0 | 1.8 µs | 20.26 s | 1.5 ms |
| `directed-random-geometric-2d-2k` | 2,000 | 12,800 | 2.0 ms | 0 | 1.2 µs | 17.71 s | 2.1 ms |

- **Precomputed:** `to_frozen(index=NeighborIndexKind.PRECOMPUTED)` computes every vertex's
  step toward every beacon once (4·V² bytes, one run), and the kernel then looks them up.

### Covers

| Scenario | Vertices | Links | minimum_cover | Minimum | greedy_cover | Greedy |
|---|--:|--:|--:|--:|--:|--:|
| `line-2k` | 2,000 | 1,999 | 4.7 ms | 1 | 4.7 ms | 1 |
| `king-grid-2k` | 2,025 | 7,831 | 9.1 ms | 1 | 9.1 ms | 1 |
| `random-geometric-2d-2k` | 2,000 | 9,587 | 19.70 s | 4 (≥ 2) | 735 ms | 5 |
| `directed-random-geometric-2d-2k` | 2,000 | 12,800 | 10.00 s | 16 (≥ 12) | 850 ms | 19 |
| `king-grid-90k` | 90,000 | 358,102 | — | — | 584 ms | 1 |
| `random-geometric-2d-100k` | 100,000 | 497,421 | — | — | 95.18 s | 59 |
| `random-geometric-3d-50k` | 50,000 | 381,989 | — | — | 42.57 s | 3 |
| `grid-3d-64k` | 64,000 | 789,516 | — | — | 1.03 s | 1 |
| `directed-random-geometric-2d-100k` | 100,000 | 663,816 | — | — | 73.75 s | 494 |
| `king-grid-1m` | 1,000,000 | 3,992,906 | — | — | 6.61 s | 1 |
| `random-geometric-2d-1m` | 1,000,000 | 4,992,301 | — | — | 1,164.83 s | 417 |
| `grid-3d-216k` | 216,000 | 2,711,876 | — | — | 3.51 s | 1 |
| `directed-random-geometric-2d-1m` | 1,000,000 | 6,655,994 | — | — | 877.09 s | 4,569 |

- **minimum_cover:** `minimum_cover(time_limit=10)`. "4 (≥ 2)": the search stopped at the
  limit with a cover of 4 beacons, and a minimum cover has at least 2. On
  `random-geometric-2d-2k`, the 2,000 attracted sets take 15.6 s and the reductions 3.9 s, so
  the limit has passed before the search begins: the call returns the search's starting cover
  after 19.7 s. Without a limit, the search then takes 0.35 s and proves 4 minimum.

### What the numbers say

- **A million vertices works, at Python's pace.** Building and validating a graph of a million
  vertices takes 16 to 34 seconds, freezing it 7 to 14 s, and its forest 5 to 7 s.
- **Freeze a graph before querying it often.** The frozen copy's forest is 1.3 to 2.0 times
  faster than the mutable graph's, and freezing costs what two to four forests save.
- **A path costs 58 µs to 1.6 ms.** `is_in_kernel(b)` takes a microsecond or a few in the random
  graphs, where it stops at once, and 0.4 to 3.2 s on the grids, where `b` attracts nearly
  every vertex.
- **Kernels grow with V².** At 2,000 vertices, a kernel that holds most of the graph takes 9 to
  16 s; an empty one comes back in a few milliseconds.
- **Precomputed steps make such a kernel 19 to 40 times faster:** 0.4 to 0.5 s instead of 9 to
  16 s. Building them takes 9 to 20 s, about what one such kernel costs, so they pay off from
  the second kernel query on the same graph. Where every candidate fails at its first
  witnesses, as in the random graphs, the kernel takes milliseconds on either copy, and the 18
  to 20 s of building are lost.
- **A kernel vertex makes either cover quick:** 5 to 9 ms at 2,000 vertices, and 0.6 to 6.6 s
  with `greedy_cover` on the grids of up to a million vertices, for their single beacon.
- **Without a kernel vertex, the minimum cover is costly** even before its search: 19.7 s on
  the 2D random graph of 2,000 vertices, where `greedy_cover` takes 0.7 s for 5 beacons. On its
  directed copy the search had not finished after 10 s (16 beacons found, at least 12 needed);
  the greedy cover has 19, in 0.85 s.
- **The greedy cover reaches a million vertices, slowly.** The random graphs need from 3 to
  4,569 beacons: 43 to 95 s at 50,000 to 100,000 vertices, and 15 to 19 minutes at a million.
