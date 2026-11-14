# TODO

Agreed decisions live in [`docs/MODEL.md`](docs/MODEL.md); the roadmap is in
[`PLAN.md`](PLAN.md). This file only tracks what is still open.

## Model edge cases

All edge cases needed for v1 are decided (MODEL.md §2 M2, §4, §8): collinear input is
allowed unless a vertex lies inside an edge; violations are rejected; coincident
positions are rejected; validation can be disabled; degenerate graphs follow the
definitions; ties and right angles follow R2, R3 and R9.

Possible variants for later:
- [ ] Crossings treated as junctions (instead of pass-through).
- [ ] Automatic edge splitting when a vertex lies inside an edge (instead of rejection).
- [ ] Faster validation than `O(V·E)` (for example, a sweep in 2D).

## API (deferred)
- [ ] Vertex removal. If added: ids stay stable and are never reused (tombstones);
      `Freeze()` packs vertices and translates ids. Removing a vertex with edges:
      cascade or refuse, to decide then. See `docs/API.md`.

## Future (not v1)
- [ ] 3D neighbor index: extreme-point queries on the convex hull of the unit
      neighbor directions (Dobkin–Kirkpatrick), `O(log d)` per greedy step.
      Needs an exactness strategy (floating-point filter + exact P1/P2 verify).
- [ ] Prove/verify that the vertex-kernel bound `O(V²(1 + log(E/V)))` carries
      over to 3D with that index.
- [ ] 3D counting of reaching edges (`r·g ≤ 0`) is half-space range counting:
      no free `O(log d)` analog; evaluate if ever needed.

## Project (deferred)
- [x] Repository name: `beacon-attraction-geometric-graphs`.
- [ ] Package names (NuGet, PyPI) and license.
