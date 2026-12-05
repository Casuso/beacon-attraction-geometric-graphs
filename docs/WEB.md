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
  any local static server, and are hosted as plain files on GitHub Pages with the explainer
  ("Publishing", below).
- **Sequential.** The page makes the plain calls, never the `_with` ones, so it never builds a
  thread pool. Whether rayon compiles and stays out of the way in the browser is checked
  first.
- **No time limits.** `std::time::Instant` panics in the browser, and the crate reads it only
  for a cover's time limit (`rust/src/cover/covers.rs`). The page passes none.
- **One thread.** The graph, its edits and every query run on the page's own thread, with no
  Web Worker. A WebAssembly call cannot be interrupted while it runs, so the page does not
  respond until Kernel or Cover is done: it shows "Computing…" and lets the browser paint
  it first, and it offers the minimum cover only up to 600 vertices (larger graphs get the
  greedy cover). Measured in WebAssembly (2026-12-01): the minimum cover takes 12 to 82 ms on
  the random graphs of 400 to 600 vertices of `conformance/covers`; at 2,000 vertices, 1.9 s on
  `random-geometric-2d-2k`, and more than a minute on its directed copy, where the greedy cover
  takes about 0.1 s. A worker can come later if long queries need one; the engine's calls would
  not change.
- **It runs:** the crate builds for `wasm32-unknown-unknown`, rayon included, and the plain
  calls run in the browser and in Node with no thread pool (2026-12-01). The module is 1.0 MB,
  247 KB gzipped; a forest of the playground graph takes about 19 µs in it.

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
  "Graphs"), dropped anywhere on the page and one at a time; a scenario file
  (`scenarios/README.md`) is that format too, and its first beacon is selected.
- **Saving:** download the current graph in the same format, so a graph drawn on the page can
  become a conformance case or a test.
- **Limits:** 2D and 3D (feature 8; four dimensions or more are refused with a message), and
  up to a few thousand vertices, which an SVG drawing handles; a larger file is refused too.
  The examples include the 3D cases: `3d-path`, `3d-hub`, `hub-3d`, `random-geometric-3d`
  and their directed versions.

### 5. Beacons and their results

- **Choosing the beacon:** click a vertex in beacon mode, or double-click it. The beacon can be
  dragged like any vertex. A double-click on empty space clears the beacon, and the selection
  with it; with the Add and Delete tools it does not, since their clicks there change the
  graph.
- **The forest** (`attraction_forest(b)`): every vertex colored by its end, and an arrow from
  each vertex to its next vertex along its edge, so the attraction trees can be seen. Dead
  points are marked at their exact position, shown as fractions; dead vertices show their
  reason (tie or no descent).
- **A summary:** how many vertices `b` attracts, and how many end at each dead vertex and
  dead point.
- **One vertex's path,** read from the forest (each vertex's next vertex, to its end): hover or
  select `v` to list it, as in "7 → 6 → dead point (40/17, 160/17) on {6, 8}" under beacon 0.
- **Is `b` in the kernel?** The summary answers it: `b` is in the kernel exactly when it
  attracts every vertex, and the vertices it does not attract are the reason when it is not.

### 6. Kernel and components

- **The kernel** (`kernel()`): the kernel's vertices filled and ringed. When it is empty, the
  panel says why: the graph is disconnected, or every candidate leaves some vertex
  unattracted. In a disconnected graph, each component's own kernel is drawn instead, filled
  and ringed with dashes, with a legend entry "component kernel", so that it does not read as
  the graph's.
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
  ones. Their beacons are marked, and the panel shows the size, the lower bound and whether
  the cover is optimal.
- **Coloring:** each vertex is colored by the beacon it reaches in the fewest steps, the
  smaller beacon on a tie, so a beacon is always its own color (0 steps). Not the nearest
  beacon by Euclidean distance: that ignores the graph, and would draw the beacons' Voronoi
  diagram, which says nothing about attraction. Vertices that several beacons attract get no
  extra mark on the canvas; instead the panel counts, for each beacon, every vertex it
  attracts and how many of them another beacon attracts too, and the hovered or selected
  vertex lists every beacon that attracts it, with its steps.
- **A cover by hand:** in the Cover tab, the Beacon tool picks the beacons of a cover. A click
  on a vertex adds it, and a click on a beacon does nothing; a double-click on a beacon
  removes it, and on empty space removes them all. A double-click's two clicks come first, so
  double-clicking a vertex that is not a beacon adds it and removes it again. The coloring,
  the counts and the hovered vertex are as for a computed cover (one `attraction_beacon_tree(b)`
  per beacon, on the live graph), and the panel says whether every vertex is attracted, or
  lists those that are not, drawn without a color. Clicking on a computed cover changes a
  copy of it by hand. A computed cover goes stale with any edit and is cleared; a cover by
  hand is the reader's choice, so it stays, recomputed, its beacons following their ids when
  a vertex is removed.
- **Size:** the exact cover can take long, and the page cannot stop a running query (one
  thread, above), so the minimum cover is offered up to 600 vertices; the greedy cover always.

