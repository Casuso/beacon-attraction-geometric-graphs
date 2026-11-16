using System.Globalization;
using BeaconAttraction.Numerics;

namespace BeaconAttraction.Tests.Unit.Numerics;

public class PrecisionTests
{
    [Theory]
    [InlineData("0.25", 2, 25)]
    [InlineData("3.5", 2, 350)]
    [InlineData("0.100", 2, 10)]      // trailing zeros beyond k are fine
    [InlineData("-0.75", 2, -75)]
    [InlineData("-0", 0, 0)]
    [InlineData("12", 0, 12)]
    [InlineData("0.0001", 4, 1)]
    public void Decimal_IsScaledExactly(string text, int k, long expected)
    {
        var value = decimal.Parse(text, CultureInfo.InvariantCulture);

        Assert.Equal(ScaleResult.Ok, Precision.Create(k).TryScale(value, out var scaled));
        Assert.Equal((Int128)expected, scaled);
    }

    [Theory]
    [InlineData("0.125", 2)]
    [InlineData("0.25", 1)]
    [InlineData("1.5", 0)]
    public void Decimal_WithTooManyDecimals_IsRejected(string text, int k)
    {
        var value = decimal.Parse(text, CultureInfo.InvariantCulture);

        Assert.Equal(ScaleResult.TooManyDecimals, Precision.Create(k).TryScale(value, out _));
    }

    [Fact]
    public void Decimal_OverLimit_WithManyDecimals()
    {
        // 1e10 · 10^28 = 1e38 > 2^126 − 1.
        Assert.Equal(ScaleResult.OverLimit, Precision.Create(28).TryScale(10_000_000_000m, out _));
        Assert.Equal(ScaleResult.Ok, Precision.Create(28).TryScale(1_000_000_000m, out _));
    }

    [Theory]
    [InlineData("0.25", 2)]
    [InlineData("-3.5", 2)]
    [InlineData("0", 0)]
    [InlineData("-0.0001", 4)]
    [InlineData("79228162514264337593543950335", 0)]   // decimal.MaxValue
    [InlineData("1000000000", 28)]                     // stored as 10^37: needs its zeros dropped
    [InlineData("0.0000000000000000000000000001", 28)]
    public void ToDecimal_IsTheExactInverseOfTryScale(string text, int k)
    {
        var p = Precision.Create(k);
        var value = decimal.Parse(text, CultureInfo.InvariantCulture);

        Assert.Equal(ScaleResult.Ok, p.TryScale(value, out var scaled));
        Assert.Equal(value, p.ToDecimal(scaled));
    }

    [Fact]
    public void ToDecimal_DropsTrailingZeros()
    {
        var p = Precision.Create(2);
        p.TryScale(0.10m, out var scaled);

        Assert.Equal("0.1", p.ToDecimal(scaled).ToString(CultureInfo.InvariantCulture));
        Assert.Equal("3", p.ToDecimal(300).ToString(CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(29)]
    public void Create_OutsideTheRange_Throws(int k)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Precision.Create(k));
    }

    [Fact]
    public void Limit_Is2To126Minus1()
    {
        Assert.Equal(Int128.MaxValue >> 1, Precision.Limit);
    }
}
