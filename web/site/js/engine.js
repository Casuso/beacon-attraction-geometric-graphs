// The engine (docs/WEB.md, "The engine"): the library's own graph, compiled to WebAssembly, behind
// calls that answer parsed JSON. Lists go in as JSON text and coordinates as decimal text, so the
// library receives exactly what the page means; every answer has "ok", and a failure also has
// "message" and "violations".

import init, { Playground } from '../pkg/beacon_attraction_web.js';

/** Loads the WebAssembly module and starts an empty graph. */
export async function loadEngine() {
  await init();
  return new Engine(new Playground());
}

export class Engine {
  #playground;

  constructor(playground) {
    this.#playground = playground;
  }

  /** Replaces the graph with one in the conformance format; a graph that cannot be built leaves the current one. */
  load(graph) {
    return parse(this.#playground.load(JSON.stringify(graph)));
  }

  /** Replaces the graph with an empty one. */
  reset(dimension, decimals, directed) {
    return parse(this.#playground.reset(dimension, decimals, directed));
  }

  /** What the page draws: dimension, decimals, directed, vertices (decimal text), links. */
  graph() {
    return parse(this.#playground.graph());
  }

  /** The graph in the conformance format, for saving. */
  toJson() {
    return JSON.parse(this.#playground.toJson());
  }

  get vertexCount() {
    return this.#playground.vertexCount();
  }

  addVertex(coordinates) {
    return parse(this.#playground.addVertex(JSON.stringify(coordinates)));
  }

  moveVertex(vertex, coordinates) {
    return parse(this.#playground.moveVertex(vertex, JSON.stringify(coordinates)));
  }

  removeVertex(vertex) {
    return parse(this.#playground.removeVertex(vertex));
  }

  addLink(u, v) {
    return parse(this.#playground.addLink(u, v));
  }

  removeLink(u, v) {
    return parse(this.#playground.removeLink(u, v));
  }

  setDirected(directed) {
    return parse(this.#playground.setDirected(directed));
  }

  setDecimals(decimals) {
    return parse(this.#playground.setDecimals(decimals));
  }

  /** The attraction forest of `beacon`: ends, endOf (each vertex's end), next (each vertex's next vertex, or -1). */
  forest(beacon) {
    return parse(this.#playground.forest(beacon));
  }

  /** count, numberOf (each vertex's component), vertices (each component's, ascending). */
  components() {
    return parse(this.#playground.components());
  }

  /** The vertex kernel, and each component with its kernel. */
  kernel() {
    return parse(this.#playground.kernel());
  }

  /** inKernel and inComponentKernel for one vertex. */
  kernelTest(vertex) {
    return parse(this.#playground.kernelTest(vertex));
  }

  /** A cover by hand: what these beacons attract together, as a computed cover answers it, without a lower bound. */
  coverOf(beacons) {
    return parse(this.#playground.coverOf(JSON.stringify(beacons)));
  }

  /** beacons, lowerBound, optimal; attractedBy (for each vertex, every [beacon, steps] that attracts it); coveredBy (the beacon it reaches in the fewest steps). */
  minimumCover() {
    return parse(this.#playground.minimumCover());
  }

  greedyCover() {
    return parse(this.#playground.greedyCover());
  }
}

function parse(text) {
  return JSON.parse(text);
}
