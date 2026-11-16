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
    public void Double_GoesThroughDecimal_With15SignificantDigits()
    {
        var p = Precision.Create(1);

        Assert.Equal(ScaleResult.Ok, p.TryScale(0.1, out var a));
        Assert.Equal((Int128)1, a);

        // 0.1 + 0.2 is 0.30000000000000004 in binary floating point; 15 digits give 0.3.
        Assert.Equal(ScaleResult.Ok, p.TryScale(0.1 + 0.2, out var b));
        Assert.Equal((Int128)3, b);
    }

    [Fact]
    public void Float_GoesThroughDecimal_With7SignificantDigits()
    {
        Assert.Equal(ScaleResult.Ok, Precision.Create(1).TryScale(0.1f, out var scaled));
        Assert.Equal((Int128)1, scaled);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Double_NotFinite_IsRejected(double value)
    {
        Assert.Equal(ScaleResult.NotFinite, Precision.Create(2).TryScale(value, out _));
    }

    [Fact]
    public void Float_NotFinite_IsRejected()
    {
        Assert.Equal(ScaleResult.NotFinite, Precision.Create(2).TryScale(float.NaN, out _));
    }

    [Fact]
    public void Double_BeyondDecimalRange_IsOverLimit()
    {
        Assert.Equal(ScaleResult.OverLimit, Precision.Create(0).TryScale(1e30, out _));
    }

    [Fact]
    public void Long_IsScaled()
    {
        Assert.Equal(ScaleResult.Ok, Precision.Create(3).TryScale(-42L, out var scaled));
        Assert.Equal((Int128)(-42_000), scaled);
    }

    [Fact]
    public void Int_IsScaled()
    {
        Assert.Equal(ScaleResult.Ok, Precision.Create(2).TryScale(int.MinValue, out var scaled));
        Assert.Equal((Int128)int.MinValue * 100, scaled);
    }

    [Fact]
    public void GenericEntryPoint_ForwardsToEachOverload()
    {
        var p = Precision.Create(1);

        Assert.Equal(ScaleResult.Ok, p.TryScale<decimal>(0.5m, out var a));
        Assert.Equal(ScaleResult.Ok, p.TryScale<double>(0.1 + 0.2, out var b));    // 15 digits: 0.3
        Assert.Equal(ScaleResult.Ok, p.TryScale<float>(0.1f, out var c));
        Assert.Equal(ScaleResult.Ok, p.TryScale<long>(-4L, out var d));
        Assert.Equal(ScaleResult.Ok, p.TryScale<int>(7, out var e));
        Assert.Equal(ScaleResult.TooManyDecimals, p.TryScale<decimal>(0.25m, out _));
        Assert.Equal([(Int128)5, 3, 1, -40, 70], [a, b, c, d, e]);
        Assert.Throws<NotSupportedException>(() => p.TryScale<short>(1, out _));
    }

    [Fact]
    public void Long_AtTheLimitEdge()
    {
        // long.MaxValue ≈ 9.2e18. With k = 18: 9.2e36 < 2^126 − 1 ≈ 8.5e37.
        Assert.Equal(ScaleResult.Ok, Precision.Create(18).TryScale(long.MaxValue, out _));

        // With k = 19: 9.2e37 > 8.5e37.
        Assert.Equal(ScaleResult.OverLimit, Precision.Create(19).TryScale(long.MaxValue, out _));
        Assert.Equal(ScaleResult.OverLimit, Precision.Create(19).TryScale(long.MinValue, out _));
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
