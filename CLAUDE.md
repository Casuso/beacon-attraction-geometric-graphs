# CLAUDE.md

Guidance for working in this repository.

## Project

A library for **beacon attraction in geometric graphs**: attracted sets, kernels and
covers, inspired by the author's MSc thesis (UNAM, 2017). The thesis is written in
Spanish. **Everything in this repository is in English**: code, docs, comments, commits,
and discussion.

- Specification: [`docs/MODEL.md`](docs/MODEL.md). It is the source of truth for behavior.
- API design, one file per language: [`docs/CSHARP-API.md`](docs/CSHARP-API.md),
  [`docs/PYTHON-API.md`](docs/PYTHON-API.md), [`docs/RUST-API.md`](docs/RUST-API.md). Measured
  costs, every language in one file:
  [`docs/PERFORMANCE.md`](docs/PERFORMANCE.md).
- Roadmap: [`PLAN.md`](PLAN.md). Open questions: [`TODO.md`](TODO.md). Releasing the packages:
  [`docs/RELEASING.md`](docs/RELEASING.md).
- Implementations: `dotnet/` (C#, first), `python/` (pure Python, second), `rust/` (third).
- Web playground: `web/` ([`docs/WEB.md`](docs/WEB.md)), a static page over the Rust crate
  compiled to WebAssembly.

## Working rules

- **Discuss before coding.** Each phase in `PLAN.md` starts with a design discussion. Do not
  write implementation code until the relevant design is agreed.
- **Spec first.** A change in behavior is made in `docs/MODEL.md` first, then in code.
- **Exactness.** Never use `float`/`double` in a predicate or decision. All decisions use
  the exact integer predicates P1–P3 (MODEL.md §5, §8).
- **Ties are real.** Never introduce tolerances or epsilons in decisions.
- **Conformance.** Every new behavior gets a language-neutral case in `conformance/`.
- **Notation** (MODEL.md, "Notation"), in the spec, docs and code alike. Points are single
  letters: `u`, `v`, `w` vertices, `b` the beacon, `p`, `q`, `r` any point. A direction is
  named by its two points, start first, as in the thesis: `uv = v − u` (code: `uv`, `_uv`,
  `UB`). `x` and `y` are coordinates only, and `b` is only the beacon. Vector arithmetic
  is in `VectorMath` (`Dot` and `Cross` take `left` and `right`; `Direction` takes `start`
  and `end`); `Predicates` holds only the spec's decisions.
- **Thesis source.** The thesis LaTeX folder is the author's only copy: read it, never
  modify it. Its local path is in `CLAUDE.local.md` (not committed).
- **Explaining math.** The author prefers small worked examples with concrete numbers,
  and visuals where they help.

## C# conventions

- Coordinates stored as `Int128` (`value × 10^k`, fixed `k` per graph).
- Predicates are generic over `IBinaryInteger<T>`. Each evaluation uses `Int128` when the
  bit-length bound allows it, otherwise `BigInteger`.
- The `Int128` path uses `checked` arithmetic.
- .NET 10 (LTS), `net10.0`. Nullable enabled, warnings as errors.
- One type per file, named after the type (nested private types in tests are fine). An
  interface's extension class goes in the interface's file (`IGraphView.cs` holds
  `GraphViewExtensions`).
- Library layout: one folder per API topic (`Graph/`, `Attraction/`, `Kernel/`, `Cover/`)
  holds that topic's public and internal types, all in namespace `BeaconAttraction` (the
  attraction builders are in `Attraction/`). A topic folder may group related types in a
  subfolder, still in that namespace: `Graph/Violations/` (the violations and
  `GraphValidationException`) and `Graph/Engines/` (the internal engines behind the public
  graph classes, `IGraphView` with its graph searches and their vertex sets, and the
  `ComponentTable` a frozen engine keeps). Shared internal machinery has a folder and a matching
  sub-namespace (`Indexes/`, `Numerics/`, `Parallelism/`, `Validation/`).
- Tests: xUnit v3 (unit, conformance) and CsCheck (property tests), in one project.
- Package versions live only in `dotnet/Directory.Packages.props`.
- The public API is listed in `src/BeaconAttraction/PublicAPI.Shipped.txt` and
  `PublicAPI.Unshipped.txt`; a change to it updates `PublicAPI.Unshipped.txt` in the same commit,
  or the build fails (`docs/CSHARP-API.md`, "Public API").
- Benchmarks: BenchmarkDotNet.
- Commands, from `dotnet/`:
  - build: `dotnet build BeaconAttraction.slnx`
  - test: `dotnet test --solution BeaconAttraction.slnx`
  - conformance tests only: `dotnet test --solution BeaconAttraction.slnx --filter-trait "Category=Conformance"`
  - format check: `dotnet format BeaconAttraction.slnx --verify-no-changes`
  - benchmarks: `dotnet run -c Release --project benchmarks/BeaconAttraction.Benchmarks`
  - performance report (docs/PERFORMANCE.md): `dotnet run -c Release --project benchmarks/BeaconAttraction.Benchmarks -- report`
