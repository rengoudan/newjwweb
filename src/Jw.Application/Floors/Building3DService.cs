using System.Text.Json;
using Jw.Application.Abstractions;
using Jw.Application.Common;
using Jw.Cad.Beam3D;
using Jw.Domain.Authorization;
using Jw.Domain.Projects;
using Microsoft.EntityFrameworkCore;

namespace Jw.Application.Floors;

/// <summary>建物全体の 3D。Floors は下の階から。Offsets＝手で調整した位置（無い階は自動で合わせる）。</summary>
public sealed record Building3DModel(string ProjectName, double FloorHeight, IReadOnlyList<BuildingFloor> Floors, IReadOnlyDictionary<string, double[]> Offsets);

/// <summary>
/// 建物全体の 3D 表示（旧版 Building3DForm）。階高・階の順・位置合わせは工事ごとに保存し、全員で共有する。
/// 見るだけなら工事の閲覧権限、見せ方の保存には編集権限が要る。
/// </summary>
public sealed class Building3DService(IAppDbContextFactory dbFactory, ICurrentUser currentUser, TimeProvider clock)
{
    public const double MinFloorHeight = 300, MaxFloorHeight = 20000, MaxOffset = 10_000_000;

    public async Task<Building3DModel> GetAsync(Guid projectId, CancellationToken ct = default)
    {
        currentUser.Require(Permissions.Projects.View);
        await using var db = await dbFactory.CreateAsync(ct);
        var project = await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == projectId, ct) ?? throw new NotFoundException("工事");
        var view = await db.ProjectViews3D.AsNoTracking().FirstOrDefaultAsync(v => v.ProjectId == projectId, ct);
        var settings = await ExportService.LoadSettingsAsync(db, ct);
        var rows = await db.Floors.AsNoTracking().Where(f => f.ProjectId == projectId).OrderBy(f => f.CreatedAt).ToListAsync(ct);

        var floors = new List<BuildingFloor>();
        foreach (var f in rows)
            floors.Add(BuildingBuilder.Build(await ExportService.LoadFloorDataAsync(db, f, ct), settings, ExportService.ParseSettingsOf(f)));
        return new Building3DModel(project.Name, view?.FloorHeight ?? BuildingBuilder.DefaultFloorHeight,
            FloorOrder.Sort(floors, f => f.Name, f => f.Id, Read<List<string>>(view?.FloorOrderJson)), Read<Dictionary<string, double[]>>(view?.OffsetsJson));
    }

    public Task SaveFloorHeightAsync(Guid projectId, double height, CancellationToken ct = default) =>
        height is >= MinFloorHeight and <= MaxFloorHeight
            ? UpdateAsync(projectId, v => v.FloorHeight = height, ct)
            : throw new AppException($"階高は {MinFloorHeight:0}～{MaxFloorHeight:0} mm で入力してください。");

    /// <param name="floorIds">下の階から順。</param>
    public Task SaveFloorOrderAsync(Guid projectId, IReadOnlyList<string> floorIds, CancellationToken ct = default) =>
        UpdateAsync(projectId, v => v.FloorOrderJson = JsonSerializer.Serialize(floorIds), ct);

    /// <summary>階の位置の調整を保存する。offset が null なら調整を消して自動に戻す。</summary>
    public Task SaveOffsetAsync(Guid projectId, string floorId, double[]? offset, CancellationToken ct = default)
    {
        if (offset is not null && (offset.Length != 2 || offset.Any(o => !double.IsFinite(o) || Math.Abs(o) > MaxOffset)))
            throw new AppException("位置の調整の値が正しくありません。");
        return UpdateAsync(projectId, v =>
        {
            var all = Read<Dictionary<string, double[]>>(v.OffsetsJson);
            if (offset is null) all.Remove(floorId); else all[floorId] = offset;
            v.OffsetsJson = JsonSerializer.Serialize(all);
        }, ct);
    }

    /// <summary>変えた項目だけを、今の保存内容に反映する（ほかの人が同時に別の項目を変えても消さない）。</summary>
    private async Task UpdateAsync(Guid projectId, Action<ProjectView3D> change, CancellationToken ct)
    {
        currentUser.Require(Permissions.Projects.Edit);
        await using var db = await dbFactory.CreateAsync(ct);
        if (!await db.Projects.AnyAsync(p => p.Id == projectId, ct)) throw new NotFoundException("工事");
        var view = await db.ProjectViews3D.FirstOrDefaultAsync(v => v.ProjectId == projectId, ct);
        if (view is null) db.ProjectViews3D.Add(view = new ProjectView3D { ProjectId = projectId });
        change(view);
        view.ModifiedAt = clock.GetUtcNow();
        view.ModifiedByName = currentUser.UserName;
        await db.SaveChangesAsync(ct);
    }

    private static T Read<T>(string? json) where T : new() =>
        string.IsNullOrEmpty(json) ? new T() : JsonSerializer.Deserialize<T>(json) ?? new T();
}
