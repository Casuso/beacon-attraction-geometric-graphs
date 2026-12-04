# Plan

Library for **beacon attraction in geometric graphs**, inspired by the author's MSc thesis.
Published on GitHub. C# is the first implementation; a pure Python implementation and a Rust
implementation follow. Every implementation passes the same conformance suite and is measured
on the same benchmark scenarios.

The model is specified in [`docs/MODEL.md`](docs/MODEL.md). Open questions are in
[`TODO.md`](TODO.md).

## Principles

1. **Spec first.** Behavior is defined in `docs/MODEL.md` before it is coded.
2. **Exact decisions.** No floating-point arithmetic in any predicate or decision.
3. **Conformance suite.** Every behavior gets a language-neutral JSON case in
   `conformance/`. Every implementation must pass all of them.
4. **One implementation at a time.** Finish C# v1 before starting Python.
5. **Discuss before coding.** Each phase starts with a design discussion.
6. **Shared scenarios.** Tests and benchmarks use the same graphs in every language: the
   conformance suite and its property list for correctness, `scenarios/` for performance.

## Repository layout

```
beacon-attraction-geometric-graphs/
├── README.md
├── PLAN.md                    # this file
├── TODO.md                    # open questions and pending decisions
├── CLAUDE.md                  # conventions for working in this repo
├── docs/
│   ├── MODEL.md               # the specification
│   ├── CSHARP-API.md          # the C# API design
│   ├── PYTHON-API.md          # the Python API design
│   ├── RUST-API.md            # the Rust API design
│   ├── PERFORMANCE.md         # what the calls cost, in every language, for users
│   ├── WEB.md                 # the web playground's design
│   ├── research/              # research notes (not part of the spec)
│   └── explainer/             # interactive explainer of the predicates (HTML)
├── conformance/               # language-neutral JSON test cases
│   ├── PROPERTIES.md          # the properties every implementation tests on random graphs
│   ├── predicates/
│   ├── validation/
│   ├── attraction/
│   └── kernels/
├── scenarios/                 # language-neutral benchmark graphs: the catalog (graphs generated)
├── tools/
│   ├── conformance/           # exact reference and generator of the JSON cases
│   ├── scenarios/             # generator of the scenario graphs
│   └── research/              # research prototypes and measurements
├── dotnet/                    # C# implementation (first)
│   ├── BeaconAttraction.slnx
│   ├── global.json            # SDK 10.0.x
│   ├── Directory.Build.props  # shared build settings
│   ├── Directory.Packages.props  # central package versions
│   ├── .editorconfig
│   ├── src/BeaconAttraction/
│   ├── tests/BeaconAttraction.Tests/       # Unit/, Properties/, Conformance/
│   └── benchmarks/BeaconAttraction.Benchmarks/  # Scenarios/, Queries/, Report/, Tuning/
├── python/                    # pure Python implementation
├── rust/                      # Rust implementation
├── web/                       # the web playground (docs/WEB.md): a static page over the Rust crate
│   ├── engine/                # the wrapper crate, compiled to WebAssembly
│   ├── site/                  # the page: HTML, CSS and ES modules
│   └── build.py               # builds the engine and the examples (not committed)
├── .github/workflows/         # CI: one workflow per language, the repository's checks, the site
└── beacon-attraction-geometric-graphs.code-workspace
```

## Phases

### Phase 0: Foundations (no code)
- [x] Agree on the attraction model, rules R1–R9 and predicates P1–P3.
- [x] Agree on the numeric representation (fixed decimals, `Int128` + `BigInteger`).
- [x] Choose languages and order: C# first, pure Python later.
- [x] Write `docs/MODEL.md`.
- [x] Decide the edge cases v1 must handle (validity rule, rejection, optional
      validation, degenerate graphs).
- [x] Define the conformance JSON format (`conformance/README.md`) and write the first
      cases: predicates, validation, attraction and kernels.
- [x] Repository name: `beacon-attraction-geometric-graphs`.
- [x] Package names and license: MIT; `BeaconAttraction` (NuGet), `beacon-attraction`
      (PyPI, crates.io). Decided in Phase 4.

### Phase 1: C# design (discussion)
- [x] Public API sketch ([`docs/CSHARP-API.md`](docs/CSHARP-API.md)): graph lifecycle,
      coordinate input, errors, operations, attraction, kernel, parallel execution.
- [x] Mutable graph vs. immutable graph: mutable, validated per operation, with an
      immutable copy, `ToFrozen()` → `FrozenGeometricGraph`
      ([`docs/CSHARP-API.md`](docs/CSHARP-API.md)).
