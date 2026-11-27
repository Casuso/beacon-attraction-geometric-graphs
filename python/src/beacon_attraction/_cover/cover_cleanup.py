"""The prune and the swaps of a set cover (MODEL.md §9, "Greedy cover algorithm", steps 5 and 6)."""

from collections import defaultdict
from collections.abc import Mapping, Sequence


class CoverCleanup:
    """The prune and the swaps of a set cover: the sets that the others make redundant leave the
    cover, last chosen first, and a set of the pool that makes two or more sets of the cover
    redundant replaces them, until no set of the pool does. The greedy cover cleans up its
    rounds' cover this way (``GreedySetCover``), and the exact search its starting cover
    (``CoverSearch``).

    It keeps, for each element, the sets of the cover that cover it, and for each set of the
    cover, how many elements it covers alone. A set is redundant when it covers none alone, and a
    set of the pool can only replace the sets whose elements covered alone it holds, so most sets
    of the pool are ruled out by reading those counts, without touching the cover.
    """

    __slots__ = ("_cover", "_covered_alone", "_covering_sets", "_pool")

    def __init__(self, pool: Mapping[int, Sequence[int]], count: int) -> None:
        """``pool``: the sets a cover may use, each with the elements it covers; the swaps walk
        them in ascending order. ``count``: the sets and the elements are numbered below it."""
        self._pool = pool
        self._cover: set[int] = set()
        self._covering_sets: defaultdict[int, list[int]] = defaultdict(list)
        """``_covering_sets[element]``: the sets of the cover that cover the element, a list made
        when first needed."""
        self._covered_alone = [0] * count
        """``_covered_alone[set]``, for a set of the cover: how many elements it covers that no
        other set of the cover covers. The set is redundant when there are none."""

    def run(self, chosen: Sequence[int]) -> list[int]:
        """The cover ``chosen``, sets of the pool in the order they were chosen, pruned and then
        swapped. Returns its sets, ascending."""
        for s in chosen:
            self._add_to_cover(s)
        self._prune(chosen)
        self._swap()
        return sorted(self._cover)

    def _prune(self, chosen: Sequence[int]) -> None:
        """Removes each chosen set whose elements the other sets left all cover, from the last
        chosen to the first (step 5)."""
        for s in reversed(chosen):
            if self._is_redundant(s):
                self._remove_from_cover(s)

    def _swap(self) -> None:
        """Walks the pool by set number, trying to swap each set outside the cover for two or
        more sets of it, and walks it again until a walk swaps nothing (step 6). Each swap makes
        the cover smaller, so the walks end."""
        pool = sorted(self._pool)
        swapped = True
        while swapped:
            swapped = False
            for s in pool:
                if s not in self._cover and self._try_swap(s):
                    swapped = True

    def _try_swap(self, s: int) -> bool:
        """Swaps set ``s``, outside the cover, for two or more sets of it, if it can: it joins the
        cover, and the sets it makes redundant leave it, by set number. Fewer than two leaving
        would not make the cover smaller, so then nothing changes. Returns whether the swap was
        made.

        MODEL.md walks every set of the cover that shares an element with ``s``. This walk skips
        the sets that cannot become redundant, so the result is the same:

        - no set of the cover is redundant before ``s`` joins: the prune and each swap see to
          that;
        - once it joins, a set of the cover is redundant if ``s`` holds every element that the
          set covered alone (``_replaceable``);
        - a set leaving the cover never makes another one redundant.

        So only the replaceable sets are walked, and with fewer than two the cover is not touched.
        """
        replaceable = self._replaceable(s)
        if len(replaceable) < 2:
            return False

        self._add_to_cover(s)
        removed = []
        for other in replaceable:
            if self._is_redundant(other):
                self._remove_from_cover(other)
                removed.append(other)

        if len(removed) < 2:
            for other in removed:
                self._add_to_cover(other)
            self._remove_from_cover(s)
            return False
        return True

    def _replaceable(self, s: int) -> list[int]:
        """The sets of the cover whose elements covered alone are all elements of set ``s``,
        ascending: those that ``s`` joining the cover makes redundant."""
        # For each set of the cover, how many of its elements covered alone ``s`` holds.
        held: dict[int, int] = {}
        for element in self._pool[s]:
            covering = self._covering_sets[element]
            if len(covering) == 1:
                held[covering[0]] = held.get(covering[0], 0) + 1
        return sorted(other for other, count in held.items() if count == self._covered_alone[other])

    def _is_redundant(self, s: int) -> bool:
        """Whether every element of set ``s``, a set of the cover, is covered by another set of
        the cover too."""
        return self._covered_alone[s] == 0

    def _add_to_cover(self, s: int) -> None:
        """Adds set ``s`` to the cover: an element that one set covered alone is now shared."""
        self._cover.add(s)
        for element in self._pool[s]:
            covering = self._covering_sets[element]
            if len(covering) == 1:
                self._covered_alone[covering[0]] -= 1
            covering.append(s)
            if len(covering) == 1:
                self._covered_alone[s] += 1

    def _remove_from_cover(self, s: int) -> None:
        """Removes set ``s`` from the cover: an element that it shared with one other set is now
        covered by that set alone."""
        self._cover.remove(s)
        for element in self._pool[s]:
            covering = self._covering_sets[element]
            covering.remove(s)
            if len(covering) == 1:
                self._covered_alone[covering[0]] += 1
        self._covered_alone[s] = 0
