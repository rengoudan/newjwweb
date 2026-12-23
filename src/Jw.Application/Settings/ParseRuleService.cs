using System.Text.Json;
using Jw.Application.Abstractions;
using Jw.Application.Common;
using Jw.Application.Floors;
using Jw.Domain.Authorization;
using Jw.Domain.Common;
using JwCore;
using JwShapeCommon;
using Microsoft.EntityFrameworkCore;

namespace Jw.Application.Settings;

/// <summary>穴の由来 1 つ分の、上・中・下の設定。</summary>
public sealed class HoleRuleRow
{
    public required HoleCreateFrom From { get; init; }
    public required bool Minimal { get; init; }
    public bool Top { get; set; }
    public bool Center { get; set; }
    public bool Bottom { get; set; }

    public (bool top, bool center, bool bottom) Default => ParseRules.DefaultHoleFlags(Minimal, From);
    public bool IsChanged => (Top, Center, Bottom) != Default;

    public string Name => From switch
    {
        HoleCreateFrom.Pillar => "柱",
        HoleCreateFrom.DownPillar => "下階柱",
        HoleCreateFrom.JieChu => "接触（勝方）",
        HoleCreateFrom.JieChuG => "接触 G",
        HoleCreateFrom.FengeJ => "分割 J",
        HoleCreateFrom.AddedHole => "追加穴",
        HoleCreateFrom.Lianjie => "連結",
        _ => From.ToString(),
    };

    public string DefaultText
    {
        get
        {
            var (t, c, b) = Default;
            var parts = new[] { t ? "上" : null, c ? "中" : null, b ? "下" : null }.Where(x => x is not null).ToList();
            return parts.Count == 0 ? "なし" : string.Join("・", parts);
        }
    }

    public void Reset() => (Top, Center, Bottom) = Default;
}

/// <summary>穴の設定（旧版「穴の設定（由来ごとの上・中・下）」）。</summary>
public sealed class HoleRulesInput
{
    public const double MaxGap = 200;
    public List<HoleRuleRow> Normal { get; init; } = [];
    public List<HoleRuleRow> Minimal { get; init; } = [];
    public double GExtraPillarMinGap { get; set; }
}

/// <summary>連結の設定（旧版「連結の設定（BR8 取付点の位置）」）。Side＝勝方中心線から、Along＝敗方の孔組中心から（mm）。</summary>
public sealed class LianjieRulesInput
{
    public const double MaxValue = 1000;

    public double W100L100Side { get; set; }
    public double W100L100Along { get; set; }
    public double W200L100Side { get; set; }
    public double W200L100Along { get; set; }
    public double W100L200Side { get; set; }
    public double W100L200Along { get; set; }
    public double W200L200Side { get; set; }
    public double W200L200Along { get; set; }

    public bool Opposite200Always { get; set; }
    public double SamePositionTolerance { get; set; }
    public double CodeDeductionOneEnd { get; set; }
    public double CodeDeductionBothEnds { get; set; }

    // ---- 200×200 勝方の連結端点孔の CSV（Y 座以降）。出力のときに反映 ----
    public bool CsvManual { get; set; }
    public double CsvY { get; set; }
    public int CsvHorizontalCount { get; set; }
    public double CsvHorizontalPitch { get; set; }
    public int CsvVerticalCount { get; set; }
    public double CsvVerticalPitch { get; set; }
    public string CsvMark { get; set; } = "";
    public string CsvFlange { get; set; } = "";

    public LianjieCsvTail ToCsvTail() => new()
    {
        Manual = CsvManual, Y = CsvY, HorizontalCount = CsvHorizontalCount, HorizontalPitch = CsvHorizontalPitch,
        VerticalCount = CsvVerticalCount, VerticalPitch = CsvVerticalPitch, Mark = CsvMark ?? "", Flange = CsvFlange ?? "",
    };

