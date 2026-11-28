# Rust API

How the Rust implementation exposes the model (`rust/`, crate `beacon_attraction`). The model
itself is in [`MODEL.md`](MODEL.md); the C# API is in [`CSHARP-API.md`](CSHARP-API.md) and the
Python API in [`PYTHON-API.md`](PYTHON-API.md). This file grows as each part is discussed and
agreed; parts not here yet are still open.

## Principles (agreed)

**C#'s structure, written the Rust way.** The same topics, types, engines, indexes and
algorithms as C#, with the same names where Rust allows, so its documentation and MODEL.md
translate directly. Each piece is expressed in idiomatic Rust:

| C# | Rust |
|---|---|
| Namespace `BeaconAttraction`, one folder per topic | Crate `beacon_attraction`, one module per folder: `graph`, `attraction`, `kernel`, `cover` (public). The machinery (`indexes`, `numerics`, `parallelism`, `validation`) is `pub(crate)`. Public types are re-exported at the crate root, one flat API, as C#'s single namespace. |
| Classes `GeometricGraph`, `FrozenGeometricGraph`, … | Structs with the same names |
| Interfaces `IAttractionGraph`, `IUndirectedGraph`, `IDirectedGraph` | Traits `AttractionGraph`, `UndirectedGraph`, `DirectedGraph`, without the `I` prefix |
| `AttractionForest(b)` | `attraction_forest(b)`: the snake_case names of the Python API |
| Records for the ends (`BeaconEnd`, `DeadPointEnd`, …) | One `enum AttractionEnd` with a variant per kind, matched exhaustively |
| Predicates generic over `IBinaryInteger<T>`, `Int128` or `BigInteger` | Generic over an internal trait for `i128` (checked arithmetic) and a big integer |
| Exceptions | `Result` for validation (what an unknown vertex id does is still open) |
| The version counter, against changes mid-query | Not needed: the borrow checker forbids changing a graph while a query borrows it |
| `ParallelOptions` | rayon (still open) |

## Tooling and layout (agreed)

- **Toolchain:** stable Rust through rustup, at least the `rust-version` of `Cargo.toml` (1.100),
  edition 2024; `rust-toolchain.toml` follows stable, with rustfmt and clippy, as
  `dotnet/global.json` rolls forward from its SDK.
- **Lints:** warnings are errors, as C#'s `TreatWarningsAsErrors`; clippy's default lints are
  the counterpart of C#'s `latest-recommended` analysis; unsafe code is forbidden; public items
  need doc comments. They are in `Cargo.toml`'s `[lints]`, which Cargo applies to this crate
  only. Formatting is rustfmt's default (100 columns, as Ruff's line length).
- **One crate** holds what C# splits into three projects:

  ```
  rust/
  ├── Cargo.toml, Cargo.lock, rust-toolchain.toml
  ├── src/            lib.rs and a module per topic: graph/, attraction/, kernel/, cover/, indexes/, …
  ├── tests/          conformance and properties, through the public API
  └── benches/        benchmarks, and the docs/PERFORMANCE.md report
  ```

  Tests in `tests/` see only the public API. The shared properties that test internals, such
  as each index against the linear scan, are unit tests in their module
  (`#[cfg(test)] mod tests`), the usual Rust place for them.
- **Editor:** VS Code with rust-analyzer (checking with clippy, formatting on save) and Even
  Better TOML (`.vscode/`).

## Numbers (agreed; MODEL.md §8)

| Where | Type | Example (`k = 2`) |
|---|---|---|
| Input coordinates | any type of the `Coordinate` trait: the integers, `&str` and `String` (decimal text), `f64` and `f32`, and the crate's `Decimal` | `4`, `"2.25"`, `2.25` |
| Inside, every decision | `i128` (`value × 10ᵏ`, checked), or a big integer when a query needs it | `225` |
| Output vertex coordinates | the crate's `Decimal`, exact | `Decimal` printing `2.25` |
| Output dead points | the crate's `Rational`, exact | `Rational` printing `16/17` |
| Vertex ids | `u32` | `3` |

