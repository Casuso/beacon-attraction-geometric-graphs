# Web playground

A page where you draw a geometric graph, put a beacon on it and watch what the model does:
where each vertex's object goes, the kernel, the covers. Every answer comes from the library's
Rust implementation, compiled to WebAssembly, so the page shows exactly what the
conformance-tested library computes. The design is in [`docs/WEB.md`](../docs/WEB.md).

## Building it

From the repository root:

```
python3 web/build.py
```

It compiles the engine (`web/engine/`) for the browser into `web/site/pkg/`, and writes the
example graphs, taken from `conformance/`, into `web/site/examples.json`. Neither is committed.
It needs:

- Rust with its WebAssembly target: `web/engine/rust-toolchain.toml` asks rustup for it, or
  `rustup target add wasm32-unknown-unknown`;
- `wasm-bindgen-cli` at the version of `web/engine/Cargo.lock`, which `build.py` checks and
  names if it is missing: `cargo install wasm-bindgen-cli --version 0.2.130 --locked`.

`python3 web/build.py --examples` rewrites the examples only.

## Opening it

Serve the repository root with any static server, and open the page:

```
python3 -m http.server 8000
open http://localhost:8000/web/site/
```

Served from the root, the page's links to the explainer and to `docs/MODEL.md` work too. A
page opened as a file (`file://`) cannot load its WebAssembly module.

Links can open the page in a given state:

| Parameter | Does |
|---|---|
| `?example=ID` | opens an example of the menu, by its conformance case's name: `three-ends`, `hub-3d`, `random-geometric-2d`… |
| `?tab=kernel`, `?tab=cover` | opens a tab |
| `?compute=kernel`, `minimum`, `greedy` | computes it after loading |
| `?nointro` | skips the introduction, which otherwise opens on a first visit |

For example, `index.html?example=random-geometric-2d&compute=minimum` opens the 300-point
graph with its minimum cover.

## Using it

- **Tools** (left): Select and move (V), Add vertex (A), Link (L), Delete (D), Beacon (B).
  Double-click a vertex to make it the beacon, and empty space for no beacon and no selection
  (not with Add or Delete, whose clicks change the graph); Escape clears the selection; arrow
  keys move the selected vertex one step of the grid; Delete removes it.
- **View:** the mouse wheel or a pinch zooms; dragging empty space pans in 2D and turns the view
  in 3D (Shift-drag pans there); F frames the graph; in 3D, Front, Top and Side give the axis
  views.
- **Tabs** (right): Attraction (1), Kernel (2), Cover (3). The active tab decides what the drawing
  shows. The kernel and the covers are computed when asked, and the page does not respond
  until they are done; the minimum cover is offered up to 600 vertices.
- **Files:** Open reads a graph in the conformance format (`conformance/README.md`, "Graphs"),
  or a case or a scenario that holds one, and so does dropping the file anywhere on the page;
  Save writes the current graph in that format.

## Testing it

The engine, natively, against the conformance suite:

```
cd web/engine
cargo test
cargo clippy --all-targets
cargo fmt --check
```

The page: `index.html?selftest` drives it as a reader would and reports in the page and in its
title. With the page served as above, headless Chrome runs it from the command line and prints
the report:

```
"/Applications/Google Chrome.app/Contents/MacOS/Google Chrome" --headless=new \
  --user-data-dir="$(mktemp -d)" --virtual-time-budget=30000 --dump-dom \
  "http://localhost:8000/web/site/index.html?selftest" | grep -o 'selftest: [^<]*'
```

(`google-chrome` or `chromium` on Linux.) It prints `selftest: N passed, 0 failed`; the page
lists each check when opened in a browser with `?selftest`.