- [x] Result types: `AttractionPath`, `AttractionBeaconTree`, `AttractionForest`; dead points
      as `decimal` coordinates, exact value internal, no `t`
      ([`docs/CSHARP-API.md`](docs/CSHARP-API.md)).
- [x] Kernel: `Kernel()` (a list), `IsInKernel(b)`, `ComponentKernel(v)` and
      `IsInComponentKernel(b)`, by the early-exit test
      (MODEL.md §6, result 3).
- [x] Internal numeric layer: scaled `Int128` storage (permanent), generic predicates
      over `IBinaryInteger<T>`, checked arithmetic, reference mode. The `Int128` or
      `BigInteger` path is chosen per evaluation, never by changing storage; in practice
      from the graph's tracked maximum coordinate difference, once per query.
- [x] Neighbor index: linear scan (mutable graph, any dimension); 2D circular-sorted
      (frozen copy). Higher dimensions: see `TODO.md`.
- [x] Tooling:
      - .NET 10 (LTS), target `net10.0` only; `global.json` pins SDK 10.0.x.
      - `BeaconAttraction.slnx`; `Directory.Build.props` (nullable, warnings as errors,
        latest language version, .NET analyzers at the recommended level, deterministic);
        central package management; `.editorconfig` checked with `dotnet format`.
      - One test project with xUnit v3: unit tests, CsCheck property tests, and the
        conformance runner (`System.Text.Json`, one test per case, tagged `Conformance`).
      - BenchmarkDotNet, reusing the research graph families.
      - Coverage with Microsoft's built-in tool, reported, not enforced.

### Phase 2: C# implementation, v1
- [x] Projects: solution, shared settings, library, tests (with a check of the
      conformance files), benchmarks. Build, tests and format check pass.
- [x] Numeric layer and predicates P1–P3, with unit tests on the worked examples,
      property tests (Int128 vs. BigInteger, tangent vs. cosine) and the predicate
      conformance cases.
- [x] Graph construction and validation (precision, limits, general position): linear
      scan with bounding-box filter, in an internal validator.
- [x] Attraction paths, the attracted tree and the attraction forest (MODEL.md §6), on the
      mutable graph, with node results read from the root.
- [x] Kernels: `Kernel()`, `IsInKernel(b)`, `ComponentKernel(v)`, `IsInComponentKernel(b)`:
      connectivity check, early-exit test,
      move-to-front order (MODEL.md §9).
- [x] Frozen copy: `ToFrozen()` returns a `FrozenGeometricGraph` implementing
      `IGeometricGraph`, with packed arrays (neighbors in compressed sparse row form), an
      exact bounding box and the linear scan. The neighbor index for 2D and 3D is
      designed after it.
- [x] Neighbor indexes (`docs/CSHARP-API.md`, "Neighbor indexes"): `NeighborIndex` (per graph,
      shared) and `NeighborSearch<T>` (per beacon and thread), with `LinearIndex` /
      `LinearSearch<T>` for the mutable graph and the frozen copy outside 2D.
- [x] 2D acceleration (in the frozen copy): `CircularIndex` / `CircularSearch<T>`,
      circular sorting and the binary search (MODEL.md §7).
- [x] Conformance runner: predicates, validation, attraction and kernels.
- [x] Property tests: the thesis results in MODEL.md §6, reference mode vs. fast path,
      P2 tangent vs. cosine form, kernel by move-to-front vs. by definition
      (`AttractionBeaconTree(b).VertexCount == V`).
- [x] 3D acceleration (in the frozen copy): `KDTreeIndex` / `KDTreeSearch<T>`, the cone k-d
      tree, with the cube face and the half-space test as new exact decisions (MODEL.md §7).
- [x] Property tests: linear scan vs. the 2D and 3D indexes.
- [x] Index choice per vertex: each index scans the vertices with few neighbors (2D: at most
      4; from 3D: at most `d·(d + 1)`), and the frozen copy uses the cone k-d tree in every
      dimension from 3. Values from `NeighborSearchBenchmarks` (`docs/CSHARP-API.md`).