    public static LianjieRulesInput From(ParseRules r, LianjieCsvTail t) => new()
    {
        W100L100Side = r.LianjieSide.Winner100Loser100, W100L100Along = r.LianjieAlong.Winner100Loser100,
        W100L200Side = r.LianjieSide.Winner100Loser200, W100L200Along = r.LianjieAlong.Winner100Loser200,
        W200L100Side = r.LianjieSide.Winner200Loser100, W200L100Along = r.LianjieAlong.Winner200Loser100,
        W200L200Side = r.LianjieSide.Winner200Loser200, W200L200Along = r.LianjieAlong.Winner200Loser200,
        Opposite200Always = r.LianjieOpposite200Always, SamePositionTolerance = r.LianjieSamePositionTolerance,
        CodeDeductionOneEnd = r.Winner200CodeDeductionOneEnd, CodeDeductionBothEnds = r.Winner200CodeDeductionBothEnds,
        CsvManual = t.Manual, CsvY = t.Y, CsvHorizontalCount = t.HorizontalCount, CsvHorizontalPitch = t.HorizontalPitch,
        CsvVerticalCount = t.VerticalCount, CsvVerticalPitch = t.VerticalPitch, CsvMark = t.Mark, CsvFlange = t.Flange,
    };
}

/// <summary>
/// 解析の共通規則（穴の設定・連結の設定）。旧版ではパソコンごとの appconfig.json にあった値を、全員共通のシステム設定にしたもの。
/// 図面の取り込み時に使った値を階にも保存するので、あとで変えても取り込み済みの階は変わらない（取り込み直すと反映）。
/// 200×200 勝方の CSV の値だけは出力のたびに今の設定を使う。
/// </summary>
public sealed class ParseRuleService(IAppDbContextFactory dbFactory, ICurrentUser currentUser)
{
    /// <summary>未設定・読めない値は旧版の既定値。</summary>
    internal static async Task<ParseRules> LoadAsync(IAppDbContext db, CancellationToken ct)
    {
        var json = await db.SystemSettings.AsNoTracking().Where(s => s.Key == SystemSetting.Keys.ParseRules).Select(s => s.Value).FirstOrDefaultAsync(ct);
        return string.IsNullOrEmpty(json) ? ParseRules.Default : JsonSerializer.Deserialize<ParseRules>(json) ?? ParseRules.Default;
    }

    public async Task<HoleRulesInput> GetHoleRulesAsync(CancellationToken ct = default)
    {
        currentUser.Require(Permissions.Admin.Settings);
        await using var db = await dbFactory.CreateAsync(ct);
        var rules = await LoadAsync(db, ct);
        List<HoleRuleRow> Rows(bool minimal) => ParseRules.ConfigurableHoleSources.Select(from =>
        {
            var (t, c, b) = rules.HoleFlags(minimal, from);
            return new HoleRuleRow { From = from, Minimal = minimal, Top = t, Center = c, Bottom = b };
        }).ToList();
        return new HoleRulesInput { Normal = Rows(false), Minimal = Rows(true), GExtraPillarMinGap = rules.GExtraPillarMinGap };
    }

    public async Task SaveHoleRulesAsync(HoleRulesInput input, CancellationToken ct = default)
    {
        currentUser.Require(Permissions.Admin.Settings);
        if (!(input.GExtraPillarMinGap >= 0 && input.GExtraPillarMinGap <= HoleRulesInput.MaxGap))
            throw new AppException($"G 端の追加穴と柱の穴の最小間隔は 0～{HoleRulesInput.MaxGap:0} mm で入力してください。");
        await using var db = await dbFactory.CreateAsync(ct);
        var rules = await LoadAsync(db, ct) with
        {
            GExtraPillarMinGap = input.GExtraPillarMinGap,
            // 既定値と同じ行は持たない（あとでプログラムの既定値が変わっても追随できるように）
            HoleFlagOverrides = input.Normal.Concat(input.Minimal).Where(r => r.IsChanged)
                .Select(r => new HoleFlagRule(r.Minimal, r.From, r.Top, r.Center, r.Bottom)).ToList(),
        };
        await SaveAsync(db, rules, ct);
        await db.SaveChangesAsync(ct);
    }

