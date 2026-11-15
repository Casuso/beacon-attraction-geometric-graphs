using System.Numerics;
using BeaconAttraction.Numerics;

namespace BeaconAttraction.Tests.Unit.Numerics;

/// <summary>The worked examples of MODEL.md §5 and the explainer.</summary>
public class PredicateTests
{
    private static readonly Int128[] _g = [4, 3];
    private static readonly Int128[] _towardV1 = [3, 0];
    private static readonly Int128[] _towardV4 = [2, 2];

    [Fact]
    public void P1_Example1()
    {
        Assert.Equal((Int128)12, Predicates.Dot<Int128>(_towardV1, _g));
        Assert.Equal((Int128)14, Predicates.Dot<Int128>(_towardV4, _g));
        Assert.True(Predicates.P1<Int128>(_towardV1, _g));
        Assert.False(Predicates.P1<Int128>([-4, -3], _g));   // straight away from the beacon
        Assert.False(Predicates.P1<Int128>([-3, 4], _g));    // perpendicular: rate zero (R3)
    }

    [Fact]
    public void P2_Example1_BothForms_SayV4IsSteeper()
    {
        // Cosine: 14²·9 = 1764 > 12²·8 = 1152.
        Assert.Equal(1, Predicates.P2Cosine<Int128>(_towardV4, _towardV1, _g));
        Assert.Equal(-1, Predicates.P2Cosine<Int128>(_towardV1, _towardV4, _g));

        // Tangent: |r × g|·(other r·g): 2·12 = 24 < 9·14 = 126.
        Assert.Equal(1, Predicates.P2Tangent<Int128>(2, 2, 3, 0, 4, 3));
        Assert.Equal(-1, Predicates.P2Tangent<Int128>(3, 0, 2, 2, 4, 3));
    }

    [Fact]
    public void P2_ExactTie_IsZero_InBothForms()
    {
        // The decimal tie of the explainer, scaled by 10: g = (3,4), r1 = (7,1), r2 = (−1,7).
        Assert.Equal(0, Predicates.P2Cosine<Int128>([7, 1], [-1, 7], [3, 4]));
        Assert.Equal(0, Predicates.P2Tangent<Int128>(7, 1, -1, 7, 3, 4));
    }

    [Fact]
    public void P2_SameRay_IsATie()
    {
        // Why M2 forbids a vertex inside an edge: (2,0) and (4,0) toward g = (4,0).
        Assert.Equal(0, Predicates.P2Cosine<Int128>([2, 0], [4, 0], [4, 0]));
    }

    [Fact]
    public void P2_WithoutP1_Throws()
    {
        Assert.Throws<ArgumentException>(() => Predicates.P2Cosine<Int128>([-1, 0], [1, 1], [1, 0]));
        Assert.Throws<ArgumentException>(() => Predicates.P2Tangent<Int128>(1, 1, 0, 1, 1, 0));
    }

    [Theory]
    [InlineData(6, 2, "ReachV")]    // b1 = (6,2): n = 24 ≥ m = 16
    [InlineData(1, 3, "Interior")]  // b2 = (1,3): n = 4, dead point (1,0)
    [InlineData(4, 3, "ReachV")]    // b4 = (4,3): n = m = 16, exactly at the boundary (R9)
    [InlineData(0, 5, "ReachU")]    // n = 0
    [InlineData(-2, 1, "ReachU")]   // n < 0
    public void P3_Example3_EdgeFrom00To40(int bx, int by, string expected)
    {
        Int128[] r = [4, 0];
        Int128[] s = [bx, by];
        var n = Predicates.Dot<Int128>(s, r);
        var m = Predicates.Dot<Int128>(r, r);

        Assert.Equal(expected, Predicates.P3(n, m).ToString());
    }

    [Fact]
    public void P3_ZeroLengthEdge_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Predicates.P3<Int128>(1, 0));
    }

    [Fact]
    public void Int128_Overflow_Throws_InsteadOfWrapping()
    {
        // Components of 2^63 square to 2^126 each; their sum 2^127 overflows Int128.
        var big = (Int128)1 << 63;
        Int128[] v = [big, big];

        Assert.Throws<OverflowException>(() => Predicates.Dot<Int128>(v, v));
        Assert.Equal(BigInteger.One << 127, Predicates.Dot<BigInteger>([(BigInteger)big, (BigInteger)big], [(BigInteger)big, (BigInteger)big]));
    }
}
