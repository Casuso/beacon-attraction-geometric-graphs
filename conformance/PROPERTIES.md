# Shared properties

The JSON cases in this folder fix exact results on chosen graphs. The properties below are
checked on **random** graphs, by every implementation, with its own property-testing tool
(CsCheck in C#; for example Hypothesis in Python and proptest in Rust). The random graphs
themselves are not shared: each tool generates and shrinks its own. What is shared is the
claim, the **oracle** it is checked against, and the **recipe** for the graphs, so that every
implementation tests the same things on the same kind of input.

Each property names the C# test that implements it (in
`dotnet/tests/BeaconAttraction.Tests/Properties/`), as a worked example.

## Recipes

The random graphs are small and dense on purpose: small integer coordinates make collinear
points, ties, right angles and dead points frequent, which is where exact arithmetic matters.

| Recipe | Graphs |
|---|---|
| **Small** | 1 to 9 distinct points with integer coordinates in [−3, 3]^d, d = 2 and 3. Undirected: up to 20 random edges. Directed: up to 24 random links, about a third of them two-way. Links that would make the graph invalid are skipped. |
| **Medium** | 12 to 20 distinct points of [−4, 4]^d and 30 to 90 random edges, d = 2 and 3; directed: each edge's two arcs, then each arc removed with probability 0.3. Links that would make the graph invalid are skipped. About one undirected 2D graph in eight needs the cover's search after its reductions. |
| **Grid** | Up to 20 distinct points of [−4, 4]² with up to 80 random edges (2D), or up to 40 points of [−3, 3]^d with up to 300 (d = 3 to 6). Each graph also scaled by 2^40, so the arithmetic changes (MODEL.md §8.2) but no result may. |
| **Hub** | One vertex at the origin with 20 to 80 neighbors at random points of [−1000, 1000]^d, and up to 20 more vertices as beacons, d = 3 to 6. |
| **Large** | 1,100 to 1,500 distinct random points of [−10⁴, 10⁴]^d (d = 2 to 4), each joined to 1 to 6 random vertices, and one vertex to 60 more. Built without validation: only the comparison matters. |
| **Operations** | Sequences of 1 to 30 operations (add a vertex, add or remove an edge or arcs, move a vertex, remove a vertex) on up to 10 vertices, coordinates mostly on a grid of spacing s in [−3s, 3s] and sometimes anywhere between, with s = 1, 6, and 10⁶ at six decimals. |
| **Components** | Vectors mixing small components (−6 to 6, for ties and right angles) with components up to the arithmetic bound of the dimension, and the bound itself. |

## Predicates (MODEL.md §5, §7, §8)

| Property | Oracle | Recipe | C# test |
|---|---|---|---|
| P1, P2, P3, the angular order and the half-space test give the same answer in fixed-width and in unbounded integers. Only for implementations with a fixed-width path. | unbounded integers | Components | `PredicateProperties` |
| In 2D, P2's tangent form and cosine form agree. | the other form | Components | `P2_TangentForm_Equals_CosineForm_…` |
| P2 and the angular order are antisymmetric: swapping the two directions flips the sign. | the swapped call | Components | `P2_IsAntisymmetric`, `AngularOrder_…_IsAntisymmetric` |
| The angular order agrees with an independent exact key: turn the direction clockwise by quarter turns until x > 0 and y ≥ 0, then compare (turns, slope y/x). | the key | Components | `AngularOrder_FollowsTheAngle` |
| When the half-space test rules a half-space out, every direction in it is strictly less steep: it fails P1, or P2 prefers the other direction. | P1 and P2 | Components | `HalfSpaceTest_RulesOutOnlyStrictlyLessSteepDirections` |

## Validation (MODEL.md §2, M2)

| Property | Oracle | Recipe | C# test |
|---|---|---|---|
| Every operation reports exactly the violations of the graph it would make, is accepted when there are none, and leaves the graph unchanged when rejected. Removing a vertex shifts the ids above it, in the model too, and the operations after it are checked against the renumbered graph. Afterwards the graph has the positions and the links of a plain model of it. | brute force over every vertex and segment, from the definition | Operations, 2D and 3D | `EveryOperation_ReportsExactly…` |
| The same with arcs: an arc whose opposite arc exists adds no segment and is never rejected, and a segment stays until its last arc goes. | the same brute force, over segments | Operations, with arcs | `EveryArcOperation_ReportsExactly…` |

## Attraction and kernels (MODEL.md §6)

Checked for **every beacon** of each graph.

| Property | Oracle | Recipe | C# test |
|---|---|---|---|
| The forest covers every vertex exactly once; its ends come in order (the beacon's first, then by their tree's smallest vertex). | the definition | Small | `Results_AreConsistent_ForEveryBeacon` |
| The beacon tree is the forest's tree of the beacon; the tree of each vertex is the forest's tree that contains it. | the forest | Small | same |
| Every path is the branch of its vertex's tree, from it to the end. | the tree | Small | same |
| Every move follows a link the object may use (an edge, or an arc that leaves its vertex) and gets strictly closer to the beacon. | the coordinates | Small | same |
| The vertex kernel and each component kernel are exactly the vertices whose attracted set is the whole graph, or the whole component; the yes-or-no queries agree. | attracted sets, by definition | Small | same |
| The fast arithmetic path gives the results of unbounded integers. Only for implementations with a fixed-width path. | reference mode | Small | same |

