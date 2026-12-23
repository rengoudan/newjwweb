using System.Diagnostics;
using JwCore;
using JwShapeCommon;
using JwShapeCommon.ColorInference;
using Microsoft.Extensions.Logging;

namespace Jw.Cad.Parsing;

/// <summary>
/// 試行解析で切り替える解析設定（色と描き方）。-1 ＝ 未設定。
/// （旧版 jwtest の ParseTrials.cs の TrialSettings を移植。静的な JwFileConsts を使わず、ParseOptions に写して解析する。）
/// </summary>
public sealed record TrialSettings(int Beam, int Pillar, PillarDrawingMethod PillarMethod, int Cutting, PillarDrawingMethod CuttingMethod,
                                   int DownPillar, int Lianjie, LianjieParsingMethod LianjieMethod = LianjieParsingMethod.OnBeam, int AddedHole = -1)
{
    public static string LianjieMethodName(LianjieParsingMethod m) => m == LianjieParsingMethod.CenterPoint ? "通り芯交点" : "梁端部";

    /// <summary>用途 role の値だけを差し替える。</summary>
    public TrialSettings With(string role, int color, PillarDrawingMethod? method) => role switch
    {
        ColorRoles.Pillar => this with { Pillar = color, PillarMethod = method ?? PillarMethod },
        ColorRoles.Cutting => this with { Cutting = color, CuttingMethod = method ?? CuttingMethod },
        ColorRoles.DownPillar => this with { DownPillar = color },
        ColorRoles.Lianjie => this with { Lianjie = color },
        ColorRoles.Beam => this with { Beam = color },
        ColorRoles.AddedHole => this with { AddedHole = color },
        _ => this,
    };

    public (int Color, PillarDrawingMethod? Method) ValueOf(string role) => role switch
    {
        ColorRoles.Pillar => (Pillar, PillarMethod),
        ColorRoles.Cutting => (Cutting, CuttingMethod),
        ColorRoles.DownPillar => (DownPillar, null),
        ColorRoles.Lianjie => (Lianjie, null),
        ColorRoles.AddedHole => (AddedHole, null),
        _ => (Beam, null),
    };

    /// <summary>解析設定（ParseOptions）の色・描き方を試行の値で置き換えたもの。他の項目は basis のまま。</summary>
    public ParseOptions Apply(ParseOptions basis) => basis with
    {
        BeamColor = Beam,
        PillarColor = Pillar,
        PillarRecognition = PillarMethod,
        SplitColor = Cutting,
        SplitRecognition = CuttingMethod,
        DownPillarColor = DownPillar,
        BraceColor = Lianjie,
        BraceOrigin = LianjieMethod,
        ExtraHoleColor = AddedHole >= 0 ? AddedHole : basis.ExtraHoleColor, // -1（推定なし）は指定された設定のまま
    };

    /// <summary>解析設定から試行の値を作る。</summary>
    public static TrialSettings From(ParseOptions o) => new(
        o.BeamColor, o.PillarColor, o.PillarRecognition, o.SplitColor, o.SplitRecognition, o.DownPillarColor, o.BraceColor, o.BraceOrigin, o.ExtraHoleColor);
}

/// <summary>1 回の解析結果の件数。</summary>
public sealed record TrialMetrics(int Beams, int Pillars, int KPillars, int PillarsOnBeam, int Cuttings, int DownPillars, int Lianjie);

/// <summary>試行 1 回分。</summary>
public sealed class TrialResult
{
    public string Role { get; init; } = "";
    public int Color { get; init; }
    public PillarDrawingMethod? Method { get; init; }
    /// <summary>候補の出どころ（顧客設定・推定・推定の候補 など。複数なら「・」で連結）。</summary>
    public string Source { get; init; } = "";
    /// <summary>推定の根拠（推定の候補でなければ空）。</summary>
    public string Evidence { get; init; } = "";
    public TrialSettings Settings { get; init; } = null!;
    public TrialMetrics? Metrics { get; init; }
    public string? Error { get; init; }
    public long ElapsedMs { get; init; }

    public bool Valid => Error == null && Metrics is { Beams: > 0 };

    /// <summary>推定から見たこの色の純度による重み（0.2～1）。推定が無ければ 1。</summary>
    public double Weight { get; internal set; } = 1;

