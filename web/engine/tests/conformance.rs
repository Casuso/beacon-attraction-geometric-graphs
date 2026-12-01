//! The conformance suite through the engine's own calls and JSON (docs/WEB.md, "Tests"): the
//! library passes the suite already, so these check what the page reads, the shapes of the
//! engine's answers, against the suite's expected values.

use std::collections::BTreeSet;
use std::fs;
use std::path::Path;

use beacon_attraction_web::Playground;
use serde_json::{Value, json};

/// Every case of a conformance file.
fn cases(file: &str) -> Vec<Value> {
    let path = Path::new(env!("CARGO_MANIFEST_DIR"))
        .join("../../conformance")
        .join(file);
    let text = fs::read_to_string(&path).unwrap_or_else(|error| panic!("{path:?}: {error}"));
    let suite: Value = serde_json::from_str(&text).unwrap();
    suite["cases"].as_array().unwrap().clone()
}

/// An answer's JSON.
fn parse(answer: &str) -> Value {
    serde_json::from_str(answer).unwrap()
}

/// An answer that must be a success.
fn ok(answer: &str, context: &str) -> Value {
    let answer = parse(answer);
    assert_eq!(answer["ok"], true, "{context}: {answer}");
    answer
}

/// A playground holding `graph`, which must load.
fn loaded(graph: &Value, context: &str) -> Playground {
    let mut playground = Playground::new();
    ok(&playground.load(&graph.to_string()), context);
    playground
}

fn ids(value: &Value) -> Vec<u32> {
    value
        .as_array()
        .unwrap()
        .iter()
        .map(|id| id.as_u64().unwrap() as u32)
        .collect()
}

/// An end as the suite writes it: the engine's, without the dead point's `"at"`, which is for
/// drawing only.
fn suite_end(end: &Value) -> Value {
    let mut end = end.clone();
    end.as_object_mut().unwrap().remove("at");
    end
}

/// The path of `vertex`, read from the forest's next vertices and ends.
fn path(forest: &Value, vertex: usize) -> Value {
    let mut vertices = vec![vertex];
    while let Some(next) = forest["next"][*vertices.last().unwrap()].as_i64() {
        if next < 0 {
            break;
        }
        vertices.push(next as usize);
    }
    let place = forest["endOf"][vertex].as_u64().unwrap() as usize;
    json!({"vertices": vertices, "end": suite_end(&forest["ends"][place])})
}

/// The forest's trees, as the suite writes them: each end, in order, with its vertices,
/// ascending, and their next vertices.
fn trees(forest: &Value) -> Value {
    let ends = forest["ends"].as_array().unwrap();
    let end_of = ids(&forest["endOf"]);
    let trees: Vec<Value> = ends
        .iter()
        .enumerate()
        .map(|(place, end)| {
            let vertices: Vec<Value> = (0..end_of.len())
                .filter(|&v| end_of[v] as usize == place)
                .map(|v| json!([v, forest["next"][v]]))
                .collect();
            json!({"end": suite_end(end), "vertices": vertices})
        })
        .collect();
    json!(trees)
}

#[test]
fn attraction_matches_the_suite() {
    for case in cases("attraction/attraction.json") {
        let name = case["name"].as_str().unwrap();
        let playground = loaded(&case["graph"], name);
        for query in case["queries"].as_array().unwrap() {
            let beacon = query["beacon"].as_u64().unwrap() as u32;
            let context = format!("{name}, beacon {beacon}");
            let forest = ok(&playground.forest(beacon), &context);
            let expected = &query["expected"];
            if let Some(paths) = expected.get("paths") {
                for (vertex, wanted) in paths.as_array().unwrap().iter().enumerate() {
                    assert_eq!(path(&forest, vertex), *wanted, "{context}, vertex {vertex}");
                }
            }
            if let Some(trees_wanted) = expected.get("trees") {
                assert_eq!(trees(&forest), *trees_wanted, "{context}");
            }
            if let Some(attracted) = expected.get("attracted_vertices") {
                let found: BTreeSet<u32> = (0..playground.vertex_count())
                    .filter(|&v| forest["endOf"][v as usize] == 0)
                    .collect();
                let wanted: BTreeSet<u32> = ids(attracted).into_iter().collect();
                assert_eq!(found, wanted, "{context}");
            }
        }
    }
}

#[test]
fn kernels_match_the_suite() {
    for case in cases("kernels/kernels.json") {
        let name = case["name"].as_str().unwrap();
        let playground = loaded(&case["graph"], name);
        let answer = ok(&playground.kernel(), name);
        let expected = &case["expected"];
        if let Some(kernel) = expected.get("vertex_kernel") {
            assert_eq!(answer["kernel"], *kernel, "{name}");
            for v in 0..playground.vertex_count() {
                let test = ok(&playground.kernel_test(v), name);
                assert_eq!(
                    test["inKernel"],
                    ids(kernel).contains(&v),
                    "{name}, vertex {v}"
                );
            }
        }
        if let Some(entries) = expected.get("component_kernels") {
            let wanted: BTreeSet<String> = entries
                .as_array()
                .unwrap()
                .iter()
                .map(|entry| format!("{} {}", entry["component"], entry["kernel"]))
                .collect();
            let found: BTreeSet<String> = answer["components"]
                .as_array()
                .unwrap()
                .iter()
                .map(|entry| format!("{} {}", entry["vertices"], entry["kernel"]))
                .collect();
            assert_eq!(found, wanted, "{name}");
            for entry in entries.as_array().unwrap() {
                for v in ids(&entry["component"]) {
                    let test = ok(&playground.kernel_test(v), name);
                    let in_kernel = ids(&entry["kernel"]).contains(&v);
                    assert_eq!(test["inComponentKernel"], in_kernel, "{name}, vertex {v}");
                }
            }
        }
    }
}