- [x] Parallel versions (`ParallelOptions`, sequential by default): forest, kernel,
      `IsInKernel`, then the attracted tree (level by level). See `docs/CSHARP-API.md`.
      - One search per thread (it reuses scratch vectors), created by `Parallel.For`'s
        per-thread initializer.
      - The attracted tree: a sequential phase with a `Dictionary`, then, from the first level
        of 256 vertices, arrays of the graph's size and one pass per level (claim, compute and
        link; `docs/research/parallel-benchmarks.md`, section 9).
      - Done: `ToFrozen` (both index builds), `AttractionForest`, the four kernel methods,
        `AttractionBeaconTree` and `AttractionTree`, through `Parallelism/ParallelLoop`, with
        property tests.
- [x] Property tests: parallel results equal sequential results (`ParallelProperties`).
- [x] Results as arrays, read bottom-up (`docs/CSHARP-API.md`, "Attraction"): ends as
      records, paths in travel order, trees and forests as each vertex's next vertex and end;
      no node objects. The forest got about 2× faster sequentially and 8× on 8 threads.
- [x] Benchmarks, including the parallel thresholds
      ([`docs/research/parallel-benchmarks.md`](docs/research/parallel-benchmarks.md)):
      `ParallelLoop.MinParallelCount` 256, the kernels' 64 and `SequentialWitnesses` 128,
      `Attraction.MinParallelLevel` 256; three designs of the parallel tree compared (a shared
      `ConcurrentDictionary`, arrays, a work pool), and the arrays kept for the parallel phase.
- [x] Precomputed index (`ToFrozen(NeighborIndexKind.Precomputed)`, `docs/CSHARP-API.md`,
      "Precomputed steps"): every step stored once, 4 bytes per vertex and beacon, so a step is
      a lookup. The parallel thresholds became per index (`ParallelThresholds`), with values
      measured for lookups, and the tree looks stored steps up again instead of keeping
      them, with a parallel pass that needs no claims ([`docs/research/precomputed-index.md`](docs/research/precomputed-index.md)).
- [x] Directed graphs (MODEL.md §2 M1, `docs/CSHARP-API.md`): `DirectedGeometricGraph` and
      `FrozenDirectedGeometricGraph`, named by arcs, and `IAttractionGraph`, shared by all
      four graph classes; `ToDirected()` and `ToUndirected()`.
      - Two internal engines, `MutableGraph` and `FrozenGraph`, store the graphs and run the
        queries; the public classes forward to them.
      - Validation by segments; a step follows out-arcs, the reverse search in-arcs;
        components are weakly connected, and a directed kernel lies in the sink part
        (MODEL.md §6, result 5).
      - `Segment`, `Edge` and `Arc` values; conformance cases for arcs; property tests that
        an undirected graph and its directed copy give the same results.

### Phase 3: Shared tests and benchmarks
Every implementation is tested and measured on the same graphs. Random graphs for property
tests stay per language (each framework generates and shrinks its own); what is shared is the
list of properties and the recipe for their graphs.
- [x] Close the C# test gaps: the cone k-d tree against the linear scan from 3D to 6D (it was
      checked in 3D only), and a frozen copy queried from many threads at once (documented,
      not tested).
- [x] Shared correctness (`conformance/`):
      - `conformance/PROPERTIES.md`: every property the implementations test on random
        graphs, with its oracle and the recipe for its graphs.
      - Structure cases: hubs from 2D to 6D with 64 neighbors, so every implementation's
        indexes search rather than scan; random graphs of 80 to 300 vertices with their
        attracted sets and kernels; directed versions.
- [x] Shared benchmarks (`scenarios/`):
      - A catalog of scenario graphs (`scenarios/catalog.json`): the families of the C#
        benchmarks, directed versions, and sizes up to about a million vertices, each with
        its beacons and a checksum.
      - One generator, `tools/scenarios/build.py`, in plain Python with its own seeded random
        numbers. The graphs are generated on demand (too big to commit) and checked against
        the checksums, so every language measures the same graphs.
      - The C# query benchmarks read the scenarios. The tuning experiments behind
        `docs/research/` keep their own graphs, so those notes stay reproducible.
      - `docs/PERFORMANCE.md`: measured numbers on the big scenarios, for users, of every
        implementation.
- [x] Organize the C# tests (unit tests by library topic) and benchmarks (scenarios, query
      benchmarks, the performance report, tuning experiments).

