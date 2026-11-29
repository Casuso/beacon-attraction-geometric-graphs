//! `conformance/kernels/`: the vertex kernel and the component kernels (MODEL.md §6), on every form
//! of each graph. The yes-or-no queries must agree with the kernels for every vertex.

use libtest_mimic::{Failed, Trial};
use serde_json::Value;

use crate::graphs::{Form, build_in, ids};
use crate::json;

const FILE: &str = "kernels/kernels.json";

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
    let expected = &case["expected"];
    if let Some(wanted) = expected.get("vertex_kernel") {
        let kernel = graph.kernel();
        if kernel != ids(wanted) {
            return Err(format!("kernel {kernel:?}, expected {wanted}").into());
        }
        for v in 0..graph.vertex_count() {
            if graph.is_in_kernel(v) != kernel.contains(&v) {
                return Err(format!("is_in_kernel({v}) disagrees with the kernel").into());
            }
        }
    }
    if let Some(entries) = expected.get("component_kernels") {
        let mut listed = Vec::new();
        for entry in entries.as_array().unwrap() {
            let kernel = ids(&entry["kernel"]);
            for v in ids(&entry["component"]) {
                if graph.component_kernel(v) != kernel {
                    return Err(format!(
                        "component_kernel({v}) is {:?}, expected {kernel:?}",
                        graph.component_kernel(v)
                    )
                    .into());
                }
                if graph.is_in_component_kernel(v) != kernel.contains(&v) {
                    return Err(
                        format!("is_in_component_kernel({v}) disagrees with the kernel").into(),
                    );
                }
                listed.push(v);
            }
        }
        listed.sort_unstable();
        if listed != (0..graph.vertex_count()).collect::<Vec<_>>() {
            return Err("every vertex must be in one component".into());
        }
    }
    Ok(())
}
