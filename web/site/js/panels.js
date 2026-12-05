// The words around the drawing (docs/WEB.md, "The page"): the results panel's three tabs, the
// legend, the status line and each tool's hint. Each function writes HTML from the app's state;
// the app handles the clicks, by the data-action of what was clicked.

import { componentKernels, endColor, paletteColor } from './canvas.js';
import { count, describeEnd, endReason, escape, list, point, set } from './text.js';

/** The active tab's panel. */
export function renderPanel(element, state) {
  switch (state.tab) {
    case 'kernel':
      element.innerHTML = kernelPanel(state);
      break;
    case 'cover':
      element.innerHTML = coverPanel(state);
      break;
    default:
      element.innerHTML = attractionPanel(state);
  }
}

function attractionPanel(state) {
  const { graph, beacon, forest } = state;
  const n = graph.vertices.length;
  if (n === 0) {
    return block('<p class="lead">The graph is empty.</p><p class="muted">Add vertices with the Add vertex tool (A), or pick an example from the menu above.</p>');
  }
  if (beacon === null || !forest) {
    return block('<p class="lead">Choose a beacon.</p><p class="muted">Click a vertex with the Beacon tool (B), or double-click one. Every vertex\'s object then moves toward it, and the drawing shows where each one ends.</p>');
  }

  const members = forest.ends.map(() => []);
  forest.endOf.forEach((place, vertex) => members[place].push(vertex));
  const attracted = members[0];
  let html = block(`
    <h2>Beacon ${beacon} <span class="muted coordinates">${point(graph.vertices[beacon])}</span></h2>
    <p class="lead">Attracts <strong>${attracted.length} of ${n}</strong> ${n === 1 ? 'vertex' : 'vertices'}: ${list(attracted)}.</p>`);

  html += block(`<h3>Where each object ends</h3><ul class="ends">${forest.ends
    .map((end, place) => `
      <li class="end" data-end="${place}">
        ${swatch(endColor(place), end.kind)}
        <div class="end-text">
          <div class="end-name">${escape(capital(describeEnd(end)))} <span class="end-count">${members[place].length}</span></div>
          <div class="muted">${escape(endReason(end))}</div>
          <div class="end-members">${list(members[place], 16)}</div>
        </div>
      </li>`)
    .join('')}</ul>`);

  html += pathBlock(state, members);
  html += kernelNote(state, attracted);
  return html;
}

function pathBlock(state, members) {
  const { forest } = state;
  const vertex = state.hover ?? state.selected;
  if (vertex === null || vertex === undefined) {
    return block('<h3>A path</h3><p class="muted">Hover or select a vertex to follow its object to its end.</p>');
  }
  const path = [vertex];
  while (forest.next[path[path.length - 1]] >= 0) {
    path.push(forest.next[path[path.length - 1]]);
  }
  const end = forest.ends[forest.endOf[vertex]];
  let steps = path.join(' → ');
  let where;
  switch (end.kind) {
    case 'beacon':
      where = path.length === 1 ? 'It is the beacon.' : 'It reaches the beacon: the vertex is attracted.';
      break;
    case 'dead_vertex':
      where = `It stops at ${end.vertex}: ${end.reason === 'tie' ? 'two directions are equally steep there (R2)' : 'no direction descends from there (R3)'}.`;
      break;
    default:
      steps += ` → ✕ ${point(end.point)}`;
      where = `It slides into the segment {${end.segment.join(', ')}} and stops at ${point(end.point)}, the point nearest the beacon.`;
  }
  const others = members[forest.endOf[vertex]].length - 1;
  return block(`<h3>Path of ${vertex}</h3><p class="path">${steps}</p><p class="muted">${where}${others > 0 ? ` ${count(others, 'other vertex ends', 'other vertices end')} there too.` : ''}</p>`);
}

function kernelNote(state, attracted) {
  const { graph, beacon, components } = state;
  const n = graph.vertices.length;
  if (attracted.length === n) {
    return block(`<p class="verdict yes">In the kernel: ${beacon} attracts every vertex.</p>`);
  }
  const missed = graph.vertices.map((_, v) => v).filter((v) => !attracted.includes(v));
  if (components && components.count > 1) {
    const own = components.vertices[components.numberOf[beacon]];
    if (own.length === attracted.length) {
      return block(`<p class="verdict partly">Not in the kernel: the graph has ${components.count} components, and attraction never leaves one. But ${beacon} attracts all of its own: it is in its component's kernel.</p>`);
    }
  }
  return block(`<p class="verdict no">Not in the kernel: ${beacon} does not attract ${list(missed)}.</p>`);
}

