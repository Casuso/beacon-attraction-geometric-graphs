"""The generator of the greedy cover's random draws (MODEL.md §9, "Random draws")."""

_MASK = (1 << 64) - 1


class SplitMix64:
    """SplitMix64 (Steele, Lea and Flood, 2014), every operation modulo 2⁶⁴: every language
    computes the same numbers from the same state, which ``random.Random`` does not promise."""

    __slots__ = ("_state",)

    def __init__(self, state: int) -> None:
        self._state = state & _MASK

    def next(self) -> int:
        """The next 64-bit output."""
        self._state = (self._state + 0x9E3779B97F4A7C15) & _MASK
        z = self._state
        z = ((z ^ (z >> 30)) * 0xBF58476D1CE4E5B9) & _MASK
        z = ((z ^ (z >> 27)) * 0x94D049BB133111EB) & _MASK
        return z ^ (z >> 31)

    def next_below(self, count: int) -> int:
        """A number from 0 to ``count − 1``: the next output modulo ``count``."""
        return self.next() % count
