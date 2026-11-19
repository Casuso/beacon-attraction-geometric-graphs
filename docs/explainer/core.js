// Exact attraction core for the explainer page (integer coordinates only).
// Implements Predicates 1-3 with no angles, no trig, no square roots.
// Notation as in MODEL.md: a direction is named by its two points, start first (uv = v - u).
(function (global) {
  const dot = (left, right) => left[0] * right[0] + left[1] * right[1];
  const sub = (left, right) => [left[0] - right[0], left[1] - right[1]];
  const cross = (left, right) => left[0] * right[1] - left[1] * right[0];

  function gcd(a, b) { a = Math.abs(a); b = Math.abs(b); while (b) { [a, b] = [b, a % b]; } return a || 1; }
  function frac(n, d) {
    if (d < 0) { n = -n; d = -d; }
    const divisor = gcd(n, d); n /= divisor; d /= divisor;
    return { n, d, val: n / d, str: d === 1 ? String(n) : `${n}/${d}` };
  }

  function buildAdj(n, edges) {
    const adj = Array.from({ length: n }, () => []);
    edges.forEach(([u, v], i) => { adj[u].push([v, i]); adj[v].push([u, i]); });
    return adj;
  }

  // Predicate 1 + 2 at vertex u: pick the strictly steepest descending neighbor.
  function steepestStep(P, adj, u, bi) {
    const ub = sub(P[bi], P[u]);
    let best = null, bNum = 0, bDen = 1, tie = false;
    const cands = [];
    for (const [v] of adj[u]) {
      const uv = sub(P[v], P[u]);
      const d = dot(uv, ub), uvLength2 = dot(uv, uv);
      cands.push({ v, uv, d, uvLength2 });
      if (d <= 0) continue;                       // Predicate 1: must descend
      const num = d * d, den = uvLength2;         // score = (uv.ub)^2 / |uv|^2
      if (best === null) { best = v; bNum = num; bDen = den; tie = false; continue; }
      const lhs = num * bDen, rhs = bNum * den;   // Predicate 2, cross-multiplied
      if (lhs > rhs) { best = v; bNum = num; bDen = den; tie = false; }
      else if (lhs === rhs) tie = true;
    }
    return { best, tie, cands };
  }

  // Predicate 3: projection parameter of point B onto segment from U to V.
  function projT(U, V, B) { const uv = sub(V, U); return frac(dot(sub(B, U), uv), dot(uv, uv)); }
  function lerp(U, V, t) { return [U[0] + t.val * (V[0] - U[0]), U[1] + t.val * (V[1] - U[1])]; }

  function vertexFate(P, adj, u, bi) {
    const path = [u]; let cur = u;
    for (;;) {
      if (cur === bi) return { kind: 'beacon', path };
      const s = steepestStep(P, adj, cur, bi);
      if (s.best === null || s.tie) return { kind: 'deadVertex', at: cur, reason: s.tie ? 'tie' : 'no descent', path };
      const v = s.best, t = projT(P[cur], P[v], P[bi]);
      if (t.n >= t.d) { path.push(v); cur = v; continue; }
      return { kind: 'deadPoint', edge: [cur, v], t, point: lerp(P[cur], P[v], t), path };
    }
  }

  function attracted(P, edges, bi) {
    const adj = buildAdj(P.length, edges);
    const vf = P.map((_, u) => vertexFate(P, adj, u, bi));
    return {
      vf,
      AV: vf.map((f, i) => f.kind === 'beacon' ? i : -1).filter(i => i >= 0),
    };
  }

  function vertexKernel(P, edges) {
    const kernel = [];
    for (let b = 0; b < P.length; b++) {
      if (attracted(P, edges, b).AV.length === P.length) kernel.push(b);
    }
    return kernel;
  }

  function collinearTriples(P) {
    const out = [];
    for (let i = 0; i < P.length; i++) for (let j = i + 1; j < P.length; j++) for (let k = j + 1; k < P.length; k++)
      if (cross(sub(P[j], P[i]), sub(P[k], P[i])) === 0) out.push([i, j, k]);
    return out;
  }

  const api = { dot, sub, cross, frac, buildAdj, steepestStep, projT, vertexFate, attracted, vertexKernel, collinearTriples };
  if (typeof module !== 'undefined' && module.exports) module.exports = api; else global.BA = api;
})(typeof window !== 'undefined' ? window : globalThis);
