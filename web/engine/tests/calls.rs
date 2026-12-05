//! The engine's calls beyond the conformance suite: what the page relies on when a call fails,
//! and the calls the suite has no case for (the kind, the decimals, saving).

use beacon_attraction_web::Playground;
use serde_json::{Value, json};

fn parse(answer: &str) -> Value {
    serde_json::from_str(answer).unwrap()
}

/// The playground graph of the explainer (conformance case `playground`), whose kernel is {5, 8}.
fn playground() -> Playground {
    let graph = json!({
        "decimals": 0,
        "vertices": [["0", "0"], ["5", "1"], ["10", "0"], ["2", "5"], ["7", "4"], ["12", "5"],
                     ["4", "9"], ["10", "9"], ["0", "10"]],
        "edges": [[1, 2], [0, 3], [1, 4], [2, 5], [4, 5], [3, 4], [6, 7], [5, 7], [3, 8], [8, 6],
                  [2, 4], [6, 5]],
    });
    let mut playground = Playground::new();
    assert_eq!(parse(&playground.load(&graph.to_string()))["ok"], true);
    playground
}

#[test]
fn beacon_0_shows_the_three_ends() {
    let forest = parse(&playground().forest(0));

    assert_eq!(forest["ends"][0], json!({"kind": "beacon", "vertex": 0}));
    assert_eq!(
        forest["ends"][1],
        json!({"kind": "dead_vertex", "vertex": 1, "reason": "no_descent"})
    );
    assert_eq!(forest["ends"][2]["kind"], "dead_point");
    assert_eq!(forest["ends"][2]["segment"], json!([6, 8]));
    assert_eq!(forest["ends"][2]["point"], json!(["40/17", "160/17"]));
    let at = forest["ends"][2]["at"].as_array().unwrap();
    assert!((at[0].as_f64().unwrap() - 40.0 / 17.0).abs() < 1e-12);
    assert_eq!(forest["endOf"], json!([0, 1, 1, 0, 1, 1, 2, 2, 0]));
    assert_eq!(forest["next"], json!([-1, -1, 1, 0, 1, 4, -1, 6, 3]));
}

