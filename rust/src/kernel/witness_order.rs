//! The move-to-front order of the kernel's witnesses (MODEL.md §9; C#'s `WitnessOrder`).

/// No witness: before the first, or after the last.
const NONE: u32 = u32::MAX;

/// The order in which the kernel test tries its witnesses: a list of vertex ids, linked through
/// two lists of the graph's size, so that moving a witness to the front costs `O(1)`.
///
/// A witness that eliminates one candidate is likely to eliminate the next ones too (its dead
/// zone is large, MODEL.md §6, result 4), so trying it first saves tests. The order changes how
/// many tests a kernel takes, never the kernel.
#[derive(Clone, Debug)]
pub(crate) struct WitnessOrder {
    first: u32,
    next: Vec<u32>,
    previous: Vec<u32>,
}

impl WitnessOrder {
    /// The list in the order of `witnesses`, whose ids are below `vertex_count`.
    pub(crate) fn new(witnesses: &[u32], vertex_count: u32) -> WitnessOrder {
        let mut next = vec![NONE; vertex_count as usize];
        let mut previous = vec![NONE; vertex_count as usize];
        for pair in witnesses.windows(2) {
            next[pair[0] as usize] = pair[1];
            previous[pair[1] as usize] = pair[0];
        }
        let first = witnesses.first().copied().unwrap_or(NONE);
        WitnessOrder {
            first,
            next,
            previous,
        }
    }

    /// The witnesses, first to last.
    pub(crate) fn witnesses(&self) -> impl Iterator<Item = u32> + '_ {
        std::iter::successors(Some(self.first).filter(|&v| v != NONE), |&v| {
            Some(self.next[v as usize]).filter(|&next| next != NONE)
        })
    }

    /// Moves `witness`, in the list, to the front, keeping the others in their order.
    pub(crate) fn move_to_front(&mut self, witness: u32) {
        if witness == self.first {
            return;
        }
        // Unlink it; it is not first, so it has a previous witness.
        let (previous, next) = (self.previous[witness as usize], self.next[witness as usize]);
        self.next[previous as usize] = next;
        if next != NONE {
            self.previous[next as usize] = previous;
        }
        // Link it before the old first.
        self.previous[witness as usize] = NONE;
        self.next[witness as usize] = self.first;
        self.previous[self.first as usize] = witness;
        self.first = witness;
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_witness_moves_to_the_front_and_the_rest_keep_their_order() {
        let mut order = WitnessOrder::new(&[4, 1, 3, 0], 5);
        assert_eq!(order.witnesses().collect::<Vec<_>>(), [4, 1, 3, 0]);
        order.move_to_front(3);
        assert_eq!(order.witnesses().collect::<Vec<_>>(), [3, 4, 1, 0]);
        order.move_to_front(0);
        assert_eq!(order.witnesses().collect::<Vec<_>>(), [0, 3, 4, 1]);
        order.move_to_front(0);
        assert_eq!(order.witnesses().collect::<Vec<_>>(), [0, 3, 4, 1]);
    }

    #[test]
    fn an_empty_order_has_no_witnesses() {
        assert_eq!(WitnessOrder::new(&[], 3).witnesses().count(), 0);
    }
}