- **Inside, as C#** (MODEL.md §8.2): coordinates stored as `i128` with `|X| ≤ 2¹²⁶ − 1`, each
  query choosing `i128` or the big integer from the graph's `bits`, by the same table. The
  predicates are generic over an internal trait for both; an internal reference mode forces
  the big integer, for tests. The `i128` arithmetic is checked explicitly (`checked_mul` and
  the like, which panic on overflow), as C#'s `checked`: Cargo's `overflow-checks` setting
  belongs to whoever builds the program, so it could not be relied on.
- **The big integer is `num-bigint`**: pure Rust, MIT or Apache, the ecosystem's standard. Only
  coordinates past the `i128` bounds use it (beyond ±2³⁰ in 2D, differences past about 2²⁰ from
  3D), so maturity and license count more than speed.
- **Input, as Python's** (MODEL.md §8.3): integers exactly; decimal text parsed exactly; a
  float read as its shortest round-trip text, the counterpart of `Decimal(repr(x))`, so `0.1`
  is the number as written, and a computed `0.30000000000000004` fails the precision
  (`PrecisionExceeded`). NaN and infinity are rejected. Not `rust_decimal`: its 96-bit
  mantissa cannot hold every valid coordinate (up to 2¹²⁶ at `k = 0`), and it would put a
  third-party type in the public API.

  ```rust
  g.add_vertex([4, 1])?;
  g.add_vertex(["2.5", "0.25"])?;
  g.add_vertex([2.5, 0.25])?;
  ```

- **`Decimal`:** `mantissa × 10^-scale`, an `i128` and up to 38 decimals, exact and kept without
  trailing zeros (so `2.50` is `2.5`). It prints as `2.25`, parses (`"2.25".parse()`), compares
  and orders by value, and gives `mantissa()`, `scale()` and `to_f64()`. A caller who also uses
  `rust_decimal` renames it on import.
- **`Rational`:** a dead point's coordinate, exact (MODEL.md §5), as Python's `Fraction` and the
  conformance suite (`"16/17"`), where C# rounds to a `decimal`. It wraps `num-rational`'s big
  rational, so the representation can change inside: it prints `16/17` (or `3`), parses,
  compares and orders, and gives `to_f64()`, `numerator()` and `denominator()`, as `BigInt`s,
  which the crate re-exports.
- **Vertex ids are `u32`**, 4 bytes as C#'s `int`: neighbor lists, results and the precomputed
  table (`4·V²`) take C#'s memory, for up to 4.29 billion vertices. The crate converts to
  `usize` where it indexes. petgraph defaults to `u32` too.
- **Precision:** `0 ≤ k ≤ 28`, as in C# and Python, so a graph moves between the three
  implementations unchanged.

## Graph lifecycle (agreed)

C#'s grid of four types, as structs: undirected or directed, mutable or frozen.

```
                      mutable                     frozen
undirected  ──  GeometricGraph            FrozenGeometricGraph            share trait UndirectedGraph
directed    ──  DirectedGeometricGraph    FrozenDirectedGeometricGraph    share trait DirectedGraph
                     │ engine MutableGraph        │ engine FrozenGraph
              both traits extend AttractionGraph (every query)
```

- **Traits:** `AttractionGraph`, and under it `UndirectedGraph` and `DirectedGraph`, Python's
  names, since C#'s `IGeometricGraph` without its `I` would clash with the struct. They are
  **sealed**: callers use them, as `fn report(g: &impl UndirectedGraph)` or
  `&dyn AttractionGraph`, but cannot implement them. The queries are written once on the trait,
  over an internal view, and methods can be added without breaking anyone.
- **Building and changing:**

  ```rust
  let mut g = GeometricGraph::new(2, 1)?;                // dimension, decimals (0..=28)
  let unchecked = GeometricGraph::without_validation(2, 1)?;
  let g = GeometricGraph::from_points(1, &points, &edges)?;  // decimals, all vertices, then links

  let u = g.add_vertex([0.5, 2.0])?;                     // the new id, a u32
  let v = g.add_vertex(["1.5", "2"])?;
  g.add_edge(u, v)?;                                     // Ok(true) if new, Ok(false) if it existed
  g.move_vertex(u, [1, 1])?;
  g.remove_edge(u, v);                                   // true if it existed; never rejected
  d.add_arc(u, v)?; d.remove_arc(u, v);                  // on DirectedGeometricGraph
  ```

  `new` validates and `without_validation` does not, Rust's named constructors in place of C#'s
  `validate: false`. `from_points` is Python's bulk constructor: the vertices first, then the
  links, the cheap order to validate. Vertices cannot be removed.
