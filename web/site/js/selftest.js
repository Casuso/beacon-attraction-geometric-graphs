// The page's self-test (docs/WEB.md, "Tests"): index.html?selftest loads it after the page starts.
// It drives the page as a reader would, through pointer events on the drawing where it can, and
// checks the state and the words that follow. It reports in the page and in its title
// ("selftest: N passed, M failed"), so headless Chrome can run it:
//
//   chrome --headless=new --virtual-time-budget=20000 --dump-dom URL?selftest

const results = [];

function check(name, condition, detail = '') {
  results.push({ name, ok: Boolean(condition), detail });
}

function equal(name, actual, expected) {
  const ok = JSON.stringify(actual) === JSON.stringify(expected);
  check(name, ok, ok ? '' : `got ${JSON.stringify(actual)}, expected ${JSON.stringify(expected)}`);
}

const frame = () => new Promise((resolve) => setTimeout(resolve, 0));

/** A pointer event on the drawing at (x, y), in its own coordinates. */
function pointer(app, type, x, y, options = {}) {
  const rect = app.el.svg.getBoundingClientRect();
  app.el.svg.dispatchEvent(new PointerEvent(type, {
    bubbles: true,
    cancelable: true,
    pointerId: 1,
    pointerType: 'mouse',
    button: 0,
    buttons: type === 'pointerup' ? 0 : 1,
    clientX: rect.left + x,
    clientY: rect.top + y,
    ...options,
  }));
}

function click(app, [x, y]) {
  pointer(app, 'pointerdown', x, y);
  pointer(app, 'pointerup', x, y);
}

function doubleClick(app, [x, y]) {
  click(app, [x, y]);
  click(app, [x, y]);
  const rect = app.el.svg.getBoundingClientRect();
  app.el.svg.dispatchEvent(new MouseEvent('dblclick', { bubbles: true, clientX: rect.left + x, clientY: rect.top + y }));
}

function drag(app, [x0, y0], [x1, y1], options = {}) {
  pointer(app, 'pointerdown', x0, y0, options);
  for (let i = 1; i <= 8; i++) {
    pointer(app, 'pointermove', x0 + ((x1 - x0) * i) / 8, y0 + ((y1 - y0) * i) / 8, options);
  }
  pointer(app, 'pointerup', x1, y1, options);
}

/** Where a vertex is drawn. */
function at(app, vertex) {
  const [x, y] = app.view.project(app.state.graph.points[vertex]);
  return [x, y];
}

/** Where a point of the graph is drawn. */
function place(app, point) {
  const [x, y] = app.view.project(point);
  return [x, y];
}

/** How many marks of the drawing match `selector`. */
function marks(app, selector) {
  return app.el.svg.querySelectorAll(selector).length;
}

function panelText(app) {
  app.draw();
  return app.el.panel.textContent.replace(/\s+/g, ' ');
}

export async function run(app) {
  const errors = [];
  window.addEventListener('error', (e) => errors.push(e.message));
  const consoleError = console.error;
  console.error = (...args) => {
    errors.push(args.join(' '));
    consoleError(...args);
  };

  try {
    await frame();
    await start(app);
    await beacons(app);
    await kernel(app);
    await covers(app);
    await editing(app);
    await kinds(app);
    await threeD(app);
    await opening(app);
    await dropping(app);
    await saving(app);
  } catch (error) {
    check('the self-test ran to its end', false, `${error}\n${error.stack}`);
  }
  check('no error reached the console', errors.length === 0, errors.join(' | '));

  console.error = consoleError;
  report();
}

async function start(app) {
  const { graph, forest, beacon } = app.state;
  equal('starts on the playground graph', graph.vertices.length, 9);
  equal('starts with beacon 0', beacon, 0);
  equal('beacon 0 shows the three ends', forest.ends.map((e) => e.kind), ['beacon', 'dead_vertex', 'dead_point']);
  equal('the dead point is exact', forest.ends[2].point, ['40/17', '160/17']);
  equal('each vertex ends where MODEL.md says', forest.endOf, [0, 1, 1, 0, 1, 1, 2, 2, 0]);
  check('the panel counts the attracted vertices', panelText(app).includes('Attracts 3 of 9 vertices: 0, 3, 8'));
  check('the panel says 0 is not in the kernel', panelText(app).includes('Not in the kernel: 0 does not attract 1, 2, 4, 5, 6, 7'));
  check('the legend shows', !app.el.legend.hidden);

  app.state.hover = 5;
  check('a hovered vertex shows its path', panelText(app).includes('5 → 4 → 1'));
  app.state.hover = 7;
  check('a path into a dead point ends with it', panelText(app).includes('7 → 6 → ✕ (40/17, 160/17)'));
  app.state.hover = null;
}

