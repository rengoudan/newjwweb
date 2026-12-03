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

    [Fact]
    public void Unknown_beam_gives_null()
    {
        var parsed = FloorParser.Parse(TestHost.TestData("fuzu1.jww"), "1階", Options);
        var floor = FloorDataBuilder.FromResult(parsed);
        Assert.Null(BeamPreviewBuilder.Build(floor, "no-such-beam", new ExportSettings { HoleDiameter = 17.5 }, Options.ToSettings()));
    }
}