    /// <summary>総合評価値（大きいほど良い。無効なら -1）。</summary>
    public double Value => !Valid ? -1 : Role switch
    {
        ColorRoles.Pillar => Metrics!.PillarsOnBeam * (Metrics.PillarsOnBeam / (double)Math.Max(1, Metrics.Pillars)) * Weight,
        _ => Score.Primary * Weight,
    };

    /// <summary>連結の試行なら、そのときの連結の解析方式（他の用途は null）。</summary>
    public LianjieParsingMethod? LianjieMethod => Role == ColorRoles.Lianjie ? Settings.LianjieMethod : null;

    /// <summary>候補の表示名（lc1/通り芯交点 など）。</summary>
    public string Label => ParseTrials.Name(Color, Method) + (LianjieMethod is { } m ? "/" + TrialSettings.LianjieMethodName(m) : "");

    /// <summary>採用した設定 chosen がこの候補か。</summary>
    public bool IsAdoptedIn(TrialSettings chosen) =>
        chosen.ValueOf(Role) == (Color, Method) && (LianjieMethod == null || chosen.LianjieMethod == LianjieMethod);

    /// <summary>用途ごとの評価値（大きいほど良い。無効なら負）。</summary>
    public (int Primary, int Secondary) Score => !Valid ? (-1, -1) : Role switch
    {
        ColorRoles.Pillar => (Metrics!.PillarsOnBeam, Metrics.Pillars),
        ColorRoles.Cutting => (Metrics!.Cuttings, 0),
        ColorRoles.DownPillar => (Metrics!.DownPillars, 0),
        ColorRoles.Lianjie => (Metrics!.Lianjie, 0),
        _ => (Metrics!.Beams, 0),
    };

    /// <summary>この用途について結果を一言で（ログ用）。</summary>
    public string Summary => Error != null ? $"失敗：{Error}"
        : Metrics is not { } m ? "-"
        : m.Beams == 0 ? "梁なし"
        : Role switch
        {
            ColorRoles.Pillar => $"柱 {m.Pillars}（K柱 {m.KPillars}・梁上 {m.PillarsOnBeam}）",
            ColorRoles.Cutting => $"切断 {m.Cuttings}",
            ColorRoles.DownPillar => $"下階柱 {m.DownPillars}",
            ColorRoles.Lianjie => $"連結 {m.Lianjie}",
            _ => $"梁 {m.Beams}",
        } + (Valid && Weight < 0.99 && Score.Primary > 0 ? $"（純度の重み {Weight:0.00}）" : "");

    internal TrialResult For(string role, int color, PillarDrawingMethod? method, string source, string evidence) => new()
    {
        Role = role, Color = color, Method = method, Source = source, Evidence = evidence, Settings = Settings,
        Metrics = Metrics, Error = Error, ElapsedMs = ElapsedMs, Weight = Weight,
    };
}

/// <summary>
/// 試行解析：用途ごとに考えられる設定（顧客設定・推定・推定の他の候補・同じ色の別の描き方）で実際に解析してみて、
/// 結果が最も良いものを採用する（旧版 jwtest の ParseTrials を移植）。
/// 手順：開始設定（StartFrom）から、梁 → 柱 → 切断 → 下階柱 → 連結 の順に 1 項目ずつ候補を試し、評価値が最大のものを採用する。
/// 解析（FloorParser）は静的状態を持たないので、試行は 1 件ずつ順に行う（上限時間を過ぎた試行は背景に残して次へ進む）。
/// </summary>
public sealed class ParseTrials
{
    /// <summary>試行する項目（この順に決める）。</summary>
    public static readonly string[] TrialRoles = { ColorRoles.Beam, ColorRoles.Pillar, ColorRoles.Cutting, ColorRoles.DownPillar, ColorRoles.Lianjie };

    /// <summary>顧客設定の色を「この図面で通用する」とみなす根拠の最小数（梁は 2 本以上）。</summary>
    static double MinSupport(string role) => role == ColorRoles.Beam ? 2 : 1;

    /// <summary>顧客設定で「未設定」の項目を、図面の推定で使い始める根拠の最小数。</summary>
    const double MinSupportForUnset = 2;

