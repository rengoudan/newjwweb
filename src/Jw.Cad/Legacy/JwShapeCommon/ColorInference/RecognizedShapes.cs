using JwCore;

namespace JwShapeCommon.ColorInference;

/// <summary>軸に平行な矩形（図面座標）。</summary>
public readonly record struct ShapeRect(double X1, double Y1, double X2, double Y2)
{
    public bool Contains(double x, double y, double tol) => x >= X1 - tol && x <= X2 + tol && y >= Y1 - tol && y <= Y2 + tol;
    public double Area => (X2 - X1) * (Y2 - Y1);
}

/// <summary>2026年12月1日 梁 1 本の情報（表示用）。長さ・幅は mm。端部は G/B/BG など。</summary>
public sealed record BeamInfo(string Code, double LengthMm, int WidthMm, string Start, string End, bool IsChild, bool Horizontal,
                              bool MissingEndHole, bool DroppedGExtra, bool LianjieBlocked, string DroppedAt)
{
    public bool NeedsCheck => DroppedGExtra || LianjieBlocked || MissingEndHole;
}

/// <summary>2026年12月1日 要確認・注意の 1 項目と対象の梁（RecognizedShapes.BeamInfos の番号）。</summary>
public sealed record ShapeWarning(string Kind, string Message, int[] Beams);

/// <summary>
/// 2026年12月1日 梁の芯芯寸法 1 つ（解析画面の寸法と同じ：GridDimension.SplitLayers）。
/// Horizontal＝水平梁の寸法（X 方向。A, B は X）、そうでなければ垂直梁の寸法（Y 方向。A, B は Y）。
/// High＝図の上側（水平）・右側（垂直）、そうでなければ下側・左側。Layer＝図から数えた段（0 が内側）。
/// </summary>
public sealed record DimensionSpan(bool Horizontal, bool High, int Layer, double A, double B, string Text);

/// <summary>
/// 2026年12月1日 1 回の解析で識別できた図形（自動解析の過程の表示用。図面座標）。
/// 色で強調するだけでは「同じ色のどの線が梁になったか」が分からないので、試行の解析結果から図形をそのまま取り出す。
/// 解析の途中のオブジェクトを UI スレッドへ渡さないよう、座標だけをコピーする。
/// </summary>
public sealed class RecognizedShapes
{
    /// <summary>梁（切断後の子梁と切断されていない梁）。</summary>
    public List<ShapeRect> Beams { get; } = new();

    /// <summary>
    /// 2026年12月1日 梁ごとの情報（Beams と同じ順・同じ数。推定の梁など情報が無い場合は空）。
    /// 解析画面の縮図で梁を指したときの表示と、要確認の梁の位置の表示に使う。
    /// </summary>
    public List<BeamInfo> BeamInfos { get; } = new();

    /// <summary>切断された元の梁（切断梁の生成の表示用）。</summary>
    public List<ShapeRect> ParentBeams { get; } = new();

    /// <summary>要確認・注意（対象の梁は BeamInfos の番号）。</summary>
    public List<ShapeWarning> Warnings { get; } = new();

    /// <summary>梁の芯芯寸法（withDimensions で取り出したときだけ）。</summary>
    public List<DimensionSpan> Dimensions { get; } = new();

    /// <summary>梁 i の芯芯（寸法の強調用。水平梁は X、垂直梁は Y の Start ≦ End）。BeamInfos と同じ順。</summary>
    public List<(double Start, double End)> BeamSpans { get; } = new();
    /// <summary>柱（K柱は 2 つの柱の箱）。</summary>
    public List<ShapeRect> Pillars { get; } = new();
    /// <summary>柱の本数（K柱も 1 本。Pillars は箱の数）。</summary>
    public int PillarCount { get; set; }
    /// <summary>切断の三角形（継手）。</summary>
    public List<CPoint[]> Cuttings { get; } = new();
    /// <summary>下階柱の × の 2 本の線。</summary>
    public List<(CPoint A, CPoint B)> DownPillars { get; } = new();
    /// <summary>連結（取付点から取付点まで）。</summary>
    public List<(CPoint A, CPoint B)> Lianjie { get; } = new();

    /// <summary>用途ごとの件数（表示用）。</summary>
    public int CountOf(string role) => role switch
    {
        ColorRoles.Beam => Beams.Count,
        ColorRoles.Pillar => PillarCount,
        ColorRoles.Cutting => Cuttings.Count,
        ColorRoles.DownPillar => DownPillars.Count / 2,
        ColorRoles.Lianjie => Lianjie.Count,
        _ => 0,
    };

}