- **Copies:** `to_frozen()`, `to_directed()` and `to_undirected()`, as C#'s, with the same vertex
  ids; the source stays mutable. All four types are `Clone`, a deep copy.
- **Reading:** `dimension()` (`usize`), `decimals()` (`u8`), `vertex_count()` (`u32`, as the ids),
  `coordinates(v)` (`Vec<Decimal>`); `neighbors(v)`, `out_neighbors(v)` and `in_neighbors(v)` as
  borrowed `&[u32]` slices; `edge_count()` and `arc_count()` (`usize`: links can outnumber
  `u32`); `edges()` and `arcs()` as iterators of their own types (`Edges<'_>`, `Arcs<'_>`), as
  std's collections, so the traits stay usable as `dyn`; `has_edge` and `has_arc`.
- **No version counter:** a query borrows the graph (`&self`) and a change needs `&mut self`, so
  the compiler forbids changing a graph while a query or a `neighbors` slice uses it. Results
  own their data, as in C#, so they outlive the graph and need no lifetimes.
- **Sharing:** frozen copies are `Send + Sync`, since nothing in them changes. Threads share one
  through a reference (`std::thread::scope`) or through `std::sync::Arc`.
- **Inside, as C#:** each public struct wraps an engine, `MutableGraph` or `FrozenGraph`, which
  the algorithms read through an internal `GraphView` trait, C#'s `IGraphView`. They are generic
  over it, so each engine gets its own compiled copy, with no dynamic dispatch. The mutable
  engine keeps a `Vec` of neighbors per vertex; the frozen one packs them in two flat arrays
  (compressed sparse row).
- **Link values:** `Segment` and `Edge` put the smaller id first, `Arc` keeps its direction, as in
  C#; each has `new`, `u()`, `v()` and `segment()`, and is `Copy`, `Eq`, `Hash`, `Ord` and
  `Debug`. `Arc` keeps the model's word although it shares its name with `std::sync::Arc`: the
  two rarely meet in a caller's code, and the crate writes std's in full.
- **Still open:** how `to_frozen`'s options (the index kind, parallelism) are passed, since Rust
  has no optional arguments; decided with parallelism, as it concerns every query.

## Errors (agreed)

| Kind | C# | Rust |
|---|---|---|
| The model's rules: coincident vertices, a vertex inside a segment, precision, range, self-loops | `GraphValidationException`, with every violation | `Err(GraphError::Violations(...))`, with every violation |
| Bad input data: NaN, infinity, text that is not a number, the wrong number of coordinates, `dimension = 0`, `decimals > 28` | `ArgumentException` | `Err`, with its own `GraphError` variant |
| Misuse in the calling code: an unknown vertex id | `ArgumentOutOfRangeException` | a panic, as `slice[10]` |
| A graph changed during a query | `InvalidOperationException` (the version counter) | impossible: the borrow checker forbids it |

```rust
#[non_exhaustive]
pub enum GraphError {
    Violations(Vec<Violation>),                         // the operation breaks MODEL.md §2: every violation
    InvalidCoordinate { index: usize },                 // NaN, infinity, or text such as "abc"
    WrongDimension { expected: usize, found: usize },   // a vertex with the wrong number of coordinates
    InvalidDimension(usize),                            // 0
    InvalidDecimals(u8),                                // above 28
}

pub enum Violation {                                    // C#'s five records, as one enum
    CoincidentVertices { first: u32, second: u32 },
    VertexInsideSegment { vertex: u32, segment: Segment },
    PrecisionExceeded { vertex: u32 },
    CoordinateOutOfRange { vertex: u32 },               // |value · 10ᵏ| > 2¹²⁶ − 1
    SelfLoop { vertex: u32 },
}
```

