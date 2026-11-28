//! Every answer a graph gives, as text, so that two graphs that must answer alike compare
//! exactly, dead points' coordinates included (equal ends compare a dead point by its segment).
//! Shared by the unit tests and the tests in `tests/`, so it uses only the public API.

use beacon_attraction::{AttractionGraph, ParallelOptions};

/// The kernels and, for every beacon, the forest, the beacon tree, and every vertex's path and
/// tree, and both kernel tests.
pub fn answers(graph: &dyn AttractionGraph) -> Vec<String> {
    let mut answers = vec![format!("{:?}", graph.kernel())];
    for beacon in 0..graph.vertex_count() {
        answers.push(format!("{:?}", graph.attraction_forest(beacon)));
        answers.push(format!("{:?}", graph.attraction_beacon_tree(beacon)));
        answers.push(format!("{:?}", graph.component_kernel(beacon)));
        answers.push(format!(
            "{} {}",
            graph.is_in_kernel(beacon),
            graph.is_in_component_kernel(beacon)
        ));
        for v in 0..graph.vertex_count() {
            answers.push(format!("{:?}", graph.attraction_path(beacon, v)));
            answers.push(format!("{:?}", graph.attraction_tree(beacon, v)));
        }
    }
    answers
}

/// The same answers as [`answers`], from the parallel queries with `options` (a path has no
/// parallel query).
pub fn parallel_answers(graph: &dyn AttractionGraph, options: &ParallelOptions) -> Vec<String> {
    let mut answers = vec![format!("{:?}", graph.kernel_with(options).unwrap())];
    for beacon in 0..graph.vertex_count() {
        answers.push(format!(
            "{:?}",
            graph.attraction_forest_with(beacon, options).unwrap()
        ));
        answers.push(format!(
            "{:?}",
            graph.attraction_beacon_tree_with(beacon, options).unwrap()
        ));
        answers.push(format!(
            "{:?}",
            graph.component_kernel_with(beacon, options).unwrap()
        ));
        answers.push(format!(
            "{} {}",
            graph.is_in_kernel_with(beacon, options).unwrap(),
            graph.is_in_component_kernel_with(beacon, options).unwrap()
        ));
        for v in 0..graph.vertex_count() {
            answers.push(format!("{:?}", graph.attraction_path(beacon, v)));
            answers.push(format!(
                "{:?}",
                graph.attraction_tree_with(beacon, v, options).unwrap()
            ));
        }
    }
    answers
}
