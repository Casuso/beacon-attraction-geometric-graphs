"""The move-to-front order of the kernel's witnesses (MODEL.md §9)."""

from collections.abc import Iterable


class WitnessOrder:
    """A list of witnesses that moves any of them to the front in ``O(1)``: linked over the
    vertex ids, through a next and a previous vertex for each one.

    A witness that eliminates one candidate is likely to eliminate the next ones too (its dead
    zone is large, MODEL.md §6, result 4), so trying it first saves tests. The order changes how
    many tests a kernel takes, never the kernel.
    """

    __slots__ = ("_first", "_next", "_previous")

    def __init__(self, witnesses: Iterable[int]) -> None:
        self._first = -1
        self._next: dict[int, int] = {}
        self._previous: dict[int, int] = {}
        last = -1
        for witness in witnesses:
            if last < 0:
                self._first = witness
            else:
                self._next[last] = witness
            self._previous[witness] = last
            self._next[witness] = -1
            last = witness

    @property
    def first(self) -> int:
        """The first witness, or -1 when there is none."""
        return self._first

    def next(self, witness: int) -> int:
        """The witness after ``witness``, or -1 after the last."""
        return self._next[witness]

    def move_to_front(self, witness: int) -> None:
        """Moves ``witness`` to the front, keeping the others in their order."""
        if witness == self._first:
            return
        previous, following = self._previous[witness], self._next[witness]
        self._next[previous] = following
        if following >= 0:
            self._previous[following] = previous
        self._next[witness] = self._first
        self._previous[self._first] = witness
        self._previous[witness] = -1
        self._first = witness
