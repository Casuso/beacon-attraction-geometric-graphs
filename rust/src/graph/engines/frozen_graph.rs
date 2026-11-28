//! The engine of the frozen copies (C#'s `FrozenGraph`).

use std::borrow::Cow;

use super::{GraphKind, GraphView};
use crate::indexes::neighbor_index::NeighborIndex;
use crate::numerics::arithmetic::{self, ArithmeticPath};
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
    /// From the exact bounding box, so it never overestimates.
    arithmetic: ArithmeticPath,
    index: NeighborIndex,
    /// Every vertex, fewest out-neighbors first: the kernel tests' witness order, sorted once.
    vertices_by_out_degree: Vec<u32>,
    /// Tests only: every query computes with the big integer (MODEL.md §8.2).
    reference_mode: bool,
}

impl FrozenGraph {
    /// A frozen copy of `source`.
    pub(crate) fn new(source: &impl GraphView) -> FrozenGraph {
        let vertices = 0..source.vertex_count();
        let coordinates: Vec<i128> = vertices
            .clone()
            .flat_map(|v| source.position(v).iter().copied())
            .collect();
        let (out_start, out_neighbors) =
            compress(vertices.clone().map(|v| source.out_neighbors(v)));
        let (in_start, in_neighbors) = match source.kind() {
            GraphKind::Directed => compress(vertices.map(|v| source.in_neighbors(v))),
            GraphKind::Undirected => (Vec::new(), Vec::new()),
        };
        let bits = arithmetic::bit_length(width(&coordinates, source.dimension()));
        let mut frozen = FrozenGraph {
            dimension: source.dimension(),
            kind: source.kind(),
            precision: source.precision(),
            coordinates,
            out_start,
            out_neighbors,
            in_start,
            in_neighbors,
            arithmetic: arithmetic::choose(bits, source.dimension(), false),
            index: NeighborIndex::Linear,
            vertices_by_out_degree: Vec::new(),
            reference_mode: false,
        };
        let vertices: Vec<u32> = (0..frozen.vertex_count()).collect();
        frozen.vertices_by_out_degree = frozen.sort_by_out_degree(&vertices);
        frozen
    }

    /// Tests only: makes every query compute with the big integer, the reference the `i128`
    /// path is compared with.
    #[cfg(test)]
    pub(crate) fn set_reference_mode(&mut self, reference: bool) {
        self.reference_mode = reference;
    }
}

/// The widest extent of the coordinates over the axes: every coordinate difference is at most
/// this wide.
fn width(coordinates: &[i128], dimension: usize) -> i128 {
    let extent = |axis: usize| {
        let values = coordinates.iter().skip(axis).step_by(dimension);
        let (lowest, highest) = (values.clone().min(), values.max());
        match (lowest, highest) {
            (Some(lowest), Some(highest)) => highest - lowest,
            _ => 0,
        }
    };
    (0..dimension).map(extent).max().unwrap_or(0)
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

    fn query_arithmetic(&self) -> ArithmeticPath {
        if self.reference_mode {
            return ArithmeticPath::BigInt;
        }
        self.arithmetic
    }

    fn neighbor_index(&self) -> &NeighborIndex {
        &self.index
    }

    fn vertices_by_out_degree(&self) -> Cow<'_, [u32]> {
        Cow::Borrowed(&self.vertices_by_out_degree)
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
