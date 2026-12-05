using Jw.Cad.Export;
using Jw.Cad.Parsing;
using JwShapeCommon;

namespace Jw.Tests;

/// <summary>梁の単体図（旧版 NewJwBeamForm「梁閲覧」）：解析結果の梁から図と CSV が作れること。</summary>
public class BeamPreviewTests
{
    private static ParseOptions Options => new()
    {
        BeamColor = 5, SplitColor = 10, PillarColor = 3, PillarPenStyle = 6, SplitPenStyle = 1, NearSplitMax = 5,
        BeamTextColor = 5, DownPillarColor = 3, BraceColor = 2, BraceOrigin = JwCore.LianjieParsingMethod.OnBeam,
        PillarRecognition = JwCore.PillarDrawingMethod.Shape, SplitRecognition = JwCore.PillarDrawingMethod.Shape,
    };

    [Fact]
    public void Beam_preview_has_drawing_and_csv_for_parsed_beams()
    {
        var parsed = FloorParser.Parse(TestHost.TestData("fuzu1.jww"), "1階", Options);
        var floor = FloorDataBuilder.FromResult(parsed);
        var settings = new ExportSettings { HoleDiameter = 17.5 };

        var beam = parsed.Beams.First();
        var preview = BeamPreviewBuilder.Build(floor, beam.Id, settings, Options.ToSettings());

        Assert.NotNull(preview);
        Assert.Equal(beam.BeamCode, preview!.BeamCode);
        Assert.True(preview.Lines.Count > 0, "梁の外形の線が 1 本もない");
        Assert.True(preview.MaxX > preview.MinX && preview.MaxY > preview.MinY);
        Assert.Equal(beam.HasCsv, preview.Csv is not null);
    }

    /// <summary>2026年12月6日 手動追加の穴：位置を求めて保存した穴が、単体図（マゼンタ）・穴の一覧・CSV に出ること。</summary>
    [Fact]
    public void Manual_hole_appears_in_preview_and_csv()
    {
        var parsed = FloorParser.Parse(TestHost.TestData("fuzu1.jww"), "1階", Options);
        var floor = FloorDataBuilder.FromResult(parsed);
        var settings = new ExportSettings { HoleDiameter = 17.5 };
        var beam = parsed.Beams.Where(b => b.DirectionType == JwCore.BeamDirectionType.Horizontal && b.HasCsv)
            .OrderByDescending(b => b.Length).First();

        var before = BeamPreviewBuilder.Build(floor, beam.Id, settings, Options.ToSettings())!;
        Assert.NotNull(before.HoleGeometry);
        Assert.True(before.HoleGeometry!.CanAdd);
        Assert.False(before.HasManualHole);
        Assert.DoesNotContain(before.Circles, c => c.Color == "magenta");

        // 始芯から 300mm に、中（ウェブ）だけの 4 穴
        var loc = BeamManualHoles.Locate(floor, beam.Id, settings, Options.ToSettings(), 300, 4);
        beam.JwHoles.Add(new JwCore.JwHoleData
        {
            JwBeamDataId = beam.Id, Location = new NetTopologySuite.Geometries.Point(loc.X, loc.Y),
            FirstCreateFrom = JwCore.HoleCreateFrom.Manual, ChangeFrom = JwCore.HoleCreateFrom.Manual,
            HoleType = BeamManualHoles.HoleTypeOf(4), KongNum = 4, HasCenter = true, IsMachining = true,
            Scale = loc.Scale, DirectionType = loc.Direction,
        });

        var after = BeamPreviewBuilder.Build(floor, beam.Id, settings, Options.ToSettings())!;
        Assert.True(after.HasManualHole);
        var g = after.HoleGeometry!;
        var manual = Assert.Single(g.Holes, h => h.Manual);
        Assert.Equal(300, Math.Round((manual.X - g.StartCenterX) * g.MmPerUnit));
        // 4 穴 × ウェブ 1 面 = 円 4 つがマゼンタ
        Assert.Equal(4, after.Circles.Count(c => c.Color == "magenta"));
        Assert.True(after.Csv!.Length > before.Csv!.Length, "CSV に加工穴が増えていない");
    }

    [Fact]
    public void Manual_hole_outside_beam_is_rejected()
    {
        var parsed = FloorParser.Parse(TestHost.TestData("fuzu1.jww"), "1階", Options);
        var floor = FloorDataBuilder.FromResult(parsed);
        var beam = parsed.Beams.First(b => b.DirectionType == JwCore.BeamDirectionType.Horizontal);
        Assert.Throws<InvalidOperationException>(() =>
            BeamManualHoles.Locate(floor, beam.Id, new ExportSettings { HoleDiameter = 17.5 }, Options.ToSettings(), -10, 2));
    }

    [Fact]
    public void Unknown_beam_gives_null()
    {
        var parsed = FloorParser.Parse(TestHost.TestData("fuzu1.jww"), "1階", Options);
        var floor = FloorDataBuilder.FromResult(parsed);
        Assert.Null(BeamPreviewBuilder.Build(floor, "no-such-beam", new ExportSettings { HoleDiameter = 17.5 }, Options.ToSettings()));
    }
}
