using System.Numerics;
using BeaconAttraction.Numerics;

namespace BeaconAttraction.Tests.Unit.Numerics;

public class VectorMathTests
{
    [Fact]
    public void Dot_Int128_Overflow_Throws_InsteadOfWrapping()
    {
        // Components of 2^63 square to 2^126 each; their sum 2^127 overflows Int128.
        var big = (Int128)1 << 63;
        Int128[] v = [big, big];

        Assert.Throws<OverflowException>(() => VectorMath.Dot<Int128>(v, v));
        Assert.Equal(BigInteger.One << 127, VectorMath.Dot<BigInteger>([(BigInteger)big, (BigInteger)big], [(BigInteger)big, (BigInteger)big]));
    }

    /// <summary>MODEL.md §7 example: <c>(3, 0) × (4, 3) = 9</c>, so <c>(4, 3)</c> is counterclockwise from <c>(3, 0)</c>.</summary>
    [Fact]
    public void Cross_IsPositive_WhenRightIsCounterclockwise()
    {
        Assert.Equal((Int128)9, VectorMath.Cross<Int128>(3, 0, 4, 3));
        Assert.Equal((Int128)(-9), VectorMath.Cross<Int128>(4, 3, 3, 0));
        Assert.Equal((Int128)0, VectorMath.Cross<Int128>(2, 2, 3, 3));
    }

    [Fact]
    public void Direction_IsEndMinusStart()
    {
        Int128[] u = [1, 5];
        Int128[] v = [4, 1];
        var uv = new Int128[2];

        VectorMath.Direction(u, v, uv);

        Assert.Equal([3, -4], uv);
    }

    /// <summary>The extreme stored coordinates (MODEL.md §8.2) differ by 2^127 − 2, which still fits in Int128.</summary>
    [Fact]
    public void Direction_OfExtremeCoordinates_FitsAndConvertsExactly()
    {
        var limit = (Int128.One << 126) - 1;
        Int128[] start = [-limit];
        Int128[] end = [limit];
        var wide = new BigInteger[1];
        var narrow = new Int128[1];

        VectorMath.Direction(start, end, wide);
        VectorMath.Direction(start, end, narrow);

        Assert.Equal((BigInteger.One << 127) - 2, wide[0]);
        Assert.Equal(Int128.MaxValue - 1, narrow[0]);
    }
}
