// The drawing (docs/WEB.md, "The page", "Marks and colors"): the graph in SVG, through the view's
// projection, colored by the active tab's results, and what lies under the pointer. Positions
// are floating point, for drawing only.

import { gridStep } from './view.js';

const NS = 'http://www.w3.org/2000/svg';

// The hues of the trees other than the beacon's, and of a cover's beacons: mid tones that read on
// light and dark backgrounds alike. The beacon's tree has its own color, --beacon.
const PALETTE = [
  '#e07b1f', '#9b4fd8', '#d6407e', '#4f9a2a', '#c0392b', '#2b9aa8',
  '#8a6d1d', '#6a5acd', '#d4a017', '#1b7f5c', '#e05a9a', '#5d7f99',
];

const RADIUS = 5.5;

/** The color of the tree at `place` among the forest's ends: the beacon's first. */
export function endColor(place) {
  return place === 0 ? 'var(--beacon)' : PALETTE[(place - 1) % PALETTE.length];
}

/** The i-th color of the palette, for a cover's beacons and the components. */
export function paletteColor(i) {
  return PALETTE[i % PALETTE.length];
}

export class Drawing {
  constructor(svg) {
    this.svg = svg;
    this.layers = {};
    for (const name of ['grid', 'regions', 'links', 'steps', 'marks', 'vertices', 'labels', 'overlay']) {
      const layer = document.createElementNS(NS, 'g');
      layer.setAttribute('class', `layer-${name}`);
      svg.appendChild(layer);
      this.layers[name] = layer;
    }
    this.screen = [];
    this.drawnLinks = [];
  }

  /**
   * Draws the scene: the graph and view, the tab, and the results it shows. `scene` has graph
   * (with points), view, tab, beacon, selected, hover, forest, components, kernel, cover,
   * highlightEnd, highlightComponent, flash, rubber and ground.
   */
  render(scene) {
    const { graph, view } = scene;
    this.view = view;
    this.svg.setAttribute('viewBox', `0 0 ${view.width} ${view.height}`);
    this.screen = graph.points.map((p) => view.project(p));
    this.drawnLinks = linkPairs(graph);
    this.directions = linkDirections(this.screen, this.drawnLinks);
    this.fade = fader(this.screen, view.dimension === 3);

    this.layers.grid.innerHTML = view.dimension === 3 ? this.ground(scene) : this.grid(scene);
    this.layers.regions.innerHTML = scene.tab === 'kernel' ? this.regions(scene) : '';
    this.layers.links.innerHTML = this.links(scene);
    this.layers.steps.innerHTML = scene.tab === 'attraction' && scene.forest ? this.steps(scene) : '';
    this.layers.marks.innerHTML = scene.tab === 'attraction' && scene.forest ? this.deadPoints(scene) : '';
    const [vertices, labels] = this.vertices(scene);
    this.layers.vertices.innerHTML = vertices;
    this.layers.labels.innerHTML = labels;
    this.layers.overlay.innerHTML = this.overlay(scene);
  }

  /** The vertex under (x, y), the nearest within reach, or null; in 3D the nearer of two at the same place. */
  pickVertex(x, y, reach = 11) {
    let best = null;
    let bestDistance = reach * reach;
    this.screen.forEach(([sx, sy, depth], vertex) => {
      const distance = (sx - x) ** 2 + (sy - y) ** 2;
      const nearer = best !== null && Math.abs(distance - bestDistance) < 1 && depth > this.screen[best][2];
      if (distance < bestDistance || nearer) {
        best = vertex;
        bestDistance = distance;
      }
    });
    return best;
  }

  /**
   * The link under (x, y), or null: {u, v, forward, backward, t}, with u < v, forward and backward
   * whether the arcs u→v and v→u exist (both, for an edge), and t where along u→v the point falls.
   */
  pickLink(x, y, reach = 6) {
    let best = null;
    let bestDistance = reach;
    for (const link of this.drawnLinks) {
      const [ux, uy] = this.screen[link.u];
      const [vx, vy] = this.screen[link.v];
      const [distance, t] = toSegment(x, y, ux, uy, vx, vy);
      if (distance < bestDistance) {
        best = { ...link, t };
        bestDistance = distance;
      }
    }
    return best;
  }