- Tests run on Microsoft.Testing.Platform (opted in via `global.json`), so `dotnet test`
  takes `--solution` and xUnit's `--filter-trait`, not VSTest's `--filter`.
- Regenerate conformance cases: `python3 tools/conformance/build.py` (repository root).
- Generate the benchmark scenarios, needed before benchmarks: `python3 tools/scenarios/build.py`
  (repository root; about 400 MB into `scenarios/graphs/`, not committed).

## Python conventions

- Pure Python, no runtime dependencies. Python 3.14 (installed with `uv python install 3.14`),
  managed by uv: `python/pyproject.toml` holds the project, its dev tools and their settings;
  `python/uv.lock` pins every version.
- Layout: `python/src/beacon_attraction/` (the package), `python/tests/` (`unit/`,
  `properties/`, `conformance/`), `python/benchmarks/`.
- Tests: pytest (unit, conformance) and Hypothesis (property tests). Lint and format: Ruff.
  Types: mypy, strict.
- Commands, from `python/`:
  - install the environment: `uv sync`
  - test: `uv run pytest`
  - conformance tests only: `uv run pytest -m conformance`
  - lint and format check: `uv run ruff check` and `uv run ruff format --check`
  - type check: `uv run mypy`
  - thorough property tests (ten times the examples): `HYPOTHESIS_PROFILE=thorough uv run pytest tests/properties`
  - benchmarks, plain scripts timed with `time.perf_counter`: one step by degree, each index
    against the linear scan, `uv run python benchmarks/neighbor_search.py`; the shared
    scenarios with each index, `uv run python benchmarks/scenarios.py [NAME …]`
  - performance report (docs/PERFORMANCE.md): `uv run python benchmarks/report.py [NAME …]`
  - free-threading measurement (docs/research/python-free-threading.md), on each build:
    `uv run python benchmarks/free_threading.py`, then
    `uv run --isolated --python 3.14t python benchmarks/free_threading.py` (`--isolated`
    keeps the project's environment on the default build)

## Rust conventions

- Stable Rust through rustup, at least `rust-version` in `rust/Cargo.toml`, edition 2024;
  `rust/rust-toolchain.toml` follows stable with rustfmt and clippy. One crate,
  `beacon-attraction` (`beacon_attraction`): `src/` with a module per C# topic folder, `tests/`
  for conformance and properties through the public API, `benches/` (docs/RUST-API.md,
  "Tooling and layout").
- Warnings are errors, clippy's default lints, no unsafe code, doc comments on public items
  (`[lints]` in `Cargo.toml`). Formatting: rustfmt's default.
- The `bench-internals` feature, off by default, compiles a hidden module of internals for the
  tuning benchmarks only (docs/RUST-API.md, "Dependencies").
- Commands, from `rust/`:
  - build: `cargo build`
  - test: `cargo test`
  - thorough property tests (about four times the cases): `PROPTEST_CASES=1000 cargo test`
  - lint: `cargo clippy --all-targets`
  - format check: `cargo fmt --check`
  - documentation: `cargo doc --no-deps`
  - lint the benchmarks' internals too: `cargo clippy --all-targets --features bench-internals`
  - tuning benchmarks (docs/RUST-API.md, "Measured"), criterion:
    `cargo bench --features bench-internals --bench neighbor_search`, and
    `--bench parallel_thresholds` (it needs the scenarios)
  - performance report (docs/PERFORMANCE.md), after generating the scenarios:
    `cargo bench --bench report [-- NAME …]`

## Web playground conventions

- `web/engine/` is a crate over `rust/` (by path), compiled to WebAssembly with wasm-bindgen; it
  follows the Rust conventions, except that unsafe code is not forbidden (wasm-bindgen's
  generated code uses it). `web/site/` is plain HTML, CSS and ES modules: no framework, no
  bundler, no runtime dependency.
- The page never decides anything in floating point: every answer comes from the engine, and
  coordinates go to it as exact decimal text. Floating point is for drawing only.
- Built files are not committed: `web/site/pkg/` and `web/site/examples.json`.
- Commands, from the repository root:
  - build: `python3 web/build.py` (needs `wasm-bindgen-cli` at the version of
    `web/engine/Cargo.lock`; it says how to install it)
  - serve, then open `http://localhost:8000/web/site/`: `python3 -m http.server 8000`
  - engine tests, from `web/engine/`: `cargo test`, `cargo clippy --all-targets`,
    `cargo fmt --check`
  - page self-test, in headless Chrome: `python3 web/selftest.py`; or open
    `web/site/index.html?selftest`
  - the published site, assembled and tested: `python3 web/build.py --site DIR`, then
    `python3 web/selftest.py --site DIR`

## CI

- GitHub Actions, one workflow per part in `.github/workflows/`, each run when its files change:
  `dotnet.yml`, `python.yml`, `rust.yml` (format, lint and tests on Linux, Windows and macOS),
  `repository.yml` (the conformance suite regenerated and compared; the license copies),
  `site.yml` (the playground built and self-tested, then deployed to GitHub Pages from main).
- The workflows run the commands above; a check added to a language's commands goes into its
  workflow too.
- Text files are checked out with LF on every system (`.gitattributes`).