- **Which calls return it:** `new`, `without_validation`, `from_points`, `add_vertex`,
  `move_vertex`, `add_edge` and `add_arc`. A rejected operation leaves the graph unchanged, as in
  C#. `remove_edge` and `remove_arc` cannot be rejected and return a plain `bool`.
- **Bad input data is an `Err`, not a panic:** coordinates usually come from files or user input,
  so a NaN or `"abc"` is an expected failure. C# and Python report these apart from the
  violations too.
- **`#[non_exhaustive]` on `GraphError` only:** a kind of input error can be added later without
  breaking callers' `match`. `Violation` is the spec's set, and stays exhaustive, so a `match`
  over it is checked for completeness.
- **Traits:** `Display` (English messages, such as "vertex 3 lies inside segment (0, 1)"),
  `Debug`, `Clone`, `PartialEq` and `std::error::Error`, so `?` works with `Box<dyn Error>` and
  `anyhow`. Written by hand: no `thiserror`.
- **Panics, for misuse:** an unknown vertex id panics, in operations and queries alike, with a
  message such as "vertex 7 does not exist (the graph has 5)", as `slice[i]`; every method
  documents it under `# Panics`. A caller who is unsure checks `v < g.vertex_count()` first.
  Internal bugs panic too, such as an `i128` overflow the bounds should have prevented (C#'s
  `OverflowException`).
- **Ruled out by the types:** a cover's time limit is an `Option<Duration>`, which cannot be
  negative or NaN.
- **Unvalidated graphs:** one built `without_validation` that breaks the rules gives unspecified
  results, the user's responsibility: wrong answers or a panic, never undefined behavior (the
  crate has no unsafe code).

## Attraction (agreed)

C#'s four queries, on the `AttractionGraph` trait, in snake case; an unknown vertex panics.
MODEL.md §6's example, beacon 0:

```rust
let p = g.attraction_path(0, 5);
p.vertices()                          // &[5, 3]: travel order
p.end()                               // &AttractionEnd::DeadPoint { segment: (3, 4), point: [0, 4] }

let t = g.attraction_tree(0, 5);      // the tree vertex 5 belongs to
t.vertices()                          // &[3, 4, 5]: ascending
t.next_of(5)                          // Some(3)
t.next_of(3)                          // None: its path ends here (it slides into the dead point)
t.contains(0); t.len()                // false, 3
for (v, next) in t.iter() { … }       // (3, None), (4, None), (5, Some(3))

let f = g.attraction_forest(0);
f.ends()                              // &[Beacon { vertex: 0 }, DeadPoint { … }, DeadVertex { vertex: 6, reason: NoDescent }]
f.end_of(5); f.next_of(2)             // O(1) each
f.build_tree(5)                       // a new AttractionTree, O(V)

let attracted = g.attraction_beacon_tree(0);   // A_V(0): vertices() == &[0, 1, 2]
```

```rust
pub enum StuckReason { Tie, NoDescent }

pub enum AttractionEnd {
    Beacon { vertex: u32 },
    DeadVertex { vertex: u32, reason: StuckReason },
    DeadPoint { segment: Segment, point: Vec<Rational> },
}
```

- **Ends:** variants without C#'s `End` suffix, since the enum says it, matched exhaustively. A
  dead point compares and hashes by its segment alone, as in C# and Python, so two vertices are
  in the same tree exactly when their ends are equal. They print readably: "beacon 0", "dead
  vertex 6 (no descent)", "dead point (0, 4) on segment (3, 4)".
- **Next vertices are `Option<u32>`:** `next_of(v)` gives `None` where the path ends. Trees and
  forests store a `u32` per vertex inside, `u32::MAX` for "ends here", so a forest takes C#'s 4
  bytes per vertex, where a stored `Option<u32>` would take 8.
- **Results** own their data, as in C#, and expose borrowed slices and accessors. They are
  `Clone`, `Debug` and `Eq`; trees and paths have `len()`, `is_empty()` and `iter()`. A tree's
  `next_of(v)` panics if `v` is not in it; `contains(v)` checks first.
