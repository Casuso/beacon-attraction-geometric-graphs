//! `conformance/attraction/`: paths, attraction forests and attracted sets (MODEL.md §4–§6), on
//! every form of each graph. Every field of a query's expected value is optional; the runner
//! checks the fields present (`conformance/README.md`, "Attraction cases").

use std::collections::{BTreeSet, HashMap};

use beacon_attraction::{
    AttractionEnd, AttractionGraph, AttractionPath, AttractionTree, StuckReason,
};
use libtest_mimic::{Failed, Trial};
use serde_json::{Value, json};

use crate::graphs::{Form, build_in, ids};
use crate::json;

const FILE: &str = "attraction/attraction.json";

pub fn trials() -> Vec<Trial> {
    let mut trials = Vec::new();
    for case in json::cases(FILE) {
        for form in Form::ALL {
            let name = format!("{FILE}/{}/{}", json::name(&case), form.name());
            let case = case.clone();
            trials.push(Trial::test(name, move || check(&case, form)));
        }
    }
    trials
}

fn check(case: &Value, form: Form) -> Result<(), Failed> {
    let graph = build_in(&case["graph"], form);
    for query in case["queries"].as_array().unwrap() {
        let beacon = query["beacon"].as_u64().unwrap() as u32;
        let expected = &query["expected"];
        if let Some(attracted) = expected.get("attracted_vertices") {
            let found: BTreeSet<u32> = graph
                .attraction_beacon_tree(beacon)
                .vertices()
                .iter()
                .copied()
                .collect();
            let wanted: BTreeSet<u32> = ids(attracted).into_iter().collect();
            if found != wanted {
                return Err(
                    format!("beacon {beacon}: attracted {found:?}, expected {wanted:?}").into(),
                );
            }
        }
        if let Some(paths) = expected.get("paths") {
            let found: Vec<Value> = (0..graph.vertex_count())
                .map(|v| encode_path(&graph.attraction_path(beacon, v)))
                .collect();
            if &Value::Array(found.clone()) != paths {
                return Err(format!("beacon {beacon}: paths {found:?}, expected {paths}").into());
            }
        }
        if let Some(trees) = expected.get("trees") {
            let found: Vec<Value> = forest_trees(graph.as_ref(), beacon)?
                .iter()
                .map(encode_tree)
                .collect();
            if &Value::Array(found.clone()) != trees {
                return Err(format!("beacon {beacon}: trees {found:?}, expected {trees}").into());
            }
        }
    }
    Ok(())
}

/// The trees of the forest, in its order, each built from the forest and checked against the
/// tree query of its smallest vertex, and the first against the beacon tree.
fn forest_trees(graph: &dyn AttractionGraph, beacon: u32) -> Result<Vec<AttractionTree>, Failed> {
    let forest = graph.attraction_forest(beacon);
    let mut first_vertex: HashMap<&AttractionEnd, u32> = HashMap::new();
    for v in 0..graph.vertex_count() {
        first_vertex.entry(forest.end_of(v)).or_insert(v);
    }
    let mut trees = Vec::new();
    for end in forest.ends() {
        let tree = forest.build_tree(first_vertex[end]);
        if graph.attraction_tree(beacon, first_vertex[end]) != tree {
            return Err(format!(
                "the tree of vertex {} differs from the forest's",
                first_vertex[end]
            )
            .into());
        }
        trees.push(tree);
    }
    if trees[0] != graph.attraction_beacon_tree(beacon) {
        return Err("the beacon tree differs from the forest's first tree".into());
    }
    Ok(trees)
}

/// An end as the suite writes it.
fn encode_end(end: &AttractionEnd) -> Value {
    match end {
        AttractionEnd::Beacon { vertex } => json!({"kind": "beacon", "vertex": vertex}),
        AttractionEnd::DeadVertex { vertex, reason } => {
            let reason = match reason {
                StuckReason::Tie => "tie",
                StuckReason::NoDescent => "no_descent",
            };
            json!({"kind": "dead_vertex", "vertex": vertex, "reason": reason})
        }
        AttractionEnd::DeadPoint { segment, point } => {
            let point: Vec<String> = point.iter().map(ToString::to_string).collect();
            json!({"kind": "dead_point", "segment": [segment.u(), segment.v()], "point": point})
        }
    }
}

fn encode_path(path: &AttractionPath) -> Value {
    json!({"vertices": path.vertices(), "end": encode_end(path.end())})
}

fn encode_tree(tree: &AttractionTree) -> Value {
    let vertices: Vec<Value> = tree
        .iter()
        .map(|(vertex, next)| json!([vertex, next.map_or(-1, i64::from)]))
        .collect();
    json!({"end": encode_end(tree.end()), "vertices": vertices})
}
