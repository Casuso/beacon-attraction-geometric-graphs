//! `Playground`: the one graph the page edits and queries (docs/WEB.md, "The engine").

use std::collections::HashMap;

use beacon_attraction::{
    AttractionEnd, AttractionGraph, ComponentTable, Cover, Decimal, DirectedGeometricGraph,
    DirectedGraph, GeometricGraph, GraphError, UndirectedGraph,
};
use serde_json::{Value, json};
use wasm_bindgen::prelude::*;

use crate::json::{GraphSpec, end, failure, graph_error, parse_coordinates, parse_graph, success};

/// The library's mutable graph, of either kind.
enum Graph {
    Undirected(GeometricGraph),
    Directed(DirectedGeometricGraph),
}

/// Runs `$body` with `$g` the graph of either kind: the calls both kinds share are written once.
macro_rules! on_graph {
    ($graph:expr, $g:ident => $body:expr) => {
        match $graph {
            Graph::Undirected($g) => $body,
            Graph::Directed($g) => $body,
        }
    };
}

/// The graph the page edits and queries: the library's own mutable graph, the only copy
/// (docs/WEB.md, "Editing the graph"). Every call answers with JSON text: `{"ok": true, …}`, or
/// `{"ok": false, "message": …, "violations": […]}` for a change the library rejects, which
/// leaves the graph as it was. Vertex ids are checked before the library sees them, so no call
/// panics.
#[wasm_bindgen]
pub struct Playground {
    graph: Graph,
}

impl Default for Playground {
    fn default() -> Playground {
        Playground::new()
    }
}

#[wasm_bindgen]
impl Playground {
    /// An empty undirected graph in two dimensions, with whole coordinates.
    #[wasm_bindgen(constructor)]
    pub fn new() -> Playground {
        let graph = GeometricGraph::new(2, 0).expect("two dimensions and no decimals are valid");
        Playground {
            graph: Graph::Undirected(graph),
        }
    }

    /// Replaces the graph with one in the conformance format (`conformance/README.md`,
    /// "Graphs"), validated as it is built. A graph that cannot be built leaves the current one.
    pub fn load(&mut self, graph_json: &str) -> String {
        let built = parse_graph(graph_json)
            .map_err(|message| failure(message, Vec::new()))
            .and_then(|spec| build(&spec));
        answer(built.map(|graph| {
            self.graph = graph;
            success(json!({}))
        }))
    }

    /// Replaces the graph with an empty one of `dimension` axes and `decimals` places.
    pub fn reset(&mut self, dimension: usize, decimals: u8, directed: bool) -> String {
        let spec = GraphSpec {
            dimension,
            decimals,
            directed,
            vertices: Vec::new(),
            links: Vec::new(),
        };
        self.load_spec(&spec)
    }

    /// What the page draws: `{"dimension", "decimals", "directed", "vertices", "links"}`, the
    /// coordinates as decimal text and the links sorted, edges smaller id first.
    pub fn graph(&self) -> String {
        let spec = self.spec();
        answer(Ok(success(json!({
            "dimension": spec.dimension,
            "decimals": spec.decimals,
            "directed": spec.directed,
            "vertices": spec.vertices,
            "links": spec.links,
        }))))
    }

    /// The graph in the conformance format, for saving: `{"decimals", "vertices", "edges"}`, or
    /// `"arcs"` for a directed graph.
    #[wasm_bindgen(js_name = toJson)]
    pub fn to_json(&self) -> String {
        let spec = self.spec();
        let mut graph = json!({"decimals": spec.decimals, "vertices": spec.vertices});
        graph[if spec.directed { "arcs" } else { "edges" }] = json!(spec.links);
        graph.to_string()
    }

    /// Adds a vertex at `coordinates_json`, a list of decimal text: answers its id, `"vertex"`.
    #[wasm_bindgen(js_name = addVertex)]
    pub fn add_vertex(&mut self, coordinates_json: &str) -> String {
        answer(coordinates(coordinates_json).and_then(|coordinates| {
            on_graph!(&mut self.graph, g => g.add_vertex(coordinates))
                .map(|vertex| success(json!({"vertex": vertex})))
                .map_err(|error| graph_error(&error, ""))
        }))
    }

    /// Moves `vertex` to `coordinates_json`; a rejected move leaves it where it was.
    #[wasm_bindgen(js_name = moveVertex)]
    pub fn move_vertex(&mut self, vertex: u32, coordinates_json: &str) -> String {
        answer(
            self.check(&[vertex])
                .and_then(|()| coordinates(coordinates_json))
                .and_then(|to| {
                    on_graph!(&mut self.graph, g => g.move_vertex(vertex, to))
                        .map(|()| success(json!({})))
                        .map_err(|error| graph_error(&error, ""))
                }),
        )
    }