    public async Task<LianjieRulesInput> GetLianjieRulesAsync(CancellationToken ct = default)
    {
        currentUser.Require(Permissions.Admin.Settings);
        await using var db = await dbFactory.CreateAsync(ct);
        return LianjieRulesInput.From(await LoadAsync(db, ct), (await ExportService.LoadSettingsAsync(db, ct)).Winner200LianjieCsv);
    }

    public async Task SaveLianjieRulesAsync(LianjieRulesInput input, CancellationToken ct = default)
    {
        currentUser.Require(Permissions.Admin.Settings);
        double[] distances =
        [
            input.W100L100Side, input.W100L100Along, input.W100L200Side, input.W100L200Along,
            input.W200L100Side, input.W200L100Along, input.W200L200Side, input.W200L200Along,
        ];
        if (distances.Any(v => !(v > 0 && v <= LianjieRulesInput.MaxValue)))
            throw new AppException($"取付点の位置は 0 より大きく {LianjieRulesInput.MaxValue:0} 以下の数値を入力してください。");
        if (new[] { input.CodeDeductionOneEnd, input.CodeDeductionBothEnds }.Any(v => !(v >= 0 && v <= LianjieRulesInput.MaxValue)))
            throw new AppException($"梁符号の差し引き量（片端・両端）は 0 以上 {LianjieRulesInput.MaxValue:0} 以下の数値を入力してください。");
        if (!(input.SamePositionTolerance >= 0 && input.SamePositionTolerance <= LianjieRulesInput.MaxValue))
            throw new AppException($"同じ位置とみなす中心線の差は 0 以上 {LianjieRulesInput.MaxValue:0} 以下の数値を入力してください。");
        var tail = input.ToCsvTail();
        if (tail.Manual && !IsValid(tail))
            throw new AppException("CSV（勝方 200×200 の連結端点孔）の値が正しくありません。穴数は 1～99、ピッチは 0 以上の数値を入力してください。");
        if (tail.Mark.Length > 50 || tail.Flange.Length > 50) throw new AppException("マーク番号・フランジは 50 文字以内で入力してください。");

        await using var db = await dbFactory.CreateAsync(ct);
        var rules = await LoadAsync(db, ct) with
        {
            LianjieSide = new WidthPairValues(input.W100L100Side, input.W100L200Side, input.W200L100Side, input.W200L200Side),
            LianjieAlong = new WidthPairValues(input.W100L100Along, input.W100L200Along, input.W200L100Along, input.W200L200Along),
            LianjieOpposite200Always = input.Opposite200Always,
            LianjieSamePositionTolerance = input.SamePositionTolerance,
            Winner200CodeDeductionOneEnd = input.CodeDeductionOneEnd,
            Winner200CodeDeductionBothEnds = input.CodeDeductionBothEnds,
        };
        await SaveAsync(db, rules, ct);
        // 手動でないときは値を使わないので、既定に戻しておく
        await ExportService.UpsertAsync(db, SystemSetting.Keys.Winner200LianjieCsv,
            JsonSerializer.Serialize(tail.Manual ? tail : new LianjieCsvTail()), ct);
        await db.SaveChangesAsync(ct);
    }

    private static Task SaveAsync(IAppDbContext db, ParseRules rules, CancellationToken ct) =>
        ExportService.UpsertAsync(db, SystemSetting.Keys.ParseRules, JsonSerializer.Serialize(rules), ct);

    /// <summary>手動値の範囲（旧版 LianjieOffsetConfig.IsValidCsvTail）。</summary>
    private static bool IsValid(LianjieCsvTail t) =>
        Math.Abs(t.Y) <= LianjieRulesInput.MaxValue
        && t.HorizontalCount is >= 1 and <= 99 && t.VerticalCount is >= 1 and <= 99
        && t.HorizontalPitch is >= 0 and <= LianjieRulesInput.MaxValue && t.VerticalPitch is >= 0 and <= LianjieRulesInput.MaxValue;
}