function kernelPanel(state) {
  const { graph, kernel, components, kernelTest, selected, computing } = state;
  let html = block(`
    <p class="explain">The kernel: the vertices that, as beacons, attract every vertex. It costs up to V² steps, so it is computed when asked, and cleared when the graph changes.</p>
    <button class="primary" data-action="kernel"${computing ? ' disabled' : ''}>${kernel ? 'Compute again' : 'Compute the kernel'}</button>`);

  if (kernel) {
    if (kernel.kernel.length > 0) {
      html += block(`<h2>Kernel ${set(kernel.kernel)}</h2><p class="muted">${count(kernel.kernel.length, 'vertex attracts', 'vertices attract')} every vertex. A cover needs only one of them.</p>`);
    } else {
      const why = components && components.count > 1
        ? `The graph has ${components.count} components, and attraction never leaves one, so no vertex attracts every vertex. Each component's own kernel is below, and ringed with dashes in the drawing.`
        : 'Every vertex leaves some vertex unattracted: choose one as the beacon, and the Attraction tab shows which.';
      html += block(`<h2>The kernel is empty</h2><p class="muted">${why}</p>`);
    }
  }

  if (components && components.count > 0) {
    const kernels = kernel ? kernel.components : null;
    html += block(`<h3>${count(components.count, 'component', 'components')}${graph.directed ? ' <span class="muted">(weakly connected)</span>' : ''}</h3><ul class="components">${components.vertices
      .map((vertices, number) => `
        <li class="component" data-component="${number}">
          ${swatch(paletteColor(number), 'region')}
          <div class="end-text">
            <div class="end-name">Component ${number} <span class="end-count">${vertices.length}</span></div>
            <div class="end-members">${list(vertices, 16)}</div>
            ${kernels ? `<div class="muted">kernel ${set(kernels[number].kernel)}</div>` : ''}
          </div>
        </li>`)
      .join('')}</ul>`);
  }

  if (selected !== null && kernelTest && kernelTest.vertex === selected) {
    const one = kernelTest.inKernel ? 'in the kernel' : 'not in the kernel';
    const own = kernelTest.inComponentKernel ? 'in its component\'s kernel' : 'not in its component\'s kernel';
    html += block(`<h3>Vertex ${selected}</h3><p>${capital(one)}; ${own}.</p>`);
  } else if (graph.vertices.length > 0) {
    html += block('<h3>Test a vertex</h3><p class="muted">Select a vertex to test whether it attracts every vertex, and all of its component.</p>');
  }
  return html;
}

