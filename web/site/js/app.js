// The playground (docs/WEB.md): the page's state, its tools and tabs, and every gesture. The
// library's graph, in the engine, is the only copy: every edit is a call on it, and the page draws
// what it gives back. A change the library rejects does not happen, and its reason is shown.

import { Drawing } from './canvas.js';
import { loadEngine } from './engine.js';
import { renderLegend, renderPanel, renderStatus, toolHint } from './panels.js';
import { describeFailure } from './text.js';
import { View, decimalText, snapText } from './view.js';

// The minimum cover is offered up to this many vertices: past it, an exact search could run for
// minutes, and the page, on one thread, cannot stop it (docs/WEB.md, "One thread"). Measured in
// WebAssembly (2026-12-01): 12 to 82 ms on the random graphs of 400 to 600 vertices of
// conformance/covers; at 2,000 vertices, 1.9 s on random-geometric-2d-2k, and more than a minute
// on its directed copy.
const MINIMUM_COVER_LIMIT = 600;
// Larger files are refused: an SVG drawing handles a few thousand vertices.
const MAX_VERTICES = 5000;
const TOOL_KEYS = { v: 'select', a: 'add', l: 'link', d: 'delete', b: 'beacon' };
const TAB_KEYS = { 1: 'attraction', 2: 'kernel', 3: 'cover' };
const INTRO_SEEN = 'beacon-playground-intro-seen';
const EMPTY_GRAPH = { dimension: 2, decimals: 0, directed: false, vertices: [], links: [], points: [] };

export class App {
  constructor(engine, examples) {
    this.engine = engine;
    this.examples = examples;
    this.el = elements();
    this.view = new View();
    this.drawing = new Drawing(this.el.svg);
    this.state = {
      graph: EMPTY_GRAPH,
      label: '',
      tool: 'select',
      tab: 'attraction',
      beacon: null,
      selected: null,
      hover: null,
      forest: null,
      components: null,
      kernel: null,
      kernelTest: null,
      cover: null,
      highlightEnd: null,
      highlightComponent: null,
      flash: null,
      rubber: null,
      computing: false,
      message: null,
      pointerText: '',
      minimumLimit: MINIMUM_COVER_LIMIT,
    };
    this.gesture = null;
    this.frame = null;
    this.dragDepth = 0;  // how many of the page's elements a dragged file is over: the cue hides at 0
    this.sized = false;
    this.fillExamples();
    this.wire();
  }

  // ---- The graph: loading, and every edit, each a call on the library ----

  /** Loads an example of the menu by its id, or a new empty graph ("empty-2d", "empty-3d"). */
  loadExample(id) {
    if (id === 'empty-2d' || id === 'empty-3d') {
      return this.newGraph(id === 'empty-3d' ? 3 : 2);
    }
    const example = this.examples.find((e) => e.id === id);
    if (!example) {
      return false;
    }
    return this.loadGraph(example.graph, example.beacon, example.label);
  }

  /** Loads a graph in the conformance format, with its beacon; one the page cannot draw, or the library cannot build, leaves the current graph. */
  loadGraph(graph, beacon, label) {
    const dimension = graph?.vertices?.[0]?.length ?? graph?.dimension ?? 2;
    if (dimension !== 2 && dimension !== 3) {
      this.say(`This graph has ${dimension} dimensions; the playground draws 2D and 3D graphs.`, 'error');
      return false;
    }
    if ((graph.vertices?.length ?? 0) > MAX_VERTICES) {
      this.say(`This graph has ${graph.vertices.length} vertices; the playground draws up to ${MAX_VERTICES}.`, 'error');
      return false;
    }
    const answer = this.engine.load(graph);
    if (!answer.ok) {
      this.say(`Not loaded: ${answer.message}`, 'error');
      return false;
    }
    this.start(label, beacon);
    return true;
  }

  newGraph(dimension) {
    this.engine.reset(dimension, 0, false);
    this.start(`Empty ${dimension}D graph`, null);
    this.setTool('add');
    return true;
  }

  /** After a graph is loaded: its beacon, a fresh view framing it, no selection. */
  start(label, beacon) {
    const count = this.engine.vertexCount;
    Object.assign(this.state, {
      label,
      beacon: Number.isInteger(beacon) && beacon < count ? beacon : null,
      selected: null,
      hover: null,
      highlightEnd: null,
      highlightComponent: null,
      message: null,
      cover: null,
    });
    this.refresh();
    this.view.setDimension(this.state.graph.dimension);
    this.view.fit(this.state.graph.points);
    this.el.examples.value = 'current';
    this.el.current.textContent = label;
    this.draw();
  }

