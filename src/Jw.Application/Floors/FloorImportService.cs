using Microsoft.Extensions.Logging;
using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text.Json;
using Jw.Application.Abstractions;
using Jw.Application.Auditing;
using Jw.Application.Common;
using Jw.Application.Customers;
using Jw.Application.Files;
using Jw.Cad.Export;
using Jw.Cad.Parsing;
using Jw.Domain.Auditing;
using Jw.Domain.Authorization;
using Jw.Domain.Common;
using Jw.Domain.Files;
using Jw.Domain.Projects;
using JwCore;
using JwShapeCommon;
using ProjectStatus = Jw.Domain.Common.ProjectStatus;
using Microsoft.EntityFrameworkCore;

namespace Jw.Application.Floors;

public sealed record UploadedFile(Guid Id, string FileName, long Size);

/// <summary>取り込み画面の初期表示に必要な情報。</summary>
public sealed record ImportContext(
    Guid ProjectId, string ProjectName, string? CustomerName, Guid? CustomerId,
    string? BlockedReason, ParseSettingInput? CustomerSettings, IReadOnlyList<string> ExistingFloors, string SuggestedFloorName,
    IReadOnlyList<string> DodaiBeamCodes);

/// <summary>
/// 取り込みの指定。旧版（WinForms）と同じく、使用者が指定するのは図面と階名だけ。
/// 解析設定（線色・K 柱種別など）は顧客の解析設定と自動解析が決める。
/// </summary>
public sealed class ImportInput
{
    public Guid ProjectId { get; set; }
    public Guid FileId { get; set; }

    /// <summary>階名の初期値（解析が終わってから画面で変更できる）。</summary>
    [StringLength(100)]
    public string FloorName { get; set; } = "";

    /// <summary>面積 0 の候補矩形を除外する（既定）。</summary>
    public bool ExcludeDegenerateRectangles { get; set; } = true;
}

