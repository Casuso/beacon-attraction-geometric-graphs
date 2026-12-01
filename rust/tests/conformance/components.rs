//! `conformance/components/`: the components, numbered by their smallest vertex (MODEL.md §6), on
//! every form of each graph.

use libtest_mimic::{Failed, Trial};
use serde_json::Value;

use crate::graphs::{Form, build_in, ids};
use crate::json;

const FILE: &str = "components/components.json";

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
    let expected: Vec<Vec<u32>> = case["expected"]["components"]
        .as_array()
        .expect("a list of components")
        .iter()
        .map(ids)
        .collect();
    let table = graph.components();
    if table.component_count() as usize != expected.len() {
        return Err(format!(
            "{} components, expected {}",
            table.component_count(),
            expected.len()
        )
        .into());
    }
    for (component_number, vertices) in (0..).zip(&expected) {
        if table.component_vertices(component_number) != &vertices[..] {
            return Err(format!(
                "component {component_number} is {:?}, expected {vertices:?}",
                table.component_vertices(component_number)
            )
            .into());
        }
        for &v in vertices {
            if table.component_number(v) != component_number {
                return Err(format!(
                    "vertex {v} is in component {}, expected {component_number}",
                    table.component_number(v)
                )
                .into());
            }
        }
    }
    Ok(())
}