  grid({ view, graph }) {
    const step = gridStep(view.scale, graph.decimals, 26);
    const [left, top] = view.unproject(0, 0);
    const [right, bottom] = view.unproject(view.width, view.height);
    const columns = Math.floor(left / step);
    const rows = Math.floor(bottom / step);
    if ((right - left) / step > 400 || (top - bottom) / step > 400) {
      return '';
    }
    let lines = '';
    for (let i = columns; i * step <= right; i++) {
      const [sx] = view.project([i * step, 0]);
      lines += `M${sx.toFixed(1)} 0V${view.height}`;
    }
    for (let j = rows; j * step <= top; j++) {
      const [, sy] = view.project([0, j * step]);
      lines += `M0 ${sy.toFixed(1)}H${view.width}`;
    }
    const [ox, oy] = view.project([0, 0]);
    const axes = `M${ox.toFixed(1)} 0V${view.height}M0 ${oy.toFixed(1)}H${view.width}`;
    return `<path class="grid" d="${lines}"/><path class="grid-axis" d="${axes}"/>`;
  }

  /** In 3D, a grid on the ground under the graph (its lowest y; y = 0 when empty), and the axes' directions. */
  ground({ view, graph }) {
    let svg = this.gizmo(view);
    const points = graph.points.length > 0 ? graph.points : [[-5, 0, -5], [5, 0, 5]];
    const low = [0, 1, 2].map((i) => Math.min(...points.map((p) => p[i])));
    const high = [0, 1, 2].map((i) => Math.max(...points.map((p) => p[i])));
    const extent = Math.max(high[0] - low[0], high[2] - low[2], 1);
    const step = niceStep(extent / 8, graph.decimals);
    const [x0, x1] = [Math.floor(low[0] / step) - 1, Math.ceil(high[0] / step) + 1];
    const [z0, z1] = [Math.floor(low[2] / step) - 1, Math.ceil(high[2] / step) + 1];
    let lines = '';
    for (let i = x0; i <= x1; i++) {
      lines += segment(view.project([i * step, low[1], z0 * step]), view.project([i * step, low[1], z1 * step]));
    }
    for (let k = z0; k <= z1; k++) {
      lines += segment(view.project([x0 * step, low[1], k * step]), view.project([x1 * step, low[1], k * step]));
    }
    svg += `<path class="ground" d="${lines}"/>`;
    return svg;
  }

  /** The directions of the x, y and z axes on the screen, in the lower left corner. */
  gizmo(view) {
    const [cx, cy] = [34, view.height - 34];
    let svg = '';
    ['x', 'y', 'z'].forEach((name, axis) => {
      const dx = view.rotation[0][axis] * 22;
      const dy = -view.rotation[1][axis] * 22;
      svg += `<line class="gizmo" x1="${cx}" y1="${cy}" x2="${(cx + dx).toFixed(1)}" y2="${(cy + dy).toFixed(1)}"/>`;
      svg += `<text class="gizmo-label" x="${(cx + dx * 1.3).toFixed(1)}" y="${(cy + dy * 1.3 + 4).toFixed(1)}">${name}</text>`;
    });
    return svg;
  }

  /** In the Kernel tab, each component as a soft region around its vertices. */
  regions({ components, highlightComponent }) {
    if (!components) {
      return '';
    }
    return components.vertices
      .map((vertices, number) => {
        const hull = convexHull(vertices.map((v) => this.screen[v]));
        const d = hull.length === 1
          ? `M${hull[0][0].toFixed(1)} ${hull[0][1].toFixed(1)}h0.01`
          : `M${hull.map(([x, y]) => `${x.toFixed(1)} ${y.toFixed(1)}`).join('L')}Z`;
        // One opacity for the whole shape, so that its fill and its wide stroke do not add up.
        const opacity = number === highlightComponent ? 0.26 : 0.12;
        const color = paletteColor(number);
        return `<g opacity="${opacity}"><path class="region" d="${d}" style="fill:${color};stroke:${color}"/></g>`;
      })
      .join('');
  }

