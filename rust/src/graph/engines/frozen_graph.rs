//! The engine of the frozen copies (C#'s `FrozenGraph`).

use super::{GraphKind, GraphView};
use crate::numerics::precision::Precision;

/// The engine of the frozen graphs: `FrozenGeometricGraph` and `FrozenDirectedGeometricGraph`
/// keep their copy here. It is an immutable copy of a mutable graph, with the same vertex ids,
/// exactly as valid as its source and not checked again. Any number of threads can read it at
/// once.
///
/// Storage: coordinates in one flat list of scaled integers (`value × 10^k`). Out-neighbors in
/// compressed sparse row form: every vertex's out-neighbors back to back in one list, and where
/// each vertex's run starts in another. In-neighbors likewise in two more lists, in a directed
/// graph only: an undirected graph's in-neighbors are its out-neighbors.
#[derive(Clone, Debug)]
pub(crate) struct FrozenGraph {
    dimension: usize,
    kind: GraphKind,
    precision: Precision,
    coordinates: Vec<i128>,
    /// The out-neighbors of `v` are `out_neighbors[out_start[v]..out_start[v + 1]]`.
    out_start: Vec<usize>,
    out_neighbors: Vec<u32>,
    /// The in-neighbors likewise, in a directed graph only.
    in_start: Vec<usize>,
    in_neighbors: Vec<u32>,
}

impl FrozenGraph {
    /// A frozen copy of `source`.
    pub(crate) fn new(source: &impl GraphView) -> FrozenGraph {
        let vertices = 0..source.vertex_count();
        let coordinates = vertices
            .clone()
            .flat_map(|v| source.position(v).iter().copied())
            .collect();
        let (out_start, out_neighbors) =
            compress(vertices.clone().map(|v| source.out_neighbors(v)));
        let (in_start, in_neighbors) = match source.kind() {
            GraphKind::Directed => compress(vertices.map(|v| source.in_neighbors(v))),
            GraphKind::Undirected => (Vec::new(), Vec::new()),
        };
        FrozenGraph {
            dimension: source.dimension(),
            kind: source.kind(),
            precision: source.precision(),
            coordinates,
            out_start,
            out_neighbors,
            in_start,
            in_neighbors,
        }
    }
}

/// Neighbor lists in compressed sparse row form: where each list starts, with one more entry for
/// the end, and every list back to back.
fn compress<'a>(lists: impl Iterator<Item = &'a [u32]>) -> (Vec<usize>, Vec<u32>) {
    let mut starts = vec![0];
    let mut neighbors = Vec::new();
    for list in lists {
        neighbors.extend_from_slice(list);
        starts.push(neighbors.len());
    }
    (starts, neighbors)
}

impl GraphView for FrozenGraph {
    fn dimension(&self) -> usize {
        self.dimension
    }

    fn kind(&self) -> GraphKind {
        self.kind
    }

    fn precision(&self) -> Precision {
        self.precision
    }

    fn vertex_count(&self) -> u32 {
        (self.out_start.len() - 1) as u32
    }

    fn arc_count(&self) -> usize {
        self.out_neighbors.len()
    }

    fn position(&self, vertex: u32) -> &[i128] {
        let start = vertex as usize * self.dimension;
        &self.coordinates[start..start + self.dimension]
    }

    fn out_neighbors(&self, vertex: u32) -> &[u32] {
        let v = vertex as usize;
        &self.out_neighbors[self.out_start[v]..self.out_start[v + 1]]
    }

    fn in_neighbors(&self, vertex: u32) -> &[u32] {
        if self.kind == GraphKind::Undirected {
            return self.out_neighbors(vertex);
        }
        let v = vertex as usize;
        &self.in_neighbors[self.in_start[v]..self.in_start[v + 1]]
    }
}
