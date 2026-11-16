using System.Globalization;
using System.Numerics;
using BeaconAttraction.Numerics;

namespace BeaconAttraction.Tests.Unit.Numerics;

public class DeadPointTests
{
    [Fact]
    public void DeadPoint_16Over17()
    {
        // u = (0,0), v = (4,1), b = (1,0): n = 4, m = 17, f = (16, 4) / 17 (MODEL.md §5).
        var f = DeadPoint.Coordinates([0, 0], [4, 1], 4, 17, Precision.Create(0));

        Assert.Equal([0.9411764705882352941176470588m, 0.2352941176470588235294117647m], f);
    }

    [Fact]
    public void DeadPoint_InOriginalUnits_WhenScaled()
    {
        // The same picture with k = 1: (0,0), (0.4,0.1), (0.1,0) are stored as (0,0), (4,1),
        // (1,0), so n = 4 and m = 17 as before, and f = (16, 4) / 170 = (8/85, 2/85).
        var f = DeadPoint.Coordinates([0, 0], [4, 1], 4, 17, Precision.Create(1));

        Assert.Equal([0.0941176470588235294117647059m, 0.0235294117647058823529411765m], f);
    }

    [Fact]
    public void DeadPoint_WithAFiniteDecimalForm_IsExact()
    {
        // Explainer example 4: u = (0,0), v = (4,0), b = (1,3): n = 4, m = 16, f = (1, 0).
        var f = DeadPoint.Coordinates([0, 0], [4, 0], 4, 16, Precision.Create(0));

        Assert.Equal([1m, 0m], f);
        Assert.Equal("1", f[0].ToString(CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData(1, 4, "0.25")]
    [InlineData(-1, 4, "-0.25")]
    [InlineData(1, 3, "0.3333333333333333333333333333")]
    [InlineData(2, 3, "0.6666666666666666666666666667")]
    [InlineData(0, 7, "0")]
    [InlineData(123456789, 1000, "123456.789")]
    public void Fraction_IsRoundedToTheNearestDecimal(long numerator, long denominator, string expected)
    {
        var value = Precision.Create(0).ToDecimal((BigInteger)numerator, denominator);

        Assert.Equal(expected, value.ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Fraction_UsesTheScale()
    {
        // 125 / (4 · 10^2) = 0.3125
        Assert.Equal(0.3125m, Precision.Create(2).ToDecimal((BigInteger)125, 4));
    }
}
