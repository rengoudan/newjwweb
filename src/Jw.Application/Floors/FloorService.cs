using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Jw.Application.Abstractions;
using Jw.Application.Auditing;
using Jw.Application.Common;
using Jw.Domain.Auditing;
using Jw.Domain.Authorization;
using Jw.Domain.Projects;
using JwCore;
using JwShapeCommon;
using Microsoft.EntityFrameworkCore;

namespace Jw.Application.Floors;

/// <summary>
/// 要確認の判定（旧版 FloorCheck と同じ基準）：梁が無い・柱が無い・穴が 1 つも無い梁がある・G 端の追加穴を削除した梁がある。
/// </summary>
public sealed record FloorCheck(int BeamRows, int PillarRows, int BeamsWithoutHoles, int BeamsDroppedGExtra = 0)
{
    public bool NeedsCheck => PillarRows == 0 || BeamRows == 0 || BeamsWithoutHoles > 0 || BeamsDroppedGExtra > 0;

    public string Reason
    {
        get
        {
            var parts = new List<string>();
            if (BeamRows == 0) parts.Add("梁なし");
            if (PillarRows == 0) parts.Add("柱なし");
            if (BeamsWithoutHoles > 0) parts.Add($"穴なし梁 {BeamsWithoutHoles}本");
            if (BeamsDroppedGExtra > 0) parts.Add($"G端追加穴削除 {BeamsDroppedGExtra}本");
            return string.Join("・", parts);
        }
    }
}

public sealed record FloorListItem(
    Guid Id, Guid ProjectId, string Name, int BeamCount, int PillarCount, int KPillarCount, int SinglePillarCount,
    int BCount, int BGCount, int ExportCount, string? ScaleText, DateTime CreatedAt, string? CreatedByName, FloorCheck Check)
{
    /// <summary>梁全長（mm。梁の長さの合計）と幅ごとの内訳。</summary>
    public FloorBeamLength BeamLength { get; init; } = new();
}

public sealed record BeamRow(
    string Id, string BeamCode, string InitialBeamCode, string? GongQu, BeamDirectionType Direction, double Length,
    KongzuType StartType, KongzuType EndType, int HoleCount, bool IsQiegeBeam, bool HasCsv, double X, double Y,
    bool HasBfg = false, BaiFangGTBDistanceType BfgDistance = BaiFangGTBDistanceType.A35,
    bool DroppedGExtra = false, BeamWidthType Width = BeamWidthType.W100)
{
    /// <summary>要確認の理由（無ければ空）：穴が 1 つも無い、または柱の穴と近すぎて G 端の追加穴を削除した。</summary>
    public string CheckReason => HoleCount == 0 ? "穴なし" : DroppedGExtra ? "G端追加穴削除" : "";
}

public sealed record PillarRow(string Id, string PillarCode, PillarBaseType BaseType, string? TaggTitle, double X, double Y);

public sealed record LinkPartRow(string Id, GouJianType Type, string? BujianName, string? BeamId, bool IsNoBeam, double X, double Y);

public sealed record LianjieRow(string Id, double Length, double StartX, double StartY, double EndX, double EndY);

public sealed record FloorWorkbench(
    Guid Id, Guid ProjectId, string ProjectName, string Name, string? ScaleText, string? FileName, Guid? FileId,
    DateTime CreatedAt, string? CreatedByName, IReadOnlyList<string> Warnings, string? ParseOptionsJson, long ParseElapsedMs,
    FloorCheck Check, int KPillarType, int BraceComponent, bool MinimalStrategy, int ExportCount,
    IReadOnlyList<BeamRow> Beams, IReadOnlyList<PillarRow> Pillars, IReadOnlyList<LinkPartRow> LinkParts, IReadOnlyList<LianjieRow> Lianjies);

public sealed class BeamEditInput
{
    public string BeamId { get; set; } = "";

    [Required(ErrorMessage = "梁番号を入力してください。")]
    [StringLength(50)]
    public string BeamCode { get; set; } = "";

    [StringLength(50)]
    public string? GongQu { get; set; }

    public bool HasCsv { get; set; } = true;

    /// <summary>G 端の上下フランジ穴の位置（29／35）。G 端の梁（HasBFG）だけ変更できる。null は変更しない。</summary>
    public BaiFangGTBDistanceType? BfgDistance { get; set; }
}