/// <summary>
/// 図面の取り込み：アップロード → 解析ジョブ開始（バックグラウンド）→ 結果確認 → 保存。
/// 解析設定は工事の顧客の「解析設定」に、取り込みごとの指定を加えたもの。
/// </summary>
public sealed class FloorImportService(
    IAppDbContextFactory dbFactory, ICurrentUser currentUser, IFileStore files, IParseJobs jobs,
    IAuditLogger audit, TimeProvider clock, Microsoft.Extensions.Logging.ILogger<FloorImportService> logger)
{
    public const long MaxFileSize = 50L * 1024 * 1024;

    /// <summary>解析設定が未登録の顧客で使う「継手の近接距離」（旧版 NewCustomerNearSpliteMax）。</summary>
    public const double NewCustomerNearSplitMax = 5;

    public async Task<UploadedFile> UploadAsync(Stream content, string fileName, CancellationToken ct = default)
    {
        currentUser.Require(Permissions.Projects.Import);
        if (!string.Equals(Path.GetExtension(fileName), ".jww", StringComparison.OrdinalIgnoreCase))
            throw new AppException("JW_CAD の図面ファイル（.jww）を選択してください。");

        // ハッシュを計算しながら保存する
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, ct);
        if (buffer.Length == 0) throw new AppException("ファイルが空です。");
        if (buffer.Length > MaxFileSize) throw new AppException("ファイルが大きすぎます（上限 50MB）。");
        var hash = Convert.ToHexString(SHA256.HashData(buffer.ToArray())).ToLowerInvariant();
        buffer.Position = 0;
        var key = await files.SaveAsync(buffer, ".jww", ct);

        await using var db = await dbFactory.CreateAsync(ct);
        var file = new StoredFile
        {
            FileName = Path.GetFileName(fileName),
            ContentType = "application/octet-stream",
            Size = buffer.Length,
            Sha256 = hash,
            StorageKey = key,
            Purpose = "drawing",
            UploadedAt = clock.GetUtcNow().UtcDateTime,
            UploadedById = currentUser.Id,
            UploadedByName = currentUser.UserName,
        };
        db.StoredFiles.Add(file);
        await db.SaveChangesAsync(ct);
        return new UploadedFile(file.Id, file.FileName, file.Size);
    }

    public async Task<ImportContext> PrepareAsync(Guid projectId, CancellationToken ct = default)
    {
        currentUser.Require(Permissions.Projects.Import);
        await using var db = await dbFactory.CreateAsync(ct);
        var p = await db.Projects.AsNoTracking().Include(x => x.Customer).ThenInclude(c => c!.ParseSetting)
                    .FirstOrDefaultAsync(x => x.Id == projectId, ct) ?? throw new NotFoundException("工事");
        var floors = await db.Floors.AsNoTracking().Where(f => f.ProjectId == projectId)
            .OrderBy(f => f.CreatedAt).Select(f => f.Name).ToListAsync(ct);

        ParseSettingInput? settings = null;
        if (p.Customer?.ParseSetting is { } s)
            settings = new ParseSettingInput
            {
                CustomerId = s.CustomerId, Exists = true,
                BeamColor = s.BeamColor, BeamTextColor = s.BeamTextColor, PillarColor = s.PillarColor, PillarPenStyle = s.PillarPenStyle,
                PillarRecognition = s.PillarRecognition, SplitColor = s.SplitColor, SplitPenStyle = s.SplitPenStyle,
                SplitRecognition = s.SplitRecognition, NearSplitMax = s.NearSplitMax, DownPillarColor = s.DownPillarColor,
                BraceColor = s.BraceColor, BraceOrigin = s.BraceOrigin, BraceComponent = s.BraceComponent, Gap200 = s.Gap200,
            };
        var dodai = await Projects.DodaiBeamCodeService.CodesAsync(db, projectId, ct);

        var blocked = p.ImportBlockedReason()
                      ?? (p.CustomerId is null ? "工事に顧客が設定されていません。工事を編集して顧客を選んでください。" : null)
                      ?? (dodai.Count == 0 && !p.NoDodaiBeamCode ? "土台梁符号が未登録です。建方図面を取り込む前に、工事の画面で土台梁符号を登録してください。" : null);

        var suggested = Enumerable.Range(1, 200).Select(i => $"{i}階").First(n => !floors.Contains(n));
        return new ImportContext(p.Id, p.Name, p.Customer?.CompanyName, p.CustomerId, blocked, settings, floors, suggested, dodai);
    }

    /// <summary>解析ジョブを開始してジョブ ID を返す。</summary>
    public async Task<Guid> StartAsync(ImportInput input, CancellationToken ct = default)
    {
        currentUser.Require(Permissions.Projects.Import);
        var ctx = await PrepareAsync(input.ProjectId, ct);
        if (ctx.BlockedReason is not null) throw new AppException(ctx.BlockedReason);
        var floorName = input.FloorName.Trim();
        if (ctx.ExistingFloors.Contains(floorName)) throw new AppException($"階「{floorName}」は既に取り込まれています。");

        await using var db = await dbFactory.CreateAsync(ct);
        var file = await db.StoredFiles.AsNoTracking().FirstOrDefaultAsync(f => f.Id == input.FileId, ct)
                   ?? throw new NotFoundException("図面ファイル");
        var styles = await LoadStylesAsync(db, ct);
        var rules = await Settings.ParseRuleService.LoadAsync(db, ct);

        // 解析設定は顧客の解析設定から。K 柱種別・線色などは自動解析が図面から決める（手動の指定は持たない）。
        // 顧客の解析設定が未登録なら、旧版と同じ初期値（継手の近接距離 5）と図面の推定で解析する。
        var s = ctx.CustomerSettings ?? new ParseSettingInput { NearSplitMax = NewCustomerNearSplitMax };
        var options = new ParseOptions
        {
            BeamColor = s.BeamColor, BeamTextColor = s.BeamTextColor,
            PillarColor = s.PillarColor, PillarPenStyle = s.PillarPenStyle, PillarRecognition = (PillarDrawingMethod)s.PillarRecognition,
            SplitColor = s.SplitColor, SplitPenStyle = s.SplitPenStyle, SplitRecognition = (PillarDrawingMethod)s.SplitRecognition,
            NearSplitMax = s.NearSplitMax, DownPillarColor = s.DownPillarColor, BraceColor = s.BraceColor,
            BraceOrigin = (LianjieParsingMethod)s.BraceOrigin, BraceComponent = (LianjieCompentType)s.BraceComponent,
            ExcludeDegenerateRectangles = input.ExcludeDegenerateRectangles,
            Gap200 = s.Gap200, Rules = rules, DodaiBeamCodes = ctx.DodaiBeamCodes,
        };

        var job = new ParseJob
        {
            Id = Guid.NewGuid(), ProjectId = ctx.ProjectId, FloorName = floorName, FileId = file.Id, FileName = file.FileName,
            FilePath = files.GetFullPath(file.StorageKey), Options = options,
            OwnerUserId = currentUser.Id, OwnerUserName = currentUser.UserName,
            AutoParse = true,
            StyleCandidates = styles,
            CustomerId = ctx.CustomerId, HasCustomerSettings = ctx.CustomerSettings is not null,
        };
        jobs.Enqueue(job);

        await audit.LogAsync(new AuditEntry(AuditCategory.Action, "ParseStart", $"図面解析を開始：{ctx.ProjectName} {floorName}（{file.FileName}）")
        {
            EntityType = nameof(Project), EntityId = ctx.ProjectId.ToString(), Detail = options,
        }, ct);
        return job.Id;
    }

    /// <summary>試行結果から別の候補を選び、その設定で解析し直す（自動の試行はしない）。元の解析結果は破棄する。</summary>
    public async Task<Guid> ReparseAsync(Guid jobId, TrialSettings settings, CancellationToken ct = default)
    {
        currentUser.Require(Permissions.Projects.Import);
        var old = GetJob(jobId);
        if (old.Status != ParseJobStatus.Succeeded) throw new AppException("解析が完了していません。");
        if (old.Saved) throw new AppException("この解析結果は既に保存されています。");

        var job = new ParseJob
        {
            Id = Guid.NewGuid(), ProjectId = old.ProjectId, FloorName = old.FloorName, FileId = old.FileId, FileName = old.FileName,
            FilePath = old.FilePath, Options = settings.Apply(old.Options),
            OwnerUserId = currentUser.Id, OwnerUserName = currentUser.UserName,
            AutoParse = false, StyleCandidates = old.StyleCandidates, CustomerId = old.CustomerId, HasCustomerSettings = old.HasCustomerSettings,
        };
        job.SetAutoResult(AutoParser.Describe(settings, "試行結果から選び直し"), false, old.Fingerprint, settings, old.Trials);
        jobs.Remove(old.Id);
        jobs.Enqueue(job);

        await audit.LogAsync(new AuditEntry(AuditCategory.Action, "ParseReparse", $"試行結果から選び直して解析：{old.FileName}（{old.FloorName}）")
        {
            EntityType = nameof(Project), EntityId = old.ProjectId.ToString(), Detail = settings,
        }, ct);
        return job.Id;
    }

    /// <summary>画法の記憶を読む（新しく使われたものから上限まで）。</summary>
    private static async Task<List<StyleCandidate>> LoadStylesAsync(IAppDbContext db, CancellationToken ct)
    {
        var rows = await db.DrawingStyles.AsNoTracking().OrderByDescending(s => s.LastUsed)
            .Take(DrawingStyleMatching.MaxProfiles).ToListAsync(ct);
        return rows.Select(ToCandidate).ToList();
    }

    private static StyleCandidate ToCandidate(DrawingStyle s) => new(
        s.Id, s.CustomerId, s.Source, s.LastUsed, JsonSerializer.Deserialize<double[]>(s.Fingerprint) ?? [],
        new TrialSettings(s.BeamColor, s.PillarColor, (PillarDrawingMethod)s.PillarMethod, s.CuttingColor, (PillarDrawingMethod)s.CuttingMethod,
                          s.DownPillarColor, s.LianjieColor, (LianjieParsingMethod)s.LianjieMethod));

    private static void CopySettings(DrawingStyle row, TrialSettings t)
    {
        row.BeamColor = t.Beam; row.PillarColor = t.Pillar; row.PillarMethod = (int)t.PillarMethod;
        row.CuttingColor = t.Cutting; row.CuttingMethod = (int)t.CuttingMethod; row.DownPillarColor = t.DownPillar;
        row.LianjieColor = t.Lianjie; row.LianjieMethod = (int)t.LianjieMethod;
    }

    /// <summary>
    /// 保存した図面の画法と使った設定を覚える。同じ顧客でほぼ同じ指紋の画法があれば更新、無ければ追加し、上限を超えたら古いものから消す。
    /// </summary>
    private async Task RememberStyleAsync(IAppDbContext db, ParseJob job, CancellationToken ct)
    {
        if (job.Fingerprint is null || job.Chosen is null) return;
        try
        {
            var rows = await db.DrawingStyles.OrderByDescending(s => s.LastUsed).Take(DrawingStyleMatching.MaxProfiles).ToListAsync(ct);
            var now = clock.GetUtcNow().UtcDateTime;
            var same = DrawingStyleMatching.FindSame(rows.Select(ToCandidate).ToList(), job.Fingerprint, job.CustomerId);
            if (same is not null)
            {
                var row = rows.First(r => r.Id == same.Id);
                CopySettings(row, job.Chosen);
                row.Source = job.FileName; row.LastUsed = now; row.Uses++;
            }
            else
            {
                var row = new DrawingStyle
                {
                    CustomerId = job.CustomerId, Source = job.FileName, Created = now, LastUsed = now, Uses = 1,
                    Fingerprint = JsonSerializer.Serialize(job.Fingerprint),
                };
                CopySettings(row, job.Chosen);
                db.DrawingStyles.Add(row);
                // 追加で上限を超えるぶん、最後に使った日時が古いものから消す
                foreach (var old in rows.OrderBy(r => r.LastUsed).Take(Math.Max(0, rows.Count - DrawingStyleMatching.MaxProfiles + 1)))
                    db.DrawingStyles.Remove(old);
            }
            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // 画法の記憶に失敗しても、解析結果の保存は有効
            logger.LogWarning(ex, "画法の記憶に保存できませんでした {File}", job.FileName);
        }
    }

    /// <summary>顧客の解析設定が未登録なら、この図面で使った設定を登録する（登録済みの設定は変えない）。</summary>
    private static async Task RegisterCustomerSettingsAsync(IAppDbContext db, ParseJob job, CancellationToken ct)
    {
        if (job.HasCustomerSettings || job.CustomerId is not { } customerId || job.Chosen is not { } chosen) return;
        if (await db.CustomerParseSettings.AnyAsync(s => s.CustomerId == customerId, ct)) return;
        var o = chosen.Apply(job.Options);
        db.CustomerParseSettings.Add(new Jw.Domain.Customers.CustomerParseSetting
        {
            CustomerId = customerId,
            BeamColor = o.BeamColor, BeamTextColor = o.BeamTextColor,
            PillarColor = o.PillarColor, PillarPenStyle = o.PillarPenStyle, PillarRecognition = (ShapeRecognition)o.PillarRecognition,
            SplitColor = o.SplitColor, SplitPenStyle = o.SplitPenStyle, SplitRecognition = (ShapeRecognition)o.SplitRecognition,
            NearSplitMax = o.NearSplitMax, DownPillarColor = o.DownPillarColor, BraceColor = o.BraceColor,
            BraceOrigin = (BraceOrigin)o.BraceOrigin, BraceComponent = (BraceComponent)o.BraceComponent, Gap200 = o.Gap200,
        });
    }

    public ParseJob GetJob(Guid jobId)
    {
        currentUser.Require(Permissions.Projects.Import);
        return jobs.Get(jobId) ?? throw new AppException("解析結果が見つかりません。時間がたって破棄された可能性があります。もう一度取り込んでください。");
    }

    /// <summary>
    /// 保存前の解析結果のプレビュー（解析結果を元の図面の上に重ねる）。取り込み画面で使用者が内容を照合するためのもの。
    /// </summary>
    /// <summary>自動解析の過程の表示用：解析中の図面を線色ごとの図形にする（解析結果は使わない。原図の縮図）。</summary>
    public async Task<ColorPreviewDrawing> GetJobDrawingAsync(Guid jobId, CancellationToken ct = default)
    {
        var job = GetJob(jobId);
        var stats = await Task.Run(() => JwwColorStats.Read(job.FilePath), ct);
        return ColorPreviewService.BuildDrawing(stats);
    }

    public async Task<FloorSceneData> GetJobSceneAsync(Guid jobId, CancellationToken ct = default)
    {
        var job = GetJob(jobId);
        if (job.Status != ParseJobStatus.Succeeded || job.Result is not { } r) throw new AppException("解析が完了していません。");
        var sub = r.Floor;
        IReadOnlyList<TopFaceHole> topHoles;
        await using (var db = await dbFactory.CreateAsync(ct))
        {
            var settings = await ExportService.LoadSettingsAsync(db, ct);
            topHoles = TopHolesOfJob(r, settings, job.Options.ToSettings());
        }
        var scene = FloorSceneService.Build(sub.Scale, sub.Location?.X ?? 0, sub.Location?.Y ?? 0, sub.Width, sub.Height,
            r.Beams, r.Holes, r.Pillars, r.LinkParts, r.Lianjies, r.DownPillars, r.Cuttings, topHoles);
        try
        {
            var stats = await Task.Run(() => JwwColorStats.Read(job.FilePath), ct);
            return FloorSceneService.WithBackground(scene, stats);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // 下絵が読めなくても解析結果だけは表示する
            return scene;
        }
    }

    /// <summary>
    /// 保存前の解析結果から、梁の上面の穴を求める（保存済みの階と同じく、旧版の画布を復元して求める）。
    /// 階の見出しは複製し、梁に一時的に付けた穴・梁の明細は終わったら外す（保存時に二重に登録しないため）。
    /// </summary>
    private static IReadOnlyList<TopFaceHole> TopHolesOfJob(FloorParseResult r, ExportSettings settings, ParseSettings parseSettings)
    {
        var f = r.Floor;
        var sub = new JwProjectSubData
        {
            Id = f.Id, FloorName = f.FloorName, Biaochi = f.Biaochi, Scale = f.Scale, MarkBeam = f.MarkBeam,
            Location = f.Location, Width = f.Width, Height = f.Height, DirectionType = f.DirectionType,
            BeamCount = r.Beams.Count, HorizontalBeamsCount = f.HorizontalBeamsCount, VerticalBeamsCount = f.VerticalBeamsCount,
            PillarCount = f.PillarCount, KPillarCount = f.KPillarCount, SinglePillarCount = f.SinglePillarCount,
            BCount = f.BCount, BGCount = f.BGCount,
            KPillarType = f.KPillarType, LianjieCompentType = f.LianjieCompentType, MinimalStrategy = f.MinimalStrategy,
        };
        lock (r)
        {
            try
            {
                FloorDataBuilder.Build(sub, r.Beams, r.Holes, r.BeamVerticals, r.Pillars, r.LinkParts, r.Lianjies,
                    r.DownPillars, r.Cuttings, r.AddedHoleMarks);
                return FloorSceneService.TopHolesOf(sub, settings, parseSettings);
            }
            finally
            {
                foreach (var b in r.Beams)
                {
                    b.JwHoles.Clear();
                    b.JwBeamVerticalDatas.Clear();
                }
            }
        }
    }

    public void Discard(Guid jobId)
    {
        currentUser.Require(Permissions.Projects.Import);
        jobs.Remove(jobId);
    }

    /// <summary>解析結果を階として保存し、工事の集計を更新する。</summary>
    /// <summary>
    /// 解析結果を階として保存する。階名は解析が終わってから使用者が決めたもの（省略時は取り込み時の階名）。
    /// </summary>
    public async Task<Guid> SaveAsync(Guid jobId, string? floorName = null, CancellationToken ct = default)
    {
        currentUser.Require(Permissions.Projects.Import);
        var job = GetJob(jobId);
        if (job.Status != ParseJobStatus.Succeeded || job.Result is null) throw new AppException("解析が完了していません。");
        var name = (floorName ?? job.FloorName).Trim();
        if (name.Length == 0) throw new AppException("階名を入力してください。");
        if (name.Length > 100) throw new AppException("階名は 100 文字以内で入力してください。");
        if (!job.TryMarkSaved()) throw new AppException("この解析結果は既に保存されています。");

        try
        {
            await using var db = await dbFactory.CreateAsync(ct);
            var project = await db.Projects.FirstOrDefaultAsync(p => p.Id == job.ProjectId, ct) ?? throw new NotFoundException("工事");
            if (project.ImportBlockedReason() is { } blocked) throw new AppException(blocked);
            if (await db.Floors.AnyAsync(f => f.ProjectId == project.Id && f.Name == name, ct))
                throw new AppException($"階「{name}」は既に取り込まれています。");

            var r = job.Result;
            var sub = r.Floor;
            var floor = new Floor
            {
                ProjectId = project.Id, Name = name, SourceFileId = job.FileId,
                BeamCount = r.Beams.Count,
                HorizontalBeamsCount = r.Beams.Count(b => b.DirectionType == BeamDirectionType.Horizontal),
                VerticalBeamsCount = r.Beams.Count(b => b.DirectionType == BeamDirectionType.Vertical),
                PillarCount = r.Pillars.Count,
                KPillarCount = r.Pillars.Count(p => p.BaseType == PillarBaseType.KPillar),
                SinglePillarCount = r.Pillars.Count(p => p.BaseType == PillarBaseType.SinglePillar),
                BCount = sub.BCount, BGCount = sub.BGCount,
                Scale = sub.Scale, ScaleText = sub.Biaochi, MarkBeam = sub.MarkBeam,
                LocationX = sub.Location?.X ?? 0, LocationY = sub.Location?.Y ?? 0, Width = sub.Width, Height = sub.Height,
                DirectionType = (int)sub.DirectionType,
                KPillarType = (int)sub.KPillarType, BraceComponent = (int)sub.LianjieCompentType, MinimalStrategy = sub.MinimalStrategy,
                // 自動解析では、採用した色・描き方を反映した設定を残す
                ParseOptionsJson = JsonSerializer.Serialize(job.Chosen?.Apply(job.Options) ?? job.Options),
                WarningsJson = r.Warnings.Count > 0 ? JsonSerializer.Serialize(r.Warnings) : null,
                ParseElapsedMs = r.ElapsedMs,
            };
            db.Floors.Add(floor);

            // 明细的所属楼层改为新 Floor 的 Id（解析器生成时是临时的 JwProjectSubData.Id）
            var floorKey = floor.Id.ToString();
            foreach (var b in r.Beams)
            {
                b.JwProjectSubDataId = floorKey;
                b.FloorName = name;
                // 幅の区分だけの仮の型。具体的な型番は予算の作成時に幅ごとに選び、梁に書き戻す
                b.BeamXHId = "";
                b.BeamXHName = JwConstants.GenericBeamName(b.WidthType);
            }
            foreach (var x in r.Pillars) x.JwProjectSubDataId = floorKey;
            foreach (var x in r.LinkParts) x.JwProjectSubDataId = floorKey;
            foreach (var x in r.Lianjies) { x.JwProjectSubDataId = floorKey; x.ProjectSubName = name; }
            foreach (var x in r.DownPillars) x.JwProjectSubDataId = floorKey;
            foreach (var x in r.Cuttings) x.JwProjectSubDataId = floorKey;
            foreach (var x in r.AddedHoleMarks) x.JwProjectSubDataId = floorKey;
            ParseRows.AddInOrder(db, db.FloorBeams, r.Beams);
            ParseRows.AddInOrder(db, db.FloorHoles, r.Holes);
            ParseRows.AddInOrder(db, db.FloorBeamVerticals, r.BeamVerticals);
            ParseRows.AddInOrder(db, db.FloorPillars, r.Pillars);
            ParseRows.AddInOrder(db, db.FloorLinkParts, r.LinkParts);
            ParseRows.AddInOrder(db, db.FloorLianjies, r.Lianjies);
            ParseRows.AddInOrder(db, db.FloorDownPillars, r.DownPillars);
            ParseRows.AddInOrder(db, db.FloorCuttings, r.Cuttings);
            ParseRows.AddInOrder(db, db.FloorAddedHoleMarks, r.AddedHoleMarks);

            await ProjectStats.RecalculateAsync(db, project, addedFloor: floor, ct: ct);
            await RegisterCustomerSettingsAsync(db, job, ct);
            await db.SaveChangesAsync(ct);

            await audit.LogAsync(new AuditEntry(AuditCategory.Action, "FloorImport",
                $"図面を取り込み：{project.Name} {floor.Name}（梁 {floor.BeamCount}・柱 {floor.PillarCount}・B {floor.BCount}・BG {floor.BGCount}）")
            {
                EntityType = nameof(Floor), EntityId = floor.Id.ToString(),
                Detail = new { job.FileName, floor.BeamCount, floor.PillarCount, floor.BCount, floor.BGCount, Lianjie = r.Lianjies.Count, r.ElapsedMs },
            }, ct);

            // 画法の記憶：この図面の画法と使った設定を覚える（失敗しても保存は有効）
            await RememberStyleAsync(db, job, ct);

            jobs.Remove(jobId);
            return floor.Id;
        }
        catch
        {
            job.UndoSaved();
            throw;
        }
    }
}

