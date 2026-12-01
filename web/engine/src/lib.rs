//! The web playground's engine (docs/WEB.md, "The engine"): the `beacon-attraction` crate for
//! the browser, through wasm-bindgen.
//!
//! The page holds one [`Playground`], the library's own mutable graph, and every edit and query
//! is a call on it. Lists cross as JSON text, coordinates as decimal text and dead points as exact
//! fractions, so nothing is rounded on the way; the page converts to floating point only to
//! draw. The page makes only the sequential calls, so the library never starts a thread pool,
//! and passes no time limit, since the browser has no clock the library can read.

mod json;
mod playground;

pub use playground::Playground;