- **Top-down:** group `t.iter()` by its next vertex, for example into a
  `HashMap<Option<u32>, Vec<u32>>`; the group `None` is the vertices directly under the end.

## Kernel (agreed)

C#'s four queries, with the same early-exit test and algorithms (MODEL.md §6, result 3; §9):

```rust
g.kernel()                    // Vec<u32>, ascending; empty if disconnected, or directed with two or more sink parts
g.is_in_kernel(5)             // tests 5 only, stopping at its first failure
g.component_kernel(11)        // the kernel of 11's component
g.is_in_component_kernel(11)
```

## Covers (agreed)

C#'s two covers, with the same algorithms and constants (MODEL.md §9): components of at most
256 vertices go exact, and each greedy round draws 16 random candidates.

```rust
let c = g.minimum_cover(None);                               // exact
let q = g.minimum_cover(Some(Duration::from_secs(10)));      // the best found in about 10 s
let gc = g.greedy_cover(None);                               // the greedy, for large graphs

c.beacons()        // &[0, 1, 2, 3, 4, 5]: ascending
c.lower_bound()    // 6
c.is_optimal()     // true
c.len(); c.contains(3)
```

- **The time limit is an `Option<Duration>`:** `None` is no limit, `Duration::ZERO` keeps each
  part's greedy cover, pruned and swapped. The deadline is measured with `std::time::Instant`,
  which never goes backward.
- **Its shape may change** with the parallelism topic: if the optional arguments (thread count,
  index kind) go in an options struct, the time limit could join it.
- **Cancellation** of one query while the program goes on (C#'s token) is decided with
  parallelism. Ctrl+C ends a Rust program by default, which suits a library.

## Parallelism (agreed)

C#'s design: sequential by default, options to go parallel, the same strategies and the same
results, with rayon doing the work.

```rust
let f = g.attraction_forest(0);                                    // sequential
let f = g.attraction_forest_with(0, &ParallelOptions::default())?; // parallel, all cores
let k = g.kernel_with(&ParallelOptions::threads(4))?;              // at most 4 threads
let p = g.to_frozen_with(NeighborIndexKind::Precomputed, &ParallelOptions::default())?;
let c = g.minimum_cover_with(Some(limit), &options)?;              // C#'s order: time limit, then options

let token = CancellationToken::new();        // cheap to clone; every clone shares one flag
let options = ParallelOptions::default().with_cancellation(token.clone());
match frozen.kernel_with(&options) {         // another thread: token.cancel()
    Ok(k) => …,
    Err(Cancelled) => …,                      // stopped soon after the cancel
}
```

- **A `_with` twin** for each query that C# parallelizes: `to_frozen`, `attraction_tree`,
  `attraction_beacon_tree`, `attraction_forest`, the four kernel queries, `minimum_cover` and
  `greedy_cover`. The plain form stays sequential and infallible; `attraction_path` has no twin,
  since each step needs the previous one. This is how optional arguments are passed:
  `to_frozen_with` takes the index kind and the options, and the covers' time limit stays a
  plain argument, in C#'s order.
- **`ParallelOptions`**, as C#'s: `default()` uses all cores, `threads(n)` at most `n`, and
  `threads(1)` runs on one thread but can be cancelled.
- **`CancellationToken`**, as C#'s: every loop checks it at each item, and a cancelled query
  returns `Err(Cancelled)` where C# throws `OperationCanceledException`. So the `_with` methods
  return a `Result`, which is an `Err` only when a token fires. Inside, an `Arc<AtomicBool>`.
- **What the Rust-backed Python package needs:** its binding runs a query without Python's lock,
  catches Ctrl+C and cancels the token; `ParallelOptions::threads(n)` is its `workers=n`.
- **rayon inside:** work stealing, and per-thread state through `map_init` (C#'s per-thread
  searches). A query with `threads(n)` runs in a pool of `n`
  threads, built once per `n` and reused, so every nested loop of the covers stays within the
  limit, which C# needed a shared scheduler for (`WithSharedLimit`). `default()` runs on rayon's
  current pool: the global one, or a caller's own inside `pool.install(...)`.
- **The strategies of C#'s table:** the forest's steps in parallel; trees level by level,
  handing off at 256 vertices, with atomic claims (`AtomicU32`); the kernel's candidates in
  parallel, each worker with its own move-to-front list; `is_in_kernel`'s first 128 witnesses
  in order, then the rest in parallel, stopping at the first failure; the covers' components,
  then each one's attracted sets or round trees.
- **Same results as sequential**, always; property tests compare them.
- **Thresholds belong to the index**, as in C#. They start from C#'s values (256 items, 64 kernel
  candidates) and are measured for Rust, whose loops start more cheaply than .NET's: chosen per
  implementation, as the scan out-degree is.
