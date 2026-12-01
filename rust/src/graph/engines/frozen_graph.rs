//! The engine of the frozen copies (C#'s `FrozenGraph`).

use std::borrow::Cow;

use super::{ComponentTable, GraphKind, GraphView};
use crate::graph::index_kind::NeighborIndexKind;
use crate::indexes::circular::{self, CircularIndex, sort_in_angular_order};
use crate::indexes::kd_tree::{self, KDTreeIndex};
use crate::indexes::neighbor_index::NeighborIndex;
use crate::indexes::precomputed::PrecomputedIndex;
use crate::numerics::arithmetic::{self, ArithmeticPath, in_query_arithmetic};
use crate::numerics::integer::Integer;
use crate::numerics::precision::Precision;
use crate::parallelism::parallel_loop::{self, MIN_PARALLEL_COUNT};
use crate::parallelism::parallel_options::{Cancelled, NEVER_CANCELLED, ParallelOptions};
use crate::parallelism::parallel_thresholds::ParallelThresholds;

/// The engine of the frozen graphs: `FrozenGeometricGraph` and `FrozenDirectedGeometricGraph`
/// keep their copy here. It is an immutable copy of a mutable graph, with the same vertex ids,
/// exactly as valid as its source and not checked again. Any number of threads can read it at
/// once.
///
/// Storage: coordinates in one flat list of scaled integers (`value × 10^k`). Out-neighbors in
/// compressed sparse row form: every vertex's out-neighbors back to back in one list, and where
/// each vertex's run starts in another. In-neighbors likewise in two more lists, in a directed
/// graph only: an undirected graph's in-neighbors are its out-neighbors. The components, with the
/// vertices reached by all of each, are packed the same way ([`ComponentTable`]).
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
    /// The sizes from which the algorithms run in parallel on this copy: its index's, unless a
    /// test or a benchmark sets others.
    thresholds: ParallelThresholds,
    /// Every vertex, fewest out-neighbors first: the kernel tests' witness order, sorted once.
    vertices_by_out_degree: Vec<u32>,
    /// The components and the vertices reached by all of each, found once: the kernel queries
    /// search none.
    components: ComponentTable,
    /// Tests only: every query computes with the big integer (MODEL.md §8.2).
    reference_mode: bool,
}

impl FrozenGraph {
    /// The components it keeps, which `components()` lends.
    pub(crate) fn component_table(&self) -> &ComponentTable {
        &self.components
    }

    /// A frozen copy of `source`, with the neighbor index of its dimension: the circular order in
    /// 2D, the cone k-d tree from 3D, the linear scan in 1D (MODEL.md §7). Each vertex's
    /// out-neighbors are put in the order the index searches.
    pub(crate) fn new(source: &impl GraphView) -> FrozenGraph {
        FrozenGraph::with_options(source, NeighborIndexKind::Automatic, None, None, None)
            .expect(NEVER_CANCELLED)
    }

    /// Tests only: [`new`](FrozenGraph::new) with the index's scan out-degree and the cone k-d
    /// tree's leaf size given.
    #[cfg(test)]
    pub(crate) fn with_index_parameters(
        source: &impl GraphView,
        scan_out_degree: Option<usize>,
        leaf_size: Option<usize>,
    ) -> FrozenGraph {
        FrozenGraph::with_options(
            source,
            NeighborIndexKind::Automatic,
            None,
            scan_out_degree,
            leaf_size,
        )
        .expect(NEVER_CANCELLED)
    }