async function beacons(app) {
  app.setTool('beacon');
  click(app, at(app, 5));
  equal('the beacon tool makes the clicked vertex the beacon', app.state.beacon, 5);
  check('beacon 5 attracts every vertex', panelText(app).includes('Attracts 9 of 9'));
  check('beacon 5 is in the kernel', panelText(app).includes('In the kernel: 5 attracts every vertex'));

  app.setTool('select');
  app.select(3);
  doubleClick(app, [12, 12]);
  check('a double-click on empty space clears the beacon and the selection', app.state.beacon === null && app.state.selected === null);
  check('without a beacon, the panel asks for one', panelText(app).includes('Choose a beacon'));
  doubleClick(app, at(app, 0));
  equal('a double-click makes a vertex the beacon', app.state.beacon, 0);
}

async function kernel(app) {
  app.setTab('kernel');
  check('the kernel waits to be asked', app.state.kernel === null && panelText(app).includes('Compute the kernel'));
  check('the components show without asking', panelText(app).includes('1 component'));
  await app.computeKernel();
  equal('the kernel is {5, 8}', app.state.kernel.kernel, [5, 8]);
  check('the panel names the kernel', panelText(app).includes('Kernel {5, 8}'));
  check('the kernel is ringed solid', marks(app, '.kernel-ring:not(.component)') === 2 && marks(app, '.kernel-ring.component') === 0);
  app.select(4);
  check('a selected vertex is tested', panelText(app).includes('Vertex 4') && panelText(app).includes('Not in the kernel'));
  app.select(8);
  check('vertex 8 is in the kernel', panelText(app).includes('In the kernel'));
}

async function covers(app) {
  app.setTab('cover');
  await app.computeCover('minimum');
  equal('the minimum cover is one kernel vertex', app.state.cover.beacons, [5]);
  check('a minimum cover says it is minimum', panelText(app).includes('It is minimum'));
  await app.computeCover('greedy');
  equal('the greedy cover finds it too', app.state.cover.beacons, [5]);

  app.loadExample('components-mixed');
  app.setTab('kernel');
  await app.computeKernel();
  equal('a disconnected graph has an empty kernel', app.state.kernel.kernel, []);
  check('the panel says why', panelText(app).includes('3 components'));
  equal('each component\'s kernel is ringed with dashes: 5, 8, 9 and 11', marks(app, '.kernel-ring.component'), 4);
  check('and the legend names it', app.el.legend.textContent.includes('component kernel'));
  app.setTab('cover');
  await app.computeCover('minimum');
  equal('a cover needs a beacon in every component', app.state.cover.beacons.length, 3);

  // The READMEs' graph, whose minimum cover {1, 4} attracts vertices 1 and 4 twice.
  app.loadGraph({ decimals: 0, vertices: [['2', '4'], ['8', '4'], ['5', '1'], ['7', '6'], ['7', '5']], edges: [[0, 1], [0, 3], [1, 3], [1, 4], [2, 4]] }, 0, 'readme');
  app.setTab('cover');
  await app.computeCover('minimum');
  equal('each vertex is drawn as the beacon it reaches in the fewest steps, a beacon as itself', app.state.cover.coveredBy, [1, 1, 4, 1, 4]);
  equal('each beacon counts every vertex it attracts: 4 and 3', [...app.el.panel.querySelectorAll('.end-count')].map((e) => e.textContent), ['4', '3']);
  check('and how many another beacon attracts too', panelText(app).includes('2 also attracted by another beacon'));
  app.select(4);
  check('a selected vertex lists every beacon that attracts it', panelText(app).includes('Attracted by beacons 1, 4') && panelText(app).includes('Drawn as beacon 4: it is that beacon; beacon 1 in 1 step'), panelText(app));

  // The cover by hand: the Beacon tool in the Cover tab.
  app.select(null);
  app.setTool('beacon');
  click(app, at(app, 0));
  equal('a click on a computed cover starts a cover by hand from it', [app.state.cover.kind, app.state.cover.beacons], ['hand', [0, 1, 4]]);
  doubleClick(app, [12, 12]);
  equal('a double-click on empty space clears it', app.state.cover, null);
  click(app, at(app, 0));
  equal('a click adds a beacon', app.state.cover.beacons, [0]);
  check('the panel says what is left', panelText(app).includes('Not a cover yet: 2 vertices are not attracted: 2, 4'), panelText(app));
  click(app, at(app, 2));
  check('a second beacon covers every vertex', panelText(app).includes('it is a cover') && app.state.cover.coveredBy.every((b) => b !== null));
  doubleClick(app, at(app, 2));
  equal('a double-click on a beacon removes it', app.state.cover.beacons, [0]);
  click(app, at(app, 2));
  app.removeVertex(1);
  equal('the beacons stay across an edit, following the ids', app.state.cover.beacons, [0, 1]);
  app.setTool('select');
}

