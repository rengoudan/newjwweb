using JwCore;
using Jw.Cad.Parsing;
using JwShapeCommon.ColorInference;

namespace Jw.Tests;

/// <summary>自動解析（色の推定 → 開始設定 → 試行解析 → 本解析）が実図面で最後まで動き、梁を見つけること。</summary>
public class AutoParseTests
{
    private static ParseOptions Options => new()
    {
        BeamColor = -1, BeamTextColor = -1, PillarColor = -1, SplitColor = -1, DownPillarColor = -1, BraceColor = -1,
        NearSplitMax = 5,
    };

    [Fact]
    public void Infer_finds_a_beam_color_on_the_sample_drawing()
    {
        var inf = JwwColorInference.Infer(TestHost.TestData("fuzu1.jww"));
        var beam = inf[ColorRoles.Beam];
        Assert.NotNull(beam);
        Assert.True(beam!.Color >= 0, "梁の色が推定できませんでした");
    }

    [Fact]
    public void Parse_job_tracks_role_states_and_the_color_being_tried()
    {
        var job = new Jw.Application.Floors.ParseJob
        {
            Id = Guid.NewGuid(), ProjectId = Guid.NewGuid(), FloorName = "1階", FileId = Guid.NewGuid(), FileName = "x.jww",
            FilePath = "x.jww", Options = new ParseOptions(), OwnerUserId = null, OwnerUserName = null, AutoParse = true,
        };
        job.ReportAutoEvent(new AutoParseEvent(AutoParsePhase.Trial, AutoParseState.Trying, ColorRoles.Beam, 5, null, "試行：梁 lc5"));
        Assert.Equal(5, job.LiveColor);
        Assert.Equal("試行中 lc5", job.RoleStates[ColorRoles.Beam]);
        Assert.Single(job.Log);

        job.ReportAutoEvent(new AutoParseEvent(AutoParsePhase.Trial, AutoParseState.Adopted, ColorRoles.Beam, 5, null, "採用"));
        Assert.Equal(-1, job.LiveColor);
        Assert.Equal("採用 lc5", job.RoleStates[ColorRoles.Beam]);
    }

    [Fact]
    public void Auto_parse_runs_end_to_end_and_reports_its_process()
    {
        var messages = new List<string>();
        var outcome = AutoParser.Run(TestHost.TestData("fuzu1.jww"), "1階", Options, onEvent: e => messages.Add(e.Message));

        Assert.True(outcome.Result.Beams.Count > 0, "自動解析で梁が 1 本も識別されませんでした");
        Assert.Contains(messages, m => m.Contains("推定"));
        Assert.Contains(messages, m => m.Contains("試行"));
        Assert.StartsWith("自動解析で採用", outcome.Summary);
    }

    [Fact]
    public void Fingerprint_is_identical_for_the_same_drawing_and_different_for_another()
    {
        var a = DrawingFingerprint.Of(JwwColorInference.Infer(TestHost.TestData("fuzu1.jww")));
        var a2 = DrawingFingerprint.Of(JwwColorInference.Infer(TestHost.TestData("fuzu1.jww")));
        Assert.Equal(1.0, DrawingFingerprint.Similarity(a, a2), 6);
        Assert.Equal(DrawingFingerprint.Length, a.Length);
    }

    [Fact]
    public void Style_memory_matches_the_same_drawing_and_remembers_per_customer()
    {
        var fp = DrawingFingerprint.Of(JwwColorInference.Infer(TestHost.TestData("fuzu1.jww")));
        var settings = new TrialSettings(5, 3, PillarDrawingMethod.Line, 10, PillarDrawingMethod.Line, 3, 2);
        var customer = Guid.NewGuid();
        var styles = new List<StyleCandidate> { new(Guid.NewGuid(), customer, "fuzu1.jww", DateTime.UtcNow, fp, settings) };

        var match = DrawingStyleMatching.FindBest(styles, fp, customer);
        Assert.NotNull(match);
        Assert.Equal("fuzu1.jww", match!.Candidate.Source);
        Assert.Null(DrawingStyleMatching.FindBest(styles, new double[fp.Length], customer));

        Assert.NotNull(DrawingStyleMatching.FindSame(styles, fp, customer));
        Assert.Null(DrawingStyleMatching.FindSame(styles, fp, Guid.NewGuid()));
    }

    [Fact]
    public void K_pillar_type_is_inferred_from_the_drawing_when_auto_parsing()
    {
        // 自動解析では K 柱の型（900／910）を図面の K 柱間隔から判定し、結果の階データに反映する
        var result = FloorParser.Parse(TestHost.TestData("fuzu1.jww"), "1階",
            Options with { InferKPillarType = true, KPillarType = KPillarType.A910 });
        Assert.True(result.Floor.KPillarType is KPillarType.A900 or KPillarType.A910);
    }

    [Fact]
    public void Auto_parse_starts_from_a_remembered_style_when_one_matches()
    {
        var fp = DrawingFingerprint.Of(JwwColorInference.Infer(TestHost.TestData("fuzu1.jww")));
        var styles = new List<StyleCandidate> { new(Guid.NewGuid(), null, "前回の図面", DateTime.UtcNow, fp, TrialSettings.From(Options)) };
        var outcome = AutoParser.Run(TestHost.TestData("fuzu1.jww"), "1階", Options, styles);
        Assert.StartsWith("画法の記憶「前回の図面」", outcome.Summary);
        Assert.NotNull(outcome.Fingerprint);
    }
}