    /// Removes `vertex` and its links; every vertex above it takes the id one below its own
    /// (MODEL.md §2, "Removing a vertex").
    #[wasm_bindgen(js_name = removeVertex)]
    pub fn remove_vertex(&mut self, vertex: u32) -> String {
        answer(self.check(&[vertex]).map(|()| {
            on_graph!(&mut self.graph, g => g.remove_vertex(vertex));
            success(json!({}))
        }))
    }

    /// Adds the edge `u–v`, or the arc `u→v` in a directed graph: answers `"changed"`, false
    /// when it already existed.
    #[wasm_bindgen(js_name = addLink)]
    pub fn add_link(&mut self, u: u32, v: u32) -> String {
        answer(self.check(&[u, v]).and_then(|()| {
            let added = match &mut self.graph {
                Graph::Undirected(g) => g.add_edge(u, v),
                Graph::Directed(d) => d.add_arc(u, v),
            };
            added
                .map(|changed| success(json!({"changed": changed})))
                .map_err(|error| graph_error(&error, ""))
        }))
    }

    /// Removes the edge `u–v`, or the arc `u→v` in a directed graph: answers `"changed"`, false
    /// when there was none. Never rejected.
    #[wasm_bindgen(js_name = removeLink)]
    pub fn remove_link(&mut self, u: u32, v: u32) -> String {
        answer(self.check(&[u, v]).map(|()| {
            let changed = match &mut self.graph {
                Graph::Undirected(g) => g.remove_edge(u, v),
                Graph::Directed(d) => d.remove_arc(u, v),
            };
            success(json!({"changed": changed}))
        }))
    }

    /// Makes the graph directed, each edge its two arcs, or undirected, each segment an edge;
    /// the vertex ids stay.
    #[wasm_bindgen(js_name = setDirected)]
    pub fn set_directed(&mut self, directed: bool) -> String {
        self.graph = match (&self.graph, directed) {
            (Graph::Undirected(g), true) => Graph::Directed(g.to_directed()),
            (Graph::Directed(d), false) => Graph::Undirected(d.to_undirected()),
            _ => return answer(Ok(success(json!({})))),
        };
        answer(Ok(success(json!({}))))
    }

    /// Gives the graph `decimals` places: the same vertices and links, built again. Fewer places
    /// than a coordinate needs is rejected, and the graph stays as it was.
    #[wasm_bindgen(js_name = setDecimals)]
    pub fn set_decimals(&mut self, decimals: u8) -> String {
        let mut spec = self.spec();
        spec.decimals = decimals;
        self.load_spec(&spec)
    }

    /// The attraction forest of `beacon` (MODEL.md §6): `"ends"`, one per tree, the beacon's
    /// first; `"endOf"`, the place of each vertex's end in `"ends"`; `"next"`, each vertex's next
    /// vertex, or -1 where its path ends.
    pub fn forest(&self, beacon: u32) -> String {
        answer(self.check(&[beacon]).map(|()| {
            on_graph!(&self.graph, g => {
                let forest = g.attraction_forest(beacon);
                let places: HashMap<&AttractionEnd, usize> =
                    forest.ends().iter().enumerate().map(|(place, end)| (end, place)).collect();
                let vertices = 0..g.vertex_count();
                let end_of: Vec<usize> =
                    vertices.clone().map(|v| places[forest.end_of(v)]).collect();
                let next: Vec<i64> =
                    vertices.map(|v| forest.next_of(v).map_or(-1, i64::from)).collect();
                success(json!({
                    "beacon": beacon,
                    "ends": forest.ends().iter().map(end).collect::<Vec<_>>(),
                    "endOf": end_of,
                    "next": next,
                }))
            })
        }))
    }

    /// The components (MODEL.md §6, "Components"): `"count"`, `"numberOf"` each vertex, and
    /// each component's `"vertices"`, ascending, in the order of their numbers.
    pub fn components(&self) -> String {
        on_graph!(&self.graph, g => answer(Ok(components(&g.components()))))
    }

    /// The vertex kernel, and each component with its own kernel (MODEL.md §6), on a frozen copy:
    /// `{"kernel": […], "components": [{"vertices": […], "kernel": […]}, …]}`.
    pub fn kernel(&self) -> String {
        on_graph!(&self.graph, g => {
            let frozen = g.to_frozen();
            let table = frozen.components();
            let components: Vec<Value> = (0..table.component_count())
                .map(|c| {
                    let vertices = table.component_vertices(c);
                    let kernel = frozen.component_kernel(vertices[0]);
                    json!({"vertices": vertices, "kernel": kernel})
                })
                .collect();
            answer(Ok(success(json!({"kernel": frozen.kernel(), "components": components}))))
        })
    }