async function editing(app) {
  app.loadExample('playground');
  app.setTab('attraction');
  app.setTool('add');

  // Far from every vertex: (20, 20) in the graph's coordinates.
  click(app, place(app, [20, 20]));
  equal('a click adds a vertex', app.state.graph.vertices.length, 10);
  equal('the new vertex is snapped to the grid', app.state.graph.vertices[9], ['20', '20']);
  equal('the new vertex is selected', app.state.selected, 9);

  // (7, 9) lies inside the edge {6, 7}: the library rejects it.
  app.select(null);
  click(app, place(app, [7, 9]));
  equal('a vertex inside an edge is rejected', app.state.graph.vertices.length, 10);
  check('the rejection says why', app.state.message?.kind === 'error' && app.state.message.text.includes('inside the segment {6, 7}'), app.state.message?.text);

  app.setTool('link');
  drag(app, at(app, 9), at(app, 7));
  check('a drag with the link tool links two vertices', app.state.graph.links.some(([u, v]) => u === 7 && v === 9));

  app.setTool('select');
  const before = app.state.graph.vertices[9].slice();
  const [x, y] = at(app, 9);
  drag(app, [x, y], [x + 3 * app.view.scale, y - 2 * app.view.scale]);
  equal('dragging moves a vertex, snapped', app.state.graph.vertices[9], [String(Number(before[0]) + 3), String(Number(before[1]) + 2)]);

  app.select(9);
  document.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowLeft', bubbles: true }));
  equal('an arrow key nudges the selected vertex one step', app.state.graph.vertices[9], [String(Number(before[0]) + 2), String(Number(before[1]) + 2)]);

  app.setBeacon(5);
  app.setTool('delete');
  click(app, at(app, 0));
  equal('the delete tool removes a vertex', app.state.graph.vertices.length, 9);
  equal('the beacon follows its vertex to its new id', app.state.beacon, 4);
  equal('the other vertices shift down', app.state.graph.vertices[0], ['5', '1']);

  const edges = app.state.graph.links.length;
  const [ux, uy] = at(app, 5);
  const [vx, vy] = at(app, 6);
  click(app, [(ux + vx) / 2, (uy + vy) / 2]);
  equal('the delete tool removes a link', app.state.graph.links.length, edges - 1);

  app.setTool('select');
  app.select(2);
  app.draw();
  const input = app.el.status.querySelector('input[data-axis="0"]');
  input.value = '13';
  input.dispatchEvent(new Event('change', { bubbles: true }));
  equal('a typed coordinate moves the vertex', app.state.graph.vertices[2][0], '13');
}

async function kinds(app) {
  app.loadExample('directed-playground-one-way');
  check('the directed switch follows a directed graph', app.el.directed.checked === true);
  check('and matches :checked, which draws it on', app.el.directed.matches(':checked'));
  app.loadExample('playground');
  app.el.directed.checked = true;
  app.el.directed.dispatchEvent(new Event('change'));
  equal('directed: each edge becomes two arcs', app.state.graph.links.length, 24);
  app.el.directed.checked = false;
  app.el.directed.dispatchEvent(new Event('change'));
  equal('undirected again', app.state.graph.links.length, 12);

  app.el.decimals.value = '1';
  app.el.decimals.dispatchEvent(new Event('change'));
  equal('the decimals change', app.state.graph.decimals, 1);
  app.addVertexAt(...place(app, [20.3, 20.6]));
  equal('a vertex snaps to the finer grid', app.state.graph.vertices[9], ['20.3', '20.6']);
  app.el.decimals.value = '0';
  app.el.decimals.dispatchEvent(new Event('change'));
  equal('fewer decimals than a coordinate needs is refused', app.state.graph.decimals, 1);
}

async function threeD(app) {
  check('the 3D hub loads', app.loadExample('3d-hub'));
  equal('it is 3D', app.state.graph.dimension, 3);
  check('the axis views show in 3D', !app.el.axisButtons.some((b) => b.hidden));
  check('its beacon has a forest', app.state.forest !== null);

  const rotation = JSON.stringify(app.view.rotation);
  drag(app, [40, 40], [140, 90]);
  check('dragging empty space turns a 3D view', JSON.stringify(app.view.rotation) !== rotation);

  app.viewCommand('front');
  app.setTool('select');
  const vertex = app.state.graph.vertices.length - 1;
  const before = app.state.graph.vertices[vertex].slice();
  const [x, y] = at(app, vertex);
  drag(app, [x, y], [x + 2 * app.view.scale, y]);
  const after = app.state.graph.vertices[vertex];
  const moved = after.map((value, i) => value !== before[i]);
  check('in the front view a drag changes x only', moved[0] && !moved[1] && !moved[2], `${before} → ${after}`);

  app.setTool('add');
  const count = app.state.graph.vertices.length;
  click(app, [app.view.width - 60, 60]);
  equal('a click adds a vertex in 3D', app.state.graph.vertices.length, count + 1);
  equal('it has three coordinates', app.state.graph.vertices[count].length, 3);

  app.loadExample('playground');
  check('back in 2D the axis views hide', app.el.axisButtons.every((b) => b.hidden));
}

