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
- [ ] If backing up turns out to dominate a step of the cone k-d tree, consider the
      direction map (candidate lists per cell, decided when it is built); see
      `docs/research/neighbor-index-dimensions.md`.
- [ ] Store `|uv|²` with each neighbor entry of the frozen copy, from 3D on: a step then
      skips `d` multiplications for every neighbor that descends, in the cone k-d tree and
      the scan alike (about 19% fewer multiplications per 3D step, by operation count). It
      costs 16 bytes per link: a 3D graph of a million vertices and average degree 16 goes
      from about 150 MB to about 400 MB (a `long` where the coordinates allow it would halve
      that, with a second storage path). Only for users who need 3D speed more than memory.

## Research
- [x] Vertex kernel, faster algorithms: [`docs/research/vertex-kernel.md`](docs/research/vertex-kernel.md).
      Decided: v1 uses the move-to-front order (MODEL.md §9) and dead zones are in the
      spec (MODEL.md §6, result 4). Not planned: the witness-side k-d tree search and the
      range-searching structures (complex, and no gain for dense graphs).
      Still open, for interest only: a reduction from Hopcroft's problem.

## Project (deferred)
- [x] Repository name: `beacon-attraction-geometric-graphs`.
- [ ] Package names (NuGet, PyPI) and license.
