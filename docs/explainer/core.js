// Exact attraction core for the explainer page (integer coordinates only).
// Implements Predicates 1-3 with no angles, no trig, no square roots.
(function (global) {
  const dot = (a, b) => a[0] * b[0] + a[1] * b[1];
  const sub = (a, b) => [a[0] - b[0], a[1] - b[1]];
  const cross = (a, b) => a[0] * b[1] - a[1] * b[0];

  function gcd(a, b) { a = Math.abs(a); b = Math.abs(b); while (b) { [a, b] = [b, a % b]; } return a || 1; }
  function frac(n, d) {
    if (d < 0) { n = -n; d = -d; }
    const g = gcd(n, d); n /= g; d /= g;
    return { n, d, val: n / d, str: d === 1 ? String(n) : `${n}/${d}` };
  }

  function buildAdj(n, edges) {
    const adj = Array.from({ length: n }, () => []);
    edges.forEach(([a, b], i) => { adj[a].push([b, i]); adj[b].push([a, i]); });
    return adj;
  }

  // Predicate 1 + 2 at vertex u: pick the strictly steepest descending neighbor.
  function greedyStep(P, adj, u, bi) {
    const g = sub(P[bi], P[u]);
    let best = null, bNum = 0, bDen = 1, tie = false;
    const cands = [];
    for (const [v] of adj[u]) {
      const r = sub(P[v], P[u]);
      const d = dot(r, g), rr = dot(r, r);
      cands.push({ v, r, d, rr });
      if (d <= 0) continue;                       // Predicate 1: must descend
      const num = d * d, den = rr;                // score = (r.g)^2 / |r|^2
      if (best === null) { best = v; bNum = num; bDen = den; tie = false; continue; }
      const lhs = num * bDen, rhs = bNum * den;   // Predicate 2, cross-multiplied
      if (lhs > rhs) { best = v; bNum = num; bDen = den; tie = false; }
      else if (lhs === rhs) tie = true;
    }
    return { best, tie, cands };
  }

  // Predicate 3: projection parameter of point B onto segment from U to V.
  function projT(U, V, B) { const r = sub(V, U); return frac(dot(sub(B, U), r), dot(r, r)); }
  function lerp(U, V, t) { return [U[0] + t.val * (V[0] - U[0]), U[1] + t.val * (V[1] - U[1])]; }

  function vertexFate(P, adj, u, bi) {
    const path = [u]; let cur = u;
    for (;;) {
      if (cur === bi) return { kind: 'beacon', path };
      const s = greedyStep(P, adj, cur, bi);
      if (s.best === null || s.tie) return { kind: 'deadVertex', at: cur, reason: s.tie ? 'tie' : 'no descent', path };
      const v = s.best, t = projT(P[cur], P[v], P[bi]);
      if (t.n >= t.d) { path.push(v); cur = v; continue; }
      return { kind: 'deadPoint', edge: [cur, v], t, point: lerp(P[cur], P[v], t), path };
    }
  }

  function edgeFate(P, adj, e, bi) {
    const [u, v] = e, t = projT(P[u], P[v], P[bi]);
    if (t.n <= 0) return { via: u, t, ...vertexFate(P, adj, u, bi) };
    if (t.n >= t.d) return { via: v, t, ...vertexFate(P, adj, v, bi) };
    return { via: null, t, kind: 'deadPoint', edge: [u, v], point: lerp(P[u], P[v], t), path: [] };
  }

  function attracted(P, edges, bi) {
    const adj = buildAdj(P.length, edges);
    const vf = P.map((_, u) => vertexFate(P, adj, u, bi));
    const ef = edges.map(e => edgeFate(P, adj, e, bi));
    return {
      vf, ef,
      AV: vf.map((f, i) => f.kind === 'beacon' ? i : -1).filter(i => i >= 0),
      AE: ef.map((f, i) => f.kind === 'beacon' ? i : -1).filter(i => i >= 0),
    };
  }

  function kernels(P, edges) {
    const KV = [], K = [];
    for (let b = 0; b < P.length; b++) {
      const a = attracted(P, edges, b);
      if (a.AV.length === P.length) { KV.push(b); if (a.AE.length === edges.length) K.push(b); }
    }
    return { KV, K };
  }

  function collinearTriples(P) {
    const out = [];
    for (let i = 0; i < P.length; i++) for (let j = i + 1; j < P.length; j++) for (let k = j + 1; k < P.length; k++)
      if (cross(sub(P[j], P[i]), sub(P[k], P[i])) === 0) out.push([i, j, k]);
    return out;
  }

  const api = { dot, sub, cross, frac, buildAdj, greedyStep, projT, vertexFate, edgeFate, attracted, kernels, collinearTriples };
  if (typeof module !== 'undefined' && module.exports) module.exports = api; else global.BA = api;
})(typeof window !== 'undefined' ? window : globalThis);