  links({ graph, view }) {
    const sorted = view.dimension === 3
      ? [...this.drawnLinks].sort((a, b) => this.screen[a.u][2] + this.screen[a.v][2] - this.screen[b.u][2] - this.screen[b.v][2])
      : this.drawnLinks;
    let svg = '';
    for (const link of sorted) {
      const from = this.screen[link.u];
      const to = this.screen[link.v];
      const opacity = this.fade((from[2] + to[2]) / 2);
      svg += `<line class="link" x1="${from[0].toFixed(1)}" y1="${from[1].toFixed(1)}" x2="${to[0].toFixed(1)}" y2="${to[1].toFixed(1)}" opacity="${opacity}"/>`;
      if (graph.directed) {
        if (link.forward) {
          svg += arcHead(from, to, opacity);
        }
        if (link.backward) {
          svg += arcHead(to, from, opacity);
        }
      }
    }
    return svg;
  }

  /** Each vertex's steepest step, along its edge in its tree's color, with an arrow; and the slides into dead points. */
  steps({ forest, highlightEnd }) {
    let svg = '';
    forest.next.forEach((next, vertex) => {
      const place = forest.endOf[vertex];
      const end = forest.ends[place];
      const from = this.screen[vertex];
      let to = null;
      if (next >= 0) {
        to = this.screen[next];
      } else if (end.kind === 'dead_point' && end.segment.includes(vertex)) {
        to = this.deadPointScreen(end);
      }
      if (to === null) {
        return;
      }
      const dim = highlightEnd !== null && highlightEnd !== place ? ' dim' : '';
      const color = endColor(place);
      const opacity = this.fade(from[2]);
      svg += `<line class="step${dim}" x1="${from[0].toFixed(1)}" y1="${from[1].toFixed(1)}" x2="${to[0].toFixed(1)}" y2="${to[1].toFixed(1)}" style="stroke:${color}" opacity="${opacity}"/>`;
      svg += stepHead(from, to, color, dim, opacity);
    });
    return svg;
  }

  deadPoints({ forest, highlightEnd }) {
    let svg = '';
    forest.ends.forEach((end, place) => {
      if (end.kind !== 'dead_point') {
        return;
      }
      const [x, y] = this.deadPointScreen(end);
      const dim = highlightEnd !== null && highlightEnd !== place ? ' dim' : '';
      const s = 5.5;
      svg += `<path class="dead-point${dim}" d="M${x - s} ${y - s}L${x + s} ${y + s}M${x - s} ${y + s}L${x + s} ${y - s}" style="stroke:${endColor(place)}"/>`;
    });
    return svg;
  }

  deadPointScreen(end) {
    return this.view.project(end.at);
  }