  /** Reads the graph back from the library after a change, with the live results; the kernel and the covers are cleared. */
  refresh() {
    const graph = this.engine.graph();
    graph.points = graph.vertices.map((coordinates) => coordinates.map(Number));
    const { beacon, tab, selected } = this.state;
    // A computed cover goes stale with any edit; a cover by hand is the reader's choice, so it stays.
    const hand = this.state.cover?.kind === 'hand' ? this.state.cover.beacons : null;
    Object.assign(this.state, {
      graph,
      components: this.engine.components(),
      forest: beacon === null ? null : this.engine.forest(beacon),
      kernel: null,
      cover: hand ? this.handCover(hand) : null,
      kernelTest: tab === 'kernel' && selected !== null ? this.kernelTest(selected) : null,
      flash: null,
    });
    this.el.dimension.textContent = `${graph.dimension}D`;
    this.el.directed.checked = graph.directed;
    this.el.decimals.value = String(graph.decimals);
    for (const button of this.el.axisButtons) {
      button.hidden = graph.dimension !== 3;
    }
    // The hint ends where the view controls begin; they are wider in 3D, with the axis views.
    this.el.canvas.style.setProperty('--hint-right', `${this.el.viewControls.offsetWidth + 28}px`);
  }

  /** Adds a vertex where (x, y) is on the screen, snapped to the graph's decimals; in 3D, on the plane facing the screen through the selected vertex, or the graph's center. */
  addVertexAt(x, y) {
    const { graph, selected } = this.state;
    const anchor = selected !== null ? graph.points[selected] : this.view.pivot;
    const world = this.view.unproject(x, y, this.view.depthOf(anchor));
    const coordinates = world.map((value) => snapText(value, graph.decimals));
    const answer = this.engine.addVertex(coordinates);
    if (!answer.ok) {
      return this.reject(answer, { at: [x, y] });
    }
    this.state.selected = answer.vertex;
    this.refresh();
    this.say(`Added vertex ${answer.vertex} at (${coordinates.join(', ')}).`);
    this.draw();
    return answer;
  }

  /** Moves a vertex to coordinates given as decimal text. */
  moveVertex(vertex, coordinates) {
    const answer = this.engine.moveVertex(vertex, coordinates);
    if (!answer.ok) {
      return this.reject(answer);
    }
    this.refresh();
    this.draw();
    return answer;
  }

  /** Removes a vertex and its links; the beacon and the selection follow their vertices to their new ids (MODEL.md §2, "Removing a vertex"). */
  removeVertex(vertex) {
    const answer = this.engine.removeVertex(vertex);
    if (!answer.ok) {
      return this.reject(answer);
    }
    const follow = (id) => (id === null || id === vertex ? null : id > vertex ? id - 1 : id);
    const { beacon } = this.state;
    this.state.beacon = follow(beacon);
    this.state.selected = follow(this.state.selected);
    if (this.state.cover?.kind === 'hand') {
      this.state.cover.beacons = this.state.cover.beacons.map(follow).filter((id) => id !== null);
    }
    this.state.hover = null;
    this.refresh();
    const above = vertex < this.engine.vertexCount ? ' The vertices above it moved down one id.' : '';
    const lost = beacon === vertex ? ' It was the beacon: choose another.' : '';
    this.say(`Removed vertex ${vertex}.${above}${lost}`);
    this.draw();
    return answer;
  }

  /** Links u to v: the edge u–v, or the arc u→v in a directed graph. */
  addLink(u, v) {
    const answer = this.engine.addLink(u, v);
    if (!answer.ok) {
      return this.reject(answer, { segments: [[u, v]] });
    }
    const name = this.state.graph.directed ? `arc ${u}→${v}` : `edge {${Math.min(u, v)}, ${Math.max(u, v)}}`;
    if (!answer.changed) {
      this.say(`The ${name} exists already.`);
      return answer;
    }
    this.refresh();
    this.say(`Added the ${name}.`);
    this.draw();
    return answer;
  }

  /** Removes a picked link: an edge, or in a directed graph the arc that heads toward the clicked half. */
  removeLink(link) {
    let [u, v] = [link.u, link.v];
    if (this.state.graph.directed) {
      const intoV = link.forward && (!link.backward || link.t > 0.5);
      [u, v] = intoV ? [link.u, link.v] : [link.v, link.u];
    }
    const answer = this.engine.removeLink(u, v);
    this.refresh();
    this.say(this.state.graph.directed ? `Removed the arc ${u}→${v}.` : `Removed the edge {${u}, ${v}}.`);
    this.draw();
    return answer;
  }