#[test]
fn an_unknown_vertex_is_a_failure_not_a_panic() {
    let mut playground = playground();

    for answer in [
        playground.forest(9),
        playground.move_vertex(9, r#"["1", "1"]"#),
        playground.remove_vertex(9),
        playground.add_link(0, 9),
        playground.remove_link(9, 0),
        playground.kernel_test(12),
    ] {
        let answer = parse(&answer);
        assert_eq!(answer["ok"], false);
        assert!(answer["message"].as_str().unwrap().contains("no vertex"));
    }
    assert_eq!(playground.vertex_count(), 9);
}

#[test]
fn a_rejected_change_says_why_and_changes_nothing() {
    let mut playground = playground();
    let before = playground.graph();

    let inside = parse(&playground.add_vertex(r#"["6", "2.5"]"#)); // decimals 0
    assert_eq!(inside["ok"], false);
    assert_eq!(
        inside["violations"],
        json!([{"kind": "precision_exceeded", "vertex": 9}])
    );
    let coincident = parse(&playground.move_vertex(0, r#"["5", "1"]"#));
    assert_eq!(
        coincident["violations"],
        json!([{"kind": "coincident_vertices", "vertices": [0, 1]}])
    );
    let bad_text = parse(&playground.add_vertex("[\"one\", \"2\"]"));
    assert_eq!(bad_text["ok"], false);
    assert_eq!(playground.graph(), before);
}

#[test]
fn a_graph_that_cannot_be_built_leaves_the_current_one() {
    let mut playground = playground();
    let before = playground.graph();

    for text in [
        "not json",
        r#"{"decimals": 0, "vertices": [["0", "0"], ["4", "0"], ["2", "0"]], "edges": [[0, 1]]}"#,
        r#"{"decimals": 0, "vertices": [["0", "0"]], "edges": [[0, 3]]}"#,
        r#"{"decimals": 0, "vertices": [["0", "0"]], "edges": [], "arcs": []}"#,
    ] {
        let answer = parse(&playground.load(text));
        assert_eq!(answer["ok"], false, "{text}");
        assert!(!answer["message"].as_str().unwrap().is_empty());
    }
    assert_eq!(playground.graph(), before);
}

#[test]
fn removing_a_vertex_renumbers_the_rest() {
    let mut playground = playground();

    assert_eq!(parse(&playground.remove_vertex(0))["ok"], true);

    let graph = parse(&playground.graph());
    assert_eq!(graph["vertices"][0], json!(["5", "1"]));
    assert_eq!(graph["links"][0], json!([0, 1])); // the edge {1, 2}
    assert_eq!(playground.vertex_count(), 8);
}

#[test]
fn the_kind_changes_both_ways_and_keeps_the_ids() {
    let mut playground = playground();

    assert_eq!(parse(&playground.set_directed(true))["ok"], true);
    let directed = parse(&playground.graph());
    assert_eq!(directed["directed"], true);
    assert_eq!(directed["links"].as_array().unwrap().len(), 24); // each edge's two arcs
    assert_eq!(parse(&playground.remove_link(1, 2))["changed"], true); // 2→1 stays

    assert_eq!(parse(&playground.set_directed(false))["ok"], true);
    let undirected = parse(&playground.graph());
    assert_eq!(undirected["directed"], false);
    assert_eq!(undirected["links"].as_array().unwrap().len(), 12);
}

#[test]
fn the_decimals_change_while_every_coordinate_fits() {
    let mut playground = playground();

    assert_eq!(parse(&playground.set_decimals(2))["ok"], true);
    assert_eq!(
        parse(&playground.add_vertex(r#"["6", "2.25"]"#))["ok"],
        true
    );
    let fewer = parse(&playground.set_decimals(1));
    assert_eq!(fewer["ok"], false);
    assert_eq!(
        fewer["violations"],
        json!([{"kind": "precision_exceeded", "vertex": 9}])
    );
    assert_eq!(parse(&playground.graph())["decimals"], 2);
}

#[test]
fn saving_gives_back_the_graph_it_loaded() {
    let original = playground();
    let mut copy = Playground::new();

    assert_eq!(parse(&copy.load(&original.to_json()))["ok"], true);
    assert_eq!(copy.graph(), original.graph());
    assert!(parse(&original.to_json()).get("edges").is_some());
}

#[test]
fn an_empty_graph_answers_every_query() {
    let mut playground = Playground::new();

    assert_eq!(parse(&playground.reset(3, 1, true))["ok"], true);
    let graph = parse(&playground.graph());
    assert_eq!(
        (graph["dimension"].clone(), graph["directed"].clone()),
        (json!(3), json!(true))
    );
    assert_eq!(parse(&playground.components())["count"], 0);
    assert_eq!(parse(&playground.kernel())["kernel"], json!([]));
    assert_eq!(parse(&playground.minimum_cover())["beacons"], json!([]));
    assert_eq!(parse(&playground.greedy_cover())["beacons"], json!([]));
}

#[test]
fn a_cover_says_which_beacon_covers_each_vertex() {
    let cover = parse(&playground().minimum_cover());

    assert_eq!(cover["beacons"], json!([5])); // the smallest kernel vertex
    assert_eq!(cover["optimal"], true);
    assert_eq!(cover["coveredBy"], json!([5, 5, 5, 5, 5, 5, 5, 5, 5]));
}

/// The READMEs' example (five vertices, minimum cover {1, 4}): vertices 1 and 4 are attracted by
/// both beacons, and each is drawn as itself, in 0 steps, not as the smaller beacon.
#[test]
fn a_cover_colors_each_vertex_by_the_beacon_it_reaches_in_the_fewest_steps() {
    let graph = json!({
        "decimals": 0,
        "vertices": [["2", "4"], ["8", "4"], ["5", "1"], ["7", "6"], ["7", "5"]],
        "edges": [[0, 1], [0, 3], [1, 3], [1, 4], [2, 4]],
    });
    let mut playground = Playground::new();
    assert_eq!(parse(&playground.load(&graph.to_string()))["ok"], true);

    let cover = parse(&playground.minimum_cover());

    assert_eq!(cover["beacons"], json!([1, 4]));
    assert_eq!(
        cover["attractedBy"],
        json!([
            [[1, 1]],
            [[1, 0], [4, 1]],
            [[4, 1]],
            [[1, 1]],
            [[1, 1], [4, 0]]
        ])
    );
    assert_eq!(cover["coveredBy"], json!([1, 1, 4, 1, 4]));
}

/// A cover by hand: the READMEs' graph with beacon 0 alone leaves 2 and 4 unattracted; adding
/// beacon 2 covers every vertex. Repeated ids count once, and unknown ones are refused.
#[test]
fn a_cover_by_hand_says_what_its_beacons_attract() {
    let graph = json!({
        "decimals": 0,
        "vertices": [["2", "4"], ["8", "4"], ["5", "1"], ["7", "6"], ["7", "5"]],
        "edges": [[0, 1], [0, 3], [1, 3], [1, 4], [2, 4]],
    });
    let mut playground = Playground::new();
    assert_eq!(parse(&playground.load(&graph.to_string()))["ok"], true);

    let alone = parse(&playground.cover_of("[0]"));
    assert_eq!(alone["ok"], true);
    assert_eq!(alone["beacons"], json!([0]));
    assert_eq!(alone["coveredBy"], json!([0, 0, null, 0, null]));
    assert!(alone.get("lowerBound").is_none());

    let both = parse(&playground.cover_of("[2, 0, 2]"));
    assert_eq!(both["beacons"], json!([0, 2]));
    assert_eq!(both["coveredBy"], json!([0, 0, 2, 0, 2]));

    assert_eq!(parse(&playground.cover_of("[9]"))["ok"], false);
    assert_eq!(parse(&playground.cover_of("not a list"))["ok"], false);
}
