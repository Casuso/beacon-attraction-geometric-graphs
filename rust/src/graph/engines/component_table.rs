//! The components of a graph, which `components()` gives and a frozen graph keeps (C#'s
//! `ComponentTable`).

use super::vertex_set::{VertexFlags, VertexSet};
use super::{GraphKind, GraphView};

// Inside (MODEL.md §9, "Components"): the vertices of the components are packed as the frozen
// graph packs its neighbors (compressed sparse row): every component's vertices back to back in
// one list, each run ascending, and where each run starts in another. The table also keeps, for
// the kernel queries, the vertices reached by all of each component, those that every vertex of
// it reaches, packed the same way and lent by `reached_by_all`.
//
// In a directed graph, the vertices reached by all of a component are its sink part (its strongly
// connected part that no arc leaves, MODEL.md §6, result 5) when it has just one, and none when
// it has two or more, since nothing outside a sink part is reached from inside it. In an
// undirected graph every vertex of a component reaches every other, so all its vertices are
// reached by all: the table keeps no second pair of lists, and lends the vertex runs, as a frozen
// undirected graph lends its out-neighbors as its in-neighbors.
//
// For example, the directed graph with the arcs `0→2`, `2→5`, `5→2`, `1→4`, `6→3` and `6→7` has
// three components. The third has two sink parts, `{3}` and `{7}`, so none of its vertices is
// reached by all:
//
//     component_of   = [0, 1, 0, 2, 1, 0, 2, 2]
//     vertices       = [0, 2, 5,  1, 4,  3, 6, 7]    vertex_start         = [0, 3, 5, 8]
//     reached_by_all = [2, 5,  4]                    reached_by_all_start = [0, 2, 3, 3]
//
// Vertex 6 is in component 2, whose vertices are `vertices[5..8]`, `[3, 6, 7]`, and whose
// vertices reached by all are `reached_by_all[3..3]`, none.

/// The components of a graph (MODEL.md §6, "Components"), from
/// [`components`](crate::AttractionGraph::components): the number of each vertex's component, and
/// the vertices of each component. A component is a connected component, or in a directed graph a
/// weakly connected one (the arcs taken either way).
///
/// The components are numbered from 0, in the order of their smallest vertex, and the table is
/// read by component number: [`component_number`](ComponentTable::component_number) gives a
/// vertex's, and [`component_vertices`](ComponentTable::component_vertices) lends a component's
/// vertices, ascending, as a slice of the table, so reading copies nothing. Two vertices are in
/// the same component exactly when their numbers are equal, and the graph is connected when it
/// has one component.
///
/// ```
/// use beacon_attraction::{AttractionGraph, GeometricGraph};
///
/// // The edges {0, 1} and {2, 3} cross at (2, 0), which does not join them (MODEL.md §2, M3).
/// let g = GeometricGraph::from_points(0, [[0, 0], [4, 0], [2, -2], [2, 2]], [(0, 1), (2, 3)])?;
/// let components = g.components();
/// assert_eq!(components.component_count(), 2);
/// assert_eq!(components.component_number(3), 1);
/// assert_eq!(components.component_vertices(1), [2, 3]);
/// # Ok::<(), beacon_attraction::GraphError>(())
/// ```
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct ComponentTable {
    /// Vertex `v` is in component `component_of[v]`.
    component_of: Vec<u32>,
    /// The vertices of component `c` are `vertices[vertex_start[c]..vertex_start[c + 1]]`.
    vertex_start: Vec<usize>,
    vertices: Vec<u32>,
    /// Those that every vertex of component `c` reaches likewise, in a directed graph only: both
    /// lists are empty in an undirected graph.
    reached_by_all_start: Vec<usize>,
    reached_by_all: Vec<u32>,
}

