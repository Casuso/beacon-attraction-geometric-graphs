# TODO

Agreed decisions live in [`docs/MODEL.md`](docs/MODEL.md); the roadmap is in
[`PLAN.md`](PLAN.md). This file only tracks what is still open.

## Model edge cases

All edge cases needed for v1 are decided (MODEL.md §2 M2, §4, §8): collinear input is
allowed unless a vertex lies inside a segment; violations are rejected; coincident
positions are rejected; validation can be disabled; degenerate graphs follow the
definitions; ties and right angles follow R2, R3 and R9.

## Future (not v1)
- [ ] Neighbor index thresholds and leaf sizes (`docs/API.md`, "Scanning small vertices"):
      measured on Arm64 (Apple M1 Pro) in `Int128` and `BigInteger`, from 2D to 6D
      (2026-11-24), and kept. Still to measure on x64, which needs a native x64 machine,
      such as the CI runners of Phase 4: Rosetta 2 on Apple Silicon translates x64 code, so
      it would time the translator.

## Possible features (low priority)

Ideas that could make 3D steps faster, not planned.

- **Direction map** for 3D: cells of the directions `ub` can take, each keeping the few
  neighbors that can be the steepest in it, so a step never backs up
  (`docs/research/neighbor-index-dimensions.md`). By operation count, backing up is about
  70% of a cone k-d tree step, and a map would cut a step's multiplications 3 to 6 times.
  It needs a new predicate in MODEL.md (P2 for any sign), much more memory and a much
  slower `ToFrozen`; 3D forests would gain at most about 2×.
- **`|uv|²` stored** with each neighbor entry of the frozen copy, from 3D on: a step skips
  `d` multiplications for every neighbor that descends, in the cone k-d tree and the scan
  alike (about 19% fewer per 3D step, by operation count). It costs 16 bytes per link: a
  3D graph of a million vertices and average degree 16 goes from about 150 MB to about
  400 MB (a `long` where the coordinates allow it would halve that, with a second storage
  path).

## Research
- [x] Vertex kernel, faster algorithms: [`docs/research/vertex-kernel.md`](docs/research/vertex-kernel.md).
      Decided: v1 uses the move-to-front order (MODEL.md §9) and dead zones are in the
      spec (MODEL.md §6, result 4). Not planned: the witness-side k-d tree search and the
      range-searching structures (complex, and no gain for dense graphs).

## Project (deferred)
- [x] Repository name: `beacon-attraction-geometric-graphs`.
- [ ] Package names (NuGet, PyPI) and license.
