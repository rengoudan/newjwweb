using Jw.Cad.Export;
using Jw.Cad.Parsing;
using JwCore;
using JwShapeCommon;

/// <summary>用例的设定（旧版的概念）→ 新版的参数。新版增加设定后在这里对应上。</summary>
static class CaseMapping
{
    public static ParseOptions ToParseOptions(RegressionSettings s, RegressionOptions o, bool auto)
    {
        return new ParseOptions
        {
            IsAutoParse = auto, DodaiBeamCodes = o.DodaiBeamCodes,
            BeamColor = s.Beam, BeamTextColor = s.BeamText, PillarColor = s.Pillar, PillarPenStyle = s.PillarPenStyle,
            PillarRecognition = (PillarDrawingMethod)s.PillarMethod, SplitColor = s.Split, SplitPenStyle = s.SplitPenStyle,
            SplitRecognition = (PillarDrawingMethod)s.SplitMethod, NearSplitMax = s.Near, DownPillarColor = s.DownPillar,
            BraceColor = s.Brace, BraceOrigin = (LianjieParsingMethod)s.BraceMethod, BraceComponent = (LianjieCompentType)s.BraceComponent,
            ExtraHoleColor = s.AddedHole, KPillarType = (KPillarType)s.KType, InferKPillarType = auto,
            MinimalStrategy = o.MinimalStrategy, ExcludeDegenerateRectangles = o.ExcludeDegenerateRectangles,
        };
    }

    public static ExportSettings ToExportSettings(RegressionOptions o)
    {
        return new ExportSettings { HoleDiameter = o.HoleDiameter, CsvYAdjust = o.CsvYAdjust, CsvAllowDecimal = o.CsvAllowDecimal };
    }

    public static RegressionSettings FromTrial(TrialSettings t) => new()
    {
        Beam = t.Beam, Pillar = t.Pillar, PillarMethod = (int)t.PillarMethod, Split = t.Cutting, SplitMethod = (int)t.CuttingMethod,
        DownPillar = t.DownPillar, Brace = t.Lianjie, BraceMethod = (int)t.LianjieMethod, AddedHole = t.AddedHole,
    };

    /// <summary>导出的种类与基准目录里的文件名（null＝每个梁番号一个文件，放在 beam\）。</summary>
    public static readonly (FloorExportKind Kind, string File)[] ExportKinds =
    [
        (FloorExportKind.BeamJw, null), (FloorExportKind.TopPlan, "top.jww"), (FloorExportKind.BottomPlan, "bottom.jww"),
        (FloorExportKind.BracePlan, "brace.jww"), (FloorExportKind.BeamCsv, "beams.csv"),
        (FloorExportKind.KanamonoPlan, "kanamono.jww"),
    ];
}
