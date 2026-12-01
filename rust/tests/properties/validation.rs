//! Validation (`conformance/PROPERTIES.md`, "Validation"; MODEL.md §2, M2), on the "Operations"
//! recipe: random sequences of operations on small grids, where collinear triples and
//! coincidences are frequent.
//!
//! A plain model of the graph follows each operation, and a brute force decides which violations
//! the operation must report: those of the graph it would make, from the definition, with the
//! `|r|²|s|² = (r·s)²` form of collinearity (the library uses 2×2 minors). No violations means
//! the operation is accepted. Removing a vertex is never rejected; the operations after it are
//! checked against the graph it leaves, renumbered, which tests that the validator follows.

use std::collections::{BTreeSet, HashSet};

use beacon_attraction::{
    AttractionGraph, Decimal, DirectedGeometricGraph, DirectedGraph, GeometricGraph, GraphError,
    Segment, UndirectedGraph, Violation,
};
use proptest::prelude::*;

type Point = Vec<i128>;

/// One random operation. Vertex ids may name vertices that do not exist yet: such operations
/// are skipped.
#[derive(Clone, Debug)]
enum Operation {
    AddVertex(Point),
    /// A link `u–v`, and in a directed graph also `v→u` when `both_ways`.
    AddLink {
        u: u32,
        v: u32,
        both_ways: bool,
    },
    Move {
        vertex: u32,
        to: Point,
    },
    Remove {
        u: u32,
        v: u32,
    },
    RemoveVertex(u32),
}

/// `(dimension, decimals, spacing)`: round data at six decimals has spacing 10⁶.
const SETTINGS: [(usize, u8, i128); 6] = [
    (2, 0, 1),
    (3, 0, 1),
    (2, 0, 6),
    (3, 0, 6),
    (2, 6, 1_000_000),
    (3, 6, 1_000_000),
];

/// Mostly on a grid of the given spacing, sometimes anywhere between, which makes the graph's
/// lattice finer (MODEL.md §2, "A coarser lattice").
fn coordinate(spacing: i128) -> impl Strategy<Value = i128> {
    prop_oneof![6 => (-3..=3_i128).prop_map(move |n| n * spacing), 1 => -3 * spacing..=3 * spacing]
}

fn operations(
    dimension: usize,
    spacing: i128,
    arcs: bool,
) -> impl Strategy<Value = Vec<Operation>> {
    let point = move || prop::collection::vec(coordinate(spacing), dimension);
    let most: u32 = if arcs { 3 } else { 9 };
    let add_vertex = point().prop_map(Operation::AddVertex);
    let add_link = (0..=most, 0..=most, any::<bool>())
        .prop_map(|(u, v, both_ways)| Operation::AddLink { u, v, both_ways });
    let move_vertex = (0..=9_u32, point()).prop_map(|(vertex, to)| Operation::Move { vertex, to });
    let remove = (0..=most, 0..=most).prop_map(|(u, v)| Operation::Remove { u, v });
    let removals = if arcs { 4 } else { 1 };
    let remove_vertex = (0..=9_u32).prop_map(Operation::RemoveVertex);
    let operation = prop_oneof![
        4 => add_vertex,
        5 => add_link,
        2 => move_vertex,
        removals => remove,
        1 => remove_vertex,
    ];
    prop::collection::vec(operation, 1..=30)
}

/// A setting and a sequence of operations for it.
fn runs(arcs: bool) -> impl Strategy<Value = ((usize, u8, i128), Vec<Operation>)> {
    prop::sample::select(SETTINGS.to_vec())
        .prop_flat_map(move |setting| (Just(setting), operations(setting.0, setting.2, arcs)))
}

/// A plain model of the graph: its scaled positions and its links.
#[derive(Default)]
struct Model {
    points: Vec<Point>,
    links: BTreeSet<(u32, u32)>,
    directed: bool,
}

impl Model {
    fn segments(&self) -> BTreeSet<Segment> {
        self.links
            .iter()
            .map(|&(u, v)| Segment::new(u, v))
            .collect()
    }

    fn link(&self, u: u32, v: u32) -> (u32, u32) {
        if self.directed {
            return (u, v);
        }
        (u.min(v), u.max(v))
    }

    fn has(&self, vertex: u32) -> bool {
        (vertex as usize) < self.points.len()
    }
}

/// MODEL.md M2, from the definition: collinear and strictly between.
fn inside(w: &[i128], u: &[i128], v: &[i128]) -> bool {
    let uv: Vec<i128> = v.iter().zip(u).map(|(b, a)| b - a).collect();
    let uw: Vec<i128> = w.iter().zip(u).map(|(c, a)| c - a).collect();
    let dot = |a: &[i128], b: &[i128]| a.iter().zip(b).map(|(x, y)| x * y).sum::<i128>();
    let collinear = dot(&uv, &uv) * dot(&uw, &uw) == dot(&uv, &uw).pow(2);
    collinear && 0 < dot(&uv, &uw) && dot(&uv, &uw) < dot(&uv, &uv)
}