  vertices(scene) {
    const { graph, view, tab, beacon, selected, hover, forest, kernel, cover, highlightEnd } = scene;
    const order = [...graph.points.keys()];
    if (view.dimension === 3) {
      order.sort((a, b) => this.screen[a][2] - this.screen[b][2]);
    }
    const crowded = isCrowded(this.screen);
    const deadVertices = new Set(forest ? forest.ends.filter((e) => e.kind === 'dead_vertex').map((e) => e.vertex) : []);
    const kernelSet = new Set(kernel ? kernel.kernel : []);
    const componentKernelSet = new Set(componentKernels(kernel));
    const coverBeacons = cover ? cover.beacons : [];
    let shapes = '';
    let labels = '';
    for (const vertex of order) {
      const [x, y, depth] = this.screen[vertex];
      const opacity = this.fade(depth);
      let fill = 'var(--vertex)';
      let dim = '';
      if (tab === 'attraction' && forest) {
        const place = forest.endOf[vertex];
        fill = endColor(place);
        dim = highlightEnd !== null && highlightEnd !== place ? ' dim' : '';
      } else if (tab === 'kernel' && kernel) {
        fill = kernelSet.has(vertex) || componentKernelSet.has(vertex) ? 'var(--kernel)' : 'var(--vertex)';
      } else if (tab === 'cover' && cover) {
        const by = cover.coveredBy[vertex];
        fill = by === null ? 'var(--vertex)' : paletteColor(coverBeacons.indexOf(by));
      }
      const r = vertex === hover ? RADIUS + 1.5 : RADIUS;
      if (tab === 'attraction' && deadVertices.has(vertex)) {
        shapes += `<rect class="vertex${dim}" x="${(x - r).toFixed(1)}" y="${(y - r).toFixed(1)}" width="${2 * r}" height="${2 * r}" style="fill:${fill}" opacity="${opacity}"/>`;
      } else {
        shapes += `<circle class="vertex${dim}" cx="${x.toFixed(1)}" cy="${y.toFixed(1)}" r="${r}" style="fill:${fill}" opacity="${opacity}"/>`;
      }
      if (vertex === beacon && tab === 'attraction') {
        shapes += `<circle class="beacon-ring" cx="${x.toFixed(1)}" cy="${y.toFixed(1)}" r="${r + 5}"/>`;
      }
      if (tab === 'cover' && coverBeacons.includes(vertex)) {
        shapes += `<circle class="beacon-ring" cx="${x.toFixed(1)}" cy="${y.toFixed(1)}" r="${r + 5}" style="stroke:${paletteColor(coverBeacons.indexOf(vertex))}"/>`;
      }
      if (tab === 'kernel' && (kernelSet.has(vertex) || componentKernelSet.has(vertex))) {
        const kind = kernelSet.has(vertex) ? 'kernel-ring' : 'kernel-ring component';
        shapes += `<circle class="${kind}" cx="${x.toFixed(1)}" cy="${y.toFixed(1)}" r="${r + 4}"/>`;
      }
      if (vertex === selected) {
        shapes += `<circle class="selected-ring" cx="${x.toFixed(1)}" cy="${y.toFixed(1)}" r="${r + 9}"/>`;
      }
      const important = (vertex === beacon && tab === 'attraction') || vertex === selected || vertex === hover;
      if (!crowded || important) {
        const [lx, ly, anchor] = labelPlace(x, y, r, this.directions[vertex]);
        labels += `<text class="label${important ? ' important' : ''}" x="${lx.toFixed(1)}" y="${ly.toFixed(1)}" text-anchor="${anchor}" opacity="${opacity}">${vertex}</text>`;
      }
    }
    return [shapes, labels];
  }

  overlay({ view, graph, selected, flash, rubber }) {
    let svg = '';
    if (view.dimension === 3 && selected !== null && graph.points.length > 0) {
      const low = Math.min(...graph.points.map((p) => p[1]));
      const p = graph.points[selected];
      const top = this.screen[selected];
      const foot = view.project([p[0], low, p[2]]);
      svg += `<line class="drop-line" x1="${top[0].toFixed(1)}" y1="${top[1].toFixed(1)}" x2="${foot[0].toFixed(1)}" y2="${foot[1].toFixed(1)}"/>`;
      svg += `<circle class="drop-foot" cx="${foot[0].toFixed(1)}" cy="${foot[1].toFixed(1)}" r="2.5"/>`;
    }
    if (rubber) {
      const [x, y] = this.screen[rubber.from];
      svg += `<line class="rubber" x1="${x.toFixed(1)}" y1="${y.toFixed(1)}" x2="${rubber.to[0].toFixed(1)}" y2="${rubber.to[1].toFixed(1)}"/>`;
    }
    if (flash) {
      for (const [u, v] of flash.segments) {
        if (u < this.screen.length && v < this.screen.length) {
          svg += `<line class="flash" x1="${this.screen[u][0].toFixed(1)}" y1="${this.screen[u][1].toFixed(1)}" x2="${this.screen[v][0].toFixed(1)}" y2="${this.screen[v][1].toFixed(1)}"/>`;
        }
      }
      for (const vertex of flash.vertices) {
        const at = vertex < this.screen.length ? this.screen[vertex] : flash.at;
        if (at) {
          svg += `<circle class="flash" cx="${at[0].toFixed(1)}" cy="${at[1].toFixed(1)}" r="${RADIUS + 6}"/>`;
        }
      }
    }
    return svg;
  }
}