  setDirected(directed) {
    this.engine.setDirected(directed);
    this.refresh();
    this.say(directed ? 'Directed: each edge is now its two arcs.' : 'Undirected: each segment is now one edge.');
    this.draw();
  }

  setDecimals(decimals) {
    const answer = this.engine.setDecimals(decimals);
    if (!answer.ok) {
      this.el.decimals.value = String(this.state.graph.decimals);
      return this.reject(answer);
    }
    this.refresh();
    this.say(`Coordinates now have up to ${decimals} decimals: the grid's step is ${decimalText(1, decimals)}.`);
    this.draw();
    return answer;
  }

  // ---- The beacon, the selection, the tools and the tabs ----

  setBeacon(vertex) {
    this.state.beacon = vertex;
    this.state.forest = vertex === null ? null : this.engine.forest(vertex);
    this.state.highlightEnd = null;
    if (this.state.tab !== 'attraction') {
      this.setTab('attraction');
    }
    this.draw();
  }

  /** No beacon and no selection: the drawing shows the bare graph. The tab stays. */
  clearBeacon() {
    this.state.beacon = null;
    this.state.forest = null;
    this.state.highlightEnd = null;
    this.select(null);
  }

  select(vertex) {
    this.state.selected = vertex;
    if (this.state.tab === 'kernel') {
      this.state.kernelTest = vertex === null ? null : this.kernelTest(vertex);
    }
    this.draw();
  }

  setTool(tool) {
    this.state.tool = tool;
    for (const button of this.el.tools) {
      button.setAttribute('aria-pressed', String(button.dataset.tool === tool));
    }
    this.el.canvas.dataset.tool = tool;
    this.state.rubber = null;
    this.draw();
  }

  setTab(tab) {
    this.state.tab = tab;
    for (const button of this.el.tabs) {
      button.setAttribute('aria-selected', String(button.dataset.tab === tab));
    }
    this.state.highlightEnd = null;
    this.state.highlightComponent = null;
    if (tab === 'kernel' && this.state.selected !== null) {
      this.state.kernelTest = this.kernelTest(this.state.selected);
    }
    this.draw();
  }

  kernelTest(vertex) {
    return { vertex, ...this.engine.kernelTest(vertex) };
  }

  /** The kernel, on demand: the page shows "Computing…" and lets the browser paint it first, since the call holds the page's one thread. */
  async computeKernel() {
    await this.computing(() => {
      this.state.kernel = this.engine.kernel();
    });
  }

  /** A cover by hand (docs/WEB.md, feature 7): what these beacons attract together; with no beacons, no cover. */
  handCover(beacons) {
    if (beacons.length === 0) {
      return null;
    }
    const answer = this.engine.coverOf(beacons);
    return answer.ok ? { kind: 'hand', ...answer } : null;
  }

  /** Adds a beacon to the cover by hand; a computed cover becomes the start of one. A beacon already in it stays. */
  addCoverBeacon(vertex) {
    const beacons = this.state.cover ? this.state.cover.beacons : [];
    if (beacons.includes(vertex)) {
      return;
    }
    this.state.cover = this.handCover([...beacons, vertex]);
    this.draw();
  }

  removeCoverBeacon(vertex) {
    const { cover } = this.state;
    if (!cover || !cover.beacons.includes(vertex)) {
      return;
    }
    this.state.cover = this.handCover(cover.beacons.filter((beacon) => beacon !== vertex));
    this.draw();
  }

  clearCover() {
    this.state.cover = null;
    this.draw();
  }

  async computeCover(kind) {
    if (kind === 'minimum' && this.state.graph.vertices.length > MINIMUM_COVER_LIMIT) {
      return;
    }
    await this.computing(() => {
      const cover = kind === 'minimum' ? this.engine.minimumCover() : this.engine.greedyCover();
      this.state.cover = { kind, ...cover };
    });
  }

  async computing(work) {
    this.state.computing = true;
    this.el.computing.hidden = false;
    this.draw();
    await nextPaint();
    const started = performance.now();
    try {
      work();
    } finally {
      this.state.computing = false;
      this.el.computing.hidden = true;
    }
    this.say(`Computed in ${formatDuration(performance.now() - started)}.`);
    this.draw();
  }

  // ---- The view ----