## Covers (MODEL.md §6, "Cover"; §9)

| Property | Oracle | Recipe | C# test |
|---|---|---|---|
| The minimum cover attracts every vertex and has the size of a minimum cover. | brute force over sets of beacons, from the attracted sets | Small and Medium, undirected and directed | `CoverProperties.MinimumCover_IsMinimum…` |
| With no time to search, the exact algorithm still returns a cover, and its lower bound and size bracket the minimum. Only for implementations with a time limit. | the brute force | Small and Medium | same |
| The greedy cover attracts every vertex; each of its beacons attracts a vertex that no other of its beacons attracts; the minimum lies between its lower bound and its size. | the attracted sets, and the brute force | Small and Medium, undirected and directed | `CoverProperties.GreedyCover_IsAnIrredundantCover…` |
| The mutable graph, its frozen copy, its precomputed copy and its directed copy give the same covers. For the minimum cover and the greedy cover's small components, only for implementations whose minimum cover does not depend on the form. | the mutable graph | Medium | `EveryFormOfTheGraph_GivesTheSameMinimumCover`, `…GreedyCover` |

## Directed graphs (MODEL.md §2, M1)

| Property | Oracle | Recipe | C# test |
|---|---|---|---|
| An undirected graph and its directed copy (both arcs of every edge) give the same result for every query, mutable, frozen and precomputed. | the undirected graph | Small | `DirectedCopy_GivesTheSameResults` |
| The undirected copy of a directed graph has an edge on each of its segments, and answers every query as the directed graph with every arc made two-way. | that graph, built arc by arc | Small, directed | `UndirectedCopy_IsTheGraphWithEveryArcBothWays` |
| The undirected copy of a directed copy is the original graph. | the original | Small | `UndirectedCopy_OfADirectedCopy_IsTheGraph` |
| A step follows only the arcs that leave its vertex: it is the step taken in the graph whose only links are those arcs. | that graph | Small, directed | `EachStep_FollowsOnlyTheArcsThatLeave` |
| The attraction and kernel properties above hold on directed graphs, with components weakly connected. | as above | Small, directed | `Results_AreConsistent_ForEveryBeacon` (directed) |

## Frozen copies and neighbor indexes (MODEL.md §7)

| Property | Oracle | Recipe | C# test |
|---|---|---|---|
| A frozen copy gives its source's result for every query, undirected and directed. | the mutable graph | Small | `FrozenCopy_GivesTheSameResults` |
| Every index gives the linear scan's step, for every vertex and beacon: the circular order (2D), the cone k-d tree (3D to 6D, with small leaves and scan thresholds, so the trees are deep), and precomputed steps. | the linear scan | Grid, Hub | `CircularIndex_…`, `KDTree_…`, `PrecomputedIndex_GivesTheSameStepsAsTheLinearScan` |
| A precomputed copy answers every query as the copy that computes its steps. | the computing copy | Small to 196 vertices, d = 1 to 4 | `EveryQuery_IsThatOfTheComputedSteps` |
| Structure: in 2D each vertex's neighbors are in strictly increasing angular order; from 3D on each run is grouped by face, and every cut splits its part as MODEL.md §7 says. Only for implementations with these indexes. | the order and the cut rules | Grid | `FrozenNeighbors_AreInAngularOrder`, `FrozenNeighbors_AreArrangedAsTheConeKDTree` |
| The components (MODEL.md §6), from the mutable graph and from its frozen copy, are those of the definition: numbered in the order of their smallest vertex, each ascending, each vertex's number its component's. A frozen copy's kept components (§9) also hold the vertices reached by all of each; only for implementations that keep components. | brute force: the vertices joined to each vertex, the arcs taken either way, and the vertices that every vertex of its component reaches | Small | `Undirected_Components_MatchTheirDefinition`, `Directed_Components_MatchTheirDefinition` |

## Parallel execution

Only for implementations with parallel queries.

| Property | Oracle | Recipe | C# test |
|---|---|---|---|
| Every parallel query gives the sequential result: forests, trees, kernels and the yes-or-no kernel queries, and covers; a frozen copy built in parallel is the sequential one. | the sequential run | Large; exact and jittered king's grids for wide trees; lines of 200 to 400 vertices for kernels; random geometric graphs of 100 to 250 vertices at average degree 2 to 6 for minimum covers, and of 300 to 1,500 vertices at degree 3 to 10 for greedy covers, with and without a thread limit | `ParallelProperties` |
| A frozen copy queried from many threads at once gives every query the result it gives alone. | the query run alone | Large | `FrozenCopy_QueriedFromManyThreads_GivesTheSameResults` |
| The parallel kernel test finds a witness that fails after the ones it tries in order. A vertex `s` above the middle of a line, joined to the line's two ends, and a vertex `t` above `s`, joined to `s` alone: `s` stops at a dead point toward every inner vertex of the line, so it keeps them all out of the kernel, and with the most neighbors it is the last witness. | the sequential kernel test | lines with enough vertices that witnesses remain after the ones tried in order (200 to 400 in C#), with `s` and `t` | `IsInKernel_InParallel_FindsALateFailingWitness` |
