// The view (docs/WEB.md, feature 8): an orthographic projection of the graph onto the screen,
// with zoom, pan and, in 3D, rotation. It computes in floating point to draw only: no decision
// depends on it. Coordinates the page sends to the library are snapped to the graph's decimals
// and written as exact decimal text (snapText).
//
// A point p is drawn at  origin + scale · (c₀, −c₁),  where c = R · (p − pivot): R's rows are the
// screen's right, the screen's up and the direction toward the viewer, in world coordinates, so
// c₂ is the point's depth (larger is nearer). In 2D, R is the identity and the depth is 0.

const IDENTITY = [[1, 0, 0], [0, 1, 0], [0, 0, 1]];

// The three axis views of 3D: front shows x and y, top x and z (seen from above), side z and y.
export const AXIS_VIEWS = {
  front: [[1, 0, 0], [0, 1, 0], [0, 0, 1]],
  top: [[1, 0, 0], [0, 0, -1], [0, 1, 0]],
  side: [[0, 0, -1], [0, 1, 0], [1, 0, 0]],
};

const MIN_SCALE = 0.02;
const MAX_SCALE = 20000;

export class View {
  constructor() {
    this.dimension = 2;
    this.width = 800;
    this.height = 600;
    this.scale = 40;           // pixels per unit of the graph
    this.origin = [400, 300];  // where the pivot is drawn
    this.pivot = [0, 0, 0];    // the world point the view turns about: the graph's center
    this.rotation = IDENTITY;
  }

  /** A new graph's dimension: 2D draws flat, 3D starts tilted, so that its depth shows. */
  setDimension(dimension) {
    this.dimension = dimension;
    this.rotation = dimension === 3 ? tilted() : IDENTITY;
  }

  setSize(width, height) {
    // Keep the drawing where it was relative to the canvas's center.
    this.origin = [this.origin[0] + (width - this.width) / 2, this.origin[1] + (height - this.height) / 2];
    this.width = width;
    this.height = height;
  }

  /** [x, y, depth] on the screen for a point of the graph (2 or 3 coordinates). */
  project(point) {
    const c = this.camera(point);
    return [this.origin[0] + this.scale * c[0], this.origin[1] - this.scale * c[1], c[2]];
  }

  /** The point's depth: larger is nearer the viewer. */
  depthOf(point) {
    return this.camera(point)[2];
  }

  /** The point of the graph drawn at (x, y), at `depth`: in 3D, on the plane that faces the screen at that depth. */
  unproject(x, y, depth = 0) {
    const c = [(x - this.origin[0]) / this.scale, -(y - this.origin[1]) / this.scale, depth];
    const R = this.rotation;
    const world = [0, 1, 2].map((i) => R[0][i] * c[0] + R[1][i] * c[1] + R[2][i] * c[2] + this.pivot[i]);
    return world.slice(0, this.dimension);
  }

  /** The screen's right and up, as unit directions of the graph. */
  screenAxes() {
    return [this.rotation[0].slice(0, this.dimension), this.rotation[1].slice(0, this.dimension)];
  }

  zoomAt(factor, x, y) {
    const scale = Math.min(MAX_SCALE, Math.max(MIN_SCALE, this.scale * factor));
    const applied = scale / this.scale;
    this.origin = [x - (x - this.origin[0]) * applied, y - (y - this.origin[1]) * applied];
    this.scale = scale;
  }

  zoom(factor) {
    this.zoomAt(factor, this.width / 2, this.height / 2);
  }

  panBy(dx, dy) {
    this.origin = [this.origin[0] + dx, this.origin[1] + dy];
  }

  /** Turns a 3D view: a horizontal drag turns it about the screen's vertical axis, a vertical drag about its horizontal axis. */
  rotateBy(dx, dy) {
    if (this.dimension !== 3) {
      return;
    }
    const turn = multiply(rotationX(dy * 0.008), rotationY(dx * 0.008));
    this.rotation = orthonormal(multiply(turn, this.rotation));
  }

  setAxisView(name) {
    this.rotation = AXIS_VIEWS[name].map((row) => row.slice());
  }

