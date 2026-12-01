// The page's words (docs/WEB.md, feature 1): ends, violations, lists of vertices. Notation as in
// MODEL.md: a segment or an edge {u, v}, an arc u→v, a point (x, y).

/** An end of the attraction forest, in words. */
export function describeEnd(end) {
  switch (end.kind) {
    case 'beacon':
      return `beacon ${end.vertex}`;
    case 'dead_vertex':
      return `dead vertex ${end.vertex}`;
    default:
      return `dead point on {${end.segment.join(', ')}}`;
  }
}

/** Why an object stopped, for a dead vertex or a dead point. */
export function endReason(end) {
  switch (end.kind) {
    case 'beacon':
      return 'reaches the beacon';
    case 'dead_vertex':
      return end.reason === 'tie' ? 'two directions equally steep (R2)' : 'no direction descends (R3)';
    default:
      return `stops inside the segment, at ${point(end.point)}`;
  }
}

/** A point, its coordinates as given: exact fractions or decimal text. */
export function point(coordinates) {
  return `(${coordinates.join(', ')})`;
}

/** What a violation would do, in words. */
export function describeViolation(violation, decimals) {
  switch (violation.kind) {
    case 'coincident_vertices':
      return `vertices ${violation.vertices[0]} and ${violation.vertices[1]} would be at the same position`;
    case 'vertex_inside_segment':
      return `vertex ${violation.vertex} would lie inside the segment {${violation.segment.join(', ')}}`;
    case 'precision_exceeded':
      return `vertex ${violation.vertex} has more decimals than the graph's ${decimals}`;
    case 'coordinate_out_of_range':
      return `vertex ${violation.vertex} is too far out`;
    case 'self_loop':
      return `a link cannot join vertex ${violation.vertex} to itself`;
    default:
      return violation.kind;
  }
}

/** A failed answer in words: its violations, or the library's message. */
export function describeFailure(answer, decimals) {
  if (answer.violations && answer.violations.length > 0) {
    return `${capitalize(answer.violations.map((v) => describeViolation(v, decimals)).join('; '))}.`;
  }
  return answer.message;
}

/** Vertex ids, ascending, shortened when long: "0, 3, 8" or "0, 1, 2, … and 40 more". */
export function list(ids, most = 12) {
  if (ids.length === 0) {
    return 'none';
  }
  if (ids.length <= most) {
    return ids.join(', ');
  }
  return `${ids.slice(0, most).join(', ')}, … and ${ids.length - most} more`;
}

/** A set of vertex ids: "{5, 8}", or "∅" when empty. */
export function set(ids, most = 12) {
  return ids.length === 0 ? '∅' : `{${list(ids, most)}}`;
}

/** "1 vertex", "3 vertices". */
export function count(n, one, many) {
  return `${n} ${n === 1 ? one : many}`;
}

export function capitalize(text) {
  return text.charAt(0).toUpperCase() + text.slice(1);
}

/** Text made safe inside HTML. */
export function escape(text) {
  return String(text).replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c]);
}