    /// Whether `vertex` is in the vertex kernel, `"inKernel"`, and in its component's kernel,
    /// `"inComponentKernel"`.
    #[wasm_bindgen(js_name = kernelTest)]
    pub fn kernel_test(&self, vertex: u32) -> String {
        answer(self.check(&[vertex]).map(|()| {
            on_graph!(&self.graph, g => success(json!({
                "inKernel": g.is_in_kernel(vertex),
                "inComponentKernel": g.is_in_component_kernel(vertex),
            })))
        }))
    }

    /// A minimum cover (MODEL.md §6, "Cover"), on a frozen copy, with no time limit: see
    /// [`cover`].
    #[wasm_bindgen(js_name = minimumCover)]
    pub fn minimum_cover(&self) -> String {
        on_graph!(&self.graph, g => {
            let frozen = g.to_frozen();
            answer(Ok(cover(&frozen, &frozen.minimum_cover(None))))
        })
    }

    /// The greedy cover (MODEL.md §9), on a frozen copy, with no time limit: see [`cover`].
    #[wasm_bindgen(js_name = greedyCover)]
    pub fn greedy_cover(&self) -> String {
        on_graph!(&self.graph, g => {
            let frozen = g.to_frozen();
            answer(Ok(cover(&frozen, &frozen.greedy_cover(None))))
        })
    }

    /// A cover by hand (docs/WEB.md, feature 7): what the beacons of `beacons`, a JSON list of
    /// vertex ids, attract together, answered as [`cover`] answers a computed cover, without a
    /// lower bound. Repeated ids count once. On the live graph: each call builds one tree per
    /// beacon.
    #[wasm_bindgen(js_name = coverOf)]
    pub fn cover_of(&self, beacons: &str) -> String {
        let Ok(mut beacons) = serde_json::from_str::<Vec<u32>>(beacons) else {
            return answer(Err(failure(
                "The beacons must be a list of vertex ids.",
                Vec::new(),
            )));
        };
        beacons.sort_unstable();
        beacons.dedup();
        answer(self.check(&beacons).map(
            |()| on_graph!(&self.graph, g => success(Value::Object(attraction_of(g, &beacons)))),
        ))
    }

    /// The number of vertices.
    #[wasm_bindgen(js_name = vertexCount)]
    pub fn vertex_count(&self) -> u32 {
        on_graph!(&self.graph, g => g.vertex_count())
    }
}

impl Playground {
    /// The graph as a [`GraphSpec`]: its coordinates as decimal text, its links sorted.
    fn spec(&self) -> GraphSpec {
        on_graph!(&self.graph, g => {
            let vertices = (0..g.vertex_count())
                .map(|v| g.coordinates(v).iter().map(Decimal::to_string).collect())
                .collect();
            let mut links: Vec<(u32, u32)> = match &self.graph {
                Graph::Undirected(g) => g.edges().map(|edge| (edge.u(), edge.v())).collect(),
                Graph::Directed(d) => d.arcs().map(|arc| (arc.u(), arc.v())).collect(),
            };
            links.sort_unstable();
            GraphSpec {
                dimension: g.dimension(),
                decimals: g.decimals(),
                directed: matches!(self.graph, Graph::Directed(_)),
                vertices,
                links,
            }
        })
    }

    /// Replaces the graph with `spec`, built and validated; one that cannot be built leaves the
    /// current graph.
    fn load_spec(&mut self, spec: &GraphSpec) -> String {
        answer(build(spec).map(|graph| {
            self.graph = graph;
            success(json!({}))
        }))
    }

    /// A failure unless every one of `vertices` is a vertex of the graph: the library panics on
    /// an unknown vertex, and a panic would leave the page's module unusable.
    fn check(&self, vertices: &[u32]) -> Result<(), Value> {
        let count = self.vertex_count();
        match vertices.iter().find(|&&v| v >= count) {
            None => Ok(()),
            Some(v) => Err(failure(
                format!("There is no vertex {v}; the graph has {count}."),
                Vec::new(),
            )),
        }
    }
}