async function opening(app) {
  const suite = { cases: [{ name: 'first', graph: { decimals: 0, vertices: [['0', '0'], ['4', '0']], edges: [[0, 1]] } }, { name: 'second', graph: { decimals: 0, vertices: [], edges: [] } }] };
  check('a conformance file opens its first case', await app.open(new File([JSON.stringify(suite)], 'suite.json')));
  equal('the first case is loaded', app.state.graph.vertices.length, 2);
  check('the message says which', app.state.message.text.includes('the first of its 2 cases'), app.state.message.text);
  check('JSON that is not a graph is refused', !(await app.open(new File(['{"name": "x"}'], 'x.json'))));
  check('and says why', app.state.message.kind === 'error' && app.state.message.text.includes('no "vertices"'));
  check('a file that is not JSON is refused', !(await app.open(new File(['not json'], 'y.json'))));
}

/** A drag event carrying `transfer`, sent to the canvas. */
function dragEvent(app, type, transfer) {
  const event = new DragEvent(type, { bubbles: true, cancelable: true, dataTransfer: transfer });
  app.el.canvas.dispatchEvent(event);
  return event;
}

async function until(condition) {
  for (let i = 0; i < 100 && !condition(); i++) {
    await frame();
  }
}

async function dropping(app) {
  app.loadExample('playground');
  const graph = { decimals: 0, vertices: [['0', '0'], ['3', '0'], ['0', '3']], edges: [[0, 1], [1, 2]] };
  const transfer = new DataTransfer();
  transfer.items.add(new File([JSON.stringify(graph)], 'dropped.json', { type: 'application/json' }));
  dragEvent(app, 'dragenter', transfer);
  const over = dragEvent(app, 'dragover', transfer);
  check('a file dragged over the page shows where to drop it', !app.el.drop.hidden);
  check('and the page takes the drop, so the browser stays on the page', over.defaultPrevented);
  dragEvent(app, 'drop', transfer);
  check('a drop hides the cue', app.el.drop.hidden);
  await until(() => app.state.graph.vertices.length === 3);
  equal('a dropped file opens', app.state.graph.vertices.length, 3);
  check('and says so', app.state.message.text.includes('Opened dropped.json'), app.state.message.text);

  const text = new DataTransfer();
  text.setData('text/plain', '4');
  check('a drag of text is left to the browser', !dragEvent(app, 'dragover', text).defaultPrevented);

  const two = new DataTransfer();
  two.items.add(new File(['{}'], 'a.json'));
  two.items.add(new File(['{}'], 'b.json'));
  dragEvent(app, 'drop', two);
  check('two files are refused', app.state.graph.vertices.length === 3 && app.state.message.text.includes('one file at a time'), app.state.message.text);
}

async function saving(app) {
  app.loadExample('playground');
  const saved = app.engine.toJson();
  equal('saving writes the conformance format', Object.keys(saved).sort(), ['decimals', 'edges', 'vertices']);
  const loaded = app.loadGraph(saved, 0, 'saved');
  check('a saved graph loads again', loaded);
  equal('and is the same graph', app.state.graph.vertices.length, 9);
  check('a 4D graph is refused', !app.loadGraph({ decimals: 0, vertices: [['0', '0', '0', '0']], edges: [] }, 0, '4d'));
  check('the refusal says why', app.state.message.text.includes('2D and 3D'));
}

function report() {
  const failed = results.filter((r) => !r.ok);
  const lines = results.map((r) => `${r.ok ? 'ok  ' : 'FAIL'} ${r.name}${r.detail ? `: ${r.detail}` : ''}`);
  const summary = `selftest: ${results.length - failed.length} passed, ${failed.length} failed`;
  document.title = summary;
  const pre = document.createElement('pre');
  pre.id = 'selftest-results';
  pre.textContent = `${summary}\n${lines.join('\n')}`;
  pre.style.cssText = 'position:fixed;inset:auto 0 0 0;max-height:40vh;overflow:auto;margin:0;padding:10px;background:#111;color:#eee;font:12px monospace;z-index:9';
  document.body.appendChild(pre);
}