    /// <summary>未設定の項目を推定で使い始めるための純度の下限。</summary>
    const double MinPurityForUnset = 0.3;

    /// <summary>候補 1 回の解析の上限（開始設定の 1 回目を除く）。</summary>
    public static readonly TimeSpan TrialTimeout = TimeSpan.FromSeconds(30);
    /// <summary>開始設定の 1 回目の上限。超えたら候補を試さず開始設定のまま進む。</summary>
    public static readonly TimeSpan FirstTrialTimeout = TimeSpan.FromSeconds(60);
    /// <summary>試行全体の目安。これを過ぎたら次の候補は試さない。</summary>
    public static readonly TimeSpan TotalTrialBudget = TimeSpan.FromSeconds(90);
    /// <summary>開始設定の解析がこれ以上かかる図面では、候補の試行を省く。</summary>
    public const long MaxMsPerTrial = 8000;

    /// <summary>
    /// 開始設定を図面に合わせて決める（項目ごと）。
    ///   ・顧客設定なし：推定値（見つからない項目は未設定）
    ///   ・顧客設定の色にこの図面での根拠がある：顧客設定のまま
    ///   ・顧客設定の色にこの図面での根拠が無い：推定値に差し替える
    ///   ・顧客設定が未設定：この図面に十分な根拠があれば推定値を使う
    /// 差し替えた理由を notes に返す。
    /// </summary>
    public static TrialSettings StartFrom(TrialSettings? saved, JwwColorInference? inference, TrialSettings baseline, List<string>? notes = null,
                                          string savedLabel = "顧客設定")
    {
        if (inference == null) return saved ?? baseline;
        var s = saved ?? baseline;
        // 追加の穴は図面の推定（梁中心線上の × が 2 色のとき少ない方）に従う。顧客設定には保存していないので推定をそのまま使う
        if (inference[ColorRoles.AddedHole] is { Color: >= 0 } added) s = s with { AddedHole = added.Color };
        foreach (var role in TrialRoles)
        {
            var top = inference[role];
            bool hasTop = top is { Color: >= 0 };
            var topValue = hasTop ? (top!.Color, MethodOf(top)) : (-1, (PillarDrawingMethod?)null);
            var (sc, _) = s.ValueOf(role);
            if (saved == null)
            {
                s = s.With(role, topValue.Item1, topValue.Item2);
                continue;
            }
            if (!hasTop) continue;
            // 顧客設定の下階柱が、図面では追加の穴の色（同じ × の形）なら、図面の下階柱に差し替える
            if (role == ColorRoles.DownPillar && sc >= 0 && sc == s.AddedHole)
            {
                s = s.With(role, topValue.Item1, topValue.Item2);
                notes?.Add($"{role}：{savedLabel} lc{sc} はこの図面では追加の穴の色のため、推定 {Name(topValue.Item1, topValue.Item2)}（{top!.Evidence}）を使用");
                continue;
            }
            if (sc >= 0)
            {
                if (inference.SupportOf(role, sc) >= MinSupport(role)) continue;
                s = s.With(role, topValue.Item1, topValue.Item2);
                notes?.Add($"{role}：{savedLabel} lc{sc} はこの図面に該当する図形が無いため、推定 {Name(topValue.Item1, topValue.Item2)}（{top!.Evidence}）を使用");
            }
            else if (inference.SupportOf(role, top!.Color) >= MinSupportForUnset && inference.PurityOf(role, top.Color) >= MinPurityForUnset)
            {
                s = s.With(role, topValue.Item1, topValue.Item2);
                notes?.Add($"{role}：{savedLabel}は未設定だが、この図面に図形があるため推定 {Name(topValue.Item1, topValue.Item2)}（{top.Evidence}）を使用");
            }
        }
        return s;
    }

    /// <summary>推定の 1 位だけで作った設定（顧客設定を使わない）。</summary>
    public static TrialSettings FromInference(JwwColorInference inference, TrialSettings baseline) => StartFrom(null, inference, baseline);

    static PillarDrawingMethod? MethodOf(JwwColorInference.Role r) => r.Method == null ? null : Enum.Parse<PillarDrawingMethod>(r.Method);