/// What a vertex at `position` would violate: coincidences, and the segments it is not an
/// endpoint of.
fn vertex_violations(model: &Model, vertex: u32, position: &[i128]) -> HashSet<Violation> {
    let mut violations = HashSet::new();
    for (other, point) in model.points.iter().enumerate() {
        let other = other as u32;
        if other != vertex && point == position {
            violations.insert(Violation::CoincidentVertices {
                first: other.min(vertex),
                second: other.max(vertex),
            });
        }
    }
    for segment in model.segments() {
        let (u, v) = (segment.u(), segment.v());
        if vertex != u
            && vertex != v
            && inside(
                position,
                &model.points[u as usize],
                &model.points[v as usize],
            )
        {
            violations.insert(Violation::VertexInsideSegment { vertex, segment });
        }
    }
    violations
}

/// What the segment from `pu` to `pv` would violate: the vertices inside it.
fn segment_violations(
    model: &Model,
    segment: Segment,
    pu: &[i128],
    pv: &[i128],
) -> HashSet<Violation> {
    let mut violations = HashSet::new();
    for (w, point) in model.points.iter().enumerate() {
        let w = w as u32;
        if w != segment.u() && w != segment.v() && inside(point, pu, pv) {
            violations.insert(Violation::VertexInsideSegment { vertex: w, segment });
        }
    }
    violations
}

fn link_violations(model: &Model, u: u32, v: u32) -> HashSet<Violation> {
    if u == v {
        return HashSet::from([Violation::SelfLoop { vertex: u }]);
    }
    if model.links.contains(&model.link(u, v)) || model.segments().contains(&Segment::new(u, v)) {
        return HashSet::new(); // an existing link, or an arc beside its opposite arc
    }
    segment_violations(
        model,
        Segment::new(u, v),
        &model.points[u as usize],
        &model.points[v as usize],
    )
}

fn move_violations(model: &Model, vertex: u32, position: &[i128]) -> HashSet<Violation> {
    let mut violations = vertex_violations(model, vertex, position);
    for segment in model.segments() {
        if segment.u() != vertex && segment.v() != vertex {
            continue;
        }
        // The segment in its new place, against every vertex but its endpoints: the moving
        // vertex's old position is not one of the vertices it can pass through.
        let other = if segment.u() == vertex {
            segment.v()
        } else {
            segment.u()
        };
        violations.extend(segment_violations(
            model,
            segment,
            position,
            &model.points[other as usize],
        ));
    }
    violations
}

/// The links once `removed` is gone (MODEL.md §2, "Removing a vertex"): its own go, and every id
/// above it takes the id one below its own.
fn without(links: &BTreeSet<(u32, u32)>, removed: u32) -> BTreeSet<(u32, u32)> {
    let shift = |v: u32| if v > removed { v - 1 } else { v };
    links
        .iter()
        .filter(|&&(u, v)| u != removed && v != removed)
        .map(|&(u, v)| (shift(u), shift(v)))
        .collect()
}

/// The input text of a scaled coordinate: its original value.
fn text(scaled: i128, decimals: u8) -> String {
    format!("{scaled}e-{decimals}")
}

/// A graph of either kind, as the run changes it.
enum Graph {
    Undirected(GeometricGraph),
    Directed(DirectedGeometricGraph),
}

impl Graph {
    fn add_vertex(&mut self, position: &[i128], decimals: u8) -> Result<u32, GraphError> {
        let coordinates = position.iter().map(|&x| text(x, decimals));
        match self {
            Graph::Undirected(g) => g.add_vertex(coordinates),
            Graph::Directed(d) => d.add_vertex(coordinates),
        }
    }

    fn move_vertex(
        &mut self,
        vertex: u32,
        position: &[i128],
        decimals: u8,
    ) -> Result<(), GraphError> {
        let coordinates = position.iter().map(|&x| text(x, decimals));
        match self {
            Graph::Undirected(g) => g.move_vertex(vertex, coordinates),
            Graph::Directed(d) => d.move_vertex(vertex, coordinates),
        }
    }

    fn add_link(&mut self, u: u32, v: u32) -> Result<bool, GraphError> {
        match self {
            Graph::Undirected(g) => g.add_edge(u, v),
            Graph::Directed(d) => d.add_arc(u, v),
        }
    }

    fn remove_link(&mut self, u: u32, v: u32) -> bool {
        match self {
            Graph::Undirected(g) => g.remove_edge(u, v),
            Graph::Directed(d) => d.remove_arc(u, v),
        }
    }

    fn remove_vertex(&mut self, vertex: u32) {
        match self {
            Graph::Undirected(g) => g.remove_vertex(vertex),
            Graph::Directed(d) => d.remove_vertex(vertex),
        }
    }

