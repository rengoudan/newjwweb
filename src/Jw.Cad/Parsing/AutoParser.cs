using JwShapeCommon.ColorInference;
using Microsoft.Extensions.Logging;

namespace Jw.Cad.Parsing;

/// <summary>
/// 自動解析の結果：採用した解析設定と、その設定で解析した図面。
/// Fingerprint は画法の記憶に保存する指紋（推定できなければ null）。Trials は試行結果（試行していなければ null）。
/// </summary>
public sealed record AutoParseOutcome(FloorParseResult Result, TrialSettings Chosen, string Summary, bool Warn, IReadOnlyList<string> Notes,
                                      double[]? Fingerprint, ParseTrials? Trials);

/// <summary>
/// 自動解析（旧版 jwtest の「開いたらすぐ解析」）：
///   1) 図面から色を推定（JwwColorInference）し、画法の指紋を作る
///   2) 画法の記憶に似た図面があれば、その設定を開始の基準にする（無ければ顧客の解析設定）
///   3) 開始設定を決める（StartFrom：基準の色のうち図面に根拠がある項目はそのまま、それ以外は推定）
///   4) 試行解析（ParseTrials）で項目ごとに候補を試し、採用する設定を決める
///   5) 採用した設定で本解析する
/// 推定や試行が失敗しても、基準の設定のまま解析する（結果は必ず返す）。
/// </summary>
public static class AutoParser
{
    public static AutoParseOutcome Run(string path, string floorName, ParseOptions options,
                                       IReadOnlyList<StyleCandidate>? styles = null, Guid? customerId = null,
                                       Action<ParseStepInfo>? onStep = null, Action<AutoParseEvent>? onEvent = null, ILogger? logger = null,
                                       bool hasCustomerSettings = true)
    {
        // 自動解析では K 柱の型を図面から判定する（旧版 KtypeAuto = true 相当）。手動の K 柱種別は使わない。
        options = options with { InferKPillarType = true, IsAutoParse = true };
        var events = onEvent is null ? null : new CallbackProgress<AutoParseEvent>(onEvent);
        var notes = new List<string>();

        JwwColorInference? inference = null;
        double[]? fingerprint = null;
        try
        {
            inference = JwwColorInference.Infer(path, events);
            fingerprint = DrawingFingerprint.Of(inference);
            foreach (var r in inference.Roles)
                logger?.LogInformation("自動解析：色の推定 {Role} = lc{Color} {Method} 確信度 {Confidence:0.00} {Evidence}", r.Name, r.Color, r.Method, r.Confidence, r.Evidence);
        }
        catch (Exception ex)
        {
            logger?.LogWarning(ex, "自動解析：色の推定に失敗 {File}", Path.GetFileName(path));
            onEvent?.Invoke(AutoParseEvent.Info(AutoParsePhase.Infer, $"色の推定に失敗しました（{ex.Message}）。顧客の解析設定で解析します"));
        }

        // 画法の記憶：この図面に似た画法があれば、その設定を基準にする（顧客の解析設定より優先）
        // 顧客の解析設定が未登録なら基準は無し（推定だけから始める）
        TrialSettings? customer = hasCustomerSettings ? TrialSettings.From(options) : null;
        StyleMatch? style = fingerprint is null || styles is null ? null : DrawingStyleMatching.FindBest(styles, fingerprint, customerId);
        if (style is { } sm)
        {
            logger?.LogInformation("自動解析：画法の記憶 {Source}（類似 {Sim:0.000}）の設定 {Settings} から開始 {File}",
                sm.Candidate.Source, sm.Similarity, sm.Candidate.Settings, Path.GetFileName(path));
            onEvent?.Invoke(AutoParseEvent.Info(AutoParsePhase.Infer, $"画法の記憶「{sm.Candidate.Source}」（類似 {sm.Similarity:P0}）の設定から始めます"));
        }
        var basis = style?.Candidate.Settings ?? customer;
        string basisLabel = style != null ? "画法の記憶" : "顧客設定";

        // 開始設定：基準の設定を図面に合わせ、図面に根拠のない色は推定に差し替える
        var start = ParseTrials.StartFrom(basis, inference, new TrialSettings(-1, -1, default, -1, default, -1, -1), notes, basisLabel);
        foreach (var note in notes)
        {
            logger?.LogInformation("自動解析：開始設定 {Note} {File}", note, Path.GetFileName(path));
            onEvent?.Invoke(AutoParseEvent.Info(AutoParsePhase.Infer, "開始設定：" + note));
        }

        // 試行解析：項目ごとに候補を実際に解析し、採用する設定を決める
        TrialSettings chosen = start;
        ParseTrials? trials = null;
        try
        {
            trials = ParseTrials.Run(path, floorName, options, start, basis, inference, basisLabel, events, logger);
            chosen = trials.Chosen;
        }
        catch (Exception ex)
        {
            logger?.LogWarning(ex, "自動解析：試行解析に失敗 {File}", Path.GetFileName(path));
            onEvent?.Invoke(AutoParseEvent.Info(AutoParsePhase.Trial, $"試行解析に失敗しました（{ex.Message}）。開始設定で解析します"));
        }

        var final = chosen.Apply(options);
        var result = FloorParser.Parse(path, floorName, final, onStep is null ? null : new CallbackProgress<ParseStepInfo>(onStep), logger);

        string? note2 = trials?.FallbackReason ?? trials?.SkippedReason;
        bool warn = inference == null || note2 != null || chosen.Beam < 0 || chosen.Pillar < 0;
        string summary = (style is { } s2 ? $"画法の記憶「{s2.Candidate.Source}」から開始　" : "") + Describe(chosen, note2);
        return new AutoParseOutcome(result, chosen, summary, warn, notes, fingerprint, trials);
    }

    /// <summary>採用した設定を 1 行で（解析画面の上部に出す）。</summary>
    public static string Describe(TrialSettings s, string? note)
    {
        string Part(string role, string label)
        {
            var (c, m) = s.ValueOf(role);
            string v = ParseTrials.Name(c, m);
            if (role == ColorRoles.Lianjie && c >= 0) v += "/" + TrialSettings.LianjieMethodName(s.LianjieMethod);
            return $"{label} {v}";
        }
        string text = "自動解析で採用：" + string.Join("　", new[]
        {
            Part(ColorRoles.Beam, "梁"), Part(ColorRoles.Pillar, "柱"), Part(ColorRoles.Cutting, "継手"),
            Part(ColorRoles.DownPillar, "下階柱"), Part(ColorRoles.Lianjie, "ブレース"), Part(ColorRoles.AddedHole, "追加の穴"),
        });
        return note is null ? text : text + "（" + note + "）";
    }

    /// <summary>同期的に呼び出すだけの IProgress（Progress&lt;T&gt; は投稿先が変わるので使わない）。</summary>
    private sealed class CallbackProgress<T>(Action<T> action) : IProgress<T>
    {
        public void Report(T value) => action(value);
    }
}