/// <summary>階（解析済み図面）の参照・削除と、梁の修正。</summary>
public sealed class FloorService(IAppDbContextFactory dbFactory, ICurrentUser currentUser, IAuditLogger audit)
{
    public async Task<IReadOnlyList<FloorListItem>> ListAsync(Guid projectId, CancellationToken ct = default)
    {
        currentUser.Require(Permissions.Projects.View);
        await using var db = await dbFactory.CreateAsync(ct);
        var floors = await db.Floors.AsNoTracking().Where(f => f.ProjectId == projectId).OrderBy(f => f.CreatedAt).ToListAsync(ct);
        var keys = floors.Select(f => f.Id.ToString()).ToList();
        var checks = await ChecksAsync(db, keys, ct);
        var lengths = (await db.FloorBeams.Where(b => keys.Contains(b.JwProjectSubDataId))
                .GroupBy(b => new { b.JwProjectSubDataId, b.WidthType })
                .Select(g => new { g.Key.JwProjectSubDataId, g.Key.WidthType, Length = g.Sum(b => b.Length) }).ToListAsync(ct))
            .ToLookup(x => x.JwProjectSubDataId);
        return floors.Select(f => new FloorListItem(f.Id, f.ProjectId, f.Name, f.BeamCount, f.PillarCount, f.KPillarCount,
            f.SinglePillarCount, f.BCount, f.BGCount, f.ExportCount, f.ScaleText, f.CreatedAt, f.CreatedByName,
            checks.GetValueOrDefault(f.Id.ToString(), new FloorCheck(0, 0, 0)))
        {
            BeamLength = new FloorBeamLength
            {
                W100 = lengths[f.Id.ToString()].Where(x => x.WidthType != BeamWidthType.W200).Sum(x => x.Length),
                W200 = lengths[f.Id.ToString()].Where(x => x.WidthType == BeamWidthType.W200).Sum(x => x.Length),
            },
        }).ToList();
    }

    /// <summary>要確認の階（ワークベンチの「対応が必要なもの」用）。</summary>
    public async Task<IReadOnlyList<(FloorListItem Floor, string ProjectName)>> NeedsCheckAsync(int take = 20, CancellationToken ct = default)
    {
        currentUser.Require(Permissions.Projects.View);
        await using var db = await dbFactory.CreateAsync(ct);
        var floors = await db.Floors.AsNoTracking().Include(f => f.Project).Where(f => !f.Project.IsDeleted)
            .OrderByDescending(f => f.CreatedAt).Take(200).ToListAsync(ct);
        var checks = await ChecksAsync(db, floors.Select(f => f.Id.ToString()).ToList(), ct);
        return floors.Select(f => (Floor: new FloorListItem(f.Id, f.ProjectId, f.Name, f.BeamCount, f.PillarCount, f.KPillarCount,
                    f.SinglePillarCount, f.BCount, f.BGCount, f.ExportCount, f.ScaleText, f.CreatedAt, f.CreatedByName,
                    checks.GetValueOrDefault(f.Id.ToString(), new FloorCheck(0, 0, 0))), ProjectName: f.Project.Name))
            .Where(x => x.Floor.Check.NeedsCheck).Take(take).ToList();
    }

    public async Task<FloorWorkbench> GetWorkbenchAsync(Guid floorId, CancellationToken ct = default)
    {
        currentUser.Require(Permissions.Projects.View);
        await using var db = await dbFactory.CreateAsync(ct);
        var f = await db.Floors.AsNoTracking().Include(x => x.Project).Include(x => x.SourceFile)
                    .FirstOrDefaultAsync(x => x.Id == floorId, ct) ?? throw new NotFoundException("階");
        var key = f.Id.ToString();

        var holeCounts = await (from h in db.FloorHoles
                                join b in db.FloorBeams on h.JwBeamDataId equals b.Id
                                where b.JwProjectSubDataId == key
                                group h by h.JwBeamDataId into g
                                select new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);

        var beams = (await db.FloorBeams.AsNoTracking().Where(b => b.JwProjectSubDataId == key).ToListAsync(ct))
            .Select(b => new BeamRow(b.Id, b.BeamCode, b.InitialBeamCode, b.GongQu, b.DirectionType, b.Length,
                b.StartTelosType, b.EndTelosType, holeCounts.GetValueOrDefault(b.Id), b.IsQiegeBeam, b.HasCsv,
                b.CenterPoint?.X ?? b.Location?.X ?? 0, b.CenterPoint?.Y ?? b.Location?.Y ?? 0, b.HasBFG, b.BaiFangGTBDistance, b.HasDroppedGExtraHole, b.WidthType))
            .OrderBy(b => b.BeamCode, NaturalComparer.Instance).ToList();

        var pillars = (await db.FloorPillars.AsNoTracking().Where(p => p.JwProjectSubDataId == key).ToListAsync(ct))
            .Select(p => new PillarRow(p.Id, p.PillarCode, p.BaseType, p.TaggTitle, p.Location?.X ?? 0, p.Location?.Y ?? 0))
            .OrderBy(p => p.PillarCode, NaturalComparer.Instance).ToList();

        var links = (await db.FloorLinkParts.AsNoTracking().Where(l => l.JwProjectSubDataId == key).ToListAsync(ct))
            .Select(l => new LinkPartRow(l.Id, l.GouJianType, l.BujianName, l.BeamId, l.IsNoBeam, l.Location?.X ?? 0, l.Location?.Y ?? 0))
            .OrderBy(l => l.Type).ThenBy(l => l.X).ThenBy(l => l.Y).ToList();

        var lianjies = (await db.FloorLianjies.AsNoTracking().Where(l => l.JwProjectSubDataId == key).ToListAsync(ct))
            .Select(l => new LianjieRow(l.Id, l.Length, l.Start.X, l.Start.Y, l.End.X, l.End.Y)).ToList();

        var warnings = string.IsNullOrEmpty(f.WarningsJson) ? [] : JsonSerializer.Deserialize<List<string>>(f.WarningsJson) ?? [];
        var check = new FloorCheck(beams.Count, pillars.Count, beams.Count(b => b.HoleCount == 0), beams.Count(b => b.DroppedGExtra));

        return new FloorWorkbench(f.Id, f.ProjectId, f.Project.Name, f.Name, f.ScaleText, f.SourceFile?.FileName, f.SourceFileId,
            f.CreatedAt, f.CreatedByName, warnings, f.ParseOptionsJson, f.ParseElapsedMs, check, f.KPillarType, f.BraceComponent,
            f.MinimalStrategy, f.ExportCount, beams, pillars, links, lianjies);
    }

