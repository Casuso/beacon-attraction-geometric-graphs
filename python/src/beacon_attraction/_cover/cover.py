"""The result of both covers (MODEL.md §6, "Cover"; docs/PYTHON-API.md, "Covers")."""

from collections.abc import Iterable, Iterator
from dataclasses import dataclass


@dataclass(frozen=True, slots=True)
class Cover:
    """Beacons that together attract every vertex, with a proven lower bound on the size of a
    minimum cover. Supports ``len(cover)``, ``b in cover`` and iteration over the beacons.

    ``minimum_cover()`` without a time limit always returns a minimum cover; a greedy cover is
    proven minimum when its large components have one or two beacons each.
    """

    beacons: tuple[int, ...]
    """The beacons, ascending. Every vertex is attracted by at least one of them."""
    lower_bound: int
    """No cover has fewer beacons than this."""

    @classmethod
    def of(cls, beacons: Iterable[int], lower_bound: int) -> Cover:
        """A cover of these beacons, in any order."""
        return cls(tuple(sorted(beacons)), lower_bound)

    @property
    def is_optimal(self) -> bool:
        """Whether the cover is proven minimum: it has ``lower_bound`` beacons."""
        return len(self.beacons) == self.lower_bound

    def __len__(self) -> int:
        return len(self.beacons)

    def __contains__(self, beacon: object) -> bool:
        return beacon in self.beacons

    def __iter__(self) -> Iterator[int]:
        return iter(self.beacons)
