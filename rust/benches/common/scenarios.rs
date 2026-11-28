//! The shared benchmark scenarios (`scenarios/README.md`): each one read from its file, checked
//! against the catalog's checksum, and built into a graph, every vertex first, then every link.

use std::fs;
use std::path::{Path, PathBuf};

use beacon_attraction::{
    AttractionGraph, DirectedGeometricGraph, GeometricGraph, NeighborIndexKind, ParallelOptions,
};
use serde_json::Value;
use sha2::{Digest, Sha256};

const NEVER_CANCELLED: &str = "a freeze without a token is never cancelled";

/// One scenario: its graph as its file gives it, and its beacons.
pub struct Scenario {
    pub dimension: usize,
    pub decimals: u8,
    /// Every vertex's coordinates, as the file's decimal strings.
    pub vertices: Vec<Vec<String>>,
    /// Every edge, or every arc of a directed scenario.
    pub links: Vec<(u32, u32)>,
    pub directed: bool,
    /// The central vertex first, then seven random ones.
    pub beacons: Vec<u32>,
}

/// A scenario's mutable graph.
pub enum Mutable {
    Undirected(GeometricGraph),
    Directed(DirectedGeometricGraph),
}

impl Scenario {
    /// The scenario `name`, read from its file after checking the file against the catalog.
    ///
    /// # Panics
    ///
    /// If the scenario is not in the catalog, its file is missing, or the file does not match the
    /// catalog's checksum.
    pub fn load(name: &str) -> Scenario {
        let folder = PathBuf::from(env!("CARGO_MANIFEST_DIR")).join("../scenarios");
        let catalog: Value = parse(&read(&folder.join("catalog.json")));
        let entry = list(&catalog["scenarios"])
            .iter()
            .find(|entry| entry["name"] == name)
            .unwrap_or_else(|| panic!("{name} is not in the catalog"));
        let data = read(&folder.join("graphs").join(format!("{name}.json")));
        let checksum: String = Sha256::digest(&data)
            .iter()
            .map(|byte| format!("{byte:02x}"))
            .collect();
        assert!(
            entry["sha256"] == checksum.as_str(),
            "{name}: the file does not match the catalog; generate it again"
        );

        let file = parse(&data);
        let graph = &file["graph"];
        let directed = graph.get("arcs").is_some();
        let links = if directed {
            &graph["arcs"]
        } else {
            &graph["edges"]
        };
        let coordinates = |vertex: &Value| -> Vec<String> {
            list(vertex)
                .iter()
                .map(|x| x.as_str().expect("a coordinate is a string").to_string())
                .collect()
        };
        let vertices: Vec<Vec<String>> = list(&graph["vertices"]).iter().map(coordinates).collect();
        Scenario {
            dimension: vertices[0].len(),
            decimals: graph["decimals"].as_u64().expect("the decimals") as u8,
            vertices,
            links: list(links)
                .iter()
                .map(|link| (vertex(&link[0]), vertex(&link[1])))
                .collect(),
            directed,
            beacons: list(&file["beacons"]).iter().map(vertex).collect(),
        }
    }

    pub fn vertex_count(&self) -> usize {
        self.vertices.len()
    }

    /// The scenario's graph: every vertex, then every link. The vertices go first: a vertex added
    /// before any link has no segment to be checked against (scenarios/README.md). With
    /// validation every link is checked (MODEL.md §2); the catalog's graphs are valid, so a
    /// benchmark of the queries alone skips it.
    pub fn build(&self, validate: bool) -> Mutable {
        if self.directed {
            let graph = if validate {
                DirectedGeometricGraph::new(self.dimension, self.decimals)
            } else {
                DirectedGeometricGraph::without_validation(self.dimension, self.decimals)
            };
            let mut d = graph.expect("a scenario's dimension and decimals are valid");
            for vertex in &self.vertices {
                d.add_vertex(vertex).expect("a scenario's vertex is valid");
            }
            for &(u, v) in &self.links {
                d.add_arc(u, v).expect("a scenario's arc is valid");
            }
            return Mutable::Directed(d);
        }
        let graph = if validate {
            GeometricGraph::new(self.dimension, self.decimals)
        } else {
            GeometricGraph::without_validation(self.dimension, self.decimals)
        };
        let mut g = graph.expect("a scenario's dimension and decimals are valid");
        for vertex in &self.vertices {
            g.add_vertex(vertex).expect("a scenario's vertex is valid");
        }
        for &(u, v) in &self.links {
            g.add_edge(u, v).expect("a scenario's edge is valid");
        }
        Mutable::Undirected(g)
    }
}

impl Mutable {
    /// The graph, for its queries.
    pub fn graph(&self) -> &dyn AttractionGraph {
        match self {
            Mutable::Undirected(g) => g,
            Mutable::Directed(d) => d,
        }
    }

    /// The graph's frozen copy, with the index of its dimension: built sequentially without
    /// `options`, or in parallel with them.
    pub fn freeze(&self, options: Option<&ParallelOptions>) -> Box<dyn AttractionGraph> {
        let Some(options) = options else {
            return match self {
                Mutable::Undirected(g) => Box::new(g.to_frozen()),
                Mutable::Directed(d) => Box::new(d.to_frozen()),
            };
        };
        self.freeze_with(NeighborIndexKind::Automatic, options)
    }

    /// The graph's frozen copy, with its steps found as `index` says, built in parallel with
    /// `options`.
    pub fn freeze_with(
        &self,
        index: NeighborIndexKind,
        options: &ParallelOptions,
    ) -> Box<dyn AttractionGraph> {
        match self {
            Mutable::Undirected(g) => {
                Box::new(g.to_frozen_with(index, options).expect(NEVER_CANCELLED))
            }
            Mutable::Directed(d) => {
                Box::new(d.to_frozen_with(index, options).expect(NEVER_CANCELLED))
            }
        }
    }
}

/// The contents of the scenario file at `path`.
fn read(path: &Path) -> Vec<u8> {
    fs::read(path).unwrap_or_else(|_| {
        panic!(
            "{} is missing: generate the scenarios first, with \
             `python3 tools/scenarios/build.py` from the repository root",
            path.display()
        )
    })
}

fn parse(data: &[u8]) -> Value {
    serde_json::from_slice(data).expect("the scenarios are JSON")
}

fn list(value: &Value) -> &Vec<Value> {
    value.as_array().expect("a list")
}

fn vertex(value: &Value) -> u32 {
    value.as_u64().expect("a vertex id") as u32
}
