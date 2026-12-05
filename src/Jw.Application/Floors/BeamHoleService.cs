using Jw.Application.Abstractions;
using Jw.Application.Auditing;
using Jw.Application.Common;
using Jw.Cad.Export;
using Jw.Domain.Auditing;
using Jw.Domain.Authorization;
using Jw.Domain.Projects;
using JwCore;
using Microsoft.EntityFrameworkCore;

namespace Jw.Application.Floors;

/// <summary>
/// 手動追加の穴の種類と位置。FromStartMm＝始芯（単体図で座標の小さい側の芯）から穴の中心までの距離（mm）。
/// KongNum：4（中心点・梁方向と上下に間距 56）／2（上下間距 56）。Top・Center・Bottom＝上フランジ・ウェブ・下フランジ。
/// </summary>
public sealed record ManualHoleInput(double FromStartMm, int KongNum, bool Top, bool Center, bool Bottom);

/// <summary>
/// 2026年12月6日 梁プレビューで穴を手動で追加・調整・削除する（旧版 jwtest 梁画面「穴追加」）。
/// 穴は FloorHoles（FirstCreateFrom = Manual）に保存し、次に梁を読むときに加工点・2D 図・CSV・3D に反映される。
/// </summary>
public sealed class BeamHoleService(IAppDbContextFactory dbFactory, ICurrentUser currentUser, IAuditLogger audit)
{
    public async Task<string> AddManualHoleAsync(Guid floorId, string beamId, ManualHoleInput input, CancellationToken ct = default)
    {
        currentUser.Require(Permissions.Projects.Edit);
        Validate(input);
        await using var db = await dbFactory.CreateAsync(ct);
        var (floor, beam) = await LoadAsync(db, floorId, beamId, ct);
        var loc = await LocateAsync(db, floor, beamId, input, ct);

        var row = new JwHoleData
        {
            Id = Guid.NewGuid().ToString(),
            JwBeamDataId = beam.Id,
            FirstCreateFrom = HoleCreateFrom.Manual,
            ChangeFrom = HoleCreateFrom.Manual,
            IsMachining = true,
        };
        Apply(row, input, loc);
        // 解析時の並び順（Seq）の後ろに付ける
        var keys = await db.FloorBeams.Where(b => b.JwProjectSubDataId == floor.Id.ToString()).Select(b => b.Id).ToListAsync(ct);
        var maxSeq = await db.FloorHoles.Where(h => keys.Contains(h.JwBeamDataId))
            .Select(h => (int?)EF.Property<int>(h, ParseRows.Seq)).MaxAsync(ct) ?? -1;
        db.FloorHoles.Add(row);
        db.Db.Entry(row).Property<int>(ParseRows.Seq).CurrentValue = maxSeq + 1;
        await db.SaveChangesAsync(ct);

        await audit.LogAsync(new AuditEntry(AuditCategory.Data, AuditActions.Create,
            $"梁「{beam.BeamCode}」に穴を手動追加（{floor.Name}・始芯から {Math.Round(input.FromStartMm):0} mm）")
        {
            EntityType = "FloorHole", EntityId = row.Id, Detail = input,
        }, ct);
        return row.Id;
    }

    /// <summary>手動追加の穴の位置・種類を変更する。</summary>
    public async Task UpdateManualHoleAsync(Guid floorId, string beamId, string holeId, ManualHoleInput input, CancellationToken ct = default)
    {
        currentUser.Require(Permissions.Projects.Edit);
        Validate(input);
        await using var db = await dbFactory.CreateAsync(ct);
        var (floor, beam) = await LoadAsync(db, floorId, beamId, ct);
        var row = await FindManualAsync(db, beam.Id, holeId, ct);
        var loc = await LocateAsync(db, floor, beamId, input, ct);
        Apply(row, input, loc);
        await db.SaveChangesAsync(ct);

        await audit.LogAsync(new AuditEntry(AuditCategory.Data, AuditActions.Update,
            $"梁「{beam.BeamCode}」の手動追加の穴を変更（{floor.Name}・始芯から {Math.Round(input.FromStartMm):0} mm）")
        {
            EntityType = "FloorHole", EntityId = row.Id, Detail = input,
        }, ct);
    }

    /// <summary>手動追加の穴を削除する（解析で作った穴は削除できない）。</summary>
    public async Task DeleteManualHoleAsync(Guid floorId, string beamId, string holeId, CancellationToken ct = default)
    {
        currentUser.Require(Permissions.Projects.Edit);
        await using var db = await dbFactory.CreateAsync(ct);
        var (floor, beam) = await LoadAsync(db, floorId, beamId, ct);
        var row = await FindManualAsync(db, beam.Id, holeId, ct);
        db.FloorHoles.Remove(row);
        await db.SaveChangesAsync(ct);

        await audit.LogAsync(new AuditEntry(AuditCategory.Data, AuditActions.Delete, $"梁「{beam.BeamCode}」の手動追加の穴を削除（{floor.Name}）")
        {
            EntityType = "FloorHole", EntityId = row.Id,
        }, ct);
    }

    private static void Validate(ManualHoleInput input)
    {
        if (input.KongNum is not (2 or 4)) throw new AppException("穴数は 4 または 2 を選んでください。");
        if (!input.Top && !input.Center && !input.Bottom) throw new AppException("追加位置（上・中・下）を 1 つ以上選んでください。");
    }

    private static void Apply(JwHoleData row, ManualHoleInput input, ManualHoleLocation loc)
    {
        row.Location = new NetTopologySuite.Geometries.Point(loc.X, loc.Y);
        row.KongNum = input.KongNum;
        row.HoleType = BeamManualHoles.HoleTypeOf(input.KongNum);
        row.HasTop = input.Top;
        row.HasCenter = input.Center;
        row.HasBottom = input.Bottom;
        row.IsMachining = true;
        row.Scale = loc.Scale;
        row.DirectionType = loc.Direction;
    }

    private static async Task<(Floor Floor, JwBeamData Beam)> LoadAsync(IAppDbContext db, Guid floorId, string beamId, CancellationToken ct)
    {
        var floor = await db.Floors.AsNoTracking().FirstOrDefaultAsync(f => f.Id == floorId, ct) ?? throw new NotFoundException("階");
        var beam = await db.FloorBeams.AsNoTracking().FirstOrDefaultAsync(b => b.Id == beamId && b.JwProjectSubDataId == floor.Id.ToString(), ct)
                   ?? throw new NotFoundException("梁");
        return (floor, beam);
    }

    private static async Task<JwHoleData> FindManualAsync(IAppDbContext db, string beamId, string holeId, CancellationToken ct) =>
        await db.FloorHoles.FirstOrDefaultAsync(h => h.Id == holeId && h.JwBeamDataId == beamId && h.FirstCreateFrom == HoleCreateFrom.Manual, ct)
        ?? throw new NotFoundException("手動追加の穴");

    /// <summary>今の階のデータ（穴を含む）から梁を組み立て、始芯からの距離を図面座標に直す。</summary>
    private static async Task<ManualHoleLocation> LocateAsync(IAppDbContext db, Floor floor, string beamId, ManualHoleInput input, CancellationToken ct)
    {
        var settings = await ExportService.LoadSettingsAsync(db, ct);
        var data = await ExportService.LoadFloorDataAsync(db, floor, ct);
        try
        {
            return BeamManualHoles.Locate(data, beamId, settings, ExportService.ParseSettingsOf(floor), input.FromStartMm, input.KongNum);
        }
        catch (InvalidOperationException ex)
        {
            throw new AppException(ex.Message);
        }
    }
}