### 8. The view: zoom, pan and 3D

- **Zoom:** the mouse wheel or a trackpad pinch, centered on the pointer. **Pan:** dragging
  empty space in 2D; in 3D, where that drag turns the view, dragging with Shift or two
  fingers. **Fit:** a button that frames the whole graph, also used after loading one. The
  view changes how the graph is drawn, never its coordinates; ids hide when the vertices are
  too close to read them.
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
- **The neighbor indexes and the parallel options:** a performance matter, not the model's.

## Decisions on the features

The questions the features raised, all decided; kept as the record of the choices.

1. **The features above:** decided, complete for the first version.
2. **Components:** decided, a public query of the library (feature 6).
3. **The starting graph:** decided, the playground graph with beacon 0 (feature 2).
4. **Deleting vertices:** decided, with the library's renumbering (feature 3).
5. **The cover by hand:** built 2026-12-05 (feature 7).

## The page (agreed): a wide screen

Designed for a wide screen, about 1440×900; a layout for a phone is not planned. The starting
state, the playground graph with beacon 0:

```
┌──────────────────────────────────────────────────────────────────────────────────────────┐
│ Beacon attraction playground  Examples ▾ Open Save │ 2D · undirected ⇄ · decimals 0 ▾ │ Explainer Model │
├────┬──────────────────────────────────────────────────────────┬──────────────────────────┤
│ ↖  │        8●                                                │ Attraction │ Kernel │ Cover│
│ ⊕  │         │ ╲                                              │──────────────────────────│
│ ⟋  │         │   6●─────────●7     ● attracted ● dead vertex  │ Beacon 0                 │
│ ✕  │         │  ✕ (40/17, 160/17)     ✕ dead point            │ attracts 3 of 9: 0, 3, 8 │
│ ◎  │      3● ─┼──────●4                                      │ Ends                     │
│    │       │  │      │  ╲                                    │ ● beacon 0 ........ 3    │
│    │       │  │      │    ●5                                 │ ● dead vertex 1 ... 4    │
│    │      0◎  │      ●1──────●2                              │ ✕ dead point {6,8}  2    │
│    │                                        ┌──────────────┐ │ Path of 5                │
│    │                                        │ − + Fit      │ │ 5 → 4 → 1, dead vertex   │
│    │                                        │ Front Top Side│ │ Not in the kernel        │
├────┴────────────────────────────────────────┴──────────────┤ │ misses 1, 2, 4, 5, 6, 7  │
│ Selected 5 · (12, 5) · pointer (9, 3)   ⚠ messages here    │ │                          │
└────────────────────────────────────────────────────────────┴─┴──────────────────────────┘
```

- **Top bar:** the title; the file actions (Examples, Open, Save); the graph's settings (2D or
  3D, read from the graph; undirected or directed; the decimals); links to the explainer and
  `MODEL.md`. The four sentences of feature 1 open from a "What is this?" item, and on the
  first visit.
- **The tool rail, on the left:** what a click on the canvas does. Select (V): click selects,
  dragging a vertex moves it, dragging empty space pans in 2D and turns the view in 3D. Add
  vertex (A): a click adds one on the grid. Link (L): a drag from one vertex to another adds an
  edge or an arc. Delete (D): a click removes a vertex or a link. Beacon (B): a click makes a
  vertex the beacon; in the Cover tab, it adds the vertex to a cover by hand (feature 7).
- **The canvas, in the middle,** the largest region: the graph, the legend of what it shows,
  and the view's controls (zoom, Fit, and in 3D the three axis views). Under it, a status line:
  the selected vertex and its coordinates, which can be typed; the pointer's place on the grid;
  and the library's messages, in words.
- **The results panel, on the right,** about 360 px, with three tabs. **The active tab decides
  what the canvas shows:**
  - **Attraction:** the beacon's summary, its ends with their counts, the selected vertex's
    path, and whether the beacon is in the kernel, with the vertices it misses. The canvas
    colors each vertex by its end and draws each step as an arrow. Live while dragging.
  - **Kernel:** Compute; the kernel, or why it is empty; the components, each with its kernel;
    a test of one vertex. The canvas highlights the kernel and outlines the components.
  - **Cover:** Minimum (up to 600 vertices) and Greedy, "Computing…" while one runs; the size, the
    lower bound and whether it is optimal. The canvas marks the beacons and colors each vertex by a beacon that
    attracts it.

  Kernel and Cover compute when asked and are cleared when the graph changes.
- **Marks and colors:** the beacon is a ringed vertex; the attracted vertices take the
  beacon's color, and each dead vertex's tree a hue of its own; a dead point is a ✕ at its
  exact position; steps are small arrows along the edges, arcs have arrowheads; ids beside the
  vertices. In 3D, far elements are fainter, and a dragged vertex drops a line to a ground
  grid.

## The files (built)