  /** Frames `points`: the pivot at their center, all of them on the screen, clear of the legend above and the controls below. */
  fit(points, margin = { top: 72, right: 48, bottom: 64, left: 48 }) {
    const center = [
      margin.left + (this.width - margin.left - margin.right) / 2,
      margin.top + (this.height - margin.top - margin.bottom) / 2,
    ];
    if (points.length === 0) {
      this.pivot = [0, 0, 0];
      this.scale = 40;
      this.origin = center;
      return;
    }
    const low = [Infinity, Infinity, Infinity];
    const high = [-Infinity, -Infinity, -Infinity];
    for (const point of points) {
      for (let i = 0; i < 3; i++) {
        low[i] = Math.min(low[i], point[i] ?? 0);
        high[i] = Math.max(high[i], point[i] ?? 0);
      }
    }
    this.pivot = low.map((value, i) => (value + high[i]) / 2);
    let spanX = 0;
    let spanY = 0;
    for (const point of points) {
      const c = this.camera(point);
      spanX = Math.max(spanX, Math.abs(c[0]));
      spanY = Math.max(spanY, Math.abs(c[1]));
    }
    const fitX = spanX > 0 ? (this.width - margin.left - margin.right) / 2 / spanX : Infinity;
    const fitY = spanY > 0 ? (this.height - margin.top - margin.bottom) / 2 / spanY : Infinity;
    const scale = Math.min(fitX, fitY);
    this.scale = Number.isFinite(scale) ? Math.min(MAX_SCALE, Math.max(MIN_SCALE, scale)) : 40;
    this.origin = center;
  }

  camera(point) {
    const q = [point[0] - this.pivot[0], point[1] - this.pivot[1], (point[2] ?? 0) - this.pivot[2]];
    return this.rotation.map((row) => row[0] * q[0] + row[1] * q[1] + row[2] * q[2]);
  }
}

/** A step of the grid for the view's scale: 1, 2 or 5 times a power of ten, at least `pixels` apart on the screen, and at least the graph's own step. */
export function gridStep(scale, decimals, pixels) {
  const smallest = 10 ** -decimals;
  let step = smallest;
  for (let power = -decimals; power < 30; power++) {
    for (const factor of [1, 2, 5]) {
      step = factor * 10 ** power;
      if (step >= smallest && step * scale >= pixels) {
        return step;
      }
    }
  }
  return step;
}

/** A coordinate snapped to the graph's step, as exact decimal text: 2.87 with 0 decimals is "3". */
export function snapText(value, decimals) {
  return decimalText(Math.round(value * 10 ** decimals), decimals);
}

/** The integer `scaled` divided by 10^decimals, as decimal text, without trailing zeros. */
export function decimalText(scaled, decimals) {
  const negative = scaled < 0;
  const digits = String(Math.abs(scaled));
  if (decimals === 0) {
    return negative ? `-${digits}` : digits;
  }
  const padded = digits.padStart(decimals + 1, '0');
  const whole = padded.slice(0, -decimals);
  const fraction = padded.slice(-decimals).replace(/0+$/, '');
  const text = fraction ? `${whole}.${fraction}` : whole;
  return negative && text !== '0' ? `-${text}` : text;
}

function tilted() {
  return orthonormal(multiply(rotationX(0.42), rotationY(-0.62)));
}

function rotationX(angle) {
  const [c, s] = [Math.cos(angle), Math.sin(angle)];
  return [[1, 0, 0], [0, c, -s], [0, s, c]];
}

function rotationY(angle) {
  const [c, s] = [Math.cos(angle), Math.sin(angle)];
  return [[c, 0, s], [0, 1, 0], [-s, 0, c]];
}

function multiply(a, b) {
  return a.map((row) => [0, 1, 2].map((j) => row[0] * b[0][j] + row[1] * b[1][j] + row[2] * b[2][j]));
}

/** The rows made orthonormal again (Gram–Schmidt), so that many small turns do not skew the view. */
function orthonormal(R) {
  const unit = (v) => {
    const length = Math.hypot(...v);
    return v.map((x) => x / length);
  };
  const dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
  const right = unit(R[0]);
  const upRaw = R[1].map((x, i) => x - dot(R[1], right) * right[i]);
  const up = unit(upRaw);
  const toward = [
    right[1] * up[2] - right[2] * up[1],
    right[2] * up[0] - right[0] * up[2],
    right[0] * up[1] - right[1] * up[0],
  ];
  return [right, up, toward];
}