function coverPanel(state) {
  const { graph, cover, computing, minimumLimit } = state;
  const n = graph.vertices.length;
  const tooLarge = n > minimumLimit;
  let html = block(`
    <p class="explain">A cover: beacons that together attract every vertex. A minimum cover has the fewest; finding one is NP-hard, so it is offered up to ${minimumLimit} vertices. The greedy cover reaches any size. Both are cleared when the graph changes.</p>
    <div class="buttons">
      <button class="primary" data-action="minimum-cover"${tooLarge || computing ? ' disabled' : ''}>Minimum cover</button>
      <button data-action="greedy-cover"${computing ? ' disabled' : ''}>Greedy cover</button>
    </div>
    ${tooLarge ? `<p class="muted small">This graph has ${n} vertices: the minimum cover could take very long, and the page cannot stop it once it starts.</p>` : ''}
    <p class="muted small">Or pick the beacons yourself: with the Beacon tool (B), click vertices to add them; double-click a beacon to remove it, and empty space to start over.</p>`);

  if (cover) {
    const title = { minimum: 'Minimum cover', greedy: 'Greedy cover', hand: 'Cover by hand' }[cover.kind];
    const unattracted = cover.coveredBy.flatMap((beacon, vertex) => (beacon === null ? [vertex] : []));
    let bound;
    if (cover.kind !== 'hand') {
      const minimum = cover.optimal ? 'It is minimum: no cover has fewer beacons.' : `A minimum cover has at least ${cover.lowerBound}.`;
      bound = `${minimum} Click vertices with the Beacon tool to change it by hand.`;
    } else if (unattracted.length > 0) {
      bound = `Not a cover yet: ${count(unattracted.length, 'vertex is', 'vertices are')} not attracted: ${list(unattracted)}.`;
    } else {
      bound = 'It attracts every vertex: it is a cover.';
    }
    // Every vertex each beacon attracts, and how many of them another beacon attracts too.
    const place = new Map(cover.beacons.map((beacon, i) => [beacon, i]));
    const attracted = cover.beacons.map(() => 0);
    const shared = cover.beacons.map(() => 0);
    for (const beacons of cover.attractedBy) {
      for (const [beacon] of beacons) {
        attracted[place.get(beacon)]++;
        if (beacons.length > 1) {
          shared[place.get(beacon)]++;
        }
      }
    }
    html += block(`<h2>${title}: ${count(cover.beacons.length, 'beacon', 'beacons')}</h2><p class="lead">${set(cover.beacons, 24)}</p><p class="muted">${bound} Each vertex is colored by the beacon it reaches in the fewest steps.</p>
      <ul class="ends">${cover.beacons
        .map((beacon, i) => `<li class="end">${swatch(paletteColor(i), 'beacon')}<div class="end-text"><div class="end-name">Beacon ${beacon} <span class="end-count">${attracted[i]}</span></div><div class="muted">${shared[i] > 0 ? `${shared[i]} also attracted by another beacon` : 'attracted by it alone'}</div></div></li>`)
        .join('')}</ul>`);
    html += coverVertexBlock(state);
  }
  return html;
}

/** The hovered or selected vertex in a cover: every beacon that attracts it, and why it is drawn as one. */
function coverVertexBlock(state) {
  const { cover } = state;
  const vertex = state.hover ?? state.selected;
  if (vertex === null || vertex === undefined || vertex >= cover.attractedBy.length) {
    return block('<h3>A vertex</h3><p class="muted">Hover or select a vertex to see every beacon that attracts it.</p>');
  }
  const beacons = cover.attractedBy[vertex];
  if (beacons.length === 0) {
    return block(`<h3>Vertex ${vertex}</h3><p class="muted">No beacon attracts it yet.</p>`);
  }
  const drawn = cover.coveredBy[vertex];
  const steps = (n) => count(n, 'step', 'steps');
  const [, drawnSteps] = beacons.find(([beacon]) => beacon === drawn);
  const why = drawnSteps === 0 ? 'it is that beacon' : `it reaches it in ${steps(drawnSteps)}`;
  const others = beacons.filter(([beacon]) => beacon !== drawn).map(([beacon, n]) => `beacon ${beacon} in ${steps(n)}`);
  return block(`<h3>Vertex ${vertex}</h3><p>Attracted by ${beacons.length === 1 ? 'beacon' : 'beacons'} ${list(beacons.map(([beacon]) => beacon))}.</p><p class="muted">Drawn as beacon ${drawn}: ${why}${others.length > 0 ? `; ${others.join(', ')}` : ''}.</p>`);
}

/** The legend in the canvas's corner: what the drawing's marks mean in the active tab. */
export function renderLegend(element, state) {
  const { tab, forest, kernel, cover } = state;
  let items = [];
  if (tab === 'attraction' && forest) {
    items = [
      [mark('circle', 'var(--beacon)'), 'attracted'],
      [mark('square', endColor(1)), 'dead vertex'],
      [mark('cross', endColor(2)), 'dead point'],
      [mark('arrow', 'var(--ink-soft)'), 'steepest step'],
      [mark('ring', 'var(--beacon)'), 'beacon'],
    ];
  } else if (tab === 'kernel') {
    items = [[mark('region', paletteColor(0)), 'component']];
    if (kernel && kernel.kernel.length > 0) {
      items.unshift([mark('kernel', 'var(--kernel)'), 'kernel vertex']);
    } else if (componentKernels(kernel).length > 0) {
      items.unshift([mark('component-kernel', 'var(--kernel)'), 'component kernel']);
    }
  } else if (tab === 'cover' && cover) {
    items = [[mark('ring', paletteColor(0)), 'beacon'], [mark('circle', paletteColor(0)), 'attracted by it']];
    if (cover.coveredBy.includes(null)) {
      items.push([mark('circle', 'var(--vertex)'), 'not attracted']);
    }
  }
  element.hidden = items.length === 0;
  element.innerHTML = items.map(([icon, label]) => `<span class="legend-item">${icon}${label}</span>`).join('');
}