```
web/
├── README.md          how to build, open and test
├── build.py           builds the engine into site/pkg/ and writes site/examples.json; --site
│                      assembles the published site
├── selftest.py        runs the page's self-test in headless Chrome
├── landing.html       the published site's front page
├── engine/            the wrapper crate: the Rust crate for the browser, through wasm-bindgen
│   ├── Cargo.toml     depends on ../../rust by path; a cdylib for the browser, an rlib for tests
│   ├── src/           lib.rs, playground.rs (the calls), json.rs (what crosses to the page)
│   └── tests/         conformance.rs (the suite through the calls), calls.rs
└── site/              the static page: everything a server or GitHub Pages serves
    ├── index.html
    ├── icon.svg       the page's icon: the beacon mark of its title
    ├── style.css      light and dark, with the system
    ├── js/            plain ES modules: no framework, no bundler
    │   ├── app.js         the state, the tools and tabs, every gesture
    │   ├── engine.js      the engine's calls, answering parsed JSON
    │   ├── view.js        the projection: zoom, pan, 3D rotation, snapping to the grid
    │   ├── canvas.js      the SVG drawing, and what is under the pointer
    │   ├── panels.js      the results panel, the legend, the status line
    │   ├── text.js        the words: ends, violations, lists of vertices
    │   └── selftest.js    the page's self-test (Tests, below)
    ├── examples.json  generated: the example graphs, from conformance/
    └── pkg/           generated: the built engine (.wasm and its JavaScript glue)
```

- **Built files are not committed:** `site/pkg/` and `site/examples.json` are generated. A clone
  builds them once with `python3 web/build.py`, which needs Rust, its WebAssembly target and
  `wasm-bindgen-cli` at the version of the crate's lock file; CI builds them to publish the
  site ("Publishing").
- **Opening the page:** serve the repository root, `python3 -m http.server 8000`, and open
  `http://localhost:8000/web/site/`. Served from the root, the page's links to the explainer
  and to `MODEL.md` work too.
- **Links into the page:** `?example=ID` opens an example of the menu (the ids are the
  conformance cases' names, such as `three-ends` or `hub-3d`), `?tab=kernel` or `?tab=cover` a
  tab, and `?compute=kernel`, `minimum` or `greedy` computes it; `?nointro` skips the
  introduction, which otherwise opens on a first visit.

## The engine (built)

- **One object, `Playground`,** holding the library's mutable graph, undirected or directed.
  Every edit is a call on it, and the page draws what it gives back: `load`, `reset`, `graph`,
  `toJson`; `addVertex`, `moveVertex`, `removeVertex`, `addLink`, `removeLink`, `setDirected`,
  `setDecimals`; `forest`, `components`, `kernel`, `kernelTest`, `minimumCover`, `greedyCover`.
- **Text in, text out.** Lists cross as JSON text, numbers as decimal strings (coordinates) and
  exact fractions (dead points, as `"40/17"`, with a floating-point copy for drawing only), so
  nothing is rounded on the way. A call that can fail returns `{"ok": false}` with the
  library's message and its violations, as the conformance suite names them.
- **No panic reaches the browser:** a WebAssembly panic leaves the module unusable, so the
  engine checks every vertex id before the library sees it.
- **The live queries run on the mutable graph** (the linear scan: a few milliseconds at most
  at the page's sizes); the kernel and the covers on a frozen copy made for the call. A cover
  also says, for each vertex, every beacon that attracts it with the steps of its path, and
  the one it reaches in the fewest steps, for the coloring (feature 7).

## Tests (built)

- **The engine:** `cargo test` in `web/engine/`, natively: every case of the conformance
  suite's attraction, kernel, component, cover and validation files through the engine's own
  calls and JSON, so the shapes the page reads are checked against the suite; and the calls the
  suite has no case for (failures, the kind, the decimals, saving).
- **The page:** `index.html?selftest` runs `js/selftest.js` after the page starts. It drives the
  page as a reader would, through pointer events on the drawing where it can (clicking,
  dragging, linking, deleting, double-clicking, arrow keys, typed coordinates), checks the
  state and the panel's words that follow, in 2D and 3D, and reports in the page and in its
  title, "selftest: N passed, M failed". `web/selftest.py` runs it in headless Chrome from the
  command line (`web/README.md`).

## Publishing (built)

- **GitHub Pages, from CI.** `.github/workflows/site.yml` runs the engine's tests, builds the
  site with `python3 web/build.py --site _site`, runs the self-test on that site, and from main
  deploys it. The repository's Pages source is "GitHub Actions": no built file is committed,
  and no branch holds the site.
- **The layout:** `index.html`, a landing page (`web/landing.html`); `playground/`, the page
  with its built files; `explainer/`, `docs/explainer` as it is. At
  `https://casuso.github.io/beacon-attraction-geometric-graphs/`.
- **Links:** in a clone, the page links to `../../docs/explainer/…` and `../../docs/MODEL.md`.
  The assembled page links to `../explainer/…` and to MODEL.md on GitHub, which renders it;
  `build.py` rewrites them and stops if the page's links change.