    /// <summary>開始設定では梁が見つからず、推定だけの設定から試し直した理由（試し直していなければ null）。</summary>
    public string? FallbackReason { get; private set; }

    public TrialSettings Start { get; private set; } = null!;
    /// <summary>採用した設定。</summary>
    public TrialSettings Chosen { get; set; } = null!;
    public List<TrialResult> Results { get; } = new();
    /// <summary>試行を省いた理由（省かなければ null）。</summary>
    public string? SkippedReason { get; private set; }

    /// <summary>採用した設定で梁が見つかったか。</summary>
    bool ChosenValid { get; set; }

    public IEnumerable<TrialResult> ResultsOf(string role) => Results.Where(r => r.Role == role);

    /// <summary>
    /// 試行解析を行う。baseOptions は顧客設定など（試行で変える色・描き方以外の項目に使う）。
    /// saved は顧客設定の値（無ければ null）、inference は推定（失敗なら null）。
    /// </summary>
    public static ParseTrials Run(string path, string floorName, ParseOptions baseOptions, TrialSettings start, TrialSettings? saved,
                                  JwwColorInference? inference, string savedLabel = "顧客設定",
                                  IProgress<AutoParseEvent>? events = null, ILogger? logger = null)
    {
        var t = RunFrom(path, floorName, baseOptions, start, saved, inference, savedLabel, events, logger);
        // 兜底：採用した設定でも梁が 0 本なら、推定だけの設定から試し直す（試行を省いた場合は試し直さない）
        if (!t.ChosenValid && inference != null && t.SkippedReason == null)
        {
            var inferred = FromInference(inference, start);
            if (inferred != start && inferred.Beam >= 0)
            {
                logger?.LogInformation("試行解析：開始設定 {Start} では梁が見つからないため、推定だけの設定 {Inferred} から試し直します", start, inferred);
                events?.Report(AutoParseEvent.Info(AutoParsePhase.Trial, "試行：開始設定では梁が見つからないため、図面の推定から試し直しています"));
                var retry = RunFrom(path, floorName, baseOptions, inferred, null, inference, savedLabel, events, logger);
                if (retry.ChosenValid || retry.SkippedReason != null)
                {
                    retry.FallbackReason = $"{savedLabel}（梁 {Name(start.Beam, null)}）ではこの図面の梁が見つからないため、図面の推定から解析しました";
                    retry.Start = start;
                    retry.Results.InsertRange(0, t.Results);
                    return retry;
                }
            }
        }
        return t;
    }