/** The status line: the selected vertex's coordinates, which can be typed; the pointer; the last message. */
export function renderStatus(element, state) {
  const { graph, selected, message } = state;
  let left = '<span class="muted">No vertex selected</span>';
  if (selected !== null && selected < graph.vertices.length) {
    const axes = ['x', 'y', 'z'];
    left = `<span class="status-vertex">Vertex ${selected}</span>${graph.vertices[selected]
      .map((value, axis) => `<label class="coordinate">${axes[axis]} <input data-axis="${axis}" value="${escape(value)}" spellcheck="false" aria-label="${axes[axis]} of vertex ${selected}"></label>`)
      .join('')}`;
  }
  element.querySelector('.status-left').innerHTML = left;
  element.querySelector('.status-pointer').textContent = state.pointerText ?? '';
  const messageElement = element.querySelector('.status-message');
  messageElement.textContent = message ? message.text : '';
  messageElement.className = `status-message${message ? ` ${message.kind}` : ''}`;
}

/** What the active tool does, for the hint in the canvas: one line, the most important part first. */
export function toolHint(tool, dimension, tab) {
  switch (tool) {
    case 'add':
      return dimension === 3
        ? 'Click to add a vertex on the plane facing you, through the selected vertex'
        : 'Click to add a vertex on the grid';
    case 'link':
      return 'Drag from one vertex to another to link them';
    case 'delete':
      return 'Click a vertex or a link to remove it';
    case 'beacon':
      return tab === 'cover'
        ? 'Click vertices to add them to the cover · Double-click a beacon to remove it, empty space to clear'
        : 'Click a vertex to make it the beacon · Double-click empty space for none';
    default:
      // In 3D the axis views leave less room: turning comes first, and clearing the beacon goes.
      return dimension === 3
        ? 'Drag a vertex to move it, empty space to turn (Shift: pan) · Double-click a vertex for the beacon'
        : 'Drag a vertex to move it, empty space to pan · Double-click a vertex for the beacon, empty space for none';
  }
}

function block(html) {
  return `<section class="block">${html}</section>`;
}

function capital(text) {
  return text.charAt(0).toUpperCase() + text.slice(1);
}

function swatch(color, kind) {
  const shape = kind === 'dead_vertex' ? 'square' : kind === 'dead_point' ? 'cross' : kind === 'region' ? 'region' : 'circle';
  return `<span class="swatch">${mark(shape, color)}</span>`;
}

/** A small mark, as the drawing draws it. */
function mark(shape, color) {
  const svg = (body) => `<svg class="mark" viewBox="0 0 16 16" aria-hidden="true">${body}</svg>`;
  switch (shape) {
    case 'square':
      return svg(`<rect x="3" y="3" width="10" height="10" style="fill:${color}"/>`);
    case 'cross':
      return svg(`<path d="M3 3L13 13M3 13L13 3" style="stroke:${color};stroke-width:2.4;stroke-linecap:round"/>`);
    case 'arrow':
      return svg(`<path d="M2 8H11" style="stroke:${color};stroke-width:2"/><path d="M14 8L9 4.5V11.5Z" style="fill:${color}"/>`);
    case 'ring':
      return svg(`<circle cx="8" cy="8" r="3.5" style="fill:${color}"/><circle cx="8" cy="8" r="6.5" style="fill:none;stroke:${color};stroke-width:1.5"/>`);
    case 'kernel':
      return svg(`<circle cx="8" cy="8" r="4" style="fill:${color}"/><circle cx="8" cy="8" r="6.8" style="fill:none;stroke:${color};stroke-width:1.2"/>`);
    case 'component-kernel':
      return svg(`<circle cx="8" cy="8" r="4" style="fill:${color}"/><circle cx="8" cy="8" r="6.8" style="fill:none;stroke:${color};stroke-width:1.2;stroke-dasharray:2 1.6"/>`);
    case 'region':
      return svg(`<rect x="1.5" y="3" width="13" height="10" rx="5" style="fill:${color};fill-opacity:0.18;stroke:${color};stroke-opacity:0.5"/>`);
    default:
      return svg(`<circle cx="8" cy="8" r="5" style="fill:${color}"/>`);
  }
}
