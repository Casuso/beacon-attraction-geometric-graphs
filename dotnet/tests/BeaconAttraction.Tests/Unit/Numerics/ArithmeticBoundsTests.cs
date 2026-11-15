using BeaconAttraction.Numerics;

namespace BeaconAttraction.Tests.Unit.Numerics;

public class ArithmeticBoundsTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(255, 8)]
    [InlineData(256, 9)]
    public void BitLength(long value, int expected)
    {
        Assert.Equal(expected, ArithmeticBounds.BitLength(value));
    }

    [Theory]
    [InlineData(2, 31, "Int128")]    // tangent form: 4b + 2 = 126
    [InlineData(2, 32, "BigInteger")]
    [InlineData(3, 20, "Int128")]    // cosine form: 27 · 2^120 ≤ 2^127
    [InlineData(3, 21, "BigInteger")]
    [InlineData(5, 20, "Int128")]    // 125 · 2^120 ≤ 2^127
    [InlineData(6, 20, "BigInteger")] // 216 · 2^120 > 2^127
    [InlineData(6, 19, "Int128")]
    [InlineData(1, 21, "Int128")]
    public void Choose_FollowsTheBounds(int dimension, int bits, string expected)
    {
        Assert.Equal(expected, ArithmeticBounds.Choose(bits, dimension, reference: false).ToString());
    }

    [Fact]
    public void Choose_ReferenceMode_IsAlwaysBigInteger()
    {
        Assert.Equal(ArithmeticPath.BigInteger, ArithmeticBounds.Choose(1, 2, reference: true));
    }

    [Fact]
    public void Example_Coordinates_UpToAMillion_WithTwoDecimals()
    {
        // ±1,000,000.00 with k = 2: differences up to 2·10^8, which needs 28 bits.
        var bits = ArithmeticBounds.BitLength(200_000_000);

        Assert.Equal(28, bits);
        Assert.Equal(ArithmeticPath.Int128, ArithmeticBounds.Choose(bits, 2, reference: false));
        Assert.Equal(ArithmeticPath.BigInteger, ArithmeticBounds.Choose(bits, 3, reference: false));
    }
}
