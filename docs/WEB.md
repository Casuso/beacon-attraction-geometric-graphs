# Web playground

A web page where developers and readers draw a geometric graph, put a beacon on it and see
what the model does: where each vertex's object goes, the kernel, the covers. Its answers
come from the library itself, not from a copy of the model in JavaScript. This file is its
design, written top to bottom: the features first, then the page, the engine and the build.

## Decided

- **The Rust crate, compiled to WebAssembly, computes every answer.** The page is HTML and
  JavaScript; a thin wrapper crate exposes the library's queries to it through wasm-bindgen.
  So the page shows what the conformance-tested library answers, exactly (`i128` and big
  integers), and the model is not implemented a fourth time.
- **A static page, with no server.** The same files open from a clone of the repository, with
  any local static server, and can be hosted as plain files (GitHub Pages, Phase 4, where the
  explainer will be published too).
- **Sequential.** The page makes the plain calls, never the `_with` ones, so it never builds a
  thread pool. Whether rayon compiles and stays out of the way in the browser is checked
  first.
- **No time limits.** `std::time::Instant` panics in the browser, and the crate reads it only
  for a cover's time limit (`rust/src/cover/covers.rs`). The page passes none, and a long
  query is stopped another way (see "Still to design").

## Features (agreed)

Numbered as first listed. Each names the library calls behind it; anything the library does
not offer is marked.

### 1. A brief explanation

At the top, four sentences and a legend, for a reader who has never heard of the model:

> Put a beacon on a vertex. An object at any other vertex moves along the edge that brings it
> closer to the beacon fastest, and keeps moving while its distance shrinks; it has no memory
> and no momentum. It ends at the beacon (the vertex is attracted), stuck at a vertex (two
> edges equally steep, or none that descends), or stuck inside an edge, at its point closest
> to the beacon (a dead point). Every answer here is computed exactly, with integers, by the
> library's Rust implementation.

- **A legend** of the three ends, with the colors and marks the drawing uses.
- **Explanations in place:** the panel of each feature says in one line what it shows (the
  kernel: the vertices that, as beacons, attract every vertex; a cover: beacons that together
  attract every vertex).
- **Links** to the explainer (the three predicates worked by hand) and to `MODEL.md`.

### 2. A graph to start with

The page opens on the explainer's playground graph (9 vertices, 12 edges, the conformance
case `playground`), with beacon 0, which shows the three ends at once:

- 0, 3 and 8 are attracted (8 → 3 → 0);
- 1, 2, 4 and 5 end at the dead vertex 1, where no edge descends (5 → 4 → 1);
- 6 and 7 end at the dead point (40/17, 160/17) on {6, 8}.

The graph is connected and its kernel is {5, 8}, so 0 is not in it, and selecting 5 or 8
shows a beacon that attracts everything. The explainer and the page share the graph.

### 3. Editing the graph

