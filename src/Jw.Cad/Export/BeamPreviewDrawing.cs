using JwCore;
using JwShapeCommon;
using JwShapeCommon.Model;
using JwwHelper;

namespace Jw.Cad.Export;

/// <summary>梁の単体図の線（旧版 SingleBeamShow の描き方：白・破線はシアン）。</summary>
public sealed record BeamPreviewLine(double X1, double Y1, double X2, double Y2, bool Dashed, string Color);

/// <summary>梁の単体図の円（穴。旧版は黄色）。</summary>
public sealed record BeamPreviewCircle(double X, double Y, double Radius, string Color)
{
    /// <summary>寸法線の端点（塗りつぶした小さい丸）。</summary>
    public bool Filled { get; init; }
}

/// <summary>穴の列にマウスを合わせたときの説明（CSV の X など）。</summary>
public sealed record BeamPreviewTip(double MinX, double MaxX, double MinY, double MaxY, string Text);

/// <summary>梁の単体図の文字（引出線の注記。旧版は白の等幅）。</summary>
public sealed record BeamPreviewText(double X, double Y, string Text)
{
    public string Color { get; init; } = "white";
    /// <summary>文字の大きさ（図の座標）。0 なら図の大きさから決める。</summary>
    public double Size { get; init; }
    public string Anchor { get; init; } = "middle";
    /// <summary>文字の背景（補助線と重なっても読めるように塗る）。0 なら塗らない。</summary>
    public double BackWidth { get; init; }
    public double BackHeight { get; init; }
}

/// <summary>
/// 梁 1 本の単体図と情報（旧版 NewJwBeamForm：梁閲覧の図・CSV・端部・穴数・工区）。
/// 図面座標（Y は上向き）。
/// </summary>
public sealed record BeamPreviewDrawing(
    string BeamCode, string FloorName, double Length, string Ends, int Holes, string GongQu, bool HasCsv, string? Csv,
    IReadOnlyList<BeamPreviewLine> Lines, IReadOnlyList<BeamPreviewCircle> Circles, IReadOnlyList<BeamPreviewText> Texts,
    double MinX, double MinY, double MaxX, double MaxY)
{
    /// <summary>2026年12月6日 穴の手動追加に使う図の寸法と、加工する穴の一覧。</summary>
    public BeamHoleGeometry? HoleGeometry { get; init; }

    /// <summary>穴の列の説明（マウスを合わせると出す）。</summary>
    public IReadOnlyList<BeamPreviewTip> Tips { get; init; } = [];

    /// <summary>寸法を整理して紙に配置した図か（false＝斜めの梁：図のデータをそのまま表示）。</summary>
    public bool IsPaper { get; init; }

    /// <summary>手動追加の穴（HoleCreateFrom.Manual）を持つ梁か。</summary>
    public bool HasManualHole => HoleGeometry?.Holes.Any(h => h.Manual) == true;
}

