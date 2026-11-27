"""A graph's fixed precision (MODEL.md §8.1, §8.3): coordinates in, scaled integers inside, and
exact numbers out.

Every coordinate has at most ``k`` decimals and is stored as the integer ``value × 10ᵏ``. Every
decision is made on those integers. A vertex coordinate comes back as a ``Decimal``, exactly,
and a dead point as ``Fraction``s, exactly.
"""

from collections.abc import Sequence
from decimal import Decimal
from fractions import Fraction

type Coordinate = int | Decimal | str | float
"""What a caller may give as a coordinate (MODEL.md §8.3)."""

MAX_DECIMALS = 28
"""The most decimals a graph may have, as in every implementation (MODEL.md §8.1)."""


class Precision:
    """The fixed number of decimals ``k`` of a graph, and the conversions it implies."""

    __slots__ = ("_decimals", "_scale")

    def __init__(self, decimals: int) -> None:
        if isinstance(decimals, bool) or not isinstance(decimals, int):
            raise TypeError(f"decimals must be an int, not {type(decimals).__name__}.")
        if not 0 <= decimals <= MAX_DECIMALS:
            raise ValueError(f"decimals must be between 0 and {MAX_DECIMALS}, not {decimals}.")
        self._decimals = decimals
        self._scale = 10**decimals

    @property
    def decimals(self) -> int:
        """``k``: the number of decimals every coordinate may have."""
        return self._decimals

    def scale(self, value: Coordinate) -> int | None:
        """``value × 10ᵏ``, or ``None`` when ``value`` has more than ``k`` decimals.

        Accepts an ``int``, a ``Decimal``, a ``str`` holding a decimal number, or a ``float``,
        read as ``Decimal(repr(value))``: ``0.1`` is the number as written, not its binary
        expansion. ``bool`` is rejected, though Python counts it as an integer.
        """
        number = _to_decimal(value)
        sign, digits, exponent = number.as_tuple()
        if not isinstance(exponent, int):
            raise ValueError(f"A coordinate must be a finite number, not {value!r}.")
        magnitude = int("".join(map(str, digits))) if digits else 0
        shift = exponent + self._decimals  # value × 10ᵏ = magnitude × 10^shift
        scaled: int
        if shift >= 0:
            scaled = magnitude * 10**shift
        else:
            scaled, remainder = divmod(magnitude, 10**-shift)
            if remainder != 0:
                return None  # more than k decimals
        return -scaled if sign else scaled

    def to_decimal(self, scaled: int) -> Decimal:
        """The coordinate ``scaled / 10ᵏ`` in original units, exactly, with ``k`` decimals."""
        return Decimal(f"{scaled}E-{self._decimals}")

    def to_fractions(self, numerators: Sequence[int], denominator: int) -> tuple[Fraction, ...]:
        """The point ``numerators / (denominator · 10ᵏ)`` in original units, exactly: how a dead
        point is reported (MODEL.md §5, P3)."""
        return tuple(Fraction(numerator, denominator * self._scale) for numerator in numerators)


def _to_decimal(value: Coordinate) -> Decimal:
    """``value`` as an exact ``Decimal``, or a ``TypeError`` for a type that is not a coordinate."""
    if isinstance(value, bool):
        raise TypeError("A coordinate cannot be a bool.")
    if isinstance(value, Decimal):
        return value
    if isinstance(value, int):
        return Decimal(value)
    if isinstance(value, float):
        return Decimal(repr(value))
    if isinstance(value, str):
        try:
            return Decimal(value.strip())
        except ArithmeticError:
            raise ValueError(f"Not a decimal number: {value!r}.") from None
    raise TypeError(
        f"A coordinate must be an int, Decimal, str or float, not {type(value).__name__}."
    )
