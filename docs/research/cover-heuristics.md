# Greedy cover: heuristics research

Background for `GreedyCover` (PLAN.md, Phase 5): a cover for graphs too large for the attracted
sets that `MinimumCover` computes, one beacon tree per vertex. Research of 2026-11-26. The
prototypes and raw data stayed in the session's scratchpad; this note keeps the method and the
numbers.

**Outcome:** the recommended algorithm (section 4) became `GreedyCover`, specified in MODEL.md
§9 with `k = 16` and SplitMix64 for the random draws. It later gained a first step, the kernel
test of `MinimumCover`, which closes the gap on small kernels (section 5), and sends the
components of at most 256 vertices to the exact algorithm.

The questions:
1. Which heuristics are worth considering: general set-cover heuristics, and geometric ones?
2. Do 2D graphs, planar 2D graphs and 3D graphs behave differently?
3. Does a vertex on the convex hull attract more vertices, independently of its degree?

## 1. Summary

1. **The hull does not help, independently of degree.**
   - On sparse random graphs, hull vertices attract less: in 2D at average degree 6, 4.9% of the
     graph against 12.5% at the core. But they also have half the neighbors (2.9 against 6.0),
     and at equal degree the difference mostly disappears.
   - On triangulations, hull vertices attract slightly more (99.4% against 96%), and there
     they have more neighbors (7.4 against 6.0).
   - What does matter is depth: in sparse graphs, vertices deeper inside attract more (section
     2.3). Hull vertices matter the other way round: they are the hardest to cover.
2. **Triangulations and grids are easy; sparse graphs are not.**
   - Delaunay triangulations (2D and 3D) and king's grids have kernel vertices (5 to 100% of
     them), so one beacon covers them, and `MinimumCover`'s kernel shortcut finds it.
   - The proof is in section 2: in a triangulation, a step can only fail by stopping at a
     dead point near the beacon.
   - Sparse graphs (random geometric graphs of low degree, Gabriel graphs, trees, sparse 3D
     graphs) need many beacons, and there the heuristic matters.
3. **The candidates matter much more than the seed rule.**
   - Restricted to the seed and its neighbors, the greedy is 1.5 to 2.5 times the minimum on
     sparse random graphs, because the beacons with large basins are usually several hops away.
   - Six seed rules, including an oracle that knows every attracted set, made little
     difference.
4. **Recommended: a pool greedy, then prune, then swaps (section 4).**
   - **Pool greedy:** each round adds to a pool the trees of the hardest uncovered vertex, of its
     out-neighbors, and of k random beacons. It then takes the pool's best, with lazy gains.
   - **Prune:** drop the beacons that the others make redundant.
   - **Swaps:** replace two or more beacons by one tree from the pool.
   - **Results:** within 1.0 to 1.4 of the minimum on 2,000-vertex graphs (one exception:
     1.67), with work linear in n. At 128,000 vertices it takes 0.3 to 28 s.

## 2. Where attraction fails

A vertex `v` fails under beacon `b` in one of three ways (MODEL.md §4, §5):

- **Dead cone** (no descent, R3): every edge of `v` is at 90° or more from `vb`. In 2D this
  happens exactly when `b`'s direction falls in a gap of more than 180° between consecutive
  neighbors of `v`.
- **Dead point** (P3): the steepest edge `vw` stops short, `t < 1`. With `θ` the angle between `vw`
  and `vb`, `t = |vb| cos θ / |vw|`, so this means `|vb| cos θ < |vw|`.
- **Tie** (R2).

### Triangulations: P1 never fails

In a triangulation whose simplices fill the convex hull of the vertices (Delaunay, in any
dimension), no vertex is ever in a dead cone, whatever the beacon.

*Proof.* The point `v + ε·vb`, for a small `ε > 0`, lies in the hull, so it lies in a simplex
incident to `v`. That simplex has vertices `v, w₁, …, w_d`. So `vb = Σ λᵢ·vwᵢ` with every
`λᵢ ≥ 0`. Then `0 < vb·vb = Σ λᵢ (vwᵢ·vb)`, so some `vwᵢ·vb > 0`: the edge `vwᵢ` passes P1. ∎

