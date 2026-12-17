using Xunit;

namespace MmcssTweaker.Core.Tests;

public class InputTests
{
    [Theory]
    [InlineData("-1")]
    [InlineData("4294967296")]
    [InlineData("4x")]
    [InlineData("8")]
    public void RejectsInvalidInput(string text) =>
        Assert.Throws<FormatException>(() => new Field(Area.SystemProfile, "Sample", 1, 7).Parse(text));

    [Fact]
    public void BlankIsDistinctFromZero()
    {
        Field field = new(Area.SystemProfile, "Sample");
        Assert.True(field.Parse("").Missing);
        Assert.Equal(0u, field.Parse("0").Number);
    }

    [Fact]
    public void HexRoundTripsUnsignedValues()
    {
        Field field = new(Area.SystemProfile, "Sample", Hex: true);
        Assert.Equal("FFFFFFFF", field.Format(field.Parse("ffffffff")));
        Assert.Throws<FormatException>(() => field.Parse("hello"));
    }
}