/// Builds the library's graph from `spec`: the vertices first, then the links, each validated.
fn build(spec: &GraphSpec) -> Result<Graph, Value> {
    let rejected = |context: String| move |error: GraphError| graph_error(&error, &context);
    let mut graph = if spec.directed {
        Graph::Directed(
            DirectedGeometricGraph::new(spec.dimension, spec.decimals)
                .map_err(rejected(String::new()))?,
        )
    } else {
        Graph::Undirected(
            GeometricGraph::new(spec.dimension, spec.decimals).map_err(rejected(String::new()))?,
        )
    };
    for (vertex, coordinates) in spec.vertices.iter().enumerate() {
        on_graph!(&mut graph, g => g.add_vertex(coordinates))
            .map_err(rejected(format!("Vertex {vertex}: ")))?;
    }
    let count = spec.vertices.len();
    for &(u, v) in &spec.links {
        if u as usize >= count || v as usize >= count {
            return Err(failure(
                format!("The link ({u}, {v}) names a vertex the graph does not have ({count})."),
                Vec::new(),
            ));
        }
        let added = match &mut graph {
            Graph::Undirected(g) => g.add_edge(u, v),
            Graph::Directed(d) => d.add_arc(u, v),
        };
        added.map_err(rejected(format!("The link ({u}, {v}): ")))?;
    }
    Ok(graph)
}

/// Reads a vertex's coordinates from JSON text.
fn coordinates(coordinates_json: &str) -> Result<Vec<String>, Value> {
    serde_json::from_str::<Value>(coordinates_json)
        .map_err(|error| error.to_string())
        .and_then(|value| parse_coordinates(&value))
        .map_err(|message| failure(format!("Coordinates: {message}"), Vec::new()))
}

/// The components as the page reads them.
fn components(table: &ComponentTable) -> Value {
    let count = table.component_count();
    let vertices: Vec<&[u32]> = (0..count).map(|c| table.component_vertices(c)).collect();
    let mut number_of = vec![0; vertices.iter().map(|run| run.len()).sum()];
    for (c, run) in (0..).zip(&vertices) {
        for &v in *run {
            number_of[v as usize] = c;
        }
    }
    success(json!({"count": count, "numberOf": number_of, "vertices": vertices}))
}

/// A computed cover as the page reads it: what its beacons attract ([`attraction_of`]), its
/// `"lowerBound"`, and whether it is `"optimal"`.
fn cover(graph: &impl AttractionGraph, cover: &Cover) -> Value {
    let mut fields = attraction_of(graph, cover.beacons());
    fields.insert("lowerBound".into(), json!(cover.lower_bound()));
    fields.insert("optimal".into(), json!(cover.is_optimal()));
    success(Value::Object(fields))
}

/// What a set of beacons, ascending, attracts together: the `"beacons"`; for each vertex,
/// `"attractedBy"`, the beacons that attract it, ascending, each as `[beacon, steps]` with the
/// number of steps of its path; and `"coveredBy"`, the beacon it is drawn as: the one it reaches
/// in the fewest steps, the smaller on a tie, or null when none attracts it (docs/WEB.md, feature
/// 7). A beacon is its own, in 0 steps.
fn attraction_of(graph: &impl AttractionGraph, beacons: &[u32]) -> serde_json::Map<String, Value> {
    let n = graph.vertex_count() as usize;
    let mut attracted_by: Vec<Vec<(u32, u32)>> = vec![Vec::new(); n];
    for &beacon in beacons {
        let tree = graph.attraction_beacon_tree(beacon);
        // Each vertex's steps to the beacon: walk toward it until a vertex whose steps are known,
        // then count back along the walk.
        let mut steps: Vec<Option<u32>> = vec![None; n];
        steps[beacon as usize] = Some(0);
        for &v in tree.vertices() {
            let mut walk = Vec::new();
            let mut at = v;
            while steps[at as usize].is_none() {
                walk.push(at);
                at = tree
                    .next_of(at)
                    .expect("every path of a beacon's tree ends at the beacon");
            }
            // The walk stopped at a vertex whose steps are known.
            let mut count = steps[at as usize].unwrap_or(0);
            for &w in walk.iter().rev() {
                count += 1;
                steps[w as usize] = Some(count);
            }
            attracted_by[v as usize].push((beacon, steps[v as usize].unwrap_or(0)));
        }
    }
    let covered_by: Vec<Option<u32>> = attracted_by
        .iter()
        .map(|beacons| {
            beacons
                .iter()
                .min_by_key(|&&(beacon, steps)| (steps, beacon))
                .map(|&(beacon, _)| beacon)
        })
        .collect();
    let mut fields = serde_json::Map::new();
    fields.insert("beacons".into(), json!(beacons));
    fields.insert("attractedBy".into(), json!(attracted_by));
    fields.insert("coveredBy".into(), json!(covered_by));
    fields
}

/// The answer's JSON text.
fn answer(result: Result<Value, Value>) -> String {
    result.unwrap_or_else(|failure| failure).to_string()
}
