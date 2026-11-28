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

## To discuss

In order: numbers (coordinates in, dead points out, the big integer, the vertex id type);
graph lifecycle; errors; attraction results, kernel and covers; parallelism (rayon, a thread
limit, cancellation, and what the Rust-backed Python package needs); dependencies; tests and
benchmarks.
