//! Every answer a graph gives, as text, so that two graphs that must answer alike compare
//! exactly, dead points' coordinates included (equal ends compare a dead point by its segment).
//! Shared by the unit tests and the tests in `tests/`, so it uses only the public API.

use beacon_attraction::AttractionGraph;

/// For every beacon: the forest, the beacon tree, and every vertex's path and tree.
pub fn answers(graph: &dyn AttractionGraph) -> Vec<String> {
    let mut answers = Vec::new();
    for beacon in 0..graph.vertex_count() {
        answers.push(format!("{:?}", graph.attraction_forest(beacon)));
        answers.push(format!("{:?}", graph.attraction_beacon_tree(beacon)));
        for v in 0..graph.vertex_count() {
            answers.push(format!("{:?}", graph.attraction_path(beacon, v)));
            answers.push(format!("{:?}", graph.attraction_tree(beacon, v)));
        }
    }
    answers
}