    /// Every vertex's coordinates, in order.
    fn positions(&self) -> Vec<Vec<Decimal>> {
        match self {
            Graph::Undirected(g) => (0..g.vertex_count()).map(|v| g.coordinates(v)).collect(),
            Graph::Directed(d) => (0..d.vertex_count()).map(|v| d.coordinates(v)).collect(),
        }
    }

    /// The graph's vertex count and links.
    fn links(&self) -> (u32, BTreeSet<(u32, u32)>) {
        match self {
            Graph::Undirected(g) => (
                g.vertex_count(),
                g.edges().map(|edge| (edge.u(), edge.v())).collect(),
            ),
            Graph::Directed(d) => (
                d.vertex_count(),
                d.arcs().map(|arc| (arc.u(), arc.v())).collect(),
            ),
        }
    }
}

/// The violations of `result`, which must be exactly `expected`, each once.
fn check_violations<T>(
    result: Result<T, GraphError>,
    expected: &HashSet<Violation>,
) -> Result<Option<T>, TestCaseError> {
    match result {
        Ok(value) => {
            prop_assert!(
                expected.is_empty(),
                "accepted, but should report {expected:?}"
            );
            Ok(Some(value))
        }
        Err(GraphError::Violations(violations)) => {
            let reported: HashSet<Violation> = violations.iter().copied().collect();
            prop_assert_eq!(
                reported.len(),
                violations.len(),
                "a violation reported twice: {:?}",
                violations
            );
            prop_assert_eq!(&reported, expected);
            Ok(None)
        }
        Err(error) => Err(TestCaseError::fail(format!("unexpected error: {error}"))),
    }
}

fn run(
    (dimension, decimals, _): (usize, u8, i128),
    operations: &[Operation],
    directed: bool,
) -> Result<(), TestCaseError> {
    let mut graph = if directed {
        Graph::Directed(DirectedGeometricGraph::new(dimension, decimals).unwrap())
    } else {
        Graph::Undirected(GeometricGraph::new(dimension, decimals).unwrap())
    };
    let mut model = Model {
        directed,
        ..Model::default()
    };

    for operation in operations {
        match operation {
            Operation::AddVertex(position) => {
                let expected = vertex_violations(&model, model.points.len() as u32, position);
                if check_violations(graph.add_vertex(position, decimals), &expected)?.is_some() {
                    model.points.push(position.clone());
                }
            }
            Operation::AddLink { u, v, both_ways } => {
                if !model.has(*u) || !model.has(*v) {
                    continue;
                }
                let expected = link_violations(&model, *u, *v);
                if let Some(changed) = check_violations(graph.add_link(*u, *v), &expected)? {
                    prop_assert_eq!(changed, !model.links.contains(&model.link(*u, *v)));
                    model.links.insert(model.link(*u, *v));
                    if *both_ways && directed {
                        // Its segment exists now, so the opposite arc is never rejected.
                        let changed = graph.add_link(*v, *u).unwrap();
                        prop_assert_eq!(changed, !model.links.contains(&(*v, *u)));
                        model.links.insert((*v, *u));
                    }
                }
            }
            Operation::Move { vertex, to } => {
                if !model.has(*vertex) {
                    continue;
                }
                let expected = move_violations(&model, *vertex, to);
                if check_violations(graph.move_vertex(*vertex, to, decimals), &expected)?.is_some()
                {
                    model.points[*vertex as usize] = to.clone();
                }
            }
            Operation::Remove { u, v } => {
                if !model.has(*u) || !model.has(*v) {
                    continue;
                }
                let removed = graph.remove_link(*u, *v);
                prop_assert_eq!(removed, model.links.remove(&model.link(*u, *v)));
            }
            Operation::RemoveVertex(vertex) => {
                if !model.has(*vertex) {
                    continue;
                }
                graph.remove_vertex(*vertex);
                model.points.remove(*vertex as usize);
                model.links = without(&model.links, *vertex);
            }
        }
        // Afterwards the graph has the positions and the links of the model, rejected or not.
        prop_assert_eq!(
            graph.links(),
            (model.points.len() as u32, model.links.clone())
        );
        let positions: Vec<Vec<Decimal>> = model
            .points
            .iter()
            .map(|point| {
                point
                    .iter()
                    .map(|&x| text(x, decimals).parse().unwrap())
                    .collect()
            })
            .collect();
        prop_assert_eq!(graph.positions(), positions);
    }
    Ok(())
}

proptest! {
    #[test]
    fn every_operation_reports_exactly_the_violations_of_the_graph_it_would_make((setting, operations) in runs(false)) {
        run(setting, &operations, false)?;
    }

    #[test]
    fn every_arc_operation_reports_exactly_the_violations_of_the_graph_it_would_make((setting, operations) in runs(true)) {
        run(setting, &operations, true)?;
    }
}
