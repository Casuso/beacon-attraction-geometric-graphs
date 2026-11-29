//! The vertex kernel (MODEL.md §6, §9): the vertices that attract every vertex of the graph, or
//! of their component.

pub(crate) mod kernels;
pub(crate) mod witness_order;

#[cfg(test)]
mod tests;