    /// <summary>梁番号・工区・CSV 出力対象の修正（旧版 ChangeBeamCode / ChangeBeamGongqu / ChangeBeamHasCsv）。</summary>
    public async Task UpdateBeamAsync(BeamEditInput input, CancellationToken ct = default)
    {
        currentUser.Require(Permissions.Projects.Edit);
        await using var db = await dbFactory.CreateAsync(ct);
        var beam = await db.FloorBeams.FirstOrDefaultAsync(b => b.Id == input.BeamId, ct) ?? throw new NotFoundException("梁");
        if (!Guid.TryParse(beam.JwProjectSubDataId, out var floorId) || !await db.Floors.AnyAsync(f => f.Id == floorId, ct))
            throw new NotFoundException("階");

        var code = input.BeamCode.Trim();
        var gongqu = string.IsNullOrWhiteSpace(input.GongQu) ? "" : input.GongQu.Trim();
        var changes = new List<AuditChange>();
        if (beam.BeamCode != code) changes.Add(new("BeamCode", beam.BeamCode, code));
        if ((beam.GongQu ?? "") != gongqu) changes.Add(new("GongQu", beam.GongQu, gongqu));
        if (beam.HasCsv != input.HasCsv) changes.Add(new("HasCsv", beam.HasCsv.ToString(), input.HasCsv.ToString()));
        // 旧版 NewJwBeamForm.GDistance：G 端の 29／35 を保存（穴の位置は次に梁を読むときに計算し直される）
        var bfg = beam.HasBFG && input.BfgDistance is { } d && d != beam.BaiFangGTBDistance ? d : (BaiFangGTBDistanceType?)null;
        if (bfg is { } b) changes.Add(new("BfgDistance", beam.BaiFangGTBDistance.ToString(), b.ToString()));
        if (changes.Count == 0) return;

        beam.BeamCode = code;
        beam.GongQu = gongqu;
        beam.HasCsv = input.HasCsv;
        if (bfg is { } newBfg) beam.BaiFangGTBDistance = newBfg;
        await db.SaveChangesAsync(ct);
        if (bfg is not null)
        {
            // 位置が変わると G 端の追加穴を削除するか（要確認）も変わることがあるので、計算し直して保存する
            var floor = await db.Floors.AsNoTracking().FirstAsync(f => f.Id == floorId, ct);
            var data = await ExportService.LoadFloorDataAsync(db, floor, ct);
            var dropped = data.DataToCanvas(await ExportService.LoadSettingsAsync(db, ct), ExportService.ParseSettingsOf(floor))
                .Beams.FirstOrDefault(x => x.Id == beam.Id)?.HasDroppedGExtraHole;
            if (dropped is { } g && g != beam.HasDroppedGExtraHole)
            {
                beam.HasDroppedGExtraHole = g;
                await db.SaveChangesAsync(ct);
            }
        }

        await audit.LogAsync(new AuditEntry(AuditCategory.Data, AuditActions.Update, $"梁「{code}」を変更（{beam.FloorName}）")
        {
            EntityType = "FloorBeam", EntityId = beam.Id, Detail = changes,
        }, ct);
    }