### Phase 4: Publishing
A public repository at `github.com/Casuso/beacon-attraction-geometric-graphs`, ready for a
0.1.0 release of the three packages; the uploads to the registries are the author's.
- [x] License (MIT) and package metadata in the three manifests; `CITATION.cff` (the
      software, citing the thesis; the tutor in the thesis's notes).
- [x] READMEs: the repository's, and one per package for its registry, with examples that
      run as tests.
- [x] CI on GitHub Actions, one workflow per language, each run when its files change:
      build, format check, lint and tests on Linux, Windows and macOS; `conformance/`
      regenerated and compared; the playground's engine tests and self-test. A
      `.gitattributes` keeps line endings the same on every system.
- [x] The repository on GitHub, public; the first CI runs green.
- [x] The explainer and the playground on GitHub Pages, built and deployed by CI.
- [x] Public API tracking for C# (Microsoft's public API analyzer).
- [x] A release checklist for 0.1.0: versions, tags, NuGet, PyPI, crates.io
      ([`docs/RELEASING.md`](docs/RELEASING.md)); one version checked by CI
      (`tools/release/versions.py`); a C# symbols package; the crate trimmed to its library.
- [x] 0.1.0 released, by the author, following the checklist (2026-12-03): NuGet, PyPI and
      crates.io, tag `v0.1.0`.
- [ ] Later: coverage reports; the neighbor index thresholds on x64, as a workflow started
      by hand (TODO.md, "Future").

### Phase 5: Coverage
- [x] Exact minimum cover for small graphs (`MinimumCover`, MODEL.md §6 and §9): the vertex
      variant only, as set cover over the attracted sets `A_V(b)`. A kernel vertex covers a
      component alone; otherwise reductions (forced beacons, dominated beacons and vertices),
      independent parts, then a branch and bound of our own (no ILP or SAT solver), with an
      optional time limit. Conformance checks only the cover's size.
- [x] Greedy cover for large graphs, where computing every `A_V(b)` is too costly
      (`GreedyCover`, MODEL.md §9; research in
      [`docs/research/cover-heuristics.md`](docs/research/cover-heuristics.md)). Per
      component, a greedy over a growing pool of beacon trees: each round adds the trees of
      the hardest uncovered vertex, of its out-neighbors (each attracts it, MODEL.md §6,
      result 8) and of 16 pseudo-random beacons, then takes the pool's beacon that attracts
      the most uncovered vertices. Then it prunes redundant beacons, and swaps two or more of
      them for one tree of the pool. Fully specified, random draws included (SplitMix64).
      Both methods return `Cover`. No `⌊n/2⌋` 2-coloring. Components of at most 256
      vertices take the exact path, with an optional time limit, and a larger one with a
      kernel vertex gets its smallest one. Conformance checks the size and lower bound.

### Phase 6: Python
- [x] Pure Python implementation passing the conformance suite, testing the shared
      properties, measured on the shared scenarios ([`docs/PYTHON-API.md`](docs/PYTHON-API.md),
      [`docs/PERFORMANCE.md`](docs/PERFORMANCE.md)): every query, with C#'s neighbor indexes
      (the linear scan, the circular order, the cone k-d tree and the precomputed steps).
      Sequential: on free-threaded Python its loops gained only 1.6–2.3× on threads, so
      parallel queries are left to the Rust-backed package
      ([`docs/research/python-free-threading.md`](docs/research/python-free-threading.md)).

### Phase 7: Rust
- [x] Rust implementation passing the conformance suite, testing the shared properties,
      measured on the shared scenarios ([`docs/RUST-API.md`](docs/RUST-API.md),
      [`docs/PERFORMANCE.md`](docs/PERFORMANCE.md)): every query, with C#'s neighbor indexes
      (the linear scan, the circular order, the cone k-d tree and the precomputed steps), and
      C#'s parallel queries, on rayon, with cancellation. Its scan out-degrees, leaf sizes and
      parallel thresholds are its own, measured (RUST-API.md, "Measured").

### Phase 8: Web playground
- [x] Design, top to bottom ([`docs/WEB.md`](docs/WEB.md)): the features, the page, the
      engine (a wrapper crate over the Rust crate, compiled to WebAssembly), the build and
      hosting, the tests.
- [x] Check that the crate compiles to WebAssembly and answers a forest in the browser.
- [x] The engine and the page, for a wide screen, from a clone with any static server
      ([`web/README.md`](web/README.md)).
- [x] Published with the explainer on GitHub Pages (Phase 4).

### Later options
- A Rust-backed Python package: a separate project that copies the pure-Python package's
  public layer (the graph classes, results, errors, number conversions) over a Rust engine
  (PyO3, built with maturin), with parallel queries. Both run the same conformance cases and
  public-API tests; the pure-Python package stays the readable reference that installs
  anywhere.
- Visualization helpers.