  fit() {
    this.view.fit(this.state.graph.points);
    this.draw();
  }

  viewCommand(command) {
    switch (command) {
      case 'zoom-in':
        this.view.zoom(1.25);
        break;
      case 'zoom-out':
        this.view.zoom(0.8);
        break;
      case 'fit':
        this.view.fit(this.state.graph.points);
        break;
      default:
        this.view.setAxisView(command);
        this.view.fit(this.state.graph.points);
    }
    this.draw();
  }

  /** Moves the selected vertex one step of the grid along the axis nearest the screen direction (dx, dy). */
  nudge(dx, dy) {
    const { graph, selected } = this.state;
    if (selected === null) {
      return;
    }
    const [right, up] = this.view.screenAxes();
    const direction = right.map((r, i) => r * dx + up[i] * dy);
    let axis = 0;
    direction.forEach((value, i) => {
      if (Math.abs(value) > Math.abs(direction[axis])) {
        axis = i;
      }
    });
    const scale = 10 ** graph.decimals;
    const coordinates = graph.vertices[selected].slice();
    const scaled = Math.round(Number(coordinates[axis]) * scale) + Math.sign(direction[axis]);
    coordinates[axis] = decimalText(scaled, graph.decimals);
    this.moveVertex(selected, coordinates);
  }

  // ---- Saving and opening ----

  save() {
    const graph = this.engine.toJson();
    const content = { graph };
    if (this.state.beacon !== null) {
      content.beacons = [this.state.beacon];
    }
    const blob = new Blob([`${JSON.stringify(content, null, 1)}\n`], { type: 'application/json' });
    const link = document.createElement('a');
    link.href = URL.createObjectURL(blob);
    link.download = `${(this.state.label || 'graph').replace(/[^\w.-]+/g, '-').toLowerCase()}.json`;
    document.body.appendChild(link);
    link.click();
    link.remove();
    setTimeout(() => URL.revokeObjectURL(link.href), 1000);
    this.say(`Saved as ${link.download}, in the conformance format.`);
  }

  /** Opens a JSON file: a graph in the conformance format, a case or a scenario that holds one, or a conformance file, whose first case it opens. */
  async open(file) {
    let content;
    try {
      content = JSON.parse(await file.text());
    } catch (error) {
      this.say(`${file.name} is not JSON: ${error.message}`, 'error');
      return false;
    }
    let label = file.name.replace(/\.json$/i, '');
    let note = '';
    if (Array.isArray(content?.cases)) {
      const cases = content.cases.filter((c) => c.graph);
      if (cases.length === 0) {
        this.say(`${file.name} holds no graph.`, 'error');
        return false;
      }
      content = cases[0];
      label = `${label}: ${content.name ?? 'case 1'}`;
      note = cases.length > 1 ? ` (the first of its ${cases.length} cases)` : '';
    }
    const graph = content?.graph ?? content;
    if (!Array.isArray(graph?.vertices)) {
      this.say(`${file.name} is not a graph in the conformance format: it has no "vertices".`, 'error');
      return false;
    }
    const beacon = content.beacons?.[0] ?? content.queries?.[0]?.beacon ?? 0;
    const loaded = this.loadGraph(graph, beacon, label);
    if (loaded) {
      this.say(`Opened ${file.name}${note}.`);
    }
    return loaded;
  }

  /** Opens a file dropped on the page, as Open does: one file at a time. */
  async drop(files) {
    if (files.length !== 1) {
      this.say(`Drop one file at a time: ${files.length} were dropped.`, 'error');
      this.draw();
      return false;
    }
    const opened = await this.open(files[0]);
    this.draw();
    return opened;
  }

  // ---- Drawing ----

  draw() {
    this.frame = null;
    const { state } = this;
    this.drawing.render({ ...state, view: this.view });
    renderPanel(this.el.panel, state);
    renderLegend(this.el.legend, state);
    this.el.hint.textContent = toolHint(state.tool, state.graph.dimension, state.tab);
    this.el.hint.classList.toggle('beside-gizmo', state.graph.dimension === 3);
    if (this.el.status.contains(document.activeElement)) {
      // Do not replace a coordinate while it is being typed: only the message changes.
      const message = this.el.status.querySelector('.status-message');
      message.textContent = state.message?.text ?? '';
    } else {
      renderStatus(this.el.status, state);
    }
  }

  /** Draws on the next frame, once, however many pointer moves come before it. */
  requestDraw() {
    if (this.frame === null) {
      this.frame = requestAnimationFrame(() => this.draw());
    }
  }

