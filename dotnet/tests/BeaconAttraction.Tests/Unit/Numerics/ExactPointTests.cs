using BeaconAttraction.Numerics;

namespace BeaconAttraction.Tests.Unit.Numerics;

public class ExactPointTests
{
    [Fact]
    public void DeadPoint_16Over17()
    {
        // u = (0,0), v = (4,1), b = (1,0): n = 4, m = 17, f = (16, 4) / 17 (MODEL.md §5).
        var f = ExactPoint.DeadPoint([0, 0], [4, 1], 4, 17, Precision.Create(0));

        Assert.Equal("16/17", f.CoordinateString(0));
        Assert.Equal("4/17", f.CoordinateString(1));
        Assert.Equal(new[] { 0.9411764705882352941176470588m, 0.2352941176470588235294117647m }, f.ToDecimal());
    }

    [Fact]
    public void DeadPoint_InOriginalUnits_WhenScaled()
    {
        // The same picture with k = 1: u = (0,0), v = (0.4, 0.1), b = (0.1, 0) are stored as
        // (0,0), (4,1), (1,0); n and m are computed on the stored values: n = 4, m = 17.
        var f = ExactPoint.DeadPoint([0, 0], [4, 1], 4, 17, Precision.Create(1));

        Assert.Equal("8/85", f.CoordinateString(0));   // 16/170
        Assert.Equal("2/85", f.CoordinateString(1));   // 4/170
    }

    [Fact]
    public void DeadPoint_WithAFiniteDecimalForm_IsExact()
    {
        // Explainer example 4: u = (0,0), v = (4,0), b = (1,3): n = 4, m = 16, f = (1, 0).
        var f = ExactPoint.DeadPoint([0, 0], [4, 0], 4, 16, Precision.Create(0));

        Assert.Equal("1", f.CoordinateString(0));
        Assert.Equal("0", f.CoordinateString(1));
        Assert.Equal(new[] { 1m, 0m }, f.ToDecimal());
        Assert.Equal("1", f.ToDecimal()[0].ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData(1, 4, "0.25")]
    [InlineData(-1, 4, "-0.25")]
    [InlineData(1, 3, "0.3333333333333333333333333333")]
    [InlineData(2, 3, "0.6666666666666666666666666667")]
    [InlineData(0, 7, "0")]
    [InlineData(123456789, 1000, "123456.789")]
    public void RationalToDecimal(long numerator, long denominator, string expected)
    {
        var value = ExactPoint.RationalToDecimal(numerator, denominator);

        Assert.Equal(expected, value.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }
}
