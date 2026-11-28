//! The engine of the frozen copies (C#'s `FrozenGraph`).

use std::borrow::Cow;

use super::{GraphKind, GraphView};
use crate::indexes::circular::{self, CircularIndex, sort_in_angular_order};
use crate::indexes::kd_tree::{self, KDTreeIndex};
use crate::indexes::neighbor_index::NeighborIndex;
use crate::numerics::arithmetic::{self, ArithmeticPath, in_query_arithmetic};
use crate::numerics::integer::Integer;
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
    /// A frozen copy of `source`, with the neighbor index of its dimension: the circular order in
    /// 2D, the cone k-d tree from 3D, the linear scan in 1D (MODEL.md §7). Each vertex's
    /// out-neighbors are put in the order the index searches.
    pub(crate) fn new(source: &impl GraphView) -> FrozenGraph {
        FrozenGraph::with_index_parameters(source, None, None)
    }

    /// [`new`](FrozenGraph::new), with the index's scan out-degree and the cone k-d tree's leaf
    /// size given instead of their defaults: tests use small ones, so that most vertices are
    /// searched and the trees are deep.
    pub(crate) fn with_index_parameters(
        source: &impl GraphView,
        scan_out_degree: Option<usize>,
        leaf_size: Option<usize>,
    ) -> FrozenGraph {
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
        frozen.index =
            in_query_arithmetic!(frozen, T => frozen.build_index::<T>(scan_out_degree, leaf_size));
        frozen
    }

    /// The index of the graph's dimension, after putting each vertex's out-neighbors in the order
    /// it searches, computed in the integer type `T` of the graph's queries.
    fn build_index<T: Integer>(
        &mut self,
        scan_out_degree: Option<usize>,
        leaf_size: Option<usize>,
    ) -> NeighborIndex {
        let dimension = self.dimension;
        let coordinates = &self.coordinates;
        let position = |v: u32| &coordinates[v as usize * dimension..(v as usize + 1) * dimension];
        match dimension {
            1 => NeighborIndex::Linear,
            2 => {
                // Every run is sorted, scanned or not, so a frozen 2D copy's neighbors are always
                // in angular order.
                for u in 0..self.out_start.len() as u32 - 1 {
                    let run = self.out_start[u as usize]..self.out_start[u as usize + 1];
                    sort_in_angular_order::<T>(position(u), &mut self.out_neighbors[run], position);
                }
                let scan_out_degree = scan_out_degree.unwrap_or(circular::DEFAULT_SCAN_OUT_DEGREE);
                NeighborIndex::Circular(CircularIndex { scan_out_degree })
            }
            _ => {
                let scan_out_degree =
                    scan_out_degree.unwrap_or(kd_tree::default_scan_out_degree(dimension));
                let leaf_size = leaf_size.unwrap_or(kd_tree::default_leaf_size(dimension));
                let mut index = KDTreeIndex::new(
                    dimension,
                    self.out_start.len() as u32 - 1,
                    scan_out_degree,
                    leaf_size,
                );
                for u in 0..self.out_start.len() as u32 - 1 {
                    let run = self.out_start[u as usize]..self.out_start[u as usize + 1];
                    index.arrange::<T>(u, position(u), &mut self.out_neighbors[run], position);
                }
                NeighborIndex::KDTree(index)
            }
        }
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