  say(text, kind = 'info') {
    this.state.message = { text, kind };
  }

  /** A rejected change: its reason in words, and what it would have broken flashed on the drawing. */
  reject(answer, extra = {}) {
    const decimals = this.state.graph.decimals;
    this.say(`Not done: ${describeFailure(answer, decimals)}`, 'error');
    const vertices = [];
    const segments = [...(extra.segments ?? [])];
    for (const violation of answer.violations ?? []) {
      if (violation.kind === 'vertex_inside_segment') {
        segments.push(violation.segment);
        vertices.push(violation.vertex);
      } else if (violation.kind === 'coincident_vertices') {
        vertices.push(...violation.vertices);
      }
    }
    this.state.flash = { vertices, segments, at: extra.at };
    this.draw();
    return answer;
  }

  // ---- Gestures ----

  local(event) {
    const rect = this.el.svg.getBoundingClientRect();
    return [event.clientX - rect.left, event.clientY - rect.top];
  }

  pointerDown(event) {
    if (event.pointerType === 'mouse' && event.button !== 0 && event.button !== 1) {
      return;
    }
    const [x, y] = this.local(event);
    const vertex = this.drawing.pickVertex(x, y);
    const { tool, graph } = this.state;
    const base = { start: [x, y], last: [x, y], moved: false, pointer: event.pointerId };
    try {
      this.el.svg.setPointerCapture(event.pointerId);
    } catch {
      // A synthetic event has no pointer to capture.
    }
    if (event.button === 1) {
      this.gesture = { ...base, kind: 'pan' };
    } else if (tool === 'select' && vertex !== null) {
      this.select(vertex);
      const screen = this.drawing.screen[vertex];
      this.gesture = { ...base, kind: 'move', vertex, from: screen, depth: this.view.depthOf(graph.points[vertex]), text: graph.vertices[vertex].join() };
    } else if (tool === 'link' && vertex !== null) {
      this.gesture = { ...base, kind: 'link', from: vertex };
    } else {
      this.gesture = { ...base, kind: graph.dimension === 3 && !event.shiftKey ? 'turn' : 'pan' };
    }
    event.preventDefault();
  }

  pointerMove(event) {
    const [x, y] = this.local(event);
    const gesture = this.gesture;
    if (!gesture) {
      this.hoverAt(x, y);
      return;
    }
    if (Math.hypot(x - gesture.start[0], y - gesture.start[1]) > 3) {
      gesture.moved = true;
    }
    if (!gesture.moved) {
      return;
    }
    switch (gesture.kind) {
      case 'move':
        this.dragVertex(gesture, x, y);
        break;
      case 'link':
        this.state.rubber = { from: gesture.from, to: [x, y] };
        this.state.hover = this.drawing.pickVertex(x, y);
        this.requestDraw();
        break;
      case 'turn':
        this.view.rotateBy(x - gesture.last[0], y - gesture.last[1]);
        this.requestDraw();
        break;
      default:
        this.view.panBy(x - gesture.last[0], y - gesture.last[1]);
        this.requestDraw();
    }
    gesture.last = [x, y];
  }

  /** Moves the dragged vertex in the plane facing the screen, snapped to the grid; a rejected place leaves it at its last valid one. */
  dragVertex(gesture, x, y) {
    const { graph } = this.state;
    const target = this.view.unproject(gesture.from[0] + x - gesture.start[0], gesture.from[1] + y - gesture.start[1], gesture.depth);
    const coordinates = target.map((value) => snapText(value, graph.decimals));
    const text = coordinates.join();
    if (text === gesture.text) {
      return;
    }
    gesture.text = text;
    const answer = this.engine.moveVertex(gesture.vertex, coordinates);
    if (answer.ok) {
      this.state.message = null;
      this.refresh();
      this.requestDraw();
    } else {
      this.reject(answer);
    }
  }

  pointerUp(event) {
    const gesture = this.gesture;
    this.gesture = null;
    try {
      this.el.svg.releasePointerCapture(event.pointerId);
    } catch {
      // Nothing was captured.
    }
    if (!gesture) {
      return;
    }
    const [x, y] = this.local(event);
    if (gesture.kind === 'link') {
      this.state.rubber = null;
      const target = this.drawing.pickVertex(x, y);
      if (target !== null && target !== gesture.from) {
        this.addLink(gesture.from, target);
      } else if (!gesture.moved) {
        this.select(gesture.from);
      }
      this.draw();
      return;
    }
    if (gesture.kind === 'move') {
      if (gesture.moved && this.state.message?.kind !== 'error') {
        this.say(`Moved vertex ${gesture.vertex} to (${this.state.graph.vertices[gesture.vertex].join(', ')}).`);
      }
      this.draw();
      return;
    }
    if (!gesture.moved) {
      this.click(x, y);
    }
  }

