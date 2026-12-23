using Jw.Application.Abstractions;
using Jw.Application.Auditing;
using Jw.Application.Budgets;
using Jw.Application.Common;
using Jw.Domain.Auditing;
using Jw.Domain.Authorization;
using Jw.Domain.Projects;
using JwCore;
using Microsoft.EntityFrameworkCore;

namespace Jw.Application.Floors;

/// <summary>梁統計の梁 1 本。Check＝要確認の内容（形状差・穴なし）。</summary>
public sealed record BeamStatsMember(string Id, Guid FloorId, string FloorName, string BeamCode, string InitialBeamCode, string GongQu,
    bool HasCsv, int Holes, double Length, BeamWidthType Width, string Ends, string Check);

/// <summary>梁番号ごとの 1 行。TotalMeters＝総長（m）、FloorCounts＝階ごとの本数（BeamStats.Floors と同じ並び）。</summary>
public sealed record BeamStatsRow(string BeamCode, string InitialBeamCode, int BeamCount, IReadOnlyList<int> FloorCounts, double Length, double XXLength,
    double TotalMeters, string Ends, string Holes, bool ShapeMismatch, int NoHole, int NoCsv, IReadOnlyList<BeamStatsMember> Members)
{
    public bool NeedsCheck => ShapeMismatch || NoHole > 0 || NoCsv > 0;

    public string Status
    {
        get
        {
            var parts = new List<string>();
            if (ShapeMismatch) parts.Add("形状差");
            if (NoHole > 0) parts.Add($"穴なし {NoHole}");
            if (NoCsv > 0) parts.Add($"CSV対象外 {NoCsv}");
            return parts.Count == 0 ? "OK" : string.Join("・", parts);
        }
    }
}

/// <summary>階ごとの本数と梁全長。</summary>
public sealed record BeamStatsFloor(string Name, int BeamCount, FloorBeamLength Length);

/// <summary>梁統計（工事全体の梁を梁番号ごとに集計）。</summary>
public sealed record BeamStats(Guid ProjectId, string ProjectName, IReadOnlyList<BeamStatsFloor> Floors, IReadOnlyList<BeamStatsRow> Rows)
{
    public int BeamCount => Rows.Sum(r => r.BeamCount);
    public double TotalMeters => Rows.Sum(r => r.TotalMeters);
}

/// <summary>梁リストの Excel（旧版 ShowAllBeams.WriteBeamListExcel と同じ内容）。</summary>
public interface IBeamListExporter
{
    byte[] Export(BeamStats stats, DateTime date);
}

/// <summary>梁統計（旧版 ShowAllBeams）。表示・確認のみで、データは書き換えない。</summary>
public sealed class BeamStatsService(IAppDbContextFactory dbFactory, ICurrentUser currentUser, IBeamListExporter exporter, IAuditLogger audit)
{
    public async Task<BeamStats> GetAsync(Guid projectId, CancellationToken ct = default)
    {
        currentUser.Require(Permissions.Projects.View);
        await using var db = await dbFactory.CreateAsync(ct);
        var project = await db.Projects.AsNoTracking().Where(p => p.Id == projectId).Select(p => p.Name).FirstOrDefaultAsync(ct)
                      ?? throw new NotFoundException("工事");
        var floors = (await db.Floors.AsNoTracking().Where(f => f.ProjectId == projectId).Select(f => new { f.Id, f.Name }).ToListAsync(ct))
            .OrderBy(f => f.Name, StringComparer.Ordinal).ToList();
        var floorOf = floors.ToDictionary(f => f.Id.ToString());
        var keys = floorOf.Keys.ToList();
        var beams = await db.FloorBeams.AsNoTracking().Where(b => keys.Contains(b.JwProjectSubDataId)).ToListAsync(ct);
        var holes = await (from h in db.FloorHoles
                           join b in db.FloorBeams on h.JwBeamDataId equals b.Id
                           where keys.Contains(b.JwProjectSubDataId)
                           group h by h.JwBeamDataId into g
                           select new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        int Holes(JwBeamData b) => holes.GetValueOrDefault(b.Id);

        var names = floors.Select(f => f.Name).Distinct().ToList();
        var rows = new List<BeamStatsRow>();
        foreach (var group in beams.GroupBy(b => b.BeamCode ?? ""))
        {
            var list = group.OrderBy(b => floorOf[b.JwProjectSubDataId].Name, StringComparer.Ordinal)
                .ThenBy(b => b.Location?.X).ThenBy(b => b.Location?.Y).ThenBy(b => b.Id, StringComparer.Ordinal).ToList();
            var first = list[0];
            var signatures = list.Select(b => b.BeamSignature ?? "").Where(s => s.Length > 0).ToList();
            // 形状の数が一番多いものを基準にし、違うものを「形状差」にする
            var majority = signatures.GroupBy(s => s).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault() ?? "";
            var mismatch = signatures.Distinct().Count() > 1;
            var counts = list.Select(Holes).Distinct().Order().ToList();
            var members = list.Select(b => new BeamStatsMember(b.Id, floorOf[b.JwProjectSubDataId].Id, floorOf[b.JwProjectSubDataId].Name,
                b.BeamCode ?? "", b.InitialBeamCode ?? "", b.GongQu ?? "", b.HasCsv, Holes(b), b.Length, b.WidthType, Ends(b),
                string.Join("・", new[] { mismatch && (b.BeamSignature ?? "") != majority ? "形状差" : "", Holes(b) == 0 ? "穴なし" : "" }.Where(s => s != "")))).ToList();
            rows.Add(new BeamStatsRow(group.Key, first.InitialBeamCode ?? "", list.Count, names.Select(n => members.Count(m => m.FloorName == n)).ToList(),
                first.Length, first.XXLength, list.Sum(b => b.Length) / 1000, string.Join("／", list.Select(Ends).Distinct()),
                counts.Count == 1 ? counts[0].ToString() : $"{counts[0]}～{counts[^1]}", mismatch, list.Count(b => Holes(b) == 0), list.Count(b => !b.HasCsv), members));
        }
        return new BeamStats(projectId, project,
            names.Select(n =>
            {
                var own = beams.Where(b => floorOf[b.JwProjectSubDataId].Name == n).ToList();
                return new BeamStatsFloor(n, own.Count, FloorBeamLength.Of(own));
            }).ToList(),
            rows.OrderBy(r => r.BeamCode, StringComparer.Ordinal).ToList());
    }

    /// <summary>梁リストの Excel（画面の絞り込みに関係なく全件）。</summary>
    public async Task<ExportedFile> ExportExcelAsync(Guid projectId, CancellationToken ct = default)
    {
        currentUser.Require(Permissions.Projects.Export);
        var stats = await GetAsync(projectId, ct);
        if (stats.Rows.Count == 0) throw new AppException("出力する梁がありません。");
        var content = exporter.Export(stats, DateTime.Now);
        await audit.LogAsync(new AuditEntry(AuditCategory.Action, "Export", $"梁リスト（Excel）を出力：{stats.ProjectName}")
        {
            EntityType = nameof(Project), EntityId = projectId.ToString(),
        }, ct);
        return new ExportedFile($"{ExportService.SafeName(stats.ProjectName)}_梁リスト.xlsx",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", content);
    }

    private static string Ends(JwBeamData b) =>
        $"{(b.HasStartSide ? b.StartTelosType.ToString() : "B")}–{(b.HasEndSide ? b.EndTelosType.ToString() : "B")}";
}