    static ParseTrials RunFrom(string path, string floorName, ParseOptions baseOptions, TrialSettings start, TrialSettings? saved,
                               JwwColorInference? inference, string savedLabel, IProgress<AutoParseEvent>? events, ILogger? logger)
    {
        string? M(PillarDrawingMethod? m) => m?.ToString();
        var t = new ParseTrials { Start = start };
        var current = start;
        bool first = true;
        var cache = new Dictionary<TrialSettings, TrialResult>();
        var clock = Stopwatch.StartNew();
        bool outOfTime = false;
        foreach (var role in TrialRoles)
        {
            if (outOfTime) break;
            var cands = CandidatesOf(role, start, saved, inference, savedLabel);
            if (cands.Count == 0) continue;
            var tried = new List<TrialResult>();
            foreach (var (color, method, source, evidence) in cands)
            {
                var settings = current.With(role, color, method) with { LianjieMethod = current.LianjieMethod };
                string label = Name(color, method) + (role == ColorRoles.Lianjie ? "/" + TrialSettings.LianjieMethodName(settings.LianjieMethod) : "");
                if (!first && !cache.ContainsKey(settings) && clock.Elapsed > TotalTrialBudget)
                {
                    t.SkippedReason = $"試行の合計時間が {TotalTrialBudget.TotalSeconds:0} 秒を超えたため、残りの候補の試行を省きました";
                    outOfTime = true;
                    break;
                }
                events?.Report(new AutoParseEvent(AutoParsePhase.Trial, AutoParseState.Trying, role, color, M(method),
                    $"試行：{role} {label} を試しています（{source}）"));
                var r = cache.TryGetValue(settings, out var hit)
                    ? hit.For(role, color, method, source, evidence)
                    : TrialWithTimeout(path, floorName, baseOptions, role, settings, color, method, source, evidence,
                        first ? FirstTrialTimeout : TrialTimeout, logger);
                cache[settings] = r;
                r.Weight = WeightOf(inference, role, color);
                tried.Add(r);
                t.Results.Add(r);
                logger?.LogInformation("試行解析 {Role} {Value}（{Source}）→ {Summary} {Ms}ms", role, label, source, r.Summary, r.ElapsedMs);
                events?.Report(new AutoParseEvent(AutoParsePhase.Trial, AutoParseState.Result, role, color, M(method),
                    $"　→ {r.Label}：{r.Summary}（{r.ElapsedMs / 1000.0:0.0} 秒）"));
                if (first)
                {
                    first = false;
                    if (r.ElapsedMs > MaxMsPerTrial)
                    {
                        // 大きな図面：候補を試さない。開始設定で梁が無ければ推定だけの設定にする
                        t.SkippedReason = r.Metrics == null && r.ElapsedMs >= (long)FirstTrialTimeout.TotalMilliseconds
                            ? $"図面が大きく、1 回目の解析が {FirstTrialTimeout.TotalSeconds:0} 秒で終わらないため、候補の試行を省きました"
                            : $"図面が大きい（1 回の解析 {r.ElapsedMs / 1000.0:0.#} 秒）ため、候補の試行を省きました";
                        t.Chosen = r.Valid ? start with { LianjieMethod = r.Settings.LianjieMethod } : start;
                        t.ChosenValid = r.Valid;
                        if (!r.Valid && inference != null && FromInference(inference, start) is { Beam: >= 0 } inf && inf != start)
                        {
                            t.Chosen = inf;
                            t.FallbackReason = $"{savedLabel}（梁 {Name(start.Beam, null)}）ではこの図面の梁が見つからないため、図面の推定値を使いました（大きな図面のため試行は省略）";
                        }
                        events?.Report(AutoParseEvent.Info(AutoParsePhase.Trial, "試行：" + t.SkippedReason));
                        if (t.FallbackReason != null) events?.Report(AutoParseEvent.Info(AutoParsePhase.Trial, "試行：" + t.FallbackReason));
                        ReportChosen(t.Chosen, events);
                        return t;
                    }
                }
                // 梁：通用する設定が見つかったら他の色は試さない
                if (role == ColorRoles.Beam && r.Valid) break;
            }
            // 梁の候補がすべて失敗なら、他の項目を試しても結果はすべて梁なしになるので省く
            if (role == ColorRoles.Beam && tried.Count > 0 && !tried.Any(r => r.Valid))
            {
                t.SkippedReason ??= "どの候補でもこの図面の梁が見つからないため、他の項目の試行を省きました";
                break;
            }
            var best = role == ColorRoles.Beam ? BestBeam(tried) : Best(tried);
            // 開始設定で未設定の項目は、件数が 0 の候補では使い始めない
            if (best != null && (current.ValueOf(role).Color >= 0 || best.Score.Primary > 0))
                current = current.With(role, best.Color, best.Method) with { LianjieMethod = best.Settings.LianjieMethod };
            ReportRole(current, role, events);
        }
        t.Chosen = current;
        t.ChosenValid = cache.TryGetValue(current, out var fin) ? fin.Valid : cache.Values.Any(r => r.Valid);
        if (t.SkippedReason != null) events?.Report(AutoParseEvent.Info(AutoParsePhase.Trial, "試行：" + t.SkippedReason));
        return t;
    }

    static void ReportRole(TrialSettings s, string role, IProgress<AutoParseEvent>? events)
    {
        if (events == null) return;
        var (c, m) = s.ValueOf(role);
        string label = Name(c, m) + (role == ColorRoles.Lianjie && c >= 0 ? "/" + TrialSettings.LianjieMethodName(s.LianjieMethod) : "");
        events.Report(new AutoParseEvent(AutoParsePhase.Trial, c >= 0 ? AutoParseState.Adopted : AutoParseState.NotFound, role, c, m?.ToString(),
            c >= 0 ? $"試行：{role} は {label} を採用" : $"試行：{role} は未設定のまま"));
    }