/** The links to draw, once per segment, smaller id first: {u, v, forward, backward}. */
function linkPairs(graph) {
  if (!graph.directed) {
    return graph.links.map(([u, v]) => ({ u, v, forward: true, backward: true }));
  }
  const pairs = new Map();
  for (const [tail, head] of graph.links) {
    const [u, v] = tail < head ? [tail, head] : [head, tail];
    const key = `${u} ${v}`;
    const pair = pairs.get(key) ?? { u, v, forward: false, backward: false };
    if (tail === u) {
      pair.forward = true;
    } else {
      pair.backward = true;
    }
    pairs.set(key, pair);
  }
  return [...pairs.values()];
}

/** In 3D, an opacity by depth, the far elements fainter; in 2D, always 1. */
function fader(screen, threeD) {
  if (!threeD || screen.length < 2) {
    return () => 1;
  }
  const depths = screen.map((s) => s[2]);
  const [low, high] = [Math.min(...depths), Math.max(...depths)];
  if (high - low < 1e-9) {
    return () => 1;
  }
  return (depth) => (0.3 + (0.7 * (depth - low)) / (high - low)).toFixed(2);
}

/**
 * Whether the ids would overlap: more than an eighth of the vertices share a cell of 18 pixels
 * with another. A 3D projection clusters vertices, so an average spacing would not tell.
 */
function isCrowded(screen) {
  if (screen.length > 800) {
    return true;
  }
  const cells = new Map();
  for (const [x, y] of screen) {
    const key = `${Math.floor(x / 18)} ${Math.floor(y / 18)}`;
    cells.set(key, (cells.get(key) ?? 0) + 1);
  }
  let crowded = 0;
  for (const count of cells.values()) {
    if (count > 1) {
      crowded += count;
    }
  }
  return crowded > screen.length / 8;
}

/** For each vertex, the screen directions of its links, so that its label can avoid them. */
function linkDirections(screen, links) {
  const directions = screen.map(() => []);
  for (const { u, v } of links) {
    const [dx, dy, length] = direction(screen[u], screen[v]);
    if (length > 0) {
      directions[u].push([dx, dy]);
      directions[v].push([-dx, -dy]);
    }
  }
  return directions;
}

// A label goes in the corner around its vertex that is farthest from the vertex's links.
const CORNERS = [[1, -1], [-1, -1], [1, 1], [-1, 1]].map(([x, y]) => [x / Math.SQRT2, y / Math.SQRT2]);

/** Where a vertex's label goes: [x, y, text-anchor]. */
function labelPlace(x, y, r, directions) {
  let best = CORNERS[0];
  let bestClearance = -Infinity;
  for (const corner of CORNERS) {
    const clearance = Math.min(...directions.map(([dx, dy]) => 1 - (dx * corner[0] + dy * corner[1])), 2);
    if (clearance > bestClearance + 1e-9) {
      best = corner;
      bestClearance = clearance;
    }
  }
  const [cx, cy] = best;
  const lx = x + cx * (r + 7);
  const ly = y + cy * (r + 7) + (cy > 0 ? 8 : 0);
  return [lx, ly, cx > 0 ? 'start' : 'end'];
}

function segment(from, to) {
  return `M${from[0].toFixed(1)} ${from[1].toFixed(1)}L${to[0].toFixed(1)} ${to[1].toFixed(1)}`;
}

