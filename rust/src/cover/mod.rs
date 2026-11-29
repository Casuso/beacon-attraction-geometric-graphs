//! The covers (MODEL.md §6, "Cover"; §9): sets of beacons that together attract every vertex.
//! The minimum cover is exact, for small graphs; the greedy cover reaches large ones.

pub(crate) mod bit_set;
pub(crate) mod cover_cleanup;
pub(crate) mod cover_search;
pub(crate) mod covers;
pub(crate) mod greedy_covers;
pub(crate) mod greedy_set_cover;
pub(crate) mod minimum_covers;
pub(crate) mod results;
pub(crate) mod set_cover;
pub(crate) mod split_mix_64;

#[cfg(test)]
mod tests;