#[test]
fn components_match_the_suite() {
    for case in cases("components/components.json") {
        let name = case["name"].as_str().unwrap();
        let playground = loaded(&case["graph"], name);
        let answer = ok(&playground.components(), name);
        let wanted = &case["expected"]["components"];
        assert_eq!(answer["vertices"], *wanted, "{name}");
        assert_eq!(answer["count"], wanted.as_array().unwrap().len(), "{name}");
        for (number, component) in wanted.as_array().unwrap().iter().enumerate() {
            for v in ids(component) {
                assert_eq!(answer["numberOf"][v as usize], number, "{name}, vertex {v}");
            }
        }
    }
}

/// Every vertex is covered, by a beacon of the cover.
fn assert_covers_every_vertex(cover: &Value, context: &str) {
    let beacons = ids(&cover["beacons"]);
    for (v, beacon) in cover["coveredBy"].as_array().unwrap().iter().enumerate() {
        let beacon = beacon.as_u64().map(|b| b as u32);
        assert!(
            beacon.is_some_and(|b| beacons.contains(&b)),
            "{context}: vertex {v} is not covered"
        );
    }
}

#[test]
fn minimum_covers_match_the_suite() {
    for case in cases("covers/covers.json") {
        let name = case["name"].as_str().unwrap();
        let playground = loaded(&case["graph"], name);
        let cover = ok(&playground.minimum_cover(), name);
        assert_eq!(
            cover["beacons"].as_array().unwrap().len(),
            case["expected"]["cover_size"],
            "{name}"
        );
        assert_eq!(cover["optimal"], true, "{name}");
        assert_covers_every_vertex(&cover, name);
    }
}

#[test]
fn greedy_covers_match_the_suite() {
    for case in cases("covers/greedy-covers.json") {
        let name = case["name"].as_str().unwrap();
        let playground = loaded(&case["graph"], name);
        let cover = ok(&playground.greedy_cover(), name);
        let expected = &case["expected"];
        assert_eq!(
            cover["beacons"].as_array().unwrap().len(),
            expected["cover_size"],
            "{name}"
        );
        assert_eq!(cover["lowerBound"], expected["lower_bound"], "{name}");
        assert_covers_every_vertex(&cover, name);
    }
}

/// A violation as text, the same for the suite's and the engine's: a self-loop by its link.
fn violation_text(violation: &Value) -> String {
    let kind = violation["kind"].as_str().unwrap();
    match kind {
        "coincident_vertices" => format!("{kind} {}", violation["vertices"]),
        "vertex_inside_segment" => {
            format!("{kind} {} {}", violation["vertex"], violation["segment"])
        }
        "self_loop" => format!("{kind} {}", violation["edge"][0]),
        _ => format!("{kind} {}", violation["vertex"]),
    }
}

#[test]
fn validation_matches_the_suite() {
    for case in cases("validation/validity.json") {
        let name = case["name"].as_str().unwrap();
        let mut playground = loaded(&case["graph"], name);
        let before = playground.graph();
        let (kind, argument) = case["operation"]
            .as_object()
            .unwrap()
            .iter()
            .next()
            .unwrap();
        let pair = |argument: &Value| {
            (
                argument[0].as_u64().unwrap() as u32,
                argument[1].as_u64().unwrap() as u32,
            )
        };
        let answer = parse(&match kind.as_str() {
            "add_vertex" => playground.add_vertex(&argument.to_string()),
            "move_vertex" => playground.move_vertex(
                argument["vertex"].as_u64().unwrap() as u32,
                &argument["to"].to_string(),
            ),
            "add_edge" | "add_arc" => {
                let (u, v) = pair(argument);
                playground.add_link(u, v)
            }
            "remove_edge" | "remove_arc" => {
                let (u, v) = pair(argument);
                playground.remove_link(u, v)
            }
            "remove_vertex" => playground.remove_vertex(argument.as_u64().unwrap() as u32),
            other => panic!("{name}: unknown operation {other}"),
        });

        let expected = &case["expected"];
        assert_eq!(answer["ok"], expected["accepted"], "{name}: {answer}");
        let reported: Vec<String> = answer["violations"]
            .as_array()
            .map_or(Vec::new(), |violations| {
                violations.iter().map(violation_text).collect()
            });
        let unique: BTreeSet<String> = reported.iter().cloned().collect();
        assert_eq!(
            unique.len(),
            reported.len(),
            "{name}: a violation reported twice"
        );
        let wanted: BTreeSet<String> = expected["violations"]
            .as_array()
            .unwrap()
            .iter()
            .map(violation_text)
            .collect();
        assert_eq!(unique, wanted, "{name}");
        if let Some(changed) = expected.get("changed") {
            assert_eq!(answer["changed"], *changed, "{name}");
        }
        if answer["ok"] == false || answer["changed"] == false {
            assert_eq!(
                playground.graph(),
                before,
                "{name}: a rejected operation changed the graph"
            );
        }
        if let Some(after) = expected.get("graph") {
            assert_eq!(playground.graph(), loaded(after, name).graph(), "{name}");
        }
    }
}