  /** A click that did not drag: what it does depends on the tool. */
  click(x, y) {
    const vertex = this.drawing.pickVertex(x, y);
    switch (this.state.tool) {
      case 'add':
        if (vertex !== null) {
          this.select(vertex);
        } else {
          this.addVertexAt(x, y);
        }
        break;
      case 'delete':
        if (vertex !== null) {
          this.removeVertex(vertex);
        } else {
          const link = this.drawing.pickLink(x, y);
          if (link) {
            this.removeLink(link);
          }
        }
        break;
      case 'beacon':
        if (vertex === null) {
          break;
        }
        // In the Cover tab the Beacon tool picks the beacons of a cover by hand.
        if (this.state.tab === 'cover') {
          this.addCoverBeacon(vertex);
          break;
        }
        this.setBeacon(vertex);
        break;
      default:
        this.select(vertex);
    }
  }

  hoverAt(x, y) {
    const vertex = this.drawing.pickVertex(x, y);
    const pointerText = this.state.graph.dimension === 2
      ? `pointer (${this.view.unproject(x, y).map((v) => snapText(v, this.state.graph.decimals)).join(', ')})`
      : '';
    if (vertex !== this.state.hover || pointerText !== this.state.pointerText) {
      this.state.hover = vertex;
      this.state.pointerText = pointerText;
      this.requestDraw();
    }
  }

  wheel(event) {
    event.preventDefault();
    const [x, y] = this.local(event);
    const factor = Math.exp(-event.deltaY * (event.ctrlKey ? 0.01 : 0.0015));
    this.view.zoomAt(factor, x, y);
    this.requestDraw();
  }

  keyDown(event) {
    const typing = event.target.closest?.('input, select, textarea');
    if (typing) {
      if (event.key === 'Escape') {
        event.target.blur();
      }
      return;
    }
    if (event.metaKey || event.ctrlKey || event.altKey) {
      return;
    }
    const key = event.key.toLowerCase();
    const arrows = { arrowleft: [-1, 0], arrowright: [1, 0], arrowup: [0, 1], arrowdown: [0, -1] };
    if (TOOL_KEYS[key]) {
      this.setTool(TOOL_KEYS[key]);
    } else if (TAB_KEYS[key]) {
      this.setTab(TAB_KEYS[key]);
    } else if (key === 'f') {
      this.fit();
    } else if (key === '+' || key === '=') {
      this.viewCommand('zoom-in');
    } else if (key === '-') {
      this.viewCommand('zoom-out');
    } else if ((key === 'delete' || key === 'backspace') && this.state.selected !== null) {
      this.removeVertex(this.state.selected);
    } else if (key === 'escape') {
      this.gesture = null;
      this.state.rubber = null;
      this.select(null);
    } else if (arrows[key] && this.state.selected !== null) {
      this.nudge(...arrows[key]);
    } else {
      return;
    }
    event.preventDefault();
  }

  // ---- Wiring ----

  fillExamples() {
    const groups = new Map();
    for (const example of this.examples) {
      if (!groups.has(example.group)) {
        groups.set(example.group, []);
      }
      groups.get(example.group).push(example);
    }
    let html = '<option value="current" id="current-example"></option>';
    for (const [group, examples] of groups) {
      html += `<optgroup label="${group}">${examples.map((e) => `<option value="${e.id}">${e.label}</option>`).join('')}</optgroup>`;
    }
    html += '<optgroup label="New"><option value="empty-2d">Empty 2D graph</option><option value="empty-3d">Empty 3D graph</option></optgroup>';
    this.el.examples.innerHTML = html;
    this.el.current = this.el.examples.querySelector('#current-example');
  }

