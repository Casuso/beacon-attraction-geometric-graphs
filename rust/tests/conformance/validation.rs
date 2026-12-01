//! `conformance/validation/`: a valid graph and one operation on it (MODEL.md §2, M2). The runner
//! applies the operation and checks whether it is accepted, which violations it reports, and that
//! a rejected or unchanging operation leaves the graph as it was.

use std::collections::BTreeSet;

use beacon_attraction::{
    AttractionGraph, Decimal, DirectedGraph, GraphError, UndirectedGraph, Violation,
};
use libtest_mimic::{Failed, Trial};
use serde_json::Value;

use crate::graphs::{self, MutableGraph, pair, strings};
use crate::json;

const FILE: &str = "validation/validity.json";

pub fn trials() -> Vec<Trial> {
    json::cases(FILE)
        .into_iter()
        .map(|case| {
            Trial::test(format!("{FILE}/{}", json::name(&case)), move || {
                check(&case)
            })
        })
        .collect()
}

fn check(case: &Value) -> Result<(), Failed> {
    let mut graph = graphs::build(&case["graph"]);
    let before = snapshot(&graph);
    let expected = &case["expected"];

    let (violations, changed) = match apply(&mut graph, &case["operation"]) {
        Ok(changed) => (Vec::new(), changed),
        Err(GraphError::Violations(violations)) => (violations, None),
        Err(error) => return Err(format!("unexpected error: {error}").into()),
    };

    let accepted = expected["accepted"].as_bool().unwrap();
    if violations.is_empty() != accepted {
        return Err(format!(
            "accepted: {}, expected {accepted}; violations: {violations:?}",
            violations.is_empty()
        )
        .into());
    }
    let reported: Vec<String> = violations.iter().map(canonical).collect();
    let unique: BTreeSet<String> = reported.iter().cloned().collect();
    if unique.len() != reported.len() {
        return Err(format!("a violation reported twice: {reported:?}").into());
    }
    let wanted: BTreeSet<String> = expected["violations"]
        .as_array()
        .unwrap()
        .iter()
        .map(expected_canonical)
        .collect();
    if unique != wanted {
        return Err(format!("violations {unique:?}, expected {wanted:?}").into());
    }
    if let Some(wanted_change) = expected.get("changed")
        && changed != wanted_change.as_bool()
    {
        return Err(format!("changed: {changed:?}, expected {wanted_change}").into());
    }
    if (!violations.is_empty() || changed == Some(false)) && snapshot(&graph) != before {
        return Err("the operation changed the graph".into());
    }
    if let Some(after) = expected.get("graph")
        && snapshot(&graph) != snapshot(&graphs::build(after))
    {
        return Err("the graph after the operation is not the expected one".into());
    }
    Ok(())
}

/// Applies the operation; for a link operation, returns whether the graph changed.
fn apply(graph: &mut MutableGraph, operation: &Value) -> Result<Option<bool>, GraphError> {
    let (kind, argument) = operation
        .as_object()
        .unwrap()
        .iter()
        .next()
        .expect("one operation");
    match (kind.as_str(), graph) {
        ("add_vertex", MutableGraph::Undirected(g)) => {
            g.add_vertex(strings(argument)).map(|_| None)
        }
        ("add_vertex", MutableGraph::Directed(d)) => d.add_vertex(strings(argument)).map(|_| None),
        ("move_vertex", graph) => {
            let vertex = argument["vertex"].as_u64().unwrap() as u32;
            let to = strings(&argument["to"]);
            match graph {
                MutableGraph::Undirected(g) => g.move_vertex(vertex, to).map(|()| None),
                MutableGraph::Directed(d) => d.move_vertex(vertex, to).map(|()| None),
            }
        }
        ("add_edge", MutableGraph::Undirected(g)) => {
            let (u, v) = pair(argument);
            g.add_edge(u, v).map(Some)
        }
        ("remove_edge", MutableGraph::Undirected(g)) => {
            let (u, v) = pair(argument);
            Ok(Some(g.remove_edge(u, v)))
        }
        ("add_arc", MutableGraph::Directed(d)) => {
            let (u, v) = pair(argument);
            d.add_arc(u, v).map(Some)
        }
        ("remove_arc", MutableGraph::Directed(d)) => {
            let (u, v) = pair(argument);
            Ok(Some(d.remove_arc(u, v)))
        }
        ("remove_vertex", MutableGraph::Undirected(g)) => {
            g.remove_vertex(argument.as_u64().unwrap() as u32);
            Ok(None)
        }
        ("remove_vertex", MutableGraph::Directed(d)) => {
            d.remove_vertex(argument.as_u64().unwrap() as u32);
            Ok(None)
        }
        (kind, _) => panic!("unknown operation {kind} for this graph"),
    }
}

/// A violation as the suite writes it.
fn canonical(violation: &Violation) -> String {
    match violation {
        Violation::CoincidentVertices { first, second } => {
            format!(
                "coincident_vertices {} {}",
                first.min(second),
                first.max(second)
            )
        }
        Violation::VertexInsideSegment { vertex, segment } => {
            format!(
                "vertex_inside_segment {vertex} {} {}",
                segment.u(),
                segment.v()
            )
        }
        Violation::PrecisionExceeded { vertex } => format!("precision_exceeded {vertex}"),
        Violation::CoordinateOutOfRange { vertex } => format!("coordinate_out_of_range {vertex}"),
        Violation::SelfLoop { vertex } => format!("self_loop {vertex} {vertex}"),
    }
}

/// An expected violation of the suite, in the same form.
fn expected_canonical(violation: &Value) -> String {
    match violation["kind"].as_str().unwrap() {
        "coincident_vertices" => {
            let (first, second) = pair(&violation["vertices"]);
            format!("coincident_vertices {first} {second}")
        }
        "vertex_inside_segment" => {
            let (u, v) = pair(&violation["segment"]);
            format!("vertex_inside_segment {} {u} {v}", violation["vertex"])
        }
        "precision_exceeded" => format!("precision_exceeded {}", violation["vertex"]),
        "self_loop" => {
            let (u, v) = pair(&violation["edge"]);
            format!("self_loop {u} {v}")
        }
        kind => panic!("unknown violation kind {kind}"),
    }
}

/// Everything an operation can change: the positions and the links.
fn snapshot(graph: &MutableGraph) -> (Vec<Vec<Decimal>>, BTreeSet<(u32, u32)>) {
    match graph {
        MutableGraph::Undirected(g) => {
            let positions = (0..g.vertex_count()).map(|v| g.coordinates(v)).collect();
            (
                positions,
                g.edges().map(|edge| (edge.u(), edge.v())).collect(),
            )
        }
        MutableGraph::Directed(d) => {
            let positions = (0..d.vertex_count()).map(|v| d.coordinates(v)).collect();
            (positions, d.arcs().map(|arc| (arc.u(), arc.v())).collect())
        }
    }
}
