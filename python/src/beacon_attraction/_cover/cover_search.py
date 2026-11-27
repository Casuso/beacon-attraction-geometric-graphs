"""The exact search for a minimum cover of one part (MODEL.md §9, "Cover algorithm", step 5)."""

import time

from beacon_attraction._cover.bits import members
from beacon_attraction._cover.cover_cleanup import CoverCleanup
from beacon_attraction._cover.set_cover import SetCover


class CoverSearch:
    """A minimum cover of one part of a reduced ``SetCover``, by branch and bound.

    Every cover holds a set that covers each element, so the search takes the uncovered element
    covered by the fewest sets and tries each of them in turn. A branch is cut when its sets and a
    lower bound on those it still needs cannot beat the best cover found so far. That starts as
    the greedy cover, pruned and swapped: the fewer its sets, the more branches are cut.
    """

    __slots__ = (
        "_best",
        "_covered",
        "_covered_by",
        "_deadline",
        "_elements",
        "_root_lower_bound",
        "_sets",
        "_time_is_up",
    )

    def __init__(self, set_cover: SetCover, elements: int, sets: int, deadline: float) -> None:
        """``elements``: the part's elements, all still to cover. ``sets``: the candidates that
        cover them. ``deadline``: the ``time.perf_counter()`` value at which the search stops."""
        self._covered = set_cover.covered
        self._covered_by = set_cover.covered_by
        self._elements = elements
        self._sets = sets
        self._deadline = deadline
        self._best: list[int] = []
        self._root_lower_bound = 0
        self._time_is_up = False

    def run(self) -> tuple[list[int], int]:
        """The best cover of the part found, and a lower bound on the size of its minimum cover:
        that size itself, unless the deadline stopped the search first."""
        self._best = self._starting_cover()
        self._root_lower_bound = self._lower_bound(self._elements, self._sets)
        if len(self._best) > self._root_lower_bound:
            self._search(self._elements, self._sets, [])
        if self._time_is_up:
            return self._best, self._root_lower_bound
        return self._best, len(self._best)

    def _search(self, uncovered: int, allowed: int, chosen: list[int]) -> None:
        """Searches the covers that add sets of ``allowed`` to ``chosen``, keeping any that beats
        the best so far. ``uncovered``: the part's elements the chosen sets do not cover."""
        if time.perf_counter() >= self._deadline:
            self._time_is_up = True
            return
        if uncovered == 0:
            if len(chosen) < len(self._best):
                self._best = list(chosen)
            return
        element = min(members(uncovered), key=lambda e: (self._covered_by[e] & allowed).bit_count())
        options = self._covered_by[element] & allowed
        if options == 0:
            return  # this branch left out every set that covers the element
        if len(chosen) + self._lower_bound(uncovered, allowed) >= len(self._best):
            return  # it cannot beat the best cover

        # The sets that cover the most uncovered elements first (the sort is stable, so ties keep
        # ascending numbers). Each later branch leaves out the sets tried before it: the covers
        # with them were searched already.
        remaining = allowed
        for s in sorted(
            members(options), key=lambda s: -(self._covered[s] & uncovered).bit_count()
        ):
            remaining &= ~(1 << s)
            chosen.append(s)
            self._search(uncovered & ~self._covered[s], remaining, chosen)
            chosen.pop()
            if self._time_is_up or len(self._best) == self._root_lower_bound:
                return  # out of time, or the best cover is proven minimum

    def _starting_cover(self) -> list[int]:
        """The greedy cover, pruned and swapped, with the part's sets as the pool and its elements
        as the ones to cover."""
        greedy = self._greedy()
        pool = {s: list(members(self._covered[s] & self._elements)) for s in members(self._sets)}
        cleanup = CoverCleanup(pool, len(self._covered))
        return cleanup.run(greedy)

    def _greedy(self) -> list[int]:
        """The greedy cover of the part: repeatedly the set that covers the most uncovered
        elements, the smallest number on ties."""
        uncovered = self._elements
        cover = []
        while uncovered:
            # max() keeps the first maximum: the smallest number on ties.
            s = max(members(self._sets), key=lambda s: (self._covered[s] & uncovered).bit_count())
            cover.append(s)
            uncovered &= ~self._covered[s]
        return cover

    def _lower_bound(self, uncovered: int, allowed: int) -> int:
        """A lower bound on the number of sets of ``allowed`` that cover ``uncovered``, the larger
        of two. Each uncovered element must be in a set of ``allowed``.

        - Volume: no set covers more uncovered elements than the one that covers the most, so at
          least the uncovered elements divided by that number are needed, rounded up.
        - Packing: elements that share no set need a set each. They are packed greedily, the
          elements covered by the fewest sets first.
        """
        largest_gain = max((self._covered[s] & uncovered).bit_count() for s in members(allowed))
        volume = -(-uncovered.bit_count() // largest_gain)

        packing = 0
        taken = 0  # the sets that cover the elements packed so far
        by_fewest_sets = sorted(
            members(uncovered), key=lambda e: (self._covered_by[e] & allowed).bit_count()
        )
        for element in by_fewest_sets:
            sets = self._covered_by[element] & allowed
            if sets & taken == 0:
                packing += 1
                taken |= sets
        return max(volume, packing)