  wire() {
    const { el } = this;
    el.svg.addEventListener('pointerdown', (e) => this.pointerDown(e));
    el.svg.addEventListener('pointermove', (e) => this.pointerMove(e));
    el.svg.addEventListener('pointerup', (e) => this.pointerUp(e));
    el.svg.addEventListener('pointercancel', () => {
      this.gesture = null;
      this.state.rubber = null;
      this.draw();
    });
    el.svg.addEventListener('pointerleave', () => {
      if (!this.gesture && this.state.hover !== null) {
        this.state.hover = null;
        this.requestDraw();
      }
    });
    el.svg.addEventListener('dblclick', (e) => {
      // A double-click comes after its two clicks: with Delete they removed what they hit, and
      // with Add, on empty space, they added a vertex there.
      const vertex = this.drawing.pickVertex(...this.local(e));
      const tool = this.state.tool;
      // The cover by hand: a double-click removes a beacon, or on empty space all of them. Its two
      // clicks did nothing to a beacon, and on a vertex that was not one, they added it.
      if (tool === 'beacon' && this.state.tab === 'cover') {
        if (vertex === null) {
          this.clearCover();
          return;
        }
        this.removeCoverBeacon(vertex);
        return;
      }
      if (tool === 'delete' || (vertex === null && tool === 'add')) {
        return;
      }
      if (vertex === null) {
        this.clearBeacon();
        return;
      }
      this.setBeacon(vertex);
    });
    el.svg.addEventListener('wheel', (e) => this.wheel(e), { passive: false });
    document.addEventListener('keydown', (e) => this.keyDown(e));

    for (const button of el.tools) {
      button.addEventListener('click', () => this.setTool(button.dataset.tool));
    }
    for (const button of el.tabs) {
      button.addEventListener('click', () => this.setTab(button.dataset.tab));
    }
    for (const button of el.viewButtons) {
      button.addEventListener('click', () => this.viewCommand(button.dataset.view));
    }
    el.examples.addEventListener('change', () => {
      const id = el.examples.value;
      if (id !== 'current') {
        this.loadExample(id);
      }
      el.examples.value = 'current';
    });
    el.open.addEventListener('click', () => el.file.click());
    el.file.addEventListener('change', async () => {
      const [file] = el.file.files;
      if (file) {
        await this.open(file);
        this.draw();
      }
      el.file.value = '';
    });
    // A file dragged anywhere over the page: without these, the browser would leave the page to
    // show the dropped file. A drag of anything but files is left to the browser.
    document.addEventListener('dragenter', (e) => {
      if (!carriesFiles(e)) {
        return;
      }
      this.dragDepth += 1;
      el.drop.hidden = false;
    });
    document.addEventListener('dragover', (e) => {
      if (!carriesFiles(e)) {
        return;
      }
      e.preventDefault();
      e.dataTransfer.dropEffect = 'copy';
    });
    document.addEventListener('dragleave', (e) => {
      if (!carriesFiles(e)) {
        return;
      }
      this.dragDepth = Math.max(0, this.dragDepth - 1);
      el.drop.hidden = this.dragDepth === 0;
    });
    document.addEventListener('drop', (e) => {
      if (!carriesFiles(e)) {
        return;
      }
      e.preventDefault();
      this.dragDepth = 0;
      el.drop.hidden = true;
      this.drop([...e.dataTransfer.files]);
    });
    el.save.addEventListener('click', () => {
      this.save();
      this.draw();
    });
    el.directed.addEventListener('change', () => this.setDirected(el.directed.checked));
    el.decimals.addEventListener('change', () => this.setDecimals(Number(el.decimals.value)));
    el.about.addEventListener('click', () => el.intro.showModal());
    el.intro.addEventListener('close', () => remember(INTRO_SEEN));

    el.panel.addEventListener('click', (e) => {
      const action = e.target.closest('[data-action]')?.dataset.action;
      if (action === 'kernel') {
        this.computeKernel();
      } else if (action === 'minimum-cover') {
        this.computeCover('minimum');
      } else if (action === 'greedy-cover') {
        this.computeCover('greedy');
      }
    });
    el.panel.addEventListener('pointerover', (e) => {
      const end = e.target.closest('[data-end]')?.dataset.end;
      const component = e.target.closest('[data-component]')?.dataset.component;
      const highlightEnd = end === undefined ? null : Number(end);
      const highlightComponent = component === undefined ? null : Number(component);
      if (highlightEnd !== this.state.highlightEnd || highlightComponent !== this.state.highlightComponent) {
        this.state.highlightEnd = highlightEnd;
        this.state.highlightComponent = highlightComponent;
        this.drawing.render({ ...this.state, view: this.view });
      }
    });
    el.panel.addEventListener('pointerleave', () => {
      this.state.highlightEnd = null;
      this.state.highlightComponent = null;
      this.drawing.render({ ...this.state, view: this.view });
    });
    el.status.addEventListener('change', (e) => {
      const axis = e.target.dataset?.axis;
      const { selected, graph } = this.state;
      if (axis === undefined || selected === null) {
        return;
      }
      const coordinates = graph.vertices[selected].slice();
      coordinates[Number(axis)] = e.target.value.trim();
      e.target.blur();
      this.moveVertex(selected, coordinates);
      renderStatus(el.status, this.state);
    });
    el.status.addEventListener('keydown', (e) => {
      if (e.key === 'Enter' && e.target.dataset?.axis !== undefined) {
        e.target.blur();
      }
    });

    new ResizeObserver(() => {
      const { width, height } = el.canvas.getBoundingClientRect();
      if (width === 0 || height === 0) {
        return;
      }
      this.view.setSize(width, height);
      if (!this.sized) {
        this.sized = true;
        this.view.fit(this.state.graph.points);
      }
      this.draw();
    }).observe(el.canvas);
  }
}

