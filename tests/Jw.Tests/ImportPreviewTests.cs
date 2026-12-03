using Jw.Application.Floors;
using Jw.Cad.Parsing;

namespace Jw.Tests;

/// <summary>取り込み画面のプレビュー：保存前の解析結果を、元の図面（下絵）と同じ座標で重ねられること。</summary>
public class ImportPreviewTests
{
    private static ParseOptions Options => new()
    {
        BeamColor = 5, SplitColor = 10, PillarColor = 3, PillarPenStyle = 6, SplitPenStyle = 1, NearSplitMax = 5,
        BeamTextColor = 5, DownPillarColor = 3, BraceColor = 2, BraceOrigin = JwCore.LianjieParsingMethod.OnBeam,
        PillarRecognition = JwCore.PillarDrawingMethod.Shape, SplitRecognition = JwCore.PillarDrawingMethod.Shape,
    };

    [Fact]
    public void Parse_result_scene_lies_on_the_original_drawing()
    {
        var path = TestHost.TestData("fuzu1.jww");
        var r = FloorParser.Parse(path, "1階", Options);
        var sub = r.Floor;
        var scene = FloorSceneService.Build(sub.Scale, sub.Location?.X ?? 0, sub.Location?.Y ?? 0, sub.Width, sub.Height,
            r.Beams, r.Holes, r.Pillars, r.LinkParts, r.Lianjies);

        Assert.Equal(r.Beams.Count, scene.Rects.Count(x => x.Kind == "beam"));
        Assert.Null(scene.Background);

        var stats = JwwColorStats.Read(path);
        var withBg = FloorSceneService.WithBackground(scene, stats);
        Assert.False(string.IsNullOrEmpty(withBg.Background));
        Assert.StartsWith("M", withBg.Background);

        // 梁はすべて元の図面の範囲内にある（解析結果と下絵が同じ座標系）
        var tol = Math.Max(stats.MaxX - stats.MinX, stats.MaxY - stats.MinY) * 0.01;
        foreach (var b in scene.Rects.Where(x => x.Kind == "beam"))
        {
            Assert.InRange(b.X, stats.MinX - tol, stats.MaxX + tol);
            Assert.InRange(b.Y, stats.MinY - tol, stats.MaxY + tol);
        }
        // 表示範囲は解析範囲のまま（下絵を足しても変わらない）
        Assert.Equal((scene.MinX, scene.MinY, scene.MaxX, scene.MaxY), (withBg.MinX, withBg.MinY, withBg.MaxX, withBg.MaxY));
    }
}
