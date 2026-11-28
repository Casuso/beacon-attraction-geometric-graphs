//! The language-neutral conformance suite (`conformance/` at the repository root): its files, its
//! cases, and the values they encode (`conformance/README.md`). Shared by the unit tests and the
//! tests in `tests/`, so it uses nothing but `serde_json` and the standard library.

use std::path::PathBuf;

use serde_json::Value;

/// The version of docs/MODEL.md this implementation follows.
pub const SPEC_VERSION: &str = "0.1";

/// The suite's folder.
pub fn root() -> PathBuf {
    PathBuf::from(env!("CARGO_MANIFEST_DIR")).join("../conformance")
}

/// The cases of one file, such as `predicates/p1.json`, after checking its spec version.
pub fn cases(file: &str) -> Vec<Value> {
    let path = root().join(file);
    let text = std::fs::read_to_string(&path)
        .unwrap_or_else(|error| panic!("{}: {error}", path.display()));
    let mut suite: Value =
        serde_json::from_str(&text).unwrap_or_else(|error| panic!("{file}: {error}"));
    assert_eq!(
        suite["spec_version"], SPEC_VERSION,
        "{file} follows another version of docs/MODEL.md"
    );
    let Value::Array(cases) = suite["cases"].take() else {
        panic!("{file} has no cases");
    };
    cases
}

/// A case's name, which failures report.
pub fn name(case: &Value) -> &str {
    case["name"].as_str().expect("every case has a name")
}

/// A vector of integer strings, such as `["4", "-1"]`.
pub fn integers(value: &Value) -> Vec<i128> {
    let components = value.as_array().expect("a vector is an array");
    let parse = |component: &Value| {
        let text = component
            .as_str()
            .expect("a component is an integer string");
        text.parse::<i128>()
            .unwrap_or_else(|_| panic!("not an integer: {text}"))
    };
    components.iter().map(parse).collect()
}

/// Runs `check` on every case of `file`, and fails with every failing case's name and reason,
/// rather than at the first.
pub fn check_every_case(file: &str, check: impl Fn(&Value) -> Result<(), String>) {
    let cases = cases(file);
    assert!(!cases.is_empty(), "{file} has no cases");
    let failures: Vec<String> = cases
        .iter()
        .filter_map(|case| {
            check(case)
                .err()
                .map(|reason| format!("{file} / {}: {reason}", name(case)))
        })
        .collect();
    assert!(
        failures.is_empty(),
        "{} of {} cases failed:\n{}",
        failures.len(),
        cases.len(),
        failures.join("\n")
    );
}