    static void ReportChosen(TrialSettings s, IProgress<AutoParseEvent>? events)
    {
        foreach (var role in TrialRoles) ReportRole(s, role, events);
    }

    /// <summary>重み＝0.2 + 0.8 × 純度（推定が無ければ 1）。</summary>
    static double WeightOf(JwwColorInference? inference, string role, int color) =>
        inference == null || color < 0 ? 1 : 0.2 + 0.8 * inference.PurityOf(role, color);

    /// <summary>最良の候補がこれだけ上回らなければ、先の候補（開始設定）を変えない。</summary>
    const double KeepStartRatio = 0.95;

    static TrialResult? Best(List<TrialResult> tried)
    {
        var best = tried.Where(r => r.Valid).OrderByDescending(r => r.Value).ThenByDescending(r => r.Score.Primary)
                        .ThenByDescending(r => r.Score.Secondary).ThenBy(r => tried.IndexOf(r)).FirstOrDefault();
        var first = tried.FirstOrDefault();
        if (best != null && first != null && !ReferenceEquals(best, first) && first.Valid && first.Value >= best.Value * KeepStartRatio
            && first.Score.Primary > 0)
            return first;
        return best;
    }

    /// <summary>梁：本数が最多の候補の半分以上あるもののうち、先の候補。</summary>
    static TrialResult? BestBeam(List<TrialResult> tried)
    {
        var valid = tried.Where(r => r.Valid).ToList();
        if (valid.Count == 0) return null;
        int max = valid.Max(r => r.Metrics!.Beams);
        return valid.First(r => r.Metrics!.Beams * 2 >= max);
    }

    /// <summary>用途の候補（重複なし、優先順）：開始設定 → 顧客設定 → 推定の候補 → 柱・切断は別の描き方。</summary>
    static List<(int Color, PillarDrawingMethod? Method, string Source, string Evidence)> CandidatesOf(
        string role, TrialSettings start, TrialSettings? saved, JwwColorInference? inference, string savedLabel)
    {
        if (start.ValueOf(role).Color < 0) return new();
        if (role == ColorRoles.Beam && inference != null)
        {
            var all = CandidatesOfCore(role, start, saved, inference, savedLabel);
            return all.Where((c, i) => i == 0 || inference.SupportOf(role, c.Color) >= MinSupport(role)).ToList();
        }
        return CandidatesOfCore(role, start, saved, inference, savedLabel);
    }

    static List<(int Color, PillarDrawingMethod? Method, string Source, string Evidence)> CandidatesOfCore(
        string role, TrialSettings start, TrialSettings? saved, JwwColorInference? inference, string savedLabel)
    {
        bool hasMethod = role is ColorRoles.Pillar or ColorRoles.Cutting;
        var list = new List<(int Color, PillarDrawingMethod? Method, List<string> Sources, string Evidence)>();
        void Add(int color, PillarDrawingMethod? method, string source, string evidence = "")
        {
            if (color < 0) return;
            if (!hasMethod) method = null;
            int i = list.FindIndex(x => x.Color == color && x.Method == method);
            if (i >= 0)
            {
                if (!list[i].Sources.Contains(source)) list[i].Sources.Add(source);
                if (list[i].Evidence == "" && evidence != "") list[i] = list[i] with { Evidence = evidence };
            }
            else list.Add((color, method, new List<string> { source }, evidence));
        }

        var (sc, sm) = start.ValueOf(role);
        bool startIsSaved = saved != null && saved.ValueOf(role) == (sc, sm);
        Add(sc, sm, startIsSaved ? savedLabel : "推定");
        if (saved != null) { var (c, m) = saved.ValueOf(role); Add(c, m, savedLabel); }
        var cands = inference?.Candidates.GetValueOrDefault(role) ?? new();
        var top = inference?[role];
        foreach (var c in cands)
        {
            var m = c.Method == null ? (PillarDrawingMethod?)null : Enum.Parse<PillarDrawingMethod>(c.Method);
            bool isTop = top != null && top.Color == c.Color && top.Method == c.Method;
            Add(c.Color, m, isTop ? "推定" : "推定の候補", c.Evidence);
        }
        if (hasMethod)
        {
            foreach (var color in list.Select(x => x.Color).Distinct().ToList())
                foreach (var m in new[] { PillarDrawingMethod.Line, PillarDrawingMethod.Shape })
                    Add(color, m, "別の描き方");
        }
        // 下階柱の候補から追加の穴の色を外す（同じ × の形なので、件数の多い方の色で誤って試さない）
        if (role == ColorRoles.DownPillar && start.AddedHole >= 0) list.RemoveAll(x => x.Color == start.AddedHole);
        return list.Select(x => (x.Color, x.Method, string.Join("・", x.Sources), x.Evidence)).ToList();
    }