- **Vertices:** click empty space to add one, drag one to move it, delete one.
- **Deleting renumbers, as the library does** (`remove_vertex`, MODEL.md §2, "Removing a
  vertex"): the vertex's links go, and every vertex above it takes the id one below its own.
  The drawing shows the ids, so the change is visible, and the page, the library's answers and
  a saved file always share one numbering. The beacon and the selected vertex follow their
  vertex to its new id; deleting the beacon clears it. The library's removal is costly on
  large graphs, `O(V·d + E)`, but at the page's sizes it takes well under a millisecond.
- **One copy of the graph: the library's.** The engine keeps a mutable graph and every edit
  is a call on it; the page keeps no graph data of its own, and draws what the library gives
  back (its vertices' coordinates and its links). A change the library rejects leaves its
  graph unchanged (MODEL.md §2), so nothing needs undoing, and saving reads the graph from it.
- **Links:** drag from one vertex to another to add an edge, click an edge to remove it. A
  switch makes the graph directed: links become arcs, drawn with arrows, and a two-way link is
  both arcs (`to_directed()`, `to_undirected()`).
- **Exact coordinates:** vertices snap to a grid of whole numbers by default; a setting picks
  the decimals (0.1 is one decimal, `decimals` 1). A selected vertex shows its coordinates,
  which can be typed. Coordinates go to the library as decimal strings, so 0.1 stays exact.
- **The library validates:** a change it rejects (a vertex inside a segment, two vertices at
  one position; MODEL.md §2) does not happen, and its error is shown in words. While a vertex
  is dragged, each move is a `move_vertex`: a rejected one leaves the vertex at its last valid
  place.
- **Live answers:** while a vertex is dragged, the beacon's results are recomputed at every
  move, so the reader sees attraction change with the geometry. The kernel and the covers are
  computed when asked (6, 7), and cleared when the graph changes.

### 4. Loading another graph

- **Examples:** a menu of the 2D conformance cases that teach something: `three-ends` (one
  of each end), `tie-at-vertex`, `stop-inside-edge`, `disconnected`, `components-mixed`,
  the directed playground graphs, `hub-2d`, `random-geometric-2d` (300 vertices). They are
  committed, so the page can bundle them.
- **A file:** open or drop a JSON file in the conformance format (`conformance/README.md`,
  "Graphs"); a scenario file (`scenarios/README.md`) is that format too, and its first beacon
  is selected.
- **Saving:** download the current graph in the same format, so a graph drawn on the page can
  become a conformance case or a test.
- **Limits:** 2D and 3D (feature 8; four dimensions or more are refused with a message), and
  up to a few thousand vertices, which an SVG drawing handles; a larger file is refused too.
  The examples include the 3D cases: `3d-path`, `3d-hub`, `hub-3d`, `random-geometric-3d`
  and their directed versions.

### 5. Beacons and their results

- **Choosing the beacon:** click a vertex in beacon mode. The beacon can be dragged like any
  vertex.
- **The forest** (`attraction_forest(b)`): every vertex colored by its end, and an arrow from
  each vertex to its next vertex along its edge, so the attraction trees can be seen. Dead
  points are marked at their exact position, shown as fractions; dead vertices show their
  reason (tie or no descent).
- **A summary:** how many vertices `b` attracts, and how many end at each dead vertex and
  dead point.
- **One vertex's path** (`attraction_path(b, v)`): hover or select `v` to highlight its path
  and list it, as in "7 → 6 → dead point (40/17, 160/17) on {6, 8}" under beacon 0.
- **Is `b` in the kernel?** The summary answers it: `b` is in the kernel exactly when it
  attracts every vertex, and the vertices it does not attract are the reason when it is not.

### 6. Kernel and components

- **The kernel** (`kernel()`): the kernel's vertices highlighted. When it is empty, the panel
  says why: the graph is disconnected, or every candidate leaves some vertex unattracted.
- **One vertex** (`is_in_kernel(v)`): answered by 5's summary, which also shows which
  vertices `v` fails to attract; the panel can test a vertex without changing the beacon.
- **Components:** they matter in this model, so the page shows them.
  - Attraction never leaves a component, so a disconnected graph has an empty kernel. The
    panel then gives each component's kernel (`component_kernel(v)` for one vertex of each),
    and a cover needs a beacon in every component.
  - The drawing outlines each component, or shades it lightly, and the panel counts them; in a
    directed graph they are the weak components.
  - **From the library:** `components()` (MODEL.md §6, "Components"; public in the three
    languages since 2026-12-01) gives the number of components, each vertex's component
    number, and each component's vertices.

### 7. Covers (optional)

- **Computed covers:** `minimum_cover(None)` for small graphs, `greedy_cover(None)` for larger
  ones. Their beacons are marked, each vertex is colored by a beacon that attracts it, and the
  panel shows the size, the lower bound and whether the cover is optimal.
- **Stopping:** the exact cover can take long on a few hundred vertices, so a running query has
  a Stop button (see "Still to design").

### 8. The view: zoom, pan and 3D

- **Zoom:** the mouse wheel or a trackpad pinch, centered on the pointer, and a pinch on a
  phone. **Pan:** dragging empty space in 2D; in 3D, where that drag turns the view, dragging
  with Shift or two fingers. **Fit:** a button that frames the whole graph, also used after
  loading one. The view changes how the graph is drawn, never its coordinates; ids hide when
  the vertices are too close to read them.
- **Drawing through a projection.** The page draws every graph through one projection; in 2D it
  changes nothing, so 2D and 3D share the same drawing, picking and panels. The view is
  orthographic (no perspective): a move on the screen is then the same move at every depth.
  The projection computes in floating point to draw only; no decision depends on it.
- **Turning a 3D graph:** dragging empty space rotates it, and the rotation stays when the
  drag is released. Buttons give the three axis views: front (x, y), top (x, z) and side
  (y, z). Vertices are drawn far ones first, and the pointer picks the nearest.
- **Editing in 3D, in the plane that faces the screen.** Dragging a vertex moves it in the plane
  through it that faces the screen; to change its depth, the reader turns the view and drags
  again. A click on empty space adds a vertex in the plane through the selected vertex, or
  through the graph's center when none is selected. The point is snapped to the grid, each
  coordinate rounded: in an axis view a drag changes exactly two coordinates, while in a tilted
  view the snap may change the third a little. Example: turned 30° about the vertical axis,
  the screen's right is (0.87, 0, 0.5), so the vertex (2, 1, 3) dragged one unit right lands at
  (2.87, 1, 3.5) and snaps to (3, 1, 4); in the front view the same drag gives (3, 1, 3).
- **Depth shown:** while a vertex is dragged its coordinates show, and a faint line drops from
  it to a ground grid. Typed coordinates stay available for exact values.
- **Order of building:** 2D first, already through the projection, then the 3D view and its
  editing.

### Not in the first version

- **Four dimensions or more.** The library handles them, but a projection of them shows
  nothing a reader can follow; such files are refused with a message.
- **The points inside edges.** MODEL.md also attracts the interiors of edges (R8, R9); the
  library's queries answer for vertices only.
- **The numbers behind each step:** which neighbors descend, and their P2 comparisons. The
  library does not return them; the explainer works them by hand.
- **The neighbor indexes and the parallel options:** a performance matter, not the model's.
- **Sharing a graph by its URL.** It could come later, encoded in the URL's fragment.
- **A cover by hand:** the reader picks a set of beacons and sees which vertices they attract
  together (one `attraction_beacon_tree(b)` per beacon) and which are left, then compares with
  the minimum cover.

## Decisions on the features

The questions the features raised, all decided; kept as the record of the choices.

1. **The features above:** decided, complete for the first version.
2. **Components:** decided, a public query of the library (feature 6).
3. **The starting graph:** decided, the playground graph with beacon 0 (feature 2).
4. **Deleting vertices:** decided, with the library's renumbering (feature 3).
5. **The cover by hand:** decided, later ("Not in the first version").

## Still to design

- **The page:** its layout on a wide screen and on a phone, the modes (edit, beacon, kernel,
  cover), and the drawing's marks and colors (the view's controls are feature 8).
- **The engine:** the wrapper crate's calls, in what form graphs and results cross to
  JavaScript, and running in a Web Worker, so that a long query never freezes the page and
  Stop ends the worker.
- **The build and hosting:** the WebAssembly target and wasm-bindgen, where the built files
  live (committed, or built by CI and published to GitHub Pages), and how to open the page
  from a clone.
- **Tests:** the engine's answers against the conformance cases, and the page's behavior.
