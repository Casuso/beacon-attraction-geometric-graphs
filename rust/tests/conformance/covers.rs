//! `conformance/covers/`: the size of a minimum cover (MODEL.md §6, "Cover"), and the greedy
//! cover's size and lower bound (MODEL.md §9), on every form of each graph. A graph can have
//! several minimum covers, so the runner checks the size of the one it finds, and that its
//! beacons attract every vertex. The random draws' generator is a unit test of the crate.

use std::collections::BTreeSet;

use beacon_attraction::{AttractionGraph, Cover};
use libtest_mimic::{Failed, Trial};
use serde_json::Value;

use crate::graphs::{Form, build_in};
use crate::json;

const COVERS: &str = "covers/covers.json";
const GREEDY_COVERS: &str = "covers/greedy-covers.json";

pub fn trials() -> Vec<Trial> {
    let mut trials = Vec::new();
    for (file, greedy) in [(COVERS, false), (GREEDY_COVERS, true)] {
        for case in json::cases(file) {
            for form in Form::ALL {
                let name = format!("{file}/{}/{}", json::name(&case), form.name());
                let case = case.clone();
                trials.push(Trial::test(name, move || check(&case, form, greedy)));
            }
        }
    }
    trials
}

fn check(case: &Value, form: Form, greedy: bool) -> Result<(), Failed> {
    let graph = build_in(&case["graph"], form);
    let cover = if greedy {
        graph.greedy_cover(None)
    } else {
        graph.minimum_cover(None)
    };
    let expected = &case["expected"];
    attracts_every_vertex(graph.as_ref(), &cover)?;

    let size = expected["cover_size"].as_u64().unwrap() as usize;
    if cover.len() != size {
        return Err(format!(
            "{} beacons {:?}, expected {size}",
            cover.len(),
            cover.beacons()
        )
        .into());
    }
    if let Some(lower_bound) = expected.get("lower_bound") {
        let lower_bound = lower_bound.as_u64().unwrap() as usize;
        if cover.lower_bound() != lower_bound {
            return Err(format!(
                "lower bound {}, expected {lower_bound}",
                cover.lower_bound()
            )
            .into());
        }
    }
    if !greedy && !cover.is_optimal() {
        return Err("a minimum cover without a time limit is proven minimum".into());
    }
    Ok(())
}

fn attracts_every_vertex(graph: &dyn AttractionGraph, cover: &Cover) -> Result<(), Failed> {
    let attracted: BTreeSet<u32> = cover
        .beacons()
        .iter()
        .flat_map(|&beacon| graph.attraction_beacon_tree(beacon).vertices().to_vec())
        .collect();
    if attracted.len() != graph.vertex_count() as usize {
        return Err(format!(
            "the beacons {:?} leave vertices unattracted",
            cover.beacons()
        )
        .into());
    }
    Ok(())
}