    /// <summary>
    /// 範囲選択で選んだ梁の工区をまとめて設定する（旧版 Sub.GongquBatch。梁ごとに完了メッセージを出さず、まとめて 1 回保存する）。
    /// 空の工区は「未設定」。見つからない梁（削除済みなど）は数えるだけで、変更はしない。
    /// </summary>
    public async Task<GongquBatchResult> ChangeBeamsGongquAsync(IReadOnlyList<string> beamIds, string gongqu, CancellationToken ct = default)
    {
        currentUser.Require(Permissions.Projects.Edit);
        var ids = beamIds.Where(i => !string.IsNullOrEmpty(i)).Distinct().ToList();
        if (ids.Count == 0) return new GongquBatchResult(0, 0, 0);
        var target = string.IsNullOrWhiteSpace(gongqu) ? "" : gongqu.Trim();

        await using var db = await dbFactory.CreateAsync(ct);
        var beams = await db.FloorBeams.Where(b => ids.Contains(b.Id)).ToListAsync(ct);
        var changes = new List<AuditChange>();
        var overwritten = 0;
        foreach (var b in beams)
        {
            var before = b.GongQu ?? "";
            if (before == target) continue;
            if (before != "") overwritten++; // 別の工区から変えた梁
            changes.Add(new(b.BeamCode, before, target));
            b.GongQu = target;
        }
        if (changes.Count > 0)
        {
            await db.SaveChangesAsync(ct);
            var name = target == "" ? "未設定" : $"「{target}」";
            await audit.LogAsync(new AuditEntry(AuditCategory.Data, AuditActions.Update, $"梁 {changes.Count} 本の工区を{name}に変更")
            {
                EntityType = "FloorBeam", Detail = changes,
            }, ct);
        }
        return new GongquBatchResult(beams.Count, overwritten, ids.Count - beams.Count);
    }

    /// <summary>階を削除する（論理削除）。解析明細は追跡用に残し、工事の集計を再計算する。</summary>
    public async Task DeleteAsync(Guid floorId, CancellationToken ct = default)
    {
        currentUser.Require(Permissions.Projects.Delete);
        await using var db = await dbFactory.CreateAsync(ct);
        var floor = await db.Floors.FirstOrDefaultAsync(f => f.Id == floorId, ct) ?? throw new NotFoundException("階");
        var project = await db.Projects.FirstAsync(p => p.Id == floor.ProjectId, ct);
        db.Floors.Remove(floor);
        await ProjectStats.RecalculateAsync(db, project, removedFloorId: floor.Id, ct: ct);
        await db.SaveChangesAsync(ct);
    }

    private static async Task<Dictionary<string, FloorCheck>> ChecksAsync(IAppDbContext db, List<string> keys, CancellationToken ct)
    {
        if (keys.Count == 0) return [];
        var beams = await db.FloorBeams.Where(b => keys.Contains(b.JwProjectSubDataId))
            .GroupBy(b => b.JwProjectSubDataId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var pillars = await db.FloorPillars.Where(p => keys.Contains(p.JwProjectSubDataId))
            .GroupBy(p => p.JwProjectSubDataId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var noHole = await db.FloorBeams.Where(b => keys.Contains(b.JwProjectSubDataId) && !db.FloorHoles.Any(h => h.JwBeamDataId == b.Id))
            .GroupBy(b => b.JwProjectSubDataId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var dropped = await db.FloorBeams.Where(b => keys.Contains(b.JwProjectSubDataId) && b.HasDroppedGExtraHole)
            .GroupBy(b => b.JwProjectSubDataId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        return keys.ToDictionary(k => k, k => new FloorCheck(beams.GetValueOrDefault(k), pillars.GetValueOrDefault(k),
            noHole.GetValueOrDefault(k), dropped.GetValueOrDefault(k)));
    }
}

/// <summary>範囲選択の工区設定の結果。Updated＝対象の梁の本数、Overwritten＝別の工区から変えた本数、Missing＝見つからなかった本数。</summary>
public sealed record GongquBatchResult(int Updated, int Overwritten, int Missing);

/// <summary>梁番号などの自然順比較（B2 &lt; B10）。</summary>
internal sealed class NaturalComparer : IComparer<string?>
{
    public static readonly NaturalComparer Instance = new();

    public int Compare(string? x, string? y)
    {
        if (ReferenceEquals(x, y)) return 0;
        if (x is null) return -1;
        if (y is null) return 1;
        int i = 0, j = 0;
        while (i < x.Length && j < y.Length)
        {
            if (char.IsDigit(x[i]) && char.IsDigit(y[j]))
            {
                int si = i, sj = j;
                while (i < x.Length && char.IsDigit(x[i])) i++;
                while (j < y.Length && char.IsDigit(y[j])) j++;
                var c = long.Parse(x.AsSpan(si, Math.Min(i - si, 18))).CompareTo(long.Parse(y.AsSpan(sj, Math.Min(j - sj, 18))));
                if (c != 0) return c;
            }
            else
            {
                var c = x[i].CompareTo(y[j]);
                if (c != 0) return c;
                i++; j++;
            }
        }
        return (x.Length - i).CompareTo(y.Length - j);
    }
}