/// <summary>
/// 梁 1 本の単体図を作る（旧版 JwBeam.DrawToJwwwSingle を SingleBeamShow と同じ範囲で描く）。
/// 旧版 SingleBeamShow が描くのは JwwSen・JwwEnko・JwwSunpou のみなので、それ以外（端部の文字など）は描かない。
/// </summary>
public static class BeamPreviewBuilder
{
    /// <summary>梁が無い、または図が作れないときは null。</summary>
    public static BeamPreviewDrawing? Build(JwProjectSubData floor, string beamId, ExportSettings settings, ParseSettings? parseSettings = null)
    {
        var beam = floor.DataToCanvas(settings, parseSettings).Beams.FirstOrDefault(b => b.Id == beamId);
        if (beam is null) return null;

        var lines = new List<BeamPreviewLine>();
        var circles = new List<BeamPreviewCircle>();
        var texts = new List<BeamPreviewText>();
        var xs = new List<double>();
        var ys = new List<double>();

        foreach (var data in beam.DrawToJwwwSingle())
        {
            switch (data)
            {
                case JwwSen sen:
                    lines.Add(new BeamPreviewLine(sen.m_start_x, sen.m_start_y, sen.m_end_x, sen.m_end_y,
                        sen.m_nPenStyle == 2, sen.m_nPenStyle == 2 ? "cyan" : "white"));
                    AddPoints(xs, ys, sen.m_start_x, sen.m_start_y, sen.m_end_x, sen.m_end_y);
                    break;
                case JwwEnko enko:
                    circles.Add(new BeamPreviewCircle(enko.m_start_x, enko.m_start_y, enko.m_dHankei,
                        // 2026年12月6日 手動追加の穴（線色 ManualPenColor）はマゼンタで区別する
                        enko.m_nPenColor == JwHoleMachining.ManualPenColor ? "magenta" : "yellow"));
                    AddPoints(xs, ys, enko.m_start_x - enko.m_dHankei, enko.m_start_y - enko.m_dHankei,
                        enko.m_start_x + enko.m_dHankei, enko.m_start_y + enko.m_dHankei);
                    break;
                case JwwSunpou sunpou:
                    lines.Add(new BeamPreviewLine(sunpou.m_Sen.m_start_x, sunpou.m_Sen.m_start_y,
                        sunpou.m_Sen.m_end_x, sunpou.m_Sen.m_end_y, false, "cyan"));
                    circles.Add(new BeamPreviewCircle(sunpou.m_Sen.m_start_x, sunpou.m_Sen.m_start_y, 0, "white"));
                    circles.Add(new BeamPreviewCircle(sunpou.m_Sen.m_end_x, sunpou.m_Sen.m_end_y, 0, "white"));
                    texts.Add(new BeamPreviewText(sunpou.m_Moji.m_start_x, sunpou.m_Moji.m_start_y, sunpou.m_Moji.m_string));
                    AddPoints(xs, ys, sunpou.m_Sen.m_start_x, sunpou.m_Sen.m_start_y, sunpou.m_Sen.m_end_x, sunpou.m_Sen.m_end_y);
                    break;
            }
        }

        // 表示範囲は旧版 SingleBeamShow(List<JwwData>) と同じく、図形の外形に 2 の余白
        var minX = xs.Count > 0 ? xs.Min() - 2 : 0;
        var maxX = xs.Count > 0 ? xs.Max() + 2 : 100;
        var minY = ys.Count > 0 ? ys.Min() - 2 : 0;
        var maxY = ys.Count > 0 ? ys.Max() + 2 : 100;

        var drawing = new BeamPreviewDrawing(
            beam.BeamCode ?? "", floor.FloorName ?? "", beam.Length, Ends(beam), beam.Holes.Count, beam.GongQu ?? "",
            beam.HasCsv, beam.HasCsv ? beam.ToProcessCsv(floor.FloorName ?? "", "", 1) : null,
            lines, circles, texts, minX, minY, maxX, maxY)
        {
            HoleGeometry = BeamManualHoles.Geometry(beam),
        };
        // 斜めの梁は寸法を整理できないので、図のデータをそのまま表示する（旧版と同じ）
        return BeamPreviewModel.Create(beam) is { } model ? BeamPreviewLayout.Apply(drawing, model, drawing.HoleGeometry) : drawing;
    }

    private static void AddPoints(List<double> xs, List<double> ys, params double[] values)
    {
        for (var i = 0; i + 1 < values.Length; i += 2)
        {
            xs.Add(values[i]);
            ys.Add(values[i + 1]);
        }
    }

    /// <summary>端部（旧版 NewJwBeamForm の情報：端部がなければ B）。</summary>
    private static string Ends(JwBeam beam) =>
        $"{(beam.HasStartSide ? beam.StartTelosType.ToString() : "B")}–{(beam.HasEndSide ? beam.EndTelosType.ToString() : "B")}";
}