impl ComponentTable {
    /// Finds the components of `graph` in `O(V + E)`: one graph search per component, and in a
    /// directed graph three more for the vertices reached by all of it.
    pub(crate) fn new<V: GraphView>(graph: &V) -> ComponentTable {
        let n = graph.vertex_count();
        let directed = graph.kind() == GraphKind::Directed;

        // Number the components in the order of their smallest vertex: the search from each
        // vertex not found yet finds its whole component.
        let mut component_of = vec![0; n as usize];
        let mut found = VertexFlags::new(n);
        let mut sizes = Vec::new();
        for v in 0..n {
            if found.contains(v) {
                continue;
            }
            let component = graph.add_reachable(v, true, directed, &mut found);
            for &u in &component {
                component_of[u as usize] = sizes.len() as u32;
            }
            sizes.push(component.len());
        }

        // Pack the vertices: each run's start from the sizes of the runs before it, then every
        // vertex, in increasing order, at the next free place of its component's run, so each run
        // is ascending.
        let mut vertex_start = vec![0; sizes.len() + 1];
        for (c, size) in sizes.iter().enumerate() {
            vertex_start[c + 1] = vertex_start[c] + size;
        }
        let mut vertices = vec![0; n as usize];
        let mut next = vertex_start[..sizes.len()].to_vec();
        for (v, &c) in component_of.iter().enumerate() {
            let c = c as usize;
            vertices[next[c]] = v as u32;
            next[c] += 1;
        }

        let mut table = ComponentTable {
            component_of,
            vertex_start,
            vertices,
            reached_by_all_start: Vec::new(),
            reached_by_all: Vec::new(),
        };
        if directed {
            (table.reached_by_all_start, table.reached_by_all) = table.find_reached_by_all(graph);
        }
        table
    }

    /// The number of components; they are numbered from 0 to this, exclusive.
    pub fn component_count(&self) -> u32 {
        (self.vertex_start.len() - 1) as u32
    }

    /// The number of the component of `vertex`.
    ///
    /// # Panics
    ///
    /// If `vertex` is not a vertex of the graph.
    pub fn component_number(&self, vertex: u32) -> u32 {
        let count = self.component_of.len();
        assert!(
            (vertex as usize) < count,
            "vertex {vertex} does not exist (the graph has {count})"
        );
        self.component_of[vertex as usize]
    }

    /// The vertices of component `component_number`, ascending: a slice of the table, not a copy.
    ///
    /// # Panics
    ///
    /// If there is no component `component_number`.
    pub fn component_vertices(&self, component_number: u32) -> &[u32] {
        let count = self.component_count();
        assert!(
            component_number < count,
            "component {component_number} does not exist (the graph has {count})"
        );
        run(&self.vertices, &self.vertex_start, component_number)
    }

    /// The vertices that every vertex of component `component_number` reaches, ascending: a slice
    /// of the table, not a copy. In an undirected graph, all its vertices.
    pub(crate) fn reached_by_all(&self, component_number: u32) -> &[u32] {
        if self.reached_by_all_start.is_empty() {
            return self.component_vertices(component_number);
        }
        run(
            &self.reached_by_all,
            &self.reached_by_all_start,
            component_number,
        )
    }

    /// Whether every vertex of its component reaches `vertex`: a binary search of the component's
    /// run.
    pub(crate) fn is_reached_by_all(&self, vertex: u32) -> bool {
        let component_number = self.component_number(vertex);
        self.reached_by_all(component_number)
            .binary_search(&vertex)
            .is_ok()
    }

    /// The vertices reached by all of every component of a directed graph, packed as its vertices
    /// are, each run found by [`GraphView::reached_by_all`]. The components share no vertex, so
    /// three sets of flags serve the searches of all of them.
    fn find_reached_by_all<V: GraphView>(&self, graph: &V) -> (Vec<usize>, Vec<u32>) {
        let mut found = VertexFlags::new(graph.vertex_count());
        let mut reaching_last = VertexFlags::new(graph.vertex_count());
        let mut reached_from_last = VertexFlags::new(graph.vertex_count());
        let mut start = vec![0];
        let mut packed = Vec::new();
        for c in 0..self.component_count() {
            let component = self.component_vertices(c);
            let reached_by_all = graph.reached_by_all(
                component,
                &mut found,
                &mut reaching_last,
                &mut reached_from_last,
            );
            packed.extend(reached_by_all);
            start.push(packed.len());
        }
        (start, packed)
    }
}

/// The run of component `component_number` in `values`, whose runs start at `start`.
fn run<'a>(values: &'a [u32], start: &[usize], component_number: u32) -> &'a [u32] {
    let c = component_number as usize;
    &values[start[c]..start[c + 1]]
}