/** An arrowhead where the arc meets its head, outside the head's disc. */
function arcHead(from, to, opacity) {
  const [dx, dy, length] = direction(from, to);
  if (length < 2 * RADIUS + 8) {
    return '';
  }
  const tip = [to[0] - dx * (RADIUS + 2), to[1] - dy * (RADIUS + 2)];
  return `<path class="arc-head" d="${triangle(tip, dx, dy, 8, 3.6)}" opacity="${opacity}"/>`;
}

/** An arrowhead halfway along a step, in its tree's color. */
function stepHead(from, to, color, dim, opacity) {
  const [dx, dy, length] = direction(from, to);
  if (length < 18) {
    return '';
  }
  const tip = [from[0] + dx * (length * 0.55 + 5), from[1] + dy * (length * 0.55 + 5)];
  return `<path class="step-head${dim}" d="${triangle(tip, dx, dy, 10, 4.5)}" style="fill:${color}" opacity="${opacity}"/>`;
}

function direction(from, to) {
  const dx = to[0] - from[0];
  const dy = to[1] - from[1];
  const length = Math.hypot(dx, dy);
  return length === 0 ? [0, 0, 0] : [dx / length, dy / length, length];
}

function triangle(tip, dx, dy, length, half) {
  const base = [tip[0] - dx * length, tip[1] - dy * length];
  const left = [base[0] - dy * half, base[1] + dx * half];
  const right = [base[0] + dy * half, base[1] - dx * half];
  return `M${tip[0].toFixed(1)} ${tip[1].toFixed(1)}L${left[0].toFixed(1)} ${left[1].toFixed(1)}L${right[0].toFixed(1)} ${right[1].toFixed(1)}Z`;
}

/** The distance from (x, y) to the segment, and where along it the nearest point falls (0 to 1). */
function toSegment(x, y, ux, uy, vx, vy) {
  const [dx, dy] = [vx - ux, vy - uy];
  const length2 = dx * dx + dy * dy;
  const t = length2 === 0 ? 0 : Math.max(0, Math.min(1, ((x - ux) * dx + (y - uy) * dy) / length2));
  return [Math.hypot(x - (ux + t * dx), y - (uy + t * dy)), t];
}

/** The convex hull of screen points (Andrew's monotone chain); a single point when they all coincide. */
function convexHull(points) {
  const sorted = points.map(([x, y]) => [x, y]).sort((a, b) => a[0] - b[0] || a[1] - b[1]);
  if (sorted.length < 3) {
    return sorted.length === 2 && sorted[0][0] === sorted[1][0] && sorted[0][1] === sorted[1][1] ? [sorted[0]] : sorted;
  }
  const cross = (o, a, b) => (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0]);
  const half = (list) => {
    const hull = [];
    for (const p of list) {
      while (hull.length >= 2 && cross(hull[hull.length - 2], hull[hull.length - 1], p) <= 0) {
        hull.pop();
      }
      hull.push(p);
    }
    hull.pop();
    return hull;
  };
  const hull = [...half(sorted), ...half([...sorted].reverse())];
  return hull.length === 0 ? [sorted[0]] : hull;
}

/** A step for the 3D ground grid: 1, 2 or 5 times a power of ten near `rough`, and at least the graph's own step. */
function niceStep(rough, decimals) {
  const smallest = 10 ** -decimals;
  const power = 10 ** Math.floor(Math.log10(Math.max(rough, smallest)));
  const factor = [1, 2, 5, 10].find((f) => f * power >= rough) ?? 10;
  return Math.max(smallest, factor * power);
}

/**
 * The vertices of every component's own kernel, when the graph's kernel is empty because the graph
 * has several components (docs/WEB.md, feature 6); otherwise none: a connected graph's one component
 * has the graph's kernel.
 */
export function componentKernels(kernel) {
  if (!kernel || kernel.kernel.length > 0 || kernel.components.length < 2) {
    return [];
  }
  return kernel.components.flatMap((component) => component.kernel);
}
