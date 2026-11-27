"""A set cover and its reductions (MODEL.md §9, "Cover algorithm", steps 3 and 4)."""

from beacon_attraction._cover.bits import is_subset, members


class SetCover:
    """A set cover: sets numbered ``0`` to ``n − 1`` over elements numbered ``0`` to ``n − 1``,
    every element in some set. Every set of sets or of elements is a Python ``int`` used as a
    bitset (``bits.py``).

    The reductions come first: they choose the sets every minimum cover needs, and set aside the
    sets and elements a minimum cover can do without. None of them changes the size of a minimum
    cover: the chosen sets with a minimum cover of each part make a minimum cover. What is left
    splits into independent parts, each searched on its own (``CoverSearch``).

    For a component of the graph, set ``i`` is the attracted set of its vertex ``i`` and element
    ``i`` is that vertex (``minimum_covers.py``), but nothing here depends on that.
    """

    __slots__ = ("candidates", "chosen", "covered", "covered_by", "to_cover")

    def __init__(self, covered: list[int]) -> None:
        """The set cover before any reduction: every set is a candidate, every element still to
        cover. ``covered[set]`` holds the elements of each set."""
        n = len(covered)
        self.covered = covered
        """``covered[set]``: the elements the set covers."""
        self.covered_by = [0] * n
        """``covered_by[element]``: the sets that cover the element."""
        for s, elements in enumerate(covered):
            for element in members(elements):
                self.covered_by[element] |= 1 << s
        everything = (1 << n) - 1
        self.candidates = everything
        """The sets a minimum cover can still use."""
        self.to_cover = everything
        """The elements still to cover. An element set aside by the reductions is not in it: any
        cover of the others covers it too."""
        self.chosen: list[int] = []
        """The sets the reductions chose: every minimum cover of what is left needs them."""

    def reduce(self) -> None:
        """Applies the three reductions until none changes anything: forced sets, dominated sets
        and dominated elements."""
        changed = True
        while changed:
            changed = self._choose_forced_sets()
            changed |= self._drop_dominated_sets()
            changed |= self._drop_dominated_elements()

    def parts(self) -> list[tuple[int, int]]:
        """The elements still to cover, in groups that share no candidate set, each with the
        candidates that cover its elements: ``(elements, sets)``. Covering each group with its
        own candidates covers them all, and the groups' minimum covers add up."""
        parts = []
        left = self.to_cover
        while left:
            # A search from one element, through the sets that cover it to the elements they cover.
            start = next(members(left))
            left &= ~(1 << start)
            elements, sets = 1 << start, 0
            stack = [start]
            while stack:
                element = stack.pop()
                for s in members(self.covered_by[element] & self.candidates & ~sets):
                    sets |= 1 << s
                    for other in members(self.covered[s] & left):
                        left &= ~(1 << other)
                        elements |= 1 << other
                        stack.append(other)
            parts.append((elements, sets))
        return parts

    def _choose_forced_sets(self) -> bool:
        """Chooses each set that is the only candidate covering an element still to cover:
        every cover needs it."""
        changed = False
        for element in list(members(self.to_cover)):
            if not self.to_cover >> element & 1:
                continue  # covered by a set chosen in this pass
            sets = self.covered_by[element] & self.candidates
            if sets.bit_count() == 1:
                self._choose(sets.bit_length() - 1)
                changed = True
        return changed

    def _drop_dominated_sets(self) -> bool:
        """Drops each candidate whose elements still to cover another candidate also covers: in
        any cover, the other can take its place, so some minimum cover does without it. Of two
        candidates that cover the same elements, the larger number is dropped."""
        covering_counts = {
            e: (self.covered_by[e] & self.candidates).bit_count() for e in members(self.to_cover)
        }
        changed = False
        for s in list(members(self.candidates)):
            if self._is_dominated_set(s, covering_counts):
                self.candidates &= ~(1 << s)
                changed = True
        return changed

    def _is_dominated_set(self, s: int, covering_counts: dict[int, int]) -> bool:
        """Whether another candidate covers every element still to cover that set ``s`` covers.
        ``covering_counts`` holds the number of candidates covering each element, counted at the
        start of the pass: it only guides the choice below, so it may be out of date."""
        gain = self.covered[s] & self.to_cover
        if gain == 0:
            return True  # it covers nothing still to cover
        # A set that covers all of the gain covers each of its elements, so only the sets that
        # cover one of them need checking: any element would do, and the one with the fewest
        # leaves the fewest.
        element = min(members(gain), key=covering_counts.__getitem__)
        for other in members(self.covered_by[element] & self.candidates):
            if other == s:
                continue
            other_gain = self.covered[other] & self.to_cover
            if is_subset(gain, other_gain) and (
                other_gain.bit_count() > gain.bit_count() or other < s
            ):
                return True
        return False

    def _drop_dominated_elements(self) -> bool:
        """Sets aside each element still to cover whose candidate sets include all those of
        another such element: whatever covers the other covers it. Of two elements covered by
        the same sets, the larger number is set aside."""
        gains = {s: (self.covered[s] & self.to_cover).bit_count() for s in members(self.candidates)}
        changed = False
        for element in list(members(self.to_cover)):
            if not self.to_cover >> element & 1:
                continue  # set aside in this pass
            # An element covered by every set that covers this one is in each of those sets, so
            # only the elements of one need checking: any set would do, and the one with the
            # smallest gain (counted at the start of the pass) leaves the fewest.
            sets = self.covered_by[element] & self.candidates
            smallest = min(members(sets), key=gains.__getitem__)
            for other in list(members(self.covered[smallest] & self.to_cover)):
                if other == element:
                    continue
                other_sets = self.covered_by[other] & self.candidates
                if is_subset(sets, other_sets) and (
                    other_sets.bit_count() > sets.bit_count() or other > element
                ):
                    self.to_cover &= ~(1 << other)
                    changed = True
        return changed

    def _choose(self, s: int) -> None:
        """Puts set ``s`` in the cover: its elements are covered."""
        self.chosen.append(s)
        self.candidates &= ~(1 << s)
        self.to_cover &= ~self.covered[s]
