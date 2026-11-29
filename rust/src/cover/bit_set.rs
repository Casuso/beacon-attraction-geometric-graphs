//! A set of small numbers, one bit each (C#'s `BitSet`).

/// A set of the numbers `0` to `capacity − 1`, one bit per number in 64-bit words. The set cover
/// keeps its sets this way, as sets of elements, and its sets of sets too, so an intersection or
/// a count costs `capacity / 64` word operations. It lists its numbers in ascending order.
///
/// The operations that combine two sets read them word by word, so both must have the same
/// capacity.
#[derive(Clone, Debug, PartialEq, Eq)]
pub(crate) struct BitSet {
    capacity: usize,
    words: Vec<u64>,
}

impl BitSet {
    /// An empty set of numbers below `capacity`.
    pub(crate) fn new(capacity: usize) -> BitSet {
        BitSet {
            capacity,
            words: vec![0; capacity.div_ceil(64)],
        }
    }

    /// The set of every number below `capacity`.
    pub(crate) fn all(capacity: usize) -> BitSet {
        let mut set = BitSet::new(capacity);
        for number in 0..capacity {
            set.insert(number);
        }
        set
    }

    /// The numbers the set can hold are below this.
    pub(crate) fn capacity(&self) -> usize {
        self.capacity
    }

    /// How many numbers the set holds.
    pub(crate) fn len(&self) -> usize {
        self.words
            .iter()
            .map(|word| word.count_ones() as usize)
            .sum()
    }

    /// Whether the set holds no number.
    pub(crate) fn is_empty(&self) -> bool {
        self.words.iter().all(|&word| word == 0)
    }

    pub(crate) fn contains(&self, number: usize) -> bool {
        self.words[number / 64] & bit(number) != 0
    }

    /// Adds `number`: `false` if it was already in the set.
    pub(crate) fn insert(&mut self, number: usize) -> bool {
        if self.contains(number) {
            return false;
        }
        self.words[number / 64] |= bit(number);
        true
    }

    /// Removes `number`: `false` if it was not in the set.
    pub(crate) fn remove(&mut self, number: usize) -> bool {
        if !self.contains(number) {
            return false;
        }
        self.words[number / 64] &= !bit(number);
        true
    }

    /// The smallest number of the set, if any.
    pub(crate) fn first(&self) -> Option<usize> {
        self.iter().next()
    }

    /// A new set of the numbers in both this set and `other`.
    pub(crate) fn intersection(&self, other: &BitSet) -> BitSet {
        let words = self
            .words
            .iter()
            .zip(&other.words)
            .map(|(a, b)| a & b)
            .collect();
        BitSet {
            capacity: self.capacity,
            words,
        }
    }

    /// A new set of the numbers in this set but not in `other`.
    pub(crate) fn difference(&self, other: &BitSet) -> BitSet {
        let words = self
            .words
            .iter()
            .zip(&other.words)
            .map(|(a, b)| a & !b)
            .collect();
        BitSet {
            capacity: self.capacity,
            words,
        }
    }

    /// Adds every number of `other`.
    pub(crate) fn union_with(&mut self, other: &BitSet) {
        for (word, other) in self.words.iter_mut().zip(&other.words) {
            *word |= other;
        }
    }

    /// Removes every number of `other`.
    pub(crate) fn except_with(&mut self, other: &BitSet) {
        for (word, other) in self.words.iter_mut().zip(&other.words) {
            *word &= !other;
        }
    }

    /// How many numbers are in both this set and `other`, without building that set.
    pub(crate) fn count_intersection(&self, other: &BitSet) -> usize {
        self.words
            .iter()
            .zip(&other.words)
            .map(|(a, b)| (a & b).count_ones() as usize)
            .sum()
    }

    /// Whether this set and `other` have a number in common.
    pub(crate) fn overlaps(&self, other: &BitSet) -> bool {
        self.words.iter().zip(&other.words).any(|(a, b)| a & b != 0)
    }

    /// Whether every number of this set is in `other`.
    pub(crate) fn is_subset(&self, other: &BitSet) -> bool {
        self.words
            .iter()
            .zip(&other.words)
            .all(|(a, b)| a & !b == 0)
    }

    /// The numbers of the set, ascending.
    pub(crate) fn iter(&self) -> impl Iterator<Item = usize> + '_ {
        self.words.iter().enumerate().flat_map(|(index, &word)| {
            let mut rest = word;
            std::iter::from_fn(move || {
                if rest == 0 {
                    return None;
                }
                let number = index * 64 + rest.trailing_zeros() as usize;
                rest &= rest - 1; // clears the lowest bit set
                Some(number)
            })
        })
    }
}

/// The bit of `number` within its word.
fn bit(number: usize) -> u64 {
    1 << (number % 64)
}

#[cfg(test)]
mod tests {
    use super::*;

    fn set(capacity: usize, numbers: &[usize]) -> BitSet {
        let mut set = BitSet::new(capacity);
        for &number in numbers {
            set.insert(number);
        }
        set
    }

    #[test]
    fn numbers_come_out_ascending_across_words() {
        let s = set(200, &[130, 3, 64, 0, 199]);
        assert_eq!(s.iter().collect::<Vec<_>>(), [0, 3, 64, 130, 199]);
        assert_eq!((s.len(), s.first()), (5, Some(0)));
        assert!(BitSet::new(70).is_empty() && BitSet::new(70).first().is_none());
        assert_eq!(BitSet::all(70).len(), 70);
    }

    #[test]
    fn inserting_and_removing_report_changes() {
        let mut s = BitSet::new(10);
        assert!(s.insert(4) && !s.insert(4));
        assert!(s.contains(4));
        assert!(s.remove(4) && !s.remove(4));
    }

    #[test]
    fn sets_combine_word_by_word() {
        let (a, b) = (set(100, &[1, 2, 70]), set(100, &[2, 70, 99]));
        assert_eq!(a.intersection(&b).iter().collect::<Vec<_>>(), [2, 70]);
        assert_eq!(a.difference(&b).iter().collect::<Vec<_>>(), [1]);
        assert_eq!(a.count_intersection(&b), 2);
        assert!(a.overlaps(&b) && !a.overlaps(&set(100, &[3])));
        assert!(set(100, &[2, 70]).is_subset(&a) && !a.is_subset(&b));
        let mut c = a.clone();
        c.union_with(&b);
        assert_eq!(c.iter().collect::<Vec<_>>(), [1, 2, 70, 99]);
        c.except_with(&a);
        assert_eq!(c.iter().collect::<Vec<_>>(), [99]);
    }
}
