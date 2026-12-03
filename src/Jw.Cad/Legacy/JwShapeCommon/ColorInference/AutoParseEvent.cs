namespace JwShapeCommon.ColorInference;

/// <summary>自動解析の段階。</summary>
public enum AutoParsePhase { Read, Infer, Trial }

/// <summary>出来事の種類。</summary>
public enum AutoParseState
{
    /// <summary>説明だけ（色の強調は変えない）。</summary>
    Info,
    /// <summary>この色を試している（一時的に強調する）。</summary>
    Trying,
    /// <summary>試した結果（Message に件数）。</summary>
    Result,
    /// <summary>この用途にこの色を採用した。</summary>
    Adopted,
    /// <summary>この用途は見つからない／未設定のまま。</summary>
    NotFound,
}

/// <summary>
/// 2026年12月1日 自動解析（推定・試行解析）の進捗。解析画面で、図面の縮図の上に今の色を強調しながら過程を表示するために使う。
/// Role は ColorRoles の名前（用途に関係しない出来事は null）。Color は lc 番号（-1 ＝ なし）。Method は柱・切断の描き方（"Line"/"Shape"）。
/// </summary>
public sealed record AutoParseEvent(AutoParsePhase Phase, AutoParseState State, string? Role, int Color, string? Method, string Message)
{
    /// <summary>図面を読み終えた（Drawing に縮図用の図形）。</summary>
    public InferenceDrawing? Drawing { get; init; }

    /// <summary>試行の結果（Result）で識別した図形（全用途。その試行の設定での結果）。</summary>
    public RecognizedShapes? Shapes { get; init; }

    /// <summary>2026年12月1日 この行が指す梁（Shapes.BeamInfos の番号。要確認の梁など）。指すと縮図で強調、押すとその梁へ移動。</summary>
    public int[]? Beams { get; init; }

    public static AutoParseEvent DrawingRead(InferenceDrawing d) =>
        new(AutoParsePhase.Read, AutoParseState.Info, null, -1, null,
            $"図面を読み込みました（線 {d.Sens.Count}・ソリッド {d.Solids.Count}・文字 {d.Mojis.Count}）") { Drawing = d };

    public static AutoParseEvent Info(AutoParsePhase phase, string message) => new(phase, AutoParseState.Info, null, -1, null, message);
}