    /// <summary>
    /// 上限時間つきの試行。解析は別スレッドで行い、時間内に終わらなければ中止を伝え、失敗として次の候補へ進む
    /// （中止を確認しない処理の途中なら背景で走り続けるが、静的状態を持たないので他の解析には影響しない）。
    /// </summary>
    static TrialResult TrialWithTimeout(string path, string floorName, ParseOptions baseOptions, string role, TrialSettings s,
                                        int color, PillarDrawingMethod? method, string source, string evidence, TimeSpan timeout, ILogger? logger)
    {
        TrialResult? result = null;
        var cts = new CancellationTokenSource(); // 打ち切ったスレッドが後から参照するので Dispose しない
        var thread = new Thread(() => result = Trial(path, floorName, baseOptions, role, s, color, method, source, evidence, logger, cts.Token))
        {
            IsBackground = true, Name = "ParseTrial",
        };
        thread.Start();
        if (thread.Join(timeout) && result != null) return result;
        cts.Cancel();
        logger?.LogWarning("試行解析 {Role} {Value} が {Sec} 秒で終わらないため中止 file={File}",
            role, Name(color, method), timeout.TotalSeconds, Path.GetFileName(path));
        return new TrialResult
        {
            Role = role, Color = color, Method = method, Source = source, Evidence = evidence, Settings = s,
            Error = $"解析が {timeout.TotalSeconds:0} 秒で終わらないため中止", ElapsedMs = (long)timeout.TotalMilliseconds,
        };
    }

    static TrialResult Trial(string path, string floorName, ParseOptions baseOptions, string role, TrialSettings s, int color,
                             PillarDrawingMethod? method, string source, string evidence, ILogger? logger, CancellationToken cancellation)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var result = FloorParser.Parse(path, floorName, s.Apply(baseOptions), null, logger, cancellation);
            // 連結を別の方式で識別できた場合は、その方式を採用候補の設定にする
            if (result.BraceOriginUsed is { } used && used != s.LianjieMethod) s = s with { LianjieMethod = used };
            return new TrialResult
            {
                Role = role, Color = color, Method = method, Source = source, Evidence = evidence, Settings = s,
                Metrics = result.Metrics, ElapsedMs = sw.ElapsedMilliseconds,
            };
        }
        catch (Exception ex)
        {
            return new TrialResult
            {
                Role = role, Color = color, Method = method, Source = source, Evidence = evidence, Settings = s,
                Error = ex is ParseStepException ? ex.Message : $"{ex.GetType().Name}: {ex.Message}", ElapsedMs = sw.ElapsedMilliseconds,
            };
        }
    }

    /// <summary>
    /// 解析結果の件数。柱は「柱心がすべて梁の上にある」ものを梁上の柱と数える（K 柱は 2 つの柱心とも）。
    /// </summary>
    public static TrialMetrics Measure(JwFileHandle h)
    {
        var pillars = h.Pillars ?? new List<JwPillar>();
        int onBeam = pillars.Count(p =>
        {
            var centers = p.BaseType == PillarBaseType.KPillar ? new[] { p.PointA, p.PointB } : new[] { p.PointA };
            return centers.All(c => c != null && h._tempBeams.Any(b => b.Contains(c)));
        });
        return new TrialMetrics(h.Beams.Count(b => !b.IsParentBeam), pillars.Count, h.KPillarCount, onBeam,
                                h.Directeds.Count, h.DownPillarMarkCount, h.LianjieSingles.Count);
    }

    public static string Name(int color, PillarDrawingMethod? method) =>
        (color < 0 ? "未設定" : $"lc{color}") + (method is { } m ? "/" + (m == PillarDrawingMethod.Line ? "線" : "ソリッド") : "");
}
