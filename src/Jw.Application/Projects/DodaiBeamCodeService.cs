using Jw.Application.Abstractions;
using Jw.Application.Auditing;
using Jw.Application.Common;
using Jw.Application.Floors;
using Jw.Domain.Auditing;
using Jw.Domain.Authorization;
using Jw.Domain.Projects;
using JwShapeCommon;
using Microsoft.EntityFrameworkCore;

namespace Jw.Application.Projects;

/// <summary>工事の土台梁符号の状態。どちらも無ければ図面を取り込めない。</summary>
public sealed record DodaiStatus(IReadOnlyList<string> Codes, bool NoDodaiBeamCode)
{
    public bool CanImport => Codes.Count > 0 || NoDodaiBeamCode;
}

/// <summary>入力した土台梁符号を整理した結果。Kept＝保存する符号、Merged＝同じ基準でまとめた符号、Invalid＝形式が違うもの。</summary>
public sealed record DodaiCodesPreview(IReadOnlyList<string> Kept, IReadOnlyList<(string Removed, string KeptAs)> Merged, IReadOnlyList<string> Invalid)
{
    private static readonly char[] Separators = ['\r', '\n', ',', '、', '，', '\t', ' ', '　', ';'];

    /// <summary>1 行に 1 つ、またはカンマ・空白などの区切りで入力された文字列を読む（旧版 DodaiBeamCodeForm と同じ）。</summary>
    public static DodaiCodesPreview Parse(string? text)
    {
        var (kept, merged, invalid) = BeamCodeRules.Consolidate((text ?? "").Split(Separators, StringSplitOptions.RemoveEmptyEntries));
        return new DodaiCodesPreview(kept, merged, invalid);
    }
}

/// <summary>保存の結果。Changed＝符号が変わった、ParsedFloors＝取り込み済みの階の数（変わっていれば付け直しを勧める）。</summary>
public sealed record DodaiSaveResult(bool Changed, int ParsedFloors);