So in a triangulation, attraction fails only at dead points and ties. Dead points also stay
near the beacon. In 2D, the direction `vb` falls inside one triangle's angle at `v`, so the
steepest edge has `θ` at most half that angle.

Example: an angle of 100° at `v`, with `b`'s direction in the middle, gives `θ ≤ 50°`. With an
edge of length 1, the step reaches `w` as soon as `|vb| ≥ 1/cos 50° ≈ 1.56`. If no angle exceeds
120°, every vertex farther from `b` than twice its longest edge reaches its next vertex.

This matches a known result: compass routing, which always takes the edge closest in angle to the
target (P2's choice), always reaches the target in a Delaunay triangulation (Kranakis, Singh,
Urrutia 1999). Beacon attraction is compass routing that must also reach each next vertex.

### Sparse graphs: dead cones, and shadows

Take a vertex with `k` neighbors in random directions:

| `k` | has a dead cone somewhere (2D: `k/2^(k−1)`) | a given beacon direction is in it (`2^−k`) |
|--:|--:|--:|
| 4 | 50% | 6.3% |
| 6 | 19% | 1.6% |
| 10 | 2.0% | 0.10% |
| 14 | 0.17% | 0.006% |

A vertex in a dead cone is a dead vertex, and it captures every vertex whose path reaches it,
like a shadow behind it as seen from `b`.

- A shadow's angular width, seen from `b`, shrinks like one over its distance from `b`.
- So the shadows of the dead vertices within a radius `R` add up linearly with `R`, and they
  close off `b`'s basin at a radius set by the degree, not by `n`.

This model is an explanation, not a proof. It predicts that basins have a bounded size and that
covers grow linearly with `n`, which the scaling data confirms (section 3.5).

Boundary vertices have neighbors on one side only. Directions along or out of the boundary fall
into their dead cones, so they are hard to attract. A beacon near the boundary is seen along the
boundary by many of them, which is why sparse graphs favor deep beacons.

### Dominating sets

By MODEL.md §6, result 8, every dominating set of an undirected graph is a cover: each vertex
outside it has a neighbor in it, which attracts it. In a directed graph, the same holds for a set
that every other vertex has an arc into.

So the cover number is at most the domination number. The thesis's `⌊n/2⌋` bound is Ore's
theorem (1962) on domination, with the same 2-coloring proof. Dominating sets need no
attraction at all, but they ignore how far attraction reaches.

## 3. Experiments

**Setup.**
- **Graphs:** the 2D families of `tools/research/measure.py` (jittered king's grid, Delaunay,
  Gabriel, minimum spanning tree, random geometric graphs of average degree 6, 10 and 14), plus
  3D ones (jittered king's grid with 26 neighbors, Delaunay, random geometric graphs of degree
  8 and 14).
- **Size:** about 2,000 vertices, the largest component, 3 seeds each.
- **Depth:** each vertex's convex layer, from onion peeling: 0 on the hull, 1 on the hull of the
  rest, and so on. It is normalized to 0 to 1.
- **Measured with the library:**
  - every attracted set;
  - every vertex's attractor count;
  - the exact cover (`MinimumCover`, then named `Cover`, 60 s limit; two families hit it, so
    their reference is the best cover found).
- **Heuristics:** simulated on the precomputed sets, counting the beacon trees each would have
  computed. The work is the number of tree vertices computed, divided by `n`.
- **Scaling (section 3.5):** the recommended heuristic computing trees on demand, at 2,000 to
  128,000 vertices.

### 3.1 Exact covers

| Family | Mean degree | Kernel vertices | Minimum cover | Exact time |
|---|--:|--:|--:|--:|
| 2D king's grid | 7.7 | 100% | 1 | < 1 ms |
| 2D Delaunay | 6.0 | 66% | 1 | 3 ms |
| 2D Gabriel | 3.9 | 0 | 2 | 0.5 s |
| 2D random geometric, degree 14 | 13.6 | 1.1% | 1 | 4 ms |
| 2D random geometric, degree 10 | 9.7 | 0 | 3.3 | 0.4 s |
| 2D random geometric, degree 6 | 5.9 | 0 | 22.3 (bound 16.7) | 60 s limit |
| 2D minimum spanning tree | 2.0 | 0 | 146 (7.3% of `n`) | 35 ms |
| 3D king's grid | 22.1 | 100% | 1 | 1 ms |
| 3D Delaunay | 15.1 | 5.3% | 1 | 8 ms |
| 3D random geometric, degree 14 | 12.2 | 0 | 2 | 1 s |
| 3D random geometric, degree 8 | 7.2 | 0 | 7.7 (bound 5) | 60 s limit |

