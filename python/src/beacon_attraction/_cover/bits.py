"""Python integers as bitsets: the sets of the exact cover's set cover.

Number ``i`` is in the set ``bits`` when bit ``i`` is one. The operators work on whole sets at C
speed: ``a & b`` is the intersection, ``a & ~b`` the difference, ``a | b`` the union, and
``bits.bit_count()`` the size. Only walking the members needs a helper.
"""

from collections.abc import Iterator


def members(bits: int) -> Iterator[int]:
    """The numbers in the set ``bits``, ascending."""
    while bits:
        lowest = bits & -bits
        yield lowest.bit_length() - 1
        bits ^= lowest


def is_subset(bits: int, of: int) -> bool:
    """Whether every number of ``bits`` is in ``of``."""
    return bits & ~of == 0
