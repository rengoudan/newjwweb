using Jw.Cad.Parsing;

namespace Jw.Tests;

/// <summary>色分布の確認（JwwColorStats）：件数と図形が線色ごとに一致すること。</summary>
public class ColorPreviewTests
{
    [Fact]
    public void Counts_and_geometry_agree_per_color()
    {
        var stats = JwwColorStats.Read(TestHost.TestData("fuzu1.jww"));

        Assert.True(stats.Scale > 0);
        Assert.False(stats.IsEmpty);
        var rows = stats.ByColor();
        Assert.NotEmpty(rows);
        Assert.Equal(stats.LineCount, rows.Sum(r => r.Lines));
        Assert.Equal(stats.SolidCount, rows.Sum(r => r.Solids));
        Assert.Equal(stats.TextCount, rows.Sum(r => r.Texts));
        // 件数の多い順
        Assert.Equal(rows.Select(r => r.Total).OrderByDescending(t => t), rows.Select(r => r.Total));

        foreach (var r in rows)
        {
            var g = stats.Geometry.GetValueOrDefault(r.Color);
            Assert.Equal(r.Lines * 4, g?.L.Count ?? 0);
            Assert.Equal(r.Texts * 2, g?.T.Count ?? 0);
        }
    }
}