/// <summary>
/// 土台梁符号の登録と、梁番号の一括付け直し（旧版 JwProjectMainService.Dodai）。
/// 建方図面の梁符号の基準が土台にあれば、土台の最大の尾字母の次へずらす（規則は BeamCodeRules）。
/// </summary>
public sealed class DodaiBeamCodeService(IAppDbContextFactory dbFactory, ICurrentUser currentUser, IAuditLogger audit)
{
    public async Task<DodaiStatus> GetAsync(Guid projectId, CancellationToken ct = default)
    {
        currentUser.Require(Permissions.Projects.View);
        await using var db = await dbFactory.CreateAsync(ct);
        var project = await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == projectId, ct) ?? throw new NotFoundException("工事");
        return new DodaiStatus(await CodesAsync(db, projectId, ct), project.NoDodaiBeamCode);
    }

    internal static Task<List<string>> CodesAsync(IAppDbContext db, Guid projectId, CancellationToken ct) =>
        db.DodaiBeamCodes.AsNoTracking().Where(d => d.ProjectId == projectId).OrderBy(d => d.SortNo).Select(d => d.BeamCode).ToListAsync(ct);

    /// <summary>
    /// 土台梁符号を保存する（全件入れ替え）。取り込む人が登録できるよう、取り込みの権限でも保存できる。
    /// </summary>
    public async Task<DodaiSaveResult> SaveAsync(Guid projectId, string? text, bool noDodaiBeamCode, CancellationToken ct = default)
    {
        if (!currentUser.HasPermission(Permissions.Projects.Import)) currentUser.Require(Permissions.Projects.Edit);
        var preview = noDodaiBeamCode ? new DodaiCodesPreview([], [], []) : DodaiCodesPreview.Parse(text);
        if (preview.Invalid.Count > 0)
            throw new AppException("梁符号の形式ではないものがあります。直してから保存してください：" + string.Join("、", preview.Invalid));
        if (!noDodaiBeamCode && preview.Kept.Count == 0)
            throw new AppException("土台梁符号を 1 つ以上入力するか、「土台梁符号なし（確認済み）」にチェックしてください。");
        if (preview.Kept.FirstOrDefault(c => c.Length > 50) is { } tooLong)
            throw new AppException($"梁符号が長すぎます：{tooLong[..20]}…");

        await using var db = await dbFactory.CreateAsync(ct);
        var project = await db.Projects.FirstOrDefaultAsync(p => p.Id == projectId, ct) ?? throw new NotFoundException("工事");
        var old = await db.DodaiBeamCodes.Where(d => d.ProjectId == projectId).OrderBy(d => d.SortNo).ToListAsync(ct);
        var before = old.Select(d => d.BeamCode).ToList();
        var changed = !before.Order(StringComparer.Ordinal).SequenceEqual(preview.Kept.Order(StringComparer.Ordinal), StringComparer.Ordinal);
        if (changed)
        {
            // 残る符号は並び順だけ直し、差分だけを追加・削除する（同じ符号の削除と追加が一意制約でぶつからないように）
            foreach (var d in old.Where(d => !preview.Kept.Contains(d.BeamCode))) db.DodaiBeamCodes.Remove(d);
            for (var i = 0; i < preview.Kept.Count; i++)
            {
                var row = old.FirstOrDefault(d => d.BeamCode == preview.Kept[i]);
                if (row is null) db.DodaiBeamCodes.Add(new DodaiBeamCode { ProjectId = projectId, BeamCode = preview.Kept[i], SortNo = i });
                else row.SortNo = i;
            }
        }
        project.NoDodaiBeamCode = noDodaiBeamCode;
        await db.SaveChangesAsync(ct);

        if (changed)
            await audit.LogAsync(new AuditEntry(AuditCategory.Data, AuditActions.Update, $"土台梁符号を変更：{project.Name}（{preview.Kept.Count} 件）")
            {
                EntityType = nameof(Project), EntityId = projectId.ToString(),
                Detail = new List<AuditChange> { new("DodaiBeamCodes", string.Join("、", before), string.Join("、", preview.Kept)) },
            }, ct);
        return new DodaiSaveResult(changed, await db.Floors.CountAsync(f => f.ProjectId == projectId, ct));
    }

    /// <summary>
    /// 工事全体の梁番号を付け直す：土台梁符号で初期梁符号をずらし直し、解析時と同じ規則で最終梁符号を付ける。
    /// 初期梁符号が無い古いデータはそのまま。手で直した梁番号も規則どおりに戻る。変わった梁の本数を返す。
    /// </summary>
    public async Task<int> RenumberAsync(Guid projectId, CancellationToken ct = default)
    {
        currentUser.Require(Permissions.Projects.Edit);
        await using var db = await dbFactory.CreateAsync(ct);
        var project = await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == projectId, ct) ?? throw new NotFoundException("工事");
        var floors = await db.Floors.AsNoTracking().Where(f => f.ProjectId == projectId).OrderBy(f => f.CreatedAt).Select(f => f.Id).ToListAsync(ct);
        if (floors.Count == 0) throw new AppException("取り込み済みの階がありません。");

        // 同じ初期符号の中の A・B・C は出てきた順に付くので、階の取り込み順・解析時の並び順で読む（何度実行しても同じ結果になる）
        var beams = new List<JwCore.JwBeamData>();
        foreach (var key in floors.Select(id => id.ToString()))
            beams.AddRange(await db.FloorBeams.Where(b => b.JwProjectSubDataId == key).InOrder().ToListAsync(ct));
        beams = beams.Where(b => !string.IsNullOrEmpty(b.InitialBeamCode) || !string.IsNullOrEmpty(b.RawInitialBeamCode)).ToList();

        var before = beams.ToDictionary(b => b.Id, b => b.BeamCode);
        var reserved = BeamCodeRules.BuildReserved(await CodesAsync(db, projectId, ct));
        foreach (var b in beams)
        {
            if (string.IsNullOrEmpty(b.RawInitialBeamCode)) b.RawInitialBeamCode = b.InitialBeamCode;
            b.InitialBeamCode = BeamCodeRules.Shift(b.RawInitialBeamCode, reserved, out var shifted);
            b.IsDodaiShifted = shifted;
        }
        BeamCodeRules.Assign(beams, b => b.InitialBeamCode, b => b.IsDodaiShifted, b => b.BeamSignature, (b, code) => b.BeamCode = code);
        await db.SaveChangesAsync(ct);

        var changes = beams.Where(b => before[b.Id] != b.BeamCode)
            .Select(b => new AuditChange($"{b.FloorName}", before[b.Id], b.BeamCode)).ToList();
        await audit.LogAsync(new AuditEntry(AuditCategory.Action, "BeamRenumber", $"梁番号の一括付け直し：{project.Name}（{changes.Count} 本を変更）")
        {
            EntityType = nameof(Project), EntityId = projectId.ToString(), Detail = changes,
        }, ct);
        return changes.Count;
    }
}
