using Jw.Application.Floors;

namespace Jw.Tests;

/// <summary>工区の色：A～Z は固定の配色、それ以外は旧版 GetHighContrastColor と同じ式で決まる。</summary>
public class GongquColorsTests
{
    [Fact]
    public void Letters_use_the_fixed_palette_regardless_of_case()
    {
        Assert.Equal("#e6194b", GongquColors.Of("A"));
        Assert.Equal(GongquColors.Of("A"), GongquColors.Of("a"));
    }

    [Theory]
    [InlineData("東")]
    [InlineData("1")]
    [InlineData("ｱ")]
    public void Other_names_get_a_valid_colour_instead_of_grey(string name)
    {
        var c = GongquColors.Of(name);
        Assert.Matches("^#[0-9a-f]{6}$", c);
        Assert.NotEqual("#c0c0c0", c);
        Assert.Equal(c, GongquColors.Of(name));
    }
}