function elements() {
  const $ = (selector) => document.querySelector(selector);
  return {
    svg: $('#drawing'),
    canvas: $('#canvas'),
    panel: $('#panel'),
    legend: $('#legend'),
    hint: $('#hint'),
    status: $('#status'),
    computing: $('#computing'),
    drop: $('#drop'),
    examples: $('#examples'),
    open: $('#open'),
    file: $('#file'),
    save: $('#save'),
    dimension: $('#dimension'),
    directed: $('#directed'),
    decimals: $('#decimals'),
    about: $('#about'),
    intro: $('#intro'),
    tools: [...document.querySelectorAll('[data-tool]')],
    tabs: [...document.querySelectorAll('[data-tab]')],
    viewButtons: [...document.querySelectorAll('[data-view]')],
    viewControls: $('.view-controls'),
    axisButtons: [...document.querySelectorAll('[data-view="front"], [data-view="top"], [data-view="side"]')],
  };
}

/** Waits until the browser has painted what the page just changed; a hidden tab paints no frames, so a timer ends the wait too. */
function nextPaint() {
  return new Promise((resolve) => {
    requestAnimationFrame(() => setTimeout(resolve, 0));
    setTimeout(resolve, 60);
  });
}

function formatDuration(ms) {
  return ms < 1 ? `${(ms * 1000).toFixed(0)} µs` : ms < 1000 ? `${ms.toFixed(ms < 10 ? 1 : 0)} ms` : `${(ms / 1000).toFixed(2)} s`;
}

/** Whether a drag event carries files, rather than text or a link. */
function carriesFiles(event) {
  return Array.from(event.dataTransfer?.types ?? []).includes('Files');
}

function remember(key) {
  try {
    localStorage.setItem(key, '1');
  } catch {
    // Storage can be off: the intro then shows on every visit.
  }
}

function seen(key) {
  try {
    return localStorage.getItem(key) === '1';
  } catch {
    return false;
  }
}

/** Starts the page: the engine, the examples, the first graph; or says what to build when the engine is missing. */
async function main() {
  let engine;
  try {
    engine = await loadEngine();
  } catch (error) {
    document.querySelector('#fatal').hidden = false;
    document.querySelector('#fatal-detail').textContent = String(error);
    return null;
  }
  let catalog = { start: null, examples: [] };
  try {
    catalog = await (await fetch('examples.json')).json();
  } catch {
    // Without examples.json the page still works, from an empty graph.
  }
  const app = new App(engine, catalog.examples);
  app.setTool('select');
  // ?example=ID opens an example of the menu, and ?tab=attraction, kernel or cover a tab.
  const parameters = new URLSearchParams(location.search);
  const first = parameters.has('selftest') ? null : parameters.get('example');
  if (!app.loadExample(first ?? catalog.start ?? 'empty-2d') && !app.loadExample(catalog.start)) {
    app.loadExample('empty-2d');
  }
  if (['attraction', 'kernel', 'cover'].includes(parameters.get('tab'))) {
    app.setTab(parameters.get('tab'));
  }
  // ?compute=kernel, minimum or greedy computes it after loading: a link to a computed result.
  const compute = parameters.get('compute');
  if (compute === 'kernel') {
    app.setTab('kernel');
    await app.computeKernel();
  } else if (compute === 'minimum' || compute === 'greedy') {
    app.setTab('cover');
    await app.computeCover(compute);
  }
  window.playground = app;
  if (parameters.has('selftest')) {
    const { run } = await import('./selftest.js');
    await run(app);
  } else if (!seen(INTRO_SEEN) && !parameters.has('nointro')) {
    app.el.intro.showModal();
  }
  return app;
}

main();