/// <summary>工事の集計（解析済み階数・梁数・柱数・B/BG）を階の集計から再計算する。旧版 ReCalculateMain。</summary>
internal static class ProjectStats
{
    public static async Task RecalculateAsync(IAppDbContext db, Project project, Floor? addedFloor = null, Guid? removedFloorId = null, CancellationToken ct = default)
    {
        var floors = await db.Floors.Where(f => f.ProjectId == project.Id && f.Id != removedFloorId).ToListAsync(ct);
        if (addedFloor is not null && floors.All(f => f.Id != addedFloor.Id)) floors.Add(addedFloor);

        project.ParsedQuantity = floors.Count;
        project.BeamCount = floors.Sum(f => f.BeamCount);
        project.PillarCount = floors.Sum(f => f.PillarCount);
        project.KPillarCount = floors.Sum(f => f.KPillarCount);
        project.SinglePillarCount = floors.Sum(f => f.SinglePillarCount);
        project.BCount = floors.Sum(f => f.BCount);
        project.BGCount = floors.Sum(f => f.BGCount);
        project.Scale = floors.FirstOrDefault()?.ScaleText;
        if (project.Status == ProjectStatus.Created && floors.Count > 0) project.Status = ProjectStatus.Parsed;
        if (project.Status == ProjectStatus.Parsed && floors.Count == 0) project.Status = ProjectStatus.Created;
    }
}