The exact search struggles on sparse random graphs at only 2,000 vertices. It solves spanning
trees fast, through the reductions.

### 3.2 Who attracts the most

The attracted share `|A_V(b)| / n`, by the beacon's depth:

| Family | Degree: hull / interior | Hull | Outer quarter | Third quarter | Core | Hull − interior, same degree |
|---|--:|--:|--:|--:|--:|--:|
| 2D Delaunay | 7.4 / 6.0 | 0.994 | 0.962 | 0.961 | 0.964 | +0.022 |
| 2D Gabriel | 2.3 / 4.0 | 0.709 | 0.757 | 0.778 | 0.783 | −0.021 |
| 2D random geometric, degree 14 | 6.9 / 13.6 | 0.831 | 0.869 | 0.883 | 0.896 | +0.035 |
| 2D random geometric, degree 10 | 5.1 / 9.8 | 0.501 | 0.539 | 0.590 | 0.667 | +0.022 |
| 2D random geometric, degree 6 | 2.9 / 6.0 | 0.049 | 0.072 | 0.098 | 0.125 | −0.015 |
| 2D minimum spanning tree | 1.3 / 2.0 | 0.006 | 0.009 | 0.009 | 0.008 | 0.000 |
| 3D Delaunay | 19.4 / 14.9 | 0.965 | 0.947 | 0.950 | 0.949 | +0.007 |
| 3D random geometric, degree 14 | 6.5 / 12.5 | 0.744 | 0.758 | 0.778 | 0.773 | +0.105 |
| 3D random geometric, degree 8 | 4.1 / 7.3 | 0.246 | 0.271 | 0.332 | 0.362 | +0.024 |

The king's grids attract everything from every vertex.

The last column averages, over each degree, the hull vertices' share minus the interior vertices'
share, weighted by the hull vertices. It is small and changes sign, so the hull has no
consistent effect of its own. The beacon's own degree correlates positively with its share
everywhere (Spearman 0.1 to 0.46).

### 3.3 Who is hardest to cover

The share of beacons that attract a vertex, `|C(v)| / n` (smaller is harder):

| Family | Hull | Core | Spearman with depth | Spearman with degree |
|---|--:|--:|--:|--:|
| 2D random geometric, degree 6 | 0.057 | 0.115 | 0.37 | 0.23 |
| 2D random geometric, degree 10 | 0.519 | 0.641 | 0.29 | 0.09 |
| 2D Gabriel | 0.743 | 0.803 | 0.31 | 0.16 |
| 3D random geometric, degree 8 | 0.248 | 0.367 | 0.44 | 0.33 |
| 3D Delaunay | 0.924 | 0.955 | 0.53 | 0.05 |
| 2D minimum spanning tree | 0.006 | 0.008 | 0.01 | 0.37 |

Outer vertices are the hardest to cover. Depth predicts hardness better than degree, except in
trees.

### 3.4 Heuristics

Cover size against the minimum (or the best known), averaged over 3 seeds. All variants prune
redundant beacons at the end. The work is in tree vertices computed per vertex of the graph.

| Family | Dominating set | Seed + neighbors | Pool + 16 random, swaps | Greedy over all sets |
|---|--:|--:|--:|--:|
| 2D random geometric, degree 6 | 1.45 (34) | 1.70 (8) | 1.18 (41) | 1.08 (177) |
| 2D random geometric, degree 10 | 1.81 (157) | 2.31 (11) | 1.31 (50) | 1.31 (1,187) |
| 2D random geometric, degree 14 | 2.33 (184) | 2.33 (6) | 1.67 (33) | 1.00 (1,805) |
| 2D Gabriel | 1.67 (400) | 1.83 (9) | 1.33 (35) | 1.17 (1,533) |
| 2D minimum spanning tree | 1.31 (7) | 1.49 (3) | 1.08 (13) | 1.09 (17) |
| 3D random geometric, degree 8 | 1.51 (108) | 2.26 (10) | 1.39 (63) | 1.18 (617) |
| 3D random geometric, degree 14 | 1.50 (182) | 2.50 (14) | 1.33 (35) | 1.17 (1,575) |
| 3D Delaunay | 1.00 (177) | 1.33 (15) | 1.00 (33) | 1.00 (1,900) |

