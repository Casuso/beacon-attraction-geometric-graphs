# TODO

Agreed decisions live in [`docs/MODEL.md`](docs/MODEL.md); the roadmap is in
[`PLAN.md`](PLAN.md). This file only tracks what is still open.

## Pending model decisions (edge cases)

The base model assumes *general position*: distinct vertex positions, no three
vertices collinear, crossings are pass-through. These items define what the
library does when that assumption is broken, or at boundary values the thesis
handles only implicitly. Each one needs a decision: **reject input**, **define
behavior**, or **make it configurable**.

### Collinearity
- [ ] Three collinear vertices in general (validate and reject? allow?).
- [ ] Two neighbors of `u` on the same ray from `u` (`u`, `v`, `w` collinear,
      same side): two edges share one direction. Same direction counted once,
      or treated as a tie (stuck)?
- [ ] A vertex lying in the interior of another edge (implies collinearity).
      Is it a junction?
- [ ] Overlapping (collinear, sharing a sub-segment) edges.
- [ ] Beacon `b` collinear with an edge `uv` (direction toward `b` is exactly
      along an edge or its opposite).

### Angle ties and right angles
- [ ] Two neighbors of `u` forming the exact same angle with `b` (mirror images
      across ray `ub`). Allowed under general position. Thesis: no greedy
      direction, so `u` is stuck. Confirm.
- [ ] Greedy angle exactly 90° at a vertex: the distance does not decrease, so
      `u` is stuck. Confirm.
- [x] `∠uvb` exactly 90° (`b` on the perpendicular support line at `v`): the
      edge's interior points reach `v` (closed half-plane). **Settled**: it
      follows from the steepest-descent principle.

### Domain
- [ ] Edge crossings: pass-through (thesis) vs. junction (optional variant).
- [ ] Coincident vertex positions: reject.
- [x] Disconnected graphs: **allowed**. Attraction never leaves a component;
      the kernel of a disconnected graph is empty.
- [ ] Degenerate graphs: empty graph, single vertex, single edge.

### Numerics
- [ ] Input coordinates as floats: convert exactly to rationals (every float is
      a rational) vs. a tolerance-based mode.
- [ ] Output of dead points inside edges (foot of the perpendicular): exact
      rational coordinates.

## Future (not v1)
- [ ] 3D neighbor index: extreme-point queries on the convex hull of the unit
      neighbor directions (Dobkin–Kirkpatrick), `O(log d)` per greedy step.
      Needs exactness strategy (floating-point filter + exact P1/P2 verify).
- [ ] Prove/verify that the vertex-kernel bound `O(V²(1 + log(E/V)))` carries
      over to 3D with that index.
- [ ] 3D counting of reaching edges (`r·g ≤ 0`) is half-space range counting:
      no free `O(log d)` analog; evaluate if ever needed.

## Project
- [x] Repository name: `beacon-attraction-geometric-graphs`.
- [ ] Package names (NuGet, PyPI) and license.

## Thesis corrections
- [x] Recorded in `docs/MODEL.md` §10.