- **No async**, as in C#: the work is all compute. A caller runs a query on a thread, for example
  with `tokio::task::spawn_blocking`.
- **Considered:** no options at all, every query on rayon's current pool and limited by the
  caller's `pool.install(...)`. Simpler, but parallel by default, unlike C#, with no per-call
  thread count and no cancellation, both of which the Python binding needs.

## Dependencies (agreed)

Three crates in the library, the rest for tests and benchmarks only; all MIT or Apache, and
widely used.

| Crate | For | When |
|---|---|---|
| `num-bigint` | the big integer past `i128` | always |
| `num-rational` | inside `Rational`, the dead points | always |
| `rayon` | parallel queries | always |
| `serde_json` | reading the conformance files and the scenarios | tests and benchmarks |
| `proptest` | property tests (C#'s CsCheck, Python's Hypothesis) | tests |
| `libtest-mimic` | one test per conformance case, as xUnit and pytest report them | tests |
| `criterion` | statistical benchmarks (C#'s BenchmarkDotNet) | benchmarks |
| `sha2` | each scenario file against its catalog checksum | benchmarks |

- **No `rand`:** the greedy cover draws with the spec's SplitMix64, a few lines that
  conformance checks. No `thiserror` or `anyhow` ("Errors").
- **Versions** as ranges in `Cargo.toml`, pinned in the committed `Cargo.lock`, as
  `Directory.Packages.props` and `uv.lock`.
- **No cargo features** for now (such as rayon made optional); one can come if someone needs a
  build without threads.

## Tests and benchmarks (agreed)

| Kind | Where | How |
|---|---|---|
| Unit tests | each module's `#[cfg(test)] mod tests` | Rust's own harness. Also the properties of internals: each index against the linear scan, the `i128` path against the big integer's reference mode. |
| Conformance | `tests/conformance/` | Every JSON file under `conformance/`, each case on each form: mutable, frozen and precomputed, as Python. With `libtest-mimic` every case is its own test, named by file and case: `cargo test --test conformance -- p3`. |
| Properties | `tests/properties/` | The shared properties (`conformance/PROPERTIES.md`) through the public API, on proptest strategies that mirror the recipes (Small, Medium, Grid, Hub, …). The thorough run: `PROPTEST_CASES=1000 cargo test`, as `HYPOTHESIS_PROFILE=thorough`. The properties on large graphs (the parallel ones, the greedy cover's) keep fixed counts, as C#'s and Python's: they run on a `TestRunner` of their own, since the `proptest!` macro lets the variable replace a test's count. |
| Doc tests | the doc comments' examples | `cargo test` runs them, so the examples never go stale. |

The recipes are written once, in a test-support module the unit tests and `tests/` share.

- **`benches/neighbor_search.rs`** (criterion): one step at each degree, each index against the
  scan, to measure Rust's own scan out-degrees and leaf sizes, as C#'s
  `NeighborSearchBenchmarks` and Python's `neighbor_search.py`.
- **`benches/report.rs`**, a plain timing program: the tables of `docs/PERFORMANCE.md` on C#'s
  rows and columns, with 1 and 8 threads: `cargo bench --bench report -- [NAME …]`.
- **Parallel thresholds:** measured once the parallel code exists, as C#'s research note did.

## Implementation phases

As Python's, with tests and conformance in between: numbers and predicates; graphs and
validation; attraction; kernel; covers; the indexes (the circular order, then the cone k-d
tree); precomputed steps; parallelism; benchmarks and `docs/PERFORMANCE.md`.