The 2D Delaunay graphs and both king's grids give 1.00 everywhere.

**Variants tried, and what they showed:**

- **Seed rules** (with the seed's closed neighborhood as candidates): fewest neighbors,
  outermost layer, widest neighbor gap, random, nearest to the centroid of the uncovered
  vertices, farthest from the chosen beacons, and an oracle that takes the vertex with the
  fewest attractors.
  - Most land close to each other, and the oracle is no better than fewest neighbors.
  - Farthest-first is clearly better on denser random graphs: 1.64 against 2.31 at degree 10
    in 2D, and 1.67 against 2.50 at degree 14 in 3D. But it needs distances to every chosen
    beacon.
- **Candidates:**
  - **Two hops instead of one:** better, about 2 times the work.
  - **The seed and only its busiest neighbor:** cheaper and worse.
  - **Random extra candidates each round:** clearly better.
  - **A pool that keeps every computed tree:** better again.
  - **Random candidates drawn only from the uncovered vertices:** mixed results.
- **A random sample computed up front** (2% or 5% of the vertices): good on sparse graphs, but
  its work grows like `n²` on dense ones (95 times `n` on 2,000-vertex triangulations). Random
  candidates added per round adapt better: dense graphs need few rounds, so few samples.
- **More random candidates per round** (8, 16, 32): quality improves steadily, and the work
  grows about linearly with the number.
- **Swaps** (no new trees): they improve most variants by 5 to 15%, sometimes reaching greedy
  over all sets (for example 1.08 against 1.09 on spanning trees).
- **A dominating set, then pruning:** good on sparse graphs, but it computes a tree for each of
  its many beacons. That is quadratic work on dense graphs (400 times `n` on Gabriel graphs).

### 3.5 Scale

The recommended heuristic, computing trees on demand:
- seeds come from a priority queue by out-degree;
- the candidates of a round are computed in parallel;
- gains are lazy, in a priority queue;
- the swap pass checks only the chosen beacons that overlap each candidate.

Times are on all cores of an Apple M1 Pro.

| Family | Cover at 2,000 (minimum) | at 8,000 (minimum) | at 128,000 | Work / `n` at 2,000 → 128,000 | Time at 128,000 |
|---|--:|--:|--:|--:|--:|
| 2D minimum spanning tree | 154 (148) | 669 (620) | 10,367 | 14 → 14 | 1.6 s |
| 2D random geometric, degree 6 | 28 (22) | 91 (82) | 1,355 | 39 → 50 | 4.3 s |
| 2D random geometric, degree 10 | 3 (3) | 12 (7) | 59 | 47 → 97 | 6.9 s |
| 2D Delaunay | 1 (1) | 1 (1) | 1 | 20 → 20 | 0.3 s |
| 3D random geometric, degree 8 | 13 (8) | 18 (13) | 91 | 75 → 148 | 28 s |

The work per vertex stays roughly constant, so the heuristic is linear in `n`. The 3D sparse
graphs have the largest trees, which makes them the slowest.

The plain seeded greedy (seed and neighbors, no pool, no swaps) found 13,907, 2,108, 99 and 194
beacons on the same 128,000-vertex graphs (in the table's order, without Delaunay). The
recommended heuristic's covers are 25 to 53% smaller. With a full scan for each seed, the plain
greedy also took 20 s on the spanning tree, against 1.6 s with the queue.

## 4. Options, and the recommendation

| Approach | Quality | Work | Verdict |
|---|---|---|---|
| Greedy over all sets (`MinimumCover` with a zero time limit, plus pruning) | best: 1.0 to 1.3 | every tree, quadratic | only where the sets are affordable, which `MinimumCover` already covers |
| Local search on full sets (RWLS), Lagrangian (CFT) | very good on benchmarks | needs every set | same: a possible improvement to `MinimumCover`'s time-limited result |
| Dominating set, then pruning | 1.0 to 2.3 | a tree per beacon of the set, quadratic on dense graphs | no |
| Seed and its neighbors | 1.3 to 2.5 | smallest | too weak alone |
| Pool, k random per round, prune, swaps | 1.0 to 1.4 (one 1.67) | linear, about 13 to 150 times `n` | **recommended** |
| Geometric picks: hull or depth | the hull attracts less | depth needs the convex layers | no; depth matters as a cause, but random candidates find the deep beacons without computing it |

**The recommended algorithm**, per component, sketched for the spec:

1. Order the vertices by out-degree, fewest first, smallest id on ties: these are the seeds.
2. While some vertex is uncovered:
   1. Take the first uncovered seed.
   2. Add to the pool the seed, its out-neighbors, and `k` beacons drawn from a specified
      pseudo-random generator. Compute the trees that are missing, in parallel.
   3. Choose the pool beacon that attracts the most uncovered vertices, the smallest id on
      ties. Gains are lazy: a stale gain only shrinks.
   4. If the seed is still uncovered, it is tried again in the next round.
3. Prune: walk the chosen beacons from the last to the first, and drop each one whose vertices
   the others all attract.
4. Swap: for each pool beacon in ascending order, if adding it makes two or more chosen beacons
   redundant, replace them by it. Repeat until no pool beacon does.

`k = 16` is a reasonable default: 32 improved quality further, at about 1.6 times the work.
Each round makes progress, since the seed's own tree covers it. Every step is deterministic
once the generator is fixed, so conformance can check the beacons themselves.

**Parallelism:** the components in parallel and, within a round, the missing trees in
parallel, under the shared thread limit (`ParallelLoop.WithSharedLimit`). The rounds and the
swap pass are sequential.

**Lower bound:** weak. One per component, or its number of vertices that no arc leaves, if
larger: such a vertex is attracted only by itself. So `IsOptimal` holds only in easy cases.

## 5. Open questions

- **Small kernels.** On 2D random geometric graphs of degree 14, about 1% of the vertices are
  kernel vertices. `MinimumCover` finds one at once, but the heuristic returns 2 beacons. A kernel
  test with a budget (for example, the steps the greedy spent) would close the gap. It could be
  part of the later hybrid with `MinimumCover`.
- **`MinimumCover`'s start.** Its greedy incumbent is not pruned, and the search hits its time
  limit on sparse random graphs at 2,000 vertices. Pruning and swaps on the incumbent would
  tighten the search, and improve the result whenever the limit stops it.
- **Sparse attracted sets.** On graphs with small basins (trees, sparse random graphs), all
  attracted sets cost only about `n` times the basin size to compute. There, `n²`-bit sets, not the
  trees, limit `MinimumCover`. Sorted lists would let it go much further.
- **The generator.** The spec needs a pseudo-random generator that every language reproduces,
  such as SplitMix64 with a fixed seed per component.
- **Seeds.** Farthest-first seeds helped on denser random graphs, but they need distances to
  every chosen beacon. Fewest neighbors needs nothing beyond the graph.

## 6. The implementation

`GreedyCover` is section 4's algorithm as MODEL.md §9 specifies it. Its random candidates come
from SplitMix64, started at 0 in each component, where the prototype used .NET's `Random`, so
it draws other candidates. On the graphs of about 2,000 vertices of section 3, averaged over
the 3 seeds, against the best cover known: the exact search's, minimum except where its 60 s
limit stopped it (marked).

| Family | Best known | `GreedyCover` | Ratio | Prototype (section 3.4) |
|---|--:|--:|--:|--:|
| 2D minimum spanning tree | 146.3 | 159.0 | 1.09 | 1.08 |
| 2D random geometric, degree 6 | 22.3 (limit) | 26.3 | 1.18 | 1.18 |
| 2D random geometric, degree 10 | 3.3 | 4.7 | 1.42 | 1.31 |
| 2D random geometric, degree 14 | 1 | 1.3 | 1.33 | 1.67 |
| 2D Gabriel | 2 | 2.7 | 1.33 | 1.33 |
| 3D random geometric, degree 8 | 7.7 (limit) | 10.0 | 1.31 | 1.39 |
| 3D random geometric, degree 14 | 2 | 2.7 | 1.33 | 1.33 |
| Delaunay and king's grids, 2D and 3D | 1 | 1 | 1.00 | 1.00 |

The ratios are the means of each seed's ratio. They match the prototype's within what three
seeds can tell apart.

At scale, on the graphs of section 3.5, on one thread and on all ten cores:

| Family | Cover at 128,000 | Prototype's | Time, 1 thread / all cores | Prototype's, all cores |
|---|--:|--:|--:|--:|
| 2D minimum spanning tree | 10,378 | 10,367 | 1.1 s / 0.74 s | 1.6 s |
| 2D random geometric, degree 6 | 1,339 | 1,355 | 3.6 s / 1.2 s | 4.3 s |
| 2D random geometric, degree 10 | 63 | 59 | 8.7 s / 1.8 s | 6.9 s |
| 2D Delaunay | 1 | 1 | 1.4 s / 0.22 s | 0.3 s |
| 3D random geometric, degree 8 | 97 | 91 | 26 s / 4.8 s | 28 s |

The first version spent most of a parallel run in the swaps, which are sequential. Each set of
the pool joined the cover and left it again, at a cost of its size. The fix counts, for each
set of the cover, the elements it covers alone. A set of the pool can only replace the sets
whose elements covered alone it holds, so reading the counts rules out almost every one. The
covers stayed the same, and the swaps went from 0.6 to 2.2 s down to 13 to 170 ms on graphs
of 32,000 to 128,000 vertices. All cores now make the random graphs 3 to 5.5 times faster
than one thread, against about 2 before. The spanning tree gains only 1.5 times: its trees
are small, and it needs thousands of rounds.

## Sources

- Biro, Iwerks, Kostitsyna, Mitchell, [Combinatorics of beacon routing and coverage](https://typeset.io/pdf/combinatorics-of-beacon-routing-and-coverage-57c98zmm3d.pdf) (CCCG 2013): beacon coverage of polygons is NP-hard, with combinatorial bounds.
- Kostitsyna, Kouhestani, Langerman, Rappaport, [An optimal algorithm to compute the inverse beacon attraction region](https://arxiv.org/pdf/1803.05946) (SoCG 2018).
- Bae, Shin, Vigneron, [Improved bounds for beacon-based coverage and routing in simple rectilinear polygons](https://arxiv.org/pdf/1505.05106).
- Cleve, Mulzer, [Combinatorics of beacon-based routing in three dimensions](https://arxiv.org/pdf/1712.07416) (LATIN 2018).
- Kranakis, Singh, Urrutia, [Compass routing on geometric networks](https://www.matem.unam.mx/~urrutia/online_papers/comprout.pdf) (CCCG 1999): compass routing works on Delaunay triangulations.
- Bose, Morin, [Online routing in triangulations](https://typeset.io/papers/online-routing-in-triangulations-je1xaeo3li): greedy routing works on Delaunay triangulations; compass routing can loop on others.
- Mirzasoleiman, Badanidiyuru, Karbasi, Vondrák, Krause, [Lazier than lazy greedy](https://arxiv.org/pdf/1409.7938) (AAAI 2015): stochastic greedy on sampled candidates.
- Gao, Yao, Weise, Li, [An efficient local search heuristic with row weighting for the unicost set covering problem](https://cgao3.github.io/files/RWLS.pdf) (EJOR 2015).
- Caprara, Fischetti, Toth, [A heuristic method for the set covering problem](https://ideas.repec.org/a/inm/oropre/v47y1999i5p730-743.html) (Operations Research 1999).
- Amit, Mitchell, Packer, [Locating guards for visibility coverage of polygons](https://worldscientific.com/doi/10.1142/S0218195910003451): greedy on candidate guards, with witness lower bounds.
- de Rezende, de Souza, Friedrichs, Hemmer, Kröller, Tozoni, [Engineering art galleries](https://arxiv.org/pdf/1410.8720), and the [art gallery problem project](https://www.ic.unicamp.br/~cid/Problem-instances/Art-Gallery/): discretized set cover with ILP.
- Marathe et al., [Geometry based heuristics for unit disk graphs](https://arxiv.org/abs/math/9409226); da Fonseca et al., [Efficient sub-5 approximations for minimum dominating sets in unit disk graphs](https://arxiv.org/pdf/1204.3488).
