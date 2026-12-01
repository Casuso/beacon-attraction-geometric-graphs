//! The language-neutral conformance suite (`conformance/README.md`), through the public API:
//! every case of every file is a test of its own, named by its file and its name, so that
//! `cargo test --test conformance -- validity` runs one file's cases. The predicates' cases run
//! with the crate's unit tests, since the predicates are internal.

use libtest_mimic::{Arguments, Trial};

#[allow(dead_code)] // each file's runner uses part of it
#[path = "../../src/testing/conformance.rs"]
mod json;

mod attraction;
mod components;
mod covers;
mod graphs;
mod kernels;
mod validation;

fn main() {
    let arguments = Arguments::from_args();
    let trials: Vec<Trial> = [
        validation::trials(),
        attraction::trials(),
        kernels::trials(),
        components::trials(),
        covers::trials(),
    ]
    .into_iter()
    .flatten()
    .collect();
    libtest_mimic::run(&arguments, trials).exit();
}