    /// A frozen copy of `source` whose steps are found as `index` says: by the index of its
    /// dimension, or precomputed with it. With `parallel`, the vertices' neighbors are arranged,
    /// and the steps precomputed, in parallel, and the token cancels the work. The scan
    /// out-degree and the cone k-d tree's leaf size are their defaults unless given: tests use
    /// small ones, so that most vertices are searched and the trees are deep.
    pub(crate) fn with_options(
        source: &impl GraphView,
        index: NeighborIndexKind,
        parallel: Option<&ParallelOptions>,
        scan_out_degree: Option<usize>,
        leaf_size: Option<usize>,
    ) -> Result<FrozenGraph, Cancelled> {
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
            thresholds: ParallelThresholds::COMPUTED,
            vertices_by_out_degree: Vec::new(),
            // The source's arcs are the copy's, so its components are too.
            components: ComponentTable::new(source),
            reference_mode: false,
        };
        let vertices: Vec<u32> = (0..frozen.vertex_count()).collect();
        frozen.vertices_by_out_degree = frozen.sort_by_out_degree(&vertices);
        frozen.index = in_query_arithmetic!(frozen, T => {
            frozen.arrange::<T>(parallel, scan_out_degree, leaf_size)
        })?;
        // The precomputed steps keep every step of the computing index, which is then dropped.
        if index == NeighborIndexKind::Precomputed {
            frozen.index = NeighborIndex::Precomputed(PrecomputedIndex::build(&frozen, parallel)?);
        }
        frozen.thresholds = frozen.index.thresholds();
        Ok(frozen)
    }

    /// The index of the graph's dimension, after putting each vertex's out-neighbors in the order
    /// it searches, computed in the integer type `T` of the graph's queries. Each vertex arranges
    /// only its own neighbors, so the vertices run in parallel when `parallel` is given.
    fn arrange<T: Integer>(
        &mut self,
        parallel: Option<&ParallelOptions>,
        scan_out_degree: Option<usize>,
        leaf_size: Option<usize>,
    ) -> Result<NeighborIndex, Cancelled> {
        let dimension = self.dimension;
        let coordinates = &self.coordinates;
        let position = |v: u32| &coordinates[v as usize * dimension..(v as usize + 1) * dimension];
        let runs = runs(&self.out_start, &mut self.out_neighbors);
        match dimension {
            1 => Ok(NeighborIndex::Linear),
            2 => {
                // Every run is sorted, scanned or not, so a frozen 2D copy's neighbors are always
                // in angular order.
                let sort = |(u, run): (u32, &mut [u32])| {
                    sort_in_angular_order::<T>(position(u), run, position)
                };
                parallel_loop::map(runs, parallel, MIN_PARALLEL_COUNT, sort)?;
                let scan_out_degree = scan_out_degree.unwrap_or(circular::DEFAULT_SCAN_OUT_DEGREE);
                Ok(NeighborIndex::Circular(CircularIndex { scan_out_degree }))
            }
            _ => {
                let scan_out_degree =
                    scan_out_degree.unwrap_or(kd_tree::default_scan_out_degree(dimension));
                let leaf_size = leaf_size.unwrap_or(kd_tree::default_leaf_size(dimension));
                let arrange = |(u, run): (u32, &mut [u32])| {
                    kd_tree::arrange::<T>(position(u), run, position, scan_out_degree, leaf_size)
                };
                let face_starts =
                    parallel_loop::map(runs, parallel, MIN_PARALLEL_COUNT, arrange)?.concat();
                Ok(NeighborIndex::KDTree(KDTreeIndex::new(
                    dimension,
                    scan_out_degree,
                    leaf_size,
                    face_starts,
                )))
            }
        }
    }

    /// Tests only: makes every query compute with the big integer, the reference the `i128`
    /// path is compared with.
    #[cfg(test)]
    pub(crate) fn set_reference_mode(&mut self, reference: bool) {
        self.reference_mode = reference;
    }

    /// Tests and benchmarks only: other sizes from which the algorithms run in parallel on this
    /// copy, such as small ones, so that the parallel paths run on small graphs.
    #[cfg(any(test, feature = "bench-internals"))]
    pub(crate) fn set_thresholds(&mut self, thresholds: ParallelThresholds) {
        self.thresholds = thresholds;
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

/// Each vertex with its out-neighbors, as a slice of its own of `neighbors`, so that the
/// vertices can change their own runs at the same time.
fn runs<'a>(starts: &[usize], neighbors: &'a mut [u32]) -> Vec<(u32, &'a mut [u32])> {
    let mut runs = Vec::with_capacity(starts.len() - 1);
    let mut rest = neighbors;
    for (u, bounds) in starts.windows(2).enumerate() {
        let (run, after) = std::mem::take(&mut rest).split_at_mut(bounds[1] - bounds[0]);
        runs.push((u as u32, run));
        rest = after;
    }
    runs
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

    fn thresholds(&self) -> ParallelThresholds {
        self.thresholds
    }

    fn vertices_by_out_degree(&self) -> Cow<'_, [u32]> {
        Cow::Borrowed(&self.vertices_by_out_degree)
    }

    fn kept_components(&self) -> Option<&ComponentTable> {
        Some(&self.components)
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
